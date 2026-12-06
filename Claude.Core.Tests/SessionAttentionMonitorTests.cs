using Claude.Core.Models;
using Claude.Core.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Claude.Core.Tests;

[TestClass]
public class SessionAttentionMonitorTests
{
    static readonly TimeSpan JustUnderDelay = SessionAttentionMonitor.AwaitingInputDelay - TimeSpan.FromSeconds(1);

    readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    readonly RecordingAttentionSoundPlayer _player = new();
    readonly List<string> _logged = [];

    SessionAttentionMonitor CreateEnabledBaselined()
    {
        var monitor = new SessionAttentionMonitor(_time, _player, _logged.Add) { IsEnabled = true };
        monitor.Update([]); // baseline: empty
        return monitor;
    }

    static SessionSnapshot Session(
        string id,
        SessionState state,
        string? host = null,
        string harness = "claude",
        IReadOnlyList<SubagentSnapshot>? subagents = null) =>
        new(id, "C:/work", "", DateTimeOffset.UnixEpoch, state, null, default, null, subagents ?? [], host)
        {
            Harness = harness
        };

    [TestMethod]
    public void Permission_AlertsOnceOnEntry()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.Working)]);
        monitor.Update([Session("a", SessionState.PendingPermission)]);

        CollectionAssert.AreEqual(new[] { AttentionAlertKind.PermissionPrompt }, _player.Played.ToArray());
    }

    [TestMethod]
    public void Permission_DoesNotRepeatWhileStaying()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.PendingPermission)]);
        monitor.Update([Session("a", SessionState.PendingPermission)]);
        _time.Advance(TimeSpan.FromMinutes(10));
        monitor.Update([Session("a", SessionState.PendingPermission)]);

        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void Permission_ReentryAlertsAgain()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.PendingPermission)]);
        monitor.Update([Session("a", SessionState.Working)]);
        monitor.Update([Session("a", SessionState.PendingPermission)]);

        Assert.HasCount(2, _player.Played);
    }

    [TestMethod]
    public void AwaitingInput_SilentBeforeDelayThenAlertsExactlyOnce()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(JustUnderDelay);
        Assert.IsEmpty(_player.Played);

        _time.Advance(TimeSpan.FromSeconds(1));
        CollectionAssert.AreEqual(new[] { AttentionAlertKind.AwaitingInput }, _player.Played.ToArray());

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void AwaitingInput_ReturningToWorkingBeforeDelayCancels()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(JustUnderDelay);
        monitor.Update([Session("a", SessionState.Working)]);
        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void AwaitingInput_NewWaitRestartsFromZeroAfterInterruption()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(JustUnderDelay);
        monitor.Update([Session("a", SessionState.Working)]);
        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(JustUnderDelay);
        Assert.IsEmpty(_player.Played);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void AwaitingInput_RepeatedUpdatesDoNotRestartTheWait()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(TimeSpan.FromMinutes(2));
        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void AwaitingInput_SessionDisappearingCancels()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(JustUnderDelay);
        monitor.Update([]);
        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void AwaitingInput_EarlierWaitFiresThenLaterOne()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("a", SessionState.AwaitingInput)]);
        _time.Advance(TimeSpan.FromMinutes(1));
        monitor.Update([Session("a", SessionState.AwaitingInput), Session("b", SessionState.AwaitingInput)]);
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.HasCount(1, _player.Played);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.HasCount(2, _player.Played);
    }

    [TestMethod]
    public void Baseline_BlockedSessionsAreSilentAndStartNoWait()
    {
        using var monitor = new SessionAttentionMonitor(_time, _player, _logged.Add);
        monitor.IsEnabled = true;

        monitor.Update([
            Session("perm", SessionState.PendingPermission),
            Session("wait", SessionState.AwaitingInput)
        ]);
        _time.Advance(TimeSpan.FromMinutes(10));
        monitor.Update([
            Session("perm", SessionState.PendingPermission),
            Session("wait", SessionState.AwaitingInput)
        ]);

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void Baseline_RepeatsWhenToggleIsSwitchedBackOn()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.IsEnabled = false;
        monitor.Update([Session("a", SessionState.PendingPermission)]);

        monitor.IsEnabled = true;
        monitor.Update([Session("a", SessionState.PendingPermission)]);

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void Disabled_RaisesNothingAndHoldsNoPendingWait()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("a", SessionState.AwaitingInput)]);

        monitor.IsEnabled = false;
        _time.Advance(TimeSpan.FromMinutes(10));
        monitor.Update([Session("a", SessionState.PendingPermission)]);

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void SameSessionIdOnDifferentHostsIsTrackedSeparately()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("same", SessionState.Working), Session("same", SessionState.Working, host: "box")]);
        monitor.Update([Session("same", SessionState.Working), Session("same", SessionState.PendingPermission, host: "box")]);
        monitor.Update([Session("same", SessionState.PendingPermission), Session("same", SessionState.PendingPermission, host: "box")]);

        Assert.HasCount(2, _player.Played);
    }

    [TestMethod]
    public void SameSessionIdOnDifferentHarnessesIsTrackedSeparately()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("same", SessionState.PendingPermission, harness: "codex")]);
        monitor.Update([
            Session("same", SessionState.PendingPermission, harness: "codex"),
            Session("same", SessionState.PendingPermission)
        ]);

        Assert.HasCount(2, _player.Played);
    }

    [TestMethod]
    public void CodexSession_Alerts()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("c", SessionState.AwaitingInput, harness: "codex")]);
        _time.Advance(SessionAttentionMonitor.AwaitingInputDelay);

        CollectionAssert.AreEqual(new[] { AttentionAlertKind.AwaitingInput }, _player.Played.ToArray());
    }

    [TestMethod]
    public void SubagentNeedingPermission_AlertsBecauseTheCardShowsRollupState()
    {
        using var monitor = CreateEnabledBaselined();
        var subagent = new SubagentSnapshot("sub", "", DateTimeOffset.UnixEpoch, SessionState.PendingPermission);

        monitor.Update([Session("a", SessionState.Working)]);
        monitor.Update([Session("a", SessionState.Working, subagents: [subagent])]);

        CollectionAssert.AreEqual(new[] { AttentionAlertKind.PermissionPrompt }, _player.Played.ToArray());
    }

    [TestMethod]
    public void NonBlockedStates_NeverAlert()
    {
        using var monitor = CreateEnabledBaselined();

        foreach (var state in new[] { SessionState.Working, SessionState.Idle, SessionState.Wrapped, SessionState.Unknown })
        {
            monitor.Update([Session("a", state)]);
        }

        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void PlayerFailure_IsLoggedAndDoesNotThrow()
    {
        using var monitor = new SessionAttentionMonitor(_time, new ThrowingPlayer(), _logged.Add);
        monitor.IsEnabled = true;
        monitor.Update([]);

        monitor.Update([Session("a", SessionState.PendingPermission)]);
        monitor.Update([Session("a", SessionState.PendingPermission), Session("b", SessionState.AwaitingInput)]);
        _time.Advance(SessionAttentionMonitor.AwaitingInputDelay);

        Assert.HasCount(2, _logged);
    }

    [TestMethod]
    public void Dispose_CancelsPendingWait()
    {
        var monitor = CreateEnabledBaselined();
        monitor.Update([Session("a", SessionState.AwaitingInput)]);

        monitor.Dispose();
        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void LateConnectingHost_AlreadyBlockedSessionsAreSilent()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("l", SessionState.Working)]);

        monitor.Update([
            Session("l", SessionState.Working),
            Session("r1", SessionState.PendingPermission, host: "box"),
            Session("r2", SessionState.AwaitingInput, host: "box")
        ]);
        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void LateConnectingHost_LaterTransitionAlerts()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("r1", SessionState.Working, host: "box")]);

        monitor.Update([Session("r1", SessionState.PendingPermission, host: "box")]);

        CollectionAssert.AreEqual(new[] { AttentionAlertKind.PermissionPrompt }, _player.Played.ToArray());
    }

    [TestMethod]
    public void LateConnectingHost_NewSessionAfterItsBaselineAlerts()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("r1", SessionState.Working, host: "box")]);

        monitor.Update([Session("r1", SessionState.Working, host: "box"), Session("r2", SessionState.PendingPermission, host: "box")]);

        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void HostThatDisappearsAndReappears_IsBaselinedAgain()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("r1", SessionState.Working, host: "box")]);
        monitor.Update([]);

        monitor.Update([Session("r1", SessionState.PendingPermission, host: "box")]);

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void EmptyRemoteSnapshot_BaselinesHostSoNewPermissionAlerts()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([], ["box"]);

        monitor.Update([Session("r1", SessionState.PendingPermission, host: "box")], ["box"]);

        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void DisconnectedHost_CancelsWaitAndReconnectBaselinesAgain()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("r1", SessionState.AwaitingInput, host: "box")], ["box"]);

        monitor.DisconnectHost("box");
        _time.Advance(SessionAttentionMonitor.AwaitingInputDelay);
        Assert.IsEmpty(_player.Played);

        monitor.Update([Session("r1", SessionState.PendingPermission, host: "box")], ["box"]);
        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void RemoteHostNamedLocal_FirstBlockedRowIsBaselineNotAnAlert()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([Session("r1", SessionState.PendingPermission, host: "local")], ["local"]);
        Assert.IsEmpty(_player.Played);

        monitor.Update(
            [Session("r1", SessionState.PendingPermission, host: "local"), Session("r2", SessionState.PendingPermission, host: "local")],
            ["local"]);
        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void RemoteHostNamedLocal_DisconnectLeavesLocalSessionsTracked()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("l1", SessionState.Working), Session("r1", SessionState.Working, host: "local")], ["local"]);

        monitor.DisconnectHost("local");
        monitor.Update([Session("l1", SessionState.PendingPermission)], []);

        Assert.HasCount(1, _player.Played);
    }

    [TestMethod]
    public void CachedRowsWithoutCurrentSnapshot_DoNotAlertOrBaseline()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([], ["box"]);
        monitor.DisconnectHost("box");

        monitor.Update([Session("r1", SessionState.PendingPermission, host: "box")]);

        Assert.IsEmpty(_player.Played);
    }

    [TestMethod]
    public void SeveralPermissionEntriesInOneUpdate_PlayOnce()
    {
        using var monitor = CreateEnabledBaselined();

        monitor.Update([
            Session("a", SessionState.PendingPermission),
            Session("b", SessionState.PendingPermission),
            Session("c", SessionState.PendingPermission, host: "box")
        ]);

        CollectionAssert.AreEqual(new[] { AttentionAlertKind.PermissionPrompt }, _player.Played.ToArray());
    }

    [TestMethod]
    public void SeveralDeadlinesInOneTimerCallback_PlayOnce()
    {
        using var monitor = CreateEnabledBaselined();
        monitor.Update([Session("a", SessionState.AwaitingInput), Session("b", SessionState.AwaitingInput)]);

        _time.Advance(SessionAttentionMonitor.AwaitingInputDelay);

        CollectionAssert.AreEqual(new[] { AttentionAlertKind.AwaitingInput }, _player.Played.ToArray());
    }

    sealed class ThrowingPlayer : IAttentionSoundPlayer
    {
        public void Play(AttentionAlertKind kind) => throw new InvalidOperationException("no audio device");
    }
}
