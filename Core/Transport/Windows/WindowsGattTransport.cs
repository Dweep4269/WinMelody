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

[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsGattTransport : IPodTransport
{
    private static readonly Guid ServiceUuid = new("0000079A-D102-11E1-9B23-00025B00A5A5");
    private static readonly Guid TxCharUuid  = new("0000079B-D102-11E1-9B23-00025B00A5A5");
    private static readonly Guid RxCharUuid  = new("0000079C-D102-11E1-9B23-00025B00A5A5");

    private const int ConnectTimeoutMs = 8000;

    private readonly ulong _targetAddress;
    private readonly string _targetName;
    private readonly IFrameCodec _codec = new GattFrameCodec();
    private readonly List<byte> _framer = new();
    private readonly ConcurrentQueue<PodFrame> _rxQueue = new();
    private readonly object _lock = new();

    private BluetoothLEDevice? _device;
    private GattDeviceService? _service;
    private GattCharacteristic? _txChar;
    private GattCharacteristic? _rxChar;
    private CancellationTokenSource? _connectCts;
    private bool _disposed;

    public WindowsGattTransport(ulong targetAddress, string targetName)
    {
        if (targetAddress == 0) throw new ArgumentOutOfRangeException(nameof(targetAddress));
        _targetAddress = targetAddress;
        _targetName = targetName;
    }

    public string? DeviceName { get; private set; }
    public string? LastError { get; private set; }
    public bool IsConnected { get; private set; }

    public event Action<PodFrame>? FrameReceived;
    public event Action? Disconnected;

    public bool Connect()
    {
        CancellationTokenSource cts;
        lock (_lock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsGattTransport));
            _connectCts?.Cancel();
            _connectCts?.Dispose();
            _connectCts = cts = new CancellationTokenSource(ConnectTimeoutMs);
        }
        try
        {
            Log.D("GATT", $"Connect: Start target={_targetAddress:X12}");
            if (!ConnectAsyncCore(cts.Token).GetAwaiter().GetResult())
            {
                Cleanup();
                if (string.IsNullOrEmpty(LastError)) LastError = "Target GATT connection failed";
                Log.Result("GATT", "Connect", false, LastError);
                return false;
            }

            lock (_lock)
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
        catch (Exception e)
        {
            LastError = Log.DescribeException(e);
            Log.Ex("GATT", "Connect", e);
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
                Log.D("GATT", $"Connect: Target {_targetAddress:X12} could not be opened as BLE device");
                LastError = "Not connected";
                return false;
            }

            if (device.BluetoothAddress != _targetAddress)
            {
                LastError = $"GATT address mismatch: target={_targetAddress:X12} actual={device.BluetoothAddress:X12}";
                return false;
            }

            var deviceName = !string.IsNullOrEmpty(device.Name) ? device.Name : _targetName;
            Log.D("GATT", $"Connect: Opened BLE device name=\"{deviceName}\" addr={device.BluetoothAddress:X12} status={device.ConnectionStatus}");

            var svcResult = await device.GetGattServicesForUuidAsync(ServiceUuid, BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            Log.D("GATT", $"Connect: Get melody service status={svcResult.Status} count={svcResult.Services.Count}");
            if (svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
            {
                LastError = $"Target device does not have melody GATT service (status={svcResult.Status})";
                return false;
            }
            service = svcResult.Services[0];

            var txResult = await service.GetCharacteristicsForUuidAsync(TxCharUuid, BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            var rxResult = await service.GetCharacteristicsForUuidAsync(RxCharUuid, BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            if (txResult.Status != GattCommunicationStatus.Success || txResult.Characteristics.Count == 0 ||
                rxResult.Status != GattCommunicationStatus.Success || rxResult.Characteristics.Count == 0)
            {
                LastError = "Target device missing TX/RX characteristics";
                return false;
            }
            var tx = txResult.Characteristics[0];
            var rx = rxResult.Characteristics[0];

            var cccd = await rx.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(cancellationToken);
            if (cccd != GattCommunicationStatus.Success)
            {
                LastError = $"Write CCCD failed (status={cccd})";
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (_lock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _device = device;
                _service = service;
                _txChar = tx;
                _rxChar = rx;
                DeviceName = deviceName;
                device = null;
                service = null;
                _rxChar.ValueChanged += OnRxValueChanged;
                _device.ConnectionStatusChanged += OnConnectionStatusChanged;
                _framer.Clear();
                while (_rxQueue.TryDequeue(out _)) { }
            }
            Log.D("GATT", "Connect: Target GATT service and notifications ready");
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
            Log.D("GATT", "ConnectionStatusChanged: Device disconnected");
            OnDisconnected();
        }
    }

    private void OnRxValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        try
        {
            var data = args.CharacteristicValue.ToArray();
            if (data.Length == 0) return;
            lock (_lock)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    _framer.Add(data[i]);
                    while (_codec.TryDecode(_framer, out var frame))
                        _rxQueue.Enqueue(frame);
                }
            }
        }
        catch (Exception ex) { Log.Ex("GATT", "OnRxValueChanged", ex); }
    }

    public void Send(ushort cmd, byte[] payload)
    {
        var tx = _txChar;
        if (tx == null) { Log.D("GATT", $"Send cmd=0x{cmd:X4} failed: TX not ready"); return; }

        byte[] bytes;
        lock (_lock) { bytes = _codec.Encode(cmd, payload); }
        try
        {
            var writer = new DataWriter();
            writer.WriteBytes(bytes);
            var buffer = writer.DetachBuffer();
            RunSync(async () =>
            {
                await tx.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
                return true;
            }, 3000);
            Log.D("GATT", $"Send cmd=0x{cmd:X4} payload={payload?.Length ?? 0}B -> {bytes.Length}B");
        }
        catch (Exception ex) { Log.Ex("GATT", $"Send cmd=0x{cmd:X4}", ex); }
    }

    public void Poll(int timeoutMs)
    {
        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            while (_rxQueue.TryDequeue(out var frame))
            {
                Log.D("GATT", $"Poll: Delivering frame cmd=0x{frame.Cmd:X4} payload={frame.Payload.Length}B");
                FrameReceived?.Invoke(frame);
            }
            if (!IsConnected) return;
            if (DateTime.UtcNow >= end) break;
            Thread.Sleep(20);
        }
        while (_rxQueue.TryDequeue(out var frame))
        {
            Log.D("GATT", $"Poll: Delivering frame cmd=0x{frame.Cmd:X4} payload={frame.Payload.Length}B");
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
        Cleanup();
    }

    private void Cleanup()
    {
        lock (_lock)
            CleanupLocked();
    }

    private void CleanupLocked()
    {
        try { if (_rxChar != null) _rxChar.ValueChanged -= OnRxValueChanged; } catch { }
        try { if (_device != null) _device.ConnectionStatusChanged -= OnConnectionStatusChanged; } catch { }
        _rxChar = null;
        _txChar = null;
        try { _service?.Dispose(); } catch { }
        _service = null;
        try { _device?.Dispose(); } catch { }
        _device = null;
        try { _connectCts?.Dispose(); } catch { }
        _connectCts = null;
    }

    private static bool RunSync(Func<Task<bool>> op, int timeoutMs)
    {
        try
        {
            var task = op();
            if (!task.Wait(timeoutMs))
            {
                task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                Log.D("GATT", $"RunSync: Timeout (>{timeoutMs}ms)");
                return false;
            }
            return task.Result;
        }
        catch (Exception ex) { Log.Ex("GATT", "RunSync", ex); return false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Close();
        _disposed = true;
    }
}
