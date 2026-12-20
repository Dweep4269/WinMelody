using System;
using System.Collections.Generic;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Tries each candidate device sequentially. Failure of one candidate does not stop others.
/// </summary>
public sealed class CandidateTransport : IPodTransport
{
    private readonly Func<IReadOnlyList<(ulong addr, string name)>> _discover;
    private readonly Func<ulong, string, IPodTransport> _createTransport;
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
            try { connected = transport.Connect(); }
            catch (Exception ex)
            {
                Log.Ex("CANDIDATE", $"Candidate connect {addr:X12}", ex);
                connected = false;
            }

            if (connected)
            {
                _active = transport;
                LastError = null;
                Log.Result("CANDIDATE", "Connect", true, $"Selected addr={addr:X12} name=\"{name}\"");
                return true;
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

    private void ForwardFrame(PodFrame frame) => FrameReceived?.Invoke(frame);
    private void ForwardDisconnected() => Disconnected?.Invoke();

    public void Send(ushort cmd, byte[] payload) => _active?.Send(cmd, payload);
    public void Poll(int timeoutMs) => _active?.Poll(timeoutMs);
    public void Close()
    {
        ReleaseActive();
    }

    private void ReleaseActive()
    {
        if (_active == null) return;
        _active.FrameReceived -= ForwardFrame;
        _active.Disconnected -= ForwardDisconnected;
        try { _active.Close(); } catch { }
        try { _active.Dispose(); } catch { }
        _active = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        ReleaseActive();
        _disposed = true;
    }
}
