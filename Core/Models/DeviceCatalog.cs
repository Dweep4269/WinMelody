using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// Parsed, read-only view over a WinMelody normalised device catalog document
/// (<c>Data/device-catalog.json</c>). The app uses the embedded 16.9.0 catalog; the
/// offline check harness parses small synthetic catalogs through <see cref="FromJson"/>
/// to exercise loader rules without hardware or proprietary inputs.
/// </summary>
internal sealed class DeviceCatalog
{
    internal const string EmbeddedResourceName = "BudsTrayApp.Data.device-catalog.json";

    /// <summary>Colour identifier WinMelody assumes when the catalog has no <c>defaultColor</c>.</summary>
    internal const string FallbackColorId = "3";

    private sealed class Entry
    {
        public JsonElement Model { get; init; }
        public string? Name { get; init; }
        public string NormalizedName { get; init; } = "";
    }

    private static readonly StringComparer IdComparer = StringComparer.OrdinalIgnoreCase;

    private readonly JsonDocument? _document;
    private readonly List<Entry> _entries;
    private readonly Dictionary<string, Entry> _byProductId;

    internal int AppVersion { get; }
    internal string DefaultEqLabel { get; }

    internal static DeviceCatalog Empty { get; } =
        new(null, new List<Entry>(), new Dictionary<string, Entry>(IdComparer), 0, "Default");

    private DeviceCatalog(JsonDocument? document, List<Entry> entries, Dictionary<string, Entry> byProductId,
                          int appVersion, string defaultEqLabel)
    {
        _document = document;
        _entries = entries;
        _byProductId = byProductId;
        AppVersion = appVersion;
        DefaultEqLabel = defaultEqLabel;
    }

    internal static DeviceCatalog LoadEmbedded()
    {
        try
        {
            using var stream = typeof(DeviceCatalog).Assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (stream is null) return Empty;
            using var reader = new StreamReader(stream);
            return FromJson(reader.ReadToEnd());
        }
        catch
        {
            return Empty;
        }
    }

    internal static DeviceCatalog FromJson(string json)
    {
        try
        {
            var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("models", out var models)
                || models.ValueKind != JsonValueKind.Array)
            {
                document.Dispose();
                return Empty;
            }

            var appVersion = 0;
            if (root.TryGetProperty("provenance", out var provenance)
                && provenance.ValueKind == JsonValueKind.Object
                && provenance.TryGetProperty("sourceVersionCode", out var versionCode)
                && versionCode.ValueKind == JsonValueKind.Number
                && versionCode.TryGetInt32(out var parsedVersion))
            {
                appVersion = parsedVersion;
            }

            var defaultEqLabel = "Default";
            if (root.TryGetProperty("eqLabels", out var eqLabels)
                && eqLabels.ValueKind == JsonValueKind.Object
                && eqLabels.TryGetProperty("default", out var defaultLabel)
                && defaultLabel.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(defaultLabel.GetString()))
            {
                defaultEqLabel = defaultLabel.GetString()!;
            }

            // Longest model names first, matching the order used by name detection
            // (more specific model names win when one normalized name contains another).
            var entries = new List<Entry>();
            foreach (var model in models.EnumerateArray())
            {
                if (model.ValueKind != JsonValueKind.Object) continue;
                var name = ReadString(model, "name");
                entries.Add(new Entry
                {
                    Model = model,
                    Name = name,
                    NormalizedName = DeviceProfileLoader.NormalizeName(name ?? ""),
                });
            }
            var ordered = entries.OrderByDescending(e => e.Name?.Length ?? 0).ToList();

            var byProductId = new Dictionary<string, Entry>(IdComparer);
            foreach (var entry in ordered)
            {
                var productId = ReadString(entry.Model, "productId");
                if (!string.IsNullOrEmpty(productId))
                    byProductId[productId] = entry;
            }

            return new DeviceCatalog(document, ordered, byProductId, appVersion, defaultEqLabel);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    internal DeviceCapabilities Detect(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
            return DeviceProfileLoader.UnknownModel();

        var normalized = DeviceProfileLoader.NormalizeName(deviceName);

        var match = FindMatch(e => e.NormalizedName.Length > 0 && e.NormalizedName == normalized);
        if (match is null)
            match = FindMatch(e => e.NormalizedName.Length >= 5 && normalized.Contains(e.NormalizedName, StringComparison.Ordinal));
        if (match is null)
            match = FindMatch(e => normalized.Length >= 5 && e.NormalizedName.Contains(normalized, StringComparison.Ordinal));
        if (match is not null)
            return BuildProfile(match.Model, deviceName);

        return new DeviceCapabilities
        {
            DeviceName = deviceName,
            ModelName = deviceName ?? "Unrecognized Device",
            IsSupported = false,
        };
    }

    internal DeviceCapabilities ForceModel(string modelName)
    {
        var match = FindMatch(e => string.Equals(modelName, e.Name, StringComparison.OrdinalIgnoreCase));
        return match is not null ? BuildProfile(match.Model, modelName) : DeviceProfileLoader.UnknownModel();
    }

    internal DeviceCapabilities? DetectById(string productId, string? deviceName = null)
    {
        if (string.IsNullOrWhiteSpace(productId)) return null;
        if (!_byProductId.TryGetValue(productId, out var entry)) return null;
        return BuildProfile(entry.Model, deviceName ?? entry.Name ?? productId);
    }

    internal List<string> GetModelNames()
    {
        var names = new List<string>();
        foreach (var entry in _entries)
        {
            if (!string.IsNullOrEmpty(entry.Name) && !names.Contains(entry.Name))
                names.Add(entry.Name);
        }
        return names;
    }

    private DeviceCapabilities BuildProfile(JsonElement model, string deviceName) =>
        DeviceProfileLoader.BuildCapabilities(model, deviceName, AppVersion, DefaultEqLabel);

    /// <summary>
    /// Prefer the first matching entry that carries a capability block; entries without one
    /// are only used as a last-resort fallback.
    /// </summary>
    private Entry? FindMatch(Func<Entry, bool> predicate)
    {
        Entry? fallback = null;
        foreach (var entry in _entries)
        {
            if (!predicate(entry)) continue;
            if (entry.Model.TryGetProperty("capabilities", out _))
                return entry;
            fallback ??= entry;
        }
        return fallback;
    }

    private static string? ReadString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        return value.GetString();
    }
}
