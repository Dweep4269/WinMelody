using System;
using System.Collections.Generic;
using System.Linq;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Services;

public static partial class OppoProtocol
{
    public const byte MultiOpConnect = 0x01;
    public const byte MultiOpDisconnect = 0x02;
    public const byte MultiOpUnpair = 0x03;
    public const byte MultiOpSetPriority = 0x04;

    public static byte[] MultiConnectOpPayload(byte operateType, string targetAddress, bool clearAddress = false)
    {
        var mac = ParseMac(targetAddress);
        if (operateType == MultiOpSetPriority)
        {
            if (clearAddress)
                return new byte[] { operateType, 0x00 };
            else
            {
                var payload = new byte[8];
                payload[0] = operateType;
                payload[1] = 0x01;
                Buffer.BlockCopy(mac, 0, payload, 2, 6);
                return payload;
            }
        }
        else
        {
            var payload = new byte[7];
            payload[0] = operateType;
            Buffer.BlockCopy(mac, 0, payload, 1, 6);
            return payload;
        }
    }

    public static byte[] OperateHandheldPayload(string targetAddress, bool connect) =>
        MultiConnectOpPayload(connect ? MultiOpConnect : MultiOpDisconnect, targetAddress);

    public static byte[] RelatedDeviceInfoPayload(
        string hostAddress,
        byte hostType,
        IEnumerable<ConnectedDeviceInfo> relatedDevices)
    {
        var related = relatedDevices.Take(6).ToList();
        var payload = new byte[8 + related.Count * 8];
        payload[0] = hostType;
        Buffer.BlockCopy(ParseMac(hostAddress), 0, payload, 1, 6);
        payload[7] = (byte)related.Count;

        int pos = 8;
        foreach (var device in related)
        {
            payload[pos] = device.ElemByte6;
            Buffer.BlockCopy(ParseMac(device.Address), 0, payload, pos + 1, 6);
            payload[pos + 7] = (byte)device.ConnectionState;
            pos += 8;
        }
        return payload;
    }

    internal static byte[] ParseMac(string address)
    {
        var mac = new byte[6];
        if (string.IsNullOrEmpty(address)) return mac;
        var parts = address.Split(':');
        for (int i = 0; i < 6 && i < parts.Length; i++)
        {
            try { mac[i] = Convert.ToByte(parts[i], 16); }
            catch { mac[i] = 0; }
        }
        return mac;
    }
}
