using System.Collections.Generic;
using System.Linq;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// Root of Cafe.tscn. Keeps the visible customers in sync with the state and shows
/// world-space feedback (floating "+$7", "CRASH!") for café events.
/// </summary>
public partial class CafeWorld : Node2D
{
    [Export] public PackedScene CustomerScene { get; set; }
    [Export] public PackedScene StaffScene { get; set; }

    /// <summary>Size of one floor tile; also the cell size of the AI's walking grid.</summary>
    private const float CellSize = 32f;

    private Node2D _entities;
    private Node2D _effects;
    private Marker2D _entrance;
    private readonly Dictionary<string, Node2D> _equipmentNodes = new();
    private readonly Dictionary<int, CustomerView> _customers = new();
    private readonly Dictionary<int, StaffView> _staffViews = new();

    public override void _Ready()
    {
        _entities = GetNode<Node2D>("Entities");
        _effects = GetNode<Node2D>("Effects");
        _entrance = GetNode<Marker2D>("Entrance");

        foreach (var station in _entities.GetChildren().OfType<ComputerStation>())
            _equipmentNodes[station.StationId] = station;
        foreach (var rack in _entities.GetChildren().OfType<NetworkRack>())
            _equipmentNodes[rack.EquipmentId] = rack;

        // Keep interaction prompts inside the room's walls.
        var room = GetNode<CollisionPolygon2D>("RoomBounds/Outline");
        var roomRect = new Rect2(room.GlobalPosition + room.Polygon[0], Vector2.Zero);
        foreach (var point in room.Polygon) roomRect = roomRect.Expand(room.GlobalPosition + point);
        foreach (var player in _entities.GetChildren().OfType<Player>())
            player.PromptLimits = roomRect;

        if (GameManager.Instance != null)
            GameManager.Instance.CafeEventRaised += OnCafeEvent;
    }

    public override void _ExitTree()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.CafeEventRaised -= OnCafeEvent;
    }

    public override void _Process(double delta)
    {
        SyncCustomers();
        SyncStaff();
        SyncOtherPlayers();
    }

    private readonly Dictionary<int, RemotePlayerView> _otherPlayers = new();

    /// <summary>Create a view for every other human player.</summary>
    private void SyncOtherPlayers()
    {
        var game = GameManager.Instance;
        var state = game?.Session?.State;
        if (state == null) return;

        foreach (var player in state.Players)
        {
            if (player.Id == game.LocalPlayerId) continue;     // that's me
            if (player.IsAway) continue;                       // left or lost the connection (may come back)
            if (state.GetStaff(player.Id) != null) continue;   // AI staff are drawn already
            if (_otherPlayers.ContainsKey(player.Id)) continue;

            var view = new RemotePlayerView { PlayerId = player.Id };
            _entities.AddChild(view);
            _otherPlayers[player.Id] = view;
            view.TreeExiting += () => _otherPlayers.Remove(player.Id);
        }
    }

    /// <summary>Create a StaffView for each hired employee; views remove themselves when fired.</summary>
    private void SyncStaff()
    {
        var state = GameManager.Instance?.Session?.State;
        if (state == null || StaffScene == null) return;
        foreach (var staff in state.Staff)
        {
            if (_staffViews.ContainsKey(staff.Id)) continue;
            var view = StaffScene.Instantiate<StaffView>();
            view.StaffId = staff.Id;
            _entities.AddChild(view);
            _staffViews[staff.Id] = view;
            int id = staff.Id;
            view.TreeExiting += () => _staffViews.Remove(id);
        }
    }

    // ------------------------------------------------------------------ layout for the AI

    /// <summary>
    /// Describes the level to the game rules: which floor cells are walkable (floor tiles that no
    /// furniture footprint covers) and where the important spots are. Called once by GameManager.
    /// </summary>
    public CafeLayout BuildLayout()
    {
        var floor = GetNode<TileMapLayer>("Floor");
        var used = floor.GetUsedRect();
        var grid = new NavGrid(used.End.X, used.End.Y, CellSize);

        // All furniture footprints in world coordinates.
        var footprints = new List<Vector2[]>();
        foreach (var body in _entities.GetChildren().OfType<StaticBody2D>().Where(b => b.CollisionLayer != 0)) // skip empty slots
        foreach (var shape in body.GetChildren().OfType<CollisionPolygon2D>())
            footprints.Add(shape.Polygon.Select(p => shape.GlobalTransform * p).ToArray());

        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            bool hasFloor = floor.GetCellSourceId(new Vector2I(x, y)) != -1;
            grid.SetBlocked(x, y, !hasFloor || CellTouchesFurniture(x, y, footprints));
        }

        var layout = new CafeLayout
        {
            Grid = grid,
            Door = ToPoint(_entrance.GlobalPosition),
            CounterPoint = ToPoint(_entities.GetNode<Counter>("Counter").ServicePosition),
        };
        foreach (var station in _entities.GetChildren().OfType<ComputerStation>())
            layout.ServicePoints[station.StationId] = ToPoint(station.ApproachPosition);
        foreach (var rack in _entities.GetChildren().OfType<NetworkRack>())
            layout.ServicePoints[rack.EquipmentId] = ToPoint(rack.ServicePosition);
        layout.IdlePoints[StaffRole.Server] = ToPoint(GetNode<Marker2D>("StaffIdle/Server").GlobalPosition);
        layout.IdlePoints[StaffRole.Technician] = ToPoint(GetNode<Marker2D>("StaffIdle/Technician").GlobalPosition);
        return layout;
    }

    /// <summary>Updates every PC spot and lounge spot to show what is built there right now.</summary>
    public void ApplyBuildState(CafeState state)
    {
        foreach (var station in _entities.GetChildren().OfType<ComputerStation>()) station.ApplyBuildState(state);
        foreach (var decor in _entities.GetChildren().OfType<DecorSlot>()) decor.ApplyBuildState(state);
    }

    /// <summary>A cell counts as blocked if its centre or any point near its corners lies in a footprint.</summary>
    private static bool CellTouchesFurniture(int x, int y, List<Vector2[]> footprints)
    {
        var center = new Vector2((x + 0.5f) * CellSize, (y + 0.5f) * CellSize);
        const float inset = 10f;
        Vector2[] samples =
        {
            center, center + new Vector2(-inset, -inset), center + new Vector2(inset, -inset),
            center + new Vector2(-inset, inset), center + new Vector2(inset, inset),
        };
        return footprints.Any(poly => samples.Any(s => Geometry2D.IsPointInPolygon(s, poly)));
    }

    private static Point2 ToPoint(Vector2 v) => new(v.X, v.Y);

    /// <summary>Create a CustomerView for every customer in the state that doesn't have one yet.</summary>
    private void SyncCustomers()
    {
        var state = GameManager.Instance?.Session?.State;
        if (state == null) return;

        foreach (var customer in state.Customers)
        {
            if (_customers.ContainsKey(customer.Id) || customer.Phase == CustomerPhase.Leaving) continue;
            if (!_equipmentNodes.TryGetValue(customer.StationId, out var node) || node is not ComputerStation station)
                continue;

            var view = CustomerScene.Instantiate<CustomerView>();
            _entities.AddChild(view);
            view.Setup(customer, station, _entrance.GlobalPosition, GameManager.Instance.Rules.WalkTime);
            _customers[customer.Id] = view;
            view.TreeExiting += () => _customers.Remove(customer.Id);
        }
    }

    private void OnCafeEvent(CafeEvent e)
    {
        if (e.StationId == null || !_equipmentNodes.TryGetValue(e.StationId, out var node)) return;
        Vector2 at = node.GlobalPosition + new Vector2(0, -70);

        switch (e.Type)
        {
            case CafeEventType.OrderServed:
            case CafeEventType.CustomerLeftHappy:
                FloatingText.Spawn(_effects, at, $"+${e.Amount}", new Color("ffd75e"));
                break;
            case CafeEventType.EquipmentRepaired:
                FloatingText.Spawn(_effects, at, "Fixed!", new Color("6bdc7a"));
                break;
            case CafeEventType.EquipmentBroke:
                FloatingText.Spawn(_effects, at, "CRASH!", new Color("ff4d5e"));
                break;
            case CafeEventType.CustomerLeftAngry:
                FloatingText.Spawn(_effects, at, "Grr!", new Color("ff4d5e"));
                break;
            case CafeEventType.MoeBonus:
                FloatingText.Spawn(_effects, at + new Vector2(0, -14), $"Moe moe kyun! +${e.Amount}", new Color("ff5fa2"));
                break;
        }
    }
}
