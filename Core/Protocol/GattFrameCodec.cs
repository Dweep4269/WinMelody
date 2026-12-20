using System;
using System.Collections.Generic;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// BLE GATT frame format: cmd(2 LE) | transId(1) | payLen(2 LE) | payload
/// </summary>
public sealed class GattFrameCodec : IFrameCodec
{
    private const int HeaderLen = 5;
    private const int MaxFrame = 4096;
    private byte _txnCounter;

    public byte[] Encode(ushort cmd, byte[] payload)
    {
        payload ??= Array.Empty<byte>();
        var pkt = new byte[HeaderLen + payload.Length];
        pkt[0] = (byte)(cmd & 0xFF);
        pkt[1] = (byte)((cmd / 256) & 0xFF);
        pkt[2] = _txnCounter;
        pkt[3] = (byte)(payload.Length & 0xFF);
        pkt[4] = (byte)((payload.Length / 256) & 0xFF);
        Buffer.BlockCopy(payload, 0, pkt, HeaderLen, payload.Length);

        _txnCounter = (byte)((_txnCounter + 1) & 0xFF);
        return pkt;
    }

    public bool TryDecode(List<byte> buffer, out PodFrame frame)
    {
        frame = default;
        if (buffer.Count < HeaderLen) return false;

        ushort cmd = (ushort)(buffer[0] + buffer[1] * 256);
        byte seq = buffer[2];
        int payLen = buffer[3] + buffer[4] * 256;

        if (payLen < 0 || payLen > MaxFrame)
        {
            Log.D("GATTCODEC", $"Discarding illegal frame: payLen={payLen} cmd=0x{cmd:X4}");
            buffer.RemoveAt(0);
            return false;
        }

        int frameLen = HeaderLen + payLen;
        if (buffer.Count < frameLen) return false;

        var payload = new byte[payLen];
        buffer.CopyTo(HeaderLen, payload, 0, payLen);
        buffer.RemoveRange(0, frameLen);

        frame = new PodFrame(cmd, payload, seq);
        return true;
    }
}
