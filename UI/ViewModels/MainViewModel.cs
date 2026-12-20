using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BudsTrayApp.Core;
using BudsTrayApp.Core.Helpers;
using BudsTrayApp.Core.Models;
using BudsTrayApp.Core.Services;

namespace BudsTrayApp.UI.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    public const string DefaultPlaceholderImage = "pack://application:,,,/Assets/placeholder_earbuds.png";

    private readonly IPodManager _podManager;
    private readonly IEarbudAssetService _assetService;

    [ObservableProperty]
    private ObservableCollection<BluetoothDeviceItem> _availableDevices = [];

    [ObservableProperty]
    private BluetoothDeviceItem? _selectedDevice;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private string _statusText = "Disconnected";

    [ObservableProperty]
    private string _earbudImageUri = DefaultPlaceholderImage;

    [ObservableProperty]
    private int _leftBattery = -1;

    [ObservableProperty]
    private int _rightBattery = -1;

    [ObservableProperty]
    private int _caseBattery = -1;

    [ObservableProperty]
    private byte _currentAncMode;

    [ObservableProperty]
    private string _currentAncModeText = "Off";

    [ObservableProperty]
    private bool _isNoiseCancelActive;

    [ObservableProperty]
    private string _lastUsedNoiseCancelMode = "Max";

    [ObservableProperty]
    private int _currentEqPreset;

    [ObservableProperty]
    private bool _bassWaveEnabled;

    [ObservableProperty]
    private int _bassWaveLevel;

    [ObservableProperty]
    private bool _runAtStartup;

    [ObservableProperty]
    private bool _isGameModeEnabled;

    [ObservableProperty]
    private string _spatialAudioMode = "Off";

    [ObservableProperty]
    private string _wearStateText = "";

    [ObservableProperty]
    private DeviceCapabilities _capabilities = new();

    private CancellationTokenSource? _pollCts;
    private bool _isConnecting;
    private bool _leftWarned;
    private bool _rightWarned;
    private bool _disposed;
    private bool _isSyncingFromState;

    public MainViewModel(IPodManager podManager, IEarbudAssetService assetService)
    {
        _podManager = podManager ?? throw new ArgumentNullException(nameof(podManager));
        _assetService = assetService ?? throw new ArgumentNullException(nameof(assetService));

        AppSettings.Load();
        RunAtStartup = StartupManager.IsRunAtStartup();

        _podManager.StateChanged += OnPodManagerStateChanged;
        _podManager.CommandFailed += OnPodManagerCommandFailed;
        _assetService.AssetReady += OnAssetReady;

        _ = InitializeAsync();
    }

    public async Task InitializeAsync()
    {
        await RefreshDevicesAsync();
    }

    [RelayCommand]
    public async Task RefreshDevicesAsync()
    {
        if (IsScanning) return;
        IsScanning = true;

        try
        {
            var candidates = await Task.Run(() => DeviceDiscovery.ListCandidates());
            
            App.Current.Dispatcher.Invoke(() =>
            {
                var previousSelectedId = SelectedDevice?.Id ?? AppSettings.Current.LastSelectedDeviceId;
                AvailableDevices.Clear();
                BluetoothDeviceItem? toSelect = null;

                foreach (var (addr, name) in candidates)
                {
                    var id = addr.ToString("X12");
                    var item = new BluetoothDeviceItem(id, name, false);
                    AvailableDevices.Add(item);

                    if (id.Equals(previousSelectedId, StringComparison.OrdinalIgnoreCase))
                    {
                        toSelect = item;
                    }
                }

                if (toSelect != null)
                {
                    SelectedDevice = toSelect;
                }
                else if (AvailableDevices.Count > 0)
                {
                    SelectedDevice = AvailableDevices[0];
                }
            });

            // If we are already connected, refresh states
            if (_podManager.IsConnected)
            {
                _podManager.SendBattery();
                _podManager.SendQueryKeyFunction();
            }
            else if (SelectedDevice != null && !_isConnecting)
            {
                _ = ConnectToSelectedDeviceAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Ex("UI", "RefreshDevicesAsync", ex);
        }
        finally
        {
            IsScanning = false;
        }
    }

    partial void OnSelectedDeviceChanged(BluetoothDeviceItem? value)
    {
        if (value != null && !string.IsNullOrEmpty(value.Id))
        {
            Capabilities = DeviceCapabilities.Detect(value.Name);
            AppSettings.Current.LastSelectedDeviceId = value.Id;
            AppSettings.Save();

            if (!_isConnecting)
            {
                _ = ConnectToSelectedDeviceAsync();
            }
        }
    }

    private async Task ConnectToSelectedDeviceAsync()
    {
        if (_isConnecting) return;
        _isConnecting = true;

        try
        {
            StopPolling();
            _podManager.Disconnect();

            App.Current.Dispatcher.Invoke(() =>
            {
                StatusText = "Connecting...";
            });

            await _podManager.ConnectAsync();

            if (_podManager.IsConnected)
            {
                _pollCts = new CancellationTokenSource();
                _ = _podManager.PollAsync(_pollCts.Token);

                // Show connected toast
                var name = SelectedDevice?.Name ?? _podManager.Caps.ModelName;
                _ = ToastWindow.ShowConnectedAsync(name, LeftBattery, RightBattery, CaseBattery);
            }
            else
            {
                App.Current.Dispatcher.Invoke(() =>
                {
                    StatusText = "Disconnected";
                    IsConnected = false;
                });
            }
        }
        catch (Exception ex)
        {
            Log.Ex("UI", "ConnectToSelectedDeviceAsync", ex);
        }
        finally
        {
            _isConnecting = false;
        }
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    private void OnPodManagerStateChanged()
    {
        App.Current?.Dispatcher?.Invoke(() =>
        {
            try
            {
                _isSyncingFromState = true;

                IsConnected = _podManager.IsConnected;
                StatusText = IsConnected ? "Connected" : "Disconnected";
                Capabilities = _podManager.Caps;

                if (!IsConnected)
                {
                    WearStateText = "";
                    LeftBattery = -1;
                    RightBattery = -1;
                    // Note: CaseBattery is preserved unless switching to a different device
                    return;
                }

                // Battery levels
                if (_podManager.State.Battery.TryGetValue("L", out var l) && l.HasValue && l.Value.Level > 0)
                {
                    LeftBattery = l.Value.Level;
                }
                else if (!l.HasValue)
                {
                    LeftBattery = -1;
                }

                if (_podManager.State.Battery.TryGetValue("R", out var r) && r.HasValue && r.Value.Level > 0)
                {
                    RightBattery = r.Value.Level;
                }
                else if (!r.HasValue)
                {
                    RightBattery = -1;
                }

                // Case Battery: Only update when reported > 0 to preserve last known level
                if (_podManager.State.Battery.TryGetValue("C", out var c) && c.HasValue && c.Value.Level > 0)
                {
                    CaseBattery = c.Value.Level;
                }

                // Low battery notifications
                if (LeftBattery > 0 && LeftBattery <= 15 && !_leftWarned)
                {
                    ToastHelper.ShowBatteryWarning("Left", LeftBattery);
                    _leftWarned = true;
                }
                else if (LeftBattery > 15) _leftWarned = false;

                if (RightBattery > 0 && RightBattery <= 15 && !_rightWarned)
                {
                    ToastHelper.ShowBatteryWarning("Right", RightBattery);
                    _rightWarned = true;
                }
                else if (RightBattery > 15) _rightWarned = false;

                // Live Wear Detection
                var wL = FormatWearStatus(_podManager.State.WearingL);
                var wR = FormatWearStatus(_podManager.State.WearingR);
                if (string.IsNullOrEmpty(wL) && string.IsNullOrEmpty(wR))
                {
                    WearStateText = "";
                }
                else
                {
                    WearStateText = $"Left: {(string.IsNullOrEmpty(wL) ? "Unknown" : wL)}  •  Right: {(string.IsNullOrEmpty(wR) ? "Unknown" : wR)}";
                }

                // Live ANC Mode Updates
                var rawAnc = _podManager.State.AncMode;
                UpdateAncUI(rawAnc);

                // EQ Preset
                if (!string.IsNullOrEmpty(_podManager.State.EqPreset))
                {
                    CurrentEqPreset = _podManager.State.EqPreset switch
                    {
                        "Balanced" or "0" => 0,
                        "Bass" or "Bold" or "1" => 1,
                        "Serenade" or "Clear" or "2" => 2,
                        _ => CurrentEqPreset
                    };
                }

                // Feature switches
                IsGameModeEnabled = _podManager.State.GameMode;
                SpatialAudioMode = _podManager.State.SpatialMode ?? (_podManager.State.SpatialSound ? "Fixed" : "Off");
                BassWaveEnabled = _podManager.State.BassEngine;

                // Earbud Image
                UpdateEarbudImage();
            }
            finally
            {
                _isSyncingFromState = false;
            }
        });
    }

    private void UpdateEarbudImage()
    {
        var pid = Capabilities.ModelId;
        var color = Capabilities.ColorId;

        if (string.IsNullOrEmpty(pid))
        {
            EarbudImageUri = DefaultPlaceholderImage;
            return;
        }

        var localImage = _assetService.GetLocalHeroImagePath(pid, color);
        if (!string.IsNullOrEmpty(localImage) && System.IO.File.Exists(localImage))
        {
            EarbudImageUri = localImage;
        }
        else
        {
            EarbudImageUri = DefaultPlaceholderImage;
            _ = _assetService.EnsureHeroImageAsync(pid, color);
        }
    }

    private void OnAssetReady(string pid, string colorId, string heroPath)
    {
        App.Current?.Dispatcher?.Invoke(() =>
        {
            if (Capabilities.ModelId.Equals(pid, StringComparison.OrdinalIgnoreCase))
            {
                EarbudImageUri = heroPath;
            }
        });
    }

    private static string FormatWearStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        return raw switch
        {
            "In Ear" or "Wearing" or "in ear" or "wearing" => "In Ear",
            "Taken off" or "Removed" or "taken off" or "removed" or "Out of Ear" => "Out of Ear",
            "In Case" or "In case" or "in case" => "In Case",
            "Disconnected" or "disconnected" => "Disconnected",
            _ => raw
        };
    }

    private void UpdateAncUI(string protocolName)
    {
        if (string.IsNullOrWhiteSpace(protocolName)) return;

        CurrentAncModeText = protocolName switch
        {
            "Smart" => "Auto",
            "Deep" => "Max",
            "Off" => "Off",
            "Transparency" => "Transparency",
            _ => protocolName
        };

        IsNoiseCancelActive = CurrentAncModeText switch
        {
            "Auto" or "Max" or "Medium" or "Light" or "NC" or "NoiseCancel" => true,
            _ => false
        };

        if (IsNoiseCancelActive)
        {
            LastUsedNoiseCancelMode = CurrentAncModeText;
        }
    }

    private void OnPodManagerCommandFailed(string message)
    {
        Log.D("UI", $"Command failed notification: {message}");
    }

    partial void OnRunAtStartupChanged(bool value)
    {
        StartupManager.SetRunAtStartup(value);
    }

    partial void OnSpatialAudioModeChanged(string value)
    {
        if (_isSyncingFromState || !IsConnected) return;
        _podManager.SendSpatialAudio(value);
    }

    partial void OnIsGameModeEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !IsConnected) return;
        _podManager.SendGameMode(value);
    }

    partial void OnBassWaveEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !IsConnected) return;
        _podManager.SendBassEngine(value);
    }

    [RelayCommand]
    public void SetAdvancedAncMode(string mode)
    {
        if (!IsConnected) return;

        string friendlyMode = mode switch
        {
            "Smart" => "Auto",
            "Deep" => "Max",
            _ => mode
        };
        CurrentAncModeText = friendlyMode;
        IsNoiseCancelActive = CurrentAncModeText switch
        {
            "Auto" or "Max" or "Medium" or "Light" => true,
            _ => false
        };
        if (IsNoiseCancelActive) LastUsedNoiseCancelMode = CurrentAncModeText;

        string protocolMode = mode switch
        {
            "Auto" => "Smart",
            "Max" => "Deep",
            _ => mode
        };
        _podManager.SendAnc(protocolMode);
    }

    [RelayCommand]
    public void SetBaseAncMode(string mode)
    {
        if (!IsConnected) return;

        if (mode == "NoiseCancel")
        {
            SetAdvancedAncMode(LastUsedNoiseCancelMode);
        }
        else
        {
            SetAdvancedAncMode(mode);
        }
    }

    [RelayCommand]
    public void SetDetailAncMode(string mode)
    {
        if (!IsConnected) return;
        LastUsedNoiseCancelMode = mode;
        SetAdvancedAncMode(mode);
    }

    [RelayCommand]
    public void SetEqPreset(int presetIndex)
    {
        if (_isSyncingFromState || !IsConnected) return;
        CurrentEqPreset = presetIndex;
        string presetName = presetIndex switch
        {
            0 => "Balanced",
            1 => "Bass",
            2 => "Serenade",
            _ => "Balanced"
        };
        _podManager.SendEq(presetName);
    }

    [RelayCommand]
    public void ChangeBassWaveLevel(int level)
    {
        if (!IsConnected) return;
        BassWaveLevel = level;
        _podManager.SendBassEngine(level > 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopPolling();
        _podManager.StateChanged -= OnPodManagerStateChanged;
        _podManager.CommandFailed -= OnPodManagerCommandFailed;
        _assetService.AssetReady -= OnAssetReady;
    }
}
