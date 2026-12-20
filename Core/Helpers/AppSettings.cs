using System;
using System.IO;
using System.Text.Json;

namespace BudsTrayApp.Core.Helpers
{
    public class SettingsData
    {
        public string? LastSelectedDeviceId { get; set; }
    }

    public static class AppSettings
    {
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WinMelody", "settings.json");

        public static SettingsData Current { get; private set; } = new SettingsData();

        public static void Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    Current = JsonSerializer.Deserialize<SettingsData>(json) ?? new SettingsData();
                }
            }
            catch { Current = new SettingsData(); }
        }

        public static void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingsPath);
                if (dir != null && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                var json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json);
            }
            catch { }
        }
    }
}
