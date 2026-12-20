using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using BudsTrayApp.UI.ViewModels;

namespace BudsTrayApp;

public partial class ToastWindow : Window
{
    public ToastWindow()
    {
        InitializeComponent();
    }

    public static Task ShowConnectedAsync(string deviceName, int leftBattery, int rightBattery, int caseBattery, string? imageUri = null)
    {
        return System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            var toast = new ToastWindow();
            toast.TitleText.Text = string.IsNullOrWhiteSpace(deviceName) ? "OnePlus Buds" : deviceName;
            toast.LText.Text = leftBattery >= 0 ? $"{leftBattery}%" : "-%";
            toast.RText.Text = rightBattery >= 0 ? $"{rightBattery}%" : "-%";
            toast.CText.Text = caseBattery >= 0 ? $"{caseBattery}%" : "-%";

            if (!string.IsNullOrEmpty(imageUri))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(imageUri, UriKind.RelativeOrAbsolute);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    toast.BudsImage.Source = bmp;
                }
                catch { }
            }
            else
            {
                try
                {
                    var bmp = new BitmapImage(new Uri(MainViewModel.DefaultPlaceholderImage));
                    toast.BudsImage.Source = bmp;
                }
                catch { }
            }

            toast.Opacity = 0;
            toast.WindowStartupLocation = WindowStartupLocation.Manual;

            var area = SystemParameters.WorkArea;
            toast.Left = area.Right - toast.Width - 16;
            toast.Top = area.Bottom - toast.Height - 16;

            toast.Show();

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
            toast.BeginAnimation(OpacityProperty, fadeIn);

            await Task.Delay(3000);

            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
            fadeOut.Completed += (s, e) => toast.Close();
            toast.BeginAnimation(OpacityProperty, fadeOut);
        }).Task;
    }

    public static Task ShowDisconnectedAsync()
    {
        return System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            var toast = new ToastWindow();
            toast.ConnectedPanel.Visibility = Visibility.Collapsed;
            toast.DisconnectedPanel.Visibility = Visibility.Visible;

            toast.Opacity = 0;
            toast.WindowStartupLocation = WindowStartupLocation.Manual;

            var area = SystemParameters.WorkArea;
            toast.Left = area.Right - toast.Width - 16;
            toast.Top = area.Bottom - toast.Height - 16;

            toast.Show();

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
            toast.BeginAnimation(OpacityProperty, fadeIn);

            await Task.Delay(3000);

            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
            fadeOut.Completed += (s, e) => toast.Close();
            toast.BeginAnimation(OpacityProperty, fadeOut);
        }).Task;
    }
}
