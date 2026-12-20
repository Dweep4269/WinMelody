using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using BudsTrayApp.Core.Providers;

namespace BudsTrayApp.Core.Services;

public class OnePlusProtocolService : IOnePlusProtocolService
{
    private readonly IBluetoothProvider _bluetoothProvider;
    private readonly ILogger<OnePlusProtocolService> _logger;
    private bool _disposed;

    public bool IsAuthenticated { get; private set; }

    public OnePlusProtocolService(IBluetoothProvider bluetoothProvider, ILogger<OnePlusProtocolService> logger)
    {
        _bluetoothProvider = bluetoothProvider;
        _logger = logger;
        _bluetoothProvider.ConnectionStatusChanged += BluetoothProvider_ConnectionStatusChanged;
    }

    private void BluetoothProvider_ConnectionStatusChanged(object? sender, EventArgs e)
    {
        IsAuthenticated = _bluetoothProvider.IsConnected;
    }

    public Task AuthenticateAsync()
    {
        IsAuthenticated = _bluetoothProvider.IsConnected;
        return Task.CompletedTask;
    }

    public async Task ExecuteCommandAsync(BudsCommand command)
    {
        if (!_bluetoothProvider.IsConnected)
        {
            _logger.LogWarning("Cannot execute {Command}: Bluetooth provider is disconnected.", command);
            return;
        }

        _logger.LogDebug("Executing command: {Command}", command);

        switch (command)
        {
            case BudsCommand.AncOn:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktAncMode("Deep"), "ANC ON").ConfigureAwait(false);
                break;
            case BudsCommand.AncOff:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktAncMode("Off"), "ANC OFF").ConfigureAwait(false);
                break;
            case BudsCommand.Transparency:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktAncMode("Transparency"), "TRANSPARENCY").ConfigureAwait(false);
                break;
            case BudsCommand.Battery:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktBattery, "BATTERY QUERY").ConfigureAwait(false);
                break;
            case BudsCommand.DeviceInfo:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildPacket(OppoProtocol.CmdQueryProductId), "PRODUCT ID QUERY").ConfigureAwait(false);
                break;
            case BudsCommand.EqQuery:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktQueryEq, "EQ QUERY").ConfigureAwait(false);
                break;
            case BudsCommand.EqBalanced:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildPacket(OppoProtocol.CmdSetEq, [0x00]), "SET EQ BALANCED").ConfigureAwait(false);
                break;
            case BudsCommand.EqBass:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildPacket(OppoProtocol.CmdSetEq, [0x01]), "SET EQ BASS").ConfigureAwait(false);
                break;
            case BudsCommand.EqSerenade:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildPacket(OppoProtocol.CmdSetEq, [0x02]), "SET EQ SERENADE").ConfigureAwait(false);
                break;
            case BudsCommand.BassWaveQuery:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktBatchQuery, "BATCH QUERY").ConfigureAwait(false);
                break;
            case BudsCommand.BassWaveOn:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildFeaturePacket(OppoProtocol.FeatureSpatial, true), "BASSWAVE ENABLE").ConfigureAwait(false);
                break;
            case BudsCommand.BassWaveOff:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildFeaturePacket(OppoProtocol.FeatureSpatial, false), "BASSWAVE DISABLE").ConfigureAwait(false);
                break;
            case BudsCommand.GameModeOn:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildFeaturePacket(OppoProtocol.FeatureGameMain, true), "GAME MODE ON").ConfigureAwait(false);
                break;
            case BudsCommand.GameModeOff:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.BuildFeaturePacket(OppoProtocol.FeatureGameMain, false), "GAME MODE OFF").ConfigureAwait(false);
                break;
            case BudsCommand.SpatialAudioOff:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktSpatialAudio("Off"), "SPATIAL AUDIO OFF").ConfigureAwait(false);
                break;
            case BudsCommand.SpatialAudioFixed:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktSpatialAudio("Fixed"), "SPATIAL AUDIO FIXED").ConfigureAwait(false);
                break;
            case BudsCommand.SpatialAudioTrack:
                await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktSpatialAudio("Track"), "SPATIAL AUDIO TRACK").ConfigureAwait(false);
                break;
        }
    }

    public async Task ExecuteAdvancedAncModeAsync(string mode)
    {
        if (!_bluetoothProvider.IsConnected) return;
        await _bluetoothProvider.SendPacketAsync(OppoProtocol.PktAncMode(mode), $"ANC {mode}").ConfigureAwait(false);
    }

    public async Task ExecuteBassWaveLevelAsync(int level)
    {
        if (!_bluetoothProvider.IsConnected) return;
        byte lvlByte = (byte)(level & 0xFF);
        byte[] pkt = OppoProtocol.BuildPacket(0x041B, [0xFB, 0x05, lvlByte]);
        await _bluetoothProvider.SendPacketAsync(pkt, $"SET BASSWAVE LEVEL {level}").ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bluetoothProvider.ConnectionStatusChanged -= BluetoothProvider_ConnectionStatusChanged;
    }
}
