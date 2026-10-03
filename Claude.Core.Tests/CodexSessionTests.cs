using System.Text.Json;
using Claude.Core.Models;

namespace Claude.Core.Tests;

[TestClass]
public class CodexSessionTests
{
    string _directory = "";
    string _transcript = "";
    static readonly DateTimeOffset HookTime = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"codex-sessions-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _transcript = Path.Combine(_directory, "rollout.jsonl");
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    [TestMethod]
    [DataRow("task_complete")]
    [DataRow("turn_complete")]
    [DataRow("turn_aborted")]
    public void NativeTurnCompletionWaitsForInputWithoutEndingSession(string eventType)
    {
        File.WriteAllText(_transcript, Event(eventType));
        Assert.AreEqual(SessionState.AwaitingInput, SessionStateClassifier.Classify(Entry(WaitingReason.Working), _transcript));
    }

    [TestMethod]
    public void NativeResumedTurnOverridesOldStop()
    {
        File.WriteAllText(_transcript, Event("task_complete") + Event("task_started", "2026-10-02T12:00:02Z"));
        Assert.AreEqual(SessionState.Working, SessionStateClassifier.Classify(Entry(WaitingReason.AwaitingInput), _transcript));
    }

    [TestMethod]
    public void HookPersistsExplicitHarnessIdentity()
    {
        var store = new StateStore(Path.Combine(_directory, "state"));
        var payload = JsonSerializer.Deserialize<HookPayload>("""{"session_id":"codex-1","harness":"codex","cwd":"/work","hook_event_name":"Stop"}""")!;
        new HookDispatcher(store).Dispatch(payload);
        using var stored = JsonDocument.Parse(JsonSerializer.Serialize(store.ReadSession("codex-1")));
        Assert.IsTrue(stored.RootElement.TryGetProperty("harness", out var harness));
        Assert.AreEqual("codex", harness.GetString());
    }

    [TestMethod]
    [DataRow("function_call", null, null, SessionState.Working)]
    [DataRow("function_call_output", null, null, SessionState.Working)]
    [DataRow("custom_tool_call", null, null, SessionState.Working)]
    [DataRow("custom_tool_call_output", null, null, SessionState.Working)]
    [DataRow("message", "assistant", "commentary", SessionState.Working)]
    [DataRow("message", "assistant", "final_answer", SessionState.AwaitingInput)]
    [DataRow("message", "user", null, SessionState.Working)]
    public void NativeResponseItemsClassifyWithoutClaudeRecords(string type, string? role, string? phase, SessionState expected)
    {
        File.WriteAllText(_transcript, JsonSerializer.Serialize(new
        {
            timestamp = "2026-10-02T12:00:01Z",
            type = "response_item",
            payload = new { type, role, phase }
        }));
        Assert.AreEqual(expected, SessionStateClassifier.Classify(Entry(WaitingReason.AwaitingInput), _transcript));
    }

    [TestMethod]
    public void TailSkipsNonStateAndPartialRecordsWithinBound()
    {
        File.WriteAllText(_transcript, new string('x', 300_000) + "\n" + Event("task_complete") +
            Event("token_count") + "{partial");
        Assert.AreEqual(SessionState.AwaitingInput, SessionStateClassifier.Classify(Entry(WaitingReason.Working), _transcript));
    }

    [TestMethod]
    public void StateRecordOutsideTailCannotOverrideLatestHook()
    {
        File.WriteAllText(_transcript, Event("task_complete") + new string('x', 300_000));
        Assert.AreEqual(SessionState.Working, SessionStateClassifier.Classify(Entry(WaitingReason.Working), _transcript));
    }

    [TestMethod]
    public void MalformedNativeRecordDoesNotEraseHookState()
    {
        File.WriteAllText(_transcript, "{broken");
        Assert.AreEqual(SessionState.Working, SessionStateClassifier.Classify(Entry(WaitingReason.Working), _transcript));
    }

    [TestMethod]
    public void MissingOrOldTranscriptPreservesLatestHook()
    {
        Assert.AreEqual(SessionState.AwaitingInput, SessionStateClassifier.Classify(Entry(WaitingReason.AwaitingInput), _transcript));
        File.WriteAllText(_transcript, Event("task_started", "2026-10-02T11:00:00Z") + "[]\n");
        Assert.AreEqual(SessionState.AwaitingInput, SessionStateClassifier.Classify(Entry(WaitingReason.AwaitingInput), _transcript));
        var entry = Entry(WaitingReason.AwaitingInput);
        entry.TranscriptPath = null;
        Assert.IsTrue(new SessionLivenessVerifier().IsStillWaiting(entry));
    }

    [TestMethod]
    public void SourceUsesNativeIdentityAndRejectsPidReuseOrClaudeProcess()
    {
        var store = new StateStore(Path.Combine(_directory, "state"));
        var entry = Entry(WaitingReason.AwaitingInput);
        entry.ProcessId = 42;
        entry.ProcessStartedAt = HookTime;
        entry.Cwd = "/native/work";
        store.Upsert("codex-1", entry);
        var process = new ClaudeWindow(42, WindowToken.FromHandle(123), "terminal", entry.Cwd, HookTime, Harness: "codex");
        var locator = new ProcessFixture(process);
        var source = new CodexSessionSource(locator, store);
        store.Upsert("legacy-claude", new SessionEntry { Cwd = entry.Cwd });
        store.Upsert("codex-without-identity", new SessionEntry { Harness = "codex", Cwd = entry.Cwd });
        var snapshot = source.Enumerate().Single();
        Assert.AreEqual("codex", snapshot.Harness);
        Assert.AreEqual(SessionState.AwaitingInput, snapshot.State);
        Assert.AreEqual(process.Window, snapshot.Window);
        Assert.IsEmpty(new ClaudeSessionSource(locator, store, _directory).Enumerate());
        locator.Processes = [process with { Harness = "claude" }];
        Assert.IsEmpty(source.Enumerate());
        locator.Processes = [process with { StartTimeUtc = HookTime.AddDays(1) }];
        Assert.IsEmpty(source.Enumerate());
        locator.Processes = [];
        Assert.IsEmpty(source.Enumerate());
        locator.Processes = [process];
        new HookDispatcher(store).Dispatch(new HookPayload { SessionId = "codex-1", Harness = "codex", HookEventName = "SessionEnd" });
        Assert.IsEmpty(source.Enumerate());
    }

    [TestMethod]
    public void CodexPermissionObserverNeverCreatesHumanWait()
    {
        var store = new StateStore(Path.Combine(_directory, "state"));
        var dispatcher = new HookDispatcher(store);
        dispatcher.Dispatch(new HookPayload { SessionId = "s1", Harness = "codex", HookEventName = "PermissionRequest" });
        dispatcher.Dispatch(new HookPayload { SessionId = "s1", Harness = "codex", HookEventName = "Notification", NotificationType = "permission_prompt" });
        Assert.IsNull(store.ReadSession("s1"));
        dispatcher.Dispatch(new HookPayload { SessionId = "s1", Harness = "codex", HookEventName = "Interrupt" });
        Assert.AreEqual(WaitingReason.AwaitingInput, store.ReadSession("s1")!.Reason);
    }

    sealed class ProcessFixture(params ClaudeWindow[] processes) : IClaudeProcessLocator
    {
        public IReadOnlyList<ClaudeWindow> Processes { get; set; } = processes;
        public IReadOnlyList<ClaudeWindow> EnumerateLiveSessions() => Processes;
    }

    SessionEntry Entry(WaitingReason reason) => JsonSerializer.Deserialize<SessionEntry>(JsonSerializer.Serialize(new
    {
        harness = "codex",
        transcriptPath = _transcript,
        reason,
        notifiedAt = HookTime
    }))!;

    static string Event(string type, string timestamp = "2026-10-02T12:00:01Z") =>
        JsonSerializer.Serialize(new { timestamp, type = "event_msg", payload = new { type, turn_id = "turn-1" } }) + "\n";
}
