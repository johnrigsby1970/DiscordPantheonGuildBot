using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text;
using DSharpPlus.Commands;
using DSharpPlus.Entities;
using DiscordPantheonGuildBot.Data;
using DiscordPantheonGuildBot.Models;
using DSharpPlus.Commands.ArgumentModifiers;
using DSharpPlus.Commands.Processors.TextCommands;
using DSharpPlus.Commands.Trees.Metadata;
using DSharpPlus.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using DSharpPlus.Commands.Processors.SlashCommands;
using DSharpPlus.SlashCommands;

namespace DiscordPantheonGuildBot.Commands;


public class GuildCommands {
    public DatabaseService Database { get; }
    private ILogger<GameCommands> Logger { get; set; }

    public GuildCommands(DatabaseService database, ILogger<GameCommands> logger) {
        Database = database;
        Logger = logger;
    }

    private async Task<(bool, Game?)> EnsureGame(CommandContext ctx) {
        var game = await Database.GetGameByChannel(ctx.Channel.Id);
        if (game == null) {
            ctx.TimedMessageAsync(
                "This channel is not assigned to any game. Use `!game assignchannel <name>` first.",
                Constants.LongResponseDelay).Forget();
            return (false, null);
        }

        return (true, game);
    }

    private async Task<bool> IsAuthorized(CommandContext ctx, string requiredStatus, int gameId) {
        if (ctx.Guild!.OwnerId == ctx.User.Id) return true;
        if ((ctx.Member!.Permissions & DiscordPermission.Administrator) == DiscordPermission.Administrator) return true;

        var roleMappings = await Database.GetRoleMappings(gameId);
        var userRoles = ctx.Member.Roles.Select(r => r.Id).ToList();

        // Check internal status first
        var status = await Database.GetUserStatus(ctx.Guild.Id, ctx.User.Id);

        // If no internal status, check Discord roles
        if (string.IsNullOrEmpty(status)) {
            if (roleMappings.Count > 0) {
                var matchingMappings = roleMappings.Where(m => userRoles.Contains(m.Key)).ToList();

                if (matchingMappings.Any()) {
                    // Get highest privilege status among matching roles
                    var statuses = matchingMappings.Select(m => m.Value).ToList();
                    if (statuses.Contains("leader")) status = "leader";
                    else if (statuses.Contains("officer")) status = "officer";
                    else if (statuses.Contains("member")) status = "member";
                }
            }
        }

        if (string.IsNullOrEmpty(status)) return false;

        return requiredStatus.ToLower() switch {
            "leader" => status == "leader",
            "officer" => status == "leader" || status == "officer",
            "member" => status == "leader" || status == "officer" || status == "member",
            _ => false
        };
    }

    private static async Task<string> GetMemberName(CommandContext ctx, ulong userId) {
        try {
            return (await ctx.Guild!.GetMemberAsync(userId)).MemberServerName();
        }
        catch (DSharpPlus.Exceptions.DiscordException) {
            // The owner may have left the server
            return "Unknown";
        }
    }

    // Finds the character the caller may change: their own, or, for officers, another player's.
    // Returns (true, null) if no such character exists. Returns (false, null) after telling the caller why not.
    private async Task<(bool, Character?)> ResolveCharacter(CommandContext ctx, Game game, string name) {
        // Names are only unique per user, so look across all owners and prefer the caller's own character
        var matches = await Database.GetCharactersByName(game.Id, name);
        var own = matches.FirstOrDefault(c => c.UserId == ctx.User.Id);
        if (own is not null || matches.Count == 0) return (true, own);

        if (!await IsAuthorized(ctx, "officer", game.Id)) {
            ctx.TimedMessageAsync(
                $"You can't update {name}. Only the character's owner or an officer can do that.").Forget();
            return (false, null);
        }

        if (matches.Any(c => c.UserId != matches[0].UserId)) {
            ctx.TimedMessageAsync(
                $"More than one player has a character named {name} in game '{game.Name}', so nothing was changed. Ask the character's owner to update it.",
                Constants.LongResponseDelay).Forget();
            return (false, null);
        }

        return (true, matches[0]);
    }

    // Empty for the caller's own character
    private static async Task<string> GetOwnerText(CommandContext ctx, ulong ownerId) {
        return ownerId == ctx.User.Id ? "" : $" (owned by {await GetMemberName(ctx, ownerId)})";
    }

    [Command("canconnect")]
    [Description("Checks that the backend is functioning properly.")]
    public async Task CanConnect(CommandContext ctx) {
        try {
            if (ctx.Member is null) return;

            if (!await Database.CanConnect()) {
                ctx.TimedMessageAsync(
                        $"This is not my day. I can't seem to find any of my tools. I'm sorry {ctx.Member.MemberServerName()}, but I won't be able to help right now.")
                    .Forget();
                return;
            }

            ctx.TimedMessageAsync($"Yes, my tools are available at the moment. What is it that you need?").Forget();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error CanConnect.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    [Command("hello")]
    [Description("Checks that the bot is responding.")]
   // [SlashCommand("hello", "Checks that the bot is responding.")]
    public async Task HelloMethod(CommandContext ctx) {
        await PingMethod(ctx);
    }

    [Command("ping")]
    [Description("Checks that the bot is responding.")]
    //[SlashCommand("ping", "Checks that the bot is responding.")]
    public async Task PingMethod(CommandContext ctx) {
        try {
            if (ctx.Guild is null) return;
            if (ctx.Member is null) return;

            if (!await Database.CanConnect()) {
                ctx.TimedMessageAsync(
                        $"This is not my day. I can't seem to find any of my tools. I'm sorry {ctx.Member.MemberServerName()}, but I won't be able to help until I find them.")
                    .Forget();
                return;
            }

            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) {
                ctx.TimedMessageAsync(
                        $"I'm here, but without knowing the game we are playing, I cannot manage a roster. Someone needs to tell me what game we are playing. !game assignchannel <gameIdOrName>")
                    .Forget();
                return;
            }

            ctx.TimedMessageAsync(
                    $"Cough, ack... Yes? Yes! Oh, sorry, its you. Yes, yes, I'm here. I'm awake. I serve {ctx.Guild.Name} in managing a roster for {game!.Name}. At your service, {ctx.Member.MemberServerName()}.")
                .Forget();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error Ping.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !add Synn Wizard 11
    [Command("add")]
    [Description("Adds a character to your user. Ex. !add Jack Warrior 11")]
    public async Task AddCharacter(CommandContext ctx,
            [RemainingText] string args)
        // [Description("The name of the character.")]
        // string name,
        // [Description("The class of the character.")]
        // string? @class = null,
        // [Description("The level of the character.")]
        // int level = 1) 
    {
        await SaveCharacter(ctx, args, false);
    }

    private async Task SaveCharacter(CommandContext ctx, string args, bool isUpdate) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            var allowedClasses = await Database.GetAllowedClasses(game!.Id);
            var (name, @class, level) = CharacterArgs.Parse(args, allowedClasses);

            // if (!string.IsNullOrEmpty(@class)) {
            //     var allowedClasses = await Database.GetAllowedClasses(game.Id);
            //     var matchingClass =
            //         allowedClasses.FirstOrDefault(c => string.Equals(c, @class, StringComparison.OrdinalIgnoreCase));
            //
            //     if (matchingClass == null) {
            //         ctx.TimedMessageAsync(
            //             $"'{@class}' is not an allowed class for game '{game.Name}'. Use `!config listclasses` to see allowed classes.",
            //             Constants.LongResponseDelay).Forget();
            //         return;
            //     }
            //
            //     @class = matchingClass; // Use the properly cased version from DB
            // }

            Character? target = null;
            if (isUpdate) {
                (var allowed, target) = await ResolveCharacter(ctx, game, name);
                if (!allowed) return;
            }

            // No existing character to update means we are adding one for the caller
            if (target is null && !await IsAuthorized(ctx, "member", game.Id)) {
                await ctx.TimedMessageAsync("You must be a member to add characters.");
                return;
            }

            // Characters that already have an unusual name can still be updated
            if (target is null && !CharacterArgs.IsValidName(name)) {
                ctx.TimedMessageAsync(
                    $"'{name}' is not a valid character name. Names can only contain letters, spaces, apostrophes and hyphens. Expected: `<name> [class] [level]` (e.g., `!add Kish Paladin 45`)",
                    Constants.LongResponseDelay).Forget();
                return;
            }

            if (level <= 0) {
                ctx.TimedMessageAsync("Invalid level. Level must be a positive number.",
                    Constants.LongResponseDelay).Forget();
                return;
            }

            // Out of order, e.g. "Paladin Kish 45"
            if (target is null && @class is null && allowedClasses.Any(c =>
                    name.StartsWith(c + " ", StringComparison.OrdinalIgnoreCase))) {
                ctx.TimedMessageAsync(
                    $"'{name}' starts with a class. Put the name first: `<name> [class] [level]` (e.g., `!add Kish Paladin 45`)",
                    Constants.LongResponseDelay).Forget();
                return;
            }

            var character = new Character {
                GuildId = ctx.Guild!.Id,
                GameId = game.Id,
                UserId = target?.UserId ?? ctx.User.Id,
                CharacterName = name,
                Class = @class,
                Level = level ?? target?.Level ?? 1 // An update without a level keeps the current one
            };

            // Check if this is their first character in this game
            var existingCharacters = await Database.GetUserCharacters(game.Id, character.UserId);
            var isFirstCharacter = existingCharacters.Count == 0;

            var success = await Database.AddCharacter(character);
            if (success) {
                await SetRoster(ctx);
                var savedCharacters = await Database.GetCharactersByName(game.Id, name);
                var currentCharacter = savedCharacters.FirstOrDefault(c => c.UserId == character.UserId);
                if(currentCharacter==null) throw new Exception("Character not found");
                name = currentCharacter.CharacterName;
                if (isFirstCharacter && !string.IsNullOrEmpty(game.WelcomeMessage)) {
                    ctx.TimedMessageAsync(
                            $"{game.WelcomeMessage}\n\nRoster updated for {name} ({currentCharacter.Class ?? ""}, Level {currentCharacter.Level}).")
                        .Forget();
                }
                else {
                    var ownerText = await GetOwnerText(ctx, character.UserId);
                    ctx.TimedMessageAsync($"Roster updated for {name} ({currentCharacter.Class ?? ""}, Level {currentCharacter.Level}){ownerText}.")
                        .Forget();
                }
            }
            else {
                ctx.TimedMessageAsync(
                    $"We encountered a problem adding or updating {name} in '{game.Name}'.").Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error AddCharacter.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !update Synn Wizard 11
    [Command("update")]
    [Description("Updates a character (character owner or officer). Will also Add to your user if not found.")]
    public async Task UpdateCharacter(CommandContext ctx,
        [RemainingText] string args
        // [Description("The name of the character.")]
        // string name,
        // [Description("The class of the character.")]
        // string? @class = null,
        // [Description("The level of the character.")]
        // int level = 1
    ) {
        await SaveCharacter(ctx, args, true);
        //await AddCharacter(ctx, name, @class, level);
        // try {
        //     var (hasGame, game) = await EnsureGame(ctx);
        //     if (!hasGame) return;
        //
        //     if (!await IsAuthorized(ctx, "member", game!.Id)) {
        //         await ctx.RespondAsync("You must be a member to add characters.");
        //         return;
        //     }
        //
        //     // If @class is a number, it means the class was omitted and the number is the level
        //     if (!string.IsNullOrEmpty(@class) && int.TryParse(@class, out int parsedLevel)) {
        //         level = parsedLevel;
        //         @class = null;
        //     }
        //
        //     if (!string.IsNullOrEmpty(@class)) {
        //         var allowedClasses = await Database.GetAllowedClasses(game.Id);
        //         var matchingClass =
        //             allowedClasses.FirstOrDefault(c => string.Equals(c, @class, StringComparison.OrdinalIgnoreCase));
        //
        //         if (matchingClass == null) {
        //             ctx.TimedMessageAsync(
        //                 $"'{@class}' is not an allowed class for game '{game.Name}'. Use `!config listclasses` to see allowed classes.",
        //                 Constants.LongResponseDelay).Forget();
        //             return;
        //         }
        //
        //         @class = matchingClass; // Use the properly cased version from DB
        //     }
        //
        //     var character = new Character {
        //         GuildId = ctx.Guild.Id,
        //         GameId = game.Id,
        //         UserId = ctx.User.Id,
        //         CharacterName = name,
        //         Class = @class,
        //         Level = level
        //     };
        //
        //     // Check if this is their first character in this game
        //     var existingCharacters = await Database.GetUserCharacters(game.Id, ctx.User.Id);
        //     bool isFirstCharacter = existingCharacters.Count == 0;
        //
        //     bool success = await Database.AddCharacter(character);
        //     if (success) {
        //         await SetRoster(ctx);
        //         if (isFirstCharacter && !string.IsNullOrEmpty(game.WelcomeMessage)) {
        //             ctx.TimedMessageAsync(
        //                 $"{game.WelcomeMessage}\n\nRoster updated for {name} ({@class ?? "No Class"}, Level {level}).",
        //                 Constants.LongResponseDelay).Forget();
        //         }
        //         else {
        //             ctx.TimedMessageAsync($"Roster updated for {name} ({@class ?? "No Class"}, Level {level}) .").Forget();
        //         }
        //     }
        //     else {
        //         ctx.TimedMessageAsync(
        //             $"Character {name} already exists for you in '{game.Name}', or an error occurred.").Forget();
        //     }
        // }
        // catch (Exception ex) {
        //     _logger.LogError(ex, "Error AddCharacter.");
        // }
        // finally {
        //     if (ctx is TextCommandContext textCtx) {
        //         await textCtx.Message.SafeDeleteAsync();
        //     }
        // }
    }

    // !level Synn 11
    [Command("level")]
    [Description("Changes a character's level (character owner or officer). Ex. !level Synn 11")]
    public async Task ChangeLevel(CommandContext ctx,
        [Description("The character name and new level (e.g., !level Synn 11 or !level Great Name 11)")] [RemainingText]
        string args) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            var parts = args.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (parts.Count < 2) {
                ctx.TimedMessageAsync(
                    "Invalid format. Expected: `!level <name> <level>` (e.g., `!level Synn 11`)",
                    Constants.LongResponseDelay).Forget();
                return;
            }

            if (!int.TryParse(parts.Last(), out int level) || level <= 0) {
                ctx.TimedMessageAsync(
                    "Invalid level. Level must be a positive number at the end of the command.",
                    Constants.LongResponseDelay).Forget();
                return;
            }

            parts.RemoveAt(parts.Count - 1);
            string name = string.Join(' ', parts);

            var (allowed, target) = await ResolveCharacter(ctx, game!, name);
            if (!allowed) return;

            if (target is null) {
                ctx.TimedMessageAsync($"Character {name} not found in game '{game!.Name}'.").Forget();
                return;
            }

            var success = await Database.UpdateCharacterLevel(game!.Id, target.UserId, target.CharacterName, level);

            if (success) {
                await SetRoster(ctx);
                var ownerText = await GetOwnerText(ctx, target.UserId);
                ctx.TimedMessageAsync($"Changed {target.CharacterName}'s level to {level}{ownerText} in game '{game.Name}'.").Forget();
            }
            else {
                ctx.TimedMessageAsync($"Character {name} not found in game '{game.Name}'.").Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error ChangeLevel.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !groups Kish + Synn, Borin, Great Name
    [Command("groups")]
    [TextAlias("group")]
    [Description("Makes balanced groups. Officers and raid leaders. Ex. !groups Kish + Synn, Borin (+ keeps together)")]
    public async Task BuildGroups(CommandContext ctx,
        [Description("Character names separated by commas. Join names with + to keep them together. For someone not on the roster: Delibree (Cleric 44)")] [RemainingText]
        string names) {
        await PostGroups(ctx, names, false, null);
    }

    // !camps 3 Kish + Synn, Borin, Great Name
    [Command("camps")]
    [Description("Makes groups by level for separate camps. Officers and raid leaders. Ex. !camps 3 Kish, Synn, Borin")]
    public async Task BuildCamps(CommandContext ctx,
        [Description("How many camps (optional), then character names as for !groups.")] [RemainingText]
        string names) {
        var (count, rest) = GroupRequest.ReadCampCount(names);
        await PostGroups(ctx, rest, true, count);
    }

    private async Task PostGroups(CommandContext ctx, string names, bool camps, int? count) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            if (!await IsAuthorized(ctx, "officer", game!.Id) && !await IsRaidLeader(ctx, game.Id)) {
                ctx.TimedMessageAsync("Only officers, leaders, and raid leaders can create groups.").Forget();
                return;
            }

            var result = await CreateGroups(game, names, camps, count);
            if (result.Embed is null) {
                ctx.TimedMessageAsync(result.Problem!, Constants.ListResponseDelay).Forget();
                return;
            }

            // Not a timed message: the raid needs the list to stay
            await ctx.SafeRespondAsync(new DiscordMessageBuilder().AddEmbed(result.Embed));
            var message = await ctx.GetResponseAsync();
            if (message is null) return;

            var interactivity = ctx.Client.ServiceProvider.GetRequiredService<InteractivityExtension>();
            UpdateGroupsFromReplies(interactivity, message, ctx.Channel.Id, ctx.User.Id, game, names,
                result.Characters, camps, count).Forget();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error PostGroups.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    private const int MaxGroupsCharacters = 60;
    private const int GroupsReplyMinutes = 5;

    // The latest groups message for each channel and user, so replies only change that one
    private static readonly ConcurrentDictionary<(ulong, ulong), ulong> LatestGroups = new();

    private record GroupsResult(DiscordEmbed? Embed, string? Problem, List<Character> Characters, List<string> LeftOut);

    // Lets the person who made the groups reply with "Kish + Synn" to keep people together, "- Kish" to take someone
    // out of their premade, "Delibree (Cleric 44)" to add or correct someone, or
    // "rebuild" to use the latest roster. Replies add up.
    private async Task UpdateGroupsFromReplies(InteractivityExtension interactivity, DiscordMessage message,
        ulong channelId, ulong userId, Game game, string names, List<Character> characters, bool camps, int? count) {
        var key = (channelId, userId);
        LatestGroups[key] = message.Id;
        try {
            var allowedClasses = await Database.GetAllowedClasses(game.Id);
            while (true) {
                var roster = await Database.GetRoster(game.Id);
                var reply = await interactivity.WaitForMessageAsync(
                    x => x.Author?.Id == userId && x.ChannelId == channelId &&
                         GroupRequest.IsReply(x.Content, characters, roster, allowedClasses),
                    TimeSpan.FromMinutes(GroupsReplyMinutes));
                if (reply.TimedOut || LatestGroups.GetValueOrDefault(key) != message.Id) return;

                // The roster is looked up every time, so a rebuild needs no changes to the request
                var change = GroupRequest.IsRebuild(reply.Result.Content) ? "" : reply.Result.Content;
                var result = await CreateGroups(game, $"{names},{change}", camps, count);
                if (result.Embed is null) {
                    // Leave the groups as they were
                    ShowGroupsProblem(message, result.Problem!).Forget();
                }
                else {
                    await message.ModifyAsync(new DiscordMessageBuilder().AddEmbed(result.Embed));
                    // Forget names that couldn't be used, so a typo isn't reported again after the next reply
                    names = $"{names},{GroupRequest.Without(change, result.LeftOut)}";
                    characters = result.Characters;
                }

                await reply.Result.SafeDeleteAsync();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error UpdateGroupsFromReplies.");
        }
        finally {
            LatestGroups.TryRemove(new KeyValuePair<(ulong, ulong), ulong>(key, message.Id));
        }
    }

    private static async Task ShowGroupsProblem(DiscordMessage message, string problem) {
        var warning = await message.RespondAsync(problem);
        await Task.Delay(TimeSpan.FromSeconds(Constants.LongResponseDelay));
        await warning.SafeDeleteAsync();
    }

    // Returns either the groups or the reason they couldn't be made
    private async Task<GroupsResult> CreateGroups(Game game, string text, bool camps, int? count) {
        var entries = GroupRequest.Parse(text);
        var names = entries.Where(e => !e.Separate).SelectMany(e => e.Names)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count > MaxGroupsCharacters) {
            return new GroupsResult(null,
                $"That's {names.Count} names. The most I can group at once is {MaxGroupsCharacters}.", [], []);
        }

        var (found, notes) = await GroupCharacterFinder.Find(Database, game.Id, names,
            await Database.GetAllowedClasses(game.Id));
        var characters = found.Values.DistinctBy(c => c.Id).ToList();
        if (characters.Count < 2) {
            notes.Add($"I need at least two characters. Separate the names with commas: `{(camps ? "!camps 3" : "!groups")} Kish, Synn, Great Name`");
            return new GroupsResult(null, Shorten(string.Join("\n", notes), 1900), characters, []);
        }

        var premades = GroupRequest.FindPremades(entries, found);
        var results = GroupBuilder.Build(characters, premades, camps, count);
        var groups = results.Where(g => g.Count > 1).ToList();
        var alone = results.Where(g => g.Count == 1).Select(g => g[0]).ToList();

        var label = camps ? "Camp" : "Group";
        notes.AddRange(premades.Select(premade => GroupFormatter.DescribePremade(premade, groups, label)));
        if (count is not null && groups.Count > count) {
            notes.Add($"Made {groups.Count} camps, not {count}, so everyone can earn XP in groups of up to {GroupRules.MaxGroupSize}.");
        }
        else if (count is not null && groups.Count < count) {
            notes.Add($"Made {groups.Count} camps, not {count}, because there aren't enough people who can earn XP together.");
        }

        var damage = groups.Select(GroupBuilder.Damage).ToList();
        if (!camps && groups.Count > 1 && damage.Max() > damage.Min() * 1.2) {
            int strongest = damage.IndexOf(damage.Max()), weakest = damage.IndexOf(damage.Min());
            notes.Add($"Not an even match for kills: Group {strongest + 1} has estimated damage {damage[strongest]:0} and Group {weakest + 1} has {damage[weakest]:0}.");
        }

        var embed = new DiscordEmbedBuilder()
            .WithTitle($"{label}s for {game.Name}")
            .WithColor(DiscordColor.CornflowerBlue)
            .WithFooter($"To adjust, reply within {GroupsReplyMinutes} minutes. Keep together: Kish + Synn. Undo: - Kish. Use the latest roster: rebuild");
        if (notes.Count > 0) embed.WithDescription(Shorten(string.Join("\n", notes), 900));

        var roster = await Database.GetRoster(game.Id);
        for (var i = 0; i < groups.Count; i++) {
            var details = camps
                ? $"levels {groups[i].Min(c => c.Level)}–{groups[i].Max(c => c.Level)}"
                : $"average level {groups[i].Average(c => c.Level):0}, damage {damage[i]:0}";
            embed.AddField($"{label} {i + 1} ({details})",
                Shorten(GroupFormatter.Describe(groups[i], roster), 1024));
        }

        if (alone.Count > 0) {
            embed.AddField("Not grouped (no spot where they'd earn XP)",
                Shorten(string.Join("\n", alone.Select(GroupFormatter.Describe)), 1024));
        }

        return new GroupsResult(embed.Build(), null, characters, names.Where(n => !found.ContainsKey(n)).ToList());
    }

    private static string Shorten(string text, int maxLength) {
        return text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";
    }

    private async Task<bool> IsRaidLeader(CommandContext ctx, int gameId) {
        var roleMappings = await Database.GetRoleMappings(gameId);
        return ctx.Member!.Roles.Any(r => roleMappings.TryGetValue(r.Id, out var status) && status == "raid-leader");
    }

    [Command("describe")]
    [Description("Shows game description.")]
    public async Task DescribeGame(CommandContext ctx) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);

            if (!hasGame || game is null) {
                ctx.TimedMessageAsync("This channel is not assigned to any game.").Forget();
                return;
            }

            var sb = new StringBuilder($"**Game: {game.Name}** (ID: {game.Id})\n");
            sb.AppendLine($"**Description:** {game.Description ?? "No description set."}");
            ctx.TimedMessageAsync(sb.ToString(), Constants.ListResponseDelay).Forget();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error DescribeGame.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !remove Synn or !remove
    [Command("remove")]
    [Description("Removes one or all of your characters for the current game.")]
    public async Task RemoveCharacter(CommandContext ctx,
        [Description("The name of the character to remove. If omitted, prompts to remove all characters.")]
        [RemainingText]
        string? name = null) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            var interactivity = ctx.Client.ServiceProvider.GetRequiredService<InteractivityExtension>();

            if (string.IsNullOrEmpty(name)) {
                var builder = new DiscordMessageBuilder()
                    .WithContent(
                        $"Are you sure you want to remove ALL your characters in game '{game!.Name}'? Type `yes` to confirm."); // Specify who to mention

                await ctx.SafeRespondAsync(builder);
                var challenge = await ctx.GetResponseAsync();

                var response =
                    await interactivity.WaitForMessageAsync(x => x.Author is not null && x.Author.Id == ctx.User.Id,
                        TimeSpan.FromSeconds(30));

                if (!response.TimedOut && response.Result.Content.ToLower() == "yes") {
                    if (challenge is not null) await challenge.DeleteAsync();
                    var count = await Database.RemoveAllCharacters(game.Id, ctx.User.Id);
                    ctx.TimedMessageAsync(
                        $"Removed all {count} characters for you in game '{game.Name}'.").Forget();
                }
                else {
                    if (challenge is not null) await challenge.DeleteAsync();
                    ctx.TimedMessageAsync("Action cancelled or timed out. No characters removed.").Forget();
                }

                await response.Result.DeleteAsync();
            }
            else {
                name = string.Join(' ', CharacterArgs.SplitWords(name));
                // Create a builder to specify mentions
                var builder = new DiscordMessageBuilder()
                    .WithContent(
                        $"Are you sure you want to remove character {name} in game '{game!.Name}'? Type `yes` to confirm."); // Specify who to mention

                await ctx.SafeRespondAsync(builder);
                var challenge = await ctx.GetResponseAsync();
                var response =
                    await interactivity.WaitForMessageAsync(x => x.Author is not null && x.Author.Id == ctx.User.Id,
                        TimeSpan.FromSeconds(30));

                if (!response.TimedOut && response.Result.Content.ToLower() == "yes") {
                    if (challenge is not null) await challenge.DeleteAsync();
                    var success = await Database.RemoveCharacter(game.Id, ctx.User.Id, name);
                    if (success) {
                        await SetRoster(ctx);
                        ctx.TimedMessageAsync(
                            $"Removed character {name} for you in game '{game.Name}'.").Forget();
                    }
                    else {
                        ctx.TimedMessageAsync($"Character {name} not found in game '{game.Name}'.").Forget();
                    }
                }
                else {
                    if (challenge is not null) await challenge.DeleteAsync();
                    ctx.TimedMessageAsync("Action cancelled or timed out. No characters removed.").Forget();
                }

                await response.Result.DeleteAsync();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error RemoveCharacter.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !list or !list Synn
    [Command("list")]
    [Description("Lists your characters or characters with a specific name for the current game.")]
    public async Task ListCharacters(CommandContext ctx,
        [Description("The name of the character to search for. If omitted, lists all your characters.")] [RemainingText]
        string? name = null) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            if (string.IsNullOrEmpty(name)) {
                var characters = await Database.GetUserCharacters(game!.Id, ctx.User.Id);
                if (characters.Count == 0) {
                    ctx.TimedMessageAsync($"You have no characters in game '{game.Name}'.").Forget();
                    return;
                }

                var characterList = string.Join("\n",
                    characters.Select(c => $"- {c.CharacterName}: {c.Class ?? " "} (Level {c.Level})"));
                ctx.TimedMessageAsync($"**Your Characters in {game.Name}:**\n{characterList}",
                    Constants.ListResponseDelay).Forget();
            }
            else {
                var characters = await Database.GetCharactersByName(game!.Id, name);
                if (characters.Count == 0) {
                    ctx.TimedMessageAsync($"No characters found named {name} in game '{game.Name}'.").Forget();
                    return;
                }

                var characterList = string.Join("\n",
                    characters.Select(c =>
                        $"- {c.CharacterName}: {c.Class ?? " "} (Level {c.Level}) [User ID: {c.UserId}]"));
                ctx.TimedMessageAsync($"**Characters named {name} in {game.Name}:**\n{characterList}",
                    Constants.ListResponseDelay).Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error ListCharacters.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !roster, !roster class, !roster class Cleric, !roster level, !roster level 10-20
    [Command("setroster")]
    [Description("Shows the guild roster with various filters and ordering for the current game.")]
    public async Task ShowRoster(CommandContext ctx) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            if (!await IsAuthorized(ctx, "leader", game!.Id)) {
                ctx.TimedMessageAsync("You must be a leader to clean the roster.").Forget();
                return;
            }

            await SetRoster(ctx);
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error ShowRoster.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !roster, !roster class, !roster class Cleric, !roster level, !roster level 10-20
    [Command("roster")]
    [Description("Shows the guild roster with various filters and ordering for the current game.")]
    public async Task ShowFilteredRoster(CommandContext ctx,
        [Description("The filter to apply (e.g., 'class', 'level').")]
        string? filter = null,
        [Description("The value for the filter (e.g., 'Cleric', '10-20').")]
        string? value = null) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            string? orderBy = null;
            string? filterClass = null;
            int? minLevel = null;
            int? maxLevel = null;

            if (filter == "class") {
                orderBy = "class";
                filterClass = value;
            }
            else if (filter == "level") {
                orderBy = "level";
                if (!string.IsNullOrEmpty(value) && value.Contains("-")) {
                    var parts = value.Split('-');
                    if (parts.Length == 2 && int.TryParse(parts[0], out int min) &&
                        int.TryParse(parts[1], out int max)) {
                        minLevel = min;
                        maxLevel = max;
                    }
                }
            }

            var roster = await Database.GetRoster(game!.Id, orderBy, filterClass, minLevel, maxLevel);
            if (roster.Count == 0) {
                ctx.TimedMessageAsync($"Roster is empty for game '{game.Name}'.").Forget();
                return;
            }

            var guild = ctx.Guild;

            var all = guild!.GetAllMembersAsync();
            var members = await all.Select(m => m).ToListAsync();

            var rosterLines = FormatRosterText(roster, members)
                .Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();

            foreach (var line in rosterLines) {
                sb.AppendLine(line);

                if (sb.Length > (1900 - $"**Guild Roster for {game.Name}".Count())) {
                    var embed = new DiscordEmbedBuilder()
                        .WithTitle($"**Guild Roster for {game.Name}")
                        .WithDescription(sb.ToString()) // Show the first 10, for example
                        .WithColor(DiscordColor.CornflowerBlue)
                        .Build();
                    var content = new DiscordMessageBuilder().AddEmbed(embed);

                    ctx.TimedMessageAsync(content, Constants.ListResponseDelay).Forget();
                    sb.Clear();
                }
            }

            if (sb.Length > 0) {
                var embed = new DiscordEmbedBuilder()
                    .WithTitle($"**Guild Roster for {game.Name}")
                    .WithDescription(sb.ToString()) // Show the first 10, for example
                    .WithColor(DiscordColor.CornflowerBlue)
                    .Build();
                var content = new DiscordMessageBuilder().AddEmbed(embed);

                ctx.TimedMessageAsync(content, Constants.ListResponseDelay).Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error ShowFilteredRoster.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !roster, !roster class, !roster class Cleric, !roster level, !roster level 10-20
    [Command("levelroster")]
    [Description("Shows the guild roster for the current game filtered by level.")]
    public async Task ShowFilteredRosterByLevel(CommandContext ctx,
        [Description("The value for the filter (e.g., '10-20').")]
        string? value = null) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            string? filterClass = null;
            int? minLevel = null;
            int? maxLevel = null;

            var orderBy = "level";
            if (!string.IsNullOrEmpty(value) && value.Contains("-")) {
                var parts = value.Split('-');
                if (parts.Length == 2 && int.TryParse(parts[0], out int min) &&
                    int.TryParse(parts[1], out int max)) {
                    minLevel = min;
                    maxLevel = max;
                }
            }

            var roster = await Database.GetRoster(game!.Id, orderBy, filterClass, minLevel, maxLevel);
            if (roster.Count == 0) {
                ctx.TimedMessageAsync($"Roster is empty for game '{game.Name}'.").Forget();
                return;
            }

            var guild = ctx.Guild;

            var all = guild!.GetAllMembersAsync();
            var members = await all.Select(m => m).ToListAsync();

            var rosterLines = FormatRosterText(roster, members)
                .Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();

            foreach (var line in rosterLines) {
                sb.AppendLine(line);

                if (sb.Length > (1900 - $"**Guild Roster for {game.Name}".Count())) {
                    var embed = new DiscordEmbedBuilder()
                        .WithTitle($"**Guild Roster for {game.Name}")
                        .WithDescription(sb.ToString()) // Show the first 10, for example
                        .WithColor(DiscordColor.CornflowerBlue)
                        .Build();
                    var content = new DiscordMessageBuilder().AddEmbed(embed);

                    ctx.TimedMessageAsync(content, Constants.ListResponseDelay).Forget();
                    sb.Clear();
                }
            }

            if (sb.Length > 0) {
                var embed = new DiscordEmbedBuilder()
                    .WithTitle($"**Guild Roster for {game.Name}")
                    .WithDescription(sb.ToString()) // Show the first 10, for example
                    .WithColor(DiscordColor.CornflowerBlue)
                    .Build();
                var content = new DiscordMessageBuilder().AddEmbed(embed);

                ctx.TimedMessageAsync(content, Constants.ListResponseDelay).Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error ShowFilteredRoster.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !roster, !roster class, !roster class Cleric, !roster level, !roster level 10-20
    [Command("classroster")]
    [Description("Shows the guild roster for the current game filtered by class.")]
    public async Task ShowFilteredRosterByClass(CommandContext ctx,
        [Description("The value for the filter (e.g., 'Cleric').")] [RemainingText]
        string? value = null) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            int? minLevel = null;
            int? maxLevel = null;

            var orderBy = "class";
            var filterClass = value;

            var roster = await Database.GetRoster(game!.Id, orderBy, filterClass, minLevel, maxLevel);
            if (roster.Count == 0) {
                ctx.TimedMessageAsync($"Roster is empty for game '{game.Name}'.").Forget();
                return;
            }

            var guild = ctx.Guild;

            var all = guild!.GetAllMembersAsync();
            var members = await all.Select(m => m).ToListAsync();

            var rosterLines = FormatRosterText(roster, members)
                .Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();

            foreach (var line in rosterLines) {
                sb.AppendLine(line);

                if (sb.Length > (1900 - $"**Guild Roster for {game.Name}".Count())) {
                    var embed = new DiscordEmbedBuilder()
                        .WithTitle($"**Guild Roster for {game.Name}")
                        .WithDescription(sb.ToString()) // Show the first 10, for example
                        .WithColor(DiscordColor.CornflowerBlue)
                        .Build();
                    var content = new DiscordMessageBuilder().AddEmbed(embed);

                    ctx.TimedMessageAsync(content, Constants.ListResponseDelay).Forget();
                    sb.Clear();
                }
            }

            if (sb.Length > 0) {
                var embed = new DiscordEmbedBuilder()
                    .WithTitle($"**Guild Roster for {game.Name}")
                    .WithDescription(sb.ToString()) // Show the first 10, for example
                    .WithColor(DiscordColor.CornflowerBlue)
                    .Build();
                var content = new DiscordMessageBuilder().AddEmbed(embed);

                ctx.TimedMessageAsync(content, Constants.ListResponseDelay).Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error ShowFilteredRoster.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    private string FormatRosterText(List<Character> roster, List<DiscordMember> members) {
        var rows = new List<string[]>();
        var columnWidths = new int[4]; // CharacterName, Class, Level, MemberServerName

        foreach (var character in roster) {
            var guildMember = members.SingleOrDefault(m => m.Id == character.UserId);
            var guildmemberLink = guildMember is not null ? guildMember.MemberServerName() : "Unknown";

            var row = new[] {
                character.CharacterName,
                character.Class ?? "",
                character.Level.ToString(),
                guildmemberLink
            };
            rows.Add(row);

            for (int i = 0; i < row.Length; i++) {
                if (row[i].Length > columnWidths[i]) {
                    columnWidths[i] = row[i].Length;
                }
            }
        }

        var sb = new StringBuilder();
        sb.Append("```");
        foreach (var row in rows) {
            for (var i = 0; i < row.Length; i++) {
                if (i < row.Length - 1) {
                    int width = columnWidths[i] + 5;
                    sb.Append(row[i].PadRight(width));
                }
                else {
                    sb.Append(row[i]);
                }
            }

            sb.AppendLine();
        }

        sb.Append("```");
        return sb.ToString();
    }

    private async Task SetRoster(CommandContext ctx) {
        var (hasGame, game) = await EnsureGame(ctx);
        if (!hasGame) return;

        var roster = await Database.GetRoster(game!.Id);
        var guild = ctx.Guild;
        var all = guild!.GetAllMembersAsync();
        var members = await all.Select(m => m).ToListAsync();

        var rosterEntries = new List<RosterEntry>();

        foreach (var character in roster) {
            var guildMember = members.SingleOrDefault(m => m.Id == character.UserId);
            var guildmemberLink = guildMember is not null ? "" + guildMember.MemberServerName() : "Unknown";
            rosterEntries.Add(new RosterEntry() {
                CharacterName = character.CharacterName, Member = guildmemberLink, Class = character.Class ?? "",
                Level = character.Level.ToString()
            });
        }

        var rosterText = FormatRosterText(roster, members);

        if (rosterEntries.Count > 100) {
            rosterText = "Roster is too large to display in a single message. See attached file.";
        }

        // Create the Excel file in a MemoryStream
        using (MemoryStream stream = ExcelHelper.CreateExcelStream(rosterEntries, "Roster")) {
            var embed = new DiscordEmbedBuilder()
                .WithTitle($"**Guild Roster for {game.Name}")
                .WithDescription(rosterText) // Show the first 10, for example
                .WithColor(DiscordColor.CornflowerBlue)
                .Build();
            var content = new DiscordMessageBuilder().AddEmbed(embed);

            var pins = await ctx.Channel.GetPinnedMessagesAsync();
            var found = false;
            foreach (var pin in pins) {
                if (!found && (pin.Content.Contains($"**Guild Roster for {game.Name}") ||
                               pin.Embeds.Any(e =>
                                   !string.IsNullOrWhiteSpace(e.Title) &&
                                   e.Title.Contains($"**Guild Roster for {game.Name}")))) {
                    found = true;
                    await pin.ModifyAsync(content);
                    await pin.UpdatePinnedMessageWithXlsxAndGeneratedTxtFile(stream, "roster.xlsx", content);
                }
                else if ((pin.Content.Contains($"**Guild Roster for {game.Name}") ||
                          pin.Embeds.Any(e =>
                              !string.IsNullOrWhiteSpace(e.Title) &&
                              e.Title.Contains($"**Guild Roster for {game.Name}")))) {
                    //we already found the pinned message and only support one pinned message with the roster
                    await pin.DeleteAsync();
                }
            }

            if (!found) {
                await ctx.SafeRespondAsync(content);
                var message = await ctx.GetResponseAsync();
                if (message is not null) {
                    await message.PinAsync(); // Then pin
                    await message.UpdatePinnedMessageWithXlsxAndGeneratedTxtFile(stream, "roster.xlsx", content);
                }
            }
        }
    }

    // !removeuser $username
    [Command("removeuser")]
    [Description("Removes all characters for a specific user in the current game. Requires leader permissions.")]
    public async Task RemoveUser(CommandContext ctx,
        [Description("The user whose characters should be removed.")]
        DiscordMember member) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            if (!await IsAuthorized(ctx, "leader", game!.Id)) {
                ctx.TimedMessageAsync("You must be a leader to remove other users' characters.").Forget();
                return;
            }

            var interactivity = ctx.Client.ServiceProvider.GetRequiredService<InteractivityExtension>();
            var builder = new DiscordMessageBuilder()
                .WithContent(
                    $"Are you sure you want to remove ALL characters in game '{game.Name}' for user '{member.MemberServerName()}'? Type `yes` to confirm."); // Specify who to mention

            await ctx.SafeRespondAsync(builder);

            var challenge = await ctx.GetResponseAsync();
            var response =
                await interactivity.WaitForMessageAsync(x => x.Author is not null && x.Author.Id == ctx.User.Id,
                    TimeSpan.FromSeconds(30));

            if (!response.TimedOut && response.Result.Content.ToLower() == "yes") {
                if (challenge is not null) await challenge.DeleteAsync();
                var count = await Database.RemoveUserCharacters(game.Id, member.Id);
                await SetRoster(ctx);
                ctx.TimedMessageAsync(
                    $"Removed all {count} characters for user {member.MemberServerName()} in game '{game.Name}'.",
                    Constants.LongResponseDelay).Forget();
            }
            else {
                if (challenge is not null) await challenge.DeleteAsync();
                ctx.TimedMessageAsync("Action cancelled or timed out. No characters removed.").Forget();
            }

            await response.Result.DeleteAsync();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error RemoveUser.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    // !cleanroster
    [Command("cleanroster")]
    [Description("Removes all characters not flagged as members in the current game. Requires leader role.")]
    public async Task CleanRoster(CommandContext ctx) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            if (!await IsAuthorized(ctx, "leader", game!.Id)) {
                ctx.TimedMessageAsync("You must be a leader to clean the roster.").Forget();
                return;
            }

            var members = ctx.Guild!.GetAllMembersAsync();
            var memberIds = await members.Select(m => m.Id).ToListAsync();

            int count = await Database.CleanRoster(game.Id, memberIds);
            await SetRoster(ctx);
            ctx.TimedMessageAsync(
                $"Cleaned roster for game '{game.Name}'. Removed {count} characters whose users are no longer members.",
                Constants.LongResponseDelay).Forget();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error CleanRoster.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }

    [Command("promote")]
    [Description("Promotes or demotes a user. Requires officer permissions.")]
    public async Task PromoteUser(CommandContext ctx,
        [Description("The user to promote or demote.")]
        DiscordMember member,
        [Description("The role to assign (member, officer, leader).")]
        string role) {
        try {
            var (hasGame, game) = await EnsureGame(ctx);
            if (!hasGame) return;

            if (!await IsAuthorized(ctx, "officer", game!.Id)) {
                ctx.TimedMessageAsync("You must be an officer to promote or demote users.").Forget();
                return;
            }

            string normalizedRole = role.ToLower();
            if (normalizedRole != "member" && normalizedRole != "officer" && normalizedRole != "leader") {
                ctx.TimedMessageAsync("Invalid role. Possible roles are: member, officer, leader.",
                    Constants.LongResponseDelay).Forget();
                return;
            }

            // Only leaders can promote to leader or demote leaders (except guild owner)
            if (normalizedRole == "leader" && !await IsAuthorized(ctx, "leader", game.Id)) {
                ctx.TimedMessageAsync("Only leaders can promote someone to leader.").Forget();
                return;
            }

            var targetStatus = await Database.GetUserStatus(ctx.Guild!.Id, member.Id);
            if (targetStatus == "leader" && !await IsAuthorized(ctx, "leader", game.Id)) {
                ctx.TimedMessageAsync("Only leaders can demote other leaders.").Forget();
                return;
            }

            bool success = await Database.SetUserStatus(ctx.Guild.Id, member.Id, normalizedRole);
            if (success) {
                await SetRoster(ctx);
                ctx.TimedMessageAsync($"Updated {member.MemberServerName()} status to {normalizedRole}.").Forget();
            }
            else {
                ctx.TimedMessageAsync($"Failed to update {member.MemberServerName()} status.").Forget();
            }
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Error PromoteUser.");
        }
        finally {
            if (ctx is TextCommandContext textCtx) {
                await textCtx.Message.SafeDeleteAsync();
            }
        }
    }
}