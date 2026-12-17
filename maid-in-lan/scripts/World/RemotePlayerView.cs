using Godot;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>Draws ANOTHER player, wherever the server says they are.</summary>
public partial class RemotePlayerView : Node2D
{
    public int PlayerId { get; set; }

    private Sprite2D _sprite;
    private Facing _facing = Facing.Down;
    private float _walkTime;

    public override void _Ready()
    {
        _sprite = new Sprite2D
        {
            Texture = GD.Load<Texture2D>("res://art/characters/employee.png"),
            Centered = false,
            Offset = new Vector2(-32, -61),
            Hframes = 9,
            Vframes = 16,
        };
        AddChild(_sprite);
    }

    public override void _Process(double delta)
    {
        var player = GameManager.Instance?.Session?.State.GetPlayer(PlayerId);
        if (player == null || player.IsAway)
        {
            QueueFree(); // they left (a new view is made if they come back)
            return;
        }

        var target = new Vector2(player.Position.X, player.Position.Y);
        Visible = target != Vector2.Zero; // (0, 0) means: no position received yet

        // Glide towards the newest position instead of jumping there
        Vector2 before = Position;
        Position = Position.DistanceTo(target) > 100
            ? target
            : Position.Lerp(target, Mathf.Min(1f, 15f * (float)delta));
        Vector2 moved = Position - before;

        bool walking = moved.Length() > 0.3f;
        if (walking) _facing = FacingExtensions.FromDirection(moved, _facing);
        _walkTime = walking ? _walkTime + (float)delta : 0;
        _sprite.Frame = LpcSheet.Walk(1, 4, _facing, _walkTime, walking); // look 1 = pink uniform
    }
}
