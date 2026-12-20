using System;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Composite transport: tries multiple IPodTransport instances in priority order.
/// First to connect successfully becomes the active link.
/// </summary>
public sealed class FallbackTransport : IPodTransport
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

        var swAll = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < _factories.Length; i++)
        {
            var candidate = _factories[i]();
            var label = candidate.GetType().Name;
            Log.D("FALLBACK", $"Trying transport [{i + 1}/{_factories.Length}] {label}");

            candidate.FrameReceived += ForwardFrame;
            candidate.Disconnected += ForwardDisconnected;

            lock (_lifecycleLock)
            {
                if (_disposed || generation != _connectionGeneration)
                {
                    candidate.FrameReceived -= ForwardFrame;
                    candidate.Disconnected -= ForwardDisconnected;
                    candidate.Dispose();
                    return false;
                }
                _connecting = candidate;
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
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
                Log.Result("FALLBACK", "Connect", true, $"Active link={label} ({sw.ElapsedMilliseconds}ms, total {swAll.ElapsedMilliseconds}ms)");
                return true;
            }

            LastError = candidate.LastError;
            candidate.FrameReceived -= ForwardFrame;
            candidate.Disconnected -= ForwardDisconnected;
            try { candidate.Dispose(); } catch { }
            if (cancelled)
            {
                Log.D("FALLBACK", $"{label} Connect cancelled ({sw.ElapsedMilliseconds}ms)");
                return false;
            }
            Log.D("FALLBACK", $"[{i + 1}/{_factories.Length}] {label} failed ({sw.ElapsedMilliseconds}ms): {candidate.LastError}");
        }

        Log.Result("FALLBACK", "Connect", false, $"All transports failed (total {swAll.ElapsedMilliseconds}ms; last reason: {LastError})");
        return false;
    }

    private void ForwardFrame(PodFrame f) => FrameReceived?.Invoke(f);
    private void ForwardDisconnected() => Disconnected?.Invoke();

    public void Send(ushort cmd, byte[] payload) => _active?.Send(cmd, payload);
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
        if (_disposed) return;
        try { _active?.Dispose(); } catch { }
        _disposed = true;
    }
}
