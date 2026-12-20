using System.Collections.Generic;

namespace BudsTrayApp.Core.Services;

public static partial class OppoProtocol
{
    public static readonly byte[] AncOff          = { 0x01, 0x01, 0x01 };
    public static readonly byte[] AncSmart        = { 0x01, 0x01, 0x80 };
    public static readonly byte[] AncLight        = { 0x01, 0x01, 0x40 };
    public static readonly byte[] AncMedium       = { 0x01, 0x01, 0x20 };
    public static readonly byte[] AncDeep         = { 0x01, 0x01, 0x10 };
    public static readonly byte[] AncAdaptive     = { 0x01, 0x01, 0x00, 0x08 };
    public static readonly byte[] AncTransparency = { 0x01, 0x01, 0x04 };

    public static readonly Dictionary<(byte, byte), string> AncValues = new()
    {
        [(8, 0)]   = "Off",
        [(2, 0)]   = "Smart",
        [(0x80, 0)] = "Smart",
        [(0x40, 0)] = "Light",
        [(0x20, 0)] = "Medium",
        [(0x10, 0)] = "Deep",
        [(0, 1)]   = "Transparency",
        [(0, 2)]   = "Transparency",
        [(4, 0)]   = "Transparency",
        [(0, 8)]   = "Adaptive",
    };

    public static string LegacyAncSwap(string mode) => mode switch
    {
        "Smart" or "Light" or "Medium" or "Deep" => "Transparency",
        "Transparency" => "Smart",
        _ => mode
    };

    public static byte[] PktAncByIndex(byte protocolIndex)
    {
        int byteCount = (protocolIndex / 8) + 1;
        var payload = new byte[2 + byteCount];
        payload[0] = 0x01;
        payload[1] = 0x01;
        int bitPos = protocolIndex % 8;
        int bitVal = 1;
        for (int k = 0; k < bitPos; k++) bitVal *= 2;
        payload[2 + (protocolIndex / 8)] = (byte)bitVal;
        return BuildPacket(CmdAnc, payload);
    }

    public static byte[] PktAncMode(string mode) => mode switch
    {
        "Off"           => BuildPacket(CmdAnc, AncOff),
        "Smart"         => BuildPacket(CmdAnc, AncSmart),
        "Light"         => BuildPacket(CmdAnc, AncLight),
        "Medium"        => BuildPacket(CmdAnc, AncMedium),
        "Deep"          => BuildPacket(CmdAnc, AncDeep),
        "Adaptive"      => BuildPacket(CmdAnc, AncAdaptive),
        "Transparency"  => BuildPacket(CmdAnc, AncTransparency),
        _ => PktBattery
    };

    public static byte[] AncPayloadByName(string mode) => mode switch
    {
        "Off" => AncOff,
        "Smart" => AncSmart,
        "Light" => AncLight,
        "Medium" => AncMedium,
        "Deep" => AncDeep,
        "Adaptive" => AncAdaptive,
        "Transparency" => AncTransparency,
        _ => AncOff
    };

    public static byte[] AncPayloadByIndex(byte protocolIndex)
    {
        int byteCount = (protocolIndex / 8) + 1;
        var payload = new byte[2 + byteCount];
        payload[0] = 0x01;
        payload[1] = 0x01;
        int bitPos = protocolIndex % 8;
        int bitVal = 1;
        for (int k = 0; k < bitPos; k++) bitVal *= 2;
        payload[2 + (protocolIndex / 8)] = (byte)bitVal;
        return payload;
    }

    public static byte[] LongPressNoisePayload(byte noiseType, int modeMask)
    {
        int byteCount = 1;
        for (int i = 3; i > 0; i--)
        {
            if ((modeMask & (0xFF << (i * 8))) != 0)
            {
                byteCount = i + 1;
                break;
            }
        }

        var payload = new byte[2 + byteCount];
        payload[0] = 0x02;
        payload[1] = noiseType;
        for (int i = 0; i < byteCount; i++)
            payload[2 + i] = (byte)(modeMask >> (i * 8));
        return payload;
    }
}
