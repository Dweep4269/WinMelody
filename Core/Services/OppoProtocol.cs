using System;
using System.Collections.Generic;
using System.Linq;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Services;

/// <summary>
/// OPPO/OnePlus RFCOMM & SPP/GATT protocol commands, payloads, bitmask decoders and codecs.
/// </summary>
public static partial class OppoProtocol
{
    public static readonly Guid OppoSppUuid = BudsTrayApp.Core.Protocol.OpoLinkIdentifiers.RfcommServiceUuid;

    public const byte Header = 0xAA;
    public const byte Seq = 0xF0;

    // Commands
    public const ushort CmdBattery = 0x0106;
    public const ushort CmdBatteryResp = 0x8106;
    public const ushort CmdAnc = 0x0404;
    public const ushort CmdQueryAnc = 0x010C;
    public const ushort CmdAncResp = 0x810C;
    public const ushort CmdActiveReport = 0x0204;
    public const ushort CmdSetFeature = 0x0403;
    public const ushort CmdSetEq = 0x0406;
    public const ushort CmdQueryEq = 0x010F;
    public const ushort CmdEqResp = 0x810F;
    public const ushort CmdEqNotify = 0x0504;
    public const ushort CmdSpatialAudio = 0x0422;
    public const ushort CmdQueryNotifyCapability = 0x0200;
    public const ushort CmdRegisterNotifySingle = 0x0201;
    public const ushort CmdRegisterNotify = 0x0205;
    public const ushort CmdBatchQuery = 0x010D;
    public const ushort CmdBatchQueryResp = 0x810D;
    public const ushort CmdMultiConnectInfo = 0x0112;
    public const ushort CmdMultiConnectResp = 0x8112;
    public const ushort CmdOperateHandheld = 0x0429;
    public const ushort CmdSetRelatedDeviceInfo = 0x0408;
    public const ushort CmdQueryProductId = 0x0103;
    public const ushort CmdProductIdResp = 0x8103;

    // Query Commands (0x1xx)
    public const ushort CmdQueryCapability   = 0x0100;
    public const ushort CmdCapabilityResp    = 0x8100;
    public const ushort CmdQueryMtu          = 0x0101;
    public const ushort CmdQueryVendorId     = 0x0102;
    public const ushort CmdQueryVersion      = 0x0105;
    public const ushort CmdQueryUpgradeCap   = 0x0107;
    public const ushort CmdQueryFunctionKey  = 0x0108;
    public const ushort CmdQueryFunctionKeyResp = 0x8108;
    public const ushort CmdQueryEarStatus    = 0x0109;
    public const ushort CmdQueryColorId      = 0x010B;
    public const ushort CmdQueryFeatureState = 0x010D;
    public const ushort CmdQueryCodecType    = 0x0114;
    public const ushort CmdQueryHearing      = 0x0115;
    public const ushort CmdQueryHearingFilter = 0x0116;
    public const ushort CmdQueryEarRestore   = 0x0118;
    public const ushort CmdQueryZenMode      = 0x0119;
    public const ushort CmdQueryCapBitmap    = 0x011C;
    public const ushort CmdTriangleInfoResp  = 0x811C;
    public const ushort CmdQueryFreeDialog   = 0x011D;
    public const ushort CmdQueryEarScan      = 0x011E;
    public const ushort CmdQueryEarScanFilter = 0x011F;
    public const ushort CmdQueryEarTone      = 0x0121;
    public const ushort CmdQueryEqAll        = 0x0122;
    public const ushort CmdQueryCodecList    = 0x0123;
    public const ushort CmdQueryBassEngine   = 0x0124;
    public const ushort CmdQueryAccountKey   = 0x0125;
    public const ushort CmdQuerySpineHistory = 0x0126;
    public const ushort CmdQueryScreenOffDelay = 0x0127;
    public const ushort CmdQuerySpineCalib   = 0x0129;
    public const ushort CmdQueryHeadsetSpatial = 0x012A;
    public const ushort CmdHeadsetSpatialResp  = 0x812A;
    public const ushort CmdQueryGameSound    = 0x012B;
    public const ushort CmdQueryAiSummary    = 0x012E;
    public const ushort CmdQueryVolumeValue  = 0x0130;
    public const ushort CmdQueryAiTranslate  = 0x0131;
    public const ushort CmdQueryMultiPriority = 0x0132;
    public const ushort CmdMultiPriorityResp  = 0x8132;
    public const ushort CmdQueryTapLevel     = 0x0133;

    // Set Commands (0x4xx)
    public const ushort CmdSetFindMode       = 0x0400;
    public const ushort CmdSetKeyFunction    = 0x0402;
    public const ushort CmdSetSwitchFeature  = 0x0403;
    public const ushort CmdSetNoiseMode      = 0x0404;
    public const ushort CmdSetCompactness    = 0x0405;
    public const ushort CmdSetEqPreset       = 0x0406;
    public const ushort CmdSetRelatedDevice  = 0x0408;
    public const ushort CmdSetHearingDetect  = 0x040D;
    public const ushort CmdSetCodec          = 0x040E;
    public const ushort CmdSetCameraStatus   = 0x040F;
    public const ushort CmdSetZenMode        = 0x0410;
    public const ushort CmdSetEarRestore     = 0x0411;
    public const ushort CmdSetPersonalNoise  = 0x0412;
    public const ushort CmdSetHostTriangle   = 0x0413;
    public const ushort CmdSetFreeDialogTime = 0x0414;
    public const ushort CmdSetEarScanData    = 0x0415;
    public const ushort CmdSetTone           = 0x0417;
    public const ushort CmdSetEqDetail       = 0x0418;
    public const ushort CmdSetHighAudioCodec = 0x041A;
    public const ushort CmdSetBassEngine     = 0x041B;
    public const ushort CmdSetPhoneSpatial   = 0x041E;
    public const ushort CmdSetBuildModel     = 0x041F;
    public const ushort CmdSetGameStatus     = 0x0420;
    public const ushort CmdSetSpineRange     = 0x0421;
    public const ushort CmdSetFeatureSwitch  = 0x0423;
    public const ushort CmdSetLeAudioAction  = 0x0424;
    public const ushort CmdSetAiSummary      = 0x0425;
    public const ushort CmdSetAiPromptSound  = 0x0426;
    public const ushort CmdSetVolumeValue    = 0x0427;
    public const ushort CmdSetTranslateApp   = 0x0428;
    public const ushort CmdSetTapLevel       = 0x042D;
    public const ushort CmdSetVoiceMultiConv = 0x042E;
    public const ushort CmdFindDevice        = 0x0435;

    public const ushort CmdSpatialAudioResp  = 0x8422;
    public const ushort CmdNotifyCapabilityResp = 0x8200;
    public const ushort CmdRegisterNotifyResp   = 0x8201;
    public const ushort CmdRegisterNotifyEvent  = 0x8202;
    public const ushort CmdCancelNotifyResp     = 0x8203;
    public const ushort CmdRegisterMultiResp    = 0x8205;

    // Notification Event SubTypes (0x0204)
    public const byte EvtBattery       = 0x01;
    public const byte EvtEarBudsStatus = 0x02;
    public const byte EvtNoiseMode     = 0x03;
    public const byte EvtCompactness   = 0x04;
    public const byte EvtGameMode      = 0x05;
    public const byte EvtMultiConnect  = 0x06;
    public const byte EvtHearingDetect = 0x08;
    public const byte EvtCodecType     = 0x09;
    public const byte EvtZenMode       = 0x0A;
    public const byte EvtPersonalNoise = 0x0B;
    public const byte EvtTriangle      = 0x0D;
    public const byte EvtEarScan       = 0x0E;
    public const byte EvtGaming        = 0x0F;
    public const byte EvtOneshot       = 0x10;
    public const byte EvtToneChange    = 0x11;
    public const byte EvtUserInteraction = 0xF1;
    public const byte EvtConnectionHistory = 0xF2;
    public const byte EvtDiagnosisJson     = 0xF4;

    public static string ActiveReportName(int subType) => subType switch
    {
        EvtBattery       => "Battery",
        EvtEarBudsStatus => "Wearing Status",
        EvtNoiseMode     => "Noise Cancellation Changed",
        EvtCompactness   => "Fit Detection",
        EvtGameMode      => "Game Mode",
        EvtMultiConnect  => "Multi-Connect Status",
        EvtHearingDetect => "Hearing Detection",
        EvtCodecType     => "Codec Type",
        EvtZenMode       => "Zen Mode",
        EvtPersonalNoise => "Personalized ANC",
        EvtTriangle      => "Spatial Audio Triangle",
        EvtEarScan       => "Ear Canal Scan",
        EvtGaming        => "Gaming/Handheld Public Event",
        EvtOneshot       => "Oneshot",
        EvtToneChange    => "Tone Changed",
        EvtUserInteraction => "User Interaction",
        EvtConnectionHistory => "Connection History",
        EvtDiagnosisJson => "Diagnosis JSON",
        _                => $"Unknown (0x{subType:X2})"
    };

    public static readonly byte[] SpatialOff   = { 0x00 };
    public static readonly byte[] SpatialFixed = { 0x01 };
    public static readonly byte[] SpatialTrack = { 0x02 };

    public static byte[] BuildPacket(ushort cmd, byte[]? payload = null)
    {
        payload ??= Array.Empty<byte>();
        int totalLen = 7 + payload.Length;
        var pkt = new byte[2 + totalLen];
        pkt[0] = Header;
        pkt[1] = (byte)totalLen;
        pkt[2] = 0x00;
        pkt[3] = 0x00;
        pkt[4] = (byte)(cmd & 0xFF);
        pkt[5] = (byte)((cmd / 256) & 0xFF);
        pkt[6] = Seq;
        pkt[7] = (byte)(payload.Length & 0xFF);
        pkt[8] = (byte)((payload.Length / 256) & 0xFF);
        Buffer.BlockCopy(payload, 0, pkt, 9, payload.Length);
        return pkt;
    }

    public static byte[] BuildFeaturePacket(byte feature, bool on) =>
        BuildPacket(CmdSetFeature, new[] { feature, (byte)(on ? 0x01 : 0x00) });

    public static readonly byte[] PktBattery = BuildPacket(CmdBattery);
    public static readonly byte[] PktQueryAnc = BuildPacket(CmdQueryAnc, new byte[] { 0x01, 0x01 });
    public static readonly byte[] PktQueryEq = BuildPacket(CmdQueryEq);
    public static readonly byte[] PktRegisterNotify = BuildPacket(CmdRegisterNotify, PayRegisterNotify);
    public static readonly byte[] PktRegisterWear = BuildPacket(CmdRegisterNotifySingle, PayRegisterWear);
    public static readonly byte[] PayQueryNotifyCapability = Array.Empty<byte>();

    public static byte[] BuildNotifyRegistrationPayload(IEnumerable<byte> eventIds)
    {
        var events = eventIds.Distinct().ToArray();
        var payload = new byte[events.Length + 1];
        payload[0] = (byte)events.Length;
        events.CopyTo(payload, 1);
        return payload;
    }

    public static byte[] ParseNotifyCapabilities(byte[] payload)
    {
        if (payload.Length < 2 || payload[0] != 0) return Array.Empty<byte>();
        int count = Math.Min(payload[1], payload.Length - 2);
        return payload.Skip(2).Take(count).Distinct().ToArray();
    }

    public static readonly byte[] PktBatchQuery = BuildPacket(CmdBatchQuery,
        new byte[] { 0x0B, 0x05, 0x04, 0x0B, 0x11, 0x13, 0x18, 0x06, 0x1B, 0x1C, 0x27, 0x28 });

    public static readonly byte[] PktMultiConnectInfo = BuildPacket(CmdMultiConnectInfo);
    public static readonly string[] SupportedBrands = { "OPPO", "OnePlus", "realme" };

    public static byte[] PktSpatialAudio(string mode) => mode switch
    {
        "Fixed"  => BuildPacket(CmdSpatialAudio, SpatialFixed),
        "Track"  => BuildPacket(CmdSpatialAudio, SpatialTrack),
        _        => BuildPacket(CmdSpatialAudio, SpatialOff),
    };

    public static readonly byte[] PayEmpty = Array.Empty<byte>();

    private static readonly ushort[][] CapabilityCommands =
    [
        [261], [262], [263], [264, 1025, 1046], [265], [1024], [1026], [1027], [268, 1028], [1029],
        [1030, 271], [1031], [], [1032], [1033], [], [], [276], [], [1038, 1037, 277, 278],
        [1039], [1040, 281], [517], [3840], [], [280, 1041], [282, 1042], [284, 1043], [],
        [274, 1035], [286, 287, 1045], [1037], [], [289, 1047], [290, 1048], [], [285, 1044],
        [291, 1050], [292, 1051], [293, 1052, 295, 1053, 1055], [1057, 35, 36, 34, 294, 297],
        [61185], [61186], [61187, 1054], [1056], [28], [], [1058, 298], [61188], [1059, 299], [],
        [1060], [61190], [], [], [1061, 302, 1062], [303], [1063, 304], [305, 1064], [1065, 306],
        [20], [1069, 307], [1070], [61191], [61192], [61193], [1073, 308],
    ];

    public static HashSet<ushort> ParseCapabilityCommands(byte[] payload)
    {
        var commands = new HashSet<ushort>();
        if (payload.Length <= 1 || payload[0] != 0) return commands;
        int bitCount = Math.Min((payload.Length - 1) * 8, CapabilityCommands.Length);
        for (int bit = 0; bit < bitCount; bit++)
        {
            if ((payload[1 + bit / 8] & (1 << (bit % 8))) == 0) continue;
            foreach (var command in CapabilityCommands[bit]) commands.Add(command);
        }
        return commands;
    }

    public static byte[] CapabilityBitmap(byte[] payload)
    {
        if (payload.Length <= 1) return Array.Empty<byte>();
        var bitmap = new byte[payload.Length - 1];
        Buffer.BlockCopy(payload, 1, bitmap, 0, bitmap.Length);
        return bitmap;
    }

    public static string CapabilityBitmapBits(byte[] bitmap)
    {
        var bits = new char[bitmap.Length * 8];
        for (int bit = 0; bit < bits.Length; bit++)
            bits[bit] = (bitmap[bit / 8] & (1 << (bit % 8))) != 0 ? '1' : '0';
        return new string(bits);
    }

    public static readonly byte[] PayQueryEqAll = { 0x01, 0x05 };
    public static readonly byte[] PayQueryAnc = { 0x01, 0x01 };
    public static readonly byte[] PayQueryAncIntelligent = { 0x04, 0x01 };
    public static readonly byte[] PayQueryLongPressNoiseLeft = { 0x02, 0x03 };
    public static readonly byte[] PayQueryLongPressNoiseRight = { 0x02, 0x04 };
    public static readonly byte[] PayRegisterNotify = { 0x01, 0x01, 0x02, 0x02 };
    public static readonly byte[] PayRegisterWear = { 0x02, 0x02 };
    public static readonly byte[] PayBatchQuery = { 0x0B, 0x05, 0x04, 0x0B, 0x11, 0x13, 0x18, 0x06, 0x1B, 0x1C, 0x27, 0x28 };

    public static byte[] BuildFeatureQuery(DeviceCapabilities caps)
    {
        var features = new List<byte> { 0x05 };
        if (caps.HasDualDevice)        features.Add(0x11);
        if (caps.HasWearDetection)     features.Add(0x04);
        if (caps.HasVocalEnhance)      features.Add(0x09);
        if (caps.HasHearingEnhancement) features.Add(0x0B);
        if (caps.HasLongPowerMode)     features.Add(0x17);
        if (caps.HasBassEngine)        features.Add(0x1D);
        features.Add(FeatureGameLL);
        features.Add(FeatureGameMain);
        if (caps.SpatialTypes.Count > 0) features.Add(0x1B);
        if (caps.HasGameSound)
        {
            features.Add(0x27);
            if (!features.Contains(FeatureGameMain)) features.Add(FeatureGameMain);
        }
        var payload = new byte[features.Count + 1];
        payload[0] = (byte)features.Count;
        features.CopyTo(payload, 1);
        return payload;
    }

    public static Dictionary<byte, byte> ParseFeatureStatuses(byte[] payload)
    {
        var result = new Dictionary<byte, byte>();
        for (int i = 0; i + 1 < payload.Length; i += 2)
            result[payload[i]] = payload[i + 1];
        return result;
    }

    public static byte[] KeyFunctionQueryPayload() => new byte[] { 0x03, 0x02, 0x03, 0x01 };

    public static List<KeyFunctionItem> ParseKeyFunctions(byte[] payload)
    {
        var result = new List<KeyFunctionItem>();
        if (payload == null || payload.Length < 2 || payload[0] != 0) return result;

        int count = payload[1];
        int pos = 2;
        for (int i = 0; i < count && pos + 4 <= payload.Length; i++, pos += 4)
            result.Add(new KeyFunctionItem(payload[pos], payload[pos + 1], payload[pos + 2], payload[pos + 3]));
        return result;
    }

    public static byte[] BuildKeyFunctionPayload(IReadOnlyList<KeyFunctionItem> items)
    {
        var payload = new byte[1 + items.Count * 4];
        payload[0] = (byte)items.Count;
        int pos = 1;
        foreach (var item in items)
        {
            var data = item.ToBytes();
            Buffer.BlockCopy(data, 0, payload, pos, data.Length);
            pos += data.Length;
        }
        return payload;
    }

    public static byte[] FeaturePayload(byte feature, bool on)
    {
        return new byte[] { feature, (byte)(on ? 0x01 : 0x00) };
    }

    public static byte[] SpatialPayload(string mode) => mode switch
    {
        "Fixed" => SpatialFixed,
        "Track" => SpatialTrack,
        _ => SpatialOff,
    };

    public static byte[] CodecPayload(byte codec) => new[] { codec };
    public static byte[] FeatureSwitchPayload(byte value, bool enable) =>
        new[] { value, (byte)(enable ? 0x01 : 0x00) };
    public static byte[] FindDevicePayload(bool start) => new[] { (byte)(start ? 0x01 : 0x00) };

    public static byte[] BuildModelPayload(string model)
    {
        var b = System.Text.Encoding.UTF8.GetBytes(model ?? "");
        var payload = new byte[1 + b.Length];
        payload[0] = (byte)(b.Length & 0xFF);
        Buffer.BlockCopy(b, 0, payload, 1, b.Length);
        return payload;
    }

    public static string? ParseVersion(byte[] payload)
    {
        if (payload == null || payload.Length < 3 || payload[0] != 0) return null;
        try
        {
            var s = System.Text.Encoding.UTF8.GetString(payload, 2, payload.Length - 2)
                        .TrimEnd('\0').Trim();
            return string.IsNullOrEmpty(s) ? null : s;
        }
        catch { return null; }
    }

    public static int ParseCodecType(byte[] payload)
    {
        int raw;
        string format;

        if (payload != null && payload.Length == 2 && payload[0] == 0)
        {
            raw = payload[1];
            format = "SPP";
        }
        else if (payload != null && payload.Length >= 4 && payload[0] == 0)
        {
            int n = payload[1];
            if (n <= 0 || payload.Length < 2 + n * 2) return -1;
            raw = -1;
            for (int i = 0; i < n; i++)
            {
                if (payload[3 + i * 2] != 0) { raw = payload[2 + i * 2]; break; }
            }
            if (raw < 0) return -1;
            format = "GATT";
        }
        else return -1;

        Log.D("CODEC", $"ParseCodecType({format}): raw={raw} -> {CodecName(raw)}");
        return raw;
    }

    public static string? ParseUserInteraction(byte[] payload, int start, int len)
    {
        try
        {
            if (payload == null || len < 5) return null;
            var evt = new UserInteractionEventInfo(payload, start, len);
            return evt.Description;
        }
        catch
        {
            return null;
        }
    }

    public static string CodecName(int id) => id switch
    {
        0 => "SBC",
        1 => "LDAC",
        2 => "AAC",
        3 => "LHDC",
        4 => "LC3",
        5 => "aptX",
        6 => "aptX HD",
        7 => "aptX Adaptive",
        8 => "LHDC",
        -1 => "-",
        _ => $"Unknown ({id})"
    };

    public static int ParseHeadsetSpatialType(byte[] payload)
    {
        if (payload == null || payload.Length <= 1) return -1;
        if (payload[0] != 0) return -1;
        return payload[1];
    }

    public static string SpatialTypeToName(int type) => type switch
    {
        1 => "Fixed",
        2 => "Track",
        _ => "Off",
    };

    public static string? ParseProductId(byte[] payload)
    {
        if (payload == null || payload.Length != 4) return null;
        if (payload[0] != 0) return null;
        int id = payload[1] + payload[2] * 256 + payload[3] * 65536;
        return id.ToString("X6");
    }

    public static List<EqInfoEntry> ParseEqAll(byte[] payload)
    {
        var entries = new List<EqInfoEntry>();
        if (payload == null || payload.Length < 2) return entries;

        if (payload[0] != 0) return entries;
        int count = payload[1];
        int pos = 2;

        for (int i = 0; i < count && pos < payload.Length; i++)
        {
            if (pos + 5 > payload.Length) break;

            bool isSelected  = payload[pos] != 0;
            sbyte minValue  = (sbyte)payload[pos + 1];
            sbyte maxValue  = (sbyte)payload[pos + 2];
            byte  eqId      = payload[pos + 3];
            int   nameLen   = payload[pos + 4];
            pos += 5;

            string name = "";
            if (nameLen > 0 && pos + nameLen <= payload.Length)
            {
                name = System.Text.Encoding.UTF8.GetString(payload, pos, nameLen).Trim();
                pos += nameLen;
            }

            if (pos + 1 > payload.Length) break;
            int freqCount = payload[pos++];

            var freqs = new int[freqCount];
            var gains = new int[freqCount];

            for (int j = 0; j < freqCount && pos + 3 <= payload.Length; j++)
            {
                freqs[j] = payload[pos] | (payload[pos + 1] << 8);
                gains[j] = (sbyte)payload[pos + 2];
                pos += 3;
            }

            entries.Add(new EqInfoEntry
            {
                EqId = eqId,
                MinValue = minValue,
                MaxValue = maxValue,
                Name = name,
                IsSelected = isSelected,
                Frequencies = freqs,
                Gains = gains,
            });
        }

        return entries;
    }

    public static byte[] EqDeletePayload(int eqId) => [3, 0xFA, 0x06, (byte)eqId, 0];

    public static byte[] EqDeletePayload(EqInfoEntry entry) =>
        EqInfoPayload(3, entry.Gains, entry.Frequencies, entry.Name, entry.EqId, entry.MinValue, entry.MaxValue);

    public static byte[] EqDetailPayload(int[] gains, int[] frequencies) =>
        EqDetailPayload(gains, frequencies, "");

    public static byte[] EqDetailPayload(int[] gains, int[] frequencies, string name, byte eqId = 0) =>
        EqInfoPayload(1, gains, frequencies, name, eqId, -6, 6);

    public static byte[] EqUpdatePayload(EqInfoEntry entry) =>
        EqInfoPayload(2, entry.Gains, entry.Frequencies, entry.Name, entry.EqId, entry.MinValue, entry.MaxValue);

    private static byte[] EqInfoPayload(int actionType, int[] gains, int[] frequencies, string name, byte eqId, int minValue, int maxValue)
    {
        int count = Math.Min(gains.Length, frequencies.Length);
        count = Math.Clamp(count, 1, 32);
        byte[] nameBytes = string.IsNullOrEmpty(name) ? Array.Empty<byte>() : System.Text.Encoding.UTF8.GetBytes(name);
        int nameLen = nameBytes.Length;
        var payload = new byte[5 + nameLen + 1 + 3 * count];
        payload[0] = (byte)actionType;
        payload[1] = unchecked((byte)(sbyte)Math.Clamp(minValue, -128, 127));
        payload[2] = unchecked((byte)(sbyte)Math.Clamp(maxValue, -128, 127));
        payload[3] = eqId;
        payload[4] = (byte)nameLen;
        if (nameLen > 0)
            nameBytes.CopyTo(payload, 5);
        payload[5 + nameLen] = (byte)count;
        for (int i = 0; i < count; i++)
        {
            int freq = frequencies[i];
            int offset = 6 + nameLen + 3 * i;
            payload[offset]       = (byte)(freq & 0xFF);
            payload[offset + 1]   = (byte)((freq >> 8) & 0xFF);
            payload[offset + 2]   = unchecked((byte)(sbyte)Math.Clamp(gains[i], minValue, maxValue));
        }
        return payload;
    }
}
