using System;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// A decoded protocol frame: Command + Payload + Sequence transaction ID.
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
}
