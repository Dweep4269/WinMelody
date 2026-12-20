using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using BudsTrayApp.Core.Models;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Services;
using BudsTrayApp.Core.Transport;

namespace CatalogCheck;

internal static partial class Program
{
    /// <summary>
    /// Offline ticket 07 stage 2 vectors for the shared OPOv1 link layer/mirror codec and the
    /// transaction dispatcher. Every frame and payload below is constructed here from the
    /// documented layouts (0xAA + 1-2 byte varint + control/FSN + reserved [+ chunk index] + TLV
    /// header cmd u16 LE/seq u8/payLen u16 LE); no captures, decompiled bytes or logs are used.
    /// </summary>
    private static void CheckProtocolVectors()
    {
        CheckLinkIdentifiers();
        CheckLinkEncodingVectors();
        CheckLinkMultiFrameVectors();
        CheckLinkStreamAndTransparencyVectors();
        CheckLinkMalformedVectors();
        CheckTransactionSerializationVectors();
        CheckTransactionMatchingVectors();
        CheckTransactionRetryTimeoutVectors();
        CheckTransactionLifecycleVectors();
        CheckTransactionExceptionIsolationVectors();
        CheckTransportFactoryOverrideVector();
    }

    // ---------- Synthetic wire builders (authored from the documented layouts) ----------

    private static byte[] TestTlv(ushort cmd, byte seq, byte[] payload)
    {
        payload ??= Array.Empty<byte>();
        var tlv = new byte[5 + payload.Length];
        tlv[0] = (byte)(cmd & 0xFF);
        tlv[1] = (byte)((cmd >> 8) & 0xFF);
        tlv[2] = seq;
        tlv[3] = (byte)(payload.Length & 0xFF);
        tlv[4] = (byte)((payload.Length >> 8) & 0xFF);
        if (payload.Length > 0) Buffer.BlockCopy(payload, 0, tlv, 5, payload.Length);
        return tlv;
    }

    private static List<byte> AppendTestVarint(List<byte> bytes, int value)
    {
        do
        {
            int chunk = value & 0x7F;
            value >>= 7;
            bytes.Add((byte)(value != 0 ? chunk | 0x80 : chunk));
        } while (value != 0);
        return bytes;
    }

    private static byte[] TestLinkFrame(byte control, int chunkIndex, byte[] chunk)
    {
        int linkLength = chunk.Length + (control == 0 ? 2 : 3);
        var frame = new List<byte> { 0xAA };
        AppendTestVarint(frame, linkLength);
        frame.Add(control);
        frame.Add(0x00);
        if (control != 0) frame.Add((byte)chunkIndex);
        frame.AddRange(chunk);
        return frame.ToArray();
    }

    private static byte[] TestSingleFrame(ushort cmd, byte seq, byte[] payload) =>
        TestLinkFrame(0, 0, TestTlv(cmd, seq, payload));

    private static byte[] TestBytes(int count, byte start = 0)
    {
        var data = new byte[count];
        for (int i = 0; i < count; i++) data[i] = unchecked((byte)(start + i));
        return data;
    }

    private static string TestHex(byte[] bytes) => Convert.ToHexString(bytes);

    private static byte TestControl(byte[] frame)
    {
        int controlIndex = (frame[1] & 0x80) != 0 ? 1 + 2 : 1 + 1;
        return frame[controlIndex];
    }

    private static List<PodFrame> DecodeAll(OpoLinkCodec codec, List<byte> buffer)
    {
        var frames = new List<PodFrame>();
        while (codec.TryDecode(buffer, out var frame)) frames.Add(frame);
        return frames;
    }

    private static bool WaitUntil(Func<bool> condition, int timeoutMs = 2500)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds >= timeoutMs) return false;
            Thread.Sleep(10);
        }
        return true;
    }

    private static void CheckThrows<TException>(Action action, string label) where TException : Exception
    {
        bool threw = false;
        try { action(); }
        catch (TException) { threw = true; }
        catch { threw = false; }
        Check(threw, label);
    }

    // ---------- Identifiers ----------

    private static void CheckLinkIdentifiers()
    {
        Eq(OpoLinkIdentifiers.RfcommServiceUuidText, "00001107-D102-11E1-9B23-00025B00A5A5", "RFCOMM service UUID value");
        Eq(OpoLinkIdentifiers.RfcommServiceUuid, Guid.Parse("00001107-D102-11E1-9B23-00025B00A5A5"), "RFCOMM service UUID parsed");
        Eq(OppoProtocol.OppoSppUuid, OpoLinkIdentifiers.RfcommServiceUuid, "OppoProtocol SPP UUID uses RFCOMM identifier");
        Eq(string.Join(",", OpoLinkIdentifiers.RfcommServiceUuidCandidates.Select(u => u.ToString("D").ToUpperInvariant())),
            "00001107-D102-11E1-9B23-00025B00A5A5,0000079A-D102-11E1-9B23-00025B00A5A5",
            "RFCOMM SPP candidate UUID order (official 00001107 then previous 0000079A)");

        Eq(OpoLinkIdentifiers.DefaultGattServiceUuidText, "0000079A-D102-11E1-9B23-00025B00A5A5", "default GATT service UUID");
        Eq(OpoLinkIdentifiers.GattWriteCharacteristicUuidText, "0100079A-D102-11E1-9B23-00025B00A5A5", "GATT write characteristic UUID");
        Eq(OpoLinkIdentifiers.GattNotifyCharacteristicUuidText, "0200079A-D102-11E1-9B23-00025B00A5A5", "GATT notify characteristic UUID");
        Eq(OpoLinkIdentifiers.GattWriteCharacteristicUuid, Guid.Parse("0100079A-D102-11E1-9B23-00025B00A5A5"), "GATT write UUID parsed");
        Eq(OpoLinkIdentifiers.GattNotifyCharacteristicUuid, Guid.Parse("0200079A-D102-11E1-9B23-00025B00A5A5"), "GATT notify UUID parsed");

        var buds3 = DeviceCapabilities.DetectById("063C14", "OnePlus Buds 3");
        Check(buds3 != null, "GATT identifier vector resolves 063C14");
        Eq(buds3?.SppServiceUuid, "0000079A-D102-11E1-9B23-00025B00A5A5", "063C14 catalog GATT service UUID");
        Eq(OpoLinkIdentifiers.ResolveGattServiceUuid("OnePlus Buds 3"), Guid.Parse("0000079A-D102-11E1-9B23-00025B00A5A5"),
            "catalog-resolved GATT service UUID for 063C14 model name");
        Eq(OpoLinkIdentifiers.ResolveGattServiceUuid("Unrecognized Synthetic Model"), OpoLinkIdentifiers.DefaultGattServiceUuid,
            "GATT service UUID default fallback");
        var explicitUuid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        Eq(OpoLinkIdentifiers.ResolveGattServiceUuid("OnePlus Buds 3", explicitUuid.ToString()),
            explicitUuid, "explicit catalog UUID wins");

        string repoRoot = FindRepoRoot();
        string gattPath = Path.Combine(repoRoot, "Core", "Transport", "Windows", "WindowsGattTransport.cs");
        string rfcommPath = Path.Combine(repoRoot, "Core", "Transport", "Windows", "WindowsRfcommStreamTransport.cs");
        string sppPath = Path.Combine(repoRoot, "Core", "Transport", "Windows", "SppTransport.cs");
        string gattSource = File.ReadAllText(gattPath);
        string rfcommSource = File.ReadAllText(rfcommPath);
        string sppSource = File.ReadAllText(sppPath);

        Check(gattSource.Contains("GattWriteOption.WriteWithoutResponse", StringComparison.Ordinal),
            "GATT transport uses write-without-response");
        Check(gattSource.Contains("OpoLinkIdentifiers.GattWriteCharacteristicUuid", StringComparison.Ordinal),
            "GATT transport uses corrected write characteristic");
        Check(gattSource.Contains("OpoLinkIdentifiers.GattNotifyCharacteristicUuid", StringComparison.Ordinal),
            "GATT transport uses corrected notify characteristic");
        Check(!gattSource.Contains("0000079B", StringComparison.Ordinal)
              && !gattSource.Contains("0000079C", StringComparison.Ordinal),
            "GATT transport has no legacy 0000079B/0000079C UUIDs");
        Check(gattSource.Contains("OpoLinkCodec", StringComparison.Ordinal),
            "GATT transport shares OPOv1 link codec");
        Check(rfcommSource.Contains("OpoLinkIdentifiers.RfcommServiceUuidCandidates", StringComparison.Ordinal)
              && sppSource.Contains("OpoLinkIdentifiers.RfcommServiceUuidCandidates", StringComparison.Ordinal),
            "SPP transports use ordered RFCOMM service UUID candidates");
        Check(rfcommSource.Contains("OpoLinkCodec", StringComparison.Ordinal)
              && sppSource.Contains("OpoLinkCodec", StringComparison.Ordinal),
            "SPP transports share OPOv1 link codec");
        Check(!rfcommSource.Contains("0000079A", StringComparison.Ordinal)
              && !sppSource.Contains("0000079A", StringComparison.Ordinal)
              && OpoLinkIdentifiers.MatchesRfcommServiceName("00001107-D102-11E1-9B23-00025B00A5A5")
              && OpoLinkIdentifiers.MatchesRfcommServiceName("0000079A-D102-11E1-9B23-00025B00A5A5")
              && OpoLinkIdentifiers.MatchesRfcommServiceName("000079A"),
            "SPP transports keep candidate UUIDs central and discovery accepts both");
        Check(!File.Exists(Path.Combine(repoRoot, "Core", "Protocol", "SppFrameCodec.cs")),
            "SppFrameCodec retired");
        Check(!File.Exists(Path.Combine(repoRoot, "Core", "Protocol", "GattFrameCodec.cs")),
            "GattFrameCodec retired");
    }

    // ---------- Link encoding / TLV vectors ----------

    private static void CheckLinkEncodingVectors()
    {
        var codec = new OpoLinkCodec(OpoLinkCodec.SppDefaultFrameSize);
        codec.ResetSequence(0x07);
        var empty = codec.Encode(0x0103, Array.Empty<byte>());
        Eq(TestHex(empty), "AA0700000301070000", "single frame empty payload layout (cmd LE, seq, payLen LE)");

        codec.ResetSequence(0x2A);
        var payload = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x05 };
        var encoded = codec.Encode(0x0404, payload);
        Eq(TestHex(encoded), "AA0C000004042A0500DEADBEEF05", "single frame payload layout");

        // Decode a fully manually constructed frame to prove endianness and field positions.
        var decoded = DecodeAll(codec, new List<byte>(TestSingleFrame(0x0404, 0x2A, payload)));
        Eq(decoded.Count, 1, "manual single frame decode count");
        if (decoded.Count == 1)
        {
            Eq(decoded[0].Cmd, (ushort)0x0404, "TLV cmd little-endian decode");
            Eq(decoded[0].Seq, (byte)0x2A, "TLV seq decode");
            Eq(TestHex(decoded[0].Payload), "DEADBEEF05", "TLV payload decode");
            Check(!decoded[0].IsResponse, "request frame response bit clear");
            Eq(decoded[0].BaseCmd, (ushort)0x0404, "request frame base cmd");
        }

        // Response bit 0x8000.
        var responseFrame = TestSingleFrame(0x8106, 0x33, new byte[] { 0x00, 0x55 });
        var responseDecoded = DecodeAll(codec, new List<byte>(responseFrame));
        Eq(responseDecoded.Count, 1, "response frame decode count");
        if (responseDecoded.Count == 1)
        {
            Eq(responseDecoded[0].Cmd, (ushort)0x8106, "response cmd bit preserved");
            Check(responseDecoded[0].IsResponse, "response bit detected");
            Eq(responseDecoded[0].BaseCmd, (ushort)0x0106, "response base cmd strips 0x8000");
            Eq(responseDecoded[0].TransactionKey, (0x33 << 16) | 0x0106, "transaction key (seq<<16)|(cmd&0x7FFF)");
        }

        var responseEncoded = codec.Encode(0x8106, new byte[] { 0x00, 0x55 }, 0x33);
        Eq(TestHex(responseEncoded), TestHex(responseFrame), "codec encodes response bit and seq explicitly");

        // 1-byte vs 2-byte varint thresholds (L counts bytes after varint).
        var payload120 = TestBytes(120, 1);
        var frame120 = codec.Encode(0x0106, payload120, 0x01);
        Eq(frame120[0], (byte)0xAA, "varint 120 frame starts 0xAA");
        Eq(frame120[1], (byte)127, "varint 120 uses 1-byte length 127");
        Eq(frame120.Length, 1 + 1 + 127, "varint 120 frame length");

        var payload121 = TestBytes(121, 1);
        var frame121 = codec.Encode(0x0106, payload121, 0x02);
        Eq(frame121[0], (byte)0xAA, "varint 121 frame starts 0xAA");
        Eq(frame121[1], (byte)0x80, "varint 121 low 7 bits with continuation");
        Eq(frame121[2], (byte)0x01, "varint 121 high 7 bits");
        Eq(frame121.Length, 1 + 2 + 128, "varint 121 frame length");
        var decoded121 = DecodeAll(codec, new List<byte>(frame121));
        Check(decoded121.Count == 1 && decoded121[0].Payload.SequenceEqual(payload121), "varint 121 round-trip");

        foreach (int size in new[] { 125, 127, 200, 650 })
        {
            var data = TestBytes(size, (byte)(size & 0x7F));
            var frame = codec.Encode(0x0122, data, (byte)(size & 0xFF));
            var roundTrip = DecodeAll(codec, new List<byte>(frame));
            Check(roundTrip.Count == 1 && roundTrip[0].Payload.SequenceEqual(data),
                $"payload size {size} round-trip");
        }

        // Auto sequence increments and wraps 0xFF -> 0x00.
        var seqCodec = new OpoLinkCodec(OpoLinkCodec.SppDefaultFrameSize);
        seqCodec.ResetSequence(0xFE);
        var seqFrames = new List<PodFrame>();
        for (int i = 0; i < 3; i++)
            seqFrames.AddRange(DecodeAll(seqCodec, new List<byte>(seqCodec.Encode(0x0103, Array.Empty<byte>()))));
        Eq(string.Join(",", seqFrames.Select(f => f.Seq)), "254,255,0", "sequence auto increment wraps 0-255");

        // SPP and GATT share the same link layer for small packets.
        var spp = new OpoLinkCodec(OpoLinkCodec.SppDefaultFrameSize);
        var gatt = new OpoLinkCodec(OpoLinkCodec.GattDefaultFrameSize);
        Eq(spp.MaxFrameSize, 660, "SPP default frame size constant");
        Eq(gatt.MaxFrameSize, 500, "GATT default frame size constant");
        var sppBytes = spp.Encode(0x0100, Array.Empty<byte>(), 0x11);
        var gattBytes = gatt.Encode(0x0100, Array.Empty<byte>(), 0x11);
        Eq(TestHex(sppBytes), TestHex(gattBytes), "SPP and GATT encode identical small frame");
        Eq(TestHex(sppBytes), "AA0700000001110000", "shared link frame bytes");
        Check(DecodeAll(gatt, new List<byte>(sppBytes)).Count == 1, "GATT codec decodes SPP frame");
        Check(DecodeAll(spp, new List<byte>(gattBytes)).Count == 1, "SPP codec decodes GATT frame");

        CheckThrows<ArgumentException>(() => codec.Encode(0x0100, new byte[65536], 0), "payload over TLV limit rejected");
        CheckThrows<ArgumentOutOfRangeException>(() => new OpoLinkCodec(8), "frame size below minimum rejected");
        CheckThrows<ArgumentOutOfRangeException>(() => new OpoLinkCodec(OpoLinkCodec.MaxSupportedFrameSize + 1),
            "frame size above maximum rejected");
    }

    // ---------- Multi-frame split / reassembly ----------

    private static void CheckLinkMultiFrameVectors()
    {
        var small = new OpoLinkCodec(20);
        var payload = TestBytes(40, 0x10);
        var frames = small.EncodeFrames(0x0404, payload, 0x05);
        var expectedTlv = TestTlv(0x0404, 0x05, payload);
        Eq(frames.Count, 3, "maxFrame=20 payload 40 splits into 3 frames");
        Eq(frames[0].Length, 20, "multi-frame first frame length == MTU");
        Eq(frames[1].Length, 20, "multi-frame middle frame length == MTU");
        Eq(frames[2].Length, 20, "multi-frame last frame length == MTU");
        Eq(frames[0][0], (byte)0xAA, "multi-frame starts 0xAA");
        Eq(frames[0][2], (byte)0x01, "first multi frame control=1");
        Eq(frames[1][2], (byte)0x02, "middle multi frame control=2");
        Eq(frames[2][2], (byte)0x03, "last multi frame control=3");
        Eq(frames[0][3], (byte)0x00, "multi frame reserved byte 0");
        Eq(frames[0][4], (byte)0x00, "first chunk index 0");
        Eq(frames[1][4], (byte)0x01, "middle chunk index 1");
        Eq(frames[2][4], (byte)0x02, "last chunk index 2");

        var reassembled = new List<byte>();
        for (int i = 0; i < frames.Count; i++)
        {
            reassembled.AddRange(frames[i]);
            var partial = DecodeAll(small, reassembled);
            if (i < frames.Count - 1)
                Eq(partial.Count, 0, $"multi frame {i} does not emit before last frame");
            else
            {
                Eq(partial.Count, 1, "last multi frame control=3 completes packet");
                if (partial.Count == 1)
                {
                    Eq(partial[0].Cmd, (ushort)0x0404, "reassembled cmd");
                    Eq(partial[0].Seq, (byte)0x05, "reassembled seq");
                    Check(partial[0].Payload.SequenceEqual(payload), "reassembled payload bytes");
                }
            }
        }
        Eq(small.Encode(0x0404, payload, 0x05).Length, frames.Sum(f => f.Length), "multi-frame bytes concatenate");

        // Explicit control/FSN synthetic frames: 1,2,2,3 sequence with small chunks.
        var syntheticChunks = new[]
        {
            TestTlv(0x8112, 0x77, TestBytes(30, 1)).Take(8).ToArray(),
            TestTlv(0x8112, 0x77, TestBytes(30, 1)).Skip(8).Take(8).ToArray(),
            TestTlv(0x8112, 0x77, TestBytes(30, 1)).Skip(16).Take(8).ToArray(),
            TestTlv(0x8112, 0x77, TestBytes(30, 1)).Skip(24).ToArray(),
        };
        var syntheticStream = new List<byte>();
        for (int i = 0; i < syntheticChunks.Length; i++)
        {
            byte control = i == 0 ? (byte)1 : i == syntheticChunks.Length - 1 ? (byte)3 : (byte)2;
            syntheticStream.AddRange(TestLinkFrame(control, i, syntheticChunks[i]));
        }
        var syntheticDecoded = DecodeAll(small, syntheticStream);
        Eq(syntheticDecoded.Count, 1, "synthetic 1/2/2/3 multi frames decode once");
        if (syntheticDecoded.Count == 1)
        {
            Eq(syntheticDecoded[0].Cmd, (ushort)0x8112, "synthetic multi cmd response bit");
            Check(syntheticDecoded[0].IsResponse, "synthetic multi response flag");
            Check(syntheticDecoded[0].Payload.SequenceEqual(TestBytes(30, 1)), "synthetic multi payload");
        }

        // Larger than 660-byte MTU: 2-byte varint chunks and control/FSN sequence.
        var largeCodec = new OpoLinkCodec(OpoLinkCodec.SppDefaultFrameSize);
        var largePayload = TestBytes(1300, 3);
        var largeFrames = largeCodec.EncodeFrames(0x8122, largePayload, 0x42);
        Check(largeFrames.Count >= 2, "payload 1300 splits across multiple frames");
        Check(largeFrames.All(f => f.Length <= OpoLinkCodec.SppDefaultFrameSize), "large multi frames fit 660-byte MTU");
        Eq(TestControl(largeFrames[0]), (byte)0x01, "large multi starts control 1");
        Eq(TestControl(largeFrames[^1]), (byte)0x03, "large multi ends control 3");
        Eq(largeFrames[0][1] & 0x80, (byte)0x80, "large multi uses 2-byte varint");
        var largeDecoded = DecodeAll(largeCodec, new List<byte>(largeFrames.SelectMany(f => f).ToArray()));
        Check(largeDecoded.Count == 1 && largeDecoded[0].Payload.SequenceEqual(largePayload), "large multi reassembly");
        Check(largeDecoded.Count == 1 && largeDecoded[0].Cmd == 0x8122 && largeDecoded[0].Seq == 0x42,
            "large multi header fields preserved");

        // GATT-sized 500-byte frames split with middle control and mixed varint boundary.
        var gattCodec = new OpoLinkCodec(OpoLinkCodec.GattDefaultFrameSize);
        var gattPayload = TestBytes(1000, 9);
        var gattFrames = gattCodec.EncodeFrames(0x0418, gattPayload, 0x7E);
        Eq(gattFrames.Count, 3, "GATT MTU payload 1000 splits into 3 frames");
        Check(gattFrames.All(f => f.Length <= 500), "GATT multi frames fit 500-byte MTU");
        Eq(TestControl(gattFrames[0]), (byte)0x01, "GATT multi first control");
        Eq(TestControl(gattFrames[1]), (byte)0x02, "GATT multi middle control");
        Eq(TestControl(gattFrames[2]), (byte)0x03, "GATT multi last control");
        var gattDecoded = DecodeAll(new OpoLinkCodec(660), new List<byte>(gattFrames.SelectMany(f => f).ToArray()));
        Check(gattDecoded.Count == 1 && gattDecoded[0].Payload.SequenceEqual(gattPayload),
            "receiver reassembles GATT-fragmented frames");

        // MTU fragmentation helper used for characteristic writes.
        var raw = TestBytes(53, 0);
        var chunks = OpoLinkCodec.FragmentForMtu(raw, 20);
        Eq(chunks.Count, 3, "FragmentForMtu 53/20 chunk count");
        Check(chunks.All(c => c.Length <= 20), "FragmentForMtu respects MTU");
        Check(chunks.SelectMany(c => c).SequenceEqual(raw), "FragmentForMtu preserves bytes");
    }

    // ---------- Stream feeds, coalescing, data transparency ----------

    private static void CheckLinkStreamAndTransparencyVectors()
    {
        var codec = new OpoLinkCodec(40);

        // Payload containing the SOF byte and binary boundary values is length-delimited, not escaped.
        var transparent = new byte[200];
        for (int i = 0; i < transparent.Length; i++)
            transparent[i] = (byte)(i % 11 == 0 ? 0xAA : i % 7 == 0 ? 0x00 : i % 5 == 0 ? 0x80 : (byte)i);
        transparent[0] = 0xAA;
        var encoded = codec.Encode(0x8122, transparent, 0x66);
        var decoded = DecodeAll(codec, new List<byte>(encoded));
        Eq(decoded.Count, 1, "payload containing 0xAA decodes as one packet");
        Check(decoded.Count == 1 && decoded[0].Payload.SequenceEqual(transparent),
            "0xAA/0x00/0x80 payload bytes preserved (data transparency)");

        // Feed byte-by-byte through a multi-frame payload.
        var buffer = new List<byte>();
        var produced = new List<PodFrame>();
        foreach (byte b in encoded)
        {
            buffer.Add(b);
            while (codec.TryDecode(buffer, out var frame)) produced.Add(frame);
        }
        Eq(produced.Count, 1, "byte-fragmented stream feed decodes one frame");
        Check(produced.Count == 1 && produced[0].Payload.SequenceEqual(transparent), "byte-fragmented payload exact");
        Eq(buffer.Count, 0, "byte-fragmented feed leaves no residual bytes");

        // Coalesced frames in one buffer.
        var first = codec.Encode(0x0106, new byte[] { 0x01, 0x02 }, 0x10);
        var second = codec.Encode(0x812B, new byte[] { 0x00, 0x01 }, 0x11);
        var coalesced = new List<byte>(first.Concat(second).ToArray());
        var both = DecodeAll(codec, coalesced);
        Eq(both.Count, 2, "coalesced stream decodes two frames");
        Check(both.Count == 2 && both[0].Cmd == 0x0106 && both[1].Cmd == 0x812B, "coalesced frame order/cmd");
        Check(both.Count == 2 && both[0].Seq == 0x10 && both[1].Seq == 0x11, "coalesced frame seq");

        // Irregular chunk sizes across frame boundaries.
        var bigCodec = new OpoLinkCodec(30);
        var stream = bigCodec.Encode(0x0404, TestBytes(45, 0x20), 0x21)
            .Concat(bigCodec.Encode(0x0406, new byte[] { 0x00 }, 0x22))
            .ToArray();
        foreach (int chunkSize in new[] { 1, 2, 3, 5, 7 })
        {
            var feed = new List<byte>();
            var frames = new List<PodFrame>();
            for (int offset = 0; offset < stream.Length; offset += chunkSize)
            {
                int len = Math.Min(chunkSize, stream.Length - offset);
                feed.AddRange(stream.Skip(offset).Take(len));
                while (bigCodec.TryDecode(feed, out var frame)) frames.Add(frame);
            }
            Eq(frames.Count, 2, $"chunk size {chunkSize} decodes two frames");
            Check(frames.Count == 2 && frames[0].Payload.SequenceEqual(TestBytes(45, 0x20))
                  && frames[1].Cmd == 0x0406, $"chunk size {chunkSize} payload/cmd");
        }

        // FragmentForMtu chunks concatenated through the decoder.
        var mtuCodec = new OpoLinkCodec(25);
        var mtuEncoded = mtuCodec.Encode(0x0404, TestBytes(60, 0x30), 0x31);
        var mtuChunks = OpoLinkCodec.FragmentForMtu(mtuEncoded, 7);
        var mtuFeed = new List<byte>();
        var mtuFrames = new List<PodFrame>();
        foreach (var chunk in mtuChunks)
        {
            mtuFeed.AddRange(chunk);
            while (mtuCodec.TryDecode(mtuFeed, out var frame)) mtuFrames.Add(frame);
        }
        Check(mtuFrames.Count == 1 && mtuFrames[0].Payload.SequenceEqual(TestBytes(60, 0x30)),
            "MTU write chunks stream-reassemble into one frame");

        // Reset clears a partial multi-frame assembly.
        var resetCodec = new OpoLinkCodec(20);
        var resetFrames = resetCodec.EncodeFrames(0x0404, TestBytes(40, 1), 0x01);
        var resetBuffer = new List<byte>(resetFrames[0]);
        Eq(DecodeAll(resetCodec, resetBuffer).Count, 0, "partial multi before reset");
        resetCodec.Reset();
        resetBuffer.Clear();
        resetBuffer.AddRange(resetCodec.Encode(0x0106, Array.Empty<byte>(), 0x02));
        Eq(DecodeAll(resetCodec, resetBuffer).Count, 1, "single frame after reset not corrupt by stale partial");
    }

    // ---------- Malformed / oversized rejection and resynchronisation ----------

    private static void CheckLinkMalformedVectors()
    {
        var codec = new OpoLinkCodec(660);
        var valid = TestSingleFrame(0x8106, 0x55, new byte[] { 0x00, 0x42 });

        // Leading garbage before a valid frame.
        var garbage = new List<byte> { 0x00, 0x11, 0x22, 0x7F };
        garbage.AddRange(valid);
        var frames = DecodeAll(codec, garbage);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106 && frames[0].Seq == 0x55,
            "leading garbage resynchronises to valid frame");

        // Truncated valid frame waits for more bytes.
        var partial = new List<byte>(valid.Take(valid.Length - 1));
        Eq(DecodeAll(codec, partial).Count, 0, "truncated frame emits nothing");
        Eq(partial.Count, valid.Length - 1, "truncated frame bytes retained");
        partial.Add(valid[^1]);
        Eq(DecodeAll(codec, partial).Count, 1, "truncated frame completes when remainder arrives");

        // 3-byte varint continuation is illegal.
        var badVarint = new List<byte> { 0xAA, 0x80, 0x80, 0x01 };
        badVarint.AddRange(valid);
        frames = DecodeAll(codec, badVarint);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106, "3-byte varint rejected and resynced");

        // linkLength below minimum (control+reserved = 2).
        var tooShort = new List<byte> { 0xAA, 0x01, 0x00, 0x00 };
        tooShort.AddRange(valid);
        frames = DecodeAll(codec, tooShort);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106, "short link length rejected and resynced");

        // Non-canonical 2-byte varint for a length <= 127.
        var nonCanonical = new List<byte> { 0xAA, 0x87, 0x00, 0x00, 0x00 };
        nonCanonical.AddRange(valid);
        frames = DecodeAll(codec, nonCanonical);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106, "non-canonical varint rejected and resynced");

        // Oversized link length (> MaxSupportedFrameSize = 12388) is rejected and skipped.
        var oversized = new List<byte> { 0xAA };
        AppendTestVarint(oversized, ObjectTooLargeLength());
        oversized.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });
        oversized.AddRange(valid);
        frames = DecodeAll(codec, oversized);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106, "oversized link length rejected and resynced");

        // TLV payLen larger than available bytes inside an otherwise valid link frame.
        var badTlv = new byte[] { 0x03, 0x04, 0x01, 0xFF, 0x00, 0xAA, 0xBB };
        var badTlvFrame = TestLinkFrame(0, 0, badTlv);
        var badTlvStream = new List<byte>(badTlvFrame.Concat(valid));
        frames = DecodeAll(codec, badTlvStream);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106, "TLV payLen larger than available rejected");

        // Short TLV (<5 bytes) is rejected.
        var shortTlv = TestLinkFrame(0, 0, new byte[] { 0x01, 0x02, 0x03 });
        var shortTlvStream = new List<byte>(shortTlv.Concat(valid));
        frames = DecodeAll(codec, shortTlvStream);
        Check(frames.Count == 1 && frames[0].Cmd == 0x8106, "short TLV rejected");

        // Multi-frame truncated by a new first-frame marker restarts cleanly.
        var multiCodec = new OpoLinkCodec(20);
        var multiFrames = multiCodec.EncodeFrames(0x0404, TestBytes(40, 1), 0x01);
        var restartStream = new List<byte>(multiFrames[0]);
        var fresh = multiCodec.EncodeFrames(0x0406, TestBytes(40, 2), 0x02);
        restartStream.AddRange(fresh[0]);
        restartStream.AddRange(fresh[1]);
        restartStream.AddRange(fresh[2]);
        frames = DecodeAll(multiCodec, restartStream);
        Check(frames.Count == 1 && frames[0].Cmd == 0x0406 && frames[0].Seq == 0x02
              && frames[0].Payload.SequenceEqual(TestBytes(40, 2)),
            "new first-frame marker restarts stale multi-frame assembly");
    }

    private static int ObjectTooLargeLength() => OpoLinkCodec.MaxSupportedFrameSize + 612;

    // ---------- Transaction layer ----------

    private static (ScriptedPodTransport fake, PacketDispatcher dispatcher) NewConnectedDispatcher()
    {
        var fake = new ScriptedPodTransport();
        var dispatcher = new PacketDispatcher(fake);
        bool connected = dispatcher.Connect();
        Check(connected, "transaction test dispatcher connects to fake transport");
        return (fake, dispatcher);
    }

    private static void CheckTransactionSerializationVectors()
    {
        var (fake, dispatcher) = NewConnectedDispatcher();
        using (dispatcher)
        {
            int resultA = -1, resultB = -1;
            PodFrame? frameA = null;
            var payloadA = new byte[] { 0x01, 0x01, 0x80 };
            var payloadB = new byte[] { 0x02 };

            dispatcher.SendTracked(0x0404, payloadA, (status, frame) =>
            {
                resultA = (int)status;
                frameA = frame;
            }, retries: 0, timeoutMs: 3000);
            dispatcher.SendTracked(0x0406, payloadB, (status, frame) => resultB = (int)status,
                retries: 0, timeoutMs: 3000);

            Eq(fake.SentCount, 1, "FIFO only first request sent while in flight");
            var sent = fake.SentSnapshot();
            if (sent.Length >= 1)
            {
                Eq(sent[0].Cmd, (ushort)0x0404, "FIFO first cmd");
                Eq(sent[0].Seq, (byte)0, "first transaction sequence starts at 0");
                Check(sent[0].Payload.SequenceEqual(payloadA), "FIFO first payload");
            }

            fake.InjectResponse(0x0404, 0x00, 0x00);
            Eq(resultA, (int)CmdStatus.Success, "first tracked response succeeds");
            Check(frameA is { Cmd: 0x8404, Seq: 0 }, "first callback receives response frame");
            Eq(fake.SentCount, 2, "FIFO second request sent after first completes");
            sent = fake.SentSnapshot();
            if (sent.Length >= 2)
            {
                Eq(sent[1].Cmd, (ushort)0x0406, "FIFO second cmd");
                Eq(sent[1].Seq, (byte)1, "second transaction sequence increments");
                Check(sent[1].Payload.SequenceEqual(payloadB), "FIFO second payload");
            }

            fake.InjectResponse(0x0406, 0x01, 0x00);
            Eq(resultB, (int)CmdStatus.Success, "second tracked response succeeds");

            // Non-zero status is surfaced to the callback unchanged.
            int statusValue = -1;
            dispatcher.SendTracked(0x0403, new byte[] { 0x06, 0x01 }, (status, _) => statusValue = (int)status,
                retries: 0, timeoutMs: 3000);
            var third = fake.SentSnapshot().Last();
            fake.InjectResponse(0x0403, third.Seq, 0x02);
            Eq(statusValue, 2, "non-zero device status forwarded to callback");
            Check(statusValue != (int)CmdStatus.Success, "non-zero status is not success");
        }
    }

    private static void CheckTransactionMatchingVectors()
    {
        var (fake, dispatcher) = NewConnectedDispatcher();
        using (dispatcher)
        {
            int callbacks = 0;
            dispatcher.SendTracked(0x0403, new byte[] { 0x01 }, (_, _) => callbacks++, retries: 0, timeoutMs: 3000);
            var requestSeq = fake.SentSnapshot().Single().Seq;

            // Wrong sequence must not complete the request.
            fake.InjectResponse(0x0403, unchecked((byte)(requestSeq + 1)), 0x00);
            Eq(callbacks, 0, "wrong response seq does not complete request");

            // Wrong command with the request sequence must not complete.
            fake.InjectResponse(0x0404, requestSeq, 0x00);
            Eq(callbacks, 0, "wrong response cmd does not complete request");

            // Request-bit frame (not a response) must not complete.
            fake.InjectFrame(new PodFrame(0x0403, new byte[] { 0x00 }, requestSeq));
            Eq(callbacks, 0, "non-response frame does not complete request");

            // Matching sequence and command completes.
            fake.InjectResponse(0x0403, requestSeq, 0x00);
            Eq(callbacks, 1, "matching seq+cmd completes request once");

            // A duplicate response cannot complete the same request twice.
            fake.InjectResponse(0x0403, requestSeq, 0x00);
            Eq(callbacks, 1, "duplicate response ignored");

            // Transaction key uses masked command bit and sequence in bits 16-23.
            var keyFrame = new PodFrame(0x8404, new byte[] { 0x00 }, 0xAB);
            Eq(keyFrame.TransactionKey, (0xAB << 16) | 0x0404, "PodFrame transaction key formula");
        }
    }

    private static void CheckTransactionRetryTimeoutVectors()
    {
        // Exhaust retries: attempts = retries + 1, same seq, synthetic status 0x06.
        var (fake, dispatcher) = NewConnectedDispatcher();
        using (dispatcher)
        {
            int calls = 0;
            CmdStatus? statusSeen = null;
            PodFrame? synthetic = null;
            dispatcher.SendTracked(0x0403, new byte[] { 0x01 }, (status, frame) =>
            {
                calls++;
                statusSeen = status;
                synthetic = frame;
            }, retries: 2, timeoutMs: 70);

            Check(WaitUntil(() => Volatile.Read(ref calls) > 0), "retry timeout callback fired");
            Eq(calls, 1, "timeout callback fires once");
            Eq(statusSeen, CmdStatus.Timeout, "timeout callback status is Timeout enum");
            Eq((int)(statusSeen ?? CmdStatus.Success), 0x06, "timeout status numeric 0x06");
            var sent = fake.SentSnapshot();
            Eq(sent.Length, 3, "retries=2 produces 3 send attempts");
            Check(sent.All(s => s.Seq == sent[0].Seq), "retries reuse the same sequence byte");
            Check(synthetic is { Cmd: 0x8403, Seq: 0 } && synthetic.Value.Payload.SequenceEqual(new byte[] { 0x06 }),
                "timeout synthesises response cmd/seq/status 0x06");
            Check(synthetic?.IsResponse == true, "synthetic timeout response has response bit");

            // Late response after timeout is ignored.
            fake.InjectResponse(0x0403, sent[0].Seq, 0x00);
            Eq(calls, 1, "late response after timeout does not invoke callback again");
        }

        // Retry then success on the retry.
        var (retryFake, retryDispatcher) = NewConnectedDispatcher();
        using (retryDispatcher)
        {
            int attempts = 0;
            int completed = 0;
            CmdStatus? completedStatus = null;
            retryFake.OnSend = (cmd, _, seq) =>
            {
                attempts++;
                if (attempts == 2) retryFake.InjectResponse(cmd, seq, 0x00);
            };
            retryDispatcher.SendTracked(0x0406, new byte[] { 0x01 }, (status, _) =>
            {
                completed++;
                completedStatus = status;
            }, retries: 1, timeoutMs: 80);

            Check(WaitUntil(() => Volatile.Read(ref completed) > 0), "retry-then-success callback fired");
            Eq(completed, 1, "retry-then-success callback once");
            Eq(completedStatus, CmdStatus.Success, "retry-then-success status");
            Eq(attempts, 2, "retry-then-success used initial + one retry");
            var attemptsSent = retryFake.SentSnapshot();
            Eq(attemptsSent.Length, 2, "retry-then-success sent two frames");
            Check(attemptsSent.Length == 2 && attemptsSent[0].Seq == attemptsSent[1].Seq, "retry kept seq");
        }

        // Stale response cannot complete a newer request on the same connection.
        var (staleFake, staleDispatcher) = NewConnectedDispatcher();
        using (staleDispatcher)
        {
            int timeoutCalls = 0;
            int newerCalls = 0;
            CmdStatus? newerStatus = null;
            staleDispatcher.SendTracked(0x0403, new byte[] { 0x01 }, (_, _) => timeoutCalls++,
                retries: 0, timeoutMs: 60);
            Check(WaitUntil(() => Volatile.Read(ref timeoutCalls) > 0), "first request timed out for stale test");
            var firstSeq = staleFake.SentSnapshot()[0].Seq;

            staleDispatcher.SendTracked(0x0403, new byte[] { 0x02 }, (status, _) =>
            {
                newerCalls++;
                newerStatus = status;
            }, retries: 0, timeoutMs: 3000);
            var second = staleFake.SentSnapshot()[1];
            Check(second.Seq != firstSeq, "newer request got a distinct sequence");

            staleFake.InjectResponse(0x0403, firstSeq, 0x00);
            Eq(newerCalls, 0, "stale response with old seq cannot complete newer request");

            staleFake.InjectResponse(0x0403, second.Seq, 0x00);
            Eq(newerCalls, 1, "newer request completes with its own seq");
            Eq(newerStatus, CmdStatus.Success, "newer request success status");
            Eq(timeoutCalls, 1, "old timeout callback not re-invoked");
        }
    }

    private static void CheckTransactionLifecycleVectors()
    {
        var (fake, dispatcher) = NewConnectedDispatcher();
        using (dispatcher)
        {
            int disconnectedEvents = 0;
            dispatcher.Disconnected += () => disconnectedEvents++;

            int cbA = 0, cbB = 0, cbC = 0;
            CmdStatus? statusA = null, statusB = null, statusC = null;
            dispatcher.SendTracked(0x0403, new byte[] { 0x01 }, (s, _) => { cbA++; statusA = s; }, retries: 0, timeoutMs: 3000);
            dispatcher.SendTracked(0x0404, new byte[] { 0x01 }, (s, _) => { cbB++; statusB = s; }, retries: 0, timeoutMs: 3000);
            dispatcher.SendTracked(0x0406, new byte[] { 0x01 }, (s, _) => { cbC++; statusC = s; }, retries: 0, timeoutMs: 3000);

            Eq(fake.SentCount, 1, "only in-flight request sent before disconnect");
            var firstSeq = fake.SentSnapshot()[0].Seq;
            fake.InjectDisconnect();

            Eq(disconnectedEvents, 1, "dispatcher forwards disconnect event");
            Check(cbA == 1 && cbB == 1 && cbC == 1, "disconnect fails in-flight and queued requests exactly once");
            Check(statusA == CmdStatus.Failed && statusB == CmdStatus.Failed && statusC == CmdStatus.Failed,
                "disconnect pending status is Failed");
            Eq(fake.SentCount, 1, "queued requests are not sent after disconnect");

            fake.InjectDisconnect();
            Eq(cbA + cbB + cbC, 3, "duplicate disconnect does not fail pending again");
            fake.InjectResponse(0x0403, firstSeq, 0x00);
            Eq(cbA, 1, "late response after disconnect ignored");

            // Reconnect starts clean: old pending gone, sequence continues, stale old-seq response ignored.
            Check(dispatcher.Connect(), "dispatcher reconnect succeeds");
            Check(dispatcher.IsConnected, "dispatcher reports connected after reconnect");
            int newCalls = 0;
            CmdStatus? newStatus = null;
            dispatcher.SendTracked(0x0403, new byte[] { 0x02 }, (s, _) =>
            {
                newCalls++;
                newStatus = s;
            }, retries: 0, timeoutMs: 3000);
            Eq(cbA + cbB + cbC, 3, "reconnect does not resurrect old callbacks");
            Eq(fake.SentCount, 2, "reconnect sends new request immediately");
            var newRequest = fake.SentSnapshot()[1];
            Check(newRequest.Seq != firstSeq, "sequence counter continues across reconnect");
            fake.InjectResponse(0x0403, firstSeq, 0x00);
            Eq(newCalls, 0, "stale pre-reconnect response cannot complete post-reconnect request");
            fake.InjectResponse(0x0403, newRequest.Seq, 0x00);
            Eq(newCalls, 1, "post-reconnect request completes with matching seq");
            Eq(newStatus, CmdStatus.Success, "post-reconnect success status");
        }

        // Close fails pending once, does not double-fire on subsequent Close/Dispose.
        var (closeFake, closeDispatcher) = NewConnectedDispatcher();
        int closeCalls = 0;
        closeDispatcher.SendTracked(0x0403, new byte[] { 0x01 }, (_, _) => closeCalls++, retries: 0, timeoutMs: 3000);
        closeDispatcher.Close();
        Eq(closeCalls, 1, "Close fails pending once");
        closeDispatcher.Close();
        closeDispatcher.Dispose();
        Eq(closeCalls, 1, "repeated Close/Dispose do not re-fail pending");
        Check(closeFake.SentCount == 1, "close test sent only first request");
    }

    private static void CheckTransactionExceptionIsolationVectors()
    {
        var (fake, dispatcher) = NewConnectedDispatcher();
        using (dispatcher)
        {
            int goodHandlers = 0;
            Exception? escaped = null;
            dispatcher.FrameReceived += _ => throw new InvalidOperationException("synthetic frame handler failure");
            dispatcher.FrameReceived += _ => goodHandlers++;

            int firstCallback = 0;
            int secondCallback = 0;
            CmdStatus? secondStatus = null;

            dispatcher.SendTracked(0x0403, new byte[] { 0x01 }, (_, _) =>
            {
                firstCallback++;
                throw new InvalidOperationException("synthetic callback failure");
            }, retries: 0, timeoutMs: 3000);
            dispatcher.SendTracked(0x0406, new byte[] { 0x02 }, (status, _) =>
            {
                secondCallback++;
                secondStatus = status;
            }, retries: 0, timeoutMs: 3000);

            var firstSeq = fake.SentSnapshot()[0].Seq;
            try
            {
                fake.InjectResponse(0x0403, firstSeq, 0x00);
            }
            catch (Exception ex)
            {
                escaped = ex;
            }

            Check(escaped == null, "throwing frame/callback handlers do not escape transport loop");
            Eq(firstCallback, 1, "throwing callback isolated and counted once");
            Eq(fake.SentCount, 2, "queued request still sent after callback exception");
            Eq(goodHandlers, 1, "second FrameReceived handler still invoked after first throws");

            var secondSeq = fake.SentSnapshot()[1].Seq;
            try
            {
                fake.InjectResponse(0x0406, secondSeq, 0x00);
            }
            catch (Exception ex)
            {
                escaped ??= ex;
            }
            Check(escaped == null, "exception isolation holds on second response");
            Eq(secondCallback, 1, "second pending request completes after handler exceptions");
            Eq(secondStatus, CmdStatus.Success, "second pending success status");
            Eq(goodHandlers, 2, "good frame handler receives both responses");
        }
    }

    private static void CheckTransportFactoryOverrideVector()
    {
        var fake = new ScriptedPodTransport();
        var previous = TransportFactory.Override;
        try
        {
            TransportFactory.Override = () => fake;
            using var created = TransportFactory.Create();
            Check(ReferenceEquals(created, fake), "TransportFactory.Override injection seam kept");
            using var addressed = TransportFactory.Create(0x112233445566, "Synthetic Target");
            Check(ReferenceEquals(addressed, fake), "TransportFactory.Override used for addressed create");
        }
        finally
        {
            TransportFactory.Override = previous;
        }
    }
}
