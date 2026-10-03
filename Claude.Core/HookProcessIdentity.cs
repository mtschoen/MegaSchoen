using Claude.Core.Models;

namespace Claude.Core;

public static class HookProcessIdentity
{
    public static void Capture(HookPayload payload)
    {
        if (payload.Harness != "codex")
        {
            return;
        }
#if WINDOWS
        var processes = ProcessResolver.EnumerateCodexCliProcesses().Select(process =>
            new ClaudeWindow(process.Pid, WindowToken.Null, "", process.WorkingDirectory, process.StartTimeUtc, Harness: "codex")).ToList();
        var owner = FindOwner((uint)Environment.ProcessId, ProcessResolver.TryGetParentPid, processes);
#else
        var proc = new Linux.ProcFileSystem();
        var processes = new Linux.LinuxClaudeProcessLocator(proc).EnumerateLiveSessions();
        var owner = FindOwner((uint)Environment.ProcessId, processId => (uint?)proc.ReadParentPid((int)processId), processes);
#endif
        payload.ProcessId = owner?.ProcessId;
        payload.ProcessStartedAt = owner?.StartTimeUtc;
    }

    internal static ClaudeWindow? FindOwner(uint processId, Func<uint, uint?> getParent, IReadOnlyList<ClaudeWindow> processes)
    {
        var visited = new HashSet<uint>();
        for (var depth = 0; depth < 16; depth++)
        {
            if (getParent(processId) is not { } parent || parent == 0 || !visited.Add(parent))
            {
                return null;
            }
            processId = parent;
            foreach (var process in processes)
            {
                if (process.ProcessId == processId && process.Harness == "codex")
                {
                    return process;
                }
            }
        }
        return null;
    }
}
