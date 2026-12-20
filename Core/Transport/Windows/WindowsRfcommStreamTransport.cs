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

namespace BudsTrayApp.Core.Transport.Windows;

/// <summary>
/// WinRT RFCOMM stream transport for the BR/EDR SPP link. Discovers the ordered OPPO RFCOMM
/// service UUID candidates (official UUID first, previous UUID on connect failure), streams
/// through the shared OPOv1 0xAA link codec, and exposes IPodTransport plus explicit sequence
/// sends for the transaction layer.
/// </summary>
[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsRfcommStreamTransport : IPodTransport, ISequencedPodTransport
{
    public static readonly int ConnectTimeoutMs = 3000;
    private const int ReadChunkSize = 512;
    private const int StoreTimeoutMs = 3000;

    private readonly ulong _targetAddress;
    private readonly OpoLinkCodec _codec = new(OpoLinkCodec.SppDefaultFrameSize);
    private readonly List<byte> _receiveBuffer = new();
    private readonly object _codecLock = new();
    private readonly ConcurrentQueue<PodFrame> _receivedFrames = new();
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

    public WindowsRfcommStreamTransport() : this(0) { }

    public WindowsRfcommStreamTransport(ulong targetAddr)
    {
        _targetAddress = targetAddr;
    }

    public string? DeviceName { get; private set; }
    public string? LastError { get; private set; }
    public bool IsConnected { get; private set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public bool Connect()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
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
            Log.D("RFSOCK", $"Connect: start (timeout budget={ConnectTimeoutMs}ms)");
            var connectTask = ConnectAsyncCore(cts.Token);
            if (!BoundedTaskWait.Wait(connectTask, ConnectTimeoutMs, CancelConnectingSocket, out var connected))
            {
                LastError = $"RFCOMM connect timed out ({watch.ElapsedMilliseconds}ms)";
                Log.Result("RFSOCK", "Connect", false, LastError);
                return false;
            }
            if (!connected)
            {
                Cleanup();
                LastError ??= $"RFCOMM connect failed ({watch.ElapsedMilliseconds}ms)";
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
            Log.Result("RFSOCK", "Connect", true, $"elapsed {watch.ElapsedMilliseconds}ms");
            return true;
        }
        catch (OperationCanceledException)
        {
            LastError = $"RFCOMM connect cancelled or timed out ({watch.ElapsedMilliseconds}ms)";
            Cleanup();
            Log.Result("RFSOCK", "Connect", false, LastError);
            return false;
        }
        catch (ObjectDisposedException) when (cts.IsCancellationRequested)
        {
            LastError = $"RFCOMM connect cancelled or timed out ({watch.ElapsedMilliseconds}ms)";
            Cleanup();
            Log.Result("RFSOCK", "Connect", false, LastError);
            return false;
        }
        catch (Exception ex)
        {
            LastError = Log.DescribeException(ex);
            Log.Ex("RFSOCK", $"Connect ({watch.ElapsedMilliseconds}ms)", ex);
            Cleanup();
            return false;
        }
    }

    private async Task<bool> ConnectAsyncCore(CancellationToken cancellationToken)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var serviceUuid in OpoLinkIdentifiers.RfcommServiceUuidCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string uuidText = serviceUuid.ToString("D").ToUpperInvariant();
            RfcommDeviceService? service = null;
            StreamSocket? socket = null;
            DataWriter? writer = null;
            DataReader? reader = null;
            try
            {
                service = await RfcommServiceFinder.FindServiceAsync(_targetAddress, serviceUuid, cancellationToken);
                Log.D("RFSOCK", $"Connect: SDP lookup for UUID {uuidText} took {watch.ElapsedMilliseconds}ms");
                if (service?.Device == null || service.Device.BluetoothAddress != _targetAddress)
                {
                    LastError = service == null
                        ? $"OPPO SPP RFCOMM service not found for UUID {uuidText}"
                        : $"RFCOMM service address mismatch for UUID {uuidText}";
                    Log.D("RFSOCK", $"Connect: RFCOMM service UUID {uuidText} unavailable, trying next candidate");
                    continue;
                }

                var dev = service.Device;
                string deviceName = dev.Name ?? "OPPO Earbuds";
                Log.D("RFSOCK", $"Connect: matched RFCOMM service UUID {uuidText}");

                socket = new StreamSocket();
                lock (_lifecycleLock)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    _connectingSocket = socket;
                }
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName).AsTask(cancellationToken);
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
                    if (ReferenceEquals(_connectingSocket, socket)) _connectingSocket = null;
                    DeviceName = deviceName;
                    service = null;
                    socket = null;
                    writer = null;
                    reader = null;
                    lock (_codecLock)
                    {
                        _codec.Reset();
                        _receiveBuffer.Clear();
                    }
                    while (_receivedFrames.TryDequeue(out _)) { }
                }
                Log.D("RFSOCK", $"Connect: connected via RFCOMM service UUID {uuidText}");
                Log.D("RFSOCK", $"Connect: StreamSocket ready ({watch.ElapsedMilliseconds}ms)");
                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception ex)
            {
                LastError = $"{Log.DescribeException(ex)} (RFCOMM service UUID {uuidText})";
                Log.D("RFSOCK", $"Connect: RFCOMM service UUID {uuidText} failed ({Log.DescribeException(ex)}), trying next candidate");
            }
            finally
            {
                try { if (writer != null) { writer.DetachStream(); writer.Dispose(); } } catch { }
                try { if (reader != null) { reader.DetachStream(); reader.Dispose(); } } catch { }
                try { socket?.Dispose(); } catch { }
                lock (_lifecycleLock)
                {
                    if (ReferenceEquals(_connectingSocket, socket)) _connectingSocket = null;
                }
                try { service?.Dispose(); } catch { }
            }
        }

        LastError ??= $"RFCOMM connect failed across {OpoLinkIdentifiers.RfcommServiceUuidCandidates.Count} service UUID candidates";
        return false;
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
        var token = _readCts.Token;
        _readLoop = Task.Run(() => ReadLoopAsync(token), token);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var reader = _reader;
        if (reader == null) return;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                uint got = await reader.LoadAsync(ReadChunkSize).AsTask(ct);
                if (got == 0)
                {
                    Log.D("RFSOCK", "ReadLoop: remote closed (load=0)");
                    break;
                }

                var chunk = new byte[got];
                reader.ReadBytes(chunk);
                lock (_codecLock)
                {
                    _receiveBuffer.AddRange(chunk);
                    while (_codec.TryDecode(_receiveBuffer, out var frame))
                        _receivedFrames.Enqueue(frame);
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
        byte[] bytes;
        lock (_codecLock) bytes = _codec.Encode(cmd, payload);
        SendBytes(cmd, payload, bytes);
    }

    void ISequencedPodTransport.SendWithSequence(ushort cmd, byte[] payload, byte sequence)
    {
        byte[] bytes;
        lock (_codecLock) bytes = _codec.Encode(cmd, payload, sequence);
        SendBytes(cmd, payload, bytes);
    }

    private void SendBytes(ushort cmd, byte[]? payload, byte[] bytes)
    {
        var writer = _writer;
        if (writer == null)
        {
            Log.D("RFSOCK", $"Send cmd=0x{cmd:X4} failed: not connected");
            return;
        }

        try
        {
            lock (_sendLock)
            {
                writer.WriteBytes(bytes);
                RunSync(async () => { await writer.StoreAsync(); return true; }, StoreTimeoutMs);
            }
            Log.D("RFSOCK", $"Send cmd=0x{cmd:X4} payload={payload?.Length ?? 0}B -> {bytes.Length}B");
        }
        catch (Exception ex)
        {
            Log.Ex("RFSOCK", $"Send cmd=0x{cmd:X4}", ex);
        }
    }

    public void Poll(int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            while (_receivedFrames.TryDequeue(out var frame))
            {
                Log.D("RFSOCK", $"Poll: delivering frame cmd=0x{frame.Cmd:X4} seq={frame.Seq} payload={frame.Payload.Length}B");
                TransportEvents.RaiseFrame(FrameReceived, frame, "RFSOCK");
            }

            if (!IsConnected) return;
            if (DateTime.UtcNow >= deadline) break;
            Thread.Sleep(20);
        }

        while (_receivedFrames.TryDequeue(out var frame))
        {
            Log.D("RFSOCK", $"Poll: delivering frame cmd=0x{frame.Cmd:X4} seq={frame.Seq} payload={frame.Payload.Length}B");
            TransportEvents.RaiseFrame(FrameReceived, frame, "RFSOCK");
        }
    }

    private void OnDisconnected()
    {
        bool notify;
        lock (_lifecycleLock)
        {
            notify = IsConnected;
            if (notify) IsConnected = false;
        }
        if (notify) TransportEvents.RaiseDisconnected(Disconnected, "RFSOCK");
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
        lock (_lifecycleLock) CleanupLocked();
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
        lock (_codecLock)
        {
            _codec.Reset();
            _receiveBuffer.Clear();
        }
    }

    private static bool RunSync(Func<Task<bool>> operation, int timeoutMs)
    {
        try
        {
            var task = operation();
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
        Guid serviceUuid,
        CancellationToken cancellationToken)
    {
        var service = await FindByServiceUuidAsync(targetAddr, serviceUuid, cancellationToken);
        if (service != null)
        {
            Log.D("BT", "RfcommFinder: hit via service UUID enumeration");
            return service;
        }

        service = await FindByPairedDeviceAsync(targetAddr, serviceUuid, cancellationToken);
        if (service != null) Log.D("BT", "RfcommFinder: hit via paired device");
        return service;
    }

    private static async Task<RfcommDeviceService?> FindByServiceUuidAsync(
        ulong targetAddr,
        Guid serviceUuid,
        CancellationToken cancellationToken)
    {
        try
        {
            var serviceId = RfcommServiceId.FromUuid(serviceUuid);
            string selector = RfcommDeviceService.GetDeviceSelector(serviceId);
            var devices = await DeviceInformation.FindAllAsync(selector).AsTask(cancellationToken);
            Log.D("BT", "RfcommFinder: service UUID enumeration found " + devices.Count + " candidates");

            foreach (var info in devices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var service = await TryOpenAsync(info.Id, cancellationToken);
                if (service?.Device != null && service.Device.BluetoothAddress == targetAddr)
                {
                    Log.D("BT", "RfcommFinder: target matched");
                    return await ResolveFreshAsync(service, serviceUuid, cancellationToken);
                }
                service?.Dispose();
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
        Guid serviceUuid,
        CancellationToken cancellationToken)
    {
        try
        {
            string selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            var devices = await DeviceInformation.FindAllAsync(selector).AsTask(cancellationToken);
            var serviceId = RfcommServiceId.FromUuid(serviceUuid);

            foreach (var info in devices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var device = await BluetoothDevice.FromIdAsync(info.Id).AsTask(cancellationToken);
                if (device == null || device.BluetoothAddress != targetAddr) continue;

                var result = await device.GetRfcommServicesForIdAsync(serviceId, BluetoothCacheMode.Uncached)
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
        Guid serviceUuid,
        CancellationToken cancellationToken)
    {
        try
        {
            var device = cached.Device;
            if (device == null) return cached;

            var serviceId = RfcommServiceId.FromUuid(serviceUuid);
            var fresh = await device.GetRfcommServicesForIdAsync(serviceId, BluetoothCacheMode.Uncached)
                .AsTask(cancellationToken);
            if (fresh.Services.Count > 0)
            {
                var service = fresh.Services[0];
                Log.D("BT", "RfcommFinder: uncached SDP lookup succeeded");
                return service;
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
            Log.Ex("BT", "RfcommFinder.TryOpenAsync", ex);
            return null;
        }
    }
}
