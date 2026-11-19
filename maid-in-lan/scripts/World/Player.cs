using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// The employee controlled by this client: movement, picking the nearest interactable,
/// showing its prompt and handling "press" and "hold" interactions.
/// </summary>
public partial class Player : CharacterBody2D
{
    [Export] public int PlayerId { get; set; } = 1;
    [Export] public float Speed { get; set; } = 80f;

    /// <summary>
    /// Isometric floors are drawn squashed to half height, so moving 1 px "up" on screen covers as
    /// much floor as moving 2 px sideways. 0.5 makes walking speed feel equal in every direction
    /// and makes diagonal keys (W+D etc.) follow the floor tiles exactly.
    /// </summary>
    [Export(PropertyHint.Range, "0.3,1,0.05")] public float VerticalScale { get; set; } = 0.5f;

    /// <summary>Row in employee.png: 0 = teal uniform (player 1), 1 = pink uniform (player 2).</summary>
    [Export] public int Look { get; set; }

    public IInteractable CurrentTarget { get; private set; }
    public bool IsHolding => _holdTarget != null;

    private Sprite2D _sprite;
    private Sprite2D _carryIcon;
    private Area2D _sensor;
    private Node2D _prompt;
    private PanelContainer _promptPanel;
    private Label _promptLabel;
    private ProgressBar _holdBar;

    private IInteractable _holdTarget;
    private float _holdTime;
    private float _holdDuration;
    private float _walkTime;
    private bool _facingBack;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite2D");
        _carryIcon = GetNode<Sprite2D>("CarryIcon");
        _sensor = GetNode<Area2D>("InteractionSensor");
        _prompt = GetNode<Node2D>("Prompt");
        _promptPanel = GetNode<PanelContainer>("Prompt/Panel");
        _promptLabel = GetNode<Label>("Prompt/Panel/Label");
        _holdBar = GetNode<ProgressBar>("Prompt/HoldBar");
    }

    public override void _PhysicsProcess(double delta)
    {
        var session = GameManager.Instance?.Session;
        bool shiftRunning = session?.State.Phase == ShiftPhase.Running;

        Vector2 input = Vector2.Zero;
        if (shiftRunning && !IsHolding)
            input = Input.GetVector("move_left", "move_right", "move_up", "move_down");

        Velocity = new Vector2(input.X, input.Y * VerticalScale) * Speed;
        MoveAndSlide();

        UpdateLooks(input, (float)delta, session);

        CurrentTarget = shiftRunning ? FindNearestTarget() : null;
        if (shiftRunning) HandleInteractInput((float)delta);
        else CancelHold();
        UpdatePrompt();
    }

    // ------------------------------------------------------------------ interaction

    private IInteractable FindNearestTarget()
    {
        IInteractable best = null;
        float bestDistance = float.MaxValue;
        foreach (var area in _sensor.GetOverlappingAreas())
        {
            if (area.GetParent() is not IInteractable candidate) continue;
            if (candidate.GetPrompt(this) == null) continue;
            float d = GlobalPosition.DistanceSquaredTo(area.GlobalPosition);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = candidate;
            }
        }
        return best;
    }

    private void HandleInteractInput(float delta)
    {
        if (IsHolding)
        {
            // Walking away or releasing the key cancels a repair.
            if (CurrentTarget != _holdTarget || !Input.IsActionPressed("interact"))
            {
                CancelHold();
                return;
            }
            _holdTime += delta;
            if (_holdTime >= _holdDuration)
            {
                var target = _holdTarget;
                CancelHold();
                target.Interact(this);
            }
            return;
        }

        if (CurrentTarget == null || !Input.IsActionJustPressed("interact")) return;
        var prompt = CurrentTarget.GetPrompt(this);
        if (prompt is not { Enabled: true } p) return;

        if (p.HoldSeconds > 0)
        {
            _holdTarget = CurrentTarget;
            _holdDuration = p.HoldSeconds;
            _holdTime = 0;
        }
        else
        {
            CurrentTarget.Interact(this);
        }
    }

    private void CancelHold()
    {
        _holdTarget = null;
        _holdTime = 0;
    }

    private void UpdatePrompt()
    {
        var prompt = CurrentTarget?.GetPrompt(this);
        _prompt.Visible = prompt != null;
        if (prompt is not InteractionPrompt p) return;

        _prompt.GlobalPosition = CurrentTarget.PromptPosition.Round();
        _promptLabel.Text = p.Enabled ? (p.HoldSeconds > 0 ? $"Hold E: {p.Text}" : $"E: {p.Text}") : p.Text;
        // Shrink the panel to the text and centre it above the target.
        _promptPanel.ResetSize();
        _promptPanel.Position = new Vector2(-Mathf.Round(_promptPanel.Size.X / 2), -_promptPanel.Size.Y);
        _prompt.Modulate = p.Enabled ? Colors.White : new Color(1, 1, 1, 0.65f);
        _holdBar.Visible = IsHolding;
        if (IsHolding) _holdBar.Value = _holdTime / _holdDuration;
    }

    // ------------------------------------------------------------------ visuals

    private void UpdateLooks(Vector2 input, float delta, ICafeSession session)
    {
        bool moving = Velocity.LengthSquared() > 1f;
        if (moving)
        {
            if (Mathf.Abs(input.Y) > 0.1f) _facingBack = input.Y < 0;
            if (Mathf.Abs(input.X) > 0.1f) _sprite.FlipH = input.X < 0;
            _walkTime += delta;
        }
        else
        {
            _walkTime = 0;
        }

        _sprite.Frame = Look * 2 + (_facingBack ? 1 : 0);
        // Tiny hop while walking - cheap but readable "animation".
        _sprite.Position = new Vector2(0, -Mathf.Round(Mathf.Abs(Mathf.Sin(_walkTime * 14f)) * 1.5f));

        var state = session?.State;
        var me = state?.GetPlayer(PlayerId);
        var order = me?.CarriedOrderId is int id ? state.GetOrder(id) : null;
        _carryIcon.Visible = order != null;
        if (order != null)
        {
            _carryIcon.Frame = (int)Icons.ForItem(order.Item);
            _carryIcon.Position = new Vector2(0, -30 + _sprite.Position.Y);
        }
    }
}
