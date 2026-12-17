using System.Linq;
using Godot;
using MaidInLAN.Audio;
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
	/// <summary>Walking speed in pixels per second. Sprinting multiplies it (ShiftRules.SprintSpeedMultiplier).</summary>
	[Export] public float Speed { get; set; } = 140f;

	/// <summary>Row in employee.png: 0 = teal uniform (player 1), 1 = pink uniform (player 2).</summary>
	[Export] public int Look { get; set; }

	/// <summary>Global area the prompt must stay inside (set by CafeWorld to the room). Empty = no limit.</summary>
	public Rect2 PromptLimits { get; set; }

	public IInteractable CurrentTarget { get; private set; }
	public bool IsHolding => _holdTarget != null;

	private Sprite2D _sprite;
	private Sprite2D _carryIcon;
	private Area2D _sensor;
	private Node2D _prompt;
	private PanelContainer _promptPanel;
	private Label _promptLabel;
	private ProgressBar _holdBar;
	private Node2D _staminaBar;
	private ColorRect _staminaFill;
	private CpuParticles2D _sprintDust;
	private Footsteps _footsteps;
	private CollisionShape2D _body;

	private IInteractable _holdTarget;
	private float _holdTime;
	private float _holdDuration;
	private float _walkTime;
	private CanvasItem _highlighted;

	private static readonly Color HighlightColor = new(1.35f, 1.3f, 1.2f);
	private Facing _facing = Facing.Down;

	public override void _Ready()
	{
		_sprite = GetNode<Sprite2D>("Sprite2D");
		_carryIcon = GetNode<Sprite2D>("CarryIcon");
		_sensor = GetNode<Area2D>("InteractionSensor");
		_prompt = GetNode<Node2D>("Prompt");
		_promptPanel = GetNode<PanelContainer>("Prompt/Panel");
		_promptLabel = GetNode<Label>("Prompt/Panel/Label");
		_holdBar = GetNode<ProgressBar>("Prompt/HoldBar");
		_staminaBar = GetNode<Node2D>("StaminaBar");
		_staminaFill = GetNode<ColorRect>("StaminaBar/Fill");
		_sprintDust = GetNode<CpuParticles2D>("SprintDust");
		_footsteps = Footsteps.Attach(this, volumeDb: -6f);
		_body = GetNode<CollisionShape2D>("Body");
	}

	public override void _PhysicsProcess(double delta)
	{
		var session = GameManager.Instance?.Session;
		bool shiftRunning = session?.State.Phase == ShiftPhase.Running;
		StepOutOfNewFurniture();

		Vector2 input = Vector2.Zero;
		if (shiftRunning && !IsHolding)
			input = Input.GetVector("move_left", "move_right", "move_up", "move_down");

		// The stamina rule lives in Core: we only tell it what the player is trying to do,
		// then read back whether sprinting is allowed this frame.
		bool isMoving = input != Vector2.Zero;
		if (shiftRunning)
			session.UpdateMovement(PlayerId, isMoving, Input.IsActionPressed("sprint"), delta);
		bool sprinting = session?.State.GetPlayer(PlayerId)?.IsSprinting == true;

		var me = session?.State.GetPlayer(PlayerId);
		float speed = Speed
					  * (me != null ? ProgressionRules.SpeedMultiplier(me) : 1f)       // Speed attribute
					  * (sprinting ? GameManager.Instance.Rules.SprintSpeedMultiplier : 1f);
		Velocity = input * speed;
		MoveAndSlide();

		// Tell the session where we are now (after moving), so it is in the state for everyone.
		session?.ReportPosition(PlayerId, new Point2(GlobalPosition.X, GlobalPosition.Y));

		UpdateLooks(input, (float)delta, session);

		CurrentTarget = shiftRunning ? FindNearestTarget() : null;
		if (shiftRunning) HandleInteractInput((float)delta);
		else CancelHold();
		UpdatePrompt();
	}

	// ------------------------------------------------------------------ built on top of us

	/// <summary>
	/// A PC or a piece of furniture can be built on the spot where we stand (by us, or online by a friend).
	/// Its collision then appears around us and MoveAndSlide can't get us out, so we step to the nearest
	/// free floor cell. Walking never gets us inside furniture, so this only happens after building.
	/// </summary>
	private void StepOutOfNewFurniture()
	{
		if (!IsInsideFurniture(GlobalPosition)) return;

		Node node = GetParent();
		while (node != null && node is not CafeWorld) node = node.GetParent();
		if (node is not CafeWorld cafe) return;

		// The walking grid of the café as it is built right now (furniture cells are not walkable).
		var grid = cafe.BuildLayout().Grid;
		var here = GlobalPosition;
		var free = Enumerable.Range(0, grid.Width * grid.Height)
			.Select(i => (X: i % grid.Width, Y: i / grid.Width))
			.Where(c => grid.IsWalkable(c.X, c.Y))
			.Select(c => cafe.ToGlobal(new Vector2(grid.CenterOf(c.X, c.Y).X, grid.CenterOf(c.X, c.Y).Y)))
			.OrderBy(p => p.DistanceSquaredTo(here))
			.FirstOrDefault(p => !IsInsideFurniture(p), here);
		GlobalPosition = free;
	}

	/// <summary>Would our body overlap a built PC or piece of furniture at this point? (Walls don't count.)</summary>
	private bool IsInsideFurniture(Vector2 at)
	{
		var query = new PhysicsShapeQueryParameters2D
		{
			Shape = _body.Shape,
			Transform = new Transform2D(_body.GlobalRotation, at + (_body.GlobalPosition - GlobalPosition)),
			CollisionMask = CollisionMask,
			Exclude = new Godot.Collections.Array<Rid> { GetRid() },
		};
		foreach (var hit in GetWorld2D().DirectSpaceState.IntersectShape(query, 8))
			if (hit["collider"].AsGodotObject() is ComputerStation or DecorSlot) return true;
		return false;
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

	private void UpdateHighlight()
	{
		var target = CurrentTarget as CanvasItem;
		if (target == _highlighted) return;
		if (IsInstanceValid(_highlighted)) _highlighted.Modulate = Colors.White;
		_highlighted = target;
		if (_highlighted != null) _highlighted.Modulate = HighlightColor;
	}

	private void UpdatePrompt()
	{
		UpdateHighlight();
		var prompt = CurrentTarget?.GetPrompt(this);
		_prompt.Visible = prompt != null;
		if (prompt is not InteractionPrompt p) return;

		// The prompt floats above our own head (above the carried item, if any), so it is never
		// hidden behind walls or UI. The target itself is highlighted, see UpdateHighlight.
		_prompt.GlobalPosition = GlobalPosition + new Vector2(0, _carryIcon.Visible ? -70 : -56);
		_promptLabel.Text = p.Enabled ? (p.HoldSeconds > 0 ? $"Hold E: {p.Text}" : $"E: {p.Text}") : p.Text;
		// Shrink the panel to the text and centre it above the target.
		_promptPanel.ResetSize();
		_promptPanel.Position = new Vector2(-Mathf.Round(_promptPanel.Size.X / 2), -_promptPanel.Size.Y);
		if (PromptLimits.HasArea())
		{
			// Slide the label sideways instead of letting it stick out of the room (e.g. under the HUD).
			float left = _prompt.GlobalPosition.X + _promptPanel.Position.X;
			float clamped = Mathf.Clamp(left, PromptLimits.Position.X, PromptLimits.End.X - _promptPanel.Size.X);
			_promptPanel.Position += new Vector2(Mathf.Round(clamped - left), 0);
		}
		_prompt.Modulate = p.Enabled ? Colors.White : new Color(1, 1, 1, 0.65f);
		_holdBar.Visible = IsHolding;
		if (IsHolding) _holdBar.Value = _holdTime / _holdDuration;
	}

	// ------------------------------------------------------------------ visuals

	private static readonly Color StaminaColor = new("ffd75e");
	private static readonly Color ExhaustedColor = new("ff4d5e");

	/// <summary>Small bar under the feet, only visible while stamina is not full.</summary>
	private void UpdateStamina(PlayerState me)
	{
		_sprintDust.Emitting = me?.IsSprinting == true;
		bool show = me != null && me.Stamina < me.MaxStamina;
		_staminaBar.Visible = show;
		if (!show) return;

		float fullWidth = _staminaBar.GetNode<ColorRect>("Back").Size.X;
		_staminaFill.Size = new Vector2(Mathf.Round(fullWidth * me.Stamina / me.MaxStamina), _staminaFill.Size.Y);
		// Blink red while exhausted so it is clear why sprinting stopped working.
		bool blinkOn = (Time.GetTicksMsec() / 200) % 2 == 0;
		_staminaFill.Color = me.IsExhausted ? (blinkOn ? ExhaustedColor : ExhaustedColor.Darkened(0.4f)) : StaminaColor;
	}

	private void UpdateLooks(Vector2 input, float delta, ICafeSession session)
	{
		var state = session?.State;
		bool moving = Velocity.LengthSquared() > 1f;
		if (moving)
		{
			_facing = FacingExtensions.FromDirection(input, _facing);
			bool sprinting = state?.GetPlayer(PlayerId)?.IsSprinting == true;
			_walkTime += delta * (sprinting ? 1.6f : 1f); // legs move faster while sprinting
		}
		else
		{
			_walkTime = 0;
		}

		// employee.png: 4 walk rows per look (see LpcSheet)
		_sprite.Frame = LpcSheet.Walk(Look, 4, _facing, _walkTime, moving);
		_footsteps.Update(_walkTime, moving);

		var me = state?.GetPlayer(PlayerId);
		UpdateStamina(me);
		var order = me?.CarriedOrderId is int id ? state.GetOrder(id) : null;
		_carryIcon.Visible = order != null;
		if (order != null)
		{
			_carryIcon.Frame = (int)Icons.ForItem(order.Item);
			_carryIcon.Position = new Vector2(0, -58);
		}
	}
}
