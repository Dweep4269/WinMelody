using System;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// A decoded TLV command frame: command word (response bit in bit 15), payload and transaction sequence.
/// </summary>
public readonly struct PodFrame
{
    public readonly ushort Cmd;
    public readonly byte[] Payload;
    public readonly byte Seq;

    public PodFrame(ushort cmd, byte[] payload, byte seq = 0)
    {
        Cmd = cmd;
        Payload = payload ?? Array.Empty<byte>();
        Seq = seq;
    }

    /// <summary>True when bit 15 of the command word marks a device response or acknowledgement.</summary>
    public bool IsResponse => (Cmd & 0x8000) != 0;

    /// <summary>Command word with the response bit cleared.</summary>
    public ushort BaseCmd => (ushort)(Cmd & 0x7FFF);

    /// <summary>Transaction key pairing a response with its request: (seq &lt;&lt; 16) | (cmd &amp; 0x7FFF).</summary>
    public int TransactionKey => (Seq << 16) | (Cmd & 0x7FFF);
}
