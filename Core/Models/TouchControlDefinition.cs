using System;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// One per-gesture entry from a catalog model's <c>touchControls</c> block
/// (<c>function.control</c>, <c>callControl</c>, <c>musicControl</c> or <c>controlList</c>).
/// </summary>
public sealed class TouchControlDefinition
{
    /// <summary>Catalog group: <c>media</c>, <c>call</c>, <c>music</c> or <c>lists</c>.</summary>
    public string Group { get; init; } = "";
    public int Ear { get; init; }
    public int Action { get; init; }
    public long Support { get; init; }
    public bool ShowEar { get; init; }
    public int? DefaultFunction { get; init; }
    public int? MinSelectCount { get; init; }
}
