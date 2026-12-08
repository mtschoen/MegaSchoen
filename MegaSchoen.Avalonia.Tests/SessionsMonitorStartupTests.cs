using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Claude.Core;
using MegaSchoen.Avalonia.ViewModels;

namespace MegaSchoen.Avalonia.Tests;

[TestClass]
[DoNotParallelize]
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
        Environment.SetEnvironmentVariable("MEGASCHOEN_PROFILE_DATA_DIRECTORY", Path.Combine(_isolatedAppData, "profiles"));
        Environment.SetEnvironmentVariable("MEGASCHOEN_STATE_DIR", Path.Combine(_isolatedAppData, "state"));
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
    public async Task HiddenStartupAndFirstShowUseOneWatcher()
    {
        // Avalonia's headless session isolates the dispatcher from other control tests.
        await using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessDesktopApp));
        await session.Dispatch(VerifyStartup, CancellationToken.None);
    }

    [TestMethod]
    public async Task ExitBeforeFirstShowDisposesMonitor()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessDesktopApp));
        await session.Dispatch(VerifyExitBeforeFirstShow, CancellationToken.None);
    }

    static void VerifyExitBeforeFirstShow()
    {
        var app = Assert.IsInstanceOfType<App>(Application.Current);
        using var lifetime = Assert.IsInstanceOfType<ClassicDesktopStyleApplicationLifetime>(app.ApplicationLifetime);
        var window = app.SessionWindow;
        Assert.IsNotNull(window);
        Assert.IsFalse(window.IsVisible);
        var viewModel = Assert.IsInstanceOfType<SessionsViewModel>(window.DataContext);
        var watcher = viewModel.StateWatcher;
        Assert.IsNotNull(watcher);
        Assert.IsTrue(watcher.EnableRaisingEvents);

        lifetime.Shutdown();

        Assert.IsFalse(window.IsVisible);
        Assert.IsFalse(watcher.EnableRaisingEvents);
    }

    static void VerifyStartup()
    {
        var app = Assert.IsInstanceOfType<App>(Application.Current);
        using var lifetime = Assert.IsInstanceOfType<ClassicDesktopStyleApplicationLifetime>(app.ApplicationLifetime);
        try
        {
            VerifyHiddenStartup(app);
            VerifyFirstOpenRetriesMonitoring();
        }
        finally
        {
            lifetime.Shutdown();
        }
    }

    static void VerifyHiddenStartup(App app)
    {
        var window = app.SessionWindow;
        Assert.IsNotNull(window);
        try
        {
            var viewModel = Assert.IsInstanceOfType<SessionsViewModel>(window.DataContext);
            Assert.IsFalse(window.IsVisible);
            var watcher = viewModel.StateWatcher;
            Assert.IsNotNull(watcher);
            Assert.IsTrue(watcher.EnableRaisingEvents);

            app.ShowMainWindow();

            Assert.IsTrue(window.IsVisible);
            Assert.AreSame(watcher, viewModel.StateWatcher);
            Assert.IsTrue(watcher.EnableRaisingEvents);
        }
        finally
        {
            app.Shutdown.RequestShutdown();
            window.Close();
        }
    }

    static void VerifyFirstOpenRetriesMonitoring()
    {
        var path = Paths.NeedySessionsDirectory;
        Directory.Delete(path);
        File.WriteAllText(path, "blocks watcher creation");
        var viewModel = SessionServices.BuildStartedSessionsViewModel(_ => Task.CompletedTask);
        var window = new MainWindow(viewModel);
        try
        {
            Assert.IsNull(viewModel.StateWatcher);
            File.Delete(path);

            window.Show();

            var watcher = viewModel.StateWatcher;
            Assert.IsNotNull(watcher);
            Assert.IsTrue(watcher.EnableRaisingEvents);
        }
        finally
        {
            window.Close();
            viewModel.Dispose();
        }
    }

    sealed class HeadlessDesktopApp : App
    {
        public override void RegisterServices()
        {
            ApplicationLifetime = new ClassicDesktopStyleApplicationLifetime { Args = ["--hidden"] };
            base.RegisterServices();
        }
    }
}
