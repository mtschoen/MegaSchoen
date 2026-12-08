using System.Diagnostics;

namespace Claude.Core.Remote;

public sealed class SshStreamProcess : IStreamProcess
{
    static readonly TimeSpan ExitWaitTimeout = TimeSpan.FromSeconds(1);

    readonly Process _process;
    bool _started;
    bool _disposed;

    public SshStreamProcess(string sshTarget, string remoteCli)
    {
        _process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ssh",
                // -T no pty; BatchMode so a missing key fails fast instead of prompting.
                ArgumentList =
                {
                    "-T", "-o", "BatchMode=yes", "-o", "ServerAliveInterval=15",
                    sshTarget, remoteCli, "list", "--json-stream"
                },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            }
        };
    }

    public void Start()
    {
        if (_process.Start())
        {
            _started = true;
        }
    }

    public async IAsyncEnumerable<string> ReadLinesAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string? line;
        while ((line = await _process.StandardOutput.ReadLineAsync(cancellationToken)) is not null)
        {
            yield return line;
        }
    }

    public void Kill()
    {
        if (!_started || _disposed)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }

            if (!_process.WaitForExit((int)ExitWaitTimeout.TotalMilliseconds))
            {
                Logger.Log($"SshStreamProcess: ssh child process did not exit within {ExitWaitTimeout.TotalSeconds:0.#}s.");
            }
        }
        catch (InvalidOperationException)
        {
            // Harmless: the process already exited or was never associated with an OS handle.
        }
        catch (Exception exception)
        {
            Logger.Log($"SshStreamProcess: failed to terminate ssh child process: {exception}");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            Kill();
        }
        finally
        {
            _disposed = true;
            _process.Dispose();
        }
    }
}
