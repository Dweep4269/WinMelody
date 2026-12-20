using System;
using System.Collections.Generic;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Tries candidate devices in order and keeps the first candidate whose transport connects.
/// </summary>
public sealed class CandidateTransport : IPodTransport, ISequencedPodTransport
{
    private readonly Func<IReadOnlyList<(ulong addr, string name)>> _discover;
    private readonly Func<ulong, string, IPodTransport> _createTransport;
    private readonly object _gate = new();
    private IPodTransport? _active;
    private bool _disposed;

    public CandidateTransport(
        Func<IReadOnlyList<(ulong addr, string name)>> discover,
        Func<ulong, string, IPodTransport> createTransport)
    {
        _discover = discover ?? throw new ArgumentNullException(nameof(discover));
        _createTransport = createTransport ?? throw new ArgumentNullException(nameof(createTransport));
    }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public string? DeviceName => _active?.DeviceName;
    public bool IsConnected => _active?.IsConnected ?? false;
    public string? LastError { get; private set; }

    public bool Connect()
    {
        ReleaseActive();
        var candidates = _discover();
        Log.D("CANDIDATE", $"Discovered {candidates.Count} candidates");

        for (int i = 0; i < candidates.Count; i++)
        {
            var (addr, name) = candidates[i];
            if (addr == 0) continue;

            var transport = _createTransport(addr, name);
            transport.FrameReceived += ForwardFrame;
            transport.Disconnected += ForwardDisconnected;
            Log.D("CANDIDATE", $"Attempting candidate [{i + 1}/{candidates.Count}] addr={addr:X12} name=\"{name}\"");

            bool connected;
            try
            {
                connected = transport.Connect();
            }
            catch (Exception ex)
            {
                Log.Ex("CANDIDATE", $"Candidate connect {addr:X12}", ex);
                connected = false;
            }

            if (connected)
            {
                lock (_gate)
                {
                    if (!_disposed)
                    {
                        _active = transport;
                        LastError = null;
                        Log.Result("CANDIDATE", "Connect", true, $"Selected addr={addr:X12} name=\"{name}\"");
                        return true;
                    }
                }
                transport.FrameReceived -= ForwardFrame;
                transport.Disconnected -= ForwardDisconnected;
                try { transport.Dispose(); } catch { }
                LastError = "Connection cancelled";
                return false;
            }

            LastError = transport.LastError;
            transport.FrameReceived -= ForwardFrame;
            transport.Disconnected -= ForwardDisconnected;
            try { transport.Dispose(); } catch { }
            Log.D("CANDIDATE", $"Candidate {addr:X12} failed: {LastError ?? "unknown"}");
        }

        LastError ??= candidates.Count == 0 ? "No paired supported earbuds found" : "All earbud candidates failed to connect";
        Log.Result("CANDIDATE", "Connect", false, LastError);
        return false;
    }

    private void ForwardFrame(PodFrame frame) => TransportEvents.RaiseFrame(FrameReceived, frame, "CANDIDATE");
    private void ForwardDisconnected() => TransportEvents.RaiseDisconnected(Disconnected, "CANDIDATE");

    public void Send(ushort cmd, byte[] payload) => _active?.Send(cmd, payload);

    public void SendWithSequence(ushort cmd, byte[] payload, byte sequence)
    {
        var active = _active;
        if (active is ISequencedPodTransport sequenced)
            sequenced.SendWithSequence(cmd, payload, sequence);
        else
            active?.Send(cmd, payload);
    }

    public void Poll(int timeoutMs) => _active?.Poll(timeoutMs);

    public void Close()
    {
        ReleaseActive();
    }

    private void ReleaseActive()
    {
        IPodTransport? active;
        lock (_gate)
        {
            active = _active;
            _active = null;
        }
        if (active == null) return;
        active.FrameReceived -= ForwardFrame;
        active.Disconnected -= ForwardDisconnected;
        try { active.Close(); } catch { }
        try { active.Dispose(); } catch { }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        ReleaseActive();
    }
}
