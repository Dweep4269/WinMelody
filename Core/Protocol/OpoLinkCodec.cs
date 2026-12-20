using System;
using System.Collections.Generic;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// Shared OPOv1 link codec used by both SPP/RFCOMM and BLE GATT.
///
/// Link frame layout (documented OPOv1 layout):
///   0xAA | varint(L, 1-2 bytes, 7-bit little-endian, high bit = continuation)
///        | control/FSN (bits 0-1: 0 = complete single frame, 1 = first, 2 = middle, 3 = last)
///        | 0x00 reserved
///        | [1-byte chunk index, multi-frame only]
///        | chunk of the TLV packet
/// L counts the bytes after the varint, so it includes control + reserved (+ chunk index) + chunk.
///
/// TLV packet layout: cmd u16 LE | seq u8 | payLen u16 LE | payload.
/// Responses set bit 15 of cmd (0x8000) and echo the request sequence byte.
///
/// Payload bytes are length-delimited, not byte-stuffed: a 0xAA inside a chunk is ordinary data
/// and never starts a new frame. Frames larger than the link MTU are split into multi-frame
/// chunks and reassembled on receive; receive parsing is stream based and tolerates coalesced or
/// arbitrarily fragmented feeds as well as leading garbage/resynchronisation.
/// </summary>
public sealed class OpoLinkCodec : IFrameCodec
{
    public const byte StartByte = OpoLinkIdentifiers.StartByte;
    public const int TlvHeaderSize = 5;
    public const int SppDefaultFrameSize = 660;
    public const int GattDefaultFrameSize = 500;
    public const int MaxSupportedFrameSize = 12388;
    public const int MaxTlvPayload = ushort.MaxValue;
    public const int MaxAssembledPacketSize = TlvHeaderSize + MaxTlvPayload;

    private const int MinFrameSize = 9; // AA + varint(1) + control + reserved + 5-byte TLV
    private const int MaxVarintBytes = 2;
    private const int MaxVarintValue = 16383; // (1 << 14) - 1

    private readonly object _sync = new();
    private readonly int _maxFrameSize;
    private readonly List<byte> _assembly = new();
    private bool _assembling;
    private byte _nextSeq;

    public OpoLinkCodec(int maxFrameSize = SppDefaultFrameSize)
    {
        if (maxFrameSize < MinFrameSize || maxFrameSize > MaxSupportedFrameSize)
            throw new ArgumentOutOfRangeException(nameof(maxFrameSize),
                $"Link frame size must be between {MinFrameSize} and {MaxSupportedFrameSize} bytes.");
        _maxFrameSize = maxFrameSize;
    }

    public int MaxFrameSize => _maxFrameSize;

    /// <summary>Allocate the next per-address sequence byte (0-255, wrapping).</summary>
    public byte AllocateSequence()
    {
        lock (_sync)
        {
            byte seq = _nextSeq;
            _nextSeq = unchecked((byte)(_nextSeq + 1));
            return seq;
        }
    }

    /// <summary>Set the next sequence byte used by <see cref="Encode(ushort, byte[])"/>.</summary>
    public void ResetSequence(byte next = 0)
    {
        lock (_sync) _nextSeq = next;
    }

    /// <summary>Clear any partially reassembled multi-frame packet (used on link reset).</summary>
    public void Reset()
    {
        lock (_sync)
        {
            _assembly.Clear();
            _assembling = false;
        }
    }

    public byte[] Encode(ushort cmd, byte[] payload) => Encode(cmd, payload, AllocateSequence());

    /// <summary>Encode a command with an explicit sequence byte into concatenated link frame(s).</summary>
    public byte[] Encode(ushort cmd, byte[] payload, byte seq)
    {
        var frames = EncodeFrames(cmd, payload, seq);
        if (frames.Count == 1) return frames[0];

        int total = 0;
        for (int i = 0; i < frames.Count; i++) total += frames[i].Length;
        var result = new byte[total];
        int offset = 0;
        for (int i = 0; i < frames.Count; i++)
        {
            Buffer.BlockCopy(frames[i], 0, result, offset, frames[i].Length);
            offset += frames[i].Length;
        }
        return result;
    }

    /// <summary>Encode a command into one or more complete link frames for the configured MTU.</summary>
    public IReadOnlyList<byte[]> EncodeFrames(ushort cmd, byte[] payload, byte seq)
    {
        payload ??= Array.Empty<byte>();
        if (payload.Length > MaxTlvPayload)
            throw new ArgumentException($"Payload length {payload.Length} exceeds TLV limit {MaxTlvPayload}.", nameof(payload));

        var tlv = new byte[TlvHeaderSize + payload.Length];
        tlv[0] = (byte)(cmd & 0xFF);
        tlv[1] = (byte)((cmd >> 8) & 0xFF);
        tlv[2] = seq;
        tlv[3] = (byte)(payload.Length & 0xFF);
        tlv[4] = (byte)((payload.Length >> 8) & 0xFF);
        if (payload.Length > 0) Buffer.BlockCopy(payload, 0, tlv, TlvHeaderSize, payload.Length);

        return BuildLinkFrames(tlv, _maxFrameSize);
    }

    /// <summary>
    /// Split a complete TLV packet into OPOv1 link frames respecting the maximum frame size.
    /// Single-frame packets use control 0; larger packets use control 1 (first), 2 (middle),
    /// 3 (last) with a 1-byte chunk index counting from 0.
    /// </summary>
    public static IReadOnlyList<byte[]> BuildLinkFrames(byte[] tlvPacket, int maxFrameSize)
    {
        if (tlvPacket == null) throw new ArgumentNullException(nameof(tlvPacket));
        if (maxFrameSize < MinFrameSize || maxFrameSize > MaxSupportedFrameSize)
            throw new ArgumentOutOfRangeException(nameof(maxFrameSize));
        if (tlvPacket.Length > MaxAssembledPacketSize)
            throw new ArgumentException("TLV packet exceeds maximum supported size.", nameof(tlvPacket));

        var frames = new List<byte[]>();
        int totalLength = tlvPacket.Length;
        int offset = 0;
        int chunkIndex = 0;

        while (offset < totalLength)
        {
            int remaining = totalLength - offset;
            int varintBytes;
            byte control;
            int chunkLength;

            if (chunkIndex == 0)
            {
                varintBytes = maxFrameSize > 129 && remaining > 125 ? 2 : 1;
                int singleMaxTlv = maxFrameSize - varintBytes - 3;
                if (remaining <= singleMaxTlv)
                {
                    control = 0;
                    chunkLength = remaining;
                }
                else
                {
                    control = 1;
                    chunkLength = Math.Min(remaining, maxFrameSize - varintBytes - 4);
                }
            }
            else
            {
                varintBytes = maxFrameSize > 129 && remaining > 124 ? 2 : 1;
                int multiPayloadMax = maxFrameSize - varintBytes - 4;
                chunkLength = Math.Min(remaining, multiPayloadMax);
                control = chunkLength == remaining ? (byte)3 : (byte)2;
            }

            if (chunkLength <= 0)
                throw new InvalidOperationException("Link frame size cannot carry payload bytes.");

            int linkLength = chunkLength + (control == 0 ? 2 : 3);
            if (linkLength > MaxVarintValue)
                throw new InvalidOperationException($"Link length {linkLength} exceeds 2-byte varint range.");

            int encodedVarintBytes = linkLength <= 127 ? 1 : 2;
            int frameLength = 1 + encodedVarintBytes + linkLength;
            var frame = new byte[frameLength];
            int write = 0;
            frame[write++] = StartByte;

            if (encodedVarintBytes == 1)
            {
                frame[write++] = (byte)linkLength;
            }
            else
            {
                frame[write++] = (byte)((linkLength & 0x7F) | 0x80);
                frame[write++] = (byte)((linkLength >> 7) & 0x7F);
            }

            frame[write++] = control;
            frame[write++] = 0x00;
            if (control != 0)
                frame[write++] = (byte)chunkIndex;

            Buffer.BlockCopy(tlvPacket, offset, frame, write, chunkLength);
            frames.Add(frame);

            offset += chunkLength;
            chunkIndex = unchecked(chunkIndex + 1);
        }

        return frames;
    }

    /// <summary>Split encoded bytes into MTU-sized write chunks (GATT characteristic writes).</summary>
    public static IReadOnlyList<byte[]> FragmentForMtu(byte[] data, int mtu)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (mtu <= 0) throw new ArgumentOutOfRangeException(nameof(mtu));
        if (data.Length == 0) return Array.Empty<byte[]>();

        var chunks = new List<byte[]>((data.Length + mtu - 1) / mtu);
        for (int offset = 0; offset < data.Length; offset += mtu)
        {
            int len = Math.Min(mtu, data.Length - offset);
            var chunk = new byte[len];
            Buffer.BlockCopy(data, offset, chunk, 0, len);
            chunks.Add(chunk);
        }
        return chunks;
    }

    public bool TryDecode(List<byte> buffer, out PodFrame frame)
    {
        if (buffer == null) throw new ArgumentNullException(nameof(buffer));
        frame = default;

        lock (_sync)
        {
            while (true)
            {
                if (buffer.Count == 0) return false;

                // Resynchronise on the next 0xAA start byte.
                int start = buffer.IndexOf(StartByte);
                if (start < 0)
                {
                    buffer.Clear();
                    return false;
                }
                if (start > 0) buffer.RemoveRange(0, start);
                if (buffer.Count < 2) return false;

                int firstVarint = buffer[1];
                int varintBytes;
                int linkLength;

                if ((firstVarint & 0x80) == 0)
                {
                    varintBytes = 1;
                    linkLength = firstVarint;
                }
                else
                {
                    if (buffer.Count < 3) return false;
                    int secondVarint = buffer[2];
                    if ((secondVarint & 0x80) != 0)
                    {
                        // More than two varint bytes is not a valid link length; resync past this byte.
                        buffer.RemoveAt(0);
                        continue;
                    }
                    varintBytes = 2;
                    linkLength = (firstVarint & 0x7F) | ((secondVarint & 0x7F) << 7);
                    if (linkLength <= 127)
                    {
                        // Non-canonical two-byte varint; reject and resync.
                        buffer.RemoveAt(0);
                        continue;
                    }
                }

                if (linkLength < 2 || linkLength > MaxSupportedFrameSize)
                {
                    Log.D("OPOLINK", $"Discarding illegal link frame length={linkLength}");
                    buffer.RemoveAt(0);
                    continue;
                }

                int frameLength = 1 + varintBytes + linkLength;
                if (buffer.Count < frameLength) return false;

                int controlIndex = 1 + varintBytes;
                byte control = (byte)(buffer[controlIndex] & 0x03);
                int chunkStart;
                int chunkLength;

                if (control == 0)
                {
                    chunkStart = controlIndex + 2;
                    chunkLength = linkLength - 2;
                }
                else
                {
                    if (linkLength < 3)
                    {
                        Log.D("OPOLINK", $"Discarding multi-frame with truncated header control={control}");
                        buffer.RemoveAt(0);
                        continue;
                    }
                    chunkStart = controlIndex + 3;
                    chunkLength = linkLength - 3;
                }

                var chunk = new byte[chunkLength];
                if (chunkLength > 0) buffer.CopyTo(chunkStart, chunk, 0, chunkLength);
                buffer.RemoveRange(0, frameLength);

                if (control == 0)
                {
                    // A complete single frame ends any stale partial multi-frame assembly.
                    _assembly.Clear();
                    _assembling = false;
                    if (TryParseTlv(chunk, out frame)) return true;
                    continue;
                }

                if (control == 1 && _assembling && _assembly.Count > 0)
                {
                    // A new first-frame marker abandons an incomplete previous assembly.
                    _assembly.Clear();
                }

                if (_assembly.Count + chunkLength > MaxAssembledPacketSize)
                {
                    Log.D("OPOLINK", $"Discarding oversized multi-frame packet ({_assembly.Count + chunkLength} bytes)");
                    _assembly.Clear();
                    _assembling = false;
                    continue;
                }

                _assembly.AddRange(chunk);
                _assembling = true;

                if (control == 3)
                {
                    var complete = _assembly.ToArray();
                    _assembly.Clear();
                    _assembling = false;
                    if (TryParseTlv(complete, out frame)) return true;
                }
            }
        }
    }

    private static bool TryParseTlv(byte[] packet, out PodFrame frame)
    {
        frame = default;
        if (packet.Length < TlvHeaderSize)
        {
            Log.D("OPOLINK", $"Discarding short TLV packet ({packet.Length} bytes)");
            return false;
        }

        ushort cmd = (ushort)(packet[0] | (packet[1] << 8));
        byte seq = packet[2];
        int payLen = packet[3] | (packet[4] << 8);
        int available = packet.Length - TlvHeaderSize;
        if (payLen > available)
        {
            Log.D("OPOLINK", $"Discarding TLV packet cmd=0x{cmd:X4}: payLen={payLen} > available={available}");
            return false;
        }

        var payload = new byte[payLen];
        if (payLen > 0) Buffer.BlockCopy(packet, TlvHeaderSize, payload, 0, payLen);
        frame = new PodFrame(cmd, payload, seq);
        return true;
    }
}
