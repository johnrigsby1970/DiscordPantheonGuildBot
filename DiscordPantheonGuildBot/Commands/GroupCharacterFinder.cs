using System.Text.RegularExpressions;
using DiscordPantheonGuildBot.Data;
using DiscordPantheonGuildBot.Models;

namespace DiscordPantheonGuildBot.Commands;

// Turns the names given to !groups into characters. "Delibree (Cleric 44)" adds someone who isn't on the roster, or
// overrides what the roster says, for these groups only. Nothing is saved.
public static class GroupCharacterFinder {
    private static readonly Regex WithDetails = new(@"^(?<name>[^()]+)\((?<details>[^()]*)\)?$");

    // True for "Delibree (Cleric 44)" with a known class and a level
    public static bool IsFullyDescribed(string entry, List<string> allowedClasses) {
        return ReadDetails(entry, allowedClasses) is { Class: not null, Level: > 0 };
    }

    // Leaves out any name it can't use and explains why in the notes, so one typo doesn't stop the rest
    public static async Task<(Dictionary<string, Character> Found, List<string> Notes)> Find(DatabaseService database,
        int gameId, List<string> entries, List<string> allowedClasses) {
        var found = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        // Written at the end, because a later description can still correct a character
        var notes = new List<Func<string>>();
        var guests = 0;

        // Described characters first, so a plain "Delibree" elsewhere means the one that was described
        foreach (var entry in entries.OrderBy(e => WithDetails.IsMatch(e) ? 0 : 1)) {
            var described = WithDetails.IsMatch(entry);
            var details = described ? ReadDetails(entry, allowedClasses) : null;
            if (described && details is null) {
                notes.Add(() => $"Left out {entry}: I couldn't read the class and level. Use a class from `!config listclasses`, like `Delibree (Cleric 44)`.");
                continue;
            }

            var name = details?.Name ?? entry;
            var listed = found.Values.Where(c => GroupRequest.SameName(c.CharacterName, name)).DistinctBy(c => c.Id).ToList();
            if (listed.Count == 1) {
                // Already in the list. A newer description corrects an older one.
                listed[0].Class = details?.Class ?? listed[0].Class;
                listed[0].Level = details?.Level ?? listed[0].Level;
                found[entry] = listed[0];
                continue;
            }

            var matches = await FindOnRoster(database, gameId, name, details, allowedClasses);
            var severalPlayers = matches.Any(c => c.UserId != matches[0].UserId);
            Character character;
            if (matches.Count > 0 && !severalPlayers) {
                character = matches[0];
                if (details is not null) {
                    var roster = GroupFormatter.Describe(character);
                    character.Class = details.Class ?? character.Class;
                    character.Level = details.Level ?? character.Level;
                    if (GroupFormatter.Describe(character) != roster) {
                        notes.Add(() => $"Using {GroupFormatter.Describe(character)} as sent. The roster has {roster}.");
                    }
                }
            }
            else if (details is { Class: not null, Level: not null }) {
                if (!CharacterArgs.IsValidName(name)) {
                    notes.Add(() => $"Left out {entry}: names can only contain letters, spaces, apostrophes and hyphens.");
                    continue;
                }

                // Ids that can't clash with a roster character or a Discord user
                guests++;
                character = new Character {
                    Id = -guests, GameId = gameId, UserId = ulong.MaxValue - (ulong)guests,
                    CharacterName = char.ToUpperInvariant(name[0]) + name[1..],
                    Class = details.Class, Level = details.Level.Value
                };
                notes.Add(() => severalPlayers
                    ? $"Several players have a {character.CharacterName}, so I used {GroupFormatter.Describe(character)} as sent."
                    : $"Not on the roster, added as sent: {GroupFormatter.Describe(character)}.");
            }
            else if (severalPlayers) {
                var options = matches.Select(c => $"`{c.CharacterName} {c.Class} {c.Level}`");
                notes.Add(() => $"Left out {entry}: several players have that name. Use {string.Join(" or ", options)}.");
                continue;
            }
            else {
                notes.Add(() => $"Left out {entry}: not on the roster. To add them anyway, include class and level, like `Delibree (Cleric 44)`.");
                continue;
            }

            var samePlayer = found.Values.FirstOrDefault(c => c.UserId == character.UserId);
            if (samePlayer is not null && samePlayer.Id != character.Id) {
                notes.Add(() => $"Left out {character.CharacterName}: same player as {samePlayer.CharacterName}.");
                continue;
            }

            found[entry] = samePlayer ?? character;
        }

        return (found, notes.Select(note => note()).ToList());
    }

    private static async Task<List<Character>> FindOnRoster(DatabaseService database, int gameId, string name,
        CharacterArgs? details, List<string> allowedClasses) {
        var matches = await database.GetCharactersByName(gameId, name);
        var wanted = details;
        if (matches.Count == 0 && details is null) {
            // "Synn Cleric 45" picks one when several players have a Synn
            wanted = CharacterArgs.Parse(name, allowedClasses);
            matches = await database.GetCharactersByName(gameId, wanted.Name);
        }

        if (wanted is null || matches.All(c => c.UserId == matches[0].UserId)) return matches;

        var narrowed = matches.Where(c =>
            (wanted.Class is null || wanted.Class.Equals(c.Class, StringComparison.OrdinalIgnoreCase)) &&
            // A described level may be newer than the roster's
            (details is not null || wanted.Level is null || wanted.Level == c.Level)).ToList();
        return narrowed.Count > 0 ? narrowed : matches;
    }

    // Null unless the brackets hold a class, a level or both, in either order
    private static CharacterArgs? ReadDetails(string entry, List<string> allowedClasses) {
        var match = WithDetails.Match(entry);
        if (!match.Success) return null;

        var details = CharacterArgs.Parse(match.Groups["details"].Value.Replace(',', ' '), allowedClasses);
        if (details.Name != "" || details is { Class: null, Level: null } or { Level: <= 0 }) return null;
        return details with { Name = string.Join(' ', CharacterArgs.SplitWords(match.Groups["name"].Value.Replace('’', '\''))) };
    }
}
