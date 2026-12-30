namespace DiscordPantheonGuildBot.Commands;

public enum GroupRole { Tank, Healer, Control, Damage }

// The Monsters & Memories grouping rules, used for every game for now. Kept together so they can become per-game settings.
public static class GroupRules {
    public const int MaxGroupSize = 6;

    private static readonly Dictionary<string, GroupRole> ClassRoles = new(StringComparer.OrdinalIgnoreCase) {
        ["Fighter"] = GroupRole.Tank, ["Paladin"] = GroupRole.Tank, ["Shadow Knight"] = GroupRole.Tank,
        ["Inquisitor"] = GroupRole.Tank, ["Warrior"] = GroupRole.Tank, ["Dire Lord"] = GroupRole.Tank,
        ["Cleric"] = GroupRole.Healer, ["Druid"] = GroupRole.Healer, ["Shaman"] = GroupRole.Healer,
        ["Enchanter"] = GroupRole.Control, ["Bard"] = GroupRole.Control
    };

    // Any other class, or none, counts as damage
    public static GroupRole RoleOf(string? @class) {
        return @class is not null && ClassRoles.TryGetValue(@class, out var role) ? role : GroupRole.Damage;
    }

    // Inquisitors tank but also bring crowd control
    public static bool HasControl(string? @class) {
        return RoleOf(@class) == GroupRole.Control || "Inquisitor".Equals(@class, StringComparison.OrdinalIgnoreCase);
    }

    // A rough estimate of how much damage a character does, because the group that does the most gets credit for a kill.
    // The share for each role is a guess to adjust after seeing real raids.
    public static double DamageOf(string? @class, int level) {
        return level * RoleOf(@class) switch {
            GroupRole.Tank => 0.5,
            GroupRole.Control => 0.4,
            GroupRole.Healer => 0.2,
            _ => 1.0
        };
    }

    // The lowest level that still earns XP: within 5 levels up to 15, then at least two-thirds, rounded up
    public static int MinLevelFor(int highestLevel) {
        return highestLevel <= 15 ? highestLevel - 5 : (2 * highestLevel + 2) / 3;
    }
}
