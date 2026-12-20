using System;
using System.Collections.Generic;
using BudsTrayApp.Core.Services;
using BudsTrayApp.Core.Transport.Windows;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Selects the hardware transport for the current platform. <see cref="Override"/> remains the
/// injection seam for offline replay and UI smoke checks.
/// </summary>
public static class TransportFactory
{
    public static Func<IPodTransport>? Override { get; set; }

    public static IPodTransport Create() => Create(0, null);

    public static IPodTransport Create(ulong targetAddr, string? name)
    {
        if (Override != null)
        {
            Log.D("FACTORY", "Create: Using overridden transport implementation");
            return Override();
        }

        if (OperatingSystem.IsWindows())
        {
            Log.D("FACTORY", $"Create: Windows platform -> WindowsConnectionTransport (target={(targetAddr == 0 ? "Auto" : targetAddr.ToString("X12"))})");
            if (targetAddr == 0)
                return new WindowsConnectionTransport();

            string targetName = string.IsNullOrEmpty(name) ? "Earbuds " + targetAddr.ToString("X12") : name;
            return new WindowsConnectionTransport(
                () => [(targetAddr, targetName)],
                () => [(targetAddr, targetName)],
                CreateWindowsAttempts);
        }

        throw new PlatformNotSupportedException("No transport implementation available for the current OS.");
    }

    private static IReadOnlyList<Func<IPodTransport>> CreateWindowsAttempts(ulong addr, string name)
    {
        var locator = new FixedDeviceLocator(addr, name);
        return
        [
            () => new WindowsRfcommStreamTransport(addr),
            () => new SppTransport(locator),
            () => new WindowsGattTransport(addr, name),
        ];
    }
}
