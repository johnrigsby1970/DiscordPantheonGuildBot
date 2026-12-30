# Discord Pantheon Guild Bot

A comprehensive Discord bot designed for multi-game guild management, character tracking, and attendance logging. Built with C# and .NET 10 using the DSharpPlus library. Generally built around and to work with Pantheon Rise of the Fallen, this is generic enough to manage other games.

## Features

- **Multi-Game Support**: Manage multiple games within a single Discord server.
- **Guild Roster Management**: Track guild members, their status, and roles.
- **Character Tracking**: Users can register and update their characters (name, class, level).
- **Attendance Logging**: Log attendance based on online status, voice channel presence, or specific text channels.
- **Role Mapping**: Map Discord roles to internal guild statuses for authorization and management.
- **Class Configuration**: Customizable character classes per game.
- **Channel Assignment**: Assign specific Discord channels to games for contextual commands.

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- A Discord Bot Token (from the [Discord Developer Portal](https://discord.com/developers/applications))

### Installation

1. Clone the repository.
2. Navigate to the project directory: `cd DiscordPantheonGuildBot/DiscordPantheonGuildBot`
3. Update `config.json` with your bot token and desired prefix:
   ```json
   {
     "token": "YOUR_BOT_TOKEN",
     "prefix": "!"
   }
   ```
4. Build and run the project:
   ```bash
   dotnet run
   ```

## Configuration

The bot uses a SQLite database (`guildbot.db` by default) to store all data. Configuration is handled through `config.json` for basic bot settings and in-game commands for guild-specific settings. You would give rights to the bot in your DISCORD server, potentially to specific channels, but when the bot is called, it expects an assignment of one game to one channel for some most methods, outside of the configuration and setup of games and channels. 

### Backups
Each time the bot starts, it backs up the database to `%LOCALAPPDATA%\DiscordPantheonGuildBot\backups\<date>\guildbot_<time>.db`, outside the project so cleaning the build can't delete it. The folder belongs to the account the bot runs under, and the bot prints the full path when it starts. It keeps at least the newest five backups and everything from the last seven days, and deletes the rest. A database with no games isn't backed up.

To restore one:
1. Stop the bot.
2. Delete `guildbot.db-wal` and `guildbot.db-shm` if they exist. Leaving them can overwrite the restored data.
3. Copy the backup over `guildbot.db`, keeping the name `guildbot.db`.
4. Start the bot.

## Command Reference

### Guild Commands
- `!add <name> [class] [level]` - Register a character.
- `!update <name> [class] [level]` - Update character details. Allowed for the character's owner or an officer. Adds the character to your user if not found.
- `!level <name> <level>` - Update character level. Allowed for the character's owner or an officer.
- `!remove <name>` - Removes character or all characters if name not provided.
- `!list` - List characters for Discord member.
- `!setroster` - An officer level command to update a pinned roster message and associated attachments.
- `!showroster` - Display the guild roster.
- `!groups <name>, <name>, ...` - Split a list of characters into balanced groups. Allowed for officers, raid leaders and leaders. See [Group Builder](#group-builder).
- `!camps [number] <name>, <name>, ...` - Split a list of characters into groups by level, for events where groups go to separate camps. Allowed for officers, raid leaders and leaders. See [Camps](#camps).
- `!promote <member> <role>` - Promote a Discord member within the guild to a specified level, member, officer, leader.
- `!removeeuser <member>` - a leader level command to remove all characters for a Discord member.
- `!cleanroster <member>` - a leader level command to remove all characters that are not owned by a current Discord member.

### Group Builder
`!groups` splits a list of characters into balanced groups of up to 6 where everyone can earn XP. It looks up class and level from the roster. Officers, raid leaders and leaders can use it.

#### The command
- `!groups Kish, Synn, Borin, Elra, Mira` - Separate names with commas, up to 60. `!group` works too.
- `!groups Kish + Synn, Borin, Elra + Mira` - Join names with `+` to keep people together.
- `!groups Delibree (Cleric 44) + Synn, Borin, Kish` - Add a pug, or someone not on the roster, with class and level. This also overrides an out-of-date roster entry, like `Kish (47)`. It only counts for these groups and isn't saved.
- If two players have the same character name, add class and level: `Synn Cleric 45`.

#### Adjusting the groups
Whoever ran the command can reply in the channel within 5 minutes, without the `!`. The bot updates the same post.
- `Kish + Synn` keeps them together.
- `- Kish` takes Kish out of their premade, but not out of the raid.
- `Delibree (Cleric 44)` adds or corrects someone.
- `rebuild` makes the groups again with the latest classes and levels from the roster. Anyone given a class or level in the command or a reply keeps what was given.

Replies add up, and each one restarts the 5 minutes. Wait for the post to update before sending another. To remove someone from the raid, run `!groups` again without them.

#### How it decides
When goals conflict, the higher one wins:
1. Everyone earns XP.
2. Nobody is left alone, if it can be avoided.
3. Premades stay together.
4. Group sizes are even: 14 people become 5/5/4, not 6/6/2.
5. Every group has a tank and a healer.
6. Every group has crowd control.
7. Groups have similar total damage, because the group that does the most damage gets credit for a kill. A smaller group gets stronger damage dealers where possible.
8. Tanks, healers, crowd control and damage are spread evenly.

**XP rule (Monsters & Memories, used for every game for now)**
- Highest member is 15 or lower: everyone must be within 5 levels of them.
- Highest member is above 15: everyone must be at least two-thirds of their level, rounded up. A 20 can group with 14+, a 30 with 20+, and a 47 with 32+.

**Class roles**
- Tank: Fighter, Paladin, Shadow Knight, Inquisitor, Warrior, Dire Lord
- Healer: Cleric, Druid, Shaman
- Crowd control: Enchanter, Bard (Inquisitor counts here too)
- Damage: everyone else

**Damage score**

Each group shows an estimated damage score: the sum of each member's level times a share for their role. Damage counts fully, tanks 50%, crowd control 40% and healers 20%. These shares are estimates, so adjust them if groups turn out lopsided. The bot says so when the strongest group is more than 20% ahead of the weakest.

The group size, XP rule, class roles and damage shares are in `Commands/GroupRules.cs`.

#### What it reports
- Groups missing a tank, healer or crowd control, and anyone in the group who could switch to another of their characters to fill the gap.
- Anyone left out, and why.
- Premades it had to split.

It only knows class and level, not gear or skill, so treat the result as a strong first draft. Each list can have one character per player, and the groups are only as good as the levels on the roster.

### Camps
`!camps` makes groups by level, for events where each group goes to its own camp and they don't compete for kills. Use `!groups` when everyone fights the same mobs.

- `!camps 3 Kish, Synn, Borin, Elra, Mira` - Make three camps, listed from highest level to lowest. Without a number, it makes as few as possible.
- Names, `+` premades, `Delibree (Cleric 44)` and replies all work as they do for `!groups`.

When goals conflict, the higher one wins:
1. Everyone earns XP.
2. Nobody is left alone, if it can be avoided.
3. Premades stay together.
4. Every camp has at least 4 people, if possible. Beyond that, sizes don't have to match.
5. Every camp has a tank and a healer.
6. Every camp has crowd control.
7. Levels within each camp are as close as possible.

A complete camp matters more than close levels, so a high-level tank may join a lower camp that has none. Damage isn't compared.

### Game Management
- `!game create <name>` - Create a new game entry.
- `!game delete <name>` - Create a new game entry.
- `!game assignchannel` - Assign the current channel to a game.
- `!game unassignchannel` - Assign the specified or current channel to a game.
- `!game unassignallchannels <name>` - Assign the specified or current channel to a game.
- `!game listchannels <name>` - Create a new game entry.
- `!game list` - List all managed games.

### Attendance
- `!attendance log <name> <scope> [channel]` - Log attendance for a session.
- `!attendance show <name>` - View attendance for a specific session.

### Configuration
- `!config addclass <className>` - Add a character class to the current game.
- `!config maprole <role> <status>` - Map a Discord role to a guild status.

*Note: Use `!help` (if available) or explore the `Commands` folder for a full list of commands.*

## Technologies Used

- **Language**: C# 14
- **Framework**: .NET 10
- **Library**: [DSharpPlus](https://github.com/DSharpPlus/DSharpPlus)
- **Database**: SQLite (via `DatabaseService`)

## License

This project is licensed under the terms of the `LICENSE.txt` file included in the repository.
