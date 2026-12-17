using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// A gaming PC with its desk and chair. Shows the PC/customer status bubble and handles the
/// interactions for the customer sitting here (take order, serve) and for repairs.
/// To add a PC: instance ComputerStation.tscn in Cafe.tscn and give it a unique StationId.
/// </summary>
public partial class ComputerStation : StaticBody2D, IInteractable
{
    public const string Group = "stations";

    [Export] public string StationId { get; set; } = "pc1";
    [Export] public string DisplayName { get; set; } = "PC 1";

    /// <summary>False = an empty spot where a PC can be bought in build mode.</summary>
    [Export] public bool BuiltAtStart { get; set; } = true;

    private const int FrameGameA = 0, FrameGameB = 1, FrameBroken = 2, FrameOff = 3;

    private Sprite2D _desk;
    private Sprite2D _chair;
    private Area2D _interactionArea;
    private BuildSlotMarker _marker;
    private int _level = 1;
    private Bubble _bubble;
    private Marker2D _seat;
    private Marker2D _approach;
    private float _time;

    /// <summary>Where a seated customer is drawn (the chair).</summary>
    public Vector2 SeatPosition => _seat.GlobalPosition;

    /// <summary>A walkable spot in the aisle next to the chair, used by walking customers.</summary>
    public Vector2 ApproachPosition => _approach.GlobalPosition;

    public override void _Ready()
    {
        AddToGroup(Group);
        _desk = GetNode<Sprite2D>("Desk");
        _chair = GetNode<Sprite2D>("Chair");
        _interactionArea = GetNode<Area2D>("InteractionArea");
        _marker = GetNode<BuildSlotMarker>("BuildSlotMarker");
        SetBuilt(BuiltAtStart ? 1 : 0);
        _bubble = GetNode<Bubble>("Bubble");
        _seat = GetNode<Marker2D>("Seat");
        _approach = GetNode<Marker2D>("Approach");
    }

    /// <summary>Shows/hides the PC and turns its collision on or off according to the slot's level.</summary>
    public void ApplyBuildState(CafeState state)
    {
        int level = state.GetSlot(StationId)?.Level ?? (BuiltAtStart ? 1 : 0);
        if (level != _level) SetBuilt(level);
        _marker.UpdateMarker(DisplayName, isEmpty: _level == 0);
    }

    private void SetBuilt(int level)
    {
        _level = level;
        bool built = level > 0;
        _desk.Visible = _chair.Visible = built;
        CollisionLayer = built ? 1u : 0u;          // empty spots can be walked over
        _interactionArea.Monitorable = built;
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        var state = GameManager.Instance?.Session?.State;
        if (state != null) ApplyBuildState(state);
        var equipment = state?.GetEquipment(StationId);
        if (equipment == null) return;

        var customer = state.GetCustomerAtStation(StationId);
        bool seated = customer != null && customer.Phase != CustomerPhase.Arriving;

        int column;
        if (equipment.IsBroken) column = FrameBroken;
        else if (seated) column = (int)(_time * 3) % 2 == 0 ? FrameGameA : FrameGameB;
        else column = FrameOff;
        // station.png has one row per upgrade level
        _desk.Frame = (Mathf.Clamp(_level, 1, BuildCatalog.MaxLevel) - 1) * _desk.Hframes + column;

        UpdateBubble(state, equipment, customer, seated);
    }

    private void UpdateBubble(CafeState state, EquipmentState equipment, CustomerState customer, bool seated)
    {
        float? patience = customer != null && customer.PatienceMax > 0 ? customer.Patience / customer.PatienceMax : null;

        if (equipment.IsBroken)
            _bubble.ShowIcon(IconId.Wrench, seated ? patience : null);
        else if (customer?.Phase == CustomerPhase.WantsToOrder)
            _bubble.ShowIcon(IconId.Exclaim, patience);
        else if (customer?.Phase == CustomerPhase.WaitingForOrder && customer.WantedItem is MenuItem item)
            _bubble.ShowIcon(Icons.ForItem(item), patience);
        else if (seated && customer.Phase == CustomerPhase.Playing && state.IsNetworkDown)
            _bubble.ShowIcon(IconId.WifiBad);
        else
            _bubble.HideBubble();
    }

    // ------------------------------------------------------------------ IInteractable

    public InteractionPrompt? GetPrompt(Player player)
    {
        var game = GameManager.Instance;
        var state = game?.Session?.State;
        var equipment = state?.GetEquipment(StationId);
        if (equipment == null) return null;

        if (equipment.IsBroken)
        {
            float seconds = game.Rules.ComputerRepairSeconds * RepairFactor(state, player);
            return new InteractionPrompt($"Repair {DisplayName}", HoldSeconds: seconds);
        }

        var customer = state.GetCustomerAtStation(StationId);
        if (customer == null) return null;

        if (CanSayMoe(state, player, customer)) return new InteractionPrompt("Moe moe kyun!");

        switch (customer.Phase)
        {
            case CustomerPhase.WantsToOrder:
                return new InteractionPrompt("Take order");

            case CustomerPhase.WaitingForOrder:
                string wanted = customer.WantedItem is MenuItem w ? Menu.NameOf(w) : "order";
                var carried = CarriedOrder(state, player);
                if (carried == null) return new InteractionPrompt($"Waiting for {wanted}", Enabled: false);
                if (carried.CustomerId == customer.Id) return new InteractionPrompt($"Serve {wanted}");
                return new InteractionPrompt($"Wants {wanted}, not this", Enabled: false);

            default:
                return null;
        }
    }

    public void Interact(Player player)
    {
        var session = GameManager.Instance.Session;
        var state = session.State;
        var equipment = state.GetEquipment(StationId);
        if (equipment == null) return;

        if (equipment.IsBroken)
        {
            session.RepairEquipment(player.PlayerId, StationId);
            return;
        }

        var customer = state.GetCustomerAtStation(StationId);
        if (customer != null && CanSayMoe(state, player, customer)) session.MoeMoeKyun(player.PlayerId);
        else if (customer?.Phase == CustomerPhase.WantsToOrder) session.TakeOrder(player.PlayerId, customer.Id);
        else if (customer?.Phase == CustomerPhase.WaitingForOrder) session.ServeOrder(player.PlayerId, customer.Id);
    }

    /// <summary>We just served this customer a speciality and the short "Moe moe kyun!" window is still open.</summary>
    private static bool CanSayMoe(CafeState state, Player player, CustomerState customer) =>
        state.GetPlayer(player.PlayerId) is { MoeTimeLeft: > 0 } me && me.MoeCustomerId == customer.Id;

    /// <summary>The Repair attribute makes repairs faster.</summary>
    private static float RepairFactor(CafeState state, Player player) =>
        state.GetPlayer(player.PlayerId) is { } p ? ProgressionRules.RepairTimeFactor(p) : 1f;

    private static OrderState CarriedOrder(CafeState state, Player player) =>
        state.GetPlayer(player.PlayerId)?.CarriedOrderId is int id ? state.GetOrder(id) : null;
}
