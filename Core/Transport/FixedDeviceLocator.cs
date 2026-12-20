namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Fixed target locator: returns constructor-injected (address, name).
/// Used for multi-earbud switching.
/// </summary>
public sealed class FixedDeviceLocator : IDeviceLocator
{
    private readonly ulong _addr;
    private readonly string? _name;

    public FixedDeviceLocator(ulong addr, string? name)
    {
        _addr = addr;
        _name = name;
    }

    public (ulong addr, string? name) Locate() => (_addr, _name);
}
