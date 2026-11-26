using Godot;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// Visual representation of one CustomerState: walks in, sits at the PC, walks out.
/// It owns no gameplay data - it only mirrors the state (so it works the same with a server).
/// Customers walk an "L"-shaped route: from the door straight down to the height of their
/// station's aisle point, then sideways along the aisle, then into the chair. The café layout
/// keeps the door column and the aisles free, so no pathfinding is needed.
/// </summary>
public partial class CustomerView : Node2D
{
    /// <summary>customers.png has 8 rows per look: 4 walk rows, then 4 sit rows (see LpcSheet).</summary>
    private const int RowsPerLook = 8;

    /// <summary>How far the sitting sprite is moved so the customer sits ON the chair (tuned by eye).</summary>
    [Export] public Vector2 SitOffset { get; set; } = new(0, 0);

    public int CustomerId { get; private set; }

    private Sprite2D _sprite;
    private Sprite2D _mood;
    private ComputerStation _station;
    private Vector2 _door;
    private Tween _walk;
    private bool _leaving;
    private Vector2 _lastPosition;
    private int _look;
    private Facing _facing = Facing.Down;
    private Sprite2D _shadow;
    private Vector2 _standOffset;
    private float _walkTime;
    private Footsteps _footsteps;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _mood = GetNode<Sprite2D>("Mood");
        _shadow = GetNode<Sprite2D>("Shadow");
        _standOffset = _sprite.Offset;
        _footsteps = Footsteps.Attach(this, volumeDb: -16f); // guests are background noise
    }

    public void Setup(CustomerState customer, ComputerStation station, Vector2 door, float walkTime)
    {
        CustomerId = customer.Id;
        _station = station;
        _door = door;
        _look = customer.Look;

        if (customer.Phase == CustomerPhase.Arriving)
        {
            GlobalPosition = door;
            WalkAlong(walkTime, RouteFromDoor());
        }
        else
        {
            GlobalPosition = SeatSpot();
        }
        _lastPosition = GlobalPosition;
    }

    public override void _Process(double delta)
    {
        var state = GameManager.Instance?.Session?.State;
        var customer = state?.GetCustomer(CustomerId);

        if (customer == null)
        {
            // Removed from the state (e.g. new shift) - disappear unless we are still walking out.
            if (!_leaving) QueueFree();
            return;
        }

        if (customer.Phase == CustomerPhase.Leaving && !_leaving)
        {
            _leaving = true;
            _mood.Visible = true;
            _mood.Frame = (int)(customer.LeftAngry ? IconId.Angry : IconId.Heart);
            var route = RouteFromDoor();
            System.Array.Reverse(route);
            var walkOut = WalkAlong(GameManager.Instance.Rules.WalkTime, route);
            walkOut.Finished += QueueFree;
        }

        UpdatePose();
    }

    private void UpdatePose()
    {
        bool walking = _walk != null && _walk.IsRunning();
        Vector2 moved = GlobalPosition - _lastPosition;
        _lastPosition = GlobalPosition;

        if (walking)
        {
            _facing = FacingExtensions.FromDirection(moved, _facing);
            _walkTime += (float)GetProcessDeltaTime();
            _sprite.Frame = LpcSheet.Walk(_look, RowsPerLook, _facing, _walkTime, true);
            _sprite.Offset = _standOffset;
        }
        else
        {
            // Seated at the PC: back to the camera, facing the monitor.
            _sprite.Frame = LpcSheet.SitOnChair(_look, RowsPerLook, Facing.Up);
            _sprite.Offset = _standOffset + SitOffset;
        }
        _shadow.Visible = walking;
        _footsteps.Update(_walkTime, walking);
    }

    /// <summary>Seat position, nudged 1px up so the chair's backrest is drawn in front of the customer.</summary>
    private Vector2 SeatSpot() => _station.SeatPosition + new Vector2(0, -1);

    private Vector2[] RouteFromDoor()
    {
        var aisle = _station.ApproachPosition;
        return new[] { _door, new Vector2(_door.X, aisle.Y), aisle, SeatSpot() };
    }

    private Tween WalkAlong(float totalTime, params Vector2[] points)
    {
        _walk?.Kill();
        _walk = CreateTween();
        float length = 0;
        for (int i = 1; i < points.Length; i++) length += points[i - 1].DistanceTo(points[i]);
        for (int i = 1; i < points.Length; i++)
        {
            float t = length > 0 ? totalTime * points[i - 1].DistanceTo(points[i]) / length : 0;
            _walk.TweenProperty(this, "global_position", points[i], t);
        }
        return _walk;
    }
}
