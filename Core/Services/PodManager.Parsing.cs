using System;
using System.Collections.Generic;
using System.Linq;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Services;

public partial class PodManager
{
    private static byte[] Slice(byte[] pkt, int start, int len)
    {
        if (len <= 0) return Array.Empty<byte>();
        var b = new byte[len];
        Array.Copy(pkt, start, b, 0, len);
        return b;
    }

    private void ParseProductId(byte[] pkt, int start, int len)
    {
        var payload = new byte[len];
        Array.Copy(pkt, start, payload, 0, len);
        var productId = OppoProtocol.ParseProductId(payload);
        if (productId == null) return;

        Log.D("RFCOMM", $"ParseProductId: productId={productId}");
        var byId = DeviceCapabilities.DetectById(productId, _transport.DeviceName);
        if (byId != null)
        {
            Log.D("RFCOMM", $"ParseProductId: Identified as {byId.ModelName}");
            Caps = byId;
            UpdateSpatialCapabilities();
            RefineCapsFromSupportedCommands();
            StateChanged?.Invoke();
        }
    }

    private void ParseCapabilities(byte[] pkt, int start, int len)
    {
        var payload = Slice(pkt, start, len);
        var bitmap = OppoProtocol.CapabilityBitmap(payload);
        State.SupportedCommands = OppoProtocol.ParseCapabilityCommands(payload);
        UpdateSpatialCapabilities();
        RefineCapsFromSupportedCommands();
        Log.D("RFCOMM", $"Capability response: status={(payload.Length > 0 ? payload[0] : -1)}, payload={BitConverter.ToString(payload)}");
        Log.D("RFCOMM", $"Bitmap: hex={BitConverter.ToString(bitmap)}, bits={OppoProtocol.CapabilityBitmapBits(bitmap)}");
        Log.D("RFCOMM", $"Capability parsed: {State.SupportedCommands.Count} commands, " +
            $"Spatial protocol={(Caps.HasSpatialAudio ? "V2/0x0422" : Caps.HasSpatialSound ? "Legacy/feature27" : "None")}");
        RefineCapsFromSupportedCommands();
        StateChanged?.Invoke();
    }

    private void RefineCapsFromSupportedCommands()
    {
        Caps.HasSpineHealth = false;

        if (State.FeatureProbeDone)
        {
            var reported = State.ReportedFeatures;
            var probed = State.ProbedFeatures;
            void ClearIf(byte f, Action clear)
            {
                if (probed.Contains(f) && !reported.Contains(f)) clear();
            }
            ClearIf(OppoProtocol.FeatureWearDetection,    () => Caps.HasWearDetection = false);
            ClearIf(OppoProtocol.FeatureDualDevice,       () => Caps.HasDualDevice = false);
            ClearIf(OppoProtocol.FeatureVocalEnhance,     () => Caps.HasVocalEnhance = false);
            ClearIf(OppoProtocol.FeatureHearingEnhance,   () => Caps.HasHearingEnhancement = false);
            ClearIf(OppoProtocol.FeatureLongPowerMode,    () => Caps.HasLongPowerMode = false);
            ClearIf(OppoProtocol.FeatureBassEngine,       () => Caps.HasBassEngine = false);
            ClearIf(OppoProtocol.FeatureSpatial,          () => Caps.HasSpatialSound = false);
            ClearIf(OppoProtocol.FeatureGameSound,        () => Caps.HasGameSound = false);
            ClearIf(OppoProtocol.FeatureSpineLiveMonitor, () => Caps.HasSpineHealth = false);

            if ((probed.Contains(OppoProtocol.FeatureGameLL) || probed.Contains(OppoProtocol.FeatureGameMain))
                && !reported.Contains(OppoProtocol.FeatureGameLL) && !reported.Contains(OppoProtocol.FeatureGameMain))
                Caps.HasGameMode = false;
            return;
        }

        var cmds = State.SupportedCommands;
        if (!cmds.Contains(OppoProtocol.CmdSetBassEngine))    Caps.HasBassEngine = false;
        if (!cmds.Contains(OppoProtocol.CmdSetHearingDetect)) Caps.HasHearingEnhancement = false;
    }

    private void UpdateBatteryEntry(string key, int level, bool charging)
    {
        if (level > 0 && level <= 100)
        {
            State.Battery[key] = (level, charging);
        }
        else if (key != "C")
        {
            State.Battery[key] = null;
        }
    }

    private void ParseBattery(byte[] pkt, int start, int len)
    {
        Log.D("RFCOMM", $"ParseBattery: len={len} raw={BitConverter.ToString(pkt, start, Math.Min(len, 20))}");
        if (len >= 8 && pkt[start] == 0x00 && pkt[start+1] == 0x04)
        {
            UpdateBatteryEntry("L", pkt[start+2], pkt[start+3] != 0);
            UpdateBatteryEntry("R", pkt[start+4], pkt[start+5] != 0);
            UpdateBatteryEntry("C", pkt[start+6], pkt[start+7] != 0);
            Log.D("RFCOMM", $"ParseBattery(SPP): L={pkt[start+2]}/{pkt[start+3]} R={pkt[start+4]}/{pkt[start+5]} C={pkt[start+6]}/{pkt[start+7]}");
            StateChanged?.Invoke();
            return;
        }
        for (int i = 0; i + 1 < len; i += 2)
        {
            int idx = pkt[start + i];
            int raw = pkt[start + i + 1];
            int level = raw & 0x7F;
            bool charging = (raw & 0x80) != 0;
            var key = idx switch { 1 => "L", 2 => "R", 3 => "C", _ => null };
            if (key != null) UpdateBatteryEntry(key, level, charging);
        }
        StateChanged?.Invoke();
    }

    private void ParseKeyFunctionResponse(byte[] pkt, int start, int len)
    {
        var payload = Slice(pkt, start, len);
        var items = OppoProtocol.ParseKeyFunctions(payload);
        State.KeyFunctions = items;
        Log.D("RFCOMM", $"Key functions: {items.Count} items raw={BitConverter.ToString(payload)}");
        StateChanged?.Invoke();
    }

    private void ParseAnc(byte[] pkt, int start, int len)
    {
        if (len >= 5 && pkt[start + 1] == 0x04)
        {
            var rt = ParseNoiseBitmap(pkt, start + 2, len - 2);
            State.IntelligentRealtime = (rt != null && rt != "Smart") ? rt : "";
            Log.D("RFCOMM", $"ParseAnc: Intelligent realtime (query) -> {(string.IsNullOrEmpty(State.IntelligentRealtime) ? "(none)" : State.IntelligentRealtime)}");
            StateChanged?.Invoke();
            return;
        }

        for (int i = 0; i + 3 < len; i++)
        {
            if (pkt[start + i] == 0x02 && (pkt[start + i + 1] == 0x03 || pkt[start + i + 1] == 0x04))
            {
                int value = 0;
                for (int b = 0; b < 4 && start + i + 2 + b < start + len; b++)
                    value |= (pkt[start + i + 2 + b] & 0xFF) << (b * 8);
                if (pkt[start + i + 1] == 0x03) State.LongPressNoiseMaskLeft = value;
                else State.LongPressNoiseMaskRight = value;
                Log.D("RFCOMM", $"ParseAnc: Long press ANC mask type={pkt[start + i + 1]} mask=0x{value:X}");
                continue;
            }
            if (pkt[start + i] == 0x01 && pkt[start + i + 1] == 0x01)
            {
                byte v1 = pkt[start + i + 2], v2 = pkt[start + i + 3];

                if (Caps.AncIndexToName.Count > 0)
                {
                    int value = v1 + v2 * 256;
                    int bit = 1;
                    for (int idx = 0; idx < 16; idx++)
                    {
                        if ((value & bit) != 0 && Caps.AncIndexToName.TryGetValue((byte)idx, out var name))
                        {
                            State.AncMode = name;
                            if (name != "Smart") State.IntelligentRealtime = "";
                            break;
                        }
                        bit *= 2;
                    }
                }
                else if (OppoProtocol.AncValues.TryGetValue((v1, v2), out var mode))
                {
                    State.AncMode = Caps.IsLegacyAnc ? OppoProtocol.LegacyAncSwap(mode) : mode;
                }
            }
        }
        StateChanged?.Invoke();
    }

    private void ParseActiveReport(byte[] pkt, int start, int len)
    {
        if (len < 1) return;
        int subType = pkt[start];
        int bodyStart = start + 1;
        int bodyLen = len - 1;
        Log.D("RFCOMM", $"ParseActiveReport: subType=0x{subType:X2}({OppoProtocol.ActiveReportName(subType)}) len={len}");

        switch (subType)
        {
            case OppoProtocol.EvtBattery:
                ParseBatteryList(pkt, bodyStart, bodyLen);
                break;
            case OppoProtocol.EvtEarBudsStatus:
                ParseWearingData(pkt, start, len);
                break;
            case OppoProtocol.EvtNoiseMode:
                ParseNoiseChange(pkt, bodyStart, bodyLen);
                break;
            case OppoProtocol.EvtGameMode:
                if (bodyLen >= 1)
                {
                    State.GameMode = pkt[bodyStart] != 0;
                    Log.D("RFCOMM", $"ParseActiveReport: Game Mode -> {State.GameMode}");
                }
                break;
            case OppoProtocol.EvtZenMode:
                if (bodyLen >= 1)
                    Log.D("RFCOMM", $"ParseActiveReport: Zen Mode -> {pkt[bodyStart]}");
                break;
            case OppoProtocol.EvtMultiConnect:
                Log.D("RFCOMM", "ParseActiveReport: Multi-connect state changed, refreshing list");
                _transport.Send(OppoProtocol.CmdMultiConnectInfo, OppoProtocol.PayEmpty);
                QueryMultiPriority();
                break;
            case OppoProtocol.EvtCompactness:
            case OppoProtocol.EvtHearingDetect:
            case OppoProtocol.EvtCodecType:
            case OppoProtocol.EvtPersonalNoise:
            case OppoProtocol.EvtGaming:
            case OppoProtocol.EvtEarScan:
            case OppoProtocol.EvtOneshot:
            case OppoProtocol.EvtToneChange:
                break;
            case OppoProtocol.EvtUserInteraction:
                if (bodyLen >= 5)
                {
                    var desc = OppoProtocol.ParseUserInteraction(pkt, bodyStart, bodyLen);
                    Log.D("RFCOMM", $"ParseActiveReport: User Interaction -> {desc ?? "(failed)"} raw={BitConverter.ToString(pkt, bodyStart, Math.Min(bodyLen, 12))}");
                }
                break;
            case OppoProtocol.EvtConnectionHistory:
                Log.D("RFCOMM", $"ParseActiveReport: Connection History raw={BitConverter.ToString(pkt, bodyStart, bodyLen)}");
                break;
            case OppoProtocol.EvtDiagnosisJson:
                Log.D("RFCOMM", $"ParseActiveReport: Diagnosis JSON raw={BitConverter.ToString(pkt, bodyStart, bodyLen)}");
                break;
            default:
                Log.D("RFCOMM", $"ParseActiveReport: Unrecognized subType 0x{subType:X2}");
                break;
        }
        StateChanged?.Invoke();
    }

    private void ParseBatteryList(byte[] pkt, int start, int len)
    {
        Log.D("RFCOMM", $"ParseBatteryList: len={len} raw={BitConverter.ToString(pkt, start, Math.Min(len, 20))}");
        if (len >= 8 && pkt[start] == 0x00 && pkt[start+1] == 0x04)
        {
            UpdateBatteryEntry("L", pkt[start+2], pkt[start+3] != 0);
            UpdateBatteryEntry("R", pkt[start+4], pkt[start+5] != 0);
            UpdateBatteryEntry("C", pkt[start+6], pkt[start+7] != 0);
            Log.D("RFCOMM", $"ParseBatteryList(SPP): L={pkt[start+2]}/{pkt[start+3]} R={pkt[start+4]}/{pkt[start+5]} C={pkt[start+6]}/{pkt[start+7]}");
            StateChanged?.Invoke();
            return;
        }
        if (len < 2) return;
        int count = pkt[start];
        for (int j = 0; j < count && start + 1 + j * 2 + 1 < start + len; j++)
        {
            int idx = pkt[start + 1 + j * 2];
            int raw = pkt[start + 1 + j * 2 + 1];
            int level = raw & 0x7F;
            bool charging = (raw & 0x80) != 0;
            var key = idx switch { 1 => "L", 2 => "R", 3 => "C", _ => null };
            if (key != null) UpdateBatteryEntry(key, level, charging);
        }
        StateChanged?.Invoke();
    }

    private (int Level, bool Charging)? ResolveBatteryLevel(string key, int reportedLevel, bool charging)
    {
        if (reportedLevel <= 0 || reportedLevel > 100) return null;
        return (reportedLevel, charging);
    }

    private void ParseNoiseChange(byte[] pkt, int start, int len)
    {
        if (len < 1) return;
        int kind = pkt[start];
        int infoStart = start + 1;
        int infoLen = len - 1;
        Log.D("RFCOMM", $"ParseNoiseChange: kind={kind} raw={BitConverter.ToString(pkt, start, Math.Min(len, 12))}");

        if (kind == 1)
        {
            var name = ParseNoiseBitmap(pkt, infoStart, infoLen);
            if (name != null)
            {
                State.AncMode = name;
                State.IntelligentRealtime = "";
                Log.D("RFCOMM", $"ParseNoiseChange: Manual ANC -> {name}");
            }
        }
        else if (kind == 4)
        {
            var name = ParseNoiseBitmap(pkt, infoStart, infoLen);
            if (name != null)
            {
                State.AncMode = "Smart";
                State.IntelligentRealtime = name;
                Log.D("RFCOMM", $"ParseNoiseChange: Intelligent realtime -> {name}");
            }
        }
        else if (kind == 0xF1)
        {
            var desc = OppoProtocol.ParseUserInteraction(pkt, infoStart, infoLen);
            Log.D("RFCOMM", $"ParseNoiseChange: User Interaction -> {desc ?? "(failed)"}");
        }
        else
        {
            var name = ParseNoiseBitmap(pkt, infoStart, infoLen);
            if (name != null)
            {
                State.AncMode = name;
                if (name != "Smart") State.IntelligentRealtime = "";
                Log.D("RFCOMM", $"ParseNoiseChange: Bitmap fallback kind={kind} -> {name}");
            }
            else
            {
                _transport.Send(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryAnc);
            }
        }
        StateChanged?.Invoke();
    }

    private string? ParseNoiseBitmap(byte[] pkt, int start, int len)
    {
        if (len < 2) return null;
        int mType = pkt[start];
        if (mType != 1) return null;

        int value = 0;
        for (int b = 0; start + 1 + b < start + len && b < 4; b++)
            value |= (pkt[start + 1 + b] & 0xFF) << (b * 8);
        int bit = 1;
        for (int i = 0; i < 32; i++)
        {
            if ((value & bit) != 0)
            {
                if (Caps.AncIndexToName.TryGetValue((byte)i, out var name))
                    return name;
                return i switch
                {
                    0 => "Off",
                    1 => "Transparency",
                    2 => "Light",
                    3 => "Medium",
                    4 => "Deep",
                    5 => "Smart",
                    _ => null
                };
            }
            bit *= 2;
        }
        return null;
    }

    private void ParseWearingData(byte[] pkt, int start, int len)
    {
        if (len < 3) return;
        int count = pkt[start + 1];
        for (int j = 0; j < count && start + 2 + j * 2 + 1 < start + len; j++)
        {
            int comp = pkt[start + 2 + j * 2];
            int st = pkt[start + 2 + j * 2 + 1];
            string status = st switch
            {
                0 => "Disconnected",
                1 => "Taken off",
                3 => "Wearing",
                4 => "In Case",
                5 => "Taken off",
                7 => "Wearing",
                _ => "Unknown"
            };
            if (comp == 1) State.WearingL = status;
            else if (comp == 2) State.WearingR = status;
        }
        Log.D("RFCOMM", $"ParseWearingData: L='{State.WearingL}' R='{State.WearingR}'");
        StateChanged?.Invoke();
    }

    private void ParseEq(byte[] pkt, int start, int len)
    {
        if (len >= 2)
        {
            byte eqId = pkt[start + 1];
            var name = Caps.EqNames.GetValueOrDefault(eqId);
            if (name == null) name = Caps.DeviceEqNames.GetValueOrDefault(eqId);
            State.EqPreset = name ?? "?";
        }
        StateChanged?.Invoke();
    }

    private void ParseEqAll(byte[] pkt, int start, int len)
    {
        try
        {
            var payload = Slice(pkt, start, len);
            var entries = OppoProtocol.ParseEqAll(payload);
            if (entries.Count == 0) { Log.D("RFCOMM", "ParseEqAll: 0 entries parsed"); return; }

            var now = DateTime.Now;
            foreach (var expired in _pendingDeleteEqIds.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
                _pendingDeleteEqIds.Remove(expired);

            List<EqInfoEntry> valid;
            if (_pendingDeleteEqIds.Count > 0)
            {
                valid = entries.Where(e => !_pendingDeleteEqIds.ContainsKey(e.EqId)).ToList();
                var before = entries.Count;
                var filtered = before - valid.Count;
                if (filtered > 0)
                {
                    var ids = string.Join(",", _pendingDeleteEqIds.Keys.Select(id => id.ToString()));
                    Log.D("RFCOMM", $"ParseEqAll: Filtered {filtered} pending delete entries (ids=[{ids}]), remaining {valid.Count}");
                }
                if (valid.Count == 0) { Log.D("RFCOMM", "ParseEqAll: No valid entries remaining"); return; }
            }
            else
                valid = entries.ToList();

            var deviceNames = new Dictionary<byte, string>();
            foreach (var e in valid)
                if (!deviceNames.ContainsKey(e.EqId))
                    deviceNames[e.EqId] = e.Name;

            Caps.DeviceEqNames = deviceNames;
            State.DeviceEqEntries = valid;

            foreach (var e in valid)
            {
                if (e.IsSelected && !string.IsNullOrEmpty(e.Name))
                {
                    State.EqPreset = e.Name;
                    break;
                }
            }

            Log.D("RFCOMM", $"ParseEqAll: {entries.Count} presets, names={(deviceNames.Count > 0 ? string.Join(",", deviceNames.Values) : "none")}");
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Ex("RFCOMM", "ParseEqAll", ex);
        }
    }

    private void ParseBatchStatus(byte[] pkt, int start, int len)
    {
        var payload = Slice(pkt, start, len);
        var features = OppoProtocol.ParseFeatureStatuses(payload);
        State.ReportedFeatures = new HashSet<byte>(features.Keys);
        State.FeatureProbeDone = true;
        Caps.ResolveGameModeProtocol(features);
        Log.D("RFCOMM", $"Feature status: raw={BitConverter.ToString(payload)}, " +
            $"Game protocol={(Caps.GameModeFeatureId == 0 ? "None" : $"feature 0x{Caps.GameModeFeatureId:X2}")}");

        for (int i = 0; i + 1 < len; i += 2)
        {
            byte feature = pkt[start + i];
            byte value = pkt[start + i + 1];
            if (feature == Caps.GameModeFeatureId)
                State.GameMode = value != 0;
            else if (feature == OppoProtocol.FeatureDualDevice)
                State.DualDevice = value != 0;
            else if (feature == OppoProtocol.FeatureSpatial)
                State.SpatialSound = value != 0;
            else if (feature == OppoProtocol.FeatureBassEngine)
                State.BassEngine = value != 0;
            else if (feature == OppoProtocol.FeatureVocalEnhance)
                State.VocalEnhance = value != 0;
            else if (feature == OppoProtocol.FeatureHearingEnhance)
                State.HearingEnhance = value != 0;
            else if (feature == OppoProtocol.FeatureLongPowerMode)
                State.LongPowerMode = value != 0;
            else if (feature == OppoProtocol.FeatureWearDetection)
                State.WearDetection = value != 0;
            else if (feature == OppoProtocol.FeatureSpineLiveMonitor)
                State.SpineHealth = value != 0;
        }
        RefineCapsFromSupportedCommands();
        StateChanged?.Invoke();
    }

    private void ParseMultiConnect(byte[] pkt, int start, int len)
    {
        try
        {
            Log.D("RFCOMM", "ParseMultiConnect: len=" + len + ", full=" + BitConverter.ToString(pkt, start, Math.Min(len, 48)));
            var devices = new List<ConnectedDeviceInfo>();
            if (len < 2) return;

            int count = pkt[start + 1];
            if (count <= 0 || count > 8)
            {
                Log.D("RFCOMM", "ParseMultiConnect: invalid count=" + count);
                return;
            }

            int pos = start + 2;
            for (int i = 0; i < count && pos + 8 < start + len; i++)
            {
                int entryStart = pos;
                var addr = string.Join(":", Enumerable.Range(0, 6).Select(j => pkt[pos + 5 - j].ToString("X2")));
                pos += 6;

                int elemByte6 = pkt[pos++];
                int connState = pkt[pos++];
                int flag = pkt[pos++];
                int nameLen = pkt[pos++];

                if (nameLen < 0 || pos + nameLen > start + len)
                {
                    Log.D("RFCOMM", "ParseMultiConnect: device[" + i + "] invalid nameLen=" + nameLen);
                    break;
                }

                string deviceName = nameLen > 0
                    ? System.Text.Encoding.UTF8.GetString(pkt, pos, nameLen).TrimEnd('\0')
                    : "Device " + addr.Substring(Math.Max(0, addr.Length - 5));
                pos += Math.Max(nameLen, 0);

                int entryLen = pos - entryStart;
                var rawEntry = new byte[entryLen];
                Array.Copy(pkt, entryStart, rawEntry, 0, entryLen);

                bool isCurrent = (flag & 0x01) != 0;
                bool isMainAudio = (flag & 0x02) != 0;
                bool isAudioActive = (flag & 0x04) != 0;

                devices.Add(new ConnectedDeviceInfo
                {
                    Address = addr,
                    DeviceName = deviceName,
                    ConnectionState = connState,
                    DeviceType = 0,
                    IsCurrentDevice = isCurrent,
                    IsAudioActive = isAudioActive,
                    IsMainAudioDevice = isMainAudio,
                    RawEntryBytes = rawEntry,
                    ElemByte6 = (byte)elemByte6,
                });
                Log.D("RFCOMM", $"ParseMultiConnect: device[{i}] addr={addr}, name=\"{deviceName}\", connState={connState}, flag=0x{flag:X2}, cur={isCurrent}");
            }

            if (devices.Count > 0)
            {
                devices = devices.OrderByDescending(d => d.IsCurrentDevice).ThenBy(d => d.DeviceName).ToList();
                State.ConnectedDevices = devices;
                State.MultiConnectListUpdatedAt = DateTime.Now;
                Log.D("RFCOMM", "ParseMultiConnect: Updated " + devices.Count + " devices: " + string.Join(", ", devices.Select(d => d.DeviceName)));
                StateChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Log.Ex("RFCOMM", "ParseMultiConnect", ex);
        }
    }

    private void ParseMultiPriority(byte[] pkt, int start, int len)
    {
        try
        {
            Log.D("RFCOMM", "ParseMultiPriority: len=" + len + ", data=" + BitConverter.ToString(pkt, start, Math.Min(len, 24)));
            if (len < 2) return;

            if (_priorityExplicitlySet)
            {
                Log.D("RFCOMM", "ParseMultiPriority: User explicitly set priority, skipping query readback");
                return;
            }

            int offset = start;
            if (len >= 3 && pkt[start] == 0x00
                && (pkt[start + 1] == 1 || pkt[start + 1] == 2))
            {
                offset = start + 1;
            }
            else if (pkt[start] != 1 && pkt[start] != 2)
            {
                Log.D("RFCOMM", $"ParseMultiPriority: Unrecognized layout, first byte=0x{pkt[start]:X2}");
                return;
            }

            int remain = start + len - offset;
            if (remain < 2) return;

            int level = pkt[offset];
            bool isHighLevel = level == 2;
            byte modeByte = pkt[offset + 1];
            bool autoMode = modeByte == 0;
            string priorityAddr = "";

            if (!autoMode && remain >= 8)
            {
                priorityAddr = string.Join(":",
                    Enumerable.Range(0, 6).Select(j => pkt[offset + 2 + 5 - j].ToString("X2")));
            }

            if (!autoMode && string.IsNullOrEmpty(priorityAddr))
            {
                autoMode = true;
                Log.D("RFCOMM", $"ParseMultiPriority: mode={modeByte} without MAC, falling back to auto");
            }

            State.MultiConnectAutoMode = autoMode;
            State.PriorityDeviceAddress = priorityAddr;
            Log.D("RFCOMM", $"ParseMultiPriority: level={level} high={isHighLevel} auto={autoMode} addr=\"{priorityAddr}\"");
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Ex("RFCOMM", "ParseMultiPriority", ex);
        }
    }
}
