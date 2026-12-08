using System;
using System.IO;
using System.Threading.Tasks;
using MegaSchoen.Avalonia;
using MegaSchoen.Avalonia.ViewModels;

namespace MegaSchoen.Avalonia.Tests;

[TestClass]
public class SessionsMonitorStartupTests
{
    static string? _isolatedAppData;

    // Claude.Core.Paths reads LOCALAPPDATA once, so isolate before first use.
    [AssemblyInitialize]
    public static void IsolateAppData(TestContext _)
    {
        _isolatedAppData = Path.Combine(Path.GetTempPath(), "megaschoen-startup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_isolatedAppData);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", _isolatedAppData);
        Environment.SetEnvironmentVariable("MEGASCHOEN_FAKE_PROCESSES", "[]");
    }

    [AssemblyCleanup]
    public static void CleanUp()
    {
        if (_isolatedAppData is not null && Directory.Exists(_isolatedAppData))
        {
            Directory.Delete(_isolatedAppData, recursive: true);
        }
    }

    [TestMethod]
    public void AppStartup_StartsMonitorWithoutAnyWindow()
    {
        using var viewModel = SessionServices.BuildStartedSessionsViewModel(_ => Task.CompletedTask);

        Assert.IsTrue(viewModel.IsStarted);
    }

    [TestMethod]
    public void StartingAgainWhenWindowOpens_DoesNotStartASecondMonitor()
    {
        using var viewModel = SessionServices.BuildStartedSessionsViewModel(_ => Task.CompletedTask);
        var hostCountAfterStartup = viewModel.HostStatuses.Count;

        viewModel.Start();

        Assert.IsTrue(viewModel.IsStarted);
        Assert.AreEqual(hostCountAfterStartup, viewModel.HostStatuses.Count);
    }
}
