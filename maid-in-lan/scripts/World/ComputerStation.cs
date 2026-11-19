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

    private const int FrameGameA = 0, FrameGameB = 1, FrameBroken = 2, FrameOff = 3;

    private Sprite2D _desk;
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
        _bubble = GetNode<Bubble>("Bubble");
        _seat = GetNode<Marker2D>("Seat");
        _approach = GetNode<Marker2D>("Approach");
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        var state = GameManager.Instance?.Session?.State;
        var equipment = state?.GetEquipment(StationId);
        if (equipment == null) return;

        var customer = state.GetCustomerAtStation(StationId);
        bool seated = customer != null && customer.Phase != CustomerPhase.Arriving;

        if (equipment.IsBroken) _desk.Frame = FrameBroken;
        else if (seated) _desk.Frame = (int)(_time * 3) % 2 == 0 ? FrameGameA : FrameGameB;
        else _desk.Frame = FrameOff;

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
        if (customer?.Phase == CustomerPhase.WantsToOrder) session.TakeOrder(player.PlayerId, customer.Id);
        else if (customer?.Phase == CustomerPhase.WaitingForOrder) session.ServeOrder(player.PlayerId, customer.Id);
    }

    /// <summary>The Repair attribute makes repairs faster.</summary>
    private static float RepairFactor(CafeState state, Player player) =>
        state.GetPlayer(player.PlayerId) is { } p ? ProgressionRules.RepairTimeFactor(p) : 1f;

    private static OrderState CarriedOrder(CafeState state, Player player) =>
        state.GetPlayer(player.PlayerId)?.CarriedOrderId is int id ? state.GetOrder(id) : null;
}
