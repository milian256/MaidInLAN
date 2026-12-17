using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.Dev;

/// <summary>
/// Developer tool: writes the café level (places to build on + walkable floor) to
/// server/MaidInLAN.Server/level.json, the file the server loads. Run it again after changing the level:
///
///   godot --headless --path maid-in-lan res://scenes/dev/ExportLevel.tscn
///
/// It also checks that the door, counter and every service point stand on walkable floor and can be reached.
/// </summary>
public partial class LevelExporter : Node
{
    public override void _Ready() => _ = Run();

    private async Task Run()
    {
        var main = GD.Load<PackedScene>("res://scenes/main/Main.tscn").Instantiate<GameManager>();
        main.AutoSave = false;
        AddChild(main);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        LevelData level = main.ExportLevel();
        bool ok = Check(level);

        string path = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "server", "MaidInLAN.Server", "level.json"));
        File.WriteAllText(path, level.ToJson());
        GD.Print($"Level written to {path} ({level.Slots.Count} slots, grid {level.GridWidth}x{level.GridHeight}).");
        GD.Print(ok ? "LEVEL OK" : "LEVEL HAS PROBLEMS - see above");
        GetTree().Quit(ok ? 0 : 1);
    }

    private static bool Check(LevelData level)
    {
        var layout = level.ToLayout();
        bool ok = true;

        void Look(string what, Point2 p)
        {
            var (x, y) = layout.Grid.CellOf(p);
            if (!layout.Grid.IsWalkable(x, y)) GD.PushWarning($"{what} stands on a blocked cell ({x},{y}).");
            if (Pathfinder.FindPath(layout.Grid, layout.Door, p) == null)
            {
                GD.PushError($"{what} can not be reached from the door.");
                ok = false;
            }
        }

        Look("Counter", layout.CounterPoint);
        foreach (var (id, point) in layout.ServicePoints) Look($"Service point {id}", point);
        foreach (var (role, point) in layout.IdlePoints) Look($"Idle point {role}", point);

        foreach (var slot in level.Slots.Where(s => s.Kind == SlotKind.PcStation && !layout.ServicePoints.ContainsKey(s.Id)))
        {
            GD.PushError($"PC slot {slot.Id} has no service point.");
            ok = false;
        }
        return ok;
    }
}
