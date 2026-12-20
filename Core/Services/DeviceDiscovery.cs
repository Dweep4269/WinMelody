using System;
using System.Collections.Generic;
using BudsTrayApp.Core.Transport.Windows;

namespace BudsTrayApp.Core.Services;

/// <summary>
/// Discovers paired and currently connected earbuds.
/// </summary>
public static class DeviceDiscovery
{
    public static IReadOnlyList<(ulong addr, string name)> ListCandidates()
    {
        if (OperatingSystem.IsWindows())
        {
            var result = new List<(ulong addr, string name)>();
            var seen = new HashSet<ulong>();

            foreach (var device in ListConnected())
                if (device.addr != 0 && seen.Add(device.addr)) result.Add(device);

            try
            {
                foreach (var device in WindowsDeviceDiscovery.ListPaired())
                    if (device.addr != 0 && seen.Add(device.addr)) result.Add(device);
            }
            catch (Exception ex) { Log.Ex("BT", "DeviceDiscovery.RegistryCandidates", ex); }

            Log.D("BT", $"DeviceDiscovery.ListCandidates: {result.Count} candidates");
            return result;
        }
        return ListConnected();
    }

    public static IReadOnlyList<(ulong addr, string name)> ListConnected()
    {
        if (OperatingSystem.IsWindows())
        {
            var merged = new Dictionary<ulong, string>();

            try
            {
                foreach (var (addr, name, connected) in Win32BluetoothFinder.Enumerate())
                    if (connected && addr != 0)
                        merged[addr] = name;
            }
            catch (Exception ex) { Log.Ex("BT", "DeviceDiscovery.Win32", ex); }

            try
            {
                foreach (var (addr, name) in WindowsDeviceDiscovery.ListConnectedViaWinRt())
                    if (addr != 0 && !merged.ContainsKey(addr))
                        merged[addr] = name;
            }
            catch (Exception ex) { Log.Ex("BT", "DeviceDiscovery.WinRT", ex); }

            var list = new List<(ulong addr, string name)>();
            foreach (var kv in merged) list.Add((kv.Key, kv.Value));
            list.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            Log.D("BT", $"DeviceDiscovery.ListConnected: {list.Count} connected devices (Win32+WinRT)");
            return list;
        }
        return Array.Empty<(ulong, string)>();
    }
}
