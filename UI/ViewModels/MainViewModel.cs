using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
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

public enum ConnectionState
{
    Disconnected,
    NoDevice,
    Scanning,
    Connecting,
    Connected,
    Error,
}

public partial class MainViewModel : ObservableObject, IDisposable
{
    public const string DefaultPlaceholderImage = "pack://application:,,,/Assets/placeholder_earbuds.png";
    public const string UnknownBatteryText = "—";
    private const int ErrorAutoDismissSeconds = 8;

    private readonly IPodManager _podManager;
    private readonly IEarbudAssetService _assetService;

    private int _connectInProgress;
    private string _capabilitySignature = "";
    private string _lastSelectedDeviceId = "";
    private string _connectedAddressId = "";
    private string _lastArtworkKey = "";
    private bool _leftWarned;
    private bool _rightWarned;
    private bool _disposed;
    private bool _isSyncingFromState;
    private bool _suppressAutoConnect;
    private bool _pendingConnectToast;
    private string _pendingConnectToastName = "";
    private CancellationTokenSource? _pollCts;
    private CancellationTokenSource? _errorDismissCts;

    [ObservableProperty]
    private ObservableCollection<BluetoothDeviceItem> _availableDevices = [];

    [ObservableProperty]
    private BluetoothDeviceItem? _selectedDevice;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isConnecting;

    [ObservableProperty]
    private ConnectionState _connectionState = ConnectionState.Disconnected;

    [ObservableProperty]
    private string _statusText = "Disconnected";

    [ObservableProperty]
    private string _errorMessage = "";

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _earbudImageUri = DefaultPlaceholderImage;

    [ObservableProperty]
    private bool _isPlaceholderArtwork = true;

    [ObservableProperty]
    private bool _isLoadingArtwork;

    [ObservableProperty]
    private int _leftBattery = -1;

    [ObservableProperty]
    private int _rightBattery = -1;

    [ObservableProperty]
    private int _caseBattery = -1;

    [ObservableProperty]
    private string _currentAncModeText = "Off";

    [ObservableProperty]
    private bool _isNoiseCancelActive;

    [ObservableProperty]
    private string _lastUsedNoiseCancelMode = "Max";

    [ObservableProperty]
    private EqPresetOption? _selectedEqPreset;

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
    private bool _spatialSoundEnabled;

    [ObservableProperty]
    private bool _isDualDeviceEnabled;

    [ObservableProperty]
    private bool _isWearDetectionEnabled;

    [ObservableProperty]
    private bool _isFindingDevice;

    [ObservableProperty]
    private string _wearStateText = "";

    [ObservableProperty]
    private string _firmwareVersionText = "Not reported";

    [ObservableProperty]
    private string _deviceTitle = "WinMelody";

    [ObservableProperty]
    private string _modelDetailsText = "";

    [ObservableProperty]
    private DeviceCapabilities _capabilities = new();

    // Capability-gated UI visibility flags (recomputed whenever capabilities change).
    [ObservableProperty]
    private bool _showAnc;

    [ObservableProperty]
    private bool _showEq;

    [ObservableProperty]
    private bool _showSpatialAudio;

    [ObservableProperty]
    private bool _showSpatialSound;

    [ObservableProperty]
    private bool _showBassEngine;

    [ObservableProperty]
    private bool _showGameMode;

    [ObservableProperty]
    private bool _showDualDevice;

    [ObservableProperty]
    private bool _showDualDeviceManage;

    [ObservableProperty]
    private bool _showTouchControls;

    [ObservableProperty]
    private bool _showWearDetection;

    [ObservableProperty]
    private bool _showFindDevice;

    [ObservableProperty]
    private bool _showDeviceInfo = true;

    [ObservableProperty]
    private bool _showMinimalDeviceState;

    [ObservableProperty]
    private bool _hasAncSubModes;

    [ObservableProperty]
    private string _ancSubModeHeader = "";

    [ObservableProperty]
    private bool _hasTouchControlSummaries;

    public ObservableCollection<AncModeOption> AncGroups { get; } = new();
    public ObservableCollection<AncModeOption> ActiveAncChildren { get; } = new();
    public ObservableCollection<EqPresetOption> EqPresets { get; } = new();
    public ObservableCollection<string> TouchControlSummaries { get; } = new();

    public string LeftBatteryText => FormatBattery(LeftBattery);
    public string RightBatteryText => FormatBattery(RightBattery);
    public string CaseBatteryText => FormatBattery(CaseBattery);
    public int LeftBatteryProgress => BatteryProgress(LeftBattery);
    public int RightBatteryProgress => BatteryProgress(RightBattery);
    public int CaseBatteryProgress => BatteryProgress(CaseBattery);
    public bool HasLeftBattery => LeftBattery >= 0;
    public bool HasRightBattery => RightBattery >= 0;
    public bool HasCaseBattery => CaseBattery >= 0;
    public bool HasWearStateText => !string.IsNullOrEmpty(WearStateText);
    public string ArtworkBadgeText => IsLoadingArtwork ? "Loading artwork…" : "Placeholder artwork";

    public bool IsBusy => IsScanning || IsConnecting;
    public bool CanControlDevice => IsConnected && !IsConnecting;
    public bool HasDevices => AvailableDevices.Count > 0;
    public bool ShowDeviceContent => IsConnected || SelectedDevice != null;
    public bool ShowScanningState => !ShowDeviceContent && IsScanning;
    public bool ShowEmptyState => !ShowDeviceContent && !IsScanning && !IsConnecting;
    public bool ShowConnectionError => ConnectionState == ConnectionState.Error && !IsConnected && SelectedDevice != null;
    public bool ShowDisconnectedHint => !IsConnected;

    public MainViewModel(IPodManager podManager, IEarbudAssetService assetService)
    {
        _podManager = podManager ?? throw new ArgumentNullException(nameof(podManager));
        _assetService = assetService ?? throw new ArgumentNullException(nameof(assetService));

        AppSettings.Load();
        _runAtStartup = StartupManager.IsRunAtStartup();

        _podManager.StateChanged += OnPodManagerStateChanged;
        _podManager.CommandFailed += OnPodManagerCommandFailed;
        _assetService.AssetReady += OnAssetReady;

        RefreshCapabilitySections(force: true);
        _ = SafeFireAndForgetAsync(InitializeAsync, nameof(InitializeAsync));
    }

    public async Task InitializeAsync()
    {
        await RefreshDevicesAsync();
    }

    // ------------------------------------------------------------------
    // Connection / discovery flow
    // ------------------------------------------------------------------

    [RelayCommand]
    public async Task RefreshDevicesAsync()
    {
        if (IsScanning) return;
        await OnUiAsync(() =>
        {
            IsScanning = true;
            if (!_podManager.IsConnected && !IsConnecting)
                SetConnectionState(ConnectionState.Scanning, "Scanning for devices…");
            NotifyUiStateProperties();
        });

        try
        {
            var candidates = await Task.Run(() => DeviceDiscovery.ListCandidates());

            await OnUiAsync(() =>
            {
                var previousSelectedId = SelectedDevice?.Id ?? AppSettings.Current.LastSelectedDeviceId;
                _suppressAutoConnect = true;
                try
                {
                    AvailableDevices.Clear();
                    BluetoothDeviceItem? toSelect = null;

                    foreach (var (addr, name) in candidates)
                    {
                        var id = addr.ToString("X12");
                        var item = new BluetoothDeviceItem(id, name, false);
                        AvailableDevices.Add(item);
                        if (id.Equals(previousSelectedId, StringComparison.OrdinalIgnoreCase))
                            toSelect = item;
                    }

                    if (toSelect != null)
                        SelectedDevice = toSelect;
                    else if (AvailableDevices.Count > 0)
                        SelectedDevice = AvailableDevices[0];
                    else if (!_podManager.IsConnected && !IsConnecting)
                        SelectedDevice = null;
                }
                finally
                {
                    _suppressAutoConnect = false;
                }
                NotifyUiStateProperties();
            });

            if (_podManager.IsConnected)
            {
                _podManager.SendBattery();
                _podManager.SendQueryKeyFunction();
                return;
            }

            bool shouldConnect = false;
            await OnUiAsync(() =>
            {
                if (AvailableDevices.Count == 0)
                {
                    SetConnectionState(ConnectionState.NoDevice, "No devices found");
                    shouldConnect = false;
                }
                else if (SelectedDevice != null && !IsConnecting)
                {
                    shouldConnect = true;
                }
                NotifyUiStateProperties();
            });

            if (shouldConnect)
                await ConnectToSelectedDeviceAsync();
        }
        catch (Exception ex)
        {
            Log.Ex("UI", "RefreshDevicesAsync", ex);
            await OnUiAsync(() =>
            {
                if (!_podManager.IsConnected && ConnectionState == ConnectionState.Scanning)
                    SetConnectionState(ConnectionState.Error, "Scan failed");
                ShowError($"Device scan failed: {ex.Message}");
                NotifyUiStateProperties();
            });
        }
        finally
        {
            await OnUiAsync(() =>
            {
                IsScanning = false;
                NotifyUiStateProperties();
            });
        }
    }

    partial void OnSelectedDeviceChanged(BluetoothDeviceItem? value)
    {
        if (value == null)
        {
            DeviceTitle = "WinMelody";
            NotifyUiStateProperties();
            return;
        }

        if (!string.IsNullOrEmpty(value.Id))
        {
            bool deviceChanged = !string.Equals(value.Id, _lastSelectedDeviceId, StringComparison.OrdinalIgnoreCase);
            _lastSelectedDeviceId = value.Id;

            if (deviceChanged && !IsConnected)
            {
                LeftBattery = -1;
                RightBattery = -1;
                CaseBattery = -1;
                WearStateText = "";
                FirmwareVersionText = "Not reported";
            }

            Capabilities = DeviceCapabilities.Detect(value.Name);
            UpdateDeviceTitle();
            AppSettings.Current.LastSelectedDeviceId = value.Id;
            AppSettings.Save();

            if (!_suppressAutoConnect && !IsConnecting &&
                (!_podManager.IsConnected ||
                 !string.Equals(value.Id, _connectedAddressId, StringComparison.OrdinalIgnoreCase)))
            {
                _ = SafeFireAndForgetAsync(ConnectToSelectedDeviceAsync, nameof(ConnectToSelectedDeviceAsync));
            }
        }
        NotifyUiStateProperties();
    }

    [RelayCommand]
    private Task RetryConnectAsync() => ConnectToSelectedDeviceAsync();

    private async Task ConnectToSelectedDeviceAsync()
    {
        if (Interlocked.Exchange(ref _connectInProgress, 1) == 1) return;

        _connectedAddressId = "";
        await OnUiAsync(() =>
        {
            IsConnecting = true;
            ClearError();
            _pendingConnectToast = false;
            IsFindingDevice = false;
            IsConnected = false;
            LeftBattery = -1;
            RightBattery = -1;
            CaseBattery = -1;
            WearStateText = "";
            FirmwareVersionText = "Not reported";
            ApplyAncSelectionState("");
            ApplyEqSelectionFromState(null);
            SetConnectionState(ConnectionState.Connecting, "Connecting…");
            NotifyUiStateProperties();
        });

        try
        {
            StopPolling();
            _podManager.Disconnect();

            await _podManager.ConnectAsync();
            bool connected = _podManager.IsConnected;

            await OnUiAsync(() =>
            {
                if (connected)
                {
                    IsConnected = true;
                    _connectedAddressId = SelectedDevice?.Id ?? "";
                    SetConnectionState(ConnectionState.Connected, "Connected");
                    ClearError();

                    var cts = new CancellationTokenSource();
                    _pollCts = cts;
                    _ = SafeFireAndForgetAsync(() => _podManager.PollAsync(cts.Token), "PollAsync");

                    var name = DeviceTitle == "WinMelody" ? "Earbuds" : DeviceTitle;
                    string? imageUri = EarbudImageUri;
                    if (LeftBattery >= 0 || RightBattery >= 0 || CaseBattery >= 0)
                    {
                        int left = LeftBattery, right = RightBattery, caseBattery = CaseBattery;
                        _ = SafeFireAndForgetAsync(
                            () => ToastWindow.ShowConnectedAsync(name, left, right, caseBattery, imageUri),
                            nameof(ToastWindow.ShowConnectedAsync));
                    }
                    else
                    {
                        _pendingConnectToast = true;
                        _pendingConnectToastName = name;
                    }
                }
                else
                {
                    IsConnected = false;
                    SetConnectionState(ConnectionState.Error, "Connection failed");
                    var reason = _podManager.LastError;
                    var name = SelectedDevice?.Name ?? "the selected device";
                    ShowError(string.IsNullOrWhiteSpace(reason)
                        ? $"Could not connect to {name}."
                        : reason!);
                }
                NotifyUiStateProperties();
            });

            if (!connected)
                Log.D("UI", $"ConnectToSelectedDeviceAsync: failed ({_podManager.LastError ?? "unknown"})");
        }
        catch (Exception ex)
        {
            Log.Ex("UI", "ConnectToSelectedDeviceAsync", ex);
            await OnUiAsync(() =>
            {
                IsConnected = _podManager.IsConnected;
                SetConnectionState(ConnectionState.Error, "Connection failed");
                ShowError($"Connection error: {ex.Message}");
                NotifyUiStateProperties();
            });
        }
        finally
        {
            Interlocked.Exchange(ref _connectInProgress, 0);
            await OnUiAsync(() =>
            {
                IsConnecting = false;
                NotifyUiStateProperties();
            });
        }
    }

    private void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    // ------------------------------------------------------------------
    // State synchronisation
    // ------------------------------------------------------------------

    private void OnPodManagerStateChanged()
    {
        PostToUi(() =>
        {
            try
            {
                _isSyncingFromState = true;
                bool wasConnected = IsConnected;
                bool nowConnected = _podManager.IsConnected;
                IsConnected = nowConnected;

                Capabilities = _podManager.Caps;
                RefreshCapabilitySections();

                if (!nowConnected)
                {
                    WearStateText = "";
                    LeftBattery = -1;
                    RightBattery = -1;
                    IsFindingDevice = false;
                    FirmwareVersionText = "Not reported";

                    if (IsConnecting)
                    {
                        if (ConnectionState != ConnectionState.Connecting)
                            SetConnectionState(ConnectionState.Connecting, "Connecting…");
                        UpdateDeviceInfo();
                        NotifyUiStateProperties();
                        return;
                    }

                    _pendingConnectToast = false;
                    _connectedAddressId = "";
                    _leftWarned = false;
                    _rightWarned = false;

                    if (wasConnected)
                    {
                        StopPolling();
                        SetConnectionState(ConnectionState.Disconnected, "Disconnected");
                        ApplyAncSelectionState("");
                        ApplyEqSelectionFromState(null);
                        UpdateDeviceInfo();
                        var title = DeviceTitle;
                        _ = SafeFireAndForgetAsync(() => ToastWindow.ShowDisconnectedAsync(title),
                            nameof(ToastWindow.ShowDisconnectedAsync));
                    }
                    else if (ConnectionState is not (ConnectionState.Error or ConnectionState.NoDevice or ConnectionState.Scanning or ConnectionState.Connecting))
                    {
                        SetConnectionState(ConnectionState.Disconnected, "Disconnected");
                        ApplyAncSelectionState("");
                        ApplyEqSelectionFromState(null);
                        UpdateDeviceInfo();
                    }
                    NotifyUiStateProperties();
                    return;
                }

                if (!IsConnecting)
                    SetConnectionState(ConnectionState.Connected, "Connected");

                if (!wasConnected && !IsConnecting)
                    ClearError();

                var state = _podManager.State;

                // Battery levels
                var battery = state.Battery;
                if (battery.TryGetValue("L", out var l) && l.HasValue && l.Value.Level > 0)
                    LeftBattery = l.Value.Level;
                else if (!l.HasValue)
                    LeftBattery = -1;

                if (battery.TryGetValue("R", out var r) && r.HasValue && r.Value.Level > 0)
                    RightBattery = r.Value.Level;
                else if (!r.HasValue)
                    RightBattery = -1;

                // Case battery is only reported while the lid is open / on first report; preserve last known level.
                if (battery.TryGetValue("C", out var c) && c.HasValue && c.Value.Level > 0)
                    CaseBattery = c.Value.Level;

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

                // Live wear detection
                var wL = FormatWearStatus(state.WearingL);
                var wR = FormatWearStatus(state.WearingR);
                WearStateText = string.IsNullOrEmpty(wL) && string.IsNullOrEmpty(wR)
                    ? ""
                    : $"Left: {(string.IsNullOrEmpty(wL) ? "Unknown" : wL)}  •  Right: {(string.IsNullOrEmpty(wR) ? "Unknown" : wR)}";

                // ANC state
                if (!string.IsNullOrWhiteSpace(state.AncMode) && state.AncMode != "?")
                {
                    UpdateAncUI(state.AncMode);
                }
                else
                {
                    ApplyAncSelectionState("");
                }

                // EQ preset (match by label or protocol index against the active catalog list)
                ApplyEqSelectionFromState(state.EqPreset);

                // Feature switches (capability-gated, synced from device state)
                IsGameModeEnabled = (ShowGameMode) && state.GameMode;
                if (ShowSpatialAudio)
                    SpatialAudioMode = string.IsNullOrWhiteSpace(state.SpatialMode) ? "Off" : state.SpatialMode;
                else
                    SpatialAudioMode = "Off";
                SpatialSoundEnabled = ShowSpatialSound && state.SpatialSound;
                BassWaveEnabled = Capabilities.HasBassEngine && state.BassEngine;
                IsDualDeviceEnabled = Capabilities.HasDualDevice && state.DualDevice;
                IsWearDetectionEnabled = Capabilities.HasWearDetection && state.WearDetection;

                FirmwareVersionText = string.IsNullOrWhiteSpace(state.FirmwareVersion)
                    ? "Not reported"
                    : state.FirmwareVersion;

                UpdateTouchControlSummaries(state.KeyFunctions);
                UpdateDeviceInfo();
                UpdateEarbudImage();

                // A connect toast is deferred until the first battery report arrives (otherwise it shows em dashes).
                if (_pendingConnectToast && (LeftBattery >= 0 || RightBattery >= 0 || CaseBattery >= 0))
                {
                    _pendingConnectToast = false;
                    var pendingName = _pendingConnectToastName;
                    int left = LeftBattery, right = RightBattery, caseBattery = CaseBattery;
                    string? imageUri = EarbudImageUri;
                    _ = SafeFireAndForgetAsync(
                        () => ToastWindow.ShowConnectedAsync(pendingName, left, right, caseBattery, imageUri),
                        nameof(ToastWindow.ShowConnectedAsync));
                }
            }
            catch (Exception ex)
            {
                Log.Ex("UI", "OnPodManagerStateChanged", ex);
            }
            finally
            {
                _isSyncingFromState = false;
            }
        }, nameof(OnPodManagerStateChanged));
    }

    // ------------------------------------------------------------------
    // Capability sections / selections
    // ------------------------------------------------------------------

    partial void OnCapabilitiesChanged(DeviceCapabilities value)
    {
        RefreshCapabilitySections();
        UpdateDeviceTitle();
        if (!IsConnected)
        {
            EarbudImageUri = DefaultPlaceholderImage;
            IsPlaceholderArtwork = true;
            IsLoadingArtwork = false;
            _lastArtworkKey = "";
        }
        NotifyUiStateProperties();
    }

    private void RefreshCapabilitySections(bool force = false)
    {
        var sections = CapabilityPresentation.Build(Capabilities);
        if (!force && string.Equals(sections.Signature, _capabilitySignature, StringComparison.Ordinal))
        {
            RefreshSelectionStateFromDevice();
            return;
        }

        _capabilitySignature = sections.Signature;

        AncGroups.Clear();
        foreach (var group in sections.AncGroups)
            AncGroups.Add(group);

        EqPresets.Clear();
        foreach (var preset in sections.EqPresets)
            EqPresets.Add(preset);

        ShowAnc = sections.ShowAnc;
        ShowEq = sections.ShowEq;
        ShowSpatialAudio = sections.ShowSpatialAudio;
        ShowSpatialSound = sections.ShowSpatialSound;
        ShowBassEngine = sections.ShowBassEngine;
        ShowGameMode = sections.ShowGameMode;
        ShowDualDevice = sections.ShowDualDevice;
        ShowDualDeviceManage = sections.ShowDualDeviceManage;
        ShowTouchControls = sections.ShowTouchControls;
        ShowWearDetection = sections.ShowWearDetection;
        ShowFindDevice = sections.ShowFindDevice;
        ShowDeviceInfo = sections.ShowDeviceInfo;
        ShowMinimalDeviceState = !sections.HasAnyControls;

        UpdateDeviceInfo();
        RefreshSelectionStateFromDevice();
    }

    private void RefreshSelectionStateFromDevice()
    {
        var ancRaw = IsConnected ? CurrentAncModeText : "";
        ApplyAncSelectionState(ancRaw);
        ApplyEqSelectionFromState(IsConnected ? _podManager.State.EqPreset : null);
    }

    private void ApplyAncSelectionState(string? rawProtocolOrFriendly)
    {
        var activeGroup = CapabilityPresentation.ApplyAncSelection(AncGroups, rawProtocolOrFriendly);
        ActiveAncChildren.Clear();
        if (activeGroup is { HasChildren: true })
        {
            foreach (var child in activeGroup.Children)
                ActiveAncChildren.Add(child);
        }
        HasAncSubModes = activeGroup is { HasChildren: true } && ActiveAncChildren.Count > 0;
        AncSubModeHeader = activeGroup is { HasChildren: true } ? $"{activeGroup.Label} level" : "";
    }

    private void UpdateAncUI(string protocolName)
    {
        if (string.IsNullOrWhiteSpace(protocolName) || protocolName == "?") return;
        var key = CapabilityPresentation.NormalizeAncKey(protocolName);
        CurrentAncModeText = CapabilityPresentation.FriendlyAncLabel(protocolName);
        IsNoiseCancelActive = IsNoiseCancelKey(key);
        if (IsNoiseCancelActive)
            LastUsedNoiseCancelMode = CurrentAncModeText;
        ApplyAncSelectionState(key);
    }

    private static bool IsNoiseCancelKey(string key) =>
        key is "Smart" or "Deep" or "Medium" or "Light" or "Adaptive" or "NC" or "NoiseCancel";

    [RelayCommand]
    public void SelectAncOption(AncModeOption? option)
    {
        ApplyAndSendAnc(option);
    }

    [RelayCommand]
    public void SelectAncChild(AncModeOption? child)
    {
        ApplyAndSendAnc(child);
    }

    private void ApplyAndSendAnc(AncModeOption? option)
    {
        if (option == null || !ShowAnc || _isSyncingFromState || !CanControlDevice) return;

        var target = option;
        if (!target.Sendable)
        {
            if (!target.HasChildren) return;
            var preferredKey = CapabilityPresentation.NormalizeAncKey(LastUsedNoiseCancelMode);
            target = target.Children.FirstOrDefault(c => c.Sendable &&
                         string.Equals(c.Key, preferredKey, StringComparison.OrdinalIgnoreCase))
                     ?? target.Children.FirstOrDefault(c => c.Sendable);
            if (target == null) return;
        }

        if (IsNoiseCancelKey(CapabilityPresentation.NormalizeAncKey(target.Key)))
            LastUsedNoiseCancelMode = CapabilityPresentation.FriendlyAncLabel(target.Key);

        // Optimistic selection; PodManager.SendAnc also raises StateChanged with the authoritative mode.
        UpdateAncSelectionOnly(target.Key);
        _podManager.SendAnc(target.Key);
    }

    private void UpdateAncSelectionOnly(string key)
    {
        CurrentAncModeText = CapabilityPresentation.FriendlyAncLabel(key);
        IsNoiseCancelActive = IsNoiseCancelKey(CapabilityPresentation.NormalizeAncKey(key));
        ApplyAncSelectionState(key);
    }

    private void ApplyEqSelectionFromState(string? raw)
    {
        EqPresetOption? matched = null;
        if (!string.IsNullOrWhiteSpace(raw) && raw != "?")
        {
            var value = raw.Trim();
            matched = EqPresets.FirstOrDefault(p => string.Equals(p.Label, value, StringComparison.OrdinalIgnoreCase));
            if (matched == null && byte.TryParse(value, out var idx))
                matched = EqPresets.FirstOrDefault(p => p.Id == idx);
            if (matched == null && Capabilities.EqPresets.TryGetValue(value, out var mappedId))
                matched = EqPresets.FirstOrDefault(p => p.Id == mappedId);
        }

        foreach (var preset in EqPresets)
            preset.IsSelected = ReferenceEquals(preset, matched);
        SelectedEqPreset = matched;
    }

    [RelayCommand]
    public void SelectEqPreset(EqPresetOption? preset)
    {
        if (preset == null || _isSyncingFromState || !CanControlDevice || !ShowEq) return;

        var target = EqPresets.FirstOrDefault(p => p.Id == preset.Id && p.Label == preset.Label) ?? preset;
        foreach (var option in EqPresets)
            option.IsSelected = ReferenceEquals(option, target);
        SelectedEqPreset = target;
        _podManager.SendEq(target.Label);
    }

    // ------------------------------------------------------------------
    // Property-changed send guards
    // ------------------------------------------------------------------

    partial void OnRunAtStartupChanged(bool value)
    {
        StartupManager.SetRunAtStartup(value);
    }

    partial void OnSpatialAudioModeChanged(string value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowSpatialAudio) return;
        _podManager.SendSpatialAudio(value);
    }

    partial void OnSpatialSoundEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowSpatialSound) return;
        _podManager.SendSpatial(value);
    }

    partial void OnIsGameModeEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowGameMode) return;
        _podManager.SendGameMode(value);
    }

    partial void OnBassWaveEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowBassEngine) return;
        _podManager.SendBassEngine(value);
    }

    partial void OnIsDualDeviceEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowDualDevice) return;
        _podManager.SendDualDevice(value);
    }

    partial void OnIsWearDetectionEnabledChanged(bool value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowWearDetection) return;
        _podManager.SendWearDetection(value);
    }

    partial void OnIsFindingDeviceChanged(bool value)
    {
        if (_isSyncingFromState || !CanControlDevice || !ShowFindDevice) return;
        _podManager.SendFindDevice(value);
    }

    // ------------------------------------------------------------------
    // Device info / artwork / touch controls
    // ------------------------------------------------------------------

    private void UpdateDeviceTitle()
    {
        var model = Capabilities.ModelName;
        DeviceTitle = !string.IsNullOrWhiteSpace(model) && !string.Equals(model, "Unknown", StringComparison.OrdinalIgnoreCase)
            ? model
            : SelectedDevice?.Name ?? "WinMelody";
    }

    private void UpdateDeviceInfo()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Capabilities.Brand))
            parts.Add(Capabilities.Brand);
        if (!string.IsNullOrWhiteSpace(Capabilities.ModelId))
            parts.Add($"PID {Capabilities.ModelId}");
        if (!string.IsNullOrWhiteSpace(Capabilities.ColorId))
            parts.Add($"Colour {Capabilities.ColorId}");
        if (!Capabilities.IsSupported && !string.IsNullOrWhiteSpace(Capabilities.ModelName))
            parts.Add("Not in catalog");
        ModelDetailsText = parts.Count > 0 ? string.Join(" · ", parts) : "No model details available";
    }

    private void UpdateTouchControlSummaries(IReadOnlyList<KeyFunctionItem>? items)
    {
        TouchControlSummaries.Clear();
        if (items != null)
        {
            foreach (var item in items)
            {
                var side = UserInteractionEventInfo.SideName(item.DeviceType);
                var action = UserInteractionEventInfo.ActionName(item.ButtonAction);
                TouchControlSummaries.Add($"{side} · {action} · Function 0x{item.Function:X2}");
            }
        }
        HasTouchControlSummaries = TouchControlSummaries.Count > 0;
    }

    private void UpdateEarbudImage()
    {
        var pid = Capabilities.ModelId;
        var color = Capabilities.ColorId;

        if (string.IsNullOrEmpty(pid))
        {
            EarbudImageUri = DefaultPlaceholderImage;
            IsPlaceholderArtwork = true;
            IsLoadingArtwork = false;
            _lastArtworkKey = "";
            return;
        }

        var localImage = _assetService.GetLocalHeroImagePath(pid, color);
        if (!string.IsNullOrEmpty(localImage) && File.Exists(localImage))
        {
            EarbudImageUri = localImage;
            IsPlaceholderArtwork = false;
            IsLoadingArtwork = false;
            _lastArtworkKey = $"{pid}_{color}";
            return;
        }

        EarbudImageUri = DefaultPlaceholderImage;
        IsPlaceholderArtwork = true;
        var key = $"{pid}_{color}";
        if (string.Equals(_lastArtworkKey, key, StringComparison.OrdinalIgnoreCase) && IsLoadingArtwork)
            return;

        _lastArtworkKey = key;
        IsLoadingArtwork = true;
        _ = SafeFireAndForgetAsync(() => LoadArtworkAsync(key, pid, color), nameof(LoadArtworkAsync));
    }

    private async Task LoadArtworkAsync(string key, string pid, string color)
    {
        try
        {
            var path = await _assetService.EnsureHeroImageAsync(pid, color);
            await OnUiAsync(() =>
            {
                if (!string.Equals(_lastArtworkKey, key, StringComparison.OrdinalIgnoreCase)) return;
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && EarbudImageUri == DefaultPlaceholderImage)
                {
                    EarbudImageUri = path;
                    IsPlaceholderArtwork = false;
                }
                IsLoadingArtwork = false;
            });
        }
        catch (Exception ex)
        {
            Log.Ex("UI", "LoadArtworkAsync", ex);
            await OnUiAsync(() =>
            {
                if (string.Equals(_lastArtworkKey, key, StringComparison.OrdinalIgnoreCase))
                    IsLoadingArtwork = false;
            });
        }
    }

    private void OnAssetReady(string pid, string colorId, string heroPath)
    {
        PostToUi(() =>
        {
            if (Capabilities.ModelId.Equals(pid, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(heroPath))
            {
                EarbudImageUri = heroPath;
                IsPlaceholderArtwork = false;
                IsLoadingArtwork = false;
            }
        }, nameof(OnAssetReady));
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

    // ------------------------------------------------------------------
    // Errors / derived notifications
    // ------------------------------------------------------------------

    private void OnPodManagerCommandFailed(string message)
    {
        Log.D("UI", $"Command failed notification: {message}");
        PostToUi(() => ShowError(message), nameof(OnPodManagerCommandFailed));
    }

    private void ShowError(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        ErrorMessage = message;
        HasError = true;
        RestartErrorDismissTimer();
    }

    private void ClearError()
    {
        CancelErrorTimer();
        HasError = false;
        ErrorMessage = "";
    }

    partial void OnHasErrorChanged(bool value)
    {
        if (!value && !string.IsNullOrEmpty(ErrorMessage))
        {
            ErrorMessage = "";
            CancelErrorTimer();
        }
    }

    private void RestartErrorDismissTimer()
    {
        CancelErrorTimer();
        var cts = new CancellationTokenSource();
        _errorDismissCts = cts;
        _ = SafeFireAndForgetAsync(() => DismissErrorAfterDelayAsync(cts), nameof(DismissErrorAfterDelayAsync));
    }

    private async Task DismissErrorAfterDelayAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(ErrorAutoDismissSeconds), cts.Token);
            if (cts.IsCancellationRequested) return;
            await OnUiAsync(() =>
            {
                if (cts.IsCancellationRequested) return;
                HasError = false;
                ErrorMessage = "";
            });
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            Debug.WriteLine($"[MainViewModel] error auto-dismiss cancelled: {ex.GetType().Name}");
        }
    }

    private void CancelErrorTimer()
    {
        var cts = _errorDismissCts;
        _errorDismissCts = null;
        if (cts == null) return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException ex)
        {
            Debug.WriteLine($"[MainViewModel] error timer already disposed: {ex.Message}");
        }
        cts.Dispose();
    }

    private void SetConnectionState(ConnectionState state, string statusText)
    {
        ConnectionState = state;
        StatusText = statusText;
    }

    partial void OnIsScanningChanged(bool value) => NotifyUiStateProperties();
    partial void OnIsConnectingChanged(bool value) => NotifyUiStateProperties();
    partial void OnIsConnectedChanged(bool value) => NotifyUiStateProperties();
    partial void OnConnectionStateChanged(ConnectionState value) => NotifyUiStateProperties();

    partial void OnLeftBatteryChanged(int value)
    {
        OnPropertyChanged(nameof(LeftBatteryText));
        OnPropertyChanged(nameof(LeftBatteryProgress));
        OnPropertyChanged(nameof(HasLeftBattery));
    }

    partial void OnRightBatteryChanged(int value)
    {
        OnPropertyChanged(nameof(RightBatteryText));
        OnPropertyChanged(nameof(RightBatteryProgress));
        OnPropertyChanged(nameof(HasRightBattery));
    }

    partial void OnCaseBatteryChanged(int value)
    {
        OnPropertyChanged(nameof(CaseBatteryText));
        OnPropertyChanged(nameof(CaseBatteryProgress));
        OnPropertyChanged(nameof(HasCaseBattery));
    }

    partial void OnWearStateTextChanged(string value) => OnPropertyChanged(nameof(HasWearStateText));
    partial void OnIsPlaceholderArtworkChanged(bool value) => OnPropertyChanged(nameof(ArtworkBadgeText));
    partial void OnIsLoadingArtworkChanged(bool value) => OnPropertyChanged(nameof(ArtworkBadgeText));

    private void NotifyUiStateProperties()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanControlDevice));
        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(ShowDeviceContent));
        OnPropertyChanged(nameof(ShowScanningState));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowConnectionError));
        OnPropertyChanged(nameof(ShowDisconnectedHint));
    }

    private static string FormatBattery(int value) => value >= 0 ? $"{value}%" : UnknownBatteryText;

    private static int BatteryProgress(int value) => value < 0 ? 0 : Math.Min(100, value);

    /// <summary>
    /// Synchronous when already on the UI thread (or when no WPF application is running);
    /// otherwise marshals asynchronously through the dispatcher.
    /// </summary>
    private static Task OnUiAsync(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            return Task.CompletedTask;
        return dispatcher.InvokeAsync(action).Task;
    }

    /// <summary>Fire-and-forget UI marshalling for background events.</summary>
    private static void PostToUi(Action action, string context)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Ex("UI", context, ex);
            }
            return;
        }
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            return;

        _ = dispatcher.InvokeAsync(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Ex("UI", context, ex);
            }
        });
    }

    private static async Task SafeFireAndForgetAsync(Func<Task> operation, string context)
    {
        try
        {
            await operation();
        }
        catch (OperationCanceledException ex)
        {
            Debug.WriteLine($"[{context}] cancelled: {ex.Message}");
        }
        catch (Exception ex)
        {
            Log.Ex("UI", context, ex);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelErrorTimer();
        StopPolling();
        _podManager.StateChanged -= OnPodManagerStateChanged;
        _podManager.CommandFailed -= OnPodManagerCommandFailed;
        _assetService.AssetReady -= OnAssetReady;
    }
}
