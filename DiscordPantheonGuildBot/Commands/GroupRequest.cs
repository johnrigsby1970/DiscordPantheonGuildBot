using DiscordPantheonGuildBot.Models;

namespace DiscordPantheonGuildBot.Commands;

// Reads "Kish + Synn, Borin, Great Name": commas separate, and + joins people who want to be in the same group.
public static class GroupRequest {
    public static (List<string> Names, List<List<string>> Premades) Parse(string text) {
        const StringSplitOptions options = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
        var entries = text.Split([',', ';', '\n'], options).Select(e => e.Split('+', options).ToList()).ToList();
        return (entries.SelectMany(e => e).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            entries.Where(e => e.Count > 1).ToList());
    }

    // "Kish + Synn, Synn + Mira" means all three want to be together
    public static List<List<Character>> MergePremades(IEnumerable<List<Character>> premades) {
        var merged = new List<List<Character>>();
        foreach (var premade in premades) {
            var overlapping = merged.Where(m => m.Any(c => premade.Any(p => p.Id == c.Id))).ToList();
            merged.RemoveAll(overlapping.Contains);
            merged.Add(overlapping.SelectMany(m => m).Concat(premade).DistinctBy(c => c.Id).ToList());
        }

        return merged.Where(m => m.Count > 1).ToList();
    }
}
