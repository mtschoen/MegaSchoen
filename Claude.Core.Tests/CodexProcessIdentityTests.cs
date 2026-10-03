using Claude.Core.Models;

namespace Claude.Core.Tests;

[TestClass]
public class CodexProcessIdentityTests
{
    [TestMethod]
    public void FindsNearestNativeCodexAncestorAcrossShellAndPython()
    {
        var started = new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
        var owner = new ClaudeWindow(4, WindowToken.Null, "", "/work", started, Harness: "codex");
        var ancestors = new Dictionary<uint, uint> { [1] = 2, [2] = 3, [3] = 4, [4] = 5 };
        var result = HookProcessIdentity.FindOwner(1, processId => ancestors.GetValueOrDefault(processId),
            [owner with { ProcessId = 2, Harness = "claude" }, owner, owner with { ProcessId = 5 }]);
        Assert.AreEqual(owner, result);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("cycle")]
    [DataRow("deep")]
    public void DoesNotGuessOwnerWhenAncestryIsMissingOrUnbounded(string scenario)
    {
        uint? Parent(uint processId) => scenario switch
        {
            "missing" => null,
            "cycle" => 1,
            _ => processId + 1
        };
        Assert.IsNull(HookProcessIdentity.FindOwner(1, Parent, []));
    }

    [TestMethod]
    public void LegacyHookDoesNotAcquireCodexIdentity()
    {
        var payload = new HookPayload();
        HookProcessIdentity.Capture(payload);
        Assert.IsNull(payload.ProcessId);
        Assert.AreEqual("claude", payload.Harness);
    }
}
