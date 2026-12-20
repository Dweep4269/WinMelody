using System.IO;
using System.Text.Json;
using BudsTrayApp.Core.Models;
using BudsTrayApp.UI.ViewModels;

namespace CatalogCheck;

/// <summary>
/// Focused offline checks for WinMelody's normalised device catalog (ticket 12).
/// Run with: dotnet run --project tools/catalog-check/CatalogCheck.csproj
/// </summary>
internal static partial class Program
{
    private static int _checks;
    private static int _failures;

    private static int Main()
    {
        try
        {
            var repoRoot = FindRepoRoot();
            CheckCatalogFile(repoRoot);
            CheckLoader(repoRoot);
            CheckAllModelCapabilities(repoRoot);
            CheckReferenceModel();
            CheckEqLabelsAndOverrides();
            CheckAddedAndFallbackModels();
            CheckCapabilityPresentation();
            CheckNoStaleDataReferences(repoRoot);
            CheckSemanticVectors();
            CheckProtocolVectors();
        }
        catch (Exception ex)
        {
            Fail($"unexpected exception: {ex}");
        }

        Console.WriteLine(_failures == 0
            ? $"OK: {_checks} catalog checks passed"
            : $"FAILED: {_failures} of {_checks} catalog checks failed");
        return _failures == 0 ? 0 : 1;
    }

    private static string FindRepoRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "BudsTrayApp.csproj"))
                    && File.Exists(Path.Combine(dir.FullName, "Data", "device-catalog.json")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new InvalidOperationException("repository root not found");
    }

    private static void CheckCatalogFile(string repoRoot)
    {
        var path = Path.Combine(repoRoot, "Data", "device-catalog.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;

        Eq(root.GetProperty("schema").GetString(), "winmelody.device-catalog", "schema name");
        Eq(root.GetProperty("schemaVersion").GetInt32(), 1, "schema version");

        var prov = root.GetProperty("provenance");
        Eq(prov.GetProperty("sourceApplication").GetString(), "com.oplus.melody", "provenance source app");
        Eq(prov.GetProperty("sourceVersionName").GetString(), "16.9.0", "provenance source version");
        Eq(prov.GetProperty("sourceVersionCode").GetInt32(), 16009000, "provenance source versionCode");
        Eq(prov.GetProperty("sourceWhitelistFormat").GetString(), "melody_app_export", "provenance whitelist format");
        Eq(prov.GetProperty("sourceSigningCertSha256Prefix").GetString(), "b0a9bbfc05ee", "provenance cert prefix");
        Eq(prov.GetProperty("generatedOn").GetString(), "2026-12-20", "provenance generated date");
        Eq(prov.GetProperty("generator").GetString(), "tools/build_device_catalog.py", "provenance generator");
        Check(prov.GetProperty("sourceWhitelistSha256").GetString() is { Length: 64 }, "provenance whitelist hash present");

        var models = root.GetProperty("models").EnumerateArray().ToList();
        Eq(models.Count, 114, "catalog model count");
        Eq(models.Select(m => m.GetProperty("productId").GetString()).Distinct().Count(), 114, "unique product ids");

        var brands = models.GroupBy(m => m.GetProperty("brand").GetString() ?? "")
            .ToDictionary(g => g.Key, g => g.Count());
        Eq(brands.GetValueOrDefault("OPPO"), 57, "OPPO count");
        Eq(brands.GetValueOrDefault("OnePlus"), 31, "OnePlus count");
        Eq(brands.GetValueOrDefault("realme"), 26, "realme count");

        var summary = root.GetProperty("summary");
        Eq(summary.GetProperty("totalModels").GetInt32(), 114, "summary totalModels");
        Eq(summary.GetProperty("brands").GetProperty("OPPO").GetInt32(), 57, "summary OPPO");
        Eq(summary.GetProperty("brands").GetProperty("OnePlus").GetInt32(), 31, "summary OnePlus");
        Eq(summary.GetProperty("brands").GetProperty("realme").GetInt32(), 26, "summary realme");
        Eq(summary.GetProperty("eqLabelCount").GetInt32(), 41, "summary eqLabelCount");

        var ids = models.Select(m => m.GetProperty("productId").GetString()!).ToHashSet();
        Check(ids.Contains("063C14"), "063C14 present");
        Check(ids.Contains("06F450"), "06F450 OPPO Enco Buds3s present");
        Check(ids.Contains("067852"), "067852 realme TechLife Buds T500 Pro present");
        string[] dropped =
        {
            "050412", "060812", "060C12", "061412", "061812", "062812", "064412", "065052", "065852", "065C14",
            "1B5374", "3D59CF", "49074B", "693878", "8CD10F", "A5FD66", "BA5D56", "C1E2B1", "C70A6D", "C70A6E",
            "C70A6F", "C70A70", "C70A75", "E3009F", "F85450",
        };
        foreach (var id in dropped) Check(!ids.Contains(id), $"dropped Data-only model {id} absent");

        var modelRefs = models.ToDictionary(m => m.GetProperty("productId").GetString()!, m => m);
        var defaultColorIds = modelRefs.Where(kv => kv.Value.TryGetProperty("defaultColor", out _))
            .Select(kv => kv.Key).OrderBy(x => x).ToArray();
        Eq(string.Join(",", defaultColorIds),
            "050010,050410,050414,050810,060410,060412,060810,061010,062C10",
            "defaultColor ids");
        Eq(modelRefs["050414"].GetProperty("defaultColor").GetInt32(), 2, "050414 defaultColor");
        Check(!modelRefs["063C14"].TryGetProperty("defaultColor", out _), "063C14 has no defaultColor");

        var eq = root.GetProperty("eqLabels");
        var byMode = eq.GetProperty("byModeType");
        Eq(byMode.EnumerateObject().Count(), 41, "EQ label count");
        for (var mt = 1; mt <= 41; mt++)
            Check(byMode.TryGetProperty(mt.ToString(), out var l) && !string.IsNullOrWhiteSpace(l.GetString()),
                $"EQ label for modeType {mt}");
        Eq(byMode.GetProperty("1").GetString(), "Classic", "EQ modeType 1 label");
        Eq(byMode.GetProperty("11").GetString(), "Balanced (Default)", "EQ modeType 11 label");
        Eq(byMode.GetProperty("41").GetString(), "Clear & crisp", "EQ modeType 41 label");
        Eq(eq.GetProperty("default").GetString(), "Default", "EQ default label");
        var overrides = eq.GetProperty("overrides");
        Eq(overrides.GetProperty("oppoEncoR").GetProperty("4").GetString(), "Gentle", "EQ Enco R modeType 4 override");
        Eq(overrides.GetProperty("equalizerVersion2").GetProperty("1").GetString(), "Nature Balance",
            "EQ equalizer==2 modeType 1 override");
    }

    private static void CheckLoader(string repoRoot)
    {
        var asm = typeof(DeviceCapabilities).Assembly;
        var resources = asm.GetManifestResourceNames();
        Check(resources.Contains("BudsTrayApp.Data.device-catalog.json"), "catalog embedded resource present");
        Check(!resources.Any(r => r.Contains("DeviceModels", StringComparison.OrdinalIgnoreCase)
                                  || r.Contains("EqModeNames", StringComparison.OrdinalIgnoreCase)),
            "no legacy catalog/eq resources embedded");

        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, "Data", "device-catalog.json")));
        var models = doc.RootElement.GetProperty("models").EnumerateArray().ToList();
        var brandCounts = new Dictionary<string, int> { ["OPPO"] = 0, ["OnePlus"] = 0, ["realme"] = 0 };
        foreach (var m in models)
        {
            var id = m.GetProperty("productId").GetString()!;
            var name = m.GetProperty("name").GetString()!;
            var brand = m.GetProperty("brand").GetString()!;
            var caps = DeviceCapabilities.DetectById(id, name);
            Check(caps != null, $"loader resolves {id}");
            if (caps == null) continue;
            Eq(caps.ModelId, id, $"{id} ModelId");
            Eq(caps.ModelName, name, $"{id} ModelName");
            Eq(caps.Brand, brand, $"{id} Brand");
            brandCounts[brand] = brandCounts.GetValueOrDefault(brand) + 1;

            var supportSpp = !m.TryGetProperty("supportSpp", out var sp) || sp.GetBoolean();
            var protocolType = m.TryGetProperty("protocolType", out var pt) ? pt.GetInt32() : 1;
            Eq(caps.SupportSpp, supportSpp, $"{id} SupportSpp");
            Eq(caps.ProtocolType, protocolType, $"{id} ProtocolType");
            Eq(caps.IsSupported, supportSpp && protocolType != 0, $"{id} IsSupported");
            var expectedColor = m.TryGetProperty("defaultColor", out var dc)
                ? dc.GetInt32().ToString()
                : "3";
            Eq(caps.ColorId, expectedColor, $"{id} ColorId/defaultColor fallback");
        }
        Eq(brandCounts["OPPO"], 57, "loader OPPO count");
        Eq(brandCounts["OnePlus"], 31, "loader OnePlus count");
        Eq(brandCounts["realme"], 26, "loader realme count");

        var names = DeviceCapabilities.GetModelNames();
        Eq(names.Distinct().Count(), 112, "unique display names (two duplicate OnePlus names)");
        Check(names.Contains("OnePlus Buds 3"), "GetModelNames contains OnePlus Buds 3");
        Check(names.Contains("realme TechLife Buds T500 Pro"), "GetModelNames contains realme TechLife Buds T500 Pro");
    }

    private static void CheckAllModelCapabilities(string repoRoot)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, "Data", "device-catalog.json")));
        foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
        {
            var id = m.GetProperty("productId").GetString()!;
            var name = m.GetProperty("name").GetString()!;
            var caps = DeviceCapabilities.DetectById(id, name);
            if (caps == null) { Check(false, $"{id} capabilities resolved"); continue; }
            var hasCaps = m.TryGetProperty("capabilities", out var func) && func.ValueKind == JsonValueKind.Object;
            Check(caps.HasCustomEq == (hasCaps && FlagOn(func, "customEqualizer")), $"{id} HasCustomEq parity");
            Check(caps.HasDolbyAtmos == (hasCaps && FlagOn(func, "dolbyAtmos")), $"{id} HasDolbyAtmos parity");
            Check(caps.HasWearDetection == (hasCaps && FlagOn(func, "wearDetection")), $"{id} HasWearDetection parity");
            Check(caps.HasFindDevice == (hasCaps && FlagOn(func, "findDevice")), $"{id} HasFindDevice parity");
            Check(caps.HasHiResAudio == (hasCaps && (FlagOn(func, "highAudio") || FlagOn(func, "highToneQuality"))), $"{id} HasHiResAudio parity");
            Check(caps.HasClickTakePic == (hasCaps && (FlagOn(func, "clickTakePic") || func.TryGetProperty("clickTakePicNew", out _))), $"{id} HasClickTakePic parity");
            Check(caps.HasBassEngine == (hasCaps && FlagOn(func, "bassEngineSupport")), $"{id} HasBassEngine parity");
            Check(caps.HasHearingEnhancement == (hasCaps && (FlagOn(func, "hearingEnhancement") || FlagOn(func, "hearingEnhancementNew"))), $"{id} HasHearingEnhancement parity");
            Check(caps.HasFitDetection == (hasCaps && FlagOn(func, "fitDetection")), $"{id} HasFitDetection parity");
            Check(caps.HasEarScan == (hasCaps && FlagOn(func, "earScan")), $"{id} HasEarScan parity");
            Check(caps.HasDiagnostic == (hasCaps && FlagOn(func, "diagnostic")), $"{id} HasDiagnostic parity");
            Check(caps.HasFirmwareUpdate == (hasCaps && FlagOn(func, "autoFirmwareUpdate")), $"{id} HasFirmwareUpdate parity");

            var spatial = hasCaps && func.TryGetProperty("spatialTypes", out var st) && st.ValueKind == JsonValueKind.Array
                ? string.Join(",", st.EnumerateArray().Select(v => v.GetInt32()))
                : "";
            Eq(string.Join(",", caps.SpatialTypes), spatial, $"{id} SpatialTypes parity");

            var expectedTouch = new List<string>();
            if (m.TryGetProperty("touchControls", out var touchControls) && touchControls.ValueKind == JsonValueKind.Object)
                foreach (var group in new[] { "media", "call", "music", "lists" })
                    if (touchControls.TryGetProperty(group, out var items) && items.ValueKind == JsonValueKind.Array)
                        foreach (var item in items.EnumerateArray())
                            expectedTouch.Add($"{group}:{JsonInt(item, "action")}:{JsonInt(item, "support")}:{JsonInt(item, "ear")}");
            Eq(string.Join(",", caps.TouchControls.Select(t => $"{t.Group}:{t.Action}:{t.Support}:{t.Ear}")),
                string.Join(",", expectedTouch), $"{id} touch controls parity");
            Eq(caps.HasTouchControls, expectedTouch.Count > 0, $"{id} HasTouchControls parity");
            bool hasKeyDefinitions = touchControls.ValueKind == JsonValueKind.Object
                && ((touchControls.TryGetProperty("media", out var mediaItems) && mediaItems.ValueKind == JsonValueKind.Array && mediaItems.GetArrayLength() > 0)
                    || (touchControls.TryGetProperty("call", out var callItems) && callItems.ValueKind == JsonValueKind.Array && callItems.GetArrayLength() > 0));
            Eq(caps.HasKeyFunction, hasKeyDefinitions, $"{id} HasKeyFunction parity");

            var dual = hasCaps && func.TryGetProperty("multiDevicesConnect", out var mdc) && mdc.GetInt32() >= 1;
            if (!dual && m.TryGetProperty("multiConnect", out var mc)
                && mc.TryGetProperty("functions", out var fn) && fn.GetArrayLength() > 0)
                dual = true;
            Eq(caps.HasDualDevice, dual, $"{id} HasDualDevice parity");

            var presetCount = m.TryGetProperty("equalizerPresets", out var presets) ? presets.GetArrayLength() : 0;
            Eq(caps.EqNames.Count, presetCount == 0 ? 1 : presetCount, $"{id} EQ preset count parity");
            Eq(caps.EqPresets.Count, presetCount == 0 ? 1 : presetCount, $"{id} EqPresets count parity");
            Eq(caps.HasEqPresets, presetCount > 0, $"{id} HasEqPresets parity");
            if (presetCount == 0)
                Eq(caps.EqNames.GetValueOrDefault((byte)0), "Default", $"{id} default EQ fallback");
            else
                foreach (var p in presets.EnumerateArray())
                {
                    var idx = p.GetProperty("protocolIndex").GetByte();
                    Eq(caps.EqNames.GetValueOrDefault(idx), p.GetProperty("label").GetString(), $"{id} EQ label idx {idx}");
                }

            var noiseCount = m.TryGetProperty("noiseControlModes", out var nrm) ? nrm.GetArrayLength() : 0;
            Eq(caps.AncOptions.Count, noiseCount, $"{id} ANC option count parity");
            var adaptive = noiseCount > 0 && nrm.EnumerateArray().Any(n => n.TryGetProperty("subModes", out _));
            Eq(caps.HasAdaptiveAnc, adaptive, $"{id} HasAdaptiveAnc parity");

            var hasGameSound = false; byte gameSoundType = 0;
            var mutexes = new List<int>();
            if (m.TryGetProperty("gameSound", out var gs))
            {
                if (gs.TryGetProperty("types", out var types))
                    foreach (var t in types.EnumerateArray())
                    {
                        var tv = t.GetProperty("type").GetInt32();
                        if (tv != 0) { hasGameSound = true; gameSoundType = (byte)tv; break; }
                    }
                if (gs.TryGetProperty("mutexes", out var mx))
                    mutexes.AddRange(mx.EnumerateArray().Select(v => v.GetInt32()));
            }
            Eq(caps.HasGameSound, hasGameSound, $"{id} HasGameSound parity");
            Eq(caps.GameSoundType, gameSoundType, $"{id} GameSoundType parity");
            Eq(string.Join(",", caps.GameSoundMutexes.OrderBy(v => v)), string.Join(",", mutexes.OrderBy(v => v)), $"{id} GameSoundMutexes parity");
            Eq(caps.GameSoundMutexEq, mutexes.Contains(1) || mutexes.Contains(3), $"{id} GameSoundMutexEq parity");
            Eq(caps.GameSoundMutexSpatial, mutexes.Contains(2), $"{id} GameSoundMutexSpatial parity");
            Eq(caps.HasGameMode, hasGameSound || (hasCaps && LegacyGameModeFlag(func)), $"{id} HasGameMode parity");
        }
    }

    private static int JsonInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : 0;

    private static bool LegacyGameModeFlag(JsonElement capabilities)
    {
        if (capabilities.TryGetProperty("gameModeList", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            bool any = false;
            foreach (var item in list.EnumerateArray())
            {
                any = true;
                if (JsonInt(item, "gameMode") == 1) return true;
            }
            if (any) return false;
        }
        return JsonInt(capabilities, "gameMode") == 1;
    }

    private static bool FlagOn(JsonElement func, string key) =>
        func.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.GetInt32() >= 1;

    private static void CheckReferenceModel()
    {
        var b3 = DeviceCapabilities.DetectById("063C14", "OnePlus Buds 3");
        Check(b3 != null, "063C14 resolves");
        if (b3 == null) return;
        Eq(b3.ModelName, "OnePlus Buds 3", "063C14 name");
        Eq(b3.Brand, "OnePlus", "063C14 brand");
        Eq(b3.ColorId, "3", "063C14 colour fallback (no catalog defaultColor)");
        Eq(b3.SppServiceUuid, "0000079A-D102-11E1-9B23-00025B00A5A5", "063C14 SPP UUID");
        Check(b3.SupportSpp && b3.IsSupported, "063C14 supported");
        Eq(b3.ProtocolType, 1, "063C14 protocol type");
        Check(b3.HasCustomEq, "063C14 custom EQ");
        Check(b3.HasDolbyAtmos, "063C14 Dolby Atmos");
        Check(b3.HasHiResAudio, "063C14 hi-res audio");
        Check(b3.HasWearDetection, "063C14 wear detection");
        Check(b3.HasFindDevice, "063C14 find device");
        Check(b3.HasClickTakePic, "063C14 click take pic");
        Check(b3.HasHearingEnhancement, "063C14 hearing enhancement");
        Check(b3.HasEarScan, "063C14 ear scan");
        Check(b3.HasBassEngine, "063C14 bass engine");
        Check(b3.HasDiagnostic, "063C14 diagnostic");
        Check(b3.HasFitDetection, "063C14 fit detection");
        Check(b3.HasDualDevice, "063C14 dual device");
        Eq(b3.MultiDevicesConnect, 1, "063C14 multiDevicesConnect");
        Check(!b3.HasMultiConnectManage, "063C14 multi-connect manage (v1 only)");
        Check(!b3.HasGameMode && !b3.HasGameSound, "063C14 no game sound in 16.9.0 profile");
        Check(!b3.HasAutoSwitchLink && !b3.HasCustomDress, "063C14 no legacy Data-only flags");
        Eq(string.Join(",", b3.SpatialTypes), "0,1", "063C14 spatial types");

        Eq(b3.EqPresets.Count, 4, "063C14 EQ preset count");
        Eq(b3.EqPresets.GetValueOrDefault("Balanced (Default)"), (byte)0, "063C14 EQ 0 label/index");
        Eq(b3.EqPresets.GetValueOrDefault("Clear Vocals"), (byte)2, "063C14 EQ 2 label/index");
        Eq(b3.EqPresets.GetValueOrDefault("Bass"), (byte)1, "063C14 EQ 1 label/index");
        Eq(b3.EqPresets.GetValueOrDefault("Bold"), (byte)3, "063C14 EQ 3 label/index");
        Eq(b3.EqNames.GetValueOrDefault((byte)3), "Bold", "063C14 EqNames[3]");
        Eq(b3.DefaultEqPreset, "Balanced (Default)", "063C14 default EQ preset");

        Check(b3.HasAdaptiveAnc && !b3.IsLegacyAnc, "063C14 adaptive ANC");
        var nc = b3.AncOptions.FirstOrDefault(o => o.Key == "NC");
        Check(nc != null && !nc.Sendable && nc.ProtocolIndex == 1, "063C14 NC parent option");
        Eq(string.Join(",", nc?.Children.Select(c => c.Key) ?? []), "Smart,Deep,Medium,Light", "063C14 NC children keys");
        Eq(string.Join(",", nc?.Children.Select(c => c.ProtocolIndex) ?? []), "7,4,5,6", "063C14 NC children indices");
        var off = b3.AncOptions.FirstOrDefault(o => o.Key == "Off");
        var trans = b3.AncOptions.FirstOrDefault(o => o.Key == "Transparency");
        Check(off is { Sendable: true, ProtocolIndex: 0 } && trans is { Sendable: true, ProtocolIndex: 2 },
            "063C14 Off/Transparency options");
        Eq(b3.AncIndexToName.GetValueOrDefault((byte)7), "Smart", "063C14 ANC index 7");
        Eq(b3.AncIndexToName.GetValueOrDefault((byte)4), "Deep", "063C14 ANC index 4");
        Eq(b3.AncIndexToName.GetValueOrDefault((byte)5), "Medium", "063C14 ANC index 5");
        Eq(b3.AncIndexToName.GetValueOrDefault((byte)6), "Light", "063C14 ANC index 6");
        Eq(b3.AncIndexToName.GetValueOrDefault((byte)3), "Off", "063C14 ANC index 3");
        Eq(b3.AncIndexToName.GetValueOrDefault((byte)8), "Transparency", "063C14 ANC index 8");
        Eq(b3.AncNameToIndex.GetValueOrDefault("Off"), (byte)0, "063C14 Off index");
        Eq(b3.AncNameToIndex.GetValueOrDefault("Transparency"), (byte)2, "063C14 Transparency index");
        Eq(b3.AncNameToIndex.GetValueOrDefault("Smart"), (byte)7, "063C14 Smart index");
        Eq(b3.AncNameToIndex.GetValueOrDefault("Deep"), (byte)4, "063C14 Deep index");
        Eq(b3.AncNameToIndex.GetValueOrDefault("Medium"), (byte)5, "063C14 Medium index");
        Eq(b3.AncNameToIndex.GetValueOrDefault("Light"), (byte)6, "063C14 Light index");

        var forced = DeviceCapabilities.ForceModel("OnePlus Buds 3");
        Eq(forced.ModelId, "063C14", "ForceModel OnePlus Buds 3");
        Eq(DeviceCapabilities.Detect("OnePlus Buds 3").ModelId, "063C14", "Detect OnePlus Buds 3");
    }

    private static void CheckEqLabelsAndOverrides()
    {
        var encoR = DeviceCapabilities.DetectById("063010", "OPPO Enco R");
        Check(encoR != null, "063010 resolves");
        if (encoR != null)
        {
            Eq(encoR.EqNames.GetValueOrDefault((byte)0), "Nature Balance", "Enco R modeType 1 override");
            Eq(encoR.EqNames.GetValueOrDefault((byte)1), "Bass boost", "Enco R modeType 2 override");
            Eq(encoR.EqNames.GetValueOrDefault((byte)2), "Clear vocals", "Enco R modeType 3 override");
            Eq(encoR.EqNames.GetValueOrDefault((byte)3), "Gentle", "Enco R modeType 4 override");
            Eq(encoR.EqPresets.Count, 4, "Enco R preset count");
        }

        var air2 = DeviceCapabilities.DetectById("063410", "OPPO Enco Air2");
        Check(air2 != null, "063410 resolves");
        if (air2 != null)
        {
            Eq(air2.EqNames.GetValueOrDefault((byte)0), "Nature Balance", "Enco Air2 modeType 1 override");
            Eq(air2.EqNames.GetValueOrDefault((byte)2), "Clear vocals", "Enco Air2 modeType 3 override");
            Eq(air2.EqPresets.Count, 3, "Enco Air2 preset count");
        }

        var eq2 = DeviceCapabilities.DetectById("06F010", "OPPO Enco Air4s");
        Check(eq2 != null, "06F010 resolves");
        if (eq2 != null)
        {
            Eq(eq2.EqNames.GetValueOrDefault((byte)0), "Nature Balance", "equalizer==2 modeType 1 override");
            Eq(eq2.EqNames.GetValueOrDefault((byte)1), "Bass boost", "equalizer==2 modeType 2 override");
            Eq(eq2.EqNames.GetValueOrDefault((byte)2), "Clear vocals", "equalizer==2 modeType 3 override");
        }

        var clip2 = DeviceCapabilities.DetectById("06E010", "OPPO Enco Clip2");
        Check(clip2 != null, "06E010 resolves");
        if (clip2 != null)
        {
            Eq(clip2.EqPresets.Count, 5, "Enco Clip2 preset count");
            Eq(clip2.EqPresets.GetValueOrDefault("Clear & crisp"), (byte)1, "Enco Clip2 modeType 41 preset");
            Eq(clip2.EqNames.GetValueOrDefault((byte)1), "Clear & crisp", "Enco Clip2 EqNames[1]");
            Eq(clip2.EqPresets.GetValueOrDefault("Ultimate sound"), (byte)0, "Enco Clip2 modeType 26 label");
            Check(clip2.HasDualDevice && clip2.MultiDevicesConnect == 2 && clip2.HasMultiConnectManage,
                "Enco Clip2 multi-connect v2 + unpair");
        }
    }

    private static void CheckAddedAndFallbackModels()
    {
        var t500pro = DeviceCapabilities.DetectById("067852", "realme TechLife Buds T500 Pro");
        Check(t500pro != null, "067852 resolves");
        if (t500pro != null)
        {
            Eq(t500pro.Brand, "realme", "067852 brand");
            Eq(t500pro.EqPresets.GetValueOrDefault("Default"), (byte)0, "067852 default EQ fallback");
            Check(t500pro.HasFindDevice && t500pro.HasClickTakePic, "067852 flags");
        }

        var buds3s = DeviceCapabilities.DetectById("06F450", "OPPO Enco Buds3s");
        Check(buds3s != null, "06F450 resolves");
        if (buds3s != null)
        {
            Eq(buds3s.Brand, "OPPO", "06F450 brand");
            Eq(buds3s.EqPresets.Count, 3, "06F450 preset count");
            Eq(buds3s.EqNames.GetValueOrDefault((byte)0), "Ultimate sound", "06F450 EQ 0");
            Eq(buds3s.EqNames.GetValueOrDefault((byte)1), "Thundering bass", "06F450 EQ 1");
            Eq(buds3s.EqNames.GetValueOrDefault((byte)2), "Pure vocals", "06F450 EQ 2");
            Check(buds3s.HasCustomEq && buds3s.HasDualDevice, "06F450 custom EQ + dual device");
        }

        Check(DeviceCapabilities.DetectById("065C14") == null, "dropped 065C14 not resolved");
        Check(DeviceCapabilities.DetectById("3D59CF") == null, "dropped 3D59CF not resolved");
        Eq(DeviceProfileLoader.LocalizedEqName("Clear & crisp"), "Clear & crisp", "English EQ label fallback");
    }

    private static void CheckCapabilityPresentation()
    {
        var b3 = DeviceCapabilities.DetectById("063C14", "OnePlus Buds 3");
        Check(b3 != null, "presentation 063C14 resolves");
        if (b3 != null)
        {
            var p = CapabilityPresentation.Build(b3);
            Check(p.ShowAnc, "063C14 show ANC");
            Eq(p.AncGroups.Count, 3, "063C14 ANC group count");
            Eq(string.Join(",", p.AncGroups.Select(g => g.Key)), "NC,Transparency,Off", "063C14 ANC top-level order");
            var nc = p.AncGroups.FirstOrDefault(g => g.Key == "NC");
            Check(nc != null && !nc.Sendable && nc.Label == "Noise Cancellation", "063C14 NC parent label/sendability");
            if (nc != null)
            {
                Eq(string.Join(",", nc.Children.Select(c => c.Label)), "Smart (Adaptive),Max,Moderate,Mild", "063C14 NC child labels");
                Eq(string.Join(",", nc.Children.Select(c => c.ProtocolIndex)), "7,4,5,6", "063C14 NC child indices");
                Check(nc.Children.All(c => c.Sendable), "063C14 NC children sendable");
            }
            var transparency = p.AncGroups.FirstOrDefault(g => g.Key == "Transparency");
            var off = p.AncGroups.FirstOrDefault(g => g.Key == "Off");
            Check(transparency is { Sendable: true, ProtocolIndex: 2 }, "063C14 Transparency option");
            Check(off is { Sendable: true, ProtocolIndex: 0 }, "063C14 Off option");

            var activeGroup = CapabilityPresentation.ApplyAncSelection(p.AncGroups, "Deep");
            Check(activeGroup != null && activeGroup.Key == "NC" && activeGroup.IsSelected, "063C14 active NC parent");
            if (nc != null)
                Eq(string.Join(",", nc.Children.Where(c => c.IsSelected).Select(c => c.Key)), "Deep", "063C14 active child Deep");
            CapabilityPresentation.ApplyAncSelection(p.AncGroups, "Off");
            Check(off is { IsSelected: true } && nc is { IsSelected: false }, "063C14 Off selection clears NC");
            Check(CapabilityPresentation.ApplyAncSelection(p.AncGroups, "?") == null, "063C14 unknown ANC selection clears state");

            Check(p.ShowEq, "063C14 show EQ");
            Eq(string.Join(",", p.EqPresets.Select(e => e.Label)), "Balanced (Default),Bass,Clear Vocals,Bold", "063C14 EQ labels ordered");
            Eq(string.Join(",", p.EqPresets.Select(e => e.Id)), "0,1,2,3", "063C14 EQ ids ordered");

            Check(p.ShowSpatialAudio && !p.ShowSpatialSound, "063C14 spatial audio visible before probe");
            var v2 = DeviceCapabilities.DetectById("063C14", "OnePlus Buds 3")!;
            v2.ResolveSpatialProtocol(new HashSet<ushort> { 0x012A });
            var pv2 = CapabilityPresentation.Build(v2);
            Check(pv2.ShowSpatialAudio && !pv2.ShowSpatialSound, "063C14 spatial audio V2 after probe");
            var legacy = DeviceCapabilities.DetectById("063C14", "OnePlus Buds 3")!;
            legacy.ResolveSpatialProtocol(new HashSet<ushort>());
            var plegacy = CapabilityPresentation.Build(legacy);
            Check(!plegacy.ShowSpatialAudio && plegacy.ShowSpatialSound, "063C14 spatial sound legacy after probe");

            Check(p.ShowBassEngine, "063C14 show bass");
            Check(!p.ShowGameMode, "063C14 hide game mode");
            Check(p.ShowDualDevice && !p.ShowDualDeviceManage, "063C14 dual device toggle (v1, no manage)");
            Check(p.ShowTouchControls, "063C14 show touch controls");
            Check(p.ShowWearDetection, "063C14 show wear detection");
            Check(p.ShowFindDevice, "063C14 show find device");
            Check(p.ShowDeviceInfo && p.HasAnyControls, "063C14 device info and controls");
        }

        var minimal = DeviceCapabilities.DetectById("066812", "realme Buds Air8");
        Check(minimal != null, "presentation 066812 resolves");
        if (minimal != null)
        {
            var p = CapabilityPresentation.Build(minimal);
            Check(!p.ShowAnc && p.AncGroups.Count == 0, "066812 hides ANC");
            Check(!p.ShowEq, "066812 hides EQ");
            Eq(p.EqPresets.Count, 1, "066812 EQ fallback count");
            Eq(p.EqPresets[0].Label, "Default", "066812 EQ fallback label");
            Eq(p.EqPresets[0].Id, (byte)0, "066812 EQ fallback id");
            Check(!p.ShowSpatialAudio && !p.ShowSpatialSound, "066812 hides spatial");
            Check(!p.ShowBassEngine, "066812 hides bass");
            Check(!p.ShowGameMode, "066812 hides game mode");
            Check(!p.ShowDualDevice && !p.ShowDualDeviceManage, "066812 hides dual device");
            Check(!p.ShowTouchControls, "066812 hides touch controls");
            Check(!p.ShowWearDetection, "066812 hides wear detection");
            Check(p.ShowFindDevice, "066812 shows find device");
        }

        var encoFree = DeviceCapabilities.DetectById("060410", "OPPO Enco Free");
        Check(encoFree != null, "presentation 060410 resolves");
        if (encoFree != null)
        {
            var p = CapabilityPresentation.Build(encoFree);
            Check(!p.ShowAnc && !p.ShowEq && !p.ShowSpatialAudio && !p.ShowSpatialSound &&
                  !p.ShowBassEngine && !p.ShowGameMode && !p.ShowDualDevice,
                "060410 hides unsupported sections");
            Check(p.ShowTouchControls, "060410 catalog touch controls visible");
        }

        var flowBuds = DeviceCapabilities.DetectById("067414");
        if (flowBuds != null)
        {
            var p = CapabilityPresentation.Build(flowBuds);
            Check(p.ShowGameMode, "067414 game mode visible");
            Check(p.ShowTouchControls, "067414 touch controls visible");
        }

        var empty = CapabilityPresentation.Build(new DeviceCapabilities());
        Check(empty.AncGroups.Count == 0 && !empty.ShowAnc, "empty caps no ANC");
        Check(!empty.ShowEq && empty.EqPresets.Count == 1 && empty.EqPresets[0].Label == "Default" && empty.EqPresets[0].Id == 0,
            "empty caps Default EQ fallback");
        Check(!empty.ShowSpatialAudio && !empty.ShowSpatialSound && !empty.ShowBassEngine && !empty.ShowGameMode &&
              !empty.ShowDualDevice && !empty.ShowTouchControls && !empty.ShowWearDetection && !empty.ShowFindDevice,
            "empty caps hide controls");
        Check(!empty.HasAnyControls, "empty caps minimal device");
        Check(CapabilityPresentation.ApplyAncSelection(empty.AncGroups, "Deep") == null, "empty ANC selection safe");

        var nullSections = CapabilityPresentation.Build(null);
        Check(nullSections.EqPresets.Count == 1 && !nullSections.HasAnyControls, "null caps safe fallback");

        var unknown = CapabilityPresentation.Build(DeviceCapabilities.Detect("Brand New Unrecognized Model"));
        Check(unknown.AncGroups.Count == 0 && !unknown.ShowAnc && !unknown.ShowEq &&
              unknown.EqPresets.Count == 1 && unknown.EqPresets[0].Label == "Default" && !unknown.HasAnyControls,
            "unknown model safe defaults");
    }

    private static void CheckNoStaleDataReferences(string repoRoot)
    {
        var dataDir = Path.Combine(repoRoot, "Data");
        Check(!File.Exists(Path.Combine(dataDir, "DeviceModels.json")), "Data/DeviceModels.json removed");
        Check(!File.Exists(Path.Combine(dataDir, "EqModeNames.json")), "Data/EqModeNames.json removed");
        foreach (var loc in new[] { ".en", ".de", ".ru" })
            Check(!File.Exists(Path.Combine(dataDir, $"EqModeNames{loc}.json")), $"Data/EqModeNames{loc}.json removed");

        var csproj = File.ReadAllText(Path.Combine(repoRoot, "BudsTrayApp.csproj"));
        Check(!csproj.Contains("DeviceModels.json", StringComparison.Ordinal), "csproj has no DeviceModels.json");
        Check(!csproj.Contains("EqModeNames", StringComparison.Ordinal), "csproj has no EqModeNames");
        Check(csproj.Contains("Data\\device-catalog.json", StringComparison.Ordinal), "csproj embeds device-catalog.json");

        var loader = File.ReadAllText(Path.Combine(repoRoot, "Core", "Models", "DeviceProfileLoader.cs"));
        Check(!loader.Contains("DeviceModels.json", StringComparison.Ordinal), "loader has no DeviceModels.json reference");
        Check(!loader.Contains("EqModeNames", StringComparison.Ordinal), "loader has no EqModeNames reference");
        Check(File.Exists(Path.Combine(repoRoot, "tools", "build_device_catalog.py")), "catalog generator present");
    }

    private static void Fail(string message)
    {
        _checks++;
        _failures++;
        Console.Error.WriteLine($"FAIL: {message}");
    }

    private static void Check(bool condition, string label)
    {
        _checks++;
        if (condition) return;
        _failures++;
        Console.Error.WriteLine($"FAIL: {label}");
    }

    private static void Eq<T>(T actual, T expected, string label)
    {
        _checks++;
        if (EqualityComparer<T>.Default.Equals(actual, expected)) return;
        _failures++;
        Console.Error.WriteLine($"FAIL: {label}: expected '{expected}', got '{actual}'");
    }
}
