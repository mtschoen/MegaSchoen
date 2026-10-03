using System.Text.Json;
using Claude.Core;
using Claude.Core.Models;
#if WINDOWS
using Claude.Core.Windows;
#endif
using Spectre.Console;

namespace AgentSessionsCLI.Commands;

static class ListCommand
{
    // Cached per CA1869: a JsonSerializerOptions instance is reusable and thread-safe
    // once configured, so it should not be reallocated on every serialize call.
    static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    public static async Task<int> Run(string[] arguments)
    {
        var options = CliOptions.Parse(arguments);
        var enumerator = BuildEnumerator();

        if (options.Json)
        {
            return EmitJsonOnce(enumerator);
        }
        if (options.JsonStream)
        {
            return await EmitJsonStream(enumerator, options).ConfigureAwait(false);
        }
        return await RunHumanMode(enumerator, options).ConfigureAwait(false);
    }

    static ActiveSessionEnumerator BuildEnumerator()
    {
        // Replay/test seams (no-ops when the env vars are unset):
        //   MEGASCHOEN_FAKE_PROCESSES → run with no real claude.exe (windowless procs)
        //   MEGASCHOEN_STATE_DIR      → isolate the needy-sessions state directory
        IClaudeProcessLocator locator;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentProcessLocator.EnvironmentVariable)))
        {
            locator = new EnvironmentProcessLocator();
        }
        else
        {
#if WINDOWS
            locator = new WindowsClaudeProcessLocator();
#else
            locator = new Claude.Core.Linux.LinuxClaudeProcessLocator();
#endif
        }

        var stateDir = Environment.GetEnvironmentVariable("MEGASCHOEN_STATE_DIR");
        var store = string.IsNullOrWhiteSpace(stateDir) ? new StateStore() : new StateStore(stateDir);
        return new ActiveSessionEnumerator([new ClaudeSessionSource(locator, store), new CodexSessionSource(locator, store)]);
    }

    static int EmitJsonOnce(ActiveSessionEnumerator enumerator)
    {
        var snapshots = enumerator.Enumerate();
        var json = JsonSerializer.Serialize(
            snapshots.Select(SnapshotDto.From).ToArray(),
            IndentedJson);
        Console.Out.Write(json);
        Console.Out.Write('\n');
        return 0;
    }

    static async Task<int> EmitJsonStream(ActiveSessionEnumerator enumerator, CliOptions options)
    {
        using var cts = new CancellationTokenSource();
        // ReSharper disable once AccessToDisposedClosure -- handler is removed in finally before cts is disposed
        void OnCancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; cts.Cancel(); }
        Console.CancelKeyPress += OnCancel;
        try
        {
            var json = new JsonSerializerOptions { WriteIndented = false };
            var ct = cts.Token;

            while (!ct.IsCancellationRequested)
            {
                var snapshots = enumerator.Enumerate();
                var serialized = JsonSerializer.Serialize(
                    snapshots.Select(SnapshotDto.From).ToArray(),
                    json);
                await Console.Out.WriteLineAsync(serialized.AsMemory(), ct).ConfigureAwait(false);
                await Console.Out.FlushAsync(ct).ConfigureAwait(false);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(options.IntervalSeconds), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            return 0;
        }
        finally
        {
            Console.CancelKeyPress -= OnCancel;
        }
    }

    static async Task<int> RunHumanMode(ActiveSessionEnumerator enumerator, CliOptions options)
    {
        // Pipe-aware: if stdout is redirected, render once and exit (NOT ANSI live).
        if (Console.IsOutputRedirected)
        {
            var snapshots = enumerator.Enumerate();
            var json = JsonSerializer.Serialize(
                snapshots.Select(SnapshotDto.From).ToArray(),
                IndentedJson);
            Console.Out.Write(json);
            Console.Out.Write('\n');
            return 0;
        }

        using var cts = new CancellationTokenSource();
        // ReSharper disable once AccessToDisposedClosure -- handler is removed in finally before cts is disposed
        void OnCancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; cts.Cancel(); }
        Console.CancelKeyPress += OnCancel;
        try
        {
            var ct = cts.Token;

            var table = BuildTable(Array.Empty<SessionSnapshot>());

            await AnsiConsole.Live(table)
                .StartAsync(async live =>
                {
                    while (!ct.IsCancellationRequested)
                    {
                        var snapshots = enumerator.Enumerate();
                        Repopulate(table, snapshots);
                        live.Refresh();
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(options.IntervalSeconds), ct).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                    }
                }).ConfigureAwait(false);

            AnsiConsole.WriteLine("Stopped.");
            return 0;
        }
        finally
        {
            Console.CancelKeyPress -= OnCancel;
        }
    }

    static Table BuildTable(IReadOnlyList<SessionSnapshot> snapshots)
    {
        var table = new Table();
        table.AddColumns("State", "Mode", "Root", "Current", "Session", "Last activity");
        Repopulate(table, snapshots);
        return table;
    }

    static void Repopulate(Table table, IReadOnlyList<SessionSnapshot> snapshots)
    {
        table.Rows.Clear();
        if (snapshots.Count == 0)
        {
            table.AddRow("[grey](no active sessions)[/]", "", "", "", "", "");
            return;
        }
        foreach (var s in snapshots)
        {
            table.AddRow(
                FormatState(s.RollupState),
                FormatMode(s.Mode),
                Markup.Escape(TruncateMiddle(s.Cwd, 40)),
                Markup.Escape(TruncateMiddle(s.CurrentCwd, 40)),
                s.SessionId.Length >= 8 ? s.SessionId[..8] : s.SessionId,
                $"{s.LastActivityUtc.ToLocalTime():HH:mm:ss}");
        }
    }

    static string FormatState(SessionState state)
    {
        var emoji = SessionStateEmoji.For(state);
        var label = state switch
        {
            SessionState.PendingPermission => "[red]PERM[/]",
            SessionState.AwaitingInput => "[yellow]INPUT[/]",
            SessionState.Working => "[green]WORK[/]",
            SessionState.Idle => "[grey]idle[/]",
            SessionState.Wrapped => "[deepskyblue1]WRAP[/]",
            _ => "[red]?[/]"
        };
        return $"{emoji} {label}";
    }

    static string FormatMode(SessionMode mode) => mode switch
    {
        SessionMode.Plan => "[blue]PLAN[/]",
        SessionMode.Build => "[green]BUILD[/]",
        SessionMode.Auto => "[purple]AUTO[/]",
        _ => "[grey]?[/]"
    };

    static string TruncateMiddle(string s, int maximum)
    {
        if (s.Length <= maximum) return s;
        var keep = (maximum - 3) / 2;
        return s[..keep] + "..." + s[^keep..];
    }
}

sealed record SnapshotDto(
    string SessionId,
    string Cwd,
    string CurrentCwd,
    string TranscriptPath,
    DateTimeOffset LastActivityUtc,
    string State,
    string RollupState,
    string Mode,
    // Glyph for the effective (rollup) status, so JSON consumers get the same
    // at-a-glance icon shown in the human table.
    string Emoji,
    string? PendingMessage,
    string? WindowTitle,
    // Claude Code's generated session title (the transcript "ai-title"), null
    // when the session has none yet.
    string? Title,
    SubagentDto[] Subagents,
    int? SshClientPort,
    string Harness)
{
    public static SnapshotDto From(SessionSnapshot snapshot) => new(
        snapshot.SessionId,
        snapshot.Cwd,
        snapshot.CurrentCwd,
        snapshot.TranscriptPath,
        snapshot.LastActivityUtc,
        snapshot.State.ToString(),
        snapshot.RollupState.ToString(),
        snapshot.Mode.ToString(),
        SessionStateEmoji.For(snapshot.RollupState),
        snapshot.PendingMessage,
        snapshot.WindowTitle,
        snapshot.Title,
        snapshot.Subagents.Select(s => new SubagentDto(s.AgentId, s.LastActivityUtc, s.State.ToString())).ToArray(),
        snapshot.SshClientPort,
        snapshot.Harness);
}

sealed record SubagentDto(string AgentId, DateTimeOffset LastActivityUtc, string State);
