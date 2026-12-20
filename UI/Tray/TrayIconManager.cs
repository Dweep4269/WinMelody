using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using BudsTrayApp.Core.Helpers;
using BudsTrayApp.Core.Services;
using Wpf.Ui.Controls;

namespace BudsTrayApp.UI.Tray;

public class TrayIconManager : IDisposable
{
    private System.Windows.Forms.NotifyIcon? _notifyIcon;
    private ContextMenu? _contextMenu;
    private Wpf.Ui.Controls.MenuItem? _startupItem;
    private readonly Dictionary<int, Icon> _batteryIcons = new();

    public event EventHandler? ShowMainWindowRequested;
    public event EventHandler? ToggleFlyoutRequested;
    public event EventHandler? HideFlyoutRequested;
    public event EventHandler? ToggleRunAtStartupRequested;
    public event EventHandler? ExitRequested;

    public void Initialize()
    {
        BuildContextMenu();

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "WinMelody\nStarting…",
            Visible = true
        };

        _notifyIcon.MouseClick += (s, ev) =>
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            if (ev.Button == System.Windows.Forms.MouseButtons.Left)
            {
                _ = dispatcher.InvokeAsync(() => ToggleFlyoutRequested?.Invoke(this, EventArgs.Empty));
            }
            else if (ev.Button == System.Windows.Forms.MouseButtons.Right)
            {
                _ = dispatcher.InvokeAsync(() =>
                {
                    if (_contextMenu != null)
                    {
                        _contextMenu.Placement = PlacementMode.MousePoint;
                        _contextMenu.IsOpen = true;
                    }
                });
            }
        };
    }

    private void BuildContextMenu()
    {
        _contextMenu = new ContextMenu
        {
            Placement = PlacementMode.MousePoint,
        };

        var openItem = new Wpf.Ui.Controls.MenuItem
        {
            Header = "Open Dashboard",
            Icon = new SymbolIcon { Symbol = SymbolRegular.AppGeneric24 }
        };
        openItem.Click += (s, ev) => ShowMainWindowRequested?.Invoke(this, EventArgs.Empty);
        _contextMenu.Items.Add(openItem);

        _contextMenu.Items.Add(new Separator());

        _startupItem = new Wpf.Ui.Controls.MenuItem
        {
            Header = "Start with Windows",
            IsCheckable = true,
            IsChecked = StartupManager.IsRunAtStartup()
        };
        _startupItem.Click += (s, ev) => ToggleRunAtStartupRequested?.Invoke(this, EventArgs.Empty);
        _contextMenu.Items.Add(_startupItem);

        _contextMenu.Items.Add(new Separator());

        var exitItem = new Wpf.Ui.Controls.MenuItem
        {
            Header = "Exit",
            Icon = new SymbolIcon { Symbol = SymbolRegular.Dismiss24 }
        };
        exitItem.Click += (s, ev) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _contextMenu.Items.Add(exitItem);
    }

    public void UpdateStartupState(bool enabled)
    {
        if (_startupItem != null)
            _startupItem.IsChecked = enabled;
    }

    public void UpdateTrayIcon(bool isConnected, int batteryPct, string textInfo)
    {
        if (_notifyIcon == null) return;

        if (isConnected)
        {
            _notifyIcon.Icon = GetBatteryIcon(batteryPct);
            var text = $"WinMelody\n{textInfo}";
            _notifyIcon.Text = text.Length > 127 ? text[..127] : text;
        }
        else
        {
            _notifyIcon.Icon = SystemIcons.Shield;
            _notifyIcon.Text = "WinMelody\nDisconnected";
        }
    }

    public void HideFlyout()
    {
        HideFlyoutRequested?.Invoke(this, EventArgs.Empty);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    private Icon GetBatteryIcon(int percentage)
    {
        int key = Math.Clamp(percentage, 0, 100);
        if (_batteryIcons.TryGetValue(key, out var cached))
            return cached;

        var created = CreateBatteryIcon(key);
        _batteryIcons[key] = created;
        return created;
    }

    private static Icon CreateBatteryIcon(int percentage)
    {
        using Bitmap bitmap = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(System.Drawing.Color.Transparent);

        bool known = percentage > 0;
        System.Drawing.Color fontColor = !known
            ? System.Drawing.Color.Gray
            : percentage <= 20 ? System.Drawing.Color.Red
            : percentage <= 50 ? System.Drawing.Color.Orange
            : System.Drawing.Color.Green;

        using var fontFamily = new FontFamily("Segoe UI");
        using var font = new Font(fontFamily, 9, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(fontColor);
        string txt = known ? percentage.ToString() : "--";
        SizeF size = g.MeasureString(txt, font);
        g.DrawString(txt, font, brush, (16 - size.Width) / 2, (16 - size.Height) / 2 + 1);

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        _startupItem = null;

        if (_contextMenu != null)
        {
            _contextMenu.IsOpen = false;
            _contextMenu = null;
        }

        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        foreach (var icon in _batteryIcons.Values)
        {
            try { icon.Dispose(); }
            catch (Exception ex) { Debug.WriteLine($"[TrayIconManager] icon dispose failed: {ex.Message}"); }
        }
        _batteryIcons.Clear();
    }
}
