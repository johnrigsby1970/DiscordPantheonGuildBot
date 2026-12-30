// See https://aka.ms/new-console-template for more information

using DSharpPlus;
using DSharpPlus.Commands;
using DSharpPlus.Commands.Processors.TextCommands;
using DSharpPlus.Commands.Processors.TextCommands.Parsing;
using DiscordPantheonGuildBot.Commands;
using DiscordPantheonGuildBot.Data;
using DSharpPlus.Commands.Processors.SlashCommands;
using DSharpPlus.Entities;
using DSharpPlus.Interactivity;
using DSharpPlus.Interactivity.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DiscordPantheonGuildBot;

internal class Program {
    private static DiscordClient? Client { get; set; }
    
    static async Task Main(string[] args) {
        var settingsReader = new SettingsReader();
        try {
            await settingsReader.ReadConfigJson();
        } catch (Exception ex) {
            Console.WriteLine($"[ERROR] Failed to load configuration: {ex.Message}");
            return;
        }

        if (string.IsNullOrWhiteSpace(settingsReader.Token) || settingsReader.Token == "<TOKEN_HERE>") {
            Console.WriteLine($"[ERROR] Failed to load configuration: Token not initialized.");
            return;
        }
        
        if (string.IsNullOrWhiteSpace(settingsReader.Prefix)) {
            Console.WriteLine($"[ERROR] Failed to load configuration: Prefix not initialized.");
            return;
        }
        
        // Before DatabaseService opens it, because that can change the tables
        DatabaseBackup.Run(DatabaseService.DefaultPath);

        var builder = DiscordClientBuilder.CreateDefault(settingsReader.Token, DiscordIntents.AllUnprivileged 
                                                                               | DiscordIntents.GuildMembers 
                                                                               | DiscordIntents.MessageContents 
                                                                               | DiscordIntents.GuildPresences)
            .ConfigureLogging(l => l.AddConsole().SetMinimumLevel(LogLevel.Debug))
            .ConfigureServices(s => s.AddSingleton(new DatabaseService()))
            .ConfigureEventHandlers
            (
                b => b.HandleGuildDownloadCompleted(GuildDownloadCompleted)
                    .HandleSessionCreated(SessionCreated)

            )
            .UseInteractivity(new InteractivityConfiguration {
                Timeout = TimeSpan.FromSeconds(30)
            })
            .UseCommands((s, e) => {
                e.CommandErrored += async (s, e) => {
                    if (e.Context is TextCommandContext textCtx) {
                        if (e.Context.Command != null && !string.IsNullOrWhiteSpace(e.Context.Command.FullName)) {
                            Console.WriteLine($"[ERROR] Command '{e.Context.Command.FullName}' failed: {e.Exception.Message}");
                        }
                        else {
                            Console.WriteLine($"[ERROR] Command failed: {e.Exception.Message}");
                        }
                        if (e.Exception.InnerException != null) {
                            Console.WriteLine($"[INNER ERROR] {e.Exception.InnerException.Message}");
                        }
                        await e.Context.TimedMessageAsync($"❌ An error occurred in Bastion Guild Manager Bot: {e.Exception.Message}", Constants.ShortResponseDelay);
                    }
                    else {
                        if (e.Context.Command != null && !string.IsNullOrWhiteSpace(e.Context.Command.FullName)) {
                            Console.WriteLine($"[ERROR] Command '{e.Context.Command.FullName}' failed: {e.Exception.Message}");
                        }
                        else {
                            Console.WriteLine($"[ERROR] Command failed: {e.Exception.Message}");
                        }
                        if (e.Exception.InnerException != null) {
                            Console.WriteLine($"[INNER ERROR] {e.Exception.InnerException.Message}");
                        }
                        await ((SlashCommandContext)e.Context).TimedMessageAsync($"❌ An error occurred in Bastion Guild Manager Bot: {e.Exception.Message}", Constants.ShortResponseDelay);
                    }
                    
                };
                
                e.AddCommands(typeof(Program).Assembly);
                // e.AddCommands(typeof(GuildCommands));
                // e.AddCommands(typeof(ConfigCommands));
                // e.AddCommands(typeof(AttendanceCommands));
                // e.AddCommands(typeof(GameCommands));
                var textProcessor = new TextCommandProcessor(new TextCommandConfiguration {
                    PrefixResolver = new DefaultPrefixResolver(true, settingsReader.Prefix, "/").ResolvePrefixAsync
                });
                e.AddProcessor(textProcessor);
                }
                , new CommandsConfiguration() 
            {
                // Setting this to false prevents D#+ from adding 
                // default processors that might conflict with your custom ones
                //DebugGuildId = 1449605058424606763 ,
                RegisterDefaultCommandProcessors = false 
            } 
                );
        
        Client = builder.Build();
        
        // We can specify a status for our bot. Let's set it to "playing" and set the activity to "with fire".
        DiscordActivity activity = new("the voices in my head", DiscordActivityType.ListeningTo);
        try {
            await Client.ConnectAsync(activity, DiscordUserStatus.Online);
        } catch (Exception ex) {
            Console.WriteLine($"[ERROR] Failed to connect: {ex.Message}");
        }
        await Task.Delay(-1); //says to keep running
    }
    
    private static Task SessionCreated(DiscordClient sender, DSharpPlus.EventArgs.SessionCreatedEventArgs e) {
        Console.WriteLine("[INFO] Bot session created!");
        return Task.CompletedTask;
    }
    
    private static Task GuildDownloadCompleted(DiscordClient sender, DSharpPlus.EventArgs.GuildDownloadCompletedEventArgs e) {
        Console.WriteLine("[INFO] Bot download complete!");
        return Task.CompletedTask;
    }
}