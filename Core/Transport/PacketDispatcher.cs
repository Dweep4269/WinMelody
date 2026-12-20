using System;
using System.Collections.Generic;
using System.Threading;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Command result status: 0=Success, 0x6=Timeout, Failed=0xFF, Canceled=0xFE.
/// </summary>
public enum CmdStatus
{
    Success = 0,
    Timeout = 0x6,
    Failed = 0xFF,
    Canceled = 0xFE,
}

/// <summary>
/// Transaction layer above an IPodTransport. Tracked requests are queued FIFO, sent one at a
/// time with a per-address TLV sequence byte, and matched to responses by
/// (seq &lt;&lt; 16) | (cmd &amp; 0x7FFF). Retries reuse the sequence; exhausting retries
/// synthesises a timeout response carrying status 0x06. Disconnect and close fail every pending
/// request exactly once and leave the queue empty for the next connection.
/// </summary>
public sealed class PacketDispatcher : IPodTransport
{
    private const int DefaultTimeoutMs = 10000;
    private const int SweepIntervalMs = 25;

    private sealed class Pending
    {
        public ushort RequestCmd;
        public ushort BaseCmd;
        public byte[] Payload = Array.Empty<byte>();
        public Action<CmdStatus, PodFrame?>? OnResult;
        public int RetriesLeft;
        public int TimeoutMs;
        public long DeadlineTicks;
        public byte Seq;
        public bool Completed;
    }

    private readonly IPodTransport _inner;
    private readonly object _gate = new();
    private readonly Queue<Pending> _queue = new();
    private Pending? _inFlight;
    private byte _nextSeq;
    private System.Threading.Timer? _sweeper;
    private bool _disposed;

    public PacketDispatcher(IPodTransport inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _inner.FrameReceived += OnInnerFrame;
        _inner.Disconnected += OnInnerDisconnected;
    }

    public string? DeviceName => _inner.DeviceName;
    public bool IsConnected => _inner.IsConnected;
    public string? LastError => _inner.LastError;
    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public bool Connect()
    {
        // A new connection starts from a clean pending state.
        FailAllPending(CmdStatus.Failed);
        bool connected;
        try
        {
            connected = _inner.Connect();
        }
        catch (Exception ex)
        {
            Log.Ex("DISPATCH", "Connect", ex);
            return false;
        }

        if (connected)
        {
            lock (_gate)
            {
                if (!_disposed) EnsureSweeperLocked();
            }
        }
        return connected;
    }

    public void Send(ushort cmd, byte[] payload)
    {
        byte seq;
        lock (_gate)
        {
            if (_disposed) return;
            seq = AllocateSeqLocked();
        }

        try
        {
            SendWire(cmd, payload ?? Array.Empty<byte>(), seq);
        }
        catch (Exception ex)
        {
            Log.Ex("DISPATCH", $"Untracked send cmd=0x{cmd:X4}", ex);
        }
    }

    public void Poll(int timeoutMs) => _inner.Poll(timeoutMs);

    public void Close()
    {
        FailAllPending(CmdStatus.Failed);
        try { _inner.Close(); }
        catch (Exception ex) { Log.Ex("DISPATCH", "Close", ex); }
    }

    public void SendTracked(ushort cmd, byte[] payload, Action<CmdStatus, PodFrame?>? onResult = null,
                            int retries = 1, int timeoutMs = DefaultTimeoutMs)
    {
        SendTrackedCore(cmd, payload, onResult, retries, timeoutMs, replacePending: false);
    }

    public void SendTrackedLatest(ushort cmd, byte[] payload, Action<CmdStatus, PodFrame?>? onResult = null,
                                  int retries = 1, int timeoutMs = DefaultTimeoutMs)
    {
        SendTrackedCore(cmd, payload, onResult, retries, timeoutMs, replacePending: true);
    }

    private void SendTrackedCore(ushort cmd, byte[] payload, Action<CmdStatus, PodFrame?>? onResult,
                                 int retries, int timeoutMs, bool replacePending)
    {
        int effectiveTimeout = timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs;
        int effectiveRetries = Math.Max(0, retries);
        var pending = new Pending
        {
            RequestCmd = cmd,
            BaseCmd = (ushort)(cmd & 0x7FFF),
            Payload = payload ?? Array.Empty<byte>(),
            OnResult = onResult,
            RetriesLeft = effectiveRetries,
            TimeoutMs = effectiveTimeout,
        };

        bool disposed;
        List<Pending>? canceled = null;
        lock (_gate)
        {
            disposed = _disposed;
            if (!disposed)
            {
                if (replacePending && _queue.Count > 0)
                {
                    var kept = new Queue<Pending>(_queue.Count);
                    while (_queue.Count > 0)
                    {
                        var queued = _queue.Dequeue();
                        if (queued.BaseCmd == pending.BaseCmd && !queued.Completed)
                        {
                            queued.Completed = true;
                            (canceled ??= new List<Pending>()).Add(queued);
                        }
                        else
                        {
                            kept.Enqueue(queued);
                        }
                    }
                    while (kept.Count > 0) _queue.Enqueue(kept.Dequeue());
                }

                _queue.Enqueue(pending);
                EnsureSweeperLocked();
            }
        }

        if (canceled != null)
        {
            foreach (var old in canceled)
                InvokeCallback(old, CmdStatus.Canceled, null);
        }

        if (disposed)
        {
            InvokeCallback(pending, CmdStatus.Failed, null);
            return;
        }

        Pump();
    }

    private void Pump()
    {
        while (true)
        {
            Pending? next;
            lock (_gate)
            {
                if (_disposed || _inFlight != null || _queue.Count == 0) return;
                next = _queue.Dequeue();
                next.Seq = AllocateSeqLocked();
                next.DeadlineTicks = Environment.TickCount64 + next.TimeoutMs;
                next.Completed = false;
                _inFlight = next;
                EnsureSweeperLocked();
            }

            try
            {
                SendWire(next.RequestCmd, next.Payload, next.Seq);
            }
            catch (Exception ex)
            {
                Log.Ex("DISPATCH", $"Send queued cmd=0x{next.RequestCmd:X4} seq={next.Seq}", ex);
            }
        }
    }

    private void SendWire(ushort cmd, byte[] payload, byte seq)
    {
        if (_inner is ISequencedPodTransport sequenced)
            sequenced.SendWithSequence(cmd, payload, seq);
        else
            _inner.Send(cmd, payload);
    }

    private void OnInnerFrame(PodFrame frame)
    {
        try
        {
            Pending? completed = null;
            lock (_gate)
            {
                if (_inFlight != null
                    && !_inFlight.Completed
                    && frame.IsResponse
                    && frame.Seq == _inFlight.Seq
                    && frame.BaseCmd == _inFlight.BaseCmd)
                {
                    completed = _inFlight;
                    completed.Completed = true;
                    _inFlight = null;
                }
            }

            if (completed != null)
            {
                CmdStatus status = frame.Payload.Length > 0
                    ? (CmdStatus)frame.Payload[0]
                    : CmdStatus.Success;
                InvokeCallback(completed, status, frame);
                Pump();
            }
        }
        catch (Exception ex)
        {
            Log.Ex("DISPATCH", "OnInnerFrame pending handling", ex);
        }

        RaiseFrameReceived(frame);
    }

    private void OnInnerDisconnected()
    {
        FailAllPending(CmdStatus.Failed);
        RaiseDisconnected();
    }

    private void EnsureSweeperLocked()
    {
        if (_sweeper != null || _disposed) return;
        _sweeper = new System.Threading.Timer(_ => Sweep(), null, SweepIntervalMs, SweepIntervalMs);
    }

    private void Sweep()
    {
        try
        {
            Pending? retry = null;
            Pending? timedOut = null;

            lock (_gate)
            {
                if (_disposed) return;
                var current = _inFlight;
                if (current == null || current.Completed) return;

                long now = Environment.TickCount64;
                if (now < current.DeadlineTicks) return;

                if (current.RetriesLeft > 0)
                {
                    current.RetriesLeft--;
                    current.DeadlineTicks = now + current.TimeoutMs;
                    retry = current;
                }
                else
                {
                    current.Completed = true;
                    _inFlight = null;
                    timedOut = current;
                }
            }

            if (retry != null)
            {
                Log.D("DISPATCH", $"Retrying cmd=0x{retry.RequestCmd:X4} seq={retry.Seq} (remaining retries: {retry.RetriesLeft})");
                try
                {
                    SendWire(retry.RequestCmd, retry.Payload, retry.Seq);
                }
                catch (Exception ex)
                {
                    Log.Ex("DISPATCH", "Retry send", ex);
                }
                return;
            }

            if (timedOut != null)
            {
                Log.D("DISPATCH", $"Command timeout cmd=0x{timedOut.RequestCmd:X4} seq={timedOut.Seq} status=0x{(byte)CmdStatus.Timeout:X2}");
                var synthetic = new PodFrame(
                    (ushort)(timedOut.BaseCmd | 0x8000),
                    new byte[] { (byte)CmdStatus.Timeout },
                    timedOut.Seq);
                InvokeCallback(timedOut, CmdStatus.Timeout, synthetic);
                Pump();
            }
        }
        catch (Exception ex)
        {
            Log.Ex("DISPATCH", "Sweep", ex);
        }
    }

    private List<Pending> DrainPendingLocked()
    {
        var drained = new List<Pending>();
        if (_inFlight != null)
        {
            if (!_inFlight.Completed)
            {
                _inFlight.Completed = true;
                drained.Add(_inFlight);
            }
            _inFlight = null;
        }

        while (_queue.Count > 0)
        {
            var queued = _queue.Dequeue();
            if (queued.Completed) continue;
            queued.Completed = true;
            drained.Add(queued);
        }
        return drained;
    }

    private void FailAllPending(CmdStatus status)
    {
        List<Pending> all;
        lock (_gate)
        {
            all = DrainPendingLocked();
        }

        foreach (var pending in all)
            InvokeCallback(pending, status, null);
    }

    private byte AllocateSeqLocked()
    {
        byte seq = _nextSeq;
        _nextSeq = unchecked((byte)(_nextSeq + 1));
        return seq;
    }

    private static void InvokeCallback(Pending pending, CmdStatus status, PodFrame? frame)
    {
        var callback = pending.OnResult;
        if (callback == null) return;
        try
        {
            callback(status, frame);
        }
        catch (Exception ex)
        {
            Log.Ex("DISPATCH", "OnResult callback", ex);
        }
    }

    private void RaiseFrameReceived(PodFrame frame)
    {
        var handlers = FrameReceived;
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<PodFrame>)handler)(frame);
            }
            catch (Exception ex)
            {
                Log.Ex("DISPATCH", "FrameReceived handler", ex);
            }
        }
    }

    private void RaiseDisconnected()
    {
        var handlers = Disconnected;
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception ex)
            {
                Log.Ex("DISPATCH", "Disconnected handler", ex);
            }
        }
    }

    public void Dispose()
    {
        System.Threading.Timer? timer;
        List<Pending> drained;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            timer = _sweeper;
            _sweeper = null;
            drained = DrainPendingLocked();
        }

        try { timer?.Dispose(); } catch { }
        foreach (var pending in drained)
            InvokeCallback(pending, CmdStatus.Failed, null);

        _inner.FrameReceived -= OnInnerFrame;
        _inner.Disconnected -= OnInnerDisconnected;
        try { _inner.Dispose(); }
        catch (Exception ex) { Log.Ex("DISPATCH", "Inner dispose", ex); }
    }
}
