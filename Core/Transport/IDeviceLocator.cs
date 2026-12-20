namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Device locator interface for finding paired earbud Bluetooth address and name.
/// </summary>
public interface IDeviceLocator
{
    (ulong addr, string? name) Locate();
}
