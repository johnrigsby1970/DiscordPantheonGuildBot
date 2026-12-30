using DiscordPantheonGuildBot.Models;

namespace DiscordPantheonGuildBot.Commands;

public static class GroupFormatter {
    public static string Describe(Character c) {
        return $"{c.CharacterName} ({c.Class ?? "no class"} {c.Level})";
    }

    public static string DescribePremade(List<Character> premade, List<List<Character>> groups,
        string label = "Group") {
        var parts = premade.GroupBy(p => groups.FindIndex(g => g.Any(c => c.Id == p.Id))).OrderByDescending(p => p.Count())
            .Select(p => (Names: string.Join(" + ", p.Select(c => c.CharacterName)),
                Place: p.Key < 0 ? "not grouped" : $"{label} {p.Key + 1}")).ToList();
        return parts.Count == 1
            ? $"Kept together: {parts[0].Names} ({parts[0].Place})."
            : $"Couldn't keep everyone together because of XP range or group size: {string.Join(", ", parts.Select(p => $"{p.Names} ({p.Place})"))}.";
    }

    // One line per character, then a line for each missing role, with a swap if one of the players could fill it
    public static string Describe(List<Character> group, List<Character> roster) {
        var lines = group.Select(c => $"{GroupRules.RoleOf(c.Class)}: {Describe(c)}").ToList();
        AddMissing("tank", c => GroupRules.RoleOf(c.Class) == GroupRole.Tank);
        AddMissing("healer", c => GroupRules.RoleOf(c.Class) == GroupRole.Healer);
        AddMissing("crowd control", c => GroupRules.HasControl(c.Class));
        return string.Join("\n", lines);

        void AddMissing(string role, Func<Character, bool> fills) {
            if (group.Any(fills)) return;
            var swap = (from current in @group
                // Only damage can be spared without leaving another gap
                where GroupRules.RoleOf(current.Class) == GroupRole.Damage
                from other in roster
                where other.UserId == current.UserId && other.Id != current.Id && fills(other) &&
                      GroupBuilder.CanEarnXp(@group.Where(c => c.Id != current.Id).Append(other).ToList())
                orderby other.Level descending
                select $" {current.CharacterName}'s player could bring {Describe(other)}.").FirstOrDefault();
            lines.Add($"⚠ No {role}.{swap}");
        }
    }
}
