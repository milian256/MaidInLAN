using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>The café's router/server rack. When it crashes every customer lags until it is rebooted.</summary>
public partial class NetworkRack : StaticBody2D, IInteractable
{
    [Export] public string EquipmentId { get; set; } = LocalCafeSession.NetworkId;

    private const int FrameOkA = 2, FrameOkB = 3, FrameBroken = 4;

    private Sprite2D _sprite;
    private Bubble _bubble;
    private float _time;

    /// <summary>Where an employee stands to reboot the router.</summary>
    public Vector2 ServicePosition => GetNode<Marker2D>("ServicePoint").GlobalPosition;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _bubble = GetNode<Bubble>("Bubble");
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        var equipment = GameManager.Instance?.Session?.State.GetEquipment(EquipmentId);
        if (equipment == null) return;

        if (equipment.IsBroken)
        {
            _sprite.Frame = FrameBroken;
            // Blink the whole rack red-ish so it is noticeable from across the room.
            _sprite.Modulate = (int)(_time * 4) % 2 == 0 ? new Color(1.4f, 0.8f, 0.8f) : Colors.White;
            _bubble.ShowIcon(IconId.WifiBad);
        }
        else
        {
            _sprite.Frame = (int)(_time * 2) % 2 == 0 ? FrameOkA : FrameOkB;
            _sprite.Modulate = Colors.White;
            _bubble.HideBubble();
        }
    }

    public InteractionPrompt? GetPrompt(Player player)
    {
        var game = GameManager.Instance;
        var equipment = game?.Session?.State.GetEquipment(EquipmentId);
        if (equipment == null || !equipment.IsBroken) return null;
        var me = game.Session.State.GetPlayer(player.PlayerId);
        float factor = me != null ? ProgressionRules.RepairTimeFactor(me) : 1f; // Repair attribute
        return new InteractionPrompt("Reboot router", HoldSeconds: game.Rules.NetworkRepairSeconds * factor);
    }

    public void Interact(Player player) =>
        GameManager.Instance.Session.RepairEquipment(player.PlayerId, EquipmentId);
}
