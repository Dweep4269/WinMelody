using System;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// Hardware identifiers for the two OPOv1 Bluetooth links and the shared link-layer constants.
/// The RFCOMM service UUID is the one the official app opens for BR/EDR (SPP); the GATT service
/// UUID comes from the model catalog entry (falling back to the documented default), while the
/// write and notify characteristics belong to that service.
/// </summary>
public static class OpoLinkIdentifiers
{
    public const string RfcommServiceUuidText = "00001107-D102-11E1-9B23-00025B00A5A5";
    public static readonly Guid RfcommServiceUuid = new(RfcommServiceUuidText);

    public const string DefaultGattServiceUuidText = "0000079A-D102-11E1-9B23-00025B00A5A5";
    public static readonly Guid DefaultGattServiceUuid = new(DefaultGattServiceUuidText);

    public const string GattWriteCharacteristicUuidText = "0100079A-D102-11E1-9B23-00025B00A5A5";
    public static readonly Guid GattWriteCharacteristicUuid = new(GattWriteCharacteristicUuidText);

    public const string GattNotifyCharacteristicUuidText = "0200079A-D102-11E1-9B23-00025B00A5A5";
    public static readonly Guid GattNotifyCharacteristicUuid = new(GattNotifyCharacteristicUuidText);

    public const byte StartByte = 0xAA;

    /// <summary>
    /// Resolve the BLE GATT service UUID for a model. An explicit catalog UUID wins; otherwise the
    /// connected model name is looked up in the normalised catalog; otherwise the documented default
    /// service UUID is used.
    /// </summary>
    public static Guid ResolveGattServiceUuid(string? modelName, string? catalogUuid = null)
    {
        if (Guid.TryParse(catalogUuid, out var explicitUuid))
            return explicitUuid;

        if (!string.IsNullOrWhiteSpace(modelName))
        {
            var caps = DeviceCapabilities.Detect(modelName);
            if (caps != null && Guid.TryParse(caps.SppServiceUuid, out var catalogResolved))
                return catalogResolved;
        }

        return DefaultGattServiceUuid;
    }
}
