using DiscordPantheonGuildBot.Models;

namespace DiscordPantheonGuildBot.Commands;

// Splits characters into groups. In order of importance: everyone earns XP, nobody is left on their own, premades stay
// together, group sizes are even, each group has a tank and a healer, then crowd control, then total
// damage is even across groups so they can compete for kills, then roles are even.
// By level, for camps that don't compete: after premades come camps of at least four, a tank and a healer, crowd
// control, then levels as close as possible within each camp.
public static class GroupBuilder {
    private const int Steps = 30000;
    private const int Restarts = 3;

    private const int SmallestCamp = 4;

    // A character nobody else can earn XP with ends up in a group of one. The count only applies by level, and is
    // raised if it's too few for everyone to earn XP.
    public static List<List<Character>> Build(IEnumerable<Character> characters,
        IReadOnlyList<List<Character>>? premades = null, bool byLevel = false, int? count = null) {
        // Sorted, with a fixed seed, so the same characters always give the same groups
        var players = characters.OrderByDescending(c => c.Level).ThenBy(c => c.CharacterName).ThenBy(c => c.Id).ToList();
        if (players.Count == 0) return new List<List<Character>>();

        // Set these aside so they don't use up one of the camps asked for
        var alone = byLevel
            ? players.Where(p => !players.Any(o => o.Id != p.Id && CanEarnXp([p, o]))).ToList()
            : new List<Character>();
        players = players.Except(alone).ToList();
        if (players.Count == 0) return alone.Select(c => new List<Character> { c }).ToList();

        // The premade each player belongs to, or -1
        premades ??= [];
        var premadeOf = players.Select(p => premades.ToList().FindIndex(m => m.Any(c => c.Id == p.Id))).ToArray();

        var start = FewestGroups(players);
        if (byLevel) SplitInto(start, count ?? 1);
        var groupCount = start.Max() + 1;
        var best = start;
        var bestCost = Cost(players, start, groupCount, premadeOf, byLevel);
        // Rearranging premades takes bigger steps, so start hotter
        var startTemperature = premades.Count > 0 ? 3000 : 150;
        var previous = new int[players.Count];
        var random = new Random(1);

        // Simulated annealing: try random moves and swaps, accepting fewer bad ones as it cools
        for (var restart = 0; restart < Restarts && groupCount > 1; restart++) {
            var current = (int[])start.Clone();
            var cost = Cost(players, current, groupCount, premadeOf, byLevel);
            for (var step = 0; step < Steps; step++) {
                var temperature = startTemperature * Math.Pow(0.01 / startTemperature, (double)step / Steps);
                int a = random.Next(players.Count), b = random.Next(players.Count);
                current.CopyTo(previous, 0);
                if (premadeOf[a] >= 0 && random.Next(3) > 0) {
                    MovePremade(current, premadeOf, premadeOf[a], random.Next(groupCount), random);
                }
                else if (random.Next(2) == 0) {
                    current[a] = random.Next(groupCount);
                }
                else {
                    (current[a], current[b]) = (current[b], current[a]);
                }

                var newCost = Cost(players, current, groupCount, premadeOf, byLevel);
                if (newCost <= cost || random.NextDouble() < Math.Exp((cost - newCost) / temperature)) {
                    cost = newCost;
                    if (cost < bestCost) {
                        bestCost = cost;
                        best = (int[])current.Clone();
                    }
                }
                else {
                    previous.CopyTo(current, 0);
                }
            }
        }

        return players.Zip(best).GroupBy(p => p.Second, p => p.First)
            .Concat(alone.GroupBy(c => -c.Id - 1000))
            .Select(g => g.OrderBy(c => GroupRules.RoleOf(c.Class)).ThenByDescending(c => c.Level).ToList())
            .OrderByDescending(g => g.Average(c => c.Level)).ToList();
    }

    // Moves a whole premade into a group, sometimes trading places with players already there
    private static void MovePremade(int[] groups, int[] premadeOf, int premade, int target, Random random) {
        var trades = random.Next(GroupRules.MaxGroupSize + 1);
        for (var i = 0; i < groups.Length; i++) {
            if (premadeOf[i] != premade || groups[i] == target) continue;
            if (trades-- > 0) {
                var offset = random.Next(groups.Length);
                for (var k = 0; k < groups.Length; k++) {
                    var other = (offset + k) % groups.Length;
                    if (groups[other] != target || premadeOf[other] == premade) continue;
                    // Someone from another premade brings the rest of it along
                    for (var j = 0; j < groups.Length; j++) {
                        if (j == other || (premadeOf[other] >= 0 && premadeOf[j] == premadeOf[other] && groups[j] == target)) {
                            groups[j] = groups[i];
                        }
                    }

                    break;
                }
            }

            groups[i] = target;
        }
    }

    public static double Damage(IEnumerable<Character> group) {
        return group.Sum(c => GroupRules.DamageOf(c.Class, c.Level));
    }

    public static bool CanEarnXp(IReadOnlyCollection<Character> group) {
        return group.Min(c => c.Level) >= GroupRules.MinLevelFor(group.Max(c => c.Level));
    }

    // Filling groups from the highest level down gives the fewest groups in which everyone earns XP
    private static int[] FewestGroups(List<Character> players) {
        var groups = new int[players.Count];
        int group = 0, first = 0;
        for (var i = 1; i < players.Count; i++) {
            if (i - first == GroupRules.MaxGroupSize ||
                players[i].Level < GroupRules.MinLevelFor(players[first].Level)) {
                group++;
                first = i;
            }

            groups[i] = group;
        }

        return groups;
    }

    // Halves the largest group until there are enough, without leaving anyone alone
    private static void SplitInto(int[] groups, int count) {
        for (var groupCount = groups.Max() + 1; groupCount < count; groupCount++) {
            var largest = groups.GroupBy(g => g).MaxBy(g => g.Count())!;
            if (largest.Count() < 4) return;
            var keep = (largest.Count() + 1) / 2;
            for (var i = 0; i < groups.Length; i++) {
                if (groups[i] == largest.Key && keep-- <= 0) groups[i] = groupCount;
            }
        }
    }

    // Lower is better. The gaps between the weights keep the priorities in order.
    public static double Cost(List<Character> players, int[] groups, int groupCount, int[] premadeOf,
        bool byLevel = false) {
        Span<int> size = stackalloc int[groupCount];
        Span<double> damage = stackalloc double[groupCount];
        Span<int> highest = stackalloc int[groupCount];
        Span<int> control = stackalloc int[groupCount];
        Span<int> roles = stackalloc int[groupCount * 4];
        size.Clear();
        damage.Clear();
        highest.Clear();
        control.Clear();
        roles.Clear();

        for (var i = 0; i < players.Count; i++) {
            var g = groups[i];
            size[g]++;
            damage[g] += GroupRules.DamageOf(players[i].Class, players[i].Level);
            highest[g] = Math.Max(highest[g], players[i].Level);
            roles[g * 4 + (int)GroupRules.RoleOf(players[i].Class)]++;
            if (GroupRules.HasControl(players[i].Class)) control[g]++;
        }

        double cost = 0;
        for (var i = 0; i < players.Count; i++) {
            if (players[i].Level < GroupRules.MinLevelFor(highest[groups[i]])) cost += 100_000_000;
        }

        // Each premade member away from the largest part of their premade
        Span<int> together = stackalloc int[groupCount];
        for (var premade = premadeOf.Max(); premade >= 0; premade--) {
            together.Clear();
            int members = 0, largest = 0;
            for (var i = 0; i < players.Count; i++) {
                if (premadeOf[i] != premade) continue;
                members++;
                largest = Math.Max(largest, ++together[groups[i]]);
            }

            cost += (members - largest) * 50_000;
        }

        if (byLevel) return cost + CampCost(players, groups, size, roles, control);

        double most = 0, least = double.MaxValue, differences = 0;
        var pairs = 0;
        for (var g = 0; g < groupCount; g++) {
            if (size[g] == 0) continue;
            most = Math.Max(most, damage[g]);
            least = Math.Min(least, damage[g]);
            cost += Math.Max(0, size[g] - GroupRules.MaxGroupSize) * 100_000_000.0 + size[g] * size[g] * 1000;
            if (size[g] == 1) cost += 60_000;
            if (roles[g * 4 + (int)GroupRole.Tank] == 0) cost += 100;
            if (roles[g * 4 + (int)GroupRole.Healer] == 0) cost += 100;
            if (control[g] == 0) cost += 40;
            for (var r = 0; r < 4; r++) cost += roles[g * 4 + r] * roles[g * 4 + r] * 0.5;
            for (var other = 0; other < g; other++) {
                if (size[other] == 0) continue;
                differences += Math.Abs(damage[g] - damage[other]);
                pairs++;
            }
        }

        // Mostly the gap between the strongest and weakest group, kept small enough not to outweigh a missing role
        return pairs == 0 ? cost : cost + (most - least) * 0.1 + differences / pairs * 0.05;
    }

    private static double CampCost(List<Character> players, int[] groups, Span<int> size, Span<int> roles,
        Span<int> control) {
        Span<double> average = stackalloc double[size.Length];
        average.Clear();
        for (var i = 0; i < players.Count; i++) average[groups[i]] += (double)players[i].Level / size[groups[i]];

        double cost = 0;
        for (var g = 0; g < size.Length; g++) {
            if (size[g] == 0) {
                // Keep the number of camps asked for
                cost += 10_000;
                continue;
            }

            cost += Math.Max(0, size[g] - GroupRules.MaxGroupSize) * 100_000_000.0;
            if (size[g] == 1) cost += 60_000;
            cost += Math.Max(0, SmallestCamp - size[g]) * 300;
            if (roles[g * 4 + (int)GroupRole.Tank] == 0) cost += 100;
            if (roles[g * 4 + (int)GroupRole.Healer] == 0) cost += 100;
            if (control[g] == 0) cost += 40;
            // Only settles ties
            cost += size[g] * size[g] * 0.05;
        }

        // How far levels are from their camp's average, kept small enough not to outweigh a missing role
        double spread = 0;
        for (var i = 0; i < players.Count; i++) spread += Math.Pow(players[i].Level - average[groups[i]], 2);
        return cost + spread / players.Count * 0.5;
    }
}
