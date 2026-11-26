using Godot;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// Shows one hired employee. Like CustomerView it stores no gameplay data: every frame it copies
/// position, facing, carried item and work progress from the StaffState (the AI lives in Core).
/// </summary>
public partial class StaffView : Node2D
{
    public int StaffId { get; set; }

    private Sprite2D _sprite;
    private Sprite2D _carryIcon;
    private Node2D _workBar;
    private ColorRect _workFill;
    private Label _name;
    private Facing _facing = Facing.Down;
    private float _walkTime;
    private Footsteps _footsteps;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _carryIcon = GetNode<Sprite2D>("CarryIcon");
        _workBar = GetNode<Node2D>("WorkBar");
        _workFill = GetNode<ColorRect>("WorkBar/Fill");
        _name = GetNode<Label>("Name");
        _footsteps = Footsteps.Attach(this, volumeDb: -12f); // quieter than the player
    }

    public override void _Process(double delta)
    {
        var state = GameManager.Instance?.Session?.State;
        var staff = state?.GetStaff(StaffId);
        if (staff == null)
        {
            QueueFree(); // fired
            return;
        }

        var target = new Vector2(staff.Position.X, staff.Position.Y);
        Vector2 moved = target - Position;
        Position = target;
        _name.Text = staff.Name;

        bool walking = staff.Activity == StaffActivity.Walking && moved.LengthSquared() > 0.0001f;
        if (walking)
        {
            _facing = FacingExtensions.FromDirection(moved, _facing);
            _walkTime += (float)delta;
        }
        else
        {
            _walkTime = 0;
        }
        _sprite.Frame = LpcSheet.Walk(staff.Look, 4, _facing, _walkTime, walking); // 4 walk rows per look
        _footsteps.Update(_walkTime, walking);

        var actor = state.GetPlayer(StaffId);
        var order = actor?.CarriedOrderId is int id ? state.GetOrder(id) : null;
        _carryIcon.Visible = order != null;
        if (order != null) _carryIcon.Frame = (int)Icons.ForItem(order.Item);

        _workBar.Visible = staff.Activity == StaffActivity.Working && staff.WorkTimeTotal > 0;
        if (_workBar.Visible)
            _workFill.Size = new Vector2(Mathf.Round(24 * (1 - staff.WorkTimeLeft / staff.WorkTimeTotal)), 3);
    }
}
