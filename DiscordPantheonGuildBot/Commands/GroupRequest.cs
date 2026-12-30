using System.Text.RegularExpressions;
using DiscordPantheonGuildBot.Models;

namespace DiscordPantheonGuildBot.Commands;

// Reads "Kish + Synn, Borin, - Mira": commas separate, + joins people who want to be in the same group, and - takes
// people out of their premade but leaves them in the raid. Entries apply in order, so later ones build on earlier ones.
public static class GroupRequest {
    public record Entry(List<string> Names, bool Separate);

    public static List<Entry> Parse(string text) {
        const StringSplitOptions options = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
        // Not at commas inside brackets, as in "Delibree (Cleric, 44)"
        return Regex.Split(text, @"[,;\n](?![^()]*\))").Select(e => e.Trim()).Where(e => e.Length > 0).Select(entry => {
            // Phones often turn a hyphen into a longer dash
            var separate = entry[0] is '-' or '–' or '—';
            return new Entry(entry.TrimStart('-', '–', '—').Split('+', options).ToList(), separate);
        }).Where(e => e.Names.Count > 0).ToList();
    }

    // "rebuild" makes the groups again with the latest classes and levels from the roster
    public static bool IsRebuild(string content) {
        return content.Trim().Equals("rebuild", StringComparison.OrdinalIgnoreCase);
    }

    // Whether a chat message is meant to change the groups. Ordinary chat, like "need 2+ healers", is left alone.
    public static bool IsReply(string content, List<Character> listed, List<Character> roster,
        List<string> allowedClasses) {
        if (IsRebuild(content)) return true;

        var entries = Parse(content);
        if (entries.Count == 0) return false;
        if (entries[0].Separate) return entries[0].Names.All(n => IsIn(listed, n));
        // Names start with a letter, which also skips other bot commands
        if (!char.IsLetter(content[0])) return false;

        return entries.All(e => e.Names.All(IsDescribed)) ||
               entries.Any(e => e.Names.Count > 1 && e.Names.Any(n => IsDescribed(n) || IsIn(listed, n) || IsIn(roster, n)));

        bool IsDescribed(string name) => GroupCharacterFinder.IsFullyDescribed(name, allowedClasses);
        static bool IsIn(List<Character> characters, string name) => characters.Any(c => SameName(name, c.CharacterName));
    }

    // "3 Kish, Synn" asks for three camps
    public static (int? Count, string Names) ReadCampCount(string text) {
        var match = Regex.Match(text, @"^\s*(\d{1,2})(?:[\s,:]+|$)");
        return match.Success ? (int.Parse(match.Groups[1].Value), text[match.Length..]) : (null, text);
    }

    // The same request without the given names
    public static string Without(string text, ICollection<string> names) {
        return string.Join(", ", Parse(text)
            .Select(e => e with { Names = e.Names.Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList() })
            .Where(e => e.Names.Count > 0)
            .Select(e => (e.Separate ? "- " : "") + string.Join(" + ", e.Names)));
    }

    public static bool SameName(string x, string y) {
        return string.Equals(x.Replace('’', '\''), y.Replace('’', '\''), StringComparison.OrdinalIgnoreCase);
    }

    // "Kish + Synn, Synn + Mira" means all three want to be together
    public static List<List<Character>> FindPremades(List<Entry> entries, IReadOnlyDictionary<string, Character> found) {
        var premades = new List<List<Character>>();
        foreach (var entry in entries) {
            if (entry.Separate) {
                premades.ForEach(p => p.RemoveAll(c => entry.Names.Any(n =>
                    SameName(n, c.CharacterName) || (found.TryGetValue(n, out var match) && match.Id == c.Id))));
                continue;
            }

            if (entry.Names.Count < 2) continue;
            var premade = entry.Names.Where(found.ContainsKey).Select(n => found[n]).ToList();
            var overlapping = premades.Where(m => m.Any(c => premade.Any(p => p.Id == c.Id))).ToList();
            premades.RemoveAll(overlapping.Contains);
            premades.Add(overlapping.SelectMany(m => m).Concat(premade).DistinctBy(c => c.Id).ToList());
        }

        return premades.Where(p => p.Count > 1).ToList();
    }
}
