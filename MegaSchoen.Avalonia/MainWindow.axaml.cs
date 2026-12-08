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
    public MainWindow(SessionsViewModel viewModel)
    {
        InitializeComponent();
        DisplayManagerTab.IsVisible = OperatingSystem.IsWindows();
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

        // The app starts the viewmodel (App.OnFrameworkInitializationCompleted),
        // so a hidden launch monitors too; the window only owns disposal.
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
}
