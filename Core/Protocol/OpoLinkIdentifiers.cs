using System;
using System.Collections.Generic;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// Hardware identifiers for the two OPOv1 Bluetooth links and the shared link-layer constants.
/// The RFCOMM service UUIDs are the ones the official app opens for BR/EDR (SPP); the GATT service
/// UUID comes from the model catalog entry (falling back to the documented default), while the
/// write and notify characteristics belong to that service.
/// </summary>
public static class OpoLinkIdentifiers
{
    public const string RfcommServiceUuidText = "00001107-D102-11E1-9B23-00025B00A5A5";
    public const string PreviousRfcommServiceUuidText = "0000079A-D102-11E1-9B23-00025B00A5A5";

    public static readonly Guid RfcommServiceUuid = new(RfcommServiceUuidText);
    public static readonly Guid PreviousRfcommServiceUuid = new(PreviousRfcommServiceUuidText);

    /// <summary>
    /// Ordered RFCOMM/SPP service UUID candidates: the official UUID first, then the previous
    /// UUID retained as a fallback until 00001107 is verified on hardware.
    /// </summary>
    public static readonly IReadOnlyList<Guid> RfcommServiceUuidCandidates =
        Array.AsReadOnly(new[] { RfcommServiceUuid, PreviousRfcommServiceUuid });

    /// <summary>
    /// Match a Windows Bluetooth service registry key name against any candidate RFCOMM UUID,
    /// accepting full dashed/compact forms and the leading-zero-trimmed short forms used there.
    /// </summary>
    public static bool MatchesRfcommServiceName(string? serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return false;
        foreach (var candidate in RfcommServiceUuidCandidates)
        {
            string dashed = candidate.ToString("D");
            string compact = candidate.ToString("N");
            string prefix8 = compact[..8];
            if (serviceName.Contains(dashed, StringComparison.OrdinalIgnoreCase) ||
                serviceName.Contains(compact, StringComparison.OrdinalIgnoreCase) ||
                serviceName.Contains(prefix8, StringComparison.OrdinalIgnoreCase) ||
                serviceName.Contains(prefix8[1..], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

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
