using System.Globalization;
using Microsoft.Data.Sqlite;

namespace DiscordPantheonGuildBot.Data;

// Backs up the database to <date>/<name>_<time>.db in the user's app data folder, where cleaning the build can't delete it
public static class DatabaseBackup {
    private const int BackupsToKeep = 5;
    private const int DaysToKeep = 7;
    private const string DateFormat = "yyyy-MM-dd";
    private const string TimeFormat = "HH-mm-ss";

    // Never throws, because a failed backup shouldn't stop the bot from starting
    public static void Run(string dbPath, DateTime? time = null, string? folder = null) {
        try {
            var source = Path.GetFullPath(dbPath);
            if (!File.Exists(source)) return;

            var now = time ?? DateTime.Now;
            var root = folder ?? DefaultFolder(source);
            var backup = Create(source, root, now);
            if (backup is null) {
                Console.WriteLine("[INFO] Database has no games yet, so it wasn't backed up.");
                return;
            }

            Console.WriteLine($"[INFO] Database backed up to {backup}");
            DeleteOld(root, Path.GetFileNameWithoutExtension(source), now);
        }
        catch (Exception ex) {
            Console.WriteLine($"[ERROR] Database backup failed: {ex.Message}");
        }
    }

    private static string DefaultFolder(string source) {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        // Empty if the bot runs under an account without a profile
        return appData == ""
            ? Path.Combine(Path.GetDirectoryName(source)!, "backups")
            : Path.Combine(appData, "DiscordPantheonGuildBot", "backups");
    }

    private static string? Create(string source, string root, DateTime now) {
        using var connection = Open(source, SqliteOpenMode.ReadWrite);
        // An empty database would only push out useful backups
        if (!HasGames(connection)) return null;

        var folder = Path.Combine(root, now.ToString(DateFormat, CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        var name = $"{Path.GetFileNameWithoutExtension(source)}_{now.ToString(TimeFormat, CultureInfo.InvariantCulture)}";
        var target = Path.Combine(folder, $"{name}.db");
        for (var i = 2; File.Exists(target); i++) target = Path.Combine(folder, $"{name}_{i}.db");

        // Only a finished, checked backup gets its real name
        var unfinished = target + ".tmp";
        File.Delete(unfinished);
        try {
            using (var copy = Open(unfinished, SqliteOpenMode.ReadWriteCreate)) {
                // Unlike copying the file, this includes changes that are still in the -wal file
                connection.BackupDatabase(copy);
                // Makes the backup a single file
                Query(copy, "PRAGMA journal_mode=DELETE;");
                var check = Query(copy, "PRAGMA quick_check;");
                if (check != "ok") throw new InvalidDataException($"the copy didn't pass its check: {check}");
            }

            File.Move(unfinished, target);
        }
        catch {
            File.Delete(unfinished);
            throw;
        }

        return target;
    }

    // Deletes a backup only if it's both older than a week and not one of the newest five
    private static void DeleteOld(string root, string name, DateTime now) {
        var old = Directory.GetDirectories(root)
            .SelectMany(folder => Directory.GetFiles(folder, $"{name}_*.db"))
            .Select(file => (File: file, Time: ReadTime(file, name)))
            .Where(b => b.Time is not null)
            .OrderByDescending(b => b.Time).ThenByDescending(b => b.File.Length).ThenByDescending(b => b.File)
            .Skip(BackupsToKeep)
            .Where(b => b.Time < now.AddDays(-DaysToKeep));

        foreach (var (file, _) in old.ToList()) {
            File.Delete(file);
            Console.WriteLine($"[INFO] Deleted old backup {file}");
            var folder = Path.GetDirectoryName(file)!;
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
    }

    // Null for any file this class didn't name, so those are never deleted
    private static DateTime? ReadTime(string file, string name) {
        var date = Path.GetFileName(Path.GetDirectoryName(file));
        var time = Path.GetFileNameWithoutExtension(file)[(name.Length + 1)..];
        if (time.Length > TimeFormat.Length) {
            if (time[TimeFormat.Length] != '_' || !int.TryParse(time[(TimeFormat.Length + 1)..], out _)) return null;
            time = time[..TimeFormat.Length];
        }

        return DateTime.TryParseExact($"{date} {time}", $"{DateFormat} {TimeFormat}", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var result) ? result : null;
    }

    private static bool HasGames(SqliteConnection connection) {
        return Query(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Games';") != "0" &&
               Query(connection, "SELECT COUNT(*) FROM Games;") != "0";
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode) {
        // Without pooling, so the file is released as soon as it's closed
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = path, Mode = mode, Pooling = false
        }.ConnectionString);
        connection.Open();
        return connection;
    }

    private static string? Query(SqliteConnection connection, string sql) {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()?.ToString();
    }
}
