using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// Capability/profile loader for WinMelody's normalised device catalog
/// (<c>Data/device-catalog.json</c>). Profiles are projected from the catalog data and
/// WinMelody's documented rules: ANC mode trees, EQ preset merge with colour and
/// app-version filters, touch-control definitions, game-sound/mutex flags and the
/// default-colour fallback. No retired legacy data files are consulted.
/// </summary>
public static class DeviceProfileLoader
{
    private static readonly DeviceCatalog _catalog = DeviceCatalog.LoadEmbedded();

    private static readonly (string CatalogKey, string Group)[] TouchControlGroups =
    {
        ("media", "media"),
        ("call", "call"),
        ("music", "music"),
        ("lists", "lists"),
    };

    /// <summary>
    /// EQ labels in the 16.9.0 catalog are canonical English names; no localised label
    /// tables are bundled, so the canonical name is the fallback.
    /// </summary>
    public static string LocalizedEqName(string canonicalName) => canonicalName;

    public static DeviceCapabilities Detect(string? deviceName) => _catalog.Detect(deviceName);

    public static DeviceCapabilities ForceModel(string modelName) => _catalog.ForceModel(modelName);

    public static DeviceCapabilities? DetectById(string productId, string? deviceName = null) =>
        _catalog.DetectById(productId, deviceName);

    public static List<string> GetModelNames() => _catalog.GetModelNames();

    internal static DeviceCapabilities UnknownModel() => new() { ModelName = "Unknown" };

    internal static string NormalizeName(string name) =>
        new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static string AncLabel(string key) => key switch
    {
        "Off" => "Off",
        "Transparency" => "Transparency",
        "Adaptive" => "Adaptive",
        "NC" => "Noise Cancellation",
        "Smart" => "Smart (Adaptive)",
        "Light" => "Mild",
        "Medium" => "Moderate",
        "Deep" => "Max",
        _ => key,
    };

    internal static DeviceCapabilities BuildCapabilities(JsonElement model, string deviceName,
                                                         int appVersion, string defaultEqLabel)
    {
        var caps = new DeviceCapabilities
        {
            DeviceName = deviceName,
            ModelName = ReadString(model, "name") ?? deviceName,
            ModelId = ReadString(model, "productId") ?? "",
            Brand = ReadString(model, "brand") ?? "",
            SppServiceUuid = ReadString(model, "sppServiceUuid") ?? "",
            ColorId = ReadDefaultColor(model),
        };

        if (TryGetInt(model, "protocolType", out var protocolType))
            caps.ProtocolType = protocolType;
        if (model.TryGetProperty("supportSpp", out var supportSpp)
            && (supportSpp.ValueKind == JsonValueKind.True || supportSpp.ValueKind == JsonValueKind.False))
            caps.SupportSpp = supportSpp.GetBoolean();
        caps.IsSupported = caps.SupportSpp && caps.ProtocolType != 0;

        var touchControls = ReadTouchControls(model);
        if (touchControls.Count > 0)
        {
            caps.TouchControls = touchControls;
            caps.HasTouchControls = true;
            // Ticket 03: key/touch definitions are profile data from control (media) and
            // callControl (call); the runtime capability-bit-3 gate belongs to the protocol layer.
            caps.HasKeyFunction = touchControls.Any(t => t.Group is "media" or "call");
        }

        if (!model.TryGetProperty("capabilities", out var capabilities)
            || capabilities.ValueKind != JsonValueKind.Object)
            return caps;

        ReadSpatialTypes(capabilities, caps);
        ReadMultiConnect(capabilities, model, caps);
        ReadEqualizerFlags(capabilities, caps);
        ReadFeatureFlags(capabilities, caps);
        ReadGameModeAndSound(model, capabilities, caps);
        ReadNoiseControl(model, caps);
        ApplyEqualizerPresets(model, caps, appVersion, defaultEqLabel);
        return caps;
    }

    private static void ReadSpatialTypes(JsonElement capabilities, DeviceCapabilities caps)
    {
        if (!capabilities.TryGetProperty("spatialTypes", out var spatial) || spatial.ValueKind != JsonValueKind.Array)
            return;
        caps.SpatialTypes = spatial.EnumerateArray()
            .Where(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out _))
            .Select(v => v.GetInt32())
            .Distinct()
            .ToList();
    }

    private static void ReadMultiConnect(JsonElement capabilities, JsonElement model, DeviceCapabilities caps)
    {
        if (TryGetInt(capabilities, "multiDevicesConnect", out var multiDevicesConnect))
        {
            caps.MultiDevicesConnect = multiDevicesConnect;
            caps.HasDualDevice = caps.MultiDevicesConnect >= 1;
            caps.HasMultiConnectManage = caps.IsMultiConnectV2;
            return;
        }

        if (!model.TryGetProperty("multiConnect", out var multiConnect)
            || multiConnect.ValueKind != JsonValueKind.Object
            || !multiConnect.TryGetProperty("functions", out var functions)
            || functions.ValueKind != JsonValueKind.Array
            || functions.GetArrayLength() == 0)
            return;

        caps.HasDualDevice = true;
        foreach (var function in functions.EnumerateArray())
        {
            if (function.ValueKind == JsonValueKind.Object
                && ReadString(function, "type") == "unpairDevice")
            {
                caps.HasMultiConnectManage = true;
                caps.MultiDevicesConnect = 2;
                break;
            }
        }
    }

    private static void ReadEqualizerFlags(JsonElement capabilities, DeviceCapabilities caps)
    {
        caps.HasCustomEq = FlagOn(capabilities, "customEqualizer");

        if (capabilities.TryGetProperty("customEqFrequency", out var frequencies)
            && frequencies.ValueKind == JsonValueKind.Array)
        {
            caps.CustomEqFrequencies = frequencies.EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var f) ? f : 0)
                .ToArray();
        }
        if (TryGetInt(capabilities, "customEqMax", out var maxPresets))
            caps.CustomEqMaxPresets = maxPresets;
        if (TryGetInt(capabilities, "customEqUiVersion", out var uiVersion))
            caps.CustomEqUiVersion = uiVersion;
    }

    private static void ReadFeatureFlags(JsonElement capabilities, DeviceCapabilities caps)
    {
        caps.HasHiResAudio = FlagAnyPresent(capabilities, "highAudio", "highToneQuality");
        caps.HasDolbyAtmos = FlagOn(capabilities, "dolbyAtmos");
        caps.HasHearingEnhancement = FlagAnyPresent(capabilities, "hearingEnhancement", "hearingEnhancementNew");
        caps.HasPersonalNoise = FlagOn(capabilities, "personalNoise")
                                || HasProperty(capabilities, "personalNoiseCompat");
        caps.HasWearDetection = FlagOn(capabilities, "wearDetection");
        caps.HasAutoSwitchLink = FlagOn(capabilities, "autoSwitchLink");
        caps.HasFindDevice = FlagOn(capabilities, "findDevice");
        caps.HasClickTakePic = FlagAnyPresent(capabilities, "clickTakePic", "clickTakePicNew");
        caps.HasZenMode = FlagOn(capabilities, "zenMode");
        caps.HasEarScan = FlagOn(capabilities, "earScan");
        caps.HasBassEngine = FlagOn(capabilities, "bassEngineSupport");
        caps.HasCustomDress = FlagOn(capabilities, "customDress");
        caps.HasFitDetection = FlagOn(capabilities, "fitDetection");
        caps.HasVocalEnhance = FlagOn(capabilities, "vocalEnhance");
        caps.HasLongPowerMode = FlagOn(capabilities, "longPowerMode");
        caps.HasVoiceCommand = FlagOn(capabilities, "voiceCommand")
                               || HasProperty(capabilities, "voiceCommandItems");
        caps.HasSpeechPerception = FlagOn(capabilities, "speechPerception");
        caps.HasSleepDetection = FlagOn(capabilities, "sleepDetection");
        caps.HasHeadMotion = FlagOn(capabilities, "headMotion");
        caps.HasAiTranslate = FlagAnyPresent(capabilities, "aiTranslate", "aiTranslateCompat");
        caps.HasAiSummary = FlagOn(capabilities, "aiSummary");
        caps.HasMeetingAssistant = FlagOn(capabilities, "meetingAssistant");
        caps.HasWhiteNoise = FlagOn(capabilities, "whiteNoise");
        caps.HasSpineHealth = FlagOn(capabilities, "spineHealth");
        caps.HasDiagnostic = FlagOn(capabilities, "diagnostic");
        caps.HasFirmwareUpdate = FlagOn(capabilities, "autoFirmwareUpdate");
        caps.HasPromptVolume = FlagOn(capabilities, "promptVolume")
                               || HasProperty(capabilities, "promptVolumeRange");
    }

    private static void ReadGameModeAndSound(JsonElement model, JsonElement capabilities, DeviceCapabilities caps)
    {
        if (LegacyGameModeSupported(capabilities))
        {
            caps.HasGameMode = true;
            caps.GameModeFeatureId = 0x06;
        }

        if (!model.TryGetProperty("gameSound", out var gameSound) || gameSound.ValueKind != JsonValueKind.Object)
            return;

        if (gameSound.TryGetProperty("types", out var types) && types.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in types.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !TryGetInt(item, "type", out var type) || type == 0)
                    continue;
                caps.HasGameSound = true;
                caps.HasGameMode = true;
                caps.GameModeFeatureId = 0x28;
                caps.GameSoundType = (byte)type;
                break;
            }
        }

        if (gameSound.TryGetProperty("mutexes", out var mutexes) && mutexes.ValueKind == JsonValueKind.Array)
        {
            foreach (var mutex in mutexes.EnumerateArray())
                if (mutex.ValueKind == JsonValueKind.Number && mutex.TryGetInt32(out var value))
                    caps.GameSoundMutexes.Add(value);
        }
    }

    private static bool LegacyGameModeSupported(JsonElement capabilities)
    {
        if (capabilities.TryGetProperty("gameModeList", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            bool any = false;
            foreach (var item in list.EnumerateArray())
            {
                any = true;
                if (item.ValueKind == JsonValueKind.Object
                    && TryGetInt(item, "gameMode", out var mode) && mode == 1)
                    return true;
            }
            if (any) return false;
        }
        return TryGetInt(capabilities, "gameMode", out var topMode) && topMode == 1;
    }

    private static void ReadNoiseControl(JsonElement model, DeviceCapabilities caps)
    {
        if (!model.TryGetProperty("noiseControlModes", out var noiseModes)
            || noiseModes.ValueKind != JsonValueKind.Array)
            return;

        bool hasSubModes = false;
        foreach (var mode in noiseModes.EnumerateArray())
        {
            if (mode.ValueKind == JsonValueKind.Object && mode.TryGetProperty("subModes", out _))
            {
                hasSubModes = true;
                caps.HasAdaptiveAnc = true;
            }
        }

        BuildAncOptions(noiseModes, caps);

        if (hasSubModes) return;
        foreach (var mode in noiseModes.EnumerateArray())
        {
            if (mode.ValueKind == JsonValueKind.Object
                && TryGetInt(mode, "modeType", out var modeType) && modeType == 5
                && TryGetInt(mode, "protocolIndex", out var protocolIndex) && protocolIndex == 0)
            {
                caps.IsLegacyAnc = true;
                break;
            }
        }
    }

    private static void BuildAncOptions(JsonElement noiseModes, DeviceCapabilities caps)
    {
        var options = new List<AncOption>();

        foreach (var mode in noiseModes.EnumerateArray())
        {
            if (mode.ValueKind != JsonValueKind.Object || !TryGetInt(mode, "modeType", out var modeType))
                continue;

            var key = AncModeKey(modeType);
            byte ownIndex = TryGetInt(mode, "protocolIndex", out var own) ? (byte)own : (byte)0;

            var children = new List<AncOption>();
            if (mode.TryGetProperty("subModes", out var subModes) && subModes.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in subModes.EnumerateArray())
                {
                    if (child.ValueKind != JsonValueKind.Object
                        || !TryGetInt(child, "protocolIndex", out var childIndexRaw))
                        continue;

                    int childType = TryGetInt(child, "modeType", out var explicitType) ? explicitType : modeType;
                    var childKey = AncModeKey(childType);
                    byte childIndex = (byte)childIndexRaw;
                    RegisterAncMapping(caps.AncIndexToName, caps.AncNameToIndex, childIndex, childKey);
                    children.Add(new AncOption
                    {
                        Key = childKey,
                        Label = AncLabel(childKey),
                        ProtocolIndex = childIndex,
                        Sendable = true,
                    });
                }
            }

            if (children.Count == 1 && children[0].Key == key)
            {
                // A single child with the same mode key is just an alternative protocol index
                // for the parent (e.g. Off 0/3, Transparency 2/8): expose one flat option.
                var only = children[0];
                RegisterAncMapping(caps.AncIndexToName, caps.AncNameToIndex, ownIndex, key);
                caps.AncNameToIndex[key] = ownIndex;
                if (only.ProtocolIndex != ownIndex)
                    caps.AncIndexToName[only.ProtocolIndex] = key;
                options.Add(new AncOption
                {
                    Key = key,
                    Label = AncLabel(key),
                    ProtocolIndex = ownIndex,
                    Sendable = true,
                });
                continue;
            }

            if (children.Count > 0)
            {
                options.Add(new AncOption
                {
                    Key = key,
                    Label = AncLabel(key),
                    ProtocolIndex = ownIndex,
                    Sendable = false,
                    Children = children,
                });
            }
            else
            {
                RegisterAncMapping(caps.AncIndexToName, caps.AncNameToIndex, ownIndex, key);
                options.Add(new AncOption
                {
                    Key = key,
                    Label = AncLabel(key),
                    ProtocolIndex = ownIndex,
                    Sendable = true,
                });
            }
        }

        options.Sort((a, b) => AncSortRank(a.Key).CompareTo(AncSortRank(b.Key)));
        foreach (var option in options)
            option.Children.Sort((a, b) => AncSortRank(a.Key).CompareTo(AncSortRank(b.Key)));
        caps.AncOptions = options;
    }

    private static void RegisterAncMapping(Dictionary<byte, string> indexToName,
                                           Dictionary<string, byte> nameToIndex,
                                           byte index, string name)
    {
        indexToName[index] = name;
        if (!nameToIndex.ContainsKey(name))
            nameToIndex[name] = index;
    }

    private static void ApplyEqualizerPresets(JsonElement model, DeviceCapabilities caps,
                                              int appVersion, string defaultEqLabel)
    {
        var compat = new List<PresetEntry>();
        var byColor = new List<PresetEntry>();
        var byVersion = new List<PresetEntry>();
        var standard = new List<PresetEntry>();
        int resolvedColor = ParseColorId(caps.ColorId);

        if (model.TryGetProperty("equalizerPresets", out var presets) && presets.ValueKind == JsonValueKind.Array)
        {
            foreach (var preset in presets.EnumerateArray())
            {
                if (preset.ValueKind != JsonValueKind.Object
                    || !TryGetInt(preset, "protocolIndex", out var protocolIndexRaw))
                    continue;

                byte protocolIndex = (byte)protocolIndexRaw;
                var label = ReadString(preset, "label");
                var displayName = string.IsNullOrEmpty(label) ? $"Preset {protocolIndex}" : label!;
                int order = TryGetInt(preset, "order", out var explicitOrder) ? explicitOrder : 0;
                var entry = new PresetEntry(protocolIndex, displayName, order);

                switch (ReadString(preset, "kind"))
                {
                    case "compat":
                        compat.Add(entry);
                        break;
                    case "byColor":
                        // Primary-source rule: equalizerModeByColor only contributes entries
                        // whose colorId matches the resolved device colour.
                        if (ReadPresetColorId(preset) == resolvedColor)
                            byColor.Add(entry);
                        break;
                    case "byVersion":
                        // Primary-source rule: equalizerModeByVersion only contributes entries
                        // whose minAppVersion is satisfied by the catalog's application version.
                        if (ReadMinAppVersion(preset) <= appVersion)
                            byVersion.Add(entry);
                        break;
                    default:
                        standard.Add(entry);
                        break;
                }
            }
        }

        // Merge order follows the primary-source rule: compat + byColor + byVersion + standard,
        // then a stable sort by the catalog's order metadata.
        var merged = new List<PresetEntry>(compat.Count + byColor.Count + byVersion.Count + standard.Count);
        merged.AddRange(compat);
        merged.AddRange(byColor);
        merged.AddRange(byVersion);
        merged.AddRange(standard);
        bool hasCatalogPresets = merged.Count > 0;

        var names = new Dictionary<byte, string>();
        foreach (var preset in merged.OrderBy(p => p.Order))
        {
            if (!names.ContainsKey(preset.ProtocolIndex))
                names[preset.ProtocolIndex] = preset.Label;
        }

        if (names.Count == 0)
            names[0] = string.IsNullOrWhiteSpace(defaultEqLabel) ? "Default" : defaultEqLabel;

        caps.HasEqPresets = hasCatalogPresets && names.Count > 0;
        caps.EqNames = new Dictionary<byte, string>(names);
        caps.EqPresets = new Dictionary<string, byte>();
        foreach (var pair in names)
            caps.EqPresets[pair.Value] = pair.Key;
    }

    private static string AncModeKey(int modeType) => modeType switch
    {
        1 => "Off",
        2 => "Transparency",
        3 => "Light",
        4 => "Deep",
        5 => "NC",
        6 => "Adaptive",
        7 => "Smart",
        8 => "Medium",
        10 => "Adaptive",
        _ => "Mode" + modeType,
    };

    private static int AncSortRank(string key) => key switch
    {
        "NC" => 0,
        "Smart" => 0,
        "Transparency" => 1,
        "Adaptive" => 2,
        "Off" => 99,
        _ => 50,
    };

    private static List<TouchControlDefinition> ReadTouchControls(JsonElement model)
    {
        var definitions = new List<TouchControlDefinition>();
        if (!model.TryGetProperty("touchControls", out var touchControls)
            || touchControls.ValueKind != JsonValueKind.Object)
            return definitions;

        foreach (var (catalogKey, group) in TouchControlGroups)
        {
            if (!touchControls.TryGetProperty(catalogKey, out var items)
                || items.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                definitions.Add(new TouchControlDefinition
                {
                    Group = group,
                    Ear = TryGetInt(item, "ear", out var ear) ? ear : 0,
                    Action = TryGetInt(item, "action", out var action) ? action : 0,
                    Support = TryGetLong(item, "support", out var support) ? support : 0,
                    ShowEar = ReadBoolish(item, "showEar"),
                    DefaultFunction = TryGetInt(item, "defaultFunction", out var defaultFunction) ? defaultFunction : null,
                    MinSelectCount = TryGetInt(item, "minSelectCount", out var minSelectCount) ? minSelectCount : null,
                });
            }
        }
        return definitions;
    }

    private static string ReadDefaultColor(JsonElement model)
    {
        if (model.TryGetProperty("defaultColor", out var defaultColor)
            && defaultColor.ValueKind == JsonValueKind.Number
            && defaultColor.TryGetInt32(out var color))
            return color.ToString(CultureInfo.InvariantCulture);
        return DeviceCatalog.FallbackColorId;
    }

    private static int ParseColorId(string? colorId) =>
        int.TryParse(colorId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : int.MinValue;

    private static int ReadPresetColorId(JsonElement preset) =>
        TryGetInt(preset, "colorId", out var colorId) ? colorId : 0;

    private static int ReadMinAppVersion(JsonElement preset) =>
        TryGetInt(preset, "minAppVersion", out var minAppVersion) ? minAppVersion : 0;

    private static bool FlagOn(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.Number => value.TryGetInt32(out var number) && number >= 1,
            _ => false,
        };
    }

    private static bool FlagAnyPresent(JsonElement element, params string[] properties)
    {
        foreach (var property in properties)
        {
            if (!element.TryGetProperty(property, out var value)) continue;
            switch (value.ValueKind)
            {
                case JsonValueKind.True:
                case JsonValueKind.Object:
                case JsonValueKind.Array:
                case JsonValueKind.String:
                    return true;
                case JsonValueKind.Number:
                    if (value.TryGetInt32(out var number) && number >= 1) return true;
                    break;
            }
        }
        return false;
    }

    private static bool HasProperty(JsonElement element, string property) =>
        element.TryGetProperty(property, out _);

    private static string? ReadString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        return value.GetString();
    }

    private static bool TryGetInt(JsonElement element, string property, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(property, out var raw)
               && raw.ValueKind == JsonValueKind.Number
               && raw.TryGetInt32(out value);
    }

    private static bool TryGetLong(JsonElement element, string property, out long value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(property, out var raw)
               && raw.ValueKind == JsonValueKind.Number
               && raw.TryGetInt64(out value);
    }

    private static bool ReadBoolish(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(property, out var value))
            return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.Number => value.TryGetInt32(out var number) && number != 0,
            _ => false,
        };
    }

    private readonly record struct PresetEntry(byte ProtocolIndex, string Label, int Order);
}
