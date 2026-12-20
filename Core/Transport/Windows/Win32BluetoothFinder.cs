using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Transport.Windows;

[SupportedOSPlatform("windows10.0.19041.0")]
internal static class Win32BluetoothFinder
{
    private const int BLUETOOTH_MAX_NAME_SIZE = 248;

    [InlineArray(BLUETOOTH_MAX_NAME_SIZE)]
    private struct NameBuffer { private ushort _e0; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BluetoothDeviceInfo
    {
        public uint dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        public int fConnected;
        public int fRemembered;
        public int fAuthenticated;
        public SystemTime stLastSeen;
        public SystemTime stLastUsed;
        public NameBuffer szName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BluetoothDeviceSearchParams
    {
        public uint dwSize;
        public int fReturnAuthenticated;
        public int fReturnRemembered;
        public int fReturnUnknown;
        public int fReturnConnected;
        public int fIssueInquiry;
        public byte cTimeoutMultiplier;
        public IntPtr hRadio;
    }

    [DllImport("bthprops.cpl", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr BluetoothFindFirstDevice(
        ref BluetoothDeviceSearchParams pbtsp, ref BluetoothDeviceInfo pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BluetoothDeviceInfo pbtdi);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

    public static List<(ulong addr, string name, bool connected)> Enumerate()
    {
        var result = new List<(ulong addr, string name, bool connected)>();

        var search = new BluetoothDeviceSearchParams
        {
            dwSize = (uint)Marshal.SizeOf<BluetoothDeviceSearchParams>(),
            fReturnAuthenticated = 1,
            fReturnRemembered = 1,
            fReturnUnknown = 0,
            fReturnConnected = 1,
            fIssueInquiry = 0,
            cTimeoutMultiplier = 0,
            hRadio = IntPtr.Zero
        };

        var info = new BluetoothDeviceInfo { dwSize = (uint)Marshal.SizeOf<BluetoothDeviceInfo>() };

        IntPtr hFind = IntPtr.Zero;
        try
        {
            hFind = BluetoothFindFirstDevice(ref search, ref info);
            if (hFind == IntPtr.Zero)
            {
                Log.D("BT", $"Win32Finder: BluetoothFindFirstDevice yielded no results (Win32Err={Marshal.GetLastWin32Error()})");
                return result;
            }

            do
            {
                string name = ReadName(ref info);
                bool connected = info.fConnected != 0;
                ulong addr = info.Address & 0xFFFFFFFFFFFFUL;
                Log.D("BT", $"Win32Finder: Device addr={addr:X12} name=\"{name}\" connected={connected} auth={info.fAuthenticated != 0}");

                if (addr != 0 && SupportedEarbudIdentity.IsCandidate(
                    name,
                    WindowsDeviceDiscovery.HasOppoSppService(addr)))
                    result.Add((addr, string.IsNullOrEmpty(name) ? ("Earbuds " + addr.ToString("X12")) : name, connected));

                info = new BluetoothDeviceInfo { dwSize = (uint)Marshal.SizeOf<BluetoothDeviceInfo>() };
            }
            while (BluetoothFindNextDevice(hFind, ref info));
        }
        catch (Exception ex) { Log.Ex("BT", "Win32Finder.Enumerate", ex); }
        finally
        {
            if (hFind != IntPtr.Zero) { try { BluetoothFindDeviceClose(hFind); } catch { } }
        }

        return result;
    }

    private static string ReadName(ref BluetoothDeviceInfo info)
    {
        var sb = new StringBuilder(BLUETOOTH_MAX_NAME_SIZE);
        for (int i = 0; i < BLUETOOTH_MAX_NAME_SIZE; i++)
        {
            ushort c = info.szName[i];
            if (c == 0) break;
            sb.Append((char)c);
        }
        return sb.ToString();
    }
}
