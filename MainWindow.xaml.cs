using System;
using System.Windows;
using BudsTrayApp.UI.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace BudsTrayApp;

public partial class MainWindow : FluentWindow
{
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        // Follow the Windows light/dark theme and accent colour via WPF-UI.
        SystemThemeWatcher.Watch(this);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            base.OnClosing(e);
            return;
        }
        base.OnClosing(e);
    }

    /// <summary>Closes the dashboard for real (used by the tray Exit action).</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            Hide();
        }
        base.OnStateChanged(e);
    }

    public void ActivateWindow()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Focus();
    }
}
