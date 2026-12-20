using System;
using System.Collections.Generic;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// User interaction event details (from 0x0204 subType=0xF1).
/// </summary>
public class UserInteractionEventInfo
{
    public byte Byte0 { get; }
    public byte Byte1 { get; }
    public byte Byte2 { get; }
    public byte Byte3 { get; }
    public byte Byte4 { get; }
    public List<int> Options { get; } = new();

    public UserInteractionEventInfo(byte[] payload, int start, int length)
    {
        if (length < 5) return;

        Byte0 = payload[start];
        Byte1 = payload[start + 1];
        Byte2 = payload[start + 2];
        Byte3 = payload[start + 3];
        Byte4 = payload[start + 4];

        int pos = start + 5;
        while (pos + 1 < start + length)
        {
            int opt = payload[pos] | (payload[pos + 1] << 8);
            Options.Add(opt);
            pos += 2;
        }
    }

    public static string SideName(byte v) => v switch
    {
        0x01 => "Left",
        0x02 => "Right",
        _ => $"Side({v})"
    };

    public static string ActionName(byte v) => v switch
    {
        0x00 => "Single Tap",
        0x02 => "Double Tap",
        0x03 => "Triple Tap",
        0x04 => "Long Press",
        0x07 => "Slide Up",
        0x08 => "Slide Down",
        _ => $"Action({v})"
    };

    public string Description =>
        $"{SideName(Byte0)} Button(0x{Byte1:X2}): {ActionName(Byte2)}" +
        (Byte3 != 0 ? $" +0x{Byte3:X2}" : "") +
        (Byte4 != 0 ? $" ctx=0x{Byte4:X2}" : "") +
        (Options.Count > 0 ? $" opts=[{string.Join(",", Options)}]" : "");
}
