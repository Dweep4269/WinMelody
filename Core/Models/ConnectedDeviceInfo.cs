using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// An item in the multi-device connected list (from 0x8112 response).
/// </summary>
public class ConnectedDeviceInfo : INotifyPropertyChanged
{
    public string Address { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public int DeviceType { get; set; }
    public int ConnectionState { get; set; }
    public bool IsAudioActive { get; set; }
    public bool IsMainAudioDevice { get; set; }

    private bool _isCurrentDevice;
    public bool IsCurrentDevice
    {
        get => _isCurrentDevice;
        set { if (_isCurrentDevice != value) { _isCurrentDevice = value; OnChanged(); OnChanged(nameof(DisplayName)); } }
    }

    public string ConnectionStatus => ConnectionState switch
    {
        2 => IsCurrentDevice ? "This Device" : "Connected",
        1 => "Connecting...",
        _ => "Disconnected"
    };

    public string DisplayName => string.IsNullOrEmpty(DeviceName) ? Address : DeviceName;

    internal byte[] RawEntryBytes { get; set; } = Array.Empty<byte>();
    internal byte ElemByte6 { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
