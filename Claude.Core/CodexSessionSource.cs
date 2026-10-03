using Claude.Core.Models;

namespace Claude.Core;

public sealed class CodexSessionSource(IClaudeProcessLocator locator, StateStore store) : ISessionSource
{
    public IReadOnlyList<SessionSnapshot> Enumerate()
    {
        var processes = locator.EnumerateLiveSessions().Where(process => process.Harness == "codex").ToList();
        var snapshots = new List<SessionSnapshot>();
        foreach (var (sessionId, entry) in store.Read())
        {
            if (entry.Harness != "codex" || entry.ProcessId is null || entry.ProcessStartedAt is null)
            {
                continue;
            }
            var matches = processes.Where(process => process.ProcessId == entry.ProcessId
                && process.StartTimeUtc == entry.ProcessStartedAt).ToList();
            if (matches.Count != 1)
            {
                continue;
            }
            var process = matches[0];
            snapshots.Add(new SessionSnapshot(
                sessionId, entry.Cwd, entry.TranscriptPath ?? "", entry.NotifiedAt,
                CodexTranscriptReader.Classify(entry), null, process.Window, process.Title,
                Array.Empty<SubagentSnapshot>(), SshClientPort: process.SshClientPort,
                Mode: entry.Mode, Title: "Codex")
            { Harness = "codex" });
        }
        return snapshots;
    }
}
