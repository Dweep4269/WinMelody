using System;
using System.Threading.Tasks;

namespace BudsTrayApp.Core.Services;

public enum BudsCommand
{
    AncOn,
    AncOff,
    Transparency,
    Battery,
    DeviceInfo,
    EqQuery,
    EqBalanced,
    EqBass,
    EqSerenade,
    BassWaveQuery,
    BassWaveOn,
    BassWaveOff,
    GameModeOn,
    GameModeOff,
    SpatialAudioOff,
    SpatialAudioFixed,
    SpatialAudioTrack
}

public interface IOnePlusProtocolService : IDisposable
{
    bool IsAuthenticated { get; }
    Task AuthenticateAsync();
    Task ExecuteCommandAsync(BudsCommand command);
    Task ExecuteAdvancedAncModeAsync(string mode);
    Task ExecuteBassWaveLevelAsync(int level);
}
