using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MaidInLAN.Core;

/// <summary>
/// The café level as plain data: which places can be built on (slots) and where things are (layout).
/// The game exports it from the Godot level (scripts/Dev/LevelExporter.cs) into level.json,
/// and the server loads that file, so both sides agree on slot ids and on where staff can walk.
/// </summary>
public class LevelData
{
    public List<SlotInfo> Slots { get; set; } = new();

    // The NavGrid: one text row per grid row, '#' = blocked, '.' = walkable.
    public int GridWidth { get; set; }
    public int GridHeight { get; set; }
    public float CellSize { get; set; }
    public List<string> BlockedRows { get; set; } = new();

    public Point2 Door { get; set; }
    public Point2 CounterPoint { get; set; }
    public Dictionary<string, Point2> ServicePoints { get; set; } = new();
    public Dictionary<StaffRole, Point2> IdlePoints { get; set; } = new();

    public static LevelData From(IEnumerable<SlotInfo> slots, CafeLayout layout)
    {
        var grid = layout.Grid;
        var rows = new List<string>();
        for (int y = 0; y < grid.Height; y++)
        {
            var row = new StringBuilder();
            for (int x = 0; x < grid.Width; x++) row.Append(grid.IsWalkable(x, y) ? '.' : '#');
            rows.Add(row.ToString());
        }

        return new LevelData
        {
            Slots = slots.ToList(),
            GridWidth = grid.Width,
            GridHeight = grid.Height,
            CellSize = grid.CellSize,
            BlockedRows = rows,
            Door = layout.Door,
            CounterPoint = layout.CounterPoint,
            ServicePoints = new Dictionary<string, Point2>(layout.ServicePoints),
            IdlePoints = new Dictionary<StaffRole, Point2>(layout.IdlePoints),
        };
    }

    public CafeLayout ToLayout()
    {
        var grid = new NavGrid(GridWidth, GridHeight, CellSize);
        for (int y = 0; y < GridHeight && y < BlockedRows.Count; y++)
        for (int x = 0; x < GridWidth && x < BlockedRows[y].Length; x++)
            grid.SetBlocked(x, y, BlockedRows[y][x] == '#');

        return new CafeLayout
        {
            Grid = grid,
            Door = Door,
            CounterPoint = CounterPoint,
            ServicePoints = new Dictionary<string, Point2>(ServicePoints),
            IdlePoints = new Dictionary<StaffRole, Point2>(IdlePoints),
        };
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);
    public static LevelData FromJson(string json) => JsonSerializer.Deserialize<LevelData>(json, Options);
}
