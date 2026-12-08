using System;
using Avalonia;
using Avalonia.Controls;
using Claude.Core;
using MegaSchoen.Avalonia.ViewModels;

namespace MegaSchoen.Avalonia;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DisplayManagerTab.IsVisible = OperatingSystem.IsWindows();
    }

    public MainWindow(SessionsViewModel viewModel) : this()
    {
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

        if (!viewModel.IsStarted)
        {
            Opened += RetryMonitoring;
        }

        // Hide to tray on close; the watchers keep running so the monitor
        // stays live in the background. Explicit tray exit or a platform
        // shutdown request lets the close continue; the app lifetime's Exit disposes
        // the viewmodel.
        Closing += (_, eventArguments) =>
        {
            if (Application.Current is App { Shutdown.ShouldHideWindow: true })
            {
                eventArguments.Cancel = true;
                Hide();
            }
        };

        void RetryMonitoring(object? sender, EventArgs eventArguments)
        {
            Opened -= RetryMonitoring;
            viewModel.TryStart(Paths.NeedySessionsDirectory);
        }
    }
}
