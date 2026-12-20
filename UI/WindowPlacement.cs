using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BudsTrayApp.UI;

/// <summary>
/// DPI-aware placement helpers for tray flyout and toast popups (primary working area, bottom-right).
/// </summary>
public static class WindowPlacement
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    public static void PlaceBottomRight(Window window, double marginDip = 12)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;

        double widthDip = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        double heightDip = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        if (double.IsNaN(widthDip) || double.IsInfinity(widthDip)) widthDip = 0;
        if (double.IsNaN(heightDip) || double.IsInfinity(heightDip)) heightDip = 0;

        var screen = System.Windows.Forms.Screen.PrimaryScreen
                     ?? System.Windows.Forms.Screen.AllScreens.FirstOrDefault();
        var hwnd = new WindowInteropHelper(window).Handle;

        if (screen == null || hwnd == IntPtr.Zero)
        {
            var area = SystemParameters.WorkArea;
            window.Left = area.Right - widthDip - marginDip;
            window.Top = area.Bottom - heightDip - marginDip;
            return;
        }

        double scale = 1.0;
        try
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi > 0) scale = dpi / 96.0;
        }
        catch (Exception ex)
        {
            // Fall back to 100% scaling if the API is unavailable.
            Debug.WriteLine($"[WindowPlacement] GetDpiForWindow failed: {ex.Message}");
        }

        var wa = screen.WorkingArea;
        var bounds = screen.Bounds;
        // With an auto-hidden taskbar Screen.WorkingArea equals the full screen; keep clear of the reveal strip.
        double autoHideOffsetDip = wa.Width >= bounds.Width && wa.Height >= bounds.Height ? 48 : 0;

        window.Left = wa.Right / scale - widthDip - marginDip;
        window.Top = wa.Bottom / scale - heightDip - marginDip - autoHideOffsetDip;
    }

    /// <summary>Hides the window from Alt+Tab and prevents it taking focus (for passive toast popups).</summary>
    public static void MakeToolWindowNoActivate(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int style = GetWindowLong(hwnd, GwlExStyle);
        style |= WsExToolWindow | WsExNoActivate;
        SetWindowLong(hwnd, GwlExStyle, style);
        RemoveDwmWindowBorder(hwnd);
    }

    /// <summary>Hides a top-level popup window from the taskbar / Alt+Tab.</summary>
    public static void MakeToolWindow(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int style = GetWindowLong(hwnd, GwlExStyle);
        style |= WsExToolWindow;
        SetWindowLong(hwnd, GwlExStyle, style);
        RemoveDwmWindowBorder(hwnd);
    }

    /// <summary>
    /// Suppresses the DWM-drawn window outline so the opaque 1px Fluent card border is the visible edge.
    /// </summary>
    private static void RemoveDwmWindowBorder(IntPtr hwnd)
    {
        int none = DwmwaColorNone;
        try
        {
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref none, sizeof(int));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WindowPlacement] clearing DWM border failed: {ex.Message}");
        }
    }
}
