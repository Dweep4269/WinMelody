using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using BudsTrayApp.Core.Models;

namespace BudsTrayApp.UI.ViewModels;

/// <summary>
/// Observable ANC mode/group view item built from <see cref="DeviceCapabilities.AncOptions"/>.
/// A group with children (e.g. Noise Cancellation on 063C14) is selected when any child is active.
/// </summary>
public partial class AncModeOption : ObservableObject
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public byte ProtocolIndex { get; init; }
    public bool Sendable { get; init; } = true;
    public bool IsGroupFallback { get; init; }
    public ObservableCollection<AncModeOption> Children { get; } = new();
    public bool HasChildren => Children.Count > 0;

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>Observable EQ preset view item (protocol id + catalog label).</summary>
public partial class EqPresetOption : ObservableObject
{
    public byte Id { get; init; }
    public string Label { get; init; } = "";

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// Pure, WPF-free projection of a model's capabilities into UI sections and lists.
/// Unknown or empty capabilities always produce safe, empty/default structures.
/// </summary>
public sealed class CapabilitySections
{
    public ObservableCollection<AncModeOption> AncGroups { get; } = new();
    public ObservableCollection<EqPresetOption> EqPresets { get; } = new();

    public bool ShowAnc { get; init; }
    public bool ShowEq { get; init; }
    public bool ShowSpatialAudio { get; init; }
    public bool ShowSpatialSound { get; init; }
    public bool ShowBassEngine { get; init; }
    public bool ShowGameMode { get; init; }
    public bool ShowDualDevice { get; init; }
    public bool ShowDualDeviceManage { get; init; }
    public bool ShowTouchControls { get; init; }
    public bool ShowWearDetection { get; init; }
    public bool ShowFindDevice { get; init; }
    public bool ShowDeviceInfo { get; init; } = true;

    public bool HasAnyControls =>
        ShowAnc || ShowEq || ShowSpatialAudio || ShowSpatialSound || ShowBassEngine ||
        ShowGameMode || ShowDualDevice || ShowTouchControls || ShowWearDetection || ShowFindDevice;

    public string Signature { get; init; } = "";
}

public static class CapabilityPresentation
{
    public const string DefaultEqLabel = "Default";

    public static CapabilitySections Build(DeviceCapabilities? caps)
    {
        caps ??= new DeviceCapabilities();

        var ancGroups = new List<AncModeOption>();
        if (caps.AncOptions is { Count: > 0 })
        {
            foreach (var option in caps.AncOptions)
                ancGroups.Add(ProjectAncOption(option));
        }

        // Active EQ presets are the catalog entries sorted by protocol id.
        // Models without real presets (or unknown capabilities) get one safe Default fallback.
        bool hasRealEq = caps.HasEqPresets && caps.EqNames is { Count: > 0 };
        if (!hasRealEq && caps.EqNames is { Count: > 0 } && !IsDefaultFallbackOnly(caps.EqNames))
            hasRealEq = true;

        var eqPresets = new List<EqPresetOption>();
        if (hasRealEq)
        {
            foreach (var kv in caps.EqNames.OrderBy(kv => kv.Key))
            {
                var label = string.IsNullOrWhiteSpace(kv.Value) ? $"Preset {kv.Key}" : kv.Value;
                eqPresets.Add(new EqPresetOption { Id = kv.Key, Label = label });
            }
        }

        if (eqPresets.Count == 0)
            eqPresets.Add(new EqPresetOption { Id = 0, Label = DefaultEqLabel });

        bool showSpatialSound = caps.HasSpatialSound && !caps.HasSpatialAudio;
        bool showSpatialAudio = caps.HasSpatialAudio ||
                                (!caps.HasSpatialSound && caps.SpatialTypes is { Count: > 0 });

        var sections = new CapabilitySections
        {
            ShowAnc = ancGroups.Count > 0,
            ShowEq = eqPresets.Count > 0 && hasRealEq,
            ShowSpatialAudio = showSpatialAudio,
            ShowSpatialSound = showSpatialSound,
            ShowBassEngine = caps.HasBassEngine,
            ShowGameMode = caps.HasGameMode || caps.HasGameSound,
            ShowDualDevice = caps.HasDualDevice,
            ShowDualDeviceManage = caps.HasDualDevice && (caps.HasMultiConnectManage || caps.IsMultiConnectV2),
            ShowTouchControls = caps.HasTouchControls || caps.HasKeyFunction,
            ShowWearDetection = caps.HasWearDetection,
            ShowFindDevice = caps.HasFindDevice,
            ShowDeviceInfo = true,
            Signature = BuildSignature(caps, ancGroups, eqPresets, showSpatialAudio, showSpatialSound),
        };

        foreach (var group in ancGroups) sections.AncGroups.Add(group);
        foreach (var eq in eqPresets) sections.EqPresets.Add(eq);
        return sections;
    }

    /// <summary>
    /// Maps a protocol ANC mode name (e.g. "Smart", "Deep", "Off") to the selected option in the tree.
    /// Returns the active top-level group (if any) so callers can surface its children.
    /// </summary>
    public static AncModeOption? ApplyAncSelection(IEnumerable<AncModeOption> groups, string? rawProtocolMode)
    {
        var key = NormalizeAncKey(rawProtocolMode);
        AncModeOption? activeGroup = null;
        foreach (var group in groups)
        {
            bool groupSelected = false;
            foreach (var child in group.Children)
            {
                bool selected = !string.IsNullOrEmpty(key) && string.Equals(child.Key, key, StringComparison.OrdinalIgnoreCase);
                child.IsSelected = selected;
                if (selected)
                {
                    groupSelected = true;
                    activeGroup = group;
                }
            }

            if (!group.HasChildren && !string.IsNullOrEmpty(key) &&
                string.Equals(group.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                groupSelected = true;
                activeGroup = group;
            }
            else if (group.HasChildren && groupSelected)
            {
                activeGroup = group;
            }

            group.IsSelected = groupSelected;
        }
        return activeGroup;
    }

    public static string NormalizeAncKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        return raw.Trim() switch
        {
            "Auto" => "Smart",
            "Max" => "Deep",
            _ => raw.Trim(),
        };
    }

    public static string FriendlyAncLabel(string? rawProtocolMode)
    {
        var key = NormalizeAncKey(rawProtocolMode);
        return key switch
        {
            "Smart" => "Auto",
            "Deep" => "Max",
            _ => key,
        };
    }

    private static AncModeOption ProjectAncOption(AncOption option)
    {
        var item = new AncModeOption
        {
            Key = option.Key ?? "",
            Label = string.IsNullOrWhiteSpace(option.Label) ? (option.Key ?? "") : option.Label,
            ProtocolIndex = option.ProtocolIndex,
            Sendable = option.Sendable,
            IsGroupFallback = option.Sendable && option.Children.Count > 0,
        };
        if (option.Children != null)
        {
            foreach (var child in option.Children)
                item.Children.Add(ProjectAncOption(child));
        }
        return item;
    }

    private static bool IsDefaultFallbackOnly(Dictionary<byte, string> eqNames)
    {
        if (eqNames.Count != 1) return false;
        foreach (var kv in eqNames)
            return kv.Key == 0 && string.Equals(kv.Value, DefaultEqLabel, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static string BuildSignature(
        DeviceCapabilities caps,
        List<AncModeOption> ancGroups,
        List<EqPresetOption> eqPresets,
        bool showSpatialAudio,
        bool showSpatialSound)
    {
        var anc = string.Join("|", ancGroups.Select(g =>
            $"{g.Key}:{g.Label}:{g.ProtocolIndex}:{g.Sendable}:{string.Join(",", g.Children.Select(c => $"{c.Key}:{c.Label}:{c.ProtocolIndex}"))}"));
        var eq = string.Join("|", eqPresets.Select(e => $"{e.Id}:{e.Label}"));
        return string.Join(";",
            caps.ModelId, caps.ModelName, caps.Brand,
            anc, eq,
            showSpatialAudio, showSpatialSound,
            caps.HasBassEngine, caps.HasGameMode, caps.HasGameSound,
            caps.HasDualDevice, caps.HasMultiConnectManage, caps.MultiDevicesConnect,
            caps.HasTouchControls, caps.HasKeyFunction,
            caps.HasWearDetection, caps.HasFindDevice);
    }
}
