using System;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Transport layer abstraction: hides physical link details (RFCOMM / Winsock / GATT).
/// </summary>
public interface IPodTransport : IDisposable
{
    string? DeviceName { get; }
    bool IsConnected { get; }
    string? LastError { get; }

    event Action<PodFrame>? FrameReceived;
    event Action? Disconnected;

    bool Connect();
    void Send(ushort cmd, byte[] payload);
    void Poll(int timeoutMs);
    void Close();
}
