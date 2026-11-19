using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// Visual representation of one CustomerState: walks in, sits at the PC, walks out.
/// It owns no gameplay data - it only mirrors the state (so it works the same with a server).
/// Customers walk in straight lines via the aisle point of their station; no pathfinding needed.
/// </summary>
public partial class CustomerView : Node2D
{
    private const int FrameFront = 0, FrameBack = 1, FrameSitting = 2;

    public int CustomerId { get; private set; }

    private Sprite2D _sprite;
    private Sprite2D _mood;
    private ComputerStation _station;
    private Vector2 _door;
    private Tween _walk;
    private bool _leaving;
    private Vector2 _lastPosition;
    private int _look;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _mood = GetNode<Sprite2D>("Mood");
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
            WalkAlong(walkTime, door, station.ApproachPosition, SeatSpot());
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
            var walkOut = WalkAlong(GameManager.Instance.Rules.WalkTime, GlobalPosition, _station.ApproachPosition, _door);
            walkOut.Finished += QueueFree;
        }

        UpdatePose();
    }

    private void UpdatePose()
    {
        bool walking = _walk != null && _walk.IsRunning();
        Vector2 moved = GlobalPosition - _lastPosition;
        _lastPosition = GlobalPosition;

        int column = FrameSitting;
        if (walking)
        {
            column = moved.Y < 0 ? FrameBack : FrameFront;
            if (Mathf.Abs(moved.X) > 0.01f) _sprite.FlipH = moved.X < 0;
        }
        else
        {
            _sprite.FlipH = false;
        }
        _sprite.Frame = _look * 3 + column;
    }

    /// <summary>Seat position, nudged 1px up so the chair's backrest is drawn in front of the customer.</summary>
    private Vector2 SeatSpot() => _station.SeatPosition + new Vector2(0, -1);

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
