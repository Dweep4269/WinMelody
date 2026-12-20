using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// Loads device profiles and capabilities from the embedded WinMelody normalised
/// device catalog (Data/device-catalog.json). EQ preset labels are already resolved
/// into each preset from the catalog's 16.9.0 label table.
/// </summary>
public static class DeviceProfileLoader
{
    private const string CatalogResourceName = "BudsTrayApp.Data.device-catalog.json";

    private sealed class CatalogData
    {
        public List<JsonElement> Models { get; init; } = new();
        public Dictionary<string, JsonElement> ById { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public string EqDefaultLabel { get; init; } = "Default";
    }

    private static readonly CatalogData _catalog = LoadCatalog();

    /// <summary>
    /// EQ labels are English-only in the 16.9.0 catalog; localised label tables are not bundled,
    /// so this returns the canonical (English) name as the fallback.
    /// </summary>
    public static string LocalizedEqName(string canonicalName) => canonicalName;

    private static Dictionary<string, JsonElement> BuildIdIndex(List<JsonElement> models)
    {
        var map = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in models)
        {
            if (!(e.TryGetProperty("productId", out var idEl) && idEl.ValueKind == JsonValueKind.String)) continue;
            var id = idEl.GetString();
            if (string.IsNullOrEmpty(id)) continue;
            map[id] = e;
        }
        return map;
    }

    private static CatalogData LoadCatalog()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream(CatalogResourceName);
            if (stream == null) return new CatalogData();
            using var reader = new StreamReader(stream);
            var doc = JsonDocument.Parse(reader.ReadToEnd());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("models", out var models)
                || models.ValueKind != JsonValueKind.Array)
                return new CatalogData();
            var list = models.EnumerateArray().ToList();
            list.Sort((a, b) =>
            {
                var na = EntryName(a) ?? "";
                var nb = EntryName(b) ?? "";
                return nb.Length.CompareTo(na.Length);
            });
            var eqDefault = "Default";
            if (root.TryGetProperty("eqLabels", out var eq) && eq.ValueKind == JsonValueKind.Object
                && eq.TryGetProperty("default", out var def) && def.ValueKind == JsonValueKind.String
                && !string.IsNullOrEmpty(def.GetString()))
                eqDefault = def.GetString()!;
            return new CatalogData { Models = list, ById = BuildIdIndex(list), EqDefaultLabel = eqDefault };
        }
        catch { return new CatalogData(); }
    }

    public static DeviceCapabilities Detect(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return Default();
        var norm = Normalize(deviceName);

        if (MatchWithFunctionPref(e => { var nm = Normalize(EntryName(e) ?? ""); return nm.Length > 0 && nm == norm; },
                                  deviceName) is { } r1) return r1;
        if (MatchWithFunctionPref(e => { var nm = Normalize(EntryName(e) ?? ""); return nm.Length >= 5 && norm.Contains(nm); },
                                  deviceName) is { } r2) return r2;
        if (MatchWithFunctionPref(e => { var nm = Normalize(EntryName(e) ?? ""); return norm.Length >= 5 && nm.Contains(norm); },
                                  deviceName) is { } r3) return r3;
        return new DeviceCapabilities { DeviceName = deviceName, ModelName = deviceName ?? "Unrecognized Device", IsSupported = false };
    }

    private static DeviceCapabilities? MatchWithFunctionPref(Func<JsonElement, bool> predicate, string deviceName)
    {
        JsonElement? fallback = null;
        foreach (var entry in _catalog.Models)
        {
            if (!predicate(entry)) continue;
            if (entry.TryGetProperty("capabilities", out _))
                return FromJson(entry, deviceName);
            fallback ??= entry;
        }
        return fallback is { } fb ? FromJson(fb, deviceName) : null;
    }

    public static DeviceCapabilities ForceModel(string modelName)
    {
        return MatchWithFunctionPref(
            e => string.Equals(modelName, EntryName(e), StringComparison.OrdinalIgnoreCase),
            modelName) ?? Default();
    }

    public static DeviceCapabilities? DetectById(string productId, string? deviceName = null)
    {
        if (string.IsNullOrWhiteSpace(productId)) return null;
        return _catalog.ById.TryGetValue(productId, out var entry)
            ? FromJson(entry, deviceName ?? EntryName(entry) ?? productId)
            : null;
    }

    public static List<string> GetModelNames()
    {
        var names = new List<string>();
        foreach (var entry in _catalog.Models)
        {
            var name = EntryName(entry);
            if (!string.IsNullOrEmpty(name) && !names.Contains(name))
                names.Add(name);
        }
        return names;
    }

    private static string? EntryName(JsonElement entry) =>
        entry.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;

    private static bool FlagOn(JsonElement func, string key)
    {
        if (!func.TryGetProperty(key, out var v)) return false;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.TryGetInt32(out var i) && i >= 1,
            JsonValueKind.True => true,
            _ => false,
        };
    }

    private static bool FlagAnyPresent(JsonElement func, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (!func.TryGetProperty(k, out var v)) continue;
            switch (v.ValueKind)
            {
                case JsonValueKind.Number: if (v.TryGetInt32(out var i) && i >= 1) return true; break;
                case JsonValueKind.True: return true;
                case JsonValueKind.Object:
                case JsonValueKind.Array:
                case JsonValueKind.String: return true;
            }
        }
        return false;
    }

    private static DeviceCapabilities Default() => new() { ModelName = "Unknown" };

    private static DeviceCapabilities FromJson(JsonElement entry, string deviceName)
    {
        var name = EntryName(entry) ?? deviceName;
        var id = entry.TryGetProperty("productId", out var idEl) && idEl.ValueKind == JsonValueKind.String
                 ? idEl.GetString() ?? "" : "";
        var brand = entry.TryGetProperty("brand", out var brandEl) && brandEl.ValueKind == JsonValueKind.String
                    ? brandEl.GetString() ?? "" : "";
        var uuid = entry.TryGetProperty("sppServiceUuid", out var uuidEl) && uuidEl.ValueKind == JsonValueKind.String
                   ? uuidEl.GetString() ?? "" : "";
        var color = "3";
        if (entry.TryGetProperty("defaultColor", out var dc) && dc.ValueKind == JsonValueKind.Number)
            color = dc.GetInt32().ToString();

        var caps = new DeviceCapabilities
        {
            DeviceName = deviceName,
            ModelName = name,
            ModelId = id,
            Brand = brand,
            SppServiceUuid = uuid,
            ColorId = color,
        };

        if (entry.TryGetProperty("protocolType", out var pt) && pt.ValueKind == JsonValueKind.Number)
            caps.ProtocolType = pt.GetInt32();
        if (entry.TryGetProperty("supportSpp", out var sp) && (sp.ValueKind == JsonValueKind.True || sp.ValueKind == JsonValueKind.False))
            caps.SupportSpp = sp.GetBoolean();
        caps.IsSupported = caps.SupportSpp && caps.ProtocolType != 0;

        if (entry.TryGetProperty("touchControls", out var touchEl) && touchEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in touchEl.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.Array && prop.Value.GetArrayLength() > 0)
                {
                    caps.HasTouchControls = true;
                    break;
                }
            }
        }

        if (!entry.TryGetProperty("capabilities", out var func) || func.ValueKind != JsonValueKind.Object) return caps;

        if (func.TryGetProperty("spatialTypes", out var st) && st.ValueKind == JsonValueKind.Array)
        {
            caps.SpatialTypes = st.EnumerateArray()
                .Where(v => v.ValueKind == JsonValueKind.Number)
                .Select(v => v.GetInt32())
                .Distinct()
                .ToList();
        }

        if (func.TryGetProperty("multiDevicesConnect", out var mdc) && mdc.ValueKind == JsonValueKind.Number)
        {
            caps.MultiDevicesConnect = mdc.GetInt32();
            caps.HasDualDevice = caps.MultiDevicesConnect >= 1;
            caps.HasMultiConnectManage = caps.IsMultiConnectV2;
        }
        else if (entry.TryGetProperty("multiConnect", out var mc) && mc.ValueKind == JsonValueKind.Object
                 && mc.TryGetProperty("functions", out var mcf) && mcf.ValueKind == JsonValueKind.Array
                 && mcf.GetArrayLength() > 0)
        {
            caps.HasDualDevice = true;
            foreach (var fn in mcf.EnumerateArray())
                if (fn.TryGetProperty("type", out var ft) && ft.ValueKind == JsonValueKind.String
                    && ft.GetString() == "unpairDevice")
                {
                    caps.HasMultiConnectManage = true;
                    caps.MultiDevicesConnect = 2;
                    break;
                }
        }

        caps.HasHiResAudio = FlagAnyPresent(func, "highAudio", "highToneQuality");
        caps.HasDolbyAtmos = FlagOn(func, "dolbyAtmos");
        caps.HasCustomEq = FlagOn(func, "customEqualizer");

        if (func.TryGetProperty("customEqFrequency", out var cef) && cef.ValueKind == JsonValueKind.Array)
        {
            caps.CustomEqFrequencies = cef.EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0).ToArray();
        }
        if (func.TryGetProperty("customEqMax", out var cem) && cem.ValueKind == JsonValueKind.Number)
            caps.CustomEqMaxPresets = cem.GetInt32();
        if (func.TryGetProperty("customEqUiVersion", out var cev) && cev.ValueKind == JsonValueKind.Number)
            caps.CustomEqUiVersion = cev.GetInt32();

        caps.HasHearingEnhancement = FlagAnyPresent(func, "hearingEnhancement", "hearingEnhancementNew");
        caps.HasPersonalNoise = FlagOn(func, "personalNoise") || func.TryGetProperty("personalNoiseCompat", out _);
        caps.HasWearDetection = FlagOn(func, "wearDetection");
        caps.HasAutoSwitchLink = FlagOn(func, "autoSwitchLink");
        caps.HasFindDevice = FlagOn(func, "findDevice");
        caps.HasKeyFunction = FlagOn(func, "keyFunction");
        caps.HasClickTakePic = FlagAnyPresent(func, "clickTakePic", "clickTakePicNew");
        caps.HasZenMode = FlagOn(func, "zenMode");
        caps.HasEarScan = FlagOn(func, "earScan");
        caps.HasBassEngine = FlagOn(func, "bassEngineSupport");
        caps.HasCustomDress = FlagOn(func, "customDress");
        caps.HasFitDetection = FlagOn(func, "fitDetection");
        caps.HasVocalEnhance = FlagOn(func, "vocalEnhance");
        caps.HasLongPowerMode = FlagOn(func, "longPowerMode");
        caps.HasVoiceCommand = FlagOn(func, "voiceCommand") || func.TryGetProperty("voiceCommandItems", out _);
        caps.HasSpeechPerception = FlagOn(func, "speechPerception");
        caps.HasSleepDetection = FlagOn(func, "sleepDetection");
        caps.HasHeadMotion = FlagOn(func, "headMotion");
        caps.HasAiTranslate = FlagAnyPresent(func, "aiTranslate", "aiTranslateCompat");
        caps.HasAiSummary = FlagOn(func, "aiSummary");
        caps.HasMeetingAssistant = FlagOn(func, "meetingAssistant");
        caps.HasWhiteNoise = FlagOn(func, "whiteNoise");
        caps.HasSpineHealth = FlagOn(func, "spineHealth");
        caps.HasDiagnostic = FlagOn(func, "diagnostic");
        caps.HasFirmwareUpdate = FlagOn(func, "autoFirmwareUpdate");
        caps.HasPromptVolume = FlagOn(func, "promptVolume") || func.TryGetProperty("promptVolumeRange", out _);

        caps.HasGameMode = FunctionGameModeSupported(func);
        if (caps.HasGameMode)
            caps.GameModeFeatureId = 0x06;

        if (entry.TryGetProperty("gameSound", out var gs) && gs.ValueKind == JsonValueKind.Object)
        {
            if (gs.TryGetProperty("types", out var gsl) && gsl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in gsl.EnumerateArray())
                {
                    if (item.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.Number)
                    {
                        int tv = t.GetInt32();
                        if (tv != 0)
                        {
                            caps.HasGameSound = true;
                            caps.HasGameMode = true;
                            caps.GameModeFeatureId = 0x28;
                            caps.GameSoundType = (byte)tv;
                            break;
                        }
                    }
                }
            }

            if (gs.TryGetProperty("mutexes", out var gsm) && gsm.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in gsm.EnumerateArray())
                    if (m.ValueKind == JsonValueKind.Number)
                        caps.GameSoundMutexes.Add(m.GetInt32());
            }
        }

        if (entry.TryGetProperty("noiseControlModes", out var nrm) && nrm.ValueKind == JsonValueKind.Array)
        {
            foreach (var mode in nrm.EnumerateArray())
                if (mode.TryGetProperty("subModes", out _))
                    caps.HasAdaptiveAnc = true;

            BuildAncOptions(nrm, caps);

            bool hasChildren = false;
            foreach (var mode in nrm.EnumerateArray())
                if (mode.TryGetProperty("subModes", out _)) hasChildren = true;
            if (!hasChildren)
            {
                foreach (var mode in nrm.EnumerateArray())
                    if (mode.TryGetProperty("modeType", out var lt) && lt.GetInt32() == 5 &&
                        mode.TryGetProperty("protocolIndex", out var lp) && lp.GetInt32() == 0)
                    { caps.IsLegacyAnc = true; break; }
            }
        }

        var eqMap = new Dictionary<byte, string>();
        bool hasCatalogPresets = false;
        if (entry.TryGetProperty("equalizerPresets", out var presets) && presets.ValueKind == JsonValueKind.Array)
        {
            foreach (var mode in presets.EnumerateArray())
            {
                if (!mode.TryGetProperty("protocolIndex", out var pi) || pi.ValueKind != JsonValueKind.Number) continue;
                byte idx = pi.GetByte();
                string displayName = $"Preset {idx}";
                if (mode.TryGetProperty("label", out var lbl) && lbl.ValueKind == JsonValueKind.String)
                {
                    var label = lbl.GetString();
                    if (!string.IsNullOrEmpty(label)) displayName = label!;
                }
                hasCatalogPresets = true;
                if (!eqMap.ContainsKey(idx)) eqMap[idx] = displayName;
            }
        }
        if (eqMap.Count == 0) eqMap[0] = _catalog.EqDefaultLabel;
        caps.HasEqPresets = hasCatalogPresets && eqMap.Count > 0;
        ApplyEqNames(caps, eqMap);
        return caps;
    }

    private static bool FunctionGameModeSupported(JsonElement func)
    {
        if (func.TryGetProperty("gameModeList", out var gml) && gml.ValueKind == JsonValueKind.Array)
        {
            bool any = false;
            foreach (var item in gml.EnumerateArray())
            {
                any = true;
                if (item.TryGetProperty("gameMode", out var gm) && gm.ValueKind == JsonValueKind.Number
                    && gm.GetInt32() == 1)
                    return true;
            }
            if (any) return false;
        }
        return func.TryGetProperty("gameMode", out var top) && top.ValueKind == JsonValueKind.Number
               && top.GetInt32() == 1;
    }

    private static void ApplyEqNames(DeviceCapabilities caps, Dictionary<byte, string> names)
    {
        caps.EqPresets = new Dictionary<string, byte>();
        caps.EqNames = new Dictionary<byte, string>(names);
        foreach (var (k, v) in names) caps.EqPresets[v] = k;
    }

    private static string ModeKey(int type) => type switch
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
        _ => "Mode" + type,
    };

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

    private static int MainRank(string key) => key switch
    {
        "NC" => 0, "Smart" => 0,
        "Transparency" => 1,
        "Adaptive" => 2,
        "Off" => 99,
        _ => 50,
    };

    private static void BuildAncOptions(JsonElement nrm, DeviceCapabilities caps)
    {
        var idxToName = caps.AncIndexToName;
        var nameToIdx = caps.AncNameToIndex;
        var options = new List<AncOption>();

        foreach (var entry in nrm.EnumerateArray())
        {
            if (!entry.TryGetProperty("modeType", out var mt)) continue;
            int type = mt.GetInt32();
            string key = ModeKey(type);
            byte ownIdx = entry.TryGetProperty("protocolIndex", out var pi) ? pi.GetByte() : (byte)0;

            var hasChildren = entry.TryGetProperty("subModes", out var children)
                              && children.ValueKind == JsonValueKind.Array;

            var childOpts = new List<AncOption>();
            if (hasChildren)
            {
                foreach (var child in children.EnumerateArray())
                {
                    if (!child.TryGetProperty("protocolIndex", out var cpi)) continue;
                    int ctype = child.TryGetProperty("modeType", out var cmt) ? cmt.GetInt32() : type;
                    byte cidx = cpi.GetByte();
                    string ckey = ModeKey(ctype);
                    RegisterFlat(idxToName, nameToIdx, cidx, ckey);
                    childOpts.Add(new AncOption { Key = ckey, Label = AncLabel(ckey), ProtocolIndex = cidx, Sendable = true });
                }
            }

            if (childOpts.Count == 1 && childOpts[0].Key == key)
            {
                var only = childOpts[0];
                RegisterFlat(idxToName, nameToIdx, ownIdx, key);
                nameToIdx[key] = ownIdx;
                if (only.ProtocolIndex != ownIdx)
                    idxToName[only.ProtocolIndex] = key;
                options.Add(new AncOption { Key = key, Label = AncLabel(key), ProtocolIndex = ownIdx, Sendable = true });
                continue;
            }

            if (childOpts.Count > 0)
            {
                options.Add(new AncOption { Key = key, Label = AncLabel(key), ProtocolIndex = ownIdx, Sendable = false, Children = childOpts });
            }
            else
            {
                RegisterFlat(idxToName, nameToIdx, ownIdx, key);
                options.Add(new AncOption { Key = key, Label = AncLabel(key), ProtocolIndex = ownIdx, Sendable = true });
            }
        }

        options.Sort((a, b) => MainRank(a.Key).CompareTo(MainRank(b.Key)));
        foreach (var o in options) o.Children.Sort((a, b) => MainRank(a.Key).CompareTo(MainRank(b.Key)));
        caps.AncOptions = options;
    }

    private static void RegisterFlat(Dictionary<byte, string> idxToName, Dictionary<string, byte> nameToIdx, byte idx, string name)
    {
        idxToName[idx] = name;
        if (!nameToIdx.ContainsKey(name)) nameToIdx[name] = idx;
    }

    private static string Normalize(string name) =>
        new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
