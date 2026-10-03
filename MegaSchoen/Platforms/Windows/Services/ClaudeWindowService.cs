using Claude.Core;
using Claude.Core.Models;

namespace MegaSchoen.Platforms.Windows.Services;

sealed class ClaudeWindowService
{
    readonly TrayIconService _tray;
    readonly IClaudeWindowFocuser _focuser;
    readonly StateStore _store = new();
    readonly SessionLivenessVerifier _verifier = new();
    WindowToken _lastFocused = WindowToken.Null;

    public ClaudeWindowService(TrayIconService tray, IClaudeWindowFocuser focuser)
    {
        _tray = tray;
        _focuser = focuser;
    }

    public void CycleToNext(WaitingReason? filter = null)
    {
        var entries = _store.Read();
        if (entries.Count == 0)
        {
            _tray.ShowNotification("MegaSchoen", "No Claude windows waiting");
            return;
        }

        var windows = ProcessResolver.EnumerateCmdExeWindows();
        var candidates = new List<(string SessionId, WindowToken Window, DateTimeOffset NotifiedAt)>();
        var matchedSessionIds = new HashSet<string>();
        var codexSessions = new CodexSessionSource(new Claude.Core.Windows.WindowsClaudeProcessLocator(), _store).Enumerate();
        foreach (var session in codexSessions)
        {
            var reason = session.State == SessionState.AwaitingInput ? WaitingReason.AwaitingInput : WaitingReason.Working;
            if (!session.Window.IsZero && (filter is null ? reason.IsNeedy() : reason == filter))
            {
                candidates.Add((session.SessionId, session.Window, session.LastActivityUtc));
            }
        }
        foreach (var (id, entry) in entries)
        {
            if (entry.Harness == "codex")
            {
                matchedSessionIds.Add(id);
                continue;
            }
            if (!_verifier.IsStillWaiting(entry))
            {
                _store.Delete(id);
                continue;
            }

            // filter null means "any session needing attention" — Working
            // sessions live in the store now too, so they must be excluded.
            var includeInCycle = filter is null ? entry.Reason.IsNeedy() : entry.Reason == filter;

            foreach (var window in windows)
            {
                if (CwdMatches(window.WorkingDirectory, entry.Cwd))
                {
                    matchedSessionIds.Add(id);
                    if (includeInCycle)
                    {
                        candidates.Add((id, WindowToken.FromHandle(window.WindowHandle), entry.NotifiedAt));
                    }
                }
            }
        }

        foreach (var id in entries.Keys)
        {
            if (!matchedSessionIds.Contains(id))
            {
                _store.Delete(id);
            }
        }

        if (candidates.Count == 0)
        {
            _tray.ShowNotification("MegaSchoen", "No live Claude windows waiting");
            return;
        }

        candidates.Sort((a, b) => a.NotifiedAt.CompareTo(b.NotifiedAt));

        var lastIndex = candidates.FindIndex(c => c.Window == _lastFocused);
        var nextIndex = (lastIndex + 1) % candidates.Count;
        var next = candidates[nextIndex];

        _focuser.BringToFront(next.Window);
        _lastFocused = next.Window;
    }

    static bool CwdMatches(string? windowCwd, string sessionCwd) =>
        windowCwd is not null
        && string.Equals(
            windowCwd.TrimEnd('\\'),
            sessionCwd.TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);
}
