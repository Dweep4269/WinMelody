using System;

namespace BudsTrayApp.Core.Models;

/// <summary>
/// Device-side EQ profile item parsed from 0x0122 getAllEqInfo response.
/// </summary>
public class EqInfoEntry
{
    public byte EqId { get; set; }
    public int MinValue { get; set; } = -6;
    public int MaxValue { get; set; } = 6;
    public string Name { get; set; } = "";
    public bool IsSelected { get; set; }
    public int[] Frequencies { get; set; } = Array.Empty<int>();
    public int[] Gains { get; set; } = Array.Empty<int>();
}
