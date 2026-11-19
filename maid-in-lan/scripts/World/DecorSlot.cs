using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// A lounge spot where furniture can be placed in build mode. Shows whatever DecorItem the slot
/// state holds; collision only exists while something stands there.
/// To add a spot: instance DecorSlot.tscn in Cafe.tscn with a unique SlotId.
/// </summary>
public partial class DecorSlot : StaticBody2D
{
    public const string Group = "decor_slots";

    [Export] public string SlotId { get; set; } = "lounge1";
    [Export] public string DisplayName { get; set; } = "Lounge 1";
    [Export] public DecorItem StartItem { get; set; } = DecorItem.None;

    private Sprite2D _sprite;
    private CollisionPolygon2D _footprint;
    private BuildSlotMarker _marker;
    private DecorItem _shown = (DecorItem)(-1);

    public override void _Ready()
    {
        AddToGroup(Group);
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _footprint = GetNode<CollisionPolygon2D>("Footprint");
        _marker = GetNode<BuildSlotMarker>("BuildSlotMarker");
        Display(StartItem);
    }

    public override void _Process(double delta)
    {
        var state = GameManager.Instance?.Session?.State;
        if (state != null) ApplyBuildState(state);
    }

    public void ApplyBuildState(CafeState state)
    {
        var item = state.GetSlot(SlotId)?.Decor ?? StartItem;
        if (item != _shown) Display(item);
        _marker.UpdateMarker(DisplayName, isEmpty: item == DecorItem.None);
    }

    private void Display(DecorItem item)
    {
        _shown = item;
        _sprite.Visible = item != DecorItem.None;
        // Frame in decor.png and half the width of the footprint for each item.
        (int frame, float halfWidth) = item switch
        {
            DecorItem.Beanbag => (0, 16f),
            DecorItem.Plant => (3, 10f),
            DecorItem.VendingMachine => (4, 21f),
            DecorItem.ArcadeCabinet => (5, 19f),
            _ => (0, 0f),
        };
        _sprite.Frame = frame;
        _footprint.Polygon = new[]
        {
            new Vector2(-halfWidth, -14), new Vector2(halfWidth, -14), new Vector2(halfWidth, 0), new Vector2(-halfWidth, 0),
        };
        CollisionLayer = item != DecorItem.None ? 1u : 0u;
    }
}
