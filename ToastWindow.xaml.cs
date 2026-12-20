using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using BudsTrayApp.UI;
using BudsTrayApp.UI.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace BudsTrayApp;

public partial class ToastWindow : Window
{
    public ToastWindow()
    {
        InitializeComponent();
        // Layered popup card: keep the system theme/accent in sync without applying a DWM backdrop.
        SystemThemeWatcher.Watch(this, WindowBackdropType.None);
        Closing += (_, _) => SystemThemeWatcher.UnWatch(this);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacement.MakeToolWindowNoActivate(this);
    }

    public static Task ShowConnectedAsync(string deviceName, int leftBattery, int rightBattery, int caseBattery, string? imageUri = null)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return Task.CompletedTask;

        return dispatcher.InvokeAsync<Task>(() => ShowConnectedCoreAsync(deviceName, leftBattery, rightBattery, caseBattery, imageUri))
            .Task.Unwrap();
    }

    public static Task ShowDisconnectedAsync(string? deviceName = null)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return Task.CompletedTask;

        return dispatcher.InvokeAsync<Task>(() => ShowDisconnectedCoreAsync(deviceName))
            .Task.Unwrap();
    }

    private static async Task ShowConnectedCoreAsync(string deviceName, int leftBattery, int rightBattery, int caseBattery, string? imageUri)
    {
        var toast = new ToastWindow();
        toast.TitleText.Text = string.IsNullOrWhiteSpace(deviceName) ? "WinMelody" : deviceName;
        toast.TitleText.ToolTip = toast.TitleText.Text;
        toast.LText.Text = FormatBattery(leftBattery);
        toast.RText.Text = FormatBattery(rightBattery);
        toast.CText.Text = FormatBattery(caseBattery);
        toast.BudsImage.Source = LoadImage(imageUri);

        await ShowAnimatedAsync(toast);
    }

    private static async Task ShowDisconnectedCoreAsync(string? deviceName)
    {
        var toast = new ToastWindow();
        toast.ConnectedPanel.Visibility = Visibility.Collapsed;
        toast.DisconnectedPanel.Visibility = Visibility.Visible;
        toast.DisconnectedTitleText.Text = string.IsNullOrWhiteSpace(deviceName) ? "WinMelody" : deviceName;
        toast.DisconnectedTitleText.ToolTip = toast.DisconnectedTitleText.Text;

        await ShowAnimatedAsync(toast);
    }

    private static async Task ShowAnimatedAsync(ToastWindow toast)
    {
        toast.Opacity = 0;
        toast.WindowStartupLocation = WindowStartupLocation.Manual;
        toast.Show();
        toast.UpdateLayout();
        WindowPlacement.PlaceBottomRight(toast, 12);

        double targetTop = toast.Top;
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = easeOut });
        // Slide the whole opaque window (no transparent margin needed, so nothing clips).
        toast.BeginAnimation(TopProperty, new DoubleAnimation(targetTop + 8, targetTop, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = easeOut,
        });

        await Task.Delay(3000);

        var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = easeIn };
        fadeOut.Completed += (s, e) => toast.Close();
        toast.BeginAnimation(OpacityProperty, fadeOut);
        toast.BeginAnimation(TopProperty, new DoubleAnimation(targetTop, targetTop + 6, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = easeIn,
        });
    }

    private static string FormatBattery(int value) => value >= 0 ? $"{value}%" : "—";

    private static BitmapImage? LoadImage(string? imageUri)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(imageUri))
            {
                if (Uri.TryCreate(imageUri, UriKind.Absolute, out _) || File.Exists(imageUri))
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.UriSource = new Uri(imageUri, UriKind.RelativeOrAbsolute);
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();
                    image.Freeze();
                    return image;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ToastWindow] image load failed: {ex.Message}");
        }

        try
        {
            var placeholder = new BitmapImage();
            placeholder.BeginInit();
            placeholder.UriSource = new Uri(MainViewModel.DefaultPlaceholderImage);
            placeholder.CacheOption = BitmapCacheOption.OnLoad;
            placeholder.EndInit();
            placeholder.Freeze();
            return placeholder;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ToastWindow] placeholder image load failed: {ex.Message}");
            return null;
        }
    }
}
