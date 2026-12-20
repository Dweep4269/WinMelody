using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BudsTrayApp.Core.Models;
using BudsTrayApp.Core.Protocol;
using BudsTrayApp.Core.Transport;

namespace BudsTrayApp.Core.Services;

/// <summary>
/// Orchestration layer: coordinates command dispatch and state management above IPodTransport.
/// </summary>
public partial class PodManager : IPodManager
{
    private readonly IPodTransport _transport;
    private bool _disposed;
    private readonly object _connectionLifecycleLock = new();
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private int _connectionGeneration;
    private bool _priorityExplicitlySet;

    public PodState State { get; } = new();
    public DeviceCapabilities Caps { get; private set; } = DeviceCapabilities.Detect(null);

    public event Action? StateChanged;
    public event Action<string>? CommandFailed;
    public string? LastError => _transport.LastError;
    public bool IsConnected => State.Connected;

    private readonly Dictionary<byte, DateTime> _pendingDeleteEqIds = new();
    private readonly PacketDispatcher _dispatcher;

    public PodManager() : this(TransportFactory.Create()) { }

    public PodManager(ulong targetAddr, string? name) : this(TransportFactory.Create(targetAddr, name)) { }

    public PodManager(IPodTransport transport)
    {
        _dispatcher = new PacketDispatcher(transport);
        _transport = _dispatcher;
        _transport.FrameReceived += DispatchFrame;
        _transport.Disconnected += OnDisconnected;
    }

    private void SendSet(ushort cmd, byte[] payload, string label, Action? onSuccess = null)
    {
        _dispatcher.SendTracked(cmd, payload, (status, _) =>
        {
            if (status == CmdStatus.Success)
            {
                onSuccess?.Invoke();
            }
            else
            {
                Log.D("RFCOMM", $"SendSet: {label} failed status={(int)status}");
                CommandFailed?.Invoke($"{label} failed" + (status == CmdStatus.Timeout ? " (Timeout)" : ""));
            }
        });
    }

    private void SendFeatureSwitch(byte feature, bool on, string label)
        => SendSet(OppoProtocol.CmdSetFeature, OppoProtocol.FeaturePayload(feature, on), label);

    private void UpdateSpatialCapabilities()
    {
        Caps.ResolveSpatialProtocol(State.SupportedCommands);
    }

    private bool HasSmartMode() => Caps.AncNameToIndex.ContainsKey("Smart");

    private void SendQuery(ushort cmd, byte[] payload) => _transport.Send(cmd, payload);

    private void OnDisconnected()
    {
        Log.D("RFCOMM", "OnDisconnected: Transport reported disconnect");
        State.Connected = false;
        State.Battery.Clear();
        StateChanged?.Invoke();
    }

    private bool IsConnectionGenerationCurrent(int generation)
    {
        lock (_connectionLifecycleLock)
            return generation == _connectionGeneration && State.Connected && _transport.IsConnected;
    }

    private void DispatchFrame(PodFrame frame)
    {
        var p = frame.Payload;
        int len = p.Length;
        switch (frame.Cmd)
        {
            case OppoProtocol.CmdBatteryResp: ParseBattery(p, 0, len); break;
            case OppoProtocol.CmdAncResp: ParseAnc(p, 0, len); break;
            case OppoProtocol.CmdActiveReport: ParseActiveReport(p, 0, len); break;
            case OppoProtocol.CmdEqResp:
            case OppoProtocol.CmdEqNotify: ParseEq(p, 0, len); break;
            case OppoProtocol.CmdBatchQueryResp: ParseBatchStatus(p, 0, len); break;
            case OppoProtocol.CmdMultiConnectResp: ParseMultiConnect(p, 0, len); break;
            case OppoProtocol.CmdProductIdResp: ParseProductId(p, 0, len); break;
            case OppoProtocol.CmdCapabilityResp: ParseCapabilities(p, 0, len); break;
            case OppoProtocol.CmdQueryFunctionKeyResp: ParseKeyFunctionResponse(p, 0, len); break;
            case OppoProtocol.CmdMultiPriorityResp: ParseMultiPriority(p, 0, len); break;
            case OppoProtocol.CmdNotifyCapabilityResp:
                Log.D("RFCOMM", $"0x8200 Notification capability response raw={BitConverter.ToString(p)} count={p.Length}");
                RegisterSupportedNotifications(OppoProtocol.ParseNotifyCapabilities(p));
                break;

            case (ushort)(OppoProtocol.CmdQueryVersion | 0x8000):
            {
                var payload = Slice(p, 0, len);
                var ver = OppoProtocol.ParseVersion(payload);
                if (ver != null) { State.FirmwareVersion = ver; Log.D("RFCOMM", $"Firmware Version={ver}"); StateChanged?.Invoke(); }
                break;
            }
            case (ushort)(OppoProtocol.CmdQueryCodecType | 0x8000):
            {
                var payload = Slice(p, 0, len);
                Log.D("RFCOMM", $"Codec query response raw={BitConverter.ToString(payload)}");
                int codec = OppoProtocol.ParseCodecType(payload);
                if (codec >= 0) { State.CodecType = codec; Log.D("RFCOMM", $"Codec={codec}"); StateChanged?.Invoke(); }
                break;
            }
            case (ushort)(OppoProtocol.CmdQueryEqAll | 0x8000):
                Log.D("RFCOMM", $"Received 0x8122, len={len}"); ParseEqAll(p, 0, len); break;
            case OppoProtocol.CmdHeadsetSpatialResp:
            {
                int type = OppoProtocol.ParseHeadsetSpatialType(p);
                if (type >= 0)
                {
                    State.SpatialMode = OppoProtocol.SpatialTypeToName(type);
                    Log.D("RFCOMM", $"Spatial Audio 3-mode={State.SpatialMode}(type={type})");
                    StateChanged?.Invoke();
                }
                break;
            }
            case (ushort)(OppoProtocol.CmdQueryGameSound | 0x8000):
            {
                if (len >= 2 && p[0] == 0x00)
                {
                    byte selectType = p[1];
                    State.GameSound = selectType != 0;
                    Log.D("RFCOMM", $"Game sound selectType={selectType} -> {State.GameSound}");
                    StateChanged?.Invoke();
                }
                break;
            }

            case OppoProtocol.CmdRegisterMultiResp:
                Log.D("RFCOMM", "DispatchFrame: Batch notification registered (0x8205 handshake ACK)");
                break;
            case OppoProtocol.CmdRegisterNotifyResp:
            case OppoProtocol.CmdCancelNotifyResp:
                Log.D("RFCOMM", $"DispatchFrame: Register/cancel notify resp cmd=0x{frame.Cmd:X4} status={(len > 0 ? p[0] : -1)}");
                break;
            case OppoProtocol.CmdRegisterNotifyEvent:
                if (len > 1) ParseActiveReport(p, 1, len - 1);
                break;

            default:
                if (frame.Cmd >= 0x8400 && frame.Cmd <= 0x843B)
                {
                    int status = len > 0 ? p[0] : -1;
                    if (status == 0)
                    {
                        Log.D("RFCOMM", $"DispatchFrame: Set succeeded cmd=0x{frame.Cmd:X4}");
                        if (frame.Cmd == OppoProtocol.CmdSetEqDetail + 0x8000 && _pendingDeleteEqIds.Count > 0)
                        {
                            RemovePendingDeletedEqEntries();
                        }
                    }
                    else
                        Log.D("RFCOMM", $"DispatchFrame: Set failed cmd=0x{frame.Cmd:X4} status={status}");
                    break;
                }
                if (frame.Cmd >= 0x0500 && frame.Cmd <= 0x05FF)
                {
                    Log.D("RFCOMM", $"DispatchFrame: RCM status event cmd=0x{frame.Cmd:X4} len={len}");
                    break;
                }
                Log.D("RFCOMM", $"DispatchFrame: Unhandled cmd=0x{frame.Cmd:X4} len={len}");
                break;
        }
    }

    private void RemovePendingDeletedEqEntries()
    {
        var ids = _pendingDeleteEqIds.Keys.ToHashSet();
        if (ids.Count == 0) return;

        var before = State.DeviceEqEntries.Count;
        State.DeviceEqEntries = State.DeviceEqEntries
            .Where(e => !ids.Contains(e.EqId))
            .ToList();

        foreach (var id in ids)
        {
            Caps.DeviceEqNames.Remove(id);
            _pendingDeleteEqIds.Remove(id);
        }

        Log.D("RFCOMM", $"Received delete ACK, removed local EQ ids=[{string.Join(",", ids)}] ({before}->{State.DeviceEqEntries.Count})");
        StateChanged?.Invoke();
    }

    public async Task ConnectAsync()
    {
        await _connectGate.WaitAsync();
        try
        {
            int generation;
            lock (_connectionLifecycleLock)
                generation = ++_connectionGeneration;

            await Task.Run(() =>
            {
                Log.D("RFCOMM", $"ConnectAsync: Start connecting generation={generation}");
                if (!_transport.Connect())
                {
                    Log.D("RFCOMM", "ConnectAsync: Transport connection failed -> " + (_transport.LastError ?? "unknown"));
                    return;
                }

                lock (_connectionLifecycleLock)
                {
                    if (generation != _connectionGeneration)
                    {
                        Log.D("RFCOMM", $"ConnectAsync: Discarding outdated generation={generation}, current={_connectionGeneration}");
                        _transport.Close();
                        return;
                    }
                    Caps = DeviceCapabilities.Detect(_transport.DeviceName);
                    State.Connected = true;
                }
                Log.D("RFCOMM", $"ConnectAsync: Connected, starting handshake sequence (Caps={Caps.ModelName})");

                // Phase 1: Device Identification
                _transport.Send(OppoProtocol.CmdQueryProductId, OppoProtocol.PayEmpty);
                Thread.Sleep(120);
                _transport.Poll(600);
                if (!IsConnectionGenerationCurrent(generation)) return;

                // Capability Bitmap
                _transport.Send(OppoProtocol.CmdQueryCapability, OppoProtocol.PayEmpty);
                Thread.Sleep(120);
                _transport.Poll(600);
                if (!IsConnectionGenerationCurrent(generation)) return;

                // Phase 2: Dynamic Feature Probe
                var batchQ = OppoProtocol.BuildFeatureQuery(Caps);
                State.ProbedFeatures = new HashSet<byte>(batchQ.Skip(1));
                State.ReportedFeatures.Clear();
                State.FeatureProbeDone = false;
                _transport.Send(OppoProtocol.CmdBatchQuery, batchQ);
                Thread.Sleep(80);

                // Phase 3: Capability-gated state queries
                _transport.Send(OppoProtocol.CmdBattery, OppoProtocol.PayEmpty);
                Thread.Sleep(80);
                _transport.Send(OppoProtocol.CmdQueryVersion, OppoProtocol.PayEmpty);
                Thread.Sleep(80);
                if (Caps.AncOptions.Count > 0) { SendQuery(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryAnc); Thread.Sleep(80); }
                if (HasSmartMode()) { SendQuery(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryAncIntelligent); Thread.Sleep(80); }
                if (Caps.EqPresets.Count > 0) { SendQuery(OppoProtocol.CmdQueryEq, OppoProtocol.PayEmpty); Thread.Sleep(80); }
                if (Caps.HasCustomEq) { SendQuery(OppoProtocol.CmdQueryEqAll, OppoProtocol.PayQueryEqAll); Thread.Sleep(80); }
                if (State.SupportedCommands.Contains(OppoProtocol.CmdQueryCodecType)) { SendQuery(OppoProtocol.CmdQueryCodecType, OppoProtocol.PayEmpty); Thread.Sleep(80); }
                if (Caps.HasGameSound) { SendQuery(OppoProtocol.CmdQueryGameSound, OppoProtocol.PayEmpty); Thread.Sleep(80); }
                if (Caps.HasKeyFunction)
                {
                    SendQueryKeyFunction();
                    Thread.Sleep(80);
                    SendQuery(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryLongPressNoiseLeft);
                    Thread.Sleep(80);
                    SendQuery(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryLongPressNoiseRight);
                    Thread.Sleep(80);
                }
                if (Caps.HasSpatialAudio)
                {
                    SendQuery(OppoProtocol.CmdQueryHeadsetSpatial, OppoProtocol.PayEmpty);
                    Thread.Sleep(80);
                }

                // Phase 4: Notification registration
                _transport.Send(OppoProtocol.CmdQueryNotifyCapability, OppoProtocol.PayQueryNotifyCapability);
                Thread.Sleep(80);
                _transport.Poll(800);
                if (!IsConnectionGenerationCurrent(generation)) return;
                _transport.Poll(600);
                if (!IsConnectionGenerationCurrent(generation)) return;

                // Phase 5: Multi-connect list
                if (Caps.HasDualDevice)
                {
                    SendQuery(OppoProtocol.CmdMultiConnectInfo, OppoProtocol.PayEmpty);
                    Thread.Sleep(200);
                }
                if (ShouldQueryMultiPriority())
                {
                    SendQuery(OppoProtocol.CmdQueryMultiPriority, OppoProtocol.PayEmpty);
                    Thread.Sleep(200);
                }
                if (!IsConnectionGenerationCurrent(generation)) return;

                Log.D("RFCOMM", "ConnectAsync: Handshake sent, polling initial responses");
                _transport.Poll(3000);
                if (!IsConnectionGenerationCurrent(generation)) return;
                Log.D("RFCOMM", "ConnectAsync: Initialization complete");
            });
        }
        finally
        {
            _connectGate.Release();
        }
    }

    private void RegisterSupportedNotifications(byte[] supportedEvents)
    {
        Log.D("RFCOMM", $"Notification capabilities: events=[{BitConverter.ToString(supportedEvents)}] (count={supportedEvents.Length})");
        var desired = new[]
        {
            OppoProtocol.EvtBattery,
            OppoProtocol.EvtEarBudsStatus,
            OppoProtocol.EvtNoiseMode,
            OppoProtocol.EvtMultiConnect,
        };
        var supported = new HashSet<byte>(supportedEvents);
        var events = desired.Where(supported.Contains).ToArray();
        if (events.Length == 0)
        {
            Log.D("RFCOMM", "No required notifications supported by device");
            return;
        }

        if (State.SupportedCommands.Contains(OppoProtocol.CmdRegisterNotify))
        {
            var payload = OppoProtocol.BuildNotifyRegistrationPayload(events);
            Log.D("RFCOMM", $"Registering notifications (batch): events=[{BitConverter.ToString(events)}] payload=[{BitConverter.ToString(payload)}]");
            _transport.Send(OppoProtocol.CmdRegisterNotify, payload);
        }
        else
        {
            foreach (var eventId in events)
            {
                Log.D("RFCOMM", $"Registering notification (single): event=0x{eventId:X2}");
                _transport.Send(OppoProtocol.CmdRegisterNotifySingle, new[] { eventId });
            }
        }
    }

    public void SendMultiConnectInfo()
    {
        Log.D("RFCOMM", "SendMultiConnectInfo");
        if (Caps.HasDualDevice) SendQuery(OppoProtocol.CmdMultiConnectInfo, OppoProtocol.PayEmpty);
    }

    public void SendQueryKeyFunction()
    {
        if (!State.Connected) return;
        Log.D("RFCOMM", "SendQueryKeyFunction");
        SendQuery(OppoProtocol.CmdQueryFunctionKey, OppoProtocol.KeyFunctionQueryPayload());
    }

    public void SendKeyFunctionChange(IReadOnlyList<KeyFunctionItem> items)
    {
        if (items == null || items.Count == 0) return;
        SendSet(OppoProtocol.CmdSetKeyFunction, OppoProtocol.BuildKeyFunctionPayload(items), "Touch Controls", SendQueryKeyFunction);
    }

    public void SendLongPressNoise(byte side, int modeMask)
    {
        if (!State.Connected || modeMask == 0) return;
        var noiseType = side == 1 ? (byte)3 : (byte)4;
        SendSet(OppoProtocol.CmdSetNoiseMode, OppoProtocol.LongPressNoisePayload(noiseType, modeMask), "Long Press ANC");
    }

    private void SendMultiConnectOp(byte operateType, string targetAddress, string label, bool clearAddress = false)
    {
        if (!Caps.HasDualDevice) return;
        var payload = OppoProtocol.MultiConnectOpPayload(operateType, targetAddress, clearAddress);
        var cmd = OppoProtocol.CmdOperateHandheld;
        Log.D("RFCOMM", $"Multi-connect op: {label} addr={targetAddress} type={operateType} payload=[{BitConverter.ToString(payload)}]");
        _dispatcher.SendTracked(cmd, payload, (status, _) =>
        {
            if (status == CmdStatus.Success)
            {
                Log.D("RFCOMM", $"Multi-connect op: {label} ACK success");
                if (operateType == OppoProtocol.MultiOpSetPriority)
                {
                    State.MultiConnectAutoMode = clearAddress;
                    State.PriorityDeviceAddress = clearAddress ? "" : targetAddress;
                    _priorityExplicitlySet = true;
                }
                SendMultiConnectInfo();
            }
            else
            {
                Log.D("RFCOMM", $"Multi-connect op: {label} failed status={(int)status}");
                CommandFailed?.Invoke($"Multi-connect {label} failed" + (status == CmdStatus.Timeout ? " (Timeout)" : ""));
            }
        });
    }

    public void SendMultiConnectConnect(string targetAddress) =>
        SendMultiConnectOp(OppoProtocol.MultiOpConnect, targetAddress, "Connect");

    public void SendMultiConnectDisconnect(string targetAddress) =>
        SendMultiConnectOp(OppoProtocol.MultiOpDisconnect, targetAddress, "Disconnect");

    public void SendMultiConnectSetPriority(string targetAddress) =>
        SendMultiConnectOp(OppoProtocol.MultiOpSetPriority, targetAddress, "Set Priority");

    public void SendMultiConnectAutoSwitch() =>
        SendMultiConnectOp(OppoProtocol.MultiOpSetPriority, "", "Restore Auto", clearAddress: true);

    private bool ShouldQueryMultiPriority() =>
        Caps.HasDualDevice || Caps.HasMultiConnectManage || Caps.HasAutoSwitchLink;

    private void QueryMultiPriority()
    {
        if (!ShouldQueryMultiPriority()) return;
        SendQuery(OppoProtocol.CmdQueryMultiPriority, OppoProtocol.PayEmpty);
    }

    public void SendMultiConnectUnpair(string targetAddress)
    {
        if (Caps.CanUnpairMultiConnectDevice(State.SupportedCommands))
        {
            SendMultiConnectOp(OppoProtocol.MultiOpUnpair, targetAddress, "Unpair");
            return;
        }

        Log.D("RFCOMM", $"Unpair device unsupported on this model, ignored addr={targetAddress}");
        CommandFailed?.Invoke("This device does not support unpairing in multi-device settings");
    }

    public void SendOperateHandheld(string targetAddress, bool connect = true)
    {
        if (connect) SendMultiConnectConnect(targetAddress);
        else SendMultiConnectDisconnect(targetAddress);
    }

    public void SendAnc(string mode)
    {
        Log.D("RFCOMM", $"SendAnc mode={mode}");
        if (Caps.AncOptions.Count == 0 && Caps.AncNameToIndex.Count == 0)
        {
            Log.D("RFCOMM", $"SendAnc: Model {Caps.ModelName} does not support ANC, ignored");
            return;
        }
        byte[] payload;
        if (Caps.AncNameToIndex.TryGetValue(mode, out var idx))
            payload = OppoProtocol.AncPayloadByIndex(idx);
        else
        {
            var m = Caps.IsLegacyAnc ? OppoProtocol.LegacyAncSwap(mode) : mode;
            payload = OppoProtocol.AncPayloadByName(m);
        }
        _transport.Send(OppoProtocol.CmdAnc, payload);

        State.AncMode = mode;
        if (mode != "Smart") State.IntelligentRealtime = "";
        StateChanged?.Invoke();
    }

    public void SendBattery()
    {
        Log.D("RFCOMM", "SendBattery");
        _transport.Send(OppoProtocol.CmdBattery, OppoProtocol.PayEmpty);
    }

    public void SendSpatial(bool on)
    {
        if (!Caps.HasSpatialSound) return;
        Log.D("RFCOMM", $"SendSpatial on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureSpatial, on, "Spatial Sound");
    }

    public void SendSpatialAudio(string mode)
    {
        if (!Caps.HasSpatialAudio) return;
        Log.D("RFCOMM", $"SendSpatialAudio mode={mode}");
        SendSet(OppoProtocol.CmdSpatialAudio, OppoProtocol.SpatialPayload(mode), $"Spatial Audio {mode}");
    }

    public void SendDualDevice(bool on)
    {
        if (!Caps.HasDualDevice) return;
        Log.D("RFCOMM", $"SendDualDevice on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureDualDevice, on, "Dual Device");
    }

    public void SendFindDevice(bool start)
    {
        Log.D("RFCOMM", $"SendFindDevice start={start}");
        SendSet(OppoProtocol.CmdSetFindMode, OppoProtocol.FindDevicePayload(start), start ? "Find Earbuds" : "Stop Find Earbuds");
    }

    public void SendGameMode(bool on)
    {
        if (!Caps.HasGameMode) return;
        byte feature = Caps.GameModeFeatureId != 0
            ? Caps.GameModeFeatureId
            : OppoProtocol.GameModeFeature(Caps.HasGameSound);
        Log.D("RFCOMM", $"SendGameMode on={on} feature=0x{feature:X2}");
        SendFeatureSwitch(feature, on, "Game Mode");
    }

    public void SendBassEngine(bool on)
    {
        if (!Caps.HasBassEngine) return;
        Log.D("RFCOMM", $"SendBassEngine on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureBassEngine, on, "Bass Engine");
    }

    public void SendVocalEnhance(bool on)
    {
        if (!Caps.HasVocalEnhance) return;
        Log.D("RFCOMM", $"SendVocalEnhance on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureVocalEnhance, on, "Vocal Enhancement");
    }

    public void SendHearingEnhance(bool on)
    {
        if (!Caps.HasHearingEnhancement) return;
        Log.D("RFCOMM", $"SendHearingEnhance on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureHearingEnhance, on, "Hearing Enhancement");
    }

    public void SendLongPowerMode(bool on)
    {
        if (!Caps.HasLongPowerMode) return;
        Log.D("RFCOMM", $"SendLongPowerMode on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureLongPowerMode, on, "Long Battery Mode");
    }

    public void SendWearDetection(bool on)
    {
        if (!Caps.HasWearDetection) return;
        Log.D("RFCOMM", $"SendWearDetection on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureWearDetection, on, "Wear Detection");
    }

    public void SendSpineHealth(bool on)
    {
        if (!Caps.HasSpineHealth) return;
        Log.D("RFCOMM", $"SendSpineHealth on={on}");
        SendFeatureSwitch(OppoProtocol.FeatureSpineLiveMonitor, on, "Spine Health");
    }

    public void SendGameSound(bool on)
    {
        if (!Caps.HasGameSound) return;
        byte type = on ? Caps.GameSoundType : (byte)0x00;
        Log.D("RFCOMM", $"SendGameSound on={on} type={type}");
        SendSet(OppoProtocol.CmdSetFeatureSwitch,
                OppoProtocol.FeatureSwitchPayload(type, true), "Game Sound");
    }

    public void SendEq(string name)
    {
        byte eqId;
        if (Caps.EqPresets.TryGetValue(name, out var id))
        {
            eqId = id;
        }
        else if (State.DeviceEqEntries.FirstOrDefault(ev => ev.Name == name) is { } devEntry)
        {
            eqId = devEntry.EqId;
        }
        else
        {
            Log.D("RFCOMM", $"SendEq: Unknown EQ preset \"{name}\", ignored");
            return;
        }
        Log.D("RFCOMM", $"SendEq name={name} id={eqId}");
        SendSet(OppoProtocol.CmdSetEq, new byte[] { eqId }, $"EQ {name}");
    }

    public void SendQueryEqAll()
    {
        if (!Caps.HasCustomEq)
        {
            Log.D("RFCOMM", $"SendQueryEqAll: Model {Caps.ModelName} does not support custom EQ, ignored");
            return;
        }
        Log.D("RFCOMM", "SendQueryEqAll");
        _transport.Send(OppoProtocol.CmdQueryEqAll, OppoProtocol.PayQueryEqAll);
    }

    private int[] ResolveCustomEqFreqs()
    {
        var freqs = Caps.CustomEqFrequencies;
        return freqs.Length == 0 ? [62, 250, 1000, 4000, 8000, 16000] : freqs;
    }

    public void SendCustomEq(int[] gains, string name)
    {
        if (!Caps.HasCustomEq)
        {
            Log.D("RFCOMM", $"SendCustomEq: Model {Caps.ModelName} does not support custom EQ, ignored");
            return;
        }
        var freqs = ResolveCustomEqFreqs();
        var payload = OppoProtocol.EqDetailPayload(gains, freqs, name);
        Log.D("RFCOMM", $"SendCustomEq (Create) name={name} gains=[{string.Join(",", gains)}] freqs=[{string.Join(",", freqs)}]");
        SendSet(OppoProtocol.CmdSetEqDetail, payload, $"Create EQ {name}");
        SendQueryEqAll();
    }

    public void UpdateCustomEq(byte eqId, int[] gains, string name, int minValue = -6, int maxValue = 6)
    {
        if (!Caps.HasCustomEq)
        {
            Log.D("RFCOMM", $"UpdateCustomEq: Model {Caps.ModelName} does not support custom EQ, ignored");
            return;
        }
        var freqs = ResolveCustomEqFreqs();
        var entry = new EqInfoEntry
        {
            EqId = eqId,
            Name = name,
            Frequencies = freqs,
            Gains = gains,
            MinValue = minValue,
            MaxValue = maxValue,
        };
        var payload = OppoProtocol.EqUpdatePayload(entry);
        Log.D("RFCOMM", $"UpdateCustomEq (Update) eqId={eqId} name={name} gains=[{string.Join(",", gains)}] freqs=[{string.Join(",", freqs)}]");
        SendSet(OppoProtocol.CmdSetEqDetail, payload, $"Update EQ {name}");
    }

    public void DeleteEq(int eqId)
    {
        if (!Caps.HasCustomEq)
        {
            Log.D("RFCOMM", $"DeleteEq: Model {Caps.ModelName} does not support custom EQ, ignored");
            return;
        }
        var entry = State.DeviceEqEntries.FirstOrDefault(e => e.EqId == eqId);
        var payload = entry != null
            ? OppoProtocol.EqDeletePayload(entry)
            : OppoProtocol.EqDeletePayload(eqId);
        Log.D("RFCOMM", $"DeleteEq eqId={eqId} fullEntry={entry != null}");
        _pendingDeleteEqIds[(byte)eqId] = DateTime.Now.AddSeconds(1);
        SendSet(OppoProtocol.CmdSetEqDetail, payload, "Delete EQ");
    }

    public async Task PollAsync(CancellationToken ct)
    {
        await Task.Run(() =>
        {
            int tick = 0;
            int intervalMs = 2000;
            while (!ct.IsCancellationRequested && State.Connected)
            {
                try
                {
                    _transport.Send(OppoProtocol.CmdBattery, OppoProtocol.PayEmpty);
                    Thread.Sleep(100);
                    if (Caps.AncOptions.Count > 0) { SendQuery(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryAnc); Thread.Sleep(100); }
                    if (HasSmartMode())
                    {
                        SendQuery(OppoProtocol.CmdQueryAnc, OppoProtocol.PayQueryAncIntelligent);
                        Thread.Sleep(100);
                    }
                    _transport.Poll(500);
                    tick++;

                    if (tick % 6 == 0 && Caps.EqPresets.Count > 0)
                    {
                        SendQuery(OppoProtocol.CmdQueryEq, OppoProtocol.PayEmpty);
                        Thread.Sleep(100);
                        _transport.Poll(400);
                    }

                    if (tick % 4 == 0)
                    {
                        var batchQ2 = OppoProtocol.BuildFeatureQuery(Caps);
                        State.ProbedFeatures = new HashSet<byte>(batchQ2.Skip(1));
                        State.ReportedFeatures.Clear();
                        State.FeatureProbeDone = false;
                        _transport.Send(OppoProtocol.CmdBatchQuery, batchQ2);
                        Thread.Sleep(100);
                        _transport.Poll(400);

                        if (Caps.HasGameSound)
                        {
                            SendQuery(OppoProtocol.CmdQueryGameSound, OppoProtocol.PayEmpty);
                            Thread.Sleep(100);
                            _transport.Poll(400);
                        }

                        if (Caps.HasSpatialAudio)
                        {
                            SendQuery(OppoProtocol.CmdQueryHeadsetSpatial, OppoProtocol.PayEmpty);
                            Thread.Sleep(100);
                            _transport.Poll(400);
                        }

                        if (Caps.HasDualDevice)
                        {
                            SendQuery(OppoProtocol.CmdMultiConnectInfo, OppoProtocol.PayEmpty);
                            Thread.Sleep(100);
                            _transport.Poll(400);
                        }

                        if ((Caps.HasMultiConnectManage || Caps.HasAutoSwitchLink) && State.SupportedCommands.Contains(OppoProtocol.CmdQueryMultiPriority))
                        {
                            SendQuery(OppoProtocol.CmdQueryMultiPriority, OppoProtocol.PayEmpty);
                            Thread.Sleep(100);
                            _transport.Poll(400);
                        }
                    }

                    if (tick == 10) intervalMs = 5000;
                    Thread.Sleep(intervalMs);
                }
                catch (Exception ex)
                {
                    Log.Ex("RFCOMM", "PollAsync loop interrupted", ex);
                    break;
                }
            }
            Log.D("RFCOMM", $"PollAsync: Exiting polling loop (cancelled={ct.IsCancellationRequested}, connected={State.Connected})");
            State.Connected = false;
            _transport.Close();
            StateChanged?.Invoke();
        }, ct);
    }

    public void Disconnect()
    {
        lock (_connectionLifecycleLock)
        {
            _connectionGeneration++;
            State.Connected = false;
        }
        _transport.Close();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Disconnect();
        _transport.Dispose();
        _disposed = true;
    }
}
