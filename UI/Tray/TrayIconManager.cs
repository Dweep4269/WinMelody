using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BudsTrayApp.Core.Helpers;
using BudsTrayApp.Core.Services;
using Wpf.Ui.Controls;

namespace BudsTrayApp.UI.Tray;

public class TrayIconManager : IDisposable
{
    private System.Windows.Forms.NotifyIcon? _notifyIcon;
    private ContextMenu? _contextMenu;

    public event EventHandler? ShowMainWindowRequested;
    public event EventHandler? ExitRequested;

    public void Initialize()
    {
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            _contextMenu = new ContextMenu();

            var openItem = new Wpf.Ui.Controls.MenuItem
            {
                Header = "Open Dashboard",
                Icon = new SymbolIcon { Symbol = SymbolRegular.AppGeneric24 }
            };
            openItem.Click += (s, ev) => ShowMainWindowRequested?.Invoke(this, EventArgs.Empty);
            _contextMenu.Items.Add(openItem);

            _contextMenu.Items.Add(new Separator());

            var startupItem = new Wpf.Ui.Controls.MenuItem
            {
                Header = "Start with Windows",
                IsCheckable = true,
                IsChecked = StartupManager.IsRunAtStartup()
            };
            startupItem.Click += (s, ev) =>
            {
                bool newValue = !startupItem.IsChecked;
                startupItem.IsChecked = newValue;
                StartupManager.SetRunAtStartup(newValue);
            };
            _contextMenu.Items.Add(startupItem);

            _contextMenu.Items.Add(new Separator());

            var exitItem = new Wpf.Ui.Controls.MenuItem
            {
                Header = "Exit",
                Icon = new SymbolIcon { Symbol = SymbolRegular.Dismiss24 }
            };
            exitItem.Click += (s, ev) => ExitRequested?.Invoke(this, EventArgs.Empty);
            _contextMenu.Items.Add(exitItem);
        });

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "WinMelody\nStarting...",
            Visible = true
        };

        _notifyIcon.MouseClick += (s, ev) =>
        {
            if (ev.Button == System.Windows.Forms.MouseButtons.Left)
            {
                ShowMainWindowRequested?.Invoke(this, EventArgs.Empty);
            }
            else if (ev.Button == System.Windows.Forms.MouseButtons.Right)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    if (_contextMenu != null)
                    {
                        _contextMenu.IsOpen = true;
                    }
                });
            }
        };
    }

    public void UpdateTrayIcon(bool isConnected, int batteryPct, string textInfo)
    {
        if (_notifyIcon == null) return;

        if (isConnected)
        {
            _notifyIcon.Icon = CreateBatteryIcon(batteryPct);
            _notifyIcon.Text = $"WinMelody\n{textInfo}";
        }
        else
        {
            _notifyIcon.Icon = SystemIcons.Shield;
            _notifyIcon.Text = "WinMelody\nDisconnected";
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    private Icon CreateBatteryIcon(int percentage)
    {
        using (Bitmap bitmap = new Bitmap(16, 16))
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.Transparent);

            System.Drawing.Color fontColor = percentage <= 20 ? System.Drawing.Color.Red : (percentage <= 50 ? System.Drawing.Color.Orange : System.Drawing.Color.Green);

            using (var fontFamily = new System.Drawing.FontFamily("Segoe UI"))
            using (var font = new Font(fontFamily, 9, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(fontColor))
            {
                string txt = percentage.ToString();
                SizeF size = g.MeasureString(txt, font);
                g.DrawString(txt, font, brush, (16 - size.Width) / 2, (16 - size.Height) / 2 + 1);
            }

            IntPtr hIcon = bitmap.GetHicon();
            Icon icon = Icon.FromHandle(hIcon);
            DestroyIcon(hIcon);
            return icon;
        }
    }

    public void Dispose()
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
    }
}
