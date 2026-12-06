using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Claude.Core;
using MegaSchoen.Avalonia.ViewModels;

namespace MegaSchoen.Avalonia;

public partial class MainWindow : Window
{
    readonly SessionsViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        DisplayManagerTab.IsVisible = OperatingSystem.IsWindows();

        var viewModel = new SessionsViewModel(
            SessionServices.BuildEnumerator(),
            OperatingSystem.IsLinux()
                ? new Claude.Core.Linux.LinuxClaudeWindowFocuser()
                : new NullClaudeWindowFocuser(),
            OperatingSystem.IsLinux()
                ? new Claude.Core.Linux.LinuxSshSessionWindowResolver()
                : new NullSshSessionWindowResolver(),
            text => Clipboard?.SetTextAsync(text) ?? Task.CompletedTask,
            AttentionSoundSettings.CreateDefault(),
            new ConsoleBeepAttentionSoundPlayer());
        _viewModel = viewModel;
        DataContext = viewModel;

        AutostartToggle.IsChecked = AutostartService.IsEnabled;
        AutostartToggle.IsCheckedChanged += (_, _) =>
        {
            try
            {
                AutostartService.SetEnabled(AutostartToggle.IsChecked == true);
            }
            catch (Exception exception)
            {
                Logger.Log($"MainWindow: autostart toggle failed: {exception}");
                AutostartToggle.IsChecked = AutostartService.IsEnabled;
            }
        };

        Opened += (_, _) => viewModel.Start(Paths.NeedySessionsDirectory);
        Closed += (_, _) => viewModel.Dispose();

        // Hide to tray on close; the watchers keep running so the monitor
        // stays live in the background. Explicit tray exit or a platform
        // shutdown request lets the close continue and dispose the viewmodel.
        Closing += (_, eventArguments) =>
        {
            if (Application.Current is App { Shutdown.ShouldHideWindow: true })
            {
                eventArguments.Cancel = true;
                Hide();
            }
        };
    }

    internal void StartMonitoringIfEnabled()
    {
        if (_viewModel.PlaySoundWhenSessionNeedsMe)
        {
            _viewModel.TryStart(Paths.NeedySessionsDirectory);
        }
    }
}
