namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Optional transport capability used by the transaction layer to send a request with an explicit
/// TLV sequence byte. Keeping this separate preserves the UI-facing IPodTransport contract.
/// </summary>
public interface ISequencedPodTransport
{
    void SendWithSequence(ushort cmd, byte[] payload, byte sequence);
}
