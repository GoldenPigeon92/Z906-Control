using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.Input;
using Z906.Desktop.ViewModels;
using Z906.Desktop.Views;

namespace Z906.Desktop;

public partial class App : Application
{
    private MainWindow? _window;
    private MainViewModel? _viewModel;
    private bool _shutdownStarted;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var startInTray = desktop.Args?.Any(
                a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase)
                     || a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)) == true;

            _viewModel = new MainViewModel();
            _viewModel.HostedView = new DesktopExtrasView { DataContext = _viewModel };
            _viewModel.OpenHostedCommand = new RelayCommand(_viewModel.ToggleSettings);
            _window = new MainWindow
            {
                DataContext = _viewModel,
            };
            _viewModel.Start();

            if (startInTray)
                _window.Opened += OnInitialWindowOpened;

            desktop.MainWindow = _window;
            desktop.ShutdownRequested += OnShutdownRequested;
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (_viewModel is null || _shutdownStarted)
            return;

        _shutdownStarted = true;
        e.Cancel = true;
        _ = ShutdownAsync();
    }

    private async Task ShutdownAsync()
    {
        try
        {
            if (_viewModel is not null)
                await _viewModel.ShutdownAsync();
        }
        finally
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        }
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        try
        {
            _viewModel?.ShutdownAsync().Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // best effort during process exit
        }
    }

    private void OnInitialWindowOpened(object? sender, EventArgs e)
    {
        if (_window is null)
            return;

        _window.Opened -= OnInitialWindowOpened;
        _window.Hide();
    }

    private void OnTrayClicked(object? sender, EventArgs e) => ShowWindow();

    private void OnTrayOpen(object? sender, EventArgs e) => ShowWindow();

    private void OnTrayExit(object? sender, EventArgs e) => _window?.ForceClose();

    private void ShowWindow()
    {
        if (_window is null)
            return;

        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = WindowState.Normal;

        _window.Show();
        _window.Activate();
    }
}
