using System.Globalization;

namespace DiscordPantheonGuildBot.Commands;

// The arguments of !add and !update: a name, then an optional class and level in either order.
public record CharacterArgs(string Name, string? Class, int? Level) {
    public static CharacterArgs Parse(string args, IEnumerable<string> allowedClasses) {
        var parts = SplitWords(args.Replace('’', '\'').Replace('‘', '\''));
        // Longest first so a class is never mistaken for a shorter one it ends with
        var classes = allowedClasses.OrderByDescending(c => c.Length).ToList();
        string? @class = null;
        int? level = null;

        // Take the class and level off the end, at most one of each. Whatever is left is the name.
        while (parts.Count > 0) {
            if (level is null && int.TryParse(parts[^1], out int number)) {
                level = number;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            var match = @class is null ? classes.FirstOrDefault(c => EndsWithWords(parts, SplitWords(c))) : null;
            if (match is null) break;

            @class = match;
            var wordCount = SplitWords(match).Count;
            parts.RemoveRange(parts.Count - wordCount, wordCount);
        }

        return new CharacterArgs(string.Join(' ', parts), @class, level);
    }

    // Letters, with single spaces, apostrophes and hyphens inside the name
    public static bool IsValidName(string name) {
        return name.Length > 0 && char.IsLetter(name[0]) && IsLetterOrMark(name[^1]) &&
               name.All(c => IsLetterOrMark(c) || c is ' ' or '\'' or '-');
    }

    public static List<string> SplitWords(string text) {
        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static bool IsLetterOrMark(char c) {
        return char.IsLetter(c) || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;
    }

    private static bool EndsWithWords(List<string> parts, List<string> words) {
        return words.Count > 0 && parts.Count >= words.Count &&
               parts.TakeLast(words.Count).SequenceEqual(words, StringComparer.OrdinalIgnoreCase);
    }
}
