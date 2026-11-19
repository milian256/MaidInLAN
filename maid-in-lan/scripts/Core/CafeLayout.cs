using System.Collections.Generic;

namespace MaidInLAN.Core;

/// <summary>
/// Where things are in the café, in world pixels: everything the AI needs to walk around.
/// The Godot client reads it from the level scene; the server will load it from layout data.
/// </summary>
public class CafeLayout
{
    public NavGrid Grid { get; set; }
    public Point2 Door { get; set; }
    /// <summary>Where an employee stands to serve a PC's customer or repair the PC (the aisle spot).</summary>
    public Dictionary<string, Point2> ServicePoints { get; set; } = new();
    public Point2 CounterPoint { get; set; }
    /// <summary>Where each role waits when there is nothing to do.</summary>
    public Dictionary<StaffRole, Point2> IdlePoints { get; set; } = new();
}
