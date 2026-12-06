#if WINDOWS
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Windows.Input;
using Claude.Core;
using Claude.Core.Models;
using Claude.Core.Remote;

namespace MegaSchoen.ViewModels;

public sealed partial class SessionsPageViewModel : INotifyPropertyChanged, IDisposable
{
    readonly ActiveSessionEnumerator _enumerator;
    readonly ISshSessionWindowResolver _sshWindowResolver;
    readonly IDispatcher _dispatcher;
    readonly AttentionSoundSettings _attentionSoundSettings;
    readonly SessionAttentionMonitor _attentionMonitor;

    readonly Channel<byte> _refreshSignal =
        Channel.CreateBounded<byte>(
            new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropWrite
            });
    readonly CancellationTokenSource _cts = new();
    FileSystemWatcher? _stateWatcher;
    FileSystemWatcher? _transcriptsWatcher;
    Task? _consumerTask;

    readonly Dictionary<string, IReadOnlyList<SessionSnapshot>> _remoteByHost = new();
    readonly HashSet<string> _hostsWithCurrentSnapshots = new();
    IReadOnlyList<SessionSnapshot>? _localSnapshots;

    public ObservableCollection<SessionCardViewModel> Sessions { get; } = new();
    public ObservableCollection<HostStatusViewModel> HostStatuses { get; } = new();
    public ICommand FocusCommand { get; }
    public ICommand CopyTranscriptPathCommand { get; }
    public ICommand ToggleExpandCommand { get; }
    public ICommand RefreshCommand { get; }

    // Always-present toggle; persisted through the shared settings file.
    public bool PlaySoundWhenSessionNeedsMe
    {
        get => _attentionMonitor.IsEnabled;
        set
        {
            if (_attentionMonitor.IsEnabled == value) return;
            _attentionMonitor.IsEnabled = value;
            if (value && (_localSnapshots is not null || _hostsWithCurrentSnapshots.Count > 0))
            {
                RebuildMergedView();
            }
            _attentionSoundSettings.Save(value);
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public SessionsPageViewModel(
        ActiveSessionEnumerator enumerator,
        IClaudeWindowFocuser focuser,
        ISshSessionWindowResolver sshWindowResolver,
        IDispatcher dispatcher,
        AttentionSoundSettings attentionSoundSettings,
        IAttentionSoundPlayer attentionSoundPlayer)
    {
        _enumerator = enumerator;
        _sshWindowResolver = sshWindowResolver;
        _dispatcher = dispatcher;
        _attentionSoundSettings = attentionSoundSettings;
        _attentionMonitor = new SessionAttentionMonitor(TimeProvider.System, attentionSoundPlayer)
        {
            IsEnabled = attentionSoundSettings.Load()
        };

        FocusCommand = new Command<SessionCardViewModel>(card =>
        {
            if (card.Snapshot.Window.IsZero) return;
            focuser.BringToFront(card.Snapshot.Window);
        });
        CopyTranscriptPathCommand = new Command<SessionCardViewModel>(card => RunCommand(async () =>
        {
            var path = card.Snapshot.TranscriptPath;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                await Clipboard.Default.SetTextAsync(path);
            }
            catch (Exception exception)
            {
                Logger.Log($"SessionsPageViewModel.CopyTranscriptPath failed: {exception}");
            }
        }));
        ToggleExpandCommand = new Command<SessionCardViewModel>(card =>
            card.IsExpanded = !card.IsExpanded);
        RefreshCommand = new Command(RefreshNow);
    }

    public void Start()
    {
        if (_consumerTask is not null) return;

        Paths.EnsureNeedySessionsDirectoryExists();
        _stateWatcher = new FileSystemWatcher(Paths.NeedySessionsDirectory, "*.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        _stateWatcher.Changed += OnAnyEvent;
        _stateWatcher.Created += OnAnyEvent;
        _stateWatcher.Deleted += OnAnyEvent;
        _stateWatcher.Renamed += (_, _) => _refreshSignal.Writer.TryWrite(0);

        var projectsRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects");
        if (Directory.Exists(projectsRoot))
        {
            _transcriptsWatcher = new FileSystemWatcher(projectsRoot, "*.jsonl")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _transcriptsWatcher.Changed += OnAnyEvent;
            _transcriptsWatcher.Created += OnAnyEvent;
        }

        var loop = new SessionRefreshLoop(_refreshSignal.Reader, RefreshDispatchedAsync);
        _consumerTask = Task.Run(() => loop.RunAsync(_cts.Token));
        RefreshNow(); // initial load

        foreach (var host in RemoteHostConfig.Load())
        {
            var capturedHost = host;
            var status = new HostStatusViewModel(capturedHost.Name);
            HostStatuses.Add(status);
            var client = new RemoteSessionStreamClient(
                capturedHost.Name,
                () => new SshStreamProcess(capturedHost.SshTarget, capturedHost.RemoteCli));
            client.SnapshotReceived += snapshots =>
                _dispatcher.Dispatch(() => MergeRemote(capturedHost.Name, snapshots));
            client.ConnectionStateChanged += state =>
                _dispatcher.Dispatch(() => UpdateRemoteConnection(capturedHost.Name, status, state));
            _ = client.RunAsync(_cts.Token);
        }
    }

    void OnAnyEvent(object? sender, FileSystemEventArgs eventArguments) => _refreshSignal.Writer.TryWrite(0);

    // The per-tick refresh body driven by SessionRefreshLoop. Enumeration runs on
    // the loop's background thread; the view mutation is marshalled to the UI
    // thread. SessionRefreshLoop guards this against per-iteration faults.
    Task RefreshDispatchedAsync(CancellationToken cancellationToken)
    {
        var snapshots = _enumerator.Enumerate();
        return _dispatcher.DispatchAsync(() =>
        {
            _localSnapshots = snapshots;
            RebuildMergedView();
        });
    }

    public void RefreshNow()
    {
        // Initial load + Refresh button path. Guarded for the same reason the
        // loop is (issue #28): a transient enumeration fault must not bubble out
        // and crash the page or leave the button dead.
        try
        {
            _localSnapshots = _enumerator.Enumerate();
            RebuildMergedView();
        }
        catch (Exception exception)
        {
            Logger.Log($"SessionsPageViewModel.RefreshNow failed: {exception}");
        }
    }

    void MergeRemote(string host, IReadOnlyList<SessionSnapshot> snapshots)
    {
        _remoteByHost[host] = snapshots.Select(EnrichRemoteWindow).ToList();
        _hostsWithCurrentSnapshots.Add(host);
        RebuildMergedView();
    }

    void UpdateRemoteConnection(
        string host,
        HostStatusViewModel status,
        RemoteConnectionState state)
    {
        status.State = state;
        if (state == RemoteConnectionState.Disconnected)
        {
            _hostsWithCurrentSnapshots.Remove(host);
            _attentionMonitor.DisconnectHost(host);
        }
    }

    // For a remote session that reported an ssh client port, find the local
    // ssh/cmd window hosting it and stamp it onto the snapshot so Focus works.
    SessionSnapshot EnrichRemoteWindow(SessionSnapshot snapshot)
    {
        if (snapshot.SshClientPort is not { } port) return snapshot;
        return _sshWindowResolver.ResolveWindow(port) is { } resolved
            ? snapshot with { Window = resolved.Window, WindowTitle = resolved.Title }
            : snapshot;
    }

    void RebuildMergedView()
    {
        var merged = (_localSnapshots ?? [])
            .Concat(_remoteByHost.Values.SelectMany(list => list))
            .OrderBy(s => (int)s.RollupState)
            .ThenByDescending(s => s.LastActivityUtc)
            .ToList();

        _attentionMonitor.Update(merged, _hostsWithCurrentSnapshots, hasLocalSnapshot: _localSnapshots is not null);

        static string Key(SessionSnapshot s) => $"{s.Host ?? "local"} {s.SessionId}";

        var keep = new HashSet<string>(merged.Select(Key));
        for (var i = Sessions.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(Key(Sessions[i].Snapshot)))
            {
                Sessions.RemoveAt(i);
            }
        }

        for (var i = 0; i < merged.Count; i++)
        {
            var key = Key(merged[i]);

            // Search from i onward only: items at [0, i) are already finalized,
            // so the match (if any) is at an index >= i. Searching from 0 could
            // return a stale duplicate at an index < i, making the Move below
            // remove-then-insert past the shortened list's end and throw.
            var existingIndex = -1;
            for (var j = i; j < Sessions.Count; j++)
            {
                if (Key(Sessions[j].Snapshot) == key)
                {
                    existingIndex = j;
                    break;
                }
            }

            if (existingIndex < 0)
            {
                Sessions.Insert(i, new SessionCardViewModel(merged[i]));
            }
            else
            {
                Sessions[existingIndex].Snapshot = merged[i];
                if (existingIndex != i)
                {
                    Sessions.Move(existingIndex, i);
                }
            }
        }

        // Drop any leftover cards past the merged set (including duplicates a
        // prior crashed rebuild may have left in the collection).
        while (Sessions.Count > merged.Count)
        {
            Sessions.RemoveAt(Sessions.Count - 1);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _attentionMonitor.Dispose();
        _stateWatcher?.Dispose();
        _transcriptsWatcher?.Dispose();
        _consumerTask?.Wait(TimeSpan.FromSeconds(2));
        _cts.Dispose();
        HostStatuses.Clear();
    }

    // Fire-and-forget bridge for ICommand: MAUI's Command takes a void-returning
    // Action, so an `async () => ...` body would be an async void lambda whose
    // exceptions are lost. Route async command bodies through here so a failure
    // surfaces in the log instead of being swallowed by the dispatcher.
    static void RunCommand(Func<Task> operation) => _ = RunAndLogAsync(operation);

    static async Task RunAndLogAsync(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exception)
        {
            Logger.Log($"SessionsPageViewModel command failed: {exception}");
        }
    }
}
#endif
