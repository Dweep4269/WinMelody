using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport.Windows;

/// <summary>
/// BLE GATT transport. Uses the model catalog's GATT service UUID (falling back to the documented
/// default), the shared write/notify characteristics and the OPOv1 0xAA link codec used by SPP.
/// Writes use write-without-response.
/// </summary>
[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsGattTransport : IPodTransport, ISequencedPodTransport
{
    private const int ConnectTimeoutMs = 8000;
    private const int WriteTimeoutMs = 3000;

    private readonly ulong _targetAddress;
    private readonly string _targetName;
    private readonly Guid _serviceUuid;
    private readonly OpoLinkCodec _codec = new(OpoLinkCodec.GattDefaultFrameSize);
    private readonly List<byte> _receiveBuffer = new();
    private readonly object _codecLock = new();
    private readonly ConcurrentQueue<PodFrame> _receivedFrames = new();
    private readonly object _lifecycleLock = new();

    private BluetoothLEDevice? _device;
    private GattDeviceService? _service;
    private GattCharacteristic? _writeCharacteristic;
    private GattCharacteristic? _notifyCharacteristic;
    private CancellationTokenSource? _connectCts;
    private bool _disposed;

    public WindowsGattTransport(ulong targetAddress, string targetName)
    {
        if (targetAddress == 0) throw new ArgumentOutOfRangeException(nameof(targetAddress));
        _targetAddress = targetAddress;
        _targetName = targetName ?? "";
        _serviceUuid = OpoLinkIdentifiers.ResolveGattServiceUuid(_targetName);
    }

    internal Guid ServiceUuid => _serviceUuid;

    public string? DeviceName { get; private set; }
    public string? LastError { get; private set; }
    public bool IsConnected { get; private set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public bool Connect()
    {
        CancellationTokenSource cts;
        lock (_lifecycleLock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsGattTransport));
            _connectCts?.Cancel();
            _connectCts?.Dispose();
            _connectCts = cts = new CancellationTokenSource(ConnectTimeoutMs);
        }

        try
        {
            Log.D("GATT", $"Connect: start target={_targetAddress:X12} service={_serviceUuid:D}");
            if (!ConnectAsyncCore(cts.Token).GetAwaiter().GetResult())
            {
                Cleanup();
                LastError ??= "Target GATT connection failed";
                Log.Result("GATT", "Connect", false, LastError);
                return false;
            }

            lock (_lifecycleLock)
            {
                if (!ReferenceEquals(_connectCts, cts) || cts.IsCancellationRequested)
                {
                    LastError = "GATT connection cancelled";
                    CleanupLocked();
                    return false;
                }
                IsConnected = true;
            }

            LastError = null;
            Log.Result("GATT", "Connect", true, $"name=\"{DeviceName}\"");
            return true;
        }
        catch (OperationCanceledException)
        {
            LastError = cts.IsCancellationRequested ? "GATT connect cancelled or timed out" : "GATT connect cancelled";
            Cleanup();
            Log.Result("GATT", "Connect", false, LastError);
            return false;
        }
        catch (Exception ex)
        {
            LastError = Log.DescribeException(ex);
            Log.Ex("GATT", "Connect", ex);
            Cleanup();
            return false;
        }
    }

    private async Task<bool> ConnectAsyncCore(CancellationToken cancellationToken)
    {
        BluetoothLEDevice? device = null;
        GattDeviceService? service = null;
        try
        {
            device = await BluetoothLEDevice.FromBluetoothAddressAsync(_targetAddress).AsTask(cancellationToken);
            if (device == null)
            {
                LastError = "Not connected";
                Log.D("GATT", $"Connect: target {_targetAddress:X12} could not be opened as BLE device");
                return false;
            }

            if (device.BluetoothAddress != _targetAddress)
            {
                LastError = $"GATT address mismatch: target={_targetAddress:X12} actual={device.BluetoothAddress:X12}";
                return false;
            }

            string deviceName = !string.IsNullOrEmpty(device.Name) ? device.Name : _targetName;
            Log.D("GATT", $"Connect: opened BLE device name=\"{deviceName}\" addr={device.BluetoothAddress:X12}");

            var serviceResult = await device.GetGattServicesForUuidAsync(_serviceUuid, BluetoothCacheMode.Uncached)
                .AsTask(cancellationToken);
            if (serviceResult.Status != GattCommunicationStatus.Success || serviceResult.Services.Count == 0)
            {
                LastError = $"Target device does not have GATT service {_serviceUuid:D} (status={serviceResult.Status})";
                return false;
            }
            service = serviceResult.Services[0];

            var writeResult = await service.GetCharacteristicsForUuidAsync(
                OpoLinkIdentifiers.GattWriteCharacteristicUuid, BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            var notifyResult = await service.GetCharacteristicsForUuidAsync(
                OpoLinkIdentifiers.GattNotifyCharacteristicUuid, BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            if (writeResult.Status != GattCommunicationStatus.Success || writeResult.Characteristics.Count == 0 ||
                notifyResult.Status != GattCommunicationStatus.Success || notifyResult.Characteristics.Count == 0)
            {
                LastError = "Target device missing GATT write/notify characteristics";
                return false;
            }

            var writeCharacteristic = writeResult.Characteristics[0];
            var notifyCharacteristic = notifyResult.Characteristics[0];

            var cccdStatus = await notifyCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(cancellationToken);
            if (cccdStatus != GattCommunicationStatus.Success)
            {
                LastError = $"Write CCCD failed (status={cccdStatus})";
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (_lifecycleLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _device = device;
                _service = service;
                _writeCharacteristic = writeCharacteristic;
                _notifyCharacteristic = notifyCharacteristic;
                DeviceName = deviceName;
                device = null;
                service = null;

                _notifyCharacteristic.ValueChanged += OnNotifyValueChanged;
                _device.ConnectionStatusChanged += OnConnectionStatusChanged;
                lock (_codecLock)
                {
                    _codec.Reset();
                    _receiveBuffer.Clear();
                }
                while (_receivedFrames.TryDequeue(out _)) { }
            }

            Log.D("GATT", "Connect: GATT service and notifications ready");
            return true;
        }
        finally
        {
            try { service?.Dispose(); } catch { }
            try { device?.Dispose(); } catch { }
        }
    }

    private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
        {
            Log.D("GATT", "ConnectionStatusChanged: device disconnected");
            RaiseDisconnected();
        }
    }

    private void OnNotifyValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        try
        {
            var data = args.CharacteristicValue.ToArray();
            if (data.Length == 0) return;

            lock (_codecLock)
            {
                if (data.Length > 0) _receiveBuffer.AddRange(data);
                while (_codec.TryDecode(_receiveBuffer, out var frame))
                    _receivedFrames.Enqueue(frame);
            }
        }
        catch (Exception ex)
        {
            Log.Ex("GATT", "OnNotifyValueChanged", ex);
        }
    }

    public void Send(ushort cmd, byte[] payload)
    {
        byte[] bytes;
        lock (_codecLock) bytes = _codec.Encode(cmd, payload);
        WriteEncoded(cmd, payload, bytes);
    }

    void ISequencedPodTransport.SendWithSequence(ushort cmd, byte[] payload, byte sequence)
    {
        byte[] bytes;
        lock (_codecLock) bytes = _codec.Encode(cmd, payload, sequence);
        WriteEncoded(cmd, payload, bytes);
    }

    private void WriteEncoded(ushort cmd, byte[]? payload, byte[] bytes)
    {
        var characteristic = _writeCharacteristic;
        if (characteristic == null)
        {
            Log.D("GATT", $"Send cmd=0x{cmd:X4} failed: write characteristic not ready");
            return;
        }

        try
        {
            var writer = new DataWriter();
            writer.WriteBytes(bytes);
            var buffer = writer.DetachBuffer();
            RunSync(async () =>
            {
                await characteristic.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
                return true;
            }, WriteTimeoutMs);
            Log.D("GATT", $"Send cmd=0x{cmd:X4} payload={payload?.Length ?? 0}B -> {bytes.Length}B (write-without-response)");
        }
        catch (Exception ex)
        {
            Log.Ex("GATT", $"Send cmd=0x{cmd:X4}", ex);
        }
    }

    public void Poll(int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            while (_receivedFrames.TryDequeue(out var frame))
            {
                Log.D("GATT", $"Poll: delivering frame cmd=0x{frame.Cmd:X4} seq={frame.Seq} payload={frame.Payload.Length}B");
                TransportEvents.RaiseFrame(FrameReceived, frame, "GATT");
            }

            if (!IsConnected) return;
            if (DateTime.UtcNow >= deadline) break;
            Thread.Sleep(20);
        }

        while (_receivedFrames.TryDequeue(out var frame))
        {
            Log.D("GATT", $"Poll: delivering frame cmd=0x{frame.Cmd:X4} seq={frame.Seq} payload={frame.Payload.Length}B");
            TransportEvents.RaiseFrame(FrameReceived, frame, "GATT");
        }
    }

    private void RaiseDisconnected()
    {
        bool notify;
        lock (_lifecycleLock)
        {
            notify = IsConnected;
            if (notify) IsConnected = false;
        }
        if (notify) TransportEvents.RaiseDisconnected(Disconnected, "GATT");
    }

    public void Close()
    {
        IsConnected = false;
        try { _connectCts?.Cancel(); } catch { }
        Cleanup();
    }

    private void Cleanup()
    {
        lock (_lifecycleLock) CleanupLocked();
    }

    private void CleanupLocked()
    {
        try { if (_notifyCharacteristic != null) _notifyCharacteristic.ValueChanged -= OnNotifyValueChanged; } catch { }
        try { if (_device != null) _device.ConnectionStatusChanged -= OnConnectionStatusChanged; } catch { }
        _notifyCharacteristic = null;
        _writeCharacteristic = null;
        try { _service?.Dispose(); } catch { }
        _service = null;
        try { _device?.Dispose(); } catch { }
        _device = null;
        try { _connectCts?.Dispose(); } catch { }
        _connectCts = null;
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
                Log.D("GATT", $"RunSync: timeout (>{timeoutMs}ms)");
                return false;
            }
            return task.Result;
        }
        catch (Exception ex)
        {
            Log.Ex("GATT", "RunSync", ex);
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
