using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading.Tasks;
using BudsTrayApp.Core.Models;
namespace BudsTrayApp.Core.Providers
{
    public interface IBluetoothProvider : IDisposable
    {
        bool IsConnected { get; }
        event EventHandler ConnectionStatusChanged;
        event EventHandler<byte[]> NotificationReceived;

        Task<bool> ConnectAsync(string? deviceId = null);
        Task<List<BluetoothDeviceItem>> GetAvailableDevicesAsync();
        Task DisconnectAsync();
        Task SendPacketAsync(byte[] data, string name);
    }
}
