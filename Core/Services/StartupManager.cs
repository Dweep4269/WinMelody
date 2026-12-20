using System;
using Microsoft.Win32;
using System.Reflection;
using System.Diagnostics;

namespace BudsTrayApp.Core.Services
{
    public static class StartupManager
    {
        private const string AppName = "WinMelody";

        public static bool IsRunAtStartup()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false);
                if (key != null)
                {
                    return key.GetValue(AppName) != null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to read startup registry key: {ex.Message}");
            }
            return false;
        }

        public static void SetRunAtStartup(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (key != null)
                {
                    if (enable)
                    {
                        string exePath = Assembly.GetExecutingAssembly().Location;
                        // For .NET Core/5+, Location might be the .dll, we need the .exe
                        if (exePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        {
                            exePath = exePath.Substring(0, exePath.Length - 4) + ".exe";
                        }
                        key.SetValue(AppName, $"\"{exePath}\"");
                    }
                    else
                    {
                        key.DeleteValue(AppName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to write startup registry key: {ex.Message}");
            }
        }
    }
}
