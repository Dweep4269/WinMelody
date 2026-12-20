using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Services;

namespace BudsTrayApp.Core.Transport.Windows;

[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsRfcommStreamTransport : IPodTransport
{
    public static readonly int ConnectTimeoutMs = 3000;

    private readonly ulong _targetAddr;

    public WindowsRfcommStreamTransport() : this(0) { }
    public WindowsRfcommStreamTransport(ulong targetAddr) { _targetAddr = targetAddr; }

    private readonly IFrameCodec _codec = new SppFrameCodec();
    private readonly List<byte> _framer = new();
    private readonly ConcurrentQueue<PodFrame> _rxQueue = new();
    private readonly object _sendLock = new();
    private readonly object _lifecycleLock = new();

    private RfcommDeviceService? _service;
    private StreamSocket? _socket;
    private DataWriter? _writer;
    private DataReader? _reader;
    private CancellationTokenSource? _readCts;
    private CancellationTokenSource? _connectCts;
    private StreamSocket? _connectingSocket;
    private Task? _readLoop;
    private bool _disposed;

    public string? DeviceName { get; private set; }
    public string? LastError { get; private set; }
    public bool IsConnected { get; private set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public bool Connect()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        CancellationTokenSource cts;
        lock (_lifecycleLock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsRfcommStreamTransport));
            _connectCts?.Cancel();
            _connectCts?.Dispose();
            _connectCts = cts = new CancellationTokenSource(ConnectTimeoutMs);
        }
        try
        {
            Log.D("RFSOCK", $"Connect: Start (timeout budget={ConnectTimeoutMs}ms)");
            var connectTask = ConnectAsyncCore(cts.Token);
            if (!BoundedTaskWait.Wait(connectTask, ConnectTimeoutMs, CancelConnectingSocket, out var connected))
            {
                LastError = $"RFCOMM connect timed out ({sw.ElapsedMilliseconds}ms)";
                Log.Result("RFSOCK", "Connect", false, LastError);
                return false;
            }
            if (!connected)
            {
                Cleanup();
                if (string.IsNullOrEmpty(LastError))
                    LastError = $"RFCOMM connect failed ({sw.ElapsedMilliseconds}ms, ConnectAsyncCore returned false)";
                Log.Result("RFSOCK", "Connect", false, LastError);
                return false;
            }

            lock (_lifecycleLock)
            {
                if (!ReferenceEquals(_connectCts, cts) || cts.IsCancellationRequested)
                {
                    LastError = "RFCOMM connect cancelled";
                    CleanupLocked();
                    return false;
                }
                IsConnected = true;
                StartReadLoopLocked();
            }
            LastError = null;
            Log.Result("RFSOCK", "Connect", true, $"name=\"{DeviceName}\" elapsed {sw.ElapsedMilliseconds}ms");
            return true;
        }
        catch (OperationCanceledException)
        {
            LastError = $"RFCOMM connect cancelled or timed out ({sw.ElapsedMilliseconds}ms)";
            Cleanup();
            Log.Result("RFSOCK", "Connect", false, LastError);
            return false;
        }
        catch (ObjectDisposedException) when (cts.IsCancellationRequested)
        {
            LastError = $"RFCOMM connect cancelled or timed out ({sw.ElapsedMilliseconds}ms)";
            Cleanup();
            Log.Result("RFSOCK", "Connect", false, LastError);
            return false;
        }
        catch (Exception e)
        {
            LastError = Log.DescribeException(e);
            Log.Ex("RFSOCK", $"Connect ({sw.ElapsedMilliseconds}ms)", e);
            Cleanup();
            return false;
        }
    }

    private async Task<bool> ConnectAsyncCore(CancellationToken cancellationToken)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        RfcommDeviceService? service = null;
        StreamSocket? socket = null;
        DataWriter? writer = null;
        DataReader? reader = null;
        try
        {
            service = await RfcommServiceFinder.FindServiceAsync(_targetAddr, cancellationToken);
            Log.D("RFSOCK", $"Connect: Uncached SDP took {sw.ElapsedMilliseconds}ms target={_targetAddr:X12}");
            if (service?.Device == null || service.Device.BluetoothAddress != _targetAddr)
            {
                LastError = service == null
                    ? $"Target {_targetAddr:X12} OPPO SPP RFCOMM service not found"
                    : $"RFCOMM service address mismatch: target={_targetAddr:X12} actual={service.Device.BluetoothAddress:X12}";
                return false;
            }

            var dev = service.Device;
            var deviceName = dev.Name ?? "OPPO Earbuds";
            Log.D("RFSOCK", $"Connect: Matched target service name=\"{deviceName}\" host={service.ConnectionHostName} svc={service.ConnectionServiceName}");

            socket = new StreamSocket();
            lock (_lifecycleLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _connectingSocket = socket;
            }
            await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName)
                .AsTask(cancellationToken);
            writer = new DataWriter(socket.OutputStream);
            reader = new DataReader(socket.InputStream) { InputStreamOptions = InputStreamOptions.Partial };

            cancellationToken.ThrowIfCancellationRequested();
            lock (_lifecycleLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _service = service;
                _socket = socket;
                _writer = writer;
                _reader = reader;
                if (ReferenceEquals(_connectingSocket, socket))
                    _connectingSocket = null;
                DeviceName = deviceName;
                service = null;
                socket = null;
                writer = null;
                reader = null;
                _framer.Clear();
                while (_rxQueue.TryDequeue(out _)) { }
            }
            Log.D("RFSOCK", $"Connect: StreamSocket ready ({sw.ElapsedMilliseconds}ms)");
            return true;
        }
        finally
        {
            try { if (writer != null) { writer.DetachStream(); writer.Dispose(); } } catch { }
            try { if (reader != null) { reader.DetachStream(); reader.Dispose(); } } catch { }
            try { socket?.Dispose(); } catch { }
            lock (_lifecycleLock)
            {
                if (ReferenceEquals(_connectingSocket, socket))
                    _connectingSocket = null;
            }
            try { service?.Dispose(); } catch { }
        }
    }

    private void CancelConnectingSocket()
    {
        StreamSocket? connectingSocket;
        lock (_lifecycleLock)
        {
            try { _connectCts?.Cancel(); } catch { }
            connectingSocket = _connectingSocket;
            _connectingSocket = null;
        }
        try { connectingSocket?.Dispose(); } catch { }
    }

    private void StartReadLoopLocked()
    {
        _readCts = new CancellationTokenSource();
        var ct = _readCts.Token;
        _readLoop = Task.Run(() => ReadLoopAsync(ct), ct);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var reader = _reader;
        if (reader == null) return;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                uint got = await reader.LoadAsync(512).AsTask(ct);
                if (got == 0) { Log.D("RFSOCK", "ReadLoop: Remote closed (load=0)"); break; }

                var chunk = new byte[got];
                reader.ReadBytes(chunk);
                lock (_framer)
                {
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        _framer.Add(chunk[i]);
                        while (_codec.TryDecode(_framer, out var frame))
                            _rxQueue.Enqueue(frame);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
                Log.D("RFSOCK", $"ReadLoop exception: {Log.DescribeException(ex)}");
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                Log.D("RFSOCK", "ReadLoop ended -> triggering Disconnected");
                OnDisconnected();
            }
        }
    }

    public void Send(ushort cmd, byte[] payload)
    {
        var writer = _writer;
        if (writer == null) { Log.D("RFSOCK", $"Send cmd=0x{cmd:X4} failed: not connected"); return; }

        byte[] bytes = _codec.Encode(cmd, payload);
        try
        {
            lock (_sendLock)
            {
                writer.WriteBytes(bytes);
                RunSync(async () => { await writer.StoreAsync(); return true; }, 3000);
            }
            Log.D("RFSOCK", $"Send cmd=0x{cmd:X4} payload={payload?.Length ?? 0}B -> {bytes.Length}B");
        }
        catch (Exception ex) { Log.Ex("RFSOCK", $"Send cmd=0x{cmd:X4}", ex); }
    }

    public void Poll(int timeoutMs)
    {
        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            while (_rxQueue.TryDequeue(out var frame))
            {
                Log.D("RFSOCK", $"Poll: Delivering frame cmd=0x{frame.Cmd:X4} payload={frame.Payload.Length}B");
                FrameReceived?.Invoke(frame);
            }
            if (!IsConnected) return;
            if (DateTime.UtcNow >= end) break;
            Thread.Sleep(20);
        }
        while (_rxQueue.TryDequeue(out var frame))
        {
            Log.D("RFSOCK", $"Poll: Delivering frame cmd=0x{frame.Cmd:X4} payload={frame.Payload.Length}B");
            FrameReceived?.Invoke(frame);
        }
    }

    private void OnDisconnected()
    {
        if (!IsConnected) return;
        IsConnected = false;
        Disconnected?.Invoke();
    }

    public void Close()
    {
        IsConnected = false;
        try { _connectCts?.Cancel(); } catch { }
        try { _connectingSocket?.Dispose(); } catch { }
        Cleanup();
    }

    private void Cleanup()
    {
        lock (_lifecycleLock)
            CleanupLocked();
    }

    private void CleanupLocked()
    {
        try { _connectCts?.Cancel(); } catch { }
        try { _readCts?.Cancel(); } catch { }
        try { if (_writer != null) { _writer.DetachStream(); _writer.Dispose(); } } catch { }
        try { if (_reader != null) { _reader.DetachStream(); _reader.Dispose(); } } catch { }
        try { _socket?.Dispose(); } catch { }
        try { _service?.Dispose(); } catch { }
        try { _connectCts?.Dispose(); } catch { }
        _writer = null;
        _connectingSocket = null;
        _reader = null;
        _socket = null;
        _service = null;
        _connectCts = null;
        _readCts = null;
        _readLoop = null;
    }

    private static bool RunSync(Func<Task<bool>> op, int timeoutMs)
    {
        try
        {
            var task = op();
            if (!task.Wait(timeoutMs))
            {
                task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                return false;
            }
            return task.Result;
        }
        catch (Exception ex)
        {
            Log.Ex("RFSOCK", "RunSync", ex);
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Close();
        _disposed = true;
    }
}

[SupportedOSPlatform("windows10.0.19041.0")]
internal static class RfcommServiceFinder
{
    public static async Task<RfcommDeviceService?> FindServiceAsync(
        ulong targetAddr,
        CancellationToken cancellationToken)
    {
        var svc = await FindByServiceUuidAsync(targetAddr, cancellationToken);
        if (svc != null) { Log.D("BT", "RfcommFinder: Hit via Service UUID enumeration"); return svc; }

        svc = await FindByPairedDeviceAsync(targetAddr, cancellationToken);
        if (svc != null) Log.D("BT", "RfcommFinder: Hit via paired device");
        return svc;
    }

    private static async Task<RfcommDeviceService?> FindByServiceUuidAsync(
        ulong targetAddr,
        CancellationToken cancellationToken)
    {
        try
        {
            var serviceId = RfcommServiceId.FromUuid(OppoProtocol.OppoSppUuid);
            string selector = RfcommDeviceService.GetDeviceSelector(serviceId);
            var devices = await DeviceInformation.FindAllAsync(selector).AsTask(cancellationToken);
            Log.D("BT", $"RfcommFinder: Service UUID enumerated {devices.Count} candidates target={targetAddr:X12}");

            foreach (var di in devices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var svc = await TryOpenAsync(di.Id, cancellationToken);
                if (svc?.Device != null && svc.Device.BluetoothAddress == targetAddr)
                {
                    Log.D("BT", $"RfcommFinder: Target address matched name=\"{di.Name}\"");
                    return await ResolveFreshAsync(svc, cancellationToken);
                }
                svc?.Dispose();
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex) { Log.Ex("BT", "RfcommFinder.FindByServiceUuidAsync", ex); }
        return null;
    }

    private static async Task<RfcommDeviceService?> FindByPairedDeviceAsync(
        ulong targetAddr,
        CancellationToken cancellationToken)
    {
        try
        {
            string selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            var devices = await DeviceInformation.FindAllAsync(selector).AsTask(cancellationToken);
            var serviceId = RfcommServiceId.FromUuid(OppoProtocol.OppoSppUuid);

            foreach (var di in devices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var dev = await BluetoothDevice.FromIdAsync(di.Id).AsTask(cancellationToken);
                if (dev == null || dev.BluetoothAddress != targetAddr) continue;

                var result = await dev.GetRfcommServicesForIdAsync(serviceId, BluetoothCacheMode.Uncached)
                    .AsTask(cancellationToken);
                if (result.Services.Count > 0) return result.Services[0];
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex) { Log.Ex("BT", "RfcommFinder.FindByPairedDeviceAsync", ex); }
        return null;
    }

    private static async Task<RfcommDeviceService?> ResolveFreshAsync(
        RfcommDeviceService cached,
        CancellationToken cancellationToken)
    {
        try
        {
            var dev = cached.Device;
            if (dev == null) return cached;

            var serviceId = RfcommServiceId.FromUuid(OppoProtocol.OppoSppUuid);
            var fresh = await dev.GetRfcommServicesForIdAsync(serviceId, BluetoothCacheMode.Uncached)
                .AsTask(cancellationToken);
            if (fresh.Services.Count > 0)
            {
                var svc = fresh.Services[0];
                Log.D("BT", $"RfcommFinder: Uncached SDP svc={svc.ConnectionServiceName}");
                return svc;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex) { Log.Ex("BT", "RfcommFinder.ResolveFreshAsync", ex); }
        return cached;
    }

    private static async Task<RfcommDeviceService?> TryOpenAsync(
        string deviceId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await RfcommDeviceService.FromIdAsync(deviceId).AsTask(cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex)
        {
            Log.Ex("BT", $"RfcommFinder.TryOpenAsync id={deviceId}", ex);
            return null;
        }
    }
}
