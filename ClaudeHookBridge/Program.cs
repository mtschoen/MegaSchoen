using System.Text.Json;
using Claude.Core;
using Claude.Core.Models;

namespace ClaudeHookBridge;

public static class Program
{
    public static int Main(string[] arguments)
    {
        try
        {
            if (arguments.Length == 0)
            {
                return RunHookMode();
            }

            return arguments[0] switch
            {
                "capabilities" => PrintCapabilities(),
                "status" => Commands.StatusCommand.Run(),
                "logs" => Commands.LogsCommand.Run(),
                "check" => Commands.CheckCommand.Run(),
                "resolve" => Commands.ResolveCommand.Run(),
                "install" => Commands.InstallCommand.Run(),
                _ => PrintUnknownCommand(arguments[0])
            };
        }
        catch (Exception exception)
        {
            Logger.Log($"Program.Main unhandled: {exception}");
            return 0; // hook mode must never fail Claude
        }
    }

    static int PrintCapabilities()
    {
        Console.WriteLine("""{"harnesses":["claude","codex"],"codex_notifications":1}""");
        return 0;
    }

    static int PrintUnknownCommand(string name)
    {
        Console.Error.WriteLine($"Unknown subcommand: {name}");
        Console.Error.WriteLine("Available: status, logs, check, resolve, install");
        return 1;
    }

    static int RunHookMode()
    {
        try
        {
            var stdin = Console.In.ReadToEnd();
            if (string.IsNullOrWhiteSpace(stdin))
            {
                Logger.Log("Hook mode: empty stdin");
                return 0;
            }

            // Diagnostic tee: capture the raw payload before deserialization so
            // we record exactly what Claude sent, including unmodeled fields.
            HookCapture.Capture(stdin);

            var payload = JsonSerializer.Deserialize<HookPayload>(stdin);
            if (payload is null)
            {
                Logger.Log("Hook mode: null payload after deserialization");
                return 0;
            }

            var stateDir = Environment.GetEnvironmentVariable("MEGASCHOEN_STATE_DIR");
            var store = string.IsNullOrWhiteSpace(stateDir) ? new StateStore() : new StateStore(stateDir);
            HookProcessIdentity.Capture(payload);
            var dispatcher = new HookDispatcher(store);
            dispatcher.Dispatch(payload);
            return 0;
        }
        catch (Exception exception)
        {
            Logger.Log($"RunHookMode failed: {exception.Message}");
            return 0;
        }
    }
}

