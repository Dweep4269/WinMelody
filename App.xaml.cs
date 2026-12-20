using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using BudsTrayApp.Core.Providers;
using BudsTrayApp.Core.Services;
using BudsTrayApp.UI;
using BudsTrayApp.UI.Tray;
using BudsTrayApp.UI.ViewModels;
using BudsTrayApp.Core.Helpers;
using Serilog;
using Wpf.Ui.Appearance;

namespace BudsTrayApp;

public partial class App : System.Windows.Application
{
    private readonly IHost _host;
    private TrayIconManager? _trayManager;
    private MainWindow? _mainWindow;
    private HoverWindow? _hoverWindow;
    private MainViewModel? _viewModel;
    private long _flyoutShownAt;
    private long _flyoutHiddenAt;

    public App()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File("WinMelody.log", rollingInterval: RollingInterval.Day)
            .CreateLogger();

        _host = Host.CreateDefaultBuilder()
            .UseServiceProviderFactory(new AutofacServiceProviderFactory())
            .UseSerilog()
            .ConfigureContainer<ContainerBuilder>(builder =>
            {
                // Register services via Autofac
                builder.RegisterType<PodManager>().As<IPodManager>().SingleInstance();
                builder.RegisterType<EarbudAssetService>().As<IEarbudAssetService>().SingleInstance();
                builder.RegisterType<BluetoothProvider>().As<IBluetoothProvider>().SingleInstance();
                builder.RegisterType<OnePlusProtocolService>().As<IOnePlusProtocolService>().SingleInstance();
                builder.RegisterType<TrayIconManager>().SingleInstance();
                builder.RegisterType<MainViewModel>().SingleInstance();
                builder.RegisterType<MainWindow>().InstancePerDependency();
                builder.RegisterType<HoverWindow>().InstancePerDependency();
            })
            .Build();

        AppSettings.Load();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Replace the bootstrap theme dictionary with the Windows light/dark theme and accent
        // before any window is created, so light mode never shows a dark first frame.
        try
        {
            ApplicationThemeManager.ApplySystemTheme(true);
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Applying the Windows system theme failed");
        }

        await _host.StartAsync();

        _trayManager = _host.Services.GetRequiredService<TrayIconManager>();
        _trayManager.ShowMainWindowRequested += TrayManager_ShowMainWindowRequested;
        _trayManager.ToggleFlyoutRequested += TrayManager_ToggleFlyoutRequested;
        _trayManager.HideFlyoutRequested += TrayManager_HideFlyoutRequested;
        _trayManager.ToggleRunAtStartupRequested += TrayManager_ToggleRunAtStartupRequested;
        _trayManager.ExitRequested += TrayManager_ExitRequested;

        _trayManager.Initialize();

        _viewModel = _host.Services.GetRequiredService<MainViewModel>();
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;

        UpdateTrayFromViewModel(_viewModel);
        _trayManager.UpdateStartupState(_viewModel.RunAtStartup);

        // Dashboard opens on launch by default; --tray starts hidden in the notification area.
        bool startInTray = e.Args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
        if (!startInTray)
            ShowDashboard();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs ev)
    {
        if (sender is not MainViewModel viewModel) return;

        if (Dispatcher.HasShutdownStarted) return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            try
            {
                if (ev.PropertyName is nameof(MainViewModel.IsConnected) or
                    nameof(MainViewModel.LeftBattery) or
                    nameof(MainViewModel.RightBattery) or
                    nameof(MainViewModel.CaseBattery) or
                    nameof(MainViewModel.CurrentAncModeText))
                {
                    UpdateTrayFromViewModel(viewModel);
                }

                if (ev.PropertyName == nameof(MainViewModel.RunAtStartup))
                {
                    _trayManager?.UpdateStartupState(viewModel.RunAtStartup);
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "ViewModel_PropertyChanged failed");
            }
        });
    }

    private void UpdateTrayFromViewModel(MainViewModel vm)
    {
        if (_trayManager == null) return;
        int maxBudBattery = Math.Max(0, Math.Max(vm.LeftBattery, vm.RightBattery));
        _trayManager.UpdateTrayIcon(
            vm.IsConnected,
            maxBudBattery,
            $"L: {vm.LeftBatteryText} | R: {vm.RightBatteryText} | C: {vm.CaseBatteryText}\nANC: {vm.CurrentAncModeText}");
    }

    private void ShowDashboard()
    {
        HideFlyout();

        if (_mainWindow == null)
        {
            _mainWindow = _host.Services.GetRequiredService<MainWindow>();
            _mainWindow.Left = -10000;
            _mainWindow.Top = -10000;
            _mainWindow.Show();
            _mainWindow.UpdateLayout();
            WindowPlacement.PlaceBottomRight(_mainWindow, 16);
            _mainWindow.ActivateWindow();
        }
        else
        {
            _mainWindow.ActivateWindow();
        }
    }

    private void TrayManager_ShowMainWindowRequested(object? sender, EventArgs e)
    {
        ShowDashboard();
    }

    private void TrayManager_ToggleFlyoutRequested(object? sender, EventArgs e)
    {
        if (_hoverWindow != null && _hoverWindow.IsOpen)
        {
            HideFlyout();
            return;
        }

        if (_hoverWindow != null && _hoverWindow.IsVisible)
        {
            // Already playing its closing animation.
            _flyoutHiddenAt = Environment.TickCount64;
            return;
        }

        // Clicking the tray icon while the flyout is open deactivates (and hides) it before MouseClick arrives;
        // treat that follow-up click as "close" rather than immediately reopening the flyout.
        if (Environment.TickCount64 - _flyoutHiddenAt < 250)
        {
            _flyoutHiddenAt = 0;
            return;
        }

        if (_mainWindow != null && _mainWindow.IsVisible)
            _mainWindow.Hide();

        ShowFlyout();
    }

    private void TrayManager_HideFlyoutRequested(object? sender, EventArgs e)
    {
        HideFlyout();
    }

    private void TrayManager_ToggleRunAtStartupRequested(object? sender, EventArgs e)
    {
        if (_viewModel != null)
            _viewModel.RunAtStartup = !_viewModel.RunAtStartup;
    }

    private void ShowFlyout()
    {
        if (_hoverWindow == null)
        {
            _hoverWindow = _host.Services.GetRequiredService<HoverWindow>();
            _hoverWindow.OpenDashboardRequested += HoverWindow_OpenDashboardRequested;
            _hoverWindow.Deactivated += HoverWindow_Deactivated;
        }

        _hoverWindow.Left = -10000;
        _hoverWindow.Top = -10000;
        _hoverWindow.Opacity = 0;
        _flyoutShownAt = Environment.TickCount64;
        _flyoutHiddenAt = 0;
        if (!_hoverWindow.IsVisible)
            _hoverWindow.Show();
        _hoverWindow.UpdateLayout();
        WindowPlacement.PlaceBottomRight(_hoverWindow, 12);
        _hoverWindow.PlayShowAnimation();
        _hoverWindow.Activate();
        _hoverWindow.Focus();
    }

    private void HideFlyout()
    {
        if (_hoverWindow != null && _hoverWindow.IsVisible)
        {
            _hoverWindow.HideWithAnimation();
            _flyoutHiddenAt = Environment.TickCount64;
        }
    }

    private void HoverWindow_OpenDashboardRequested(object? sender, EventArgs e)
    {
        HideFlyout();
        ShowDashboard();
    }

    private void HoverWindow_Deactivated(object? sender, EventArgs e)
    {
        if (_hoverWindow == null || !_hoverWindow.IsOpen) return;
        // Ignore the deactivation that can happen immediately while the flyout is still settling.
        if (Environment.TickCount64 - _flyoutShownAt < 350) return;
        HideFlyout();
    }

    private async void TrayManager_ExitRequested(object? sender, EventArgs e)
    {
        if (_hoverWindow != null && _hoverWindow.IsVisible)
            _hoverWindow.Hide();

        if (_mainWindow != null)
        {
            _mainWindow.CloseForExit();
        }

        if (_trayManager != null)
        {
            _trayManager.Dispose();
        }

        try
        {
            await _host.StopAsync();
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Host shutdown failed");
        }
        finally
        {
            _host.Dispose();
            Log.CloseAndFlush();
            Shutdown();
        }
    }
}
