using System;
using System.Collections.Generic;
using System.Linq;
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
/// Packet dispatcher with request-response pairing, sequence tracking, retries, and timeout management.
/// </summary>
public sealed class PacketDispatcher : IPodTransport
{
    private const int DefaultTimeoutMs = 10000;
    private const int SweepIntervalMs = 500;

    private sealed class Pending
    {
        public ushort Cmd;
        public byte[] Payload = Array.Empty<byte>();
        public Action<CmdStatus, PodFrame?>? OnResult;
        public long DeadlineTicks;
        public int RetriesLeft;
        public int TimeoutMs;
    }

    private readonly IPodTransport _inner;
    private readonly object _lock = new();
    private readonly Dictionary<ushort, Queue<Pending>> _pending = new();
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
        var ok = _inner.Connect();
        if (ok) EnsureSweeper();
        return ok;
    }

    public void Send(ushort cmd, byte[] payload) => _inner.Send(cmd, payload);
    public void Poll(int timeoutMs) => _inner.Poll(timeoutMs);

    public void Close()
    {
        FailAllPending(CmdStatus.Failed);
        _inner.Close();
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
        var baseCmd = (ushort)(cmd & 0x7FFF);
        bool sendNow;
        List<Pending>? discarded = null;
        var pending = new Pending
        {
            Cmd = baseCmd,
            Payload = payload ?? Array.Empty<byte>(),
            OnResult = onResult,
            RetriesLeft = retries,
            TimeoutMs = timeoutMs,
        };
        lock (_lock)
        {
            if (!_pending.TryGetValue(baseCmd, out var queue))
            {
                queue = new Queue<Pending>();
                _pending[baseCmd] = queue;
            }
            if (replacePending && queue.Count > 1)
            {
                discarded = queue.Skip(1).ToList();
                queue = new Queue<Pending>(new[] { queue.Peek() });
                _pending[baseCmd] = queue;
            }
            sendNow = queue.Count == 0;
            queue.Enqueue(pending);
            if (sendNow)
                pending.DeadlineTicks = Environment.TickCount64 + timeoutMs;
        }
        if (discarded != null)
        {
            foreach (var old in discarded)
            {
                try { old.OnResult?.Invoke(CmdStatus.Canceled, null); }
                catch (Exception ex) { Log.Ex("DISPATCH", "Discarded pending command callback", ex); }
            }
        }
        EnsureSweeper();
        if (sendNow) _inner.Send(cmd, payload ?? Array.Empty<byte>());
    }

    private void OnInnerFrame(PodFrame frame)
    {
        if ((frame.Cmd & 0x8000) != 0)
        {
            var baseCmd = (ushort)(frame.Cmd & 0x7FFF);
            Pending? p = null;
            Pending? next = null;
            lock (_lock)
            {
                if (_pending.TryGetValue(baseCmd, out var queue) && queue.Count > 0)
                {
                    p = queue.Dequeue();
                    if (queue.Count == 0)
                        _pending.Remove(baseCmd);
                    else
                    {
                        next = queue.Peek();
                        next.DeadlineTicks = Environment.TickCount64 + next.TimeoutMs;
                    }
                }
            }
            if (p != null)
            {
                var status = (frame.Payload != null && frame.Payload.Length > 0)
                    ? (CmdStatus)frame.Payload[0] : CmdStatus.Success;
                try { p.OnResult?.Invoke(status == 0 ? CmdStatus.Success : status, frame); }
                catch (Exception ex) { Log.Ex("DISPATCH", "OnResult", ex); }
            }
            if (next != null)
            {
                Log.D("DISPATCH", $"Sending next queued command cmd=0x{next.Cmd:X4}");
                try { _inner.Send(next.Cmd, next.Payload); }
                catch (Exception ex) { Log.Ex("DISPATCH", "Send queued next", ex); }
            }
        }
        FrameReceived?.Invoke(frame);
    }

    private void OnInnerDisconnected()
    {
        FailAllPending(CmdStatus.Failed);
        Disconnected?.Invoke();
    }

    private void EnsureSweeper()
    {
        if (_sweeper != null || _disposed) return;
        _sweeper = new System.Threading.Timer(_ => Sweep(), null, SweepIntervalMs, SweepIntervalMs);
    }

    private void Sweep()
    {
        var now = Environment.TickCount64;
        List<Pending>? retries = null;
        List<Pending>? timeouts = null;

        lock (_lock)
        {
            if (_pending.Count == 0) return;
            foreach (var kv in new List<KeyValuePair<ushort, Queue<Pending>>>(_pending))
            {
                var queue = kv.Value;
                if (queue.Count == 0) continue;
                var p = queue.Peek();
                if (now < p.DeadlineTicks) continue;
                if (p.RetriesLeft > 0)
                {
                    p.RetriesLeft--;
                    p.DeadlineTicks = now + p.TimeoutMs;
                    (retries ??= new()).Add(p);
                }
                else
                {
                    queue.Dequeue();
                    (timeouts ??= new()).Add(p);
                    if (queue.Count == 0)
                        _pending.Remove(kv.Key);
                    else
                    {
                        var next = queue.Peek();
                        next.DeadlineTicks = now + next.TimeoutMs;
                        (retries ??= new()).Add(next);
                    }
                }
            }
        }

        if (retries != null)
        {
            foreach (var p in retries)
            {
                Log.D("DISPATCH", $"Resending command cmd=0x{p.Cmd:X4} (retries left: {p.RetriesLeft})");
                try { _inner.Send(p.Cmd, p.Payload); } catch (Exception ex) { Log.Ex("DISPATCH", "Resend", ex); }
            }
        }

        if (timeouts != null)
        {
            foreach (var p in timeouts)
            {
                Log.D("DISPATCH", $"Command timeout cmd=0x{p.Cmd:X4} status=0x6");
                try { p.OnResult?.Invoke(CmdStatus.Timeout, null); }
                catch (Exception ex) { Log.Ex("DISPATCH", "Timeout callback", ex); }
            }
        }
    }

    private void FailAllPending(CmdStatus status)
    {
        List<Pending> all;
        lock (_lock)
        {
            if (_pending.Count == 0) return;
            all = _pending.Values.SelectMany(queue => queue).ToList();
            _pending.Clear();
        }
        foreach (var p in all)
        {
            try { p.OnResult?.Invoke(status, null); }
            catch (Exception ex) { Log.Ex("DISPATCH", "Fail callback", ex); }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _sweeper?.Dispose(); } catch { }
        _sweeper = null;
        FailAllPending(CmdStatus.Failed);
        _inner.FrameReceived -= OnInnerFrame;
        _inner.Disconnected -= OnInnerDisconnected;
        _inner.Dispose();
    }
}
