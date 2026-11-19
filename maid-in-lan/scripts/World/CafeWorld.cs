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

    private Node2D _entities;
    private Node2D _effects;
    private Marker2D _entrance;
    private readonly Dictionary<string, Node2D> _equipmentNodes = new();
    private readonly Dictionary<int, CustomerView> _customers = new();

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

    public override void _Process(double delta) => SyncCustomers();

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
        Vector2 at = node.GlobalPosition + new Vector2(0, -40);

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
        }
    }
}
