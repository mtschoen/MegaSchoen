using Claude.Core.Linux;
using Claude.Core.Models;

namespace Claude.Core.Tests.Linux;

[TestClass]
public class LinuxClaudeProcessLocatorTests
{
    sealed class FakeProc : IProcFileSystem
    {
        public long BootTimeEpochSeconds => 1_000_000;
        public long ClockTicksPerSecond => 100;
        public Dictionary<int, (string comm, string? cwd, long ticks)> Procs = new();
        public Dictionary<int, string?> Environs = new();
        public IEnumerable<int> EnumeratePids() => Procs.Keys;
        public string? ReadComm(int pid) => Procs.TryGetValue(pid, out var p) ? p.comm : null;
        public string? ReadCwd(int pid) => Procs.TryGetValue(pid, out var p) ? p.cwd : null;
        public long? ReadStartTicks(int pid) => Procs.TryGetValue(pid, out var p) ? p.ticks : null;
        public string? ReadEnviron(int pid) => Environs.TryGetValue(pid, out var e) ? e : null;
        public Func<int, int?> ParentLookup = _ => null;
        public int? ReadParentPid(int pid) => ParentLookup(pid);
        public string? ReadNetTcp() => null;
        public string? ReadNetTcp6() => null;
        public int? FindPidOwningSocketInode(long inode) => null;
        public string? ReadCmdlineFirstLine(int pid) => null;
    }

    [TestMethod]
    [DataRow("claude")]
    [DataRow("codex")]
    public void EnumerateWindows_ReturnsOnlyNativeHarness_WithCwdAndStartTime(string harness)
    {
        var fake = new FakeProc();
        fake.Procs[2572000] = (harness, "/home/example/pr-crew", 200);          // start = 1_000_000 + 2s
        fake.Procs[2680058] = ("bash", "/home/example/git-wizard", 300);          // child shell — must be excluded
        fake.Procs[999] = ("claude", null, 100);                             // no cwd — must be excluded

        var sut = new LinuxClaudeProcessLocator(fake);
        var windows = sut.EnumerateLiveSessions();

        Assert.HasCount(1, windows);
        var w = windows[0];
        Assert.AreEqual("/home/example/pr-crew", w.WorkingDirectory);
        Assert.AreEqual((uint)2572000, w.ProcessId);
        Assert.AreEqual(harness, w.Harness);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(1_000_002), w.StartTimeUtc);
        // On Linux the token carries the claude PID for the KWin-based focuser.
        Assert.IsFalse(w.Window.IsZero);
        Assert.AreEqual(WindowToken.FromHandle(2572000), w.Window);
    }

    [TestMethod]
    public void EnumerateWindows_PopulatesSshClientPort_FromEnviron()
    {
        var fake = new FakeProc();
        fake.Procs[4242] = ("claude", "/home/example/site", 200);
        fake.Environs[4242] = "PATH=/usr/bin\0SSH_CONNECTION=10.0.0.5 51000 10.0.0.9 22\0";

        var windows = new LinuxClaudeProcessLocator(fake).EnumerateLiveSessions();

        Assert.HasCount(1, windows);
        Assert.AreEqual(51000, windows[0].SshClientPort);
    }

    [TestMethod]
    public void EnumerateWindows_NoSshConnection_LeavesPortNull()
    {
        var fake = new FakeProc();
        fake.Procs[4243] = ("claude", "/home/example/site", 200);
        fake.Environs[4243] = "PATH=/usr/bin\0HOME=/home/example\0";

        var windows = new LinuxClaudeProcessLocator(fake).EnumerateLiveSessions();

        Assert.HasCount(1, windows);
        Assert.IsNull(windows[0].SshClientPort);
    }
}
