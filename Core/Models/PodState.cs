using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace BudsTrayApp.Core.Models;

public class PodState
{
    public ConcurrentDictionary<string, (int Level, bool Charging)?> Battery { get; } = new();
    public string AncMode { get; set; } = "?";
    public string IntelligentRealtime { get; set; } = "";
    public int LongPressNoiseMaskLeft { get; set; }
    public int LongPressNoiseMaskRight { get; set; }
    public string EqPreset { get; set; } = "?";
    public string FirmwareVersion { get; set; } = "";
    public int CodecType { get; set; } = -1;
    public string WearingL { get; set; } = "";
    public string WearingR { get; set; } = "";
    public bool Connected { get; set; }
    public HashSet<ushort> SupportedCommands { get; set; } = new();
    public bool SpatialSound { get; set; }
    public string SpatialMode { get; set; } = "Off";
    public bool GameMode { get; set; }
    public bool GameSound { get; set; }
    public bool DualDevice { get; set; }
    public bool BassEngine { get; set; }
    public bool VocalEnhance { get; set; }
    public bool HearingEnhance { get; set; }
    public bool LongPowerMode { get; set; }
    public bool WearDetection { get; set; }
    public bool SpineHealth { get; set; }

    public HashSet<byte> ReportedFeatures { get; set; } = new();
    public HashSet<byte> ProbedFeatures { get; set; } = new();
    public bool FeatureProbeDone { get; set; }

    public List<ConnectedDeviceInfo> ConnectedDevices { get; set; } = new();
    public DateTime MultiConnectListUpdatedAt { get; set; } = DateTime.MinValue;
    public List<EqInfoEntry> DeviceEqEntries { get; set; } = new();
    public List<KeyFunctionItem> KeyFunctions { get; set; } = new();
    public bool MultiConnectAutoMode { get; set; }
    public string PriorityDeviceAddress { get; set; } = "";
}
