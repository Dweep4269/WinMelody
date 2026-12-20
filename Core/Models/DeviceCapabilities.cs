using System;
using System.Collections.Generic;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// Selectable ANC mode item for dynamic UI generation.
/// </summary>
public sealed class AncOption
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public byte ProtocolIndex { get; set; }
    public bool Sendable { get; set; } = true;
    public List<AncOption> Children { get; set; } = new();
}

/// <summary>
/// Device capabilities model dynamically loaded from the normalised device catalog
/// (Data/device-catalog.json) and refined by live probe.
/// </summary>
public class DeviceCapabilities
{
    public string DeviceName { get; set; } = "";
    public string ModelName { get; set; } = "Unknown";
    public string ModelId { get; set; } = "";
    public string Brand { get; set; } = "";
    public string SppServiceUuid { get; set; } = "";
    public string ColorId { get; set; } = "3";
    public int ProtocolType { get; set; } = 1;
    public bool SupportSpp { get; set; } = true;
    public bool IsSupported { get; set; } = true;

    // Feature Flags
    public bool HasSpatialAudio { get; set; }
    public bool HasSpatialSound { get; set; }
    public List<int> SpatialTypes { get; set; } = new();
    public bool HasDualDevice { get; set; }
    public bool HasAdaptiveAnc { get; set; }
    public bool IsLegacyAnc { get; set; }
    public bool HasGameMode { get; set; }
    public byte GameModeFeatureId { get; set; }
    public bool HasGameSound { get; set; }
    public byte GameSoundType { get; set; }

    public bool HasHiResAudio { get; set; }
    public bool HasDolbyAtmos { get; set; }
    public bool HasCustomEq { get; set; }
    public bool HasHearingEnhancement { get; set; }
    public bool HasPersonalNoise { get; set; }
    public bool HasWearDetection { get; set; }
    public bool HasAutoSwitchLink { get; set; }
    public bool HasFindDevice { get; set; }
    public bool HasKeyFunction { get; set; }
    /// <summary>Catalog touchControls metadata (media/call/music/lists gestures) is present for this model.</summary>
    public bool HasTouchControls { get; set; }
    /// <summary>Per-gesture catalog definitions transcribed from <c>touchControls</c>.</summary>
    public List<TouchControlDefinition> TouchControls { get; set; } = new();
    public bool HasClickTakePic { get; set; }
    public bool HasZenMode { get; set; }
    public bool HasEarScan { get; set; }
    public bool HasBassEngine { get; set; }
    public bool HasCustomDress { get; set; }
    public bool HasFitDetection { get; set; }
    public bool HasVocalEnhance { get; set; }
    public bool HasLongPowerMode { get; set; }
    public bool HasVoiceCommand { get; set; }
    public bool HasSpeechPerception { get; set; }
    public bool HasSleepDetection { get; set; }
    public bool HasHeadMotion { get; set; }
    public bool HasAiTranslate { get; set; }
    public bool HasAiSummary { get; set; }
    public bool HasMeetingAssistant { get; set; }
    public bool HasWhiteNoise { get; set; }
    public bool HasSpineHealth { get; set; }
    public bool HasDiagnostic { get; set; }
    public bool HasFirmwareUpdate { get; set; }
    public bool HasPromptVolume { get; set; }
    public bool HasMultiConnectManage { get; set; }
    public int MultiDevicesConnect { get; set; }

    public bool IsMultiConnectV1 => MultiDevicesConnect == 1;
    public bool IsMultiConnectV2 => MultiDevicesConnect >= 2;

    public bool CanUnpairMultiConnectDevice(IReadOnlySet<ushort> supportedCommands) =>
        IsMultiConnectV2 && supportedCommands.Contains(0x0429);

    public void ResolveSpatialProtocol(IReadOnlySet<ushort> supportedCommands)
    {
        bool whitelisted = SpatialTypes.Count > 0;
        bool supportsV2 = supportedCommands.Contains(0x012A);
        HasSpatialAudio = whitelisted && supportsV2;
        HasSpatialSound = whitelisted && !supportsV2;
    }

    public void ResolveGameModeProtocol(IReadOnlyDictionary<byte, byte> returnedFeatures)
    {
        bool hasLegacy = returnedFeatures.ContainsKey(0x06);
        bool hasMain = returnedFeatures.ContainsKey(0x28);

        if (HasGameSound && hasMain)
            GameModeFeatureId = 0x28;
        else if (hasLegacy)
            GameModeFeatureId = 0x06;
        else if (hasMain)
            GameModeFeatureId = 0x28;
        else if (HasGameMode)
            GameModeFeatureId = HasGameSound ? (byte)0x28 : (byte)0x06;

        HasGameMode = GameModeFeatureId != 0;
    }

    public HashSet<int> GameSoundMutexes { get; set; } = new();
    public bool GameSoundMutexEq => GameSoundMutexes.Contains(1) || GameSoundMutexes.Contains(3);
    public bool GameSoundMutexSpatial => GameSoundMutexes.Contains(2);

    public string DefaultEqPreset
    {
        get
        {
            byte min = byte.MaxValue;
            string name = "Default";
            foreach (var kv in EqPresets)
                if (kv.Value < min) { min = kv.Value; name = kv.Key; }
            return name;
        }
    }

    public Dictionary<string, byte> EqPresets { get; set; } = new();
    public Dictionary<byte, string> EqNames { get; set; } = new();
    /// <summary>True when the catalog lists real equalizer presets (not only the Default fallback).</summary>
    public bool HasEqPresets { get; set; }

    public int[] CustomEqFrequencies { get; set; } = Array.Empty<int>();
    public int CustomEqMaxPresets { get; set; }
    public int CustomEqUiVersion { get; set; }

    internal Dictionary<byte, string> DeviceEqNames { get; set; } = new();
    public Dictionary<byte, string> AncIndexToName { get; set; } = new();
    public Dictionary<string, byte> AncNameToIndex { get; set; } = new();
    public List<AncOption> AncOptions { get; set; } = new();

    public static DeviceCapabilities Detect(string? deviceName) =>
        DeviceProfileLoader.Detect(deviceName);

    public static DeviceCapabilities ForceModel(string modelName) =>
        DeviceProfileLoader.ForceModel(modelName);

    public static DeviceCapabilities? DetectById(string productId, string? deviceName = null) =>
        DeviceProfileLoader.DetectById(productId, deviceName);

    public static List<string> GetModelNames() =>
        DeviceProfileLoader.GetModelNames();
}
