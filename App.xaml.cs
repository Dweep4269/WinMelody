using System;
using System.Windows;
using System.Windows.Threading;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using BudsTrayApp.Core.Providers;
using BudsTrayApp.Core.Services;
using BudsTrayApp.UI.Tray;
using BudsTrayApp.UI.ViewModels;
using BudsTrayApp.Core.Helpers;
using Serilog;

namespace BudsTrayApp;

public partial class App : System.Windows.Application
{
    private readonly IHost _host;
    private TrayIconManager? _trayManager;
    private MainWindow? _mainWindow;
    private HoverWindow? _hoverWindow;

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
        await _host.StartAsync();

        _trayManager = _host.Services.GetRequiredService<TrayIconManager>();
        _trayManager.ShowMainWindowRequested += TrayManager_ShowMainWindowRequested;
        _trayManager.ExitRequested += TrayManager_ExitRequested;

        _trayManager.Initialize();

        var viewModel = _host.Services.GetRequiredService<MainViewModel>();

        viewModel.PropertyChanged += (s, ev) =>
        {
            if (ev.PropertyName is nameof(MainViewModel.IsConnected) or
                nameof(MainViewModel.LeftBattery) or
                nameof(MainViewModel.RightBattery) or
                nameof(MainViewModel.CaseBattery) or
                nameof(MainViewModel.CurrentAncModeText))
            {
                Dispatcher.Invoke(() =>
                {
                    int maxBudBattery = Math.Max(0, Math.Max(viewModel.LeftBattery, viewModel.RightBattery));
                    string lStr = viewModel.LeftBattery >= 0 ? $"{viewModel.LeftBattery}%" : "-%";
                    string rStr = viewModel.RightBattery >= 0 ? $"{viewModel.RightBattery}%" : "-%";
                    string cStr = viewModel.CaseBattery >= 0 ? $"{viewModel.CaseBattery}%" : "-%";
                    _trayManager.UpdateTrayIcon(
                        viewModel.IsConnected,
                        maxBudBattery,
                        $"L: {lStr} | R: {rStr} | C: {cStr}\nANC: {viewModel.CurrentAncModeText}"
                    );
                });
            }
        };

        // Auto-start dashboard
        TrayManager_ShowMainWindowRequested(this, EventArgs.Empty);
    }

    private void TrayManager_ShowMainWindowRequested(object? sender, EventArgs e)
    {
        if (_mainWindow == null)
        {
            _mainWindow = _host.Services.GetRequiredService<MainWindow>();

            var area = SystemParameters.WorkArea;
            _mainWindow.Left = area.Right - _mainWindow.Width - 16;
            _mainWindow.Top = area.Bottom - _mainWindow.Height - 16;

            _mainWindow.ActivateWindow();
        }
        else
        {
            if (_mainWindow.IsVisible) _mainWindow.Hide();
            else
            {
                _mainWindow.ActivateWindow();
            }
        }
    }

    private void TrayManager_ShowHoverWindowRequested(object? sender, EventArgs e)
    {
        if (_mainWindow != null && _mainWindow.IsVisible) return;

        if (_hoverWindow == null)
        {
            _hoverWindow = _host.Services.GetRequiredService<HoverWindow>();
            _hoverWindow.Closed += (s, ev) => _hoverWindow = null;

            _hoverWindow.Show();
        }
    }

    private void TrayManager_HideHoverWindowRequested(object? sender, EventArgs e)
    {
        if (_hoverWindow != null)
        {
            _hoverWindow.Close();
            _hoverWindow = null;
        }
    }

    private async void TrayManager_ExitRequested(object? sender, EventArgs e)
    {
        TrayManager_HideHoverWindowRequested(this, EventArgs.Empty);

        if (_mainWindow != null)
        {
            _mainWindow.Close();
        }

        if (_trayManager != null)
        {
            _trayManager.Dispose();
        }

        await _host.StopAsync();
        _host.Dispose();
        Log.CloseAndFlush();

        Shutdown();
    }
}
