using System;
using System.Collections.Generic;
using System.Threading;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Transport;

namespace CatalogCheck;

/// <summary>
/// WinMelody-authored in-memory scriptable IPodTransport for offline link/transaction tests.
/// Uses no sockets, Bluetooth APIs, paired devices or captured protocol traffic.
/// </summary>
internal sealed class ScriptedPodTransport : IPodTransport, ISequencedPodTransport
{
    internal sealed record SentRequest(ushort Cmd, byte[] Payload, byte Seq);

    private readonly object _gate = new();
    private readonly List<SentRequest> _sent = new();
    private readonly Queue<Action<ScriptedPodTransport>> _pollActions = new();
    private readonly byte[] _payloadCopy = Array.Empty<byte>();
    private bool _connected;
    private bool _disposed;
    private byte _autoSequence;

    public string? DeviceName { get; set; } = "Synthetic Buds";
    public string? LastError { get; private set; }
    public bool IsConnected { get { lock (_gate) return _connected; } }
    public int ConnectCalls { get; private set; }
    public int CloseCalls { get; private set; }
    public int DisposeCalls { get; private set; }

    /// <summary>Invoked synchronously for each outgoing request (cmd, payload, seq).</summary>
    public Action<ushort, byte[], byte>? OnSend { get; set; }

    /// <summary>Invoked at the end of Connect().</summary>
    public Action? OnConnect { get; set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public SentRequest[] SentSnapshot()
    {
        lock (_gate) return _sent.ToArray();
    }

    public int SentCount
    {
        get { lock (_gate) return _sent.Count; }
    }

    public bool Connect()
    {
        lock (_gate)
        {
            ConnectCalls++;
            _connected = true;
            LastError = null;
        }
        OnConnect?.Invoke();
        return true;
    }

    public void Send(ushort cmd, byte[] payload)
    {
        byte seq;
        lock (_gate)
        {
            seq = _autoSequence;
            _autoSequence = unchecked((byte)(_autoSequence + 1));
        }
        SendCore(cmd, payload, seq);
    }

    public void SendWithSequence(ushort cmd, byte[] payload, byte sequence)
        => SendCore(cmd, payload, sequence);

    private void SendCore(ushort cmd, byte[] payload, byte sequence)
    {
        var request = new SentRequest(cmd, payload?.Length > 0 ? (byte[])payload.Clone() : _payloadCopy, sequence);
        lock (_gate) _sent.Add(request);
        OnSend?.Invoke(cmd, request.Payload, sequence);
    }

    public void Poll(int timeoutMs)
    {
        while (true)
        {
            Action<ScriptedPodTransport>? action;
            lock (_gate)
            {
                if (_pollActions.Count == 0) break;
                action = _pollActions.Dequeue();
            }
            action(this);
        }
    }

    public void EnqueuePoll(Action<ScriptedPodTransport> action)
    {
        lock (_gate) _pollActions.Enqueue(action);
    }

    public void InjectFrame(PodFrame frame)
    {
        FrameReceived?.Invoke(frame);
    }

    public void InjectResponse(ushort requestCmd, byte seq, params byte[] payload)
    {
        InjectFrame(new PodFrame((ushort)(requestCmd | 0x8000), payload ?? Array.Empty<byte>(), seq));
    }

    public void InjectDisconnect()
    {
        lock (_gate) _connected = false;
        Disconnected?.Invoke();
    }

    public void Close()
    {
        lock (_gate)
        {
            CloseCalls++;
            _connected = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeCalls++;
        lock (_gate) _connected = false;
    }
}
