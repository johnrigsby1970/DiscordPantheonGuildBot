# CLAUDE.md — DiscordPantheonGuildBot

## Stack & Build
- C# / .NET console application using **DSharpPlus** (v5 nightly) for prefix (text) commands and **SQLite** (plain `Microsoft.Data.Sqlite`, no ORM) for persistence.
- Build check after any edit: `dotnet build`
- Do not add NuGet packages or swap libraries without asking. Any new dependency must use a permissive license (MIT, Apache 2.0, BSD-3-Clause).

## Workspace Rules
- If `PROJECT_RULES.md` exists in this repo, follow it: @PROJECT_RULES.md

## Architecture & Authorization
- **Resource-based authorization (Owner OR Officer):** Perform permission checks inside the command handler (or a shared authorization helper), **not** solely via static `[RequireRole]` attributes, which would block non-officer character owners.
- When an officer updates another player's character, resolve the target character explicitly rather than defaulting to the invoking user's own character.
- Return clear, concise ephemeral error responses for unauthorized or invalid actions.

## SQLite Conventions
- **Preserve existing data on partial updates:** Never let `null` or omitted optional fields (such as character `Class`) overwrite existing non-null values in the database. Use `COALESCE`/conditional updates or explicit upsert logic.
- **Concurrency safety:** Keep database operations asynchronous and short-lived. Respect WAL mode, `busy_timeout`, and parameterized queries—never concatenate user input into SQL.

## Workflow Expectations
- Before editing multiple files, summarize which files are involved and present a brief plan.
- Keep diffs minimal and scoped strictly to the requested change—no unsolicited refactoring.
- Always run `dotnet build` after changes and report every modified file and why it was changed.