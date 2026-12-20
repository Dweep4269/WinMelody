using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using BudsTrayApp.UI;
using BudsTrayApp.UI.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace BudsTrayApp;

/// <summary>
/// Compact Fluent tray flyout bound to <see cref="MainViewModel"/>.
/// Reused via Hide()/Show(); slides/fades in and out, hides on Escape or focus loss.
/// </summary>
public partial class HoverWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    private bool _isHiding;
    private double _restingTop;

    public event EventHandler? OpenDashboardRequested;

    public HoverWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        // Layered popup card: follow the system theme/accent without applying a DWM backdrop to a transparent window.
        SystemThemeWatcher.Watch(this, WindowBackdropType.None);
        Closing += (_, _) => SystemThemeWatcher.UnWatch(this);
    }

    /// <summary>True while the flyout is visible and not playing its closing animation.</summary>
    public bool IsOpen => IsVisible && !_isHiding;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacement.MakeToolWindow(this);
        var hwnd = new WindowInteropHelper(this).Handle;
        int cornerPref = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            HideWithAnimation();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    /// <summary>Quick Fluent-style fade + slide in (called after the window is positioned).</summary>
    public void PlayShowAnimation()
    {
        _isHiding = false;
        BeginAnimation(OpacityProperty, null);
        BeginAnimation(TopProperty, null);
        _restingTop = Top;
        double targetTop = _restingTop;
        Top = targetTop;
        Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = ease,
        });
        // Slide the whole opaque window (no transparent margin needed, so nothing clips).
        BeginAnimation(TopProperty, new DoubleAnimation(targetTop + 8, targetTop, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = ease,
        });
    }

    /// <summary>Quick fade + slide out, then hides the window for reuse.</summary>
    public void HideWithAnimation()
    {
        if (!IsVisible || _isHiding) return;
        _isHiding = true;

        double currentTop = Top;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
        fade.Completed += (s, e) =>
        {
            if (!_isHiding) return;
            _isHiding = false;
            BeginAnimation(OpacityProperty, null);
            BeginAnimation(TopProperty, null);
            Top = _restingTop;
            Hide();
            Opacity = 1;
        };
        BeginAnimation(OpacityProperty, fade);
        BeginAnimation(TopProperty, new DoubleAnimation(currentTop, currentTop + 6, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = ease,
        });
    }

    private void OpenDashboard_Click(object sender, RoutedEventArgs e)
    {
        BeginAnimation(OpacityProperty, null);
        BeginAnimation(TopProperty, null);
        _isHiding = false;
        Hide();
        OpenDashboardRequested?.Invoke(this, EventArgs.Empty);
    }
}
