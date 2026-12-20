using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using BudsTrayApp.Core.Models;
using BudsTrayApp.Core.Services;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
using Windows.Devices.Enumeration;

namespace BudsTrayApp.Core.Providers;

public class BluetoothProvider : IBluetoothProvider
{
    private readonly ILogger<BluetoothProvider> _logger;
    private StreamSocket? _socket;
    private DataWriter? _writer;
    private DataReader? _reader;
    private CancellationTokenSource? _readCts;
    private Task? _readLoop;
    private volatile bool _isConnecting;
    private readonly object _sendLock = new();
    private bool _disposed;

    public event EventHandler? ConnectionStatusChanged;
    public event EventHandler<byte[]>? NotificationReceived;

    public bool IsConnected => _socket != null;

    public BluetoothProvider(ILogger<BluetoothProvider> logger)
    {
        _logger = logger;
    }

    public static ulong ParseMac(string mac)
    {
        var hex = mac.Replace(":", "").Replace("-", "").Trim();
        return Convert.ToUInt64(hex, 16);
    }

    public async Task<List<BluetoothDeviceItem>> GetAvailableDevicesAsync()
    {
        var devices = new List<BluetoothDeviceItem>();
        try
        {
            string selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            var diCollection = await DeviceInformation.FindAllAsync(selector);

            string[] keywords = { "oneplus", "buds", "oppo", "enco", "realme", "nord" };
            string[] excludeKeywords = { "redmi", "galaxy", "airpods" };

            foreach (var di in diCollection)
            {
                string nameLower = di.Name.ToLowerInvariant();
                bool matchesInclude = keywords.Any(k => nameLower.Contains(k));
                bool matchesExclude = excludeKeywords.Any(k => nameLower.Contains(k));

                if (matchesInclude && !matchesExclude)
                {
                    try
                    {
                        var dev = await BluetoothDevice.FromIdAsync(di.Id);
                        if (dev != null && dev.BluetoothAddress != 0)
                        {
                            string macStr = string.Join(":", Enumerable.Range(0, 6)
                                .Select(i => (dev.BluetoothAddress >> ((5 - i) * 8) & 0xFF).ToString("X2")));

                            if (!devices.Any(d => d.Id == macStr))
                            {
                                devices.Add(new BluetoothDeviceItem(macStr, di.Name, false));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to inspect device {Name}", di.Name);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetAvailableDevicesAsync error");
        }
        return devices;
    }

    public async Task<bool> ConnectAsync(string? deviceId = null)
    {
        if (_isConnecting) return false;
        _isConnecting = true;

        try
        {
            if (string.IsNullOrEmpty(deviceId))
            {
                var devices = await GetAvailableDevicesAsync().ConfigureAwait(false);
                deviceId = devices.FirstOrDefault()?.Id;
            }

            if (string.IsNullOrEmpty(deviceId)) return false;

            await DisconnectAsync().ConfigureAwait(false);

            ulong mac = ParseMac(deviceId);
            _logger.LogInformation("Connecting to MAC {Mac:X12}", mac);

            var dev = await BluetoothDevice.FromBluetoothAddressAsync(mac);
            if (dev == null)
            {
                _logger.LogWarning("Failed to find BluetoothDevice for MAC {Mac:X12}", mac);
                return false;
            }

            var serviceId = RfcommServiceId.FromUuid(OppoProtocol.OppoSppUuid);
            var rfcommResult = await dev.GetRfcommServicesForIdAsync(serviceId, BluetoothCacheMode.Uncached);

            RfcommDeviceService? service = null;
            if (rfcommResult.Services.Count > 0)
            {
                service = rfcommResult.Services[0];
            }
            else
            {
                _logger.LogWarning("OPPO SPP service UUID not found, trying all services...");
                var allServicesResult = await dev.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
                foreach (var s in allServicesResult.Services)
                {
                    _logger.LogDebug("Found RFCOMM Service: {Uuid}", s.ServiceId.Uuid);
                    // Often SPP services on some buds might use generic SerialPort UUID (00001101-0000-1000-8000-00805F9B34FB)
                    if (s.ServiceId.Uuid == Guid.Parse("00001101-0000-1000-8000-00805F9B34FB"))
                    {
                        service = s;
                        break;
                    }
                }
            }

            if (service == null)
            {
                _logger.LogWarning("No suitable RFCOMM service found for device {DeviceId}", deviceId);
                return false;
            }

            _logger.LogInformation("Found service {Uuid}. Connecting StreamSocket...", service.ServiceId.Uuid);
            var socket = new StreamSocket();
            await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName);

            _socket = socket;
            _writer = new DataWriter(_socket.OutputStream);
            _reader = new DataReader(_socket.InputStream) { InputStreamOptions = InputStreamOptions.Partial };

            _logger.LogInformation("StreamSocket connected successfully.");
            ConnectionStatusChanged?.Invoke(this, EventArgs.Empty);

            StartReadLoop();

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(200);
                    await SendPacketAsync(OppoProtocol.BuildPacket(OppoProtocol.CmdQueryProductId), "QUERY PRODUCT ID").ConfigureAwait(false);
                    await Task.Delay(120).ConfigureAwait(false);
                    await SendPacketAsync(OppoProtocol.PktBatchQuery, "BATCH QUERY").ConfigureAwait(false);
                    await Task.Delay(80).ConfigureAwait(false);
                    await SendPacketAsync(OppoProtocol.PktBattery, "BATTERY QUERY").ConfigureAwait(false);
                    await Task.Delay(80).ConfigureAwait(false);
                    await SendPacketAsync(OppoProtocol.BuildPacket(OppoProtocol.CmdQueryVersion), "VERSION QUERY").ConfigureAwait(false);
                    await Task.Delay(80).ConfigureAwait(false);
                    await SendPacketAsync(OppoProtocol.PktQueryAnc, "ANC QUERY").ConfigureAwait(false);
                    await Task.Delay(80).ConfigureAwait(false);
                    await SendPacketAsync(OppoProtocol.PktQueryEq, "EQ QUERY").ConfigureAwait(false);
                    await Task.Delay(80).ConfigureAwait(false);
                    await SendPacketAsync(OppoProtocol.PktRegisterNotify, "REGISTER BATTERY NOTIFY").ConfigureAwait(false);
                    await Task.Delay(80).ConfigureAwait(false);
                    byte[] wearRegister = OppoProtocol.BuildPacket(OppoProtocol.CmdRegisterNotify, new byte[] { 0x01, 0x01, 0x02, 0x01 });
                    await SendPacketAsync(wearRegister, "REGISTER WEAR NOTIFY").ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during initial handshake sequence: {Msg}", ex.Message);
                }
            });

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ConnectAsync failed: {Message}", ex.Message);
            return false;
        }
        finally
        {
            _isConnecting = false;
        }
    }

    private void StartReadLoop()
    {
        _readCts = new CancellationTokenSource();
        var ct = _readCts.Token;
        _readLoop = Task.Run(() => ReadLoopAsync(ct), ct);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var reader = _reader;
        if (reader == null) return;
        var framer = new List<byte>();

        try
        {
            while (!ct.IsCancellationRequested)
            {
                uint got = await reader.LoadAsync(512).AsTask(ct);
                if (got == 0)
                {
                    _logger.LogWarning("Remote closed connection (load=0)");
                    break;
                }

                var chunk = new byte[got];
                reader.ReadBytes(chunk);

                for (int i = 0; i < chunk.Length; i++)
                {
                    framer.Add(chunk[i]);
                }

                while (framer.Count >= 9)
                {
                    int firstHeaderIndex = framer.IndexOf(0xAA);
                    if (firstHeaderIndex < 0)
                    {
                        framer.Clear();
                        break;
                    }

                    if (firstHeaderIndex > 0)
                    {
                        framer.RemoveRange(0, firstHeaderIndex);
                    }

                    if (framer.Count < 2) break;

                    int totalLen = framer[1];
                    int frameLen = totalLen + 2;

                    if (totalLen < 7 || frameLen > 512)
                    {
                        framer.RemoveAt(0);
                        continue;
                    }

                    if (framer.Count < frameLen) break;

                    var frame = framer.GetRange(0, frameLen).ToArray();
                    framer.RemoveRange(0, frameLen);

                    NotificationReceived?.Invoke(this, frame);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
                _logger.LogError(ex, "ReadLoop error");
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("ReadLoop exited unexpectedly. Firing disconnect.");
                _ = DisconnectAsync();
            }
        }
    }

    public async Task SendPacketAsync(byte[] data, string name)
    {
        var writer = _writer;
        if (writer == null)
        {
            _logger.LogWarning("Cannot send packet {Name}, socket is disconnected.", name);
            return;
        }

        try
        {
            _logger.LogDebug("Sending {Name}", name);
            lock (_sendLock)
            {
                writer.WriteBytes(data);
            }
            await writer.StoreAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[!] Send exception: {Message}", ex.Message);
            _ = DisconnectAsync();
        }
    }

    public Task DisconnectAsync()
    {
        try { _readCts?.Cancel(); } catch { }
        try { _writer?.DetachStream(); _writer?.Dispose(); } catch { }
        try { _reader?.DetachStream(); _reader?.Dispose(); } catch { }
        try { _socket?.Dispose(); } catch { }

        _writer = null;
        _reader = null;
        _socket = null;
        _readCts = null;

        ConnectionStatusChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ = DisconnectAsync();
    }
}
