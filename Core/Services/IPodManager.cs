using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.Core.Services;

/// <summary>
/// Service abstraction for controlling and monitoring connected earbuds.
/// </summary>
public interface IPodManager : IDisposable
{
    PodState State { get; }
    DeviceCapabilities Caps { get; }
    string? LastError { get; }
    bool IsConnected { get; }

    event Action? StateChanged;
    event Action<string>? CommandFailed;

    Task ConnectAsync();
    Task PollAsync(CancellationToken ct);
    void Disconnect();

    void SendAnc(string mode);
    void SendSpatial(bool on);
    void SendSpatialAudio(string mode);
    void SendEq(string name);
    void SendCustomEq(int[] gains, string name);
    void UpdateCustomEq(byte eqId, int[] gains, string name, int minValue = -6, int maxValue = 6);
    void DeleteEq(int eqId);
    void SendQueryEqAll();
    void SendGameSound(bool on);
    void SendGameMode(bool on);
    void SendDualDevice(bool on);
    void SendBassEngine(bool on);
    void SendVocalEnhance(bool on);
    void SendHearingEnhance(bool on);
    void SendLongPowerMode(bool on);
    void SendWearDetection(bool on);
    void SendSpineHealth(bool on);
    void SendFindDevice(bool start);

    void SendBattery();
    void SendQueryKeyFunction();
    void SendKeyFunctionChange(IReadOnlyList<KeyFunctionItem> items);
    void SendLongPressNoise(byte side, int modeMask);

    void SendMultiConnectInfo();
    void SendMultiConnectConnect(string targetAddress);
    void SendMultiConnectDisconnect(string targetAddress);
    void SendMultiConnectSetPriority(string targetAddress);
    void SendMultiConnectAutoSwitch();
    void SendMultiConnectUnpair(string targetAddress);
    void SendOperateHandheld(string targetAddress, bool connect = true);
}
