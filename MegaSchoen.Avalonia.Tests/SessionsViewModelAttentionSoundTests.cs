using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Claude.Core;
using Claude.Core.Models;
using Claude.Core.Remote;
using MegaSchoen.Avalonia.ViewModels;

namespace MegaSchoen.Avalonia.Tests;

[TestClass]
public sealed class SessionsViewModelAttentionSoundTests
{
    string _directory = "";
    AttentionSoundSettings _settings = null!;
    ScriptedSource _source = null!;
    RecordingPlayer _player = null!;

    [TestInitialize]
    public void Initialize()
    {
        _directory = Path.Combine(Path.GetTempPath(), "sessions-vm-" + Guid.NewGuid().ToString("N"));
        _settings = new AttentionSoundSettings(Path.Combine(_directory, "attention-sound.json"));
        _source = new ScriptedSource();
        _player = new RecordingPlayer();
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    SessionsViewModel CreateViewModel() =>
        new(
            new ActiveSessionEnumerator([_source]),
            new NullClaudeWindowFocuser(),
            new NullSshSessionWindowResolver(),
            _ => Task.CompletedTask,
            _settings,
            _player);

    [TestMethod]
    public void ToggleDefaultsToOff()
    {
        using var viewModel = CreateViewModel();

        Assert.IsFalse(viewModel.PlaySoundWhenSessionNeedsMe);
    }

    [TestMethod]
    public void TogglePersistsAndIsRestoredByANewViewModel()
    {
        using (var viewModel = CreateViewModel())
        {
            viewModel.PlaySoundWhenSessionNeedsMe = true;
        }

        using var restored = CreateViewModel();
        Assert.IsTrue(restored.PlaySoundWhenSessionNeedsMe);
    }

    [TestMethod]
    public void RefreshAlertsOnlyWhenToggleIsOnAndStateChangesAfterBaseline()
    {
        using var viewModel = CreateViewModel();
        _source.Snapshots = [Session(SessionState.Working)];
        viewModel.RefreshNow();

        viewModel.PlaySoundWhenSessionNeedsMe = true;
        _source.Snapshots = [Session(SessionState.PendingPermission)];
        viewModel.RefreshNow();
        Assert.AreEqual(1, _player.Count);

        viewModel.PlaySoundWhenSessionNeedsMe = false;
        _source.Snapshots = [Session(SessionState.Working)];
        viewModel.RefreshNow();
        _source.Snapshots = [Session(SessionState.PendingPermission)];
        viewModel.RefreshNow();
        Assert.AreEqual(1, _player.Count);

        viewModel.PlaySoundWhenSessionNeedsMe = true;
        viewModel.RefreshNow();
        Assert.AreEqual(1, _player.Count);
    }

    [TestMethod]
    [DataRow(true, 1)]
    [DataRow(false, 0)]
    public void FirstLocalPromptAfterRemoteBatchDependsOnWhetherLocalSnapshotWasLoaded(bool loaded, int expectedAlerts)
    {
        using var viewModel = CreateViewModel();
        if (loaded)
        {
            viewModel.RefreshNow();
        }

        viewModel.PlaySoundWhenSessionNeedsMe = true;
        viewModel.MergeRemote("box", []);
        _source.Snapshots = [Session(SessionState.PendingPermission)];
        viewModel.RefreshNow();

        Assert.AreEqual(expectedAlerts, _player.Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EmptyRemoteSnapshotBaselinesBeforeANewPermissionAlert(bool enabledBeforeSnapshot)
    {
        using var viewModel = CreateViewModel();
        viewModel.PlaySoundWhenSessionNeedsMe = enabledBeforeSnapshot;
        viewModel.MergeRemote("box", []);
        viewModel.PlaySoundWhenSessionNeedsMe = true;

        viewModel.MergeRemote("box", [Session(SessionState.PendingPermission, "box")]);

        Assert.AreEqual(1, _player.Count);
    }

    [TestMethod]
    public void ReconnectBaselinesCachedRemoteStateBeforeNewAlerts()
    {
        using var viewModel = CreateViewModel();
        viewModel.PlaySoundWhenSessionNeedsMe = true;
        viewModel.MergeRemote("box", [Session(SessionState.Working, "box")]);
        viewModel.MergeRemote("box", [Session(SessionState.PendingPermission, "box")]);
        Assert.AreEqual(1, _player.Count);

        viewModel.UpdateRemoteConnection(
            "box",
            new HostStatusViewModel("box"),
            RemoteConnectionState.Disconnected);
        viewModel.MergeRemote("box", [Session(SessionState.PendingPermission, "box")]);
        Assert.AreEqual(1, _player.Count);

        viewModel.MergeRemote("box", [Session(SessionState.Working, "box")]);
        viewModel.MergeRemote("box", [Session(SessionState.PendingPermission, "box")]);
        Assert.AreEqual(2, _player.Count);
    }

    [TestMethod]
    public void TryStartLogsAndReturnsFalseWhenTheWatchDirectoryCannotBeCreated()
    {
        Directory.CreateDirectory(_directory);
        var obstruction = Path.Combine(_directory, "needy-sessions");
        File.WriteAllText(obstruction, "not a directory");
        using var viewModel = CreateViewModel();

        Assert.IsFalse(viewModel.TryStart(obstruction));
    }

    static SessionSnapshot Session(SessionState state, string? host = null) =>
        new("s1", "/work", "", DateTimeOffset.UnixEpoch, state, null, default, null, [], host);

    sealed class ScriptedSource : ISessionSource
    {
        public IReadOnlyList<SessionSnapshot> Snapshots { get; set; } = [];

        public IReadOnlyList<SessionSnapshot> Enumerate() => Snapshots;
    }

    sealed class RecordingPlayer : IAttentionSoundPlayer
    {
        public int Count { get; private set; }

        public void Play(AttentionAlertKind kind) => Count++;
    }
}
