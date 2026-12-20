using System;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Priority-ordered composite transport: tries transport factories in sequence and keeps the
/// first successful connection active. Supports cancellation across connect generations.
/// </summary>
public sealed class FallbackTransport : IPodTransport, ISequencedPodTransport
{
    private readonly Func<IPodTransport>[] _factories;
    private readonly object _lifecycleLock = new();
    private IPodTransport? _active;
    private IPodTransport? _connecting;
    private bool _disposed;
    private int _connectionGeneration;

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public FallbackTransport(params Func<IPodTransport>[] factories)
    {
        if (factories == null || factories.Length == 0)
            throw new ArgumentException("At least one transport factory is required", nameof(factories));
        _factories = factories;
    }

    public string? DeviceName => _active?.DeviceName;
    public bool IsConnected => _active?.IsConnected ?? false;
    public string? LastError { get; private set; }

    public bool Connect()
    {
        int generation;
        lock (_lifecycleLock)
        {
            if (_disposed) return false;
            generation = _connectionGeneration;
        }

        // Release any link from a previous session before starting a new one.
        IPodTransport? previous;
        lock (_lifecycleLock)
        {
            previous = _active;
            _active = null;
        }
        if (previous != null)
        {
            previous.FrameReceived -= ForwardFrame;
            previous.Disconnected -= ForwardDisconnected;
            try { previous.Close(); } catch { }
            try { previous.Dispose(); } catch { }
        }

        var totalWatch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < _factories.Length; i++)
        {
            var candidate = _factories[i]();
            string label = candidate.GetType().Name;
            Log.D("FALLBACK", $"Trying transport [{i + 1}/{_factories.Length}] {label}");

            candidate.FrameReceived += ForwardFrame;
            candidate.Disconnected += ForwardDisconnected;

            lock (_lifecycleLock)
            {
                if (_disposed || generation != _connectionGeneration)
                {
                    candidate.FrameReceived -= ForwardFrame;
                    candidate.Disconnected -= ForwardDisconnected;
                    try { candidate.Dispose(); } catch { }
                    return false;
                }
                _connecting = candidate;
            }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool ok;
            try { ok = candidate.Connect(); }
            catch (Exception ex) { Log.Ex("FALLBACK", $"{label}.Connect", ex); ok = false; }

            bool cancelled;
            lock (_lifecycleLock)
            {
                if (ReferenceEquals(_connecting, candidate)) _connecting = null;
                cancelled = _disposed || generation != _connectionGeneration;
                if (ok && !cancelled) _active = candidate;
            }

            if (ok && !cancelled)
            {
                LastError = null;
                Log.Result("FALLBACK", "Connect", true,
                    $"Active link={label} ({watch.ElapsedMilliseconds}ms, total {totalWatch.ElapsedMilliseconds}ms)");
                return true;
            }

            LastError = candidate.LastError;
            candidate.FrameReceived -= ForwardFrame;
            candidate.Disconnected -= ForwardDisconnected;
            try { candidate.Dispose(); } catch { }
            if (cancelled)
            {
                Log.D("FALLBACK", $"{label} Connect cancelled ({watch.ElapsedMilliseconds}ms)");
                return false;
            }
            Log.D("FALLBACK", $"[{i + 1}/{_factories.Length}] {label} failed ({watch.ElapsedMilliseconds}ms): {candidate.LastError}");
        }

        Log.Result("FALLBACK", "Connect", false,
            $"All transports failed (total {totalWatch.ElapsedMilliseconds}ms; last reason: {LastError})");
        return false;
    }

    private void ForwardFrame(PodFrame frame) => TransportEvents.RaiseFrame(FrameReceived, frame, "FALLBACK");
    private void ForwardDisconnected() => TransportEvents.RaiseDisconnected(Disconnected, "FALLBACK");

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
        IPodTransport? active;
        IPodTransport? connecting;
        lock (_lifecycleLock)
        {
            _connectionGeneration++;
            active = _active;
            connecting = _connecting;
        }

        try { connecting?.Close(); } catch { }
        if (!ReferenceEquals(active, connecting))
        {
            try { active?.Close(); } catch { }
        }
    }

    public void Dispose()
    {
        IPodTransport? active;
        IPodTransport? connecting;
        lock (_lifecycleLock)
        {
            if (_disposed) return;
            _disposed = true;
            _connectionGeneration++;
            active = _active;
            connecting = _connecting;
        }
        try { connecting?.Dispose(); } catch { }
        if (!ReferenceEquals(active, connecting))
        {
            try { active?.Dispose(); } catch { }
        }
    }
}
