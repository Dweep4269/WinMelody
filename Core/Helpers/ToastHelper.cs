using System;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace BudsTrayApp.Core.Helpers
{
    public static class ToastHelper
    {
        public static void ShowBatteryWarning(string side, int level)
        {
            try
            {
                string xml = $@"<toast>
                    <visual>
                        <binding template='ToastGeneric'>
                            <text>WinMelody - Battery Low</text>
                            <text>{side} Earbud battery is at {level}%</text>
                        </binding>
                    </visual>
                </toast>";

                var doc = new XmlDocument();
                doc.LoadXml(xml);
                var toast = new ToastNotification(doc);
                ToastNotificationManager.CreateToastNotifier("WinMelody").Show(toast);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to show toast: {ex.Message}");
            }
        }
    }
}
