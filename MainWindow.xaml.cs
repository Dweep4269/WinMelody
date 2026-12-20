using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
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

        // Follow the Windows light/dark theme and accent colour via WPF-UI (Mica on the dashboard).
        SystemThemeWatcher.Watch(this, WindowBackdropType.Mica);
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
        SystemThemeWatcher.UnWatch(this);
        base.OnClosing(e);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            Hide();
        }
        base.OnStateChanged(e);
    }

    /// <summary>Closes the dashboard for real (used by the tray Exit action).</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    public void ActivateWindow()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Focus();
    }

    // WPF-UI 4.3 templates render the title bar caption and InfoBar dismiss buttons as icon-only
    // controls without automation names; label them once their templates are applied.
    private void WindowTitleBar_Loaded(object sender, RoutedEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(ApplyTitleBarAccessibilityNames, DispatcherPriority.Loaded);
    }

    private void ErrorInfoBar_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (ErrorInfoBar.IsVisible)
            _ = Dispatcher.InvokeAsync(ApplyInfoBarAccessibilityNames, DispatcherPriority.Loaded);
    }

    private void ApplyTitleBarAccessibilityNames()
    {
        foreach (var button in FindDescendants<System.Windows.Controls.Button>(WindowTitleBar))
        {
            if (!string.IsNullOrEmpty(AutomationProperties.GetName(button))) continue;

            switch (button.Name)
            {
                case "PART_MinimizeButton":
                    AutomationProperties.SetName(button, "Minimize WinMelody");
                    break;
                case "PART_MaximizeButton":
                    AutomationProperties.SetName(button, "Maximize or restore WinMelody");
                    break;
                case "PART_CloseButton":
                    AutomationProperties.SetName(button, "Hide WinMelody to tray");
                    break;
                case "PART_HelpButton":
                    AutomationProperties.SetName(button, "WinMelody help");
                    break;
            }
        }
    }

    private void ApplyInfoBarAccessibilityNames()
    {
        var closeButton = FindFirstDescendant<System.Windows.Controls.Button>(ErrorInfoBar);
        if (closeButton == null) return;

        if (string.IsNullOrEmpty(AutomationProperties.GetName(closeButton)))
            AutomationProperties.SetName(closeButton, "Dismiss error notification");
        if (closeButton.ToolTip == null)
            closeButton.ToolTip = "Dismiss error notification";
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed)
                yield return typed;
            foreach (var nested in FindDescendants<T>(child))
                yield return nested;
        }
    }

    private static T? FindFirstDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var item in FindDescendants<T>(root))
            return item;
        return null;
    }
}
