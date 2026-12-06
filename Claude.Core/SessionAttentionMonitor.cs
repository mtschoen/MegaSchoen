using Claude.Core.Models;

namespace Claude.Core;

// Decides when a session on the dashboard has become blocked on the user and
// raises one alert for it. Fed the merged snapshot list on every dashboard
// refresh. The awaiting-input deadline is a one-shot TimeProvider timer for the
// earliest pending deadline, not a poll.
public sealed class SessionAttentionMonitor : IDisposable
{
    // A session must stay continuously awaiting input this long before it sounds,
    // so short pauses between turns stay silent.
    public static readonly TimeSpan AwaitingInputDelay = TimeSpan.FromMinutes(3);

    sealed class Tracked(SessionState state)
    {
        public SessionState State { get; set; } = state;
        public DateTimeOffset? Deadline { get; set; }
    }

    // Local sessions and remote hosts live in separate namespaces, so an SSH host
    // that happens to be named "local" never shares the local source's identity.
    const string LocalSource = "L";
    const string RemoteSourcePrefix = "R:";

    readonly TimeProvider _timeProvider;
    readonly IAttentionSoundPlayer _player;
    readonly Action<string> _log;
    readonly object _lock = new();
    readonly Dictionary<string, Tracked> _tracked = new();
    ITimer? _timer;
    bool _enabled;
    readonly HashSet<string> _baselinedHosts = new();
    bool _disposed;

    public SessionAttentionMonitor(TimeProvider timeProvider, IAttentionSoundPlayer player, Action<string>? log = null)
    {
        _timeProvider = timeProvider;
        _player = player;
        _log = log ?? Logger.Log;
    }

    public bool IsEnabled
    {
        get
        {
            lock (_lock)
            {
                return _enabled;
            }
        }
        set
        {
            lock (_lock)
            {
                if (_enabled == value)
                {
                    return;
                }

                _enabled = value;
                // Off holds nothing; on starts from a fresh baseline.
                Reset();
            }
        }
    }

    static string Source(string? host) => host is null ? LocalSource : RemoteSourcePrefix + host;

    public static string Key(SessionSnapshot snapshot) =>
        $"{Source(snapshot.Host)}|{snapshot.Harness}|{snapshot.SessionId}";

    public void Update(
        IReadOnlyList<SessionSnapshot> snapshots,
        IReadOnlyCollection<string>? hostsWithCurrentSnapshots = null,
        bool hasLocalSnapshot = true)
    {
        var alerts = new List<AttentionAlertKind>();
        lock (_lock)
        {
            if (!_enabled || _disposed)
            {
                return;
            }

            var now = _timeProvider.GetUtcNow();
            var currentHosts = hostsWithCurrentSnapshots is null
                ? snapshots.Select(snapshot => snapshot.Host).OfType<string>().Select(Source).ToHashSet()
                : hostsWithCurrentSnapshots.Select(Source).ToHashSet();
            if (hasLocalSnapshot)
            {
                currentHosts.Add(LocalSource);
            }
            var present = new HashSet<string>();
            foreach (var snapshot in snapshots)
            {
                var host = Source(snapshot.Host);
                if (!currentHosts.Contains(host))
                {
                    continue;
                }

                var key = Key(snapshot);
                present.Add(key);
                // Same state the session card shows (subagent rollup included).
                var state = snapshot.RollupState;
                if (!_tracked.TryGetValue(key, out var tracked))
                {
                    tracked = new Tracked(state);
                    _tracked[key] = tracked;
                    // A current empty snapshot establishes a host baseline too.
                    if (_baselinedHosts.Contains(host))
                    {
                        Enter(tracked, state, now, alerts);
                    }

                    continue;
                }

                if (tracked.State != state)
                {
                    tracked.Deadline = null;
                    tracked.State = state;
                    Enter(tracked, state, now, alerts);
                }
            }

            foreach (var key in _tracked.Keys.Where(key => !present.Contains(key)).ToList())
            {
                _tracked.Remove(key);
            }

            _baselinedHosts.IntersectWith(currentHosts);
            _baselinedHosts.UnionWith(currentHosts);
            Reschedule(now);
        }

        Play(alerts);
    }

    public void DisconnectHost(string host)
    {
        lock (_lock)
        {
            var source = Source(host);
            var prefix = source + "|";
            foreach (var key in _tracked.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            {
                _tracked.Remove(key);
            }

            _baselinedHosts.Remove(source);
            Reschedule(_timeProvider.GetUtcNow());
        }
    }

    static void Enter(Tracked tracked, SessionState state, DateTimeOffset now, List<AttentionAlertKind> alerts)
    {
        if (state == SessionState.PendingPermission)
        {
            AddOnce(alerts, AttentionAlertKind.PermissionPrompt);
        }
        else if (state == SessionState.AwaitingInput)
        {
            tracked.Deadline = now + AwaitingInputDelay;
        }
    }

    // One sound per kind per batch, however many sessions triggered it.
    static void AddOnce(List<AttentionAlertKind> alerts, AttentionAlertKind kind)
    {
        if (!alerts.Contains(kind))
        {
            alerts.Add(kind);
        }
    }

    void Reset()
    {
        _tracked.Clear();
        _baselinedHosts.Clear();
        _timer?.Dispose();
        _timer = null;
    }

    // Caller holds _lock. Arms one one-shot timer for the earliest deadline.
    void Reschedule(DateTimeOffset now)
    {
        _timer?.Dispose();
        _timer = null;
        DateTimeOffset? earliest = null;
        foreach (var tracked in _tracked.Values)
        {
            if (tracked.Deadline is { } deadline && (earliest is null || deadline < earliest))
            {
                earliest = deadline;
            }
        }

        if (earliest is { } next)
        {
            var due = next - now;
            _timer = _timeProvider.CreateTimer(OnTimer, null, due < TimeSpan.Zero ? TimeSpan.Zero : due, Timeout.InfiniteTimeSpan);
        }
    }

    void OnTimer(object? state)
    {
        var alerts = new List<AttentionAlertKind>();
        lock (_lock)
        {
            if (!_enabled || _disposed)
            {
                return;
            }

            var now = _timeProvider.GetUtcNow();
            foreach (var tracked in _tracked.Values)
            {
                if (tracked.Deadline is { } deadline && deadline <= now)
                {
                    tracked.Deadline = null;
                    AddOnce(alerts, AttentionAlertKind.AwaitingInput);
                }
            }

            Reschedule(now);
        }

        Play(alerts);
    }

    void Play(List<AttentionAlertKind> alerts)
    {
        foreach (var kind in alerts)
        {
            try
            {
                _player.Play(kind);
            }
            catch (Exception exception)
            {
                _log($"SessionAttentionMonitor: playing {kind} failed: {exception}");
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            Reset();
        }
    }
}
