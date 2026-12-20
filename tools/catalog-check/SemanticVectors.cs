using System.Linq;
using BudsTrayApp.Core.Models;

namespace CatalogCheck;

internal static partial class Program
{
    private const int CatalogAppVersion = 16009000;

    /// <summary>
    /// Offline loader semantics vectors. All inputs are small synthetic catalogs authored
    /// here from the normalised schema and the documented rules; no captures or proprietary
    /// data are used. The real 114-model catalog is also exercised in the other checks.
    /// </summary>
    private static void CheckSemanticVectors()
    {
        CheckAncIndexSemanticVectors();
        CheckEqPresetSemanticVectors();
        CheckVersionAndColourMergeSemanticVectors();
        CheckGameSoundSemanticVectors();
        CheckDefaultColorSemanticVectors();
        CheckTouchAndLookupSemanticVectors();
    }

    private static DeviceCatalog SyntheticCatalog(int appVersion, string defaultEqLabel, params string[] models) =>
        DeviceCatalog.FromJson($$"""
        {
          "schema": "winmelody.device-catalog",
          "schemaVersion": 1,
          "provenance": { "sourceVersionCode": {{appVersion}} },
          "eqLabels": { "default": "{{defaultEqLabel}}" },
          "models": [ {{string.Join(",\n", models)}} ]
        }
        """);

    private static DeviceCatalog SyntheticCatalog(params string[] models) =>
        SyntheticCatalog(CatalogAppVersion, "Default", models);

    private static void CheckAncIndexSemanticVectors()
    {
        const string adaptiveModel = """
        {
          "productId": "7A0001",
          "name": "Synthetic Adaptive Buds",
          "brand": "OnePlus",
          "supportSpp": true,
          "capabilities": { "gameMode": 0 },
          "noiseControlModes": [
            {
              "modeType": 5, "protocolIndex": 1,
              "subModes": [
                { "modeType": 7, "protocolIndex": 7 },
                { "modeType": 4, "protocolIndex": 4 },
                { "modeType": 8, "protocolIndex": 5 },
                { "modeType": 3, "protocolIndex": 6 }
              ]
            },
            { "modeType": 1, "protocolIndex": 0, "subModes": [ { "modeType": 1, "protocolIndex": 3 } ] },
            { "modeType": 2, "protocolIndex": 2, "subModes": [ { "modeType": 2, "protocolIndex": 8 } ] }
          ]
        }
        """;
        const string legacyModel = """
        {
          "productId": "7A0002",
          "name": "Synthetic Legacy Anc",
          "brand": "OPPO",
          "supportSpp": true,
          "capabilities": {},
          "noiseControlModes": [
            { "modeType": 5, "protocolIndex": 0 },
            { "modeType": 1, "protocolIndex": 2 }
          ]
        }
        """;

        var catalog = SyntheticCatalog(adaptiveModel, legacyModel);
        var adaptive = catalog.DetectById("7A0001", "Synthetic Adaptive Buds");
        Check(adaptive != null, "semantic ANC adaptive model resolves");
        if (adaptive != null)
        {
            Check(adaptive.HasAdaptiveAnc && !adaptive.IsLegacyAnc, "semantic ANC adaptive flags");
            Eq(string.Join(",", adaptive.AncOptions.Select(o => o.Key)), "NC,Transparency,Off", "semantic ANC top-level order");
            Eq(string.Join(",", adaptive.AncOptions.Select(o => o.Label)),
                "Noise Cancellation,Transparency,Off", "semantic ANC top-level labels");

            var nc = adaptive.AncOptions[0];
            Check(!nc.Sendable && nc.ProtocolIndex == 1, "semantic ANC NC parent gate");
            Eq(string.Join(",", nc.Children.Select(c => c.Key)), "Smart,Deep,Medium,Light", "semantic ANC children keys");
            Eq(string.Join(",", nc.Children.Select(c => c.Label)),
                "Smart (Adaptive),Max,Moderate,Mild", "semantic ANC children labels");
            Eq(string.Join(",", nc.Children.Select(c => c.ProtocolIndex)), "7,4,5,6", "semantic ANC children indices");
            Check(nc.Children.All(c => c.Sendable), "semantic ANC children sendable");

            var transparency = adaptive.AncOptions[1];
            var off = adaptive.AncOptions[2];
            Check(transparency is { Sendable: true, ProtocolIndex: 2, Label: "Transparency" }, "semantic ANC transparency option");
            Check(off is { Sendable: true, ProtocolIndex: 0, Label: "Off" }, "semantic ANC off option");

            Eq(adaptive.AncIndexToName.Count, 8, "semantic ANC index map count");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)0), "Off", "semantic ANC index 0");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)2), "Transparency", "semantic ANC index 2");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)3), "Off", "semantic ANC alias index 3");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)4), "Deep", "semantic ANC index 4");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)5), "Medium", "semantic ANC index 5");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)6), "Light", "semantic ANC index 6");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)7), "Smart", "semantic ANC index 7");
            Eq(adaptive.AncIndexToName.GetValueOrDefault((byte)8), "Transparency", "semantic ANC alias index 8");
            Check(!adaptive.AncIndexToName.ContainsKey(1), "semantic ANC parent index not flattened");

            Eq(adaptive.AncNameToIndex.Count, 6, "semantic ANC name map count");
            Eq(adaptive.AncNameToIndex.GetValueOrDefault("Off"), (byte)0, "semantic ANC name Off");
            Eq(adaptive.AncNameToIndex.GetValueOrDefault("Transparency"), (byte)2, "semantic ANC name Transparency");
            Eq(adaptive.AncNameToIndex.GetValueOrDefault("Smart"), (byte)7, "semantic ANC name Smart");
            Eq(adaptive.AncNameToIndex.GetValueOrDefault("Deep"), (byte)4, "semantic ANC name Deep");
            Eq(adaptive.AncNameToIndex.GetValueOrDefault("Medium"), (byte)5, "semantic ANC name Medium");
            Eq(adaptive.AncNameToIndex.GetValueOrDefault("Light"), (byte)6, "semantic ANC name Light");
            Check(!adaptive.AncNameToIndex.ContainsKey("NC"), "semantic ANC parent name not flattened");
        }

        var legacy = catalog.DetectById("7A0002", "Synthetic Legacy Anc");
        Check(legacy != null, "semantic ANC legacy model resolves");
        if (legacy != null)
        {
            Check(!legacy.HasAdaptiveAnc && legacy.IsLegacyAnc, "semantic ANC legacy flags");
            Eq(string.Join(",", legacy.AncOptions.Select(o => o.Key)), "NC,Off", "semantic ANC legacy option order");
            Check(legacy.AncOptions[0] is { Sendable: true, ProtocolIndex: 0, Label: "Noise Cancellation" },
                "semantic ANC legacy NC option");
            Check(legacy.AncOptions[1] is { Sendable: true, ProtocolIndex: 2, Label: "Off" },
                "semantic ANC legacy Off option");
            Eq(legacy.AncIndexToName.GetValueOrDefault((byte)0), "NC", "semantic ANC legacy index 0");
            Eq(legacy.AncIndexToName.GetValueOrDefault((byte)2), "Off", "semantic ANC legacy index 2");
            Eq(legacy.AncNameToIndex.GetValueOrDefault("NC"), (byte)0, "semantic ANC legacy name NC");
            Eq(legacy.AncNameToIndex.GetValueOrDefault("Off"), (byte)2, "semantic ANC legacy name Off");
        }
    }

    private static void CheckEqPresetSemanticVectors()
    {
        const string eqModel = """
        {
          "productId": "7A0003",
          "name": "Synthetic Eq Buds",
          "brand": "OPPO",
          "supportSpp": true,
          "capabilities": {},
          "equalizerPresets": [
            { "protocolIndex": 0, "modeType": 11, "label": "Balanced", "kind": "standard" },
            { "protocolIndex": 2, "modeType": 14, "label": "Clear", "kind": "standard" },
            { "protocolIndex": 1, "modeType": 12, "label": "Bass", "kind": "standard" },
            { "protocolIndex": 4, "modeType": 1, "kind": "standard" },
            { "protocolIndex": 3, "modeType": 13, "label": "Bold", "kind": "compat", "minFirmVersion": 119 }
          ]
        }
        """;
        const string noEqModel = """
        {
          "productId": "7A0004",
          "name": "Synthetic No Eq Buds",
          "brand": "realme",
          "supportSpp": true,
          "capabilities": {}
        }
        """;
        const string customDefaultModel = """
        {
          "productId": "7A0005",
          "name": "Synthetic Custom Default Buds",
          "brand": "OPPO",
          "supportSpp": true,
          "capabilities": {}
        }
        """;

        var catalog = SyntheticCatalog(eqModel, noEqModel);
        var eq = catalog.DetectById("7A0003", "Synthetic Eq Buds");
        Check(eq != null, "semantic EQ model resolves");
        if (eq != null)
        {
            Check(eq.HasEqPresets, "semantic EQ HasEqPresets");
            Eq(eq.EqNames.Count, 5, "semantic EQ preset count");
            Eq(eq.EqPresets.Count, 5, "semantic EQ name map count");
            Eq(eq.EqNames.GetValueOrDefault((byte)0), "Balanced", "semantic EQ 0 label");
            Eq(eq.EqNames.GetValueOrDefault((byte)1), "Bass", "semantic EQ 1 label");
            Eq(eq.EqNames.GetValueOrDefault((byte)2), "Clear", "semantic EQ 2 label");
            Eq(eq.EqNames.GetValueOrDefault((byte)3), "Bold", "semantic EQ compat label");
            Eq(eq.EqNames.GetValueOrDefault((byte)4), "Preset 4", "semantic EQ missing-label fallback");
            Eq(eq.EqPresets.GetValueOrDefault("Balanced"), (byte)0, "semantic EQ reverse 0");
            Eq(eq.EqPresets.GetValueOrDefault("Clear"), (byte)2, "semantic EQ reverse 2");
            Eq(eq.EqPresets.GetValueOrDefault("Bass"), (byte)1, "semantic EQ reverse 1");
            Eq(eq.EqPresets.GetValueOrDefault("Bold"), (byte)3, "semantic EQ reverse compat");
            Eq(eq.EqPresets.GetValueOrDefault("Preset 4"), (byte)4, "semantic EQ reverse fallback");
            Eq(eq.DefaultEqPreset, "Balanced", "semantic EQ default preset");
        }

        var noEq = catalog.DetectById("7A0004", "Synthetic No Eq Buds");
        Check(noEq != null, "semantic EQ fallback model resolves");
        if (noEq != null)
        {
            Check(!noEq.HasEqPresets, "semantic EQ fallback flag");
            Eq(noEq.EqNames.Count, 1, "semantic EQ fallback name count");
            Eq(noEq.EqNames.GetValueOrDefault((byte)0), "Default", "semantic EQ fallback label");
            Eq(noEq.EqPresets.GetValueOrDefault("Default"), (byte)0, "semantic EQ fallback reverse");
            Eq(noEq.DefaultEqPreset, "Default", "semantic EQ fallback default preset");
        }

        var customDefault = SyntheticCatalog(CatalogAppVersion, "Neutral", customDefaultModel)
            .DetectById("7A0005", "Synthetic Custom Default Buds");
        Check(customDefault != null, "semantic EQ custom default resolves");
        if (customDefault != null)
        {
            Check(!customDefault.HasEqPresets, "semantic EQ custom default flag");
            Eq(customDefault.EqNames.GetValueOrDefault((byte)0), "Neutral", "semantic EQ custom default label");
            Eq(customDefault.EqPresets.GetValueOrDefault("Neutral"), (byte)0, "semantic EQ custom default reverse");
            Eq(customDefault.DefaultEqPreset, "Neutral", "semantic EQ custom default preset");
        }
    }

    private static void CheckVersionAndColourMergeSemanticVectors()
    {
        const string mergeModel = """
        {
          "productId": "7A0010",
          "name": "Synthetic Merge Buds",
          "brand": "OnePlus",
          "supportSpp": true,
          "defaultColor": 2,
          "capabilities": {},
          "equalizerPresets": [
            { "protocolIndex": 0, "modeType": 1, "label": "Standard A", "kind": "standard", "order": 2 },
            { "protocolIndex": 5, "modeType": 1, "label": "Standard B", "kind": "standard", "order": 7 },
            { "protocolIndex": 4, "modeType": 1, "label": "Compat", "kind": "compat", "order": 5, "minFirmVersion": 100 },
            { "protocolIndex": 2, "modeType": 1, "label": "Other Colour", "kind": "byColor", "colorId": 3, "order": 4 },
            { "protocolIndex": 3, "modeType": 1, "label": "Colour Match", "kind": "byColor", "colorId": 2, "order": 6 },
            { "protocolIndex": 6, "modeType": 1, "label": "Colour First", "kind": "byColor", "colorId": 2, "order": 1 },
            { "protocolIndex": 1, "modeType": 1, "label": "Version OK", "kind": "byVersion", "minAppVersion": 16000000, "order": 3 },
            { "protocolIndex": 7, "modeType": 1, "label": "Version Too New", "kind": "byVersion", "minAppVersion": 16000001, "order": 8 },
            { "protocolIndex": 8, "modeType": 1, "label": "Version Default", "kind": "byVersion", "order": 9 }
          ]
        }
        """;
        const string fallbackColorModel = """
        {
          "productId": "7A0011",
          "name": "Synthetic Fallback Colour Buds",
          "brand": "OPPO",
          "supportSpp": true,
          "capabilities": {},
          "equalizerPresets": [
            { "protocolIndex": 0, "modeType": 1, "label": "Base", "kind": "standard", "order": 2 },
            { "protocolIndex": 1, "modeType": 1, "label": "Fallback Match", "kind": "byColor", "colorId": 3, "order": 1 },
            { "protocolIndex": 2, "modeType": 1, "label": "Fallback Miss", "kind": "byColor", "colorId": 2, "order": 3 }
          ]
        }
        """;
        const string filteredOutModel = """
        {
          "productId": "7A0012",
          "name": "Synthetic Filtered Buds",
          "brand": "OPPO",
          "supportSpp": true,
          "capabilities": {},
          "equalizerPresets": [
            { "protocolIndex": 1, "modeType": 1, "label": "Too New", "kind": "byVersion", "minAppVersion": 17000000, "order": 1 }
          ]
        }
        """;

        var catalog = SyntheticCatalog(16000000, "Neutral Default", mergeModel, fallbackColorModel, filteredOutModel);
        var merged = catalog.DetectById("7A0010", "Synthetic Merge Buds");
        Check(merged != null, "semantic merge model resolves");
        if (merged != null)
        {
            Eq(merged.ColorId, "2", "semantic merge defaultColor");
            Check(merged.HasEqPresets, "semantic merge HasEqPresets");
            Eq(string.Join(",", merged.EqNames.Select(kv => $"{kv.Key}:{kv.Value}")),
                "6:Colour First,0:Standard A,1:Version OK,4:Compat,3:Colour Match,5:Standard B,8:Version Default",
                "semantic merge order/filters");
            Eq(merged.EqNames.Count, 7, "semantic merge count");
            Check(!merged.EqNames.ContainsKey(2), "semantic merge excludes other colour");
            Check(!merged.EqNames.ContainsKey(7), "semantic merge excludes newer minAppVersion");
            Eq(merged.EqPresets.GetValueOrDefault("Colour Match"), (byte)3, "semantic merge reverse colour match");
            Eq(merged.EqPresets.GetValueOrDefault("Version OK"), (byte)1, "semantic merge reverse version");
            Eq(merged.DefaultEqPreset, "Standard A", "semantic merge default preset");
            Check(!merged.EqPresets.ContainsKey("Other Colour") && !merged.EqPresets.ContainsKey("Version Too New"),
                "semantic merge reverse excludes filtered presets");
        }

        var fallbackColor = catalog.DetectById("7A0011", "Synthetic Fallback Colour Buds");
        Check(fallbackColor != null, "semantic merge fallback colour model resolves");
        if (fallbackColor != null)
        {
            Eq(fallbackColor.ColorId, "3", "semantic merge fallback colour id");
            Eq(string.Join(",", fallbackColor.EqNames.Select(kv => $"{kv.Key}:{kv.Value}")),
                "1:Fallback Match,0:Base", "semantic merge fallback colour filter");
            Check(!fallbackColor.EqNames.ContainsKey(2), "semantic merge fallback colour excludes mismatch");
        }

        var filteredOut = catalog.DetectById("7A0012", "Synthetic Filtered Buds");
        Check(filteredOut != null, "semantic merge filtered-out model resolves");
        if (filteredOut != null)
        {
            Check(!filteredOut.HasEqPresets, "semantic merge all-filtered HasEqPresets");
            Eq(filteredOut.EqNames.Count, 1, "semantic merge all-filtered fallback count");
            Eq(filteredOut.EqNames.GetValueOrDefault((byte)0), "Neutral Default", "semantic merge all-filtered fallback label");
            Eq(filteredOut.EqPresets.GetValueOrDefault("Neutral Default"), (byte)0, "semantic merge all-filtered reverse");
            Eq(filteredOut.DefaultEqPreset, "Neutral Default", "semantic merge all-filtered default preset");
        }
    }

    private static void CheckGameSoundSemanticVectors()
    {
        const string legacyGameMode = """
        { "productId": "7A0020", "name": "Synthetic Legacy Game", "brand": "OnePlus", "supportSpp": true,
          "capabilities": { "gameMode": 1 } }
        """;
        const string gameSoundMutexes = """
        { "productId": "7A0021", "name": "Synthetic Game Sound", "brand": "OnePlus", "supportSpp": true,
          "capabilities": {},
          "gameSound": { "types": [ { "type": 0 }, { "type": 4 }, { "type": 1 } ], "mutexes": [ 1, 2 ] } }
        """;
        const string gameSoundNoType = """
        { "productId": "7A0022", "name": "Synthetic No Game Type", "brand": "OPPO", "supportSpp": true,
          "capabilities": {},
          "gameSound": { "types": [ { "type": 0 } ], "mutexes": [ 3 ] } }
        """;
        const string gameSoundMutexOnly = """
        { "productId": "7A0023", "name": "Synthetic Mutex Four", "brand": "OPPO", "supportSpp": true,
          "capabilities": {},
          "gameSound": { "types": [ { "type": 2 } ], "mutexes": [ 4 ] } }
        """;
        const string gameModeListTrue = """
        { "productId": "7A0024", "name": "Synthetic List True", "brand": "OPPO", "supportSpp": true,
          "capabilities": { "gameModeList": [ { "gameMode": 1 } ] } }
        """;
        const string gameModeListFalse = """
        { "productId": "7A0025", "name": "Synthetic List False", "brand": "OPPO", "supportSpp": true,
          "capabilities": { "gameModeList": [ { "gameMode": 0 } ], "gameMode": 1 } }
        """;
        const string gameModeListEmpty = """
        { "productId": "7A0026", "name": "Synthetic List Empty", "brand": "OPPO", "supportSpp": true,
          "capabilities": { "gameModeList": [], "gameMode": 1 } }
        """;
        const string gameSoundEmpty = """
        { "productId": "7A0027", "name": "Synthetic Empty Game Sound", "brand": "OPPO", "supportSpp": true,
          "capabilities": {},
          "gameSound": { "types": [], "mutexes": [] } }
        """;

        var catalog = SyntheticCatalog(legacyGameMode, gameSoundMutexes, gameSoundNoType, gameSoundMutexOnly,
            gameModeListTrue, gameModeListFalse, gameModeListEmpty, gameSoundEmpty);

        var legacy = catalog.DetectById("7A0020");
        if (legacy != null)
        {
            Check(legacy.HasGameMode && !legacy.HasGameSound, "semantic game legacy flags");
            Eq(legacy.GameModeFeatureId, (byte)0x06, "semantic game legacy feature id");
            Eq(legacy.GameSoundType, (byte)0, "semantic game legacy sound type");
            Check(!legacy.GameSoundMutexEq && !legacy.GameSoundMutexSpatial, "semantic game legacy mutex flags");
        }
        else Check(false, "semantic game legacy model resolves");

        var gameSound = catalog.DetectById("7A0021");
        if (gameSound != null)
        {
            Check(gameSound.HasGameSound && gameSound.HasGameMode, "semantic game sound flags");
            Eq(gameSound.GameModeFeatureId, (byte)0x28, "semantic game sound feature id");
            Eq(gameSound.GameSoundType, (byte)4, "semantic game sound first non-zero type");
            Eq(string.Join(",", gameSound.GameSoundMutexes.OrderBy(v => v)), "1,2", "semantic game sound mutexes");
            Check(gameSound.GameSoundMutexEq && gameSound.GameSoundMutexSpatial, "semantic game sound mutex flags");
        }
        else Check(false, "semantic game sound model resolves");

        var noType = catalog.DetectById("7A0022");
        if (noType != null)
        {
            Check(!noType.HasGameSound && !noType.HasGameMode, "semantic game no non-zero type flags");
            Eq(noType.GameModeFeatureId, (byte)0, "semantic game no non-zero type feature id");
            Eq(noType.GameSoundType, (byte)0, "semantic game no non-zero type sound type");
            Check(noType.GameSoundMutexEq && !noType.GameSoundMutexSpatial, "semantic game mutex 3 eq only");
        }
        else Check(false, "semantic game no-type model resolves");

        var mutexFour = catalog.DetectById("7A0023");
        if (mutexFour != null)
        {
            Check(mutexFour.HasGameSound && mutexFour.HasGameMode, "semantic game mutex4 flags");
            Eq(mutexFour.GameSoundType, (byte)2, "semantic game mutex4 sound type");
            Check(!mutexFour.GameSoundMutexEq && !mutexFour.GameSoundMutexSpatial, "semantic game mutex4 ignored by flags");
        }
        else Check(false, "semantic game mutex4 model resolves");

        var listTrue = catalog.DetectById("7A0024");
        if (listTrue != null)
        {
            Check(listTrue.HasGameMode && !listTrue.HasGameSound, "semantic game list true");
            Eq(listTrue.GameModeFeatureId, (byte)0x06, "semantic game list true feature id");
        }
        else Check(false, "semantic game list true resolves");

        var listFalse = catalog.DetectById("7A0025");
        if (listFalse != null)
        {
            Check(!listFalse.HasGameMode && !listFalse.HasGameSound, "semantic game list false blocks fallback");
            Eq(listFalse.GameModeFeatureId, (byte)0, "semantic game list false feature id");
        }
        else Check(false, "semantic game list false resolves");

        var listEmpty = catalog.DetectById("7A0026");
        if (listEmpty != null)
        {
            Check(listEmpty.HasGameMode, "semantic game list empty falls back to gameMode");
            Eq(listEmpty.GameModeFeatureId, (byte)0x06, "semantic game list empty feature id");
        }
        else Check(false, "semantic game list empty resolves");

        var emptyGameSound = catalog.DetectById("7A0027");
        if (emptyGameSound != null)
        {
            Check(!emptyGameSound.HasGameSound && !emptyGameSound.HasGameMode, "semantic game empty sound flags");
            Eq(emptyGameSound.GameModeFeatureId, (byte)0, "semantic game empty sound feature id");
            Check(!emptyGameSound.GameSoundMutexEq && !emptyGameSound.GameSoundMutexSpatial, "semantic game empty mutex flags");
        }
        else Check(false, "semantic game empty model resolves");
    }

    private static void CheckDefaultColorSemanticVectors()
    {
        const string coloredTwo = """
        { "productId": "7A0030", "name": "Synthetic Colour Two", "brand": "OPPO", "supportSpp": true,
          "defaultColor": 2, "capabilities": {} }
        """;
        const string coloredZero = """
        { "productId": "7A0031", "name": "Synthetic Colour Zero", "brand": "OPPO", "supportSpp": true,
          "defaultColor": 0, "capabilities": {} }
        """;
        const string noColor = """
        { "productId": "7A0032", "name": "Synthetic No Colour", "brand": "OnePlus", "supportSpp": true,
          "capabilities": {} }
        """;
        const string unsupportedColored = """
        { "productId": "7A0033", "name": "Synthetic Unsupported Colour", "brand": "OPPO",
          "supportSpp": false, "protocolType": 1, "defaultColor": 1, "capabilities": {} }
        """;

        var catalog = SyntheticCatalog(coloredTwo, coloredZero, noColor, unsupportedColored);
        Eq(catalog.DetectById("7A0030")?.ColorId, "2", "semantic defaultColor 2");
        Eq(catalog.DetectById("7A0031")?.ColorId, "0", "semantic defaultColor 0");
        Eq(catalog.DetectById("7A0032")?.ColorId, "3", "semantic defaultColor absent fallback");
        var unsupported = catalog.DetectById("7A0033");
        Eq(unsupported?.ColorId, "1", "semantic defaultColor unsupported model");
        Check(unsupported is { IsSupported: false }, "semantic unsupported model flag");
    }

    private static void CheckTouchAndLookupSemanticVectors()
    {
        const string mediaModel = """
        { "productId": "7A0040", "name": "Synthetic Touch Buds", "brand": "OnePlus", "supportSpp": true,
          "capabilities": {},
          "touchControls": {
            "media": [ { "ear": 2, "action": 1, "support": 516, "showEar": 0 } ]
          } }
        """;
        const string callModel = """
        { "productId": "7A0041", "name": "Synthetic Call Buds", "brand": "OnePlus", "supportSpp": true,
          "capabilities": {},
          "touchControls": {
            "call": [ { "ear": 2, "action": 29, "support": 524800, "defaultFunction": 524288 } ]
          } }
        """;
        const string musicListsModel = """
        { "productId": "7A0042", "name": "Synthetic Music Lists Buds", "brand": "realme", "supportSpp": true,
          "capabilities": {},
          "touchControls": {
            "music": [ { "ear": 2, "action": 1, "support": 16 } ],
            "lists": [ { "action": 2, "support": 32 } ]
          } }
        """;
        const string legacyKeyFlagModel = """
        { "productId": "7A0043", "name": "Synthetic Key Flag Buds", "brand": "OPPO", "supportSpp": true,
          "capabilities": { "keyFunction": 1 } }
        """;
        const string noTouchModel = """
        { "productId": "7A0044", "name": "Synthetic Plain Buds", "brand": "OPPO", "supportSpp": true,
          "capabilities": {} }
        """;
        const string emptyMediaModel = """
        { "productId": "7A0045", "name": "Synthetic Empty Media Buds", "brand": "OPPO", "supportSpp": true,
          "capabilities": {},
          "touchControls": { "media": [] } }
        """;

        var catalog = SyntheticCatalog(mediaModel, callModel, musicListsModel, legacyKeyFlagModel, noTouchModel, emptyMediaModel);

        var media = catalog.DetectById("7A0040", "Synthetic Touch Buds");
        Check(media != null, "semantic touch media model resolves");
        if (media != null)
        {
            Check(media.HasTouchControls && media.HasKeyFunction, "semantic touch media flags");
            Eq(media.TouchControls.Count, 1, "semantic touch media count");
            var t = media.TouchControls[0];
            Check(t is { Group: "media", Ear: 2, Action: 1, Support: 516, ShowEar: false },
                "semantic touch media definition");
        }

        var call = catalog.DetectById("7A0041", "Synthetic Call Buds");
        if (call != null)
        {
            Check(call.HasTouchControls && call.HasKeyFunction, "semantic touch call flags");
            Check(call.TouchControls.Count == 1 && call.TouchControls[0] is
                { Group: "call", Action: 29, Support: 524800, DefaultFunction: 524288 },
                "semantic touch call definition");
        }
        else Check(false, "semantic touch call model resolves");

        var musicLists = catalog.DetectById("7A0042", "Synthetic Music Lists Buds");
        if (musicLists != null)
        {
            Check(musicLists.HasTouchControls && !musicLists.HasKeyFunction, "semantic touch music/lists flags");
            Eq(string.Join(",", musicLists.TouchControls.Select(t => $"{t.Group}:{t.Action}:{t.Support}")),
                "music:1:16,lists:2:32", "semantic touch music/lists definitions");
        }
        else Check(false, "semantic touch music/lists model resolves");

        var legacyKey = catalog.DetectById("7A0043", "Synthetic Key Flag Buds");
        if (legacyKey != null)
            Check(!legacyKey.HasTouchControls && !legacyKey.HasKeyFunction, "semantic touch legacy keyFunction ignored");
        else Check(false, "semantic touch legacy flag model resolves");

        var plain = catalog.DetectById("7A0044", "Synthetic Plain Buds");
        if (plain != null)
            Check(!plain.HasTouchControls && !plain.HasKeyFunction && plain.TouchControls.Count == 0,
                "semantic touch plain model flags");
        else Check(false, "semantic touch plain model resolves");

        var emptyMedia = catalog.DetectById("7A0045", "Synthetic Empty Media Buds");
        if (emptyMedia != null)
            Check(!emptyMedia.HasTouchControls && !emptyMedia.HasKeyFunction && emptyMedia.TouchControls.Count == 0,
                "semantic touch empty media ignored");
        else Check(false, "semantic touch empty media model resolves");

        // Public lookup semantics on the synthetic catalog.
        var exact = catalog.Detect("Synthetic Touch Buds");
        Eq(exact.ModelId, "7A0040", "semantic Detect exact name");
        Eq(exact.ModelName, "Synthetic Touch Buds", "semantic Detect exact model name");
        var normalized = catalog.Detect("  synthetic-touch-buds! ");
        Eq(normalized.ModelId, "7A0040", "semantic Detect normalized name");
        var containsModel = catalog.Detect("Synthetic Touch Buds Pro");
        Eq(containsModel.ModelId, "7A0040", "semantic Detect device name contains model");
        var containsQuery = catalog.Detect("Synthetic Touch");
        Eq(containsQuery.ModelId, "7A0040", "semantic Detect model name contains query");
        var unknown = catalog.Detect("Unrelated Earbuds");
        Check(!unknown.IsSupported && unknown.ModelId == "" && unknown.ModelName == "Unrelated Earbuds",
            "semantic Detect unknown fallback");
        Eq(catalog.Detect(null).ModelName, "Unknown", "semantic Detect null fallback");

        var forced = catalog.ForceModel("synthetic touch buds");
        Eq(forced.ModelId, "7A0040", "semantic ForceModel case-insensitive");
        Eq(forced.ModelName, "Synthetic Touch Buds", "semantic ForceModel model name");
        Eq(forced.DeviceName, "synthetic touch buds", "semantic ForceModel device name argument");
        var forcedMissing = catalog.ForceModel("No Such Model");
        Eq(forcedMissing.ModelName, "Unknown", "semantic ForceModel unknown fallback");
        Eq(forcedMissing.ModelId, "", "semantic ForceModel unknown id");

        var caseInsensitiveId = catalog.DetectById("7a0040");
        Eq(caseInsensitiveId?.ModelId, "7A0040", "semantic DetectById case-insensitive");
        var namedById = catalog.DetectById("7A0040", "Custom Name");
        Eq(namedById?.DeviceName, "Custom Name", "semantic DetectById device name override");
        Eq(namedById?.ModelName, "Synthetic Touch Buds", "semantic DetectById model name");
        Check(catalog.DetectById("7AFFFF") == null, "semantic DetectById missing model");
        Check(catalog.DetectById("   ") == null, "semantic DetectById blank id");

        var names = catalog.GetModelNames();
        Eq(names.Count, 6, "semantic GetModelNames unique count");
        Check(names.Contains("Synthetic Touch Buds"), "semantic GetModelNames contains model");

        var empty = DeviceCatalog.FromJson("{}");
        Check(empty.DetectById("7A0040") == null, "semantic empty catalog misses model");
        var malformed = DeviceCatalog.FromJson("not json");
        Check(malformed.DetectById("7A0040") == null, "semantic malformed catalog is empty");
    }
}
