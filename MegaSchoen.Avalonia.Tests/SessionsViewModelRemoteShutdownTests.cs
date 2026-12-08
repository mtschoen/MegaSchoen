using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Claude.Core;
using Claude.Core.Models;
using Claude.Core.Remote;
using MegaSchoen.Avalonia.ViewModels;

namespace MegaSchoen.Avalonia.Tests;

[TestClass]
public sealed class SessionsViewModelRemoteShutdownTests
{
    const string StandInPidFileVariable = "MEGASCHOEN_TEST_SSH_STANDIN_PID_FILE";
    static readonly TimeSpan HangGuardTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan ProcessHangGuardTimeout = TimeSpan.FromMinutes(1);

    [TestMethod]
    public void DisposeCompletesCleanupForEveryActiveRemoteStream()
    {
        var previousContext = SynchronizationContext.Current;
        var queuedContext = new QueuedSynchronizationContext();
        var processes = new Dictionary<string, BlockingStreamProcess>
        {
            ["host-a"] = new(),
            ["host-b"] = new()
        };
        var hosts = new[]
        {
            new RemoteHostConfig { Name = "host-a", SshTarget = "host-a" },
            new RemoteHostConfig { Name = "host-b", SshTarget = "host-b" }
        };

        var settingsPath = Path.Combine(
            Path.GetTempPath(),
            "sessions-vm-remote-" + Guid.NewGuid().ToString("N"),
            "attention-sound.json");
        var viewModel = new SessionsViewModel(
            new ActiveSessionEnumerator([new EmptySessionSource()]),
            new NullClaudeWindowFocuser(),
            new NullSshSessionWindowResolver(),
            _ => Task.CompletedTask,
            new AttentionSoundSettings(settingsPath),
            new NullAttentionSoundPlayer());

        var disposed = false;
        SynchronizationContext.SetSynchronizationContext(queuedContext);
        try
        {
            viewModel.StartRemoteStreams(hosts, host => processes[host.Name]);

            foreach (var process in processes.Values)
            {
                Assert.IsTrue(
                    process.ReadStarted.Wait(HangGuardTimeout),
                    "Timed out waiting for fake remote stream to start reading.");
            }

            disposed = true;
            viewModel.Dispose();

            foreach (var (name, process) in processes)
            {
                Assert.IsTrue(
                    process.DisposalCompleted.IsSet,
                    $"Expected remote stream '{name}' to finish disposal before SessionsViewModel.Dispose returned.");
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
            queuedContext.Drain();
            if (!disposed)
            {
                viewModel.Dispose();
            }
            foreach (var process in processes.Values)
            {
                process.ReleaseAndDispose();
            }
            var settingsDirectory = Path.GetDirectoryName(settingsPath);
            if (settingsDirectory is not null && Directory.Exists(settingsDirectory))
            {
                Directory.Delete(settingsDirectory, recursive: true);
            }
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void TrayExitDisposalReapsParkedSshChildIssue178()
    {
        var scratch = Path.Combine(Path.GetTempPath(), "ssh-tray-exit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        CreateSshStandIn(scratch);
        var pidFile = Path.Combine(scratch, "stand-in.pid");
        var previousPath = Environment.GetEnvironmentVariable("PATH");
        var previousPidFile = Environment.GetEnvironmentVariable(StandInPidFileVariable);
        var settingsPath = Path.Combine(scratch, "attention-sound.json");
        var viewModel = new SessionsViewModel(
            new ActiveSessionEnumerator([new EmptySessionSource()]),
            new NullClaudeWindowFocuser(),
            new NullSshSessionWindowResolver(),
            _ => Task.CompletedTask,
            new AttentionSoundSettings(settingsPath),
            new NullAttentionSoundPlayer());
        Process? child = null;
        var disposed = false;
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                var scriptBytes = File.ReadAllBytes(Path.Combine(scratch, "ssh"));
                Assert.IsTrue(
                    scriptBytes.AsSpan().StartsWith("#!/bin/sh\n"u8) && Array.IndexOf(scriptBytes, (byte)'\r') < 0,
                    "Expected an LF shebang and no CR bytes in the Unix SSH stand-in.");
            }
            Environment.SetEnvironmentVariable("PATH", scratch + Path.PathSeparator + previousPath);
            Environment.SetEnvironmentVariable(StandInPidFileVariable, pidFile);
            viewModel.StartRemoteStreams(
                [new RemoteHostConfig { Name = "stand-in", SshTarget = "unused", RemoteCli = "unused" }],
                host => new SshStreamProcess(host.SshTarget, host.RemoteCli));
            var pid = WaitForStandInPid(pidFile);
            child = Process.GetProcessById(pid);
            Environment.SetEnvironmentVariable("PATH", previousPath);
            Environment.SetEnvironmentVariable(StandInPidFileVariable, previousPidFile);

            viewModel.Dispose();
            disposed = true;

            Assert.IsTrue(child.HasExited, $"SSH stand-in PID {pid} survived tray-exit disposal.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", previousPath);
            Environment.SetEnvironmentVariable(StandInPidFileVariable, previousPidFile);
            if (!disposed)
            {
                viewModel.Dispose();
            }
            if (child is not null)
            {
                if (!child.HasExited)
                {
                    child.Kill(entireProcessTree: true);
                }
                child.WaitForExit((int)ProcessHangGuardTimeout.TotalMilliseconds);
                child.Dispose();
            }
            Directory.Delete(scratch, recursive: true);
        }
    }

    static void CreateSshStandIn(string scratch)
    {
        if (!OperatingSystem.IsWindows())
        {
            var script = Path.Combine(scratch, "ssh");
            File.WriteAllText(script, """
                #!/bin/sh
                printf '[]\n'
                pid_file="$MEGASCHOEN_TEST_SSH_STANDIN_PID_FILE"
                printf '%s' "$$" > "$pid_file.tmp" && mv "$pid_file.tmp" "$pid_file" || exit 1
                exec tail -f /dev/null
                """.ReplaceLineEndings("\n"));
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return;
        }

        var source = Path.Combine(scratch, "StandIn.cs");
        var executable = Path.Combine(scratch, "ssh.exe");
        File.WriteAllText(source, $$"""
            using System;
            using System.IO;
            using System.Threading;
            static class StandIn
            {
                static void Main()
                {
                    Console.WriteLine("[]");
                    var pidFile = Environment.GetEnvironmentVariable("{{StandInPidFileVariable}}");
                    File.WriteAllText(pidFile + ".tmp", System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
                    File.Move(pidFile + ".tmp", pidFile);
                    Thread.Sleep(Timeout.Infinite);
                }
            }
            """);
        var compiler = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        using var build = Process.Start(new ProcessStartInfo
        {
            FileName = compiler,
            ArgumentList = { "/nologo", "/target:exe", "/out:" + executable, source },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        build.WaitForExit((int)ProcessHangGuardTimeout.TotalMilliseconds);
        Assert.AreEqual(0, build.ExitCode, $"Stand-in compilation failed: {build.StandardOutput.ReadToEnd()}{build.StandardError.ReadToEnd()}");
    }

    static int WaitForStandInPid(string pidFile)
    {
        using var timeout = new CancellationTokenSource(ProcessHangGuardTimeout);
        var cancellationToken = timeout.Token;
        try
        {
            return Task.Run(async () =>
            {
                while (!File.Exists(pidFile))
                {
                    await Task.Delay(50, cancellationToken);
                }
                var text = await File.ReadAllTextAsync(pidFile, cancellationToken);
                return int.Parse(text, CultureInfo.InvariantCulture);
            }, cancellationToken).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            Assert.Fail("Timed out waiting for the isolated SSH stand-in to start.");
            throw;
        }
    }

    sealed class BlockingStreamProcess : IStreamProcess
    {
        readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ManualResetEventSlim ReadStarted { get; } = new(false);
        public ManualResetEventSlim DisposalCompleted { get; } = new(false);

        public void Start() { }

        public async IAsyncEnumerable<string> ReadLinesAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            ReadStarted.Set();
            await _release.Task.WaitAsync(cancellationToken);
            yield break;
        }

        public void Kill() => _release.TrySetResult();

        public void Dispose()
        {
            _release.TrySetResult();
            DisposalCompleted.Set();
        }

        public void ReleaseAndDispose()
        {
            _release.TrySetResult();
            ReadStarted.Dispose();
            DisposalCompleted.Dispose();
        }
    }

    sealed class QueuedSynchronizationContext : SynchronizationContext
    {
        readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));

        public void Drain()
        {
            while (_queue.TryDequeue(out var item))
            {
                item.Callback(item.State);
            }
        }
    }

    sealed class EmptySessionSource : ISessionSource
    {
        public IReadOnlyList<SessionSnapshot> Enumerate() => [];
    }

    sealed class NullAttentionSoundPlayer : IAttentionSoundPlayer
    {
        public void Play(AttentionAlertKind kind) { }
    }
}
