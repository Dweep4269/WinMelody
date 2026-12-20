using System;
using System.Linq;
using System.Text;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// Determines whether a Bluetooth device name belongs to a supported earbud model.
/// </summary>
public static class SupportedEarbudIdentity
{
    private static string[]? _knownModelNames;

    private static string[] KnownModelNames => _knownModelNames ??= DeviceProfileLoader.GetModelNames()
        .Select(Normalize)
        .Where(model => model.Length > 0)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    public static bool IsSupportedName(string? deviceName)
    {
        var normalizedName = Normalize(deviceName);
        if (normalizedName.Length == 0) return false;

        return KnownModelNames.Any(model =>
            normalizedName == model || normalizedName.StartsWith(model, StringComparison.Ordinal));
    }

    public static bool IsCandidate(string? deviceName, bool hasMelodyService) =>
        hasMelodyService || IsSupportedName(deviceName);

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Trim())
        {
            if (char.IsLetterOrDigit(character))
                builder.Append(char.ToLowerInvariant(character));
        }
        return builder.ToString();
    }
}
