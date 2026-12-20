using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Versioning;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Services;

namespace BudsTrayApp.Core.Transport.Windows;

/// <summary>
/// Windows connection coordinator: discovers connected/candidate earbuds, tries the RFCOMM,
/// Winsock SPP and GATT backends in order, and keeps the first successful link active. Both
/// SPP backends try the ordered RFCOMM service UUID candidates themselves (official UUID first,
/// previous UUID on connect failure), so the coordinator falls through in that order.
/// </summary>
[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsConnectionTransport : IPodTransport, ISequencedPodTransport
{
    private const int DefaultConnectBudgetMs = 15000;

    private readonly Func<IReadOnlyList<(ulong addr, string name)>> _discoverConnected;
    private readonly Func<IReadOnlyList<(ulong addr, string name)>> _discoverCandidates;
    private readonly Func<ulong, string, IReadOnlyList<Func<IPodTransport>>> _createAttempts;
    private readonly int _connectBudgetMs;
    private readonly object _gate = new();

    private readonly HashSet<IPodTransport> _connecting = new();
    private readonly Dictionary<(ulong addr, int channel), int> _channelFailures = new();
    private IPodTransport? _active;
    private int _generation;
    private bool _disposed;

    public WindowsConnectionTransport()
        : this(
            DeviceDiscovery.ListConnected,
            DeviceDiscovery.ListCandidates,
            CreateTargetAttempts,
            DefaultConnectBudgetMs)
    {
    }

    public WindowsConnectionTransport(
        Func<IReadOnlyList<(ulong addr, string name)>> discoverConnected,
        Func<IReadOnlyList<(ulong addr, string name)>> discoverCandidates,
        Func<ulong, string, IReadOnlyList<Func<IPodTransport>>> createAttempts,
        int connectBudgetMs = DefaultConnectBudgetMs)
    {
        _discoverConnected = discoverConnected ?? throw new ArgumentNullException(nameof(discoverConnected));
        _discoverCandidates = discoverCandidates ?? throw new ArgumentNullException(nameof(discoverCandidates));
        _createAttempts = createAttempts ?? throw new ArgumentNullException(nameof(createAttempts));
        _connectBudgetMs = Math.Max(1000, connectBudgetMs);
    }

    public string? DeviceName => _active?.DeviceName;
    public bool IsConnected => _active?.IsConnected ?? false;
    public string? LastError { get; private set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public bool Connect()
    {
        int generation;
        IPodTransport[] previousAttempts;
        IPodTransport? previous;
        lock (_gate)
        {
            ThrowIfDisposed();
            previous = _active;
            previousAttempts = _connecting.ToArray();
            _connecting.Clear();
            _active = null;
            generation = ++_generation;
        }
        foreach (var attempt in previousAttempts) Release(attempt);
        Release(previous);

        var candidates = Normalize(_discoverConnected());
        Log.D("WINCONNECT", $"Discovered {candidates.Count} connected candidates");
        if (candidates.Count == 0)
        {
            LastError = "No connected supported earbuds found";
            return false;
        }

        var budget = Stopwatch.StartNew();
        foreach (var (addr, name) in candidates)
        {
            if (!IsCurrent(generation)) return Cancelled();
            if (budget.ElapsedMilliseconds >= _connectBudgetMs)
            {
                LastError = $"Windows connect timeout ({_connectBudgetMs}ms)";
                return false;
            }

            var attemptFactories = _createAttempts(addr, name);
            Log.D("WINCONNECT", $"Target addr={addr:X12} name=\"{name}\", attempts={attemptFactories.Count}");
            var selected = TryConnectTarget(generation, addr, attemptFactories, budget);
            if (selected != null)
            {
                Attach(selected);
                bool accepted = false;
                lock (_gate)
                {
                    if (!_disposed && generation == _generation)
                    {
                        _active = selected;
                        accepted = true;
                    }
                }
                if (!accepted)
                {
                    Detach(selected);
                    ReleaseLocked(selected);
                    return Cancelled();
                }

                LastError = null;
                Log.Result("WINCONNECT", "Connect", true,
                    $"addr={addr:X12} transport={selected.GetType().Name} elapsed={budget.ElapsedMilliseconds}ms");
                return true;
            }
        }

        LastError ??= "All Windows Bluetooth transport options failed";
        Log.Result("WINCONNECT", "Connect", false, $"elapsed={budget.ElapsedMilliseconds}ms; {LastError}");
        return false;
    }

    public void Send(ushort cmd, byte[] payload)
    {
        var active = _active;
        if (active == null) return;
        if (active is ISequencedPodTransport sequenced)
            sequenced.SendWithSequence(cmd, payload, NextSequence());
        else
            active.Send(cmd, payload);
    }

    public void SendWithSequence(ushort cmd, byte[] payload, byte sequence)
    {
        var active = _active;
        if (active is ISequencedPodTransport sequenced)
            sequenced.SendWithSequence(cmd, payload, sequence);
        else
            active?.Send(cmd, payload);
    }

    private byte NextSequence()
    {
        lock (_gate)
        {
            byte seq = _sequence;
            _sequence = unchecked((byte)(_sequence + 1));
            return seq;
        }
    }

    private byte _sequence;

    public void Poll(int timeoutMs) => _active?.Poll(timeoutMs);

    public void Close()
    {
        IPodTransport[] connecting;
        IPodTransport? active;
        lock (_gate)
        {
            _generation++;
            connecting = _connecting.ToArray();
            active = _active;
            _connecting.Clear();
            _active = null;
        }

        foreach (var attempt in connecting) Release(attempt);
        if (active != null && !connecting.Contains(active)) Release(active);
    }

    private static IReadOnlyList<Func<IPodTransport>> CreateTargetAttempts(ulong addr, string name)
    {
        var locator = new FixedDeviceLocator(addr, name);
        return
        [
            // WinRT RFCOMM then Winsock RFCOMM/SPP; each tries OpoLinkIdentifiers.RfcommServiceUuidCandidates in order.
            () => new WindowsRfcommStreamTransport(addr),
            () => new SppTransport(locator),
            () => new WindowsGattTransport(addr, name),
        ];
    }

    private static List<(ulong addr, string name)> Normalize(IReadOnlyList<(ulong addr, string name)> source) =>
        source.Where(d => d.addr != 0)
            .GroupBy(d => d.addr)
            .Select(g => g.First())
            .ToList();

    private bool IsCurrent(int generation)
    {
        lock (_gate) return !_disposed && generation == _generation;
    }

    private bool Cancelled()
    {
        LastError = "Connection cancelled";
        Log.D("WINCONNECT", LastError);
        return false;
    }

    private IPodTransport? TryConnectTarget(
        int generation,
        ulong addr,
        IReadOnlyList<Func<IPodTransport>> factories,
        Stopwatch budget)
    {
        if (factories.Count == 0 || !IsCurrent(generation)) return null;

        for (int i = 0; i < factories.Count; i++)
        {
            if (!IsCurrent(generation)) return null;
            if (budget.ElapsedMilliseconds >= _connectBudgetMs)
            {
                LastError = $"Windows connect timeout ({_connectBudgetMs}ms)";
                return null;
            }

            var transport = factories[i]();
            if (!TryAddConnecting(generation, transport))
            {
                ReleaseLocked(transport);
                continue;
            }

            int remainingMs = (int)Math.Max(1, _connectBudgetMs - budget.ElapsedMilliseconds);
            Log.D("WINCONNECT", $"Trying {transport.GetType().Name} addr={addr:X12}, remaining={remainingMs}ms");
            bool ok;
            try
            {
                ok = transport.Connect();
            }
            catch (Exception ex)
            {
                ok = false;
                LastError = Log.DescribeException(ex);
                Log.Ex("WINCONNECT", transport.GetType().Name + ".Connect", ex);
            }
            RemoveConnecting(transport);

            if (ok && IsCurrent(generation)) return transport;

            if (IsCurrent(generation)) RecordChannelFailure(addr, i);
            ReleaseLocked(transport);
        }

        LastError ??= "All Windows Bluetooth connection methods failed";
        return null;
    }

    private void RecordChannelFailure(ulong addr, int channel)
    {
        lock (_gate)
        {
            var key = (addr, channel);
            int failures = _channelFailures.GetValueOrDefault(key) + 1;
            _channelFailures[key] = failures;
            if (failures == 21)
                Log.D("WINCONNECT", $"Pausing device addr={addr:X12} channel={channel} ({failures} failures)");
        }
    }

    private bool TryAddConnecting(int generation, IPodTransport attempt)
    {
        lock (_gate)
        {
            if (_disposed || generation != _generation) return false;
            _connecting.Add(attempt);
            return true;
        }
    }

    private void RemoveConnecting(IPodTransport attempt)
    {
        lock (_gate) _connecting.Remove(attempt);
    }

    private void Attach(IPodTransport transport)
    {
        transport.FrameReceived += ForwardFrame;
        transport.Disconnected += ForwardDisconnected;
    }

    private void Detach(IPodTransport transport)
    {
        transport.FrameReceived -= ForwardFrame;
        transport.Disconnected -= ForwardDisconnected;
    }

    private void ForwardFrame(PodFrame frame) => TransportEvents.RaiseFrame(FrameReceived, frame, "WINCONNECT");
    private void ForwardDisconnected() => TransportEvents.RaiseDisconnected(Disconnected, "WINCONNECT");

    private void Release(IPodTransport? transport)
    {
        if (transport == null) return;
        Detach(transport);
        ReleaseLocked(transport);
    }

    private static void ReleaseLocked(IPodTransport? transport)
    {
        if (transport == null) return;
        try { transport.Close(); } catch { }
        try { transport.Dispose(); } catch { }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WindowsConnectionTransport));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        Close();
    }
}
