using System.Linq;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.World;

/// <summary>
/// The food &amp; drink counter. Orders are prepared here automatically; finished orders appear
/// on the counter top and an employee picks them up (oldest first). Some specialities need a hand
/// step first (hold the key: "Draw ketchup heart"), see MenuEntry.HandSeconds.
/// </summary>
public partial class Counter : StaticBody2D, IInteractable
{
    private Bubble _bubble;
    private Sprite2D[] _slots;

    /// <summary>Where an employee stands to pick up orders.</summary>
    public Vector2 ServicePosition => GetNode<Marker2D>("ServicePoint").GlobalPosition;

    public override void _Ready()
    {
        _bubble = GetNode<Bubble>("Bubble");
        _slots = GetNode("ReadySlots").GetChildren().OfType<Sprite2D>().ToArray();
    }

    public override void _Process(double delta)
    {
        var state = GameManager.Instance?.Session?.State;
        if (state == null) return;

        // Show up to N ready orders as items standing on the counter.
        var ready = state.Orders.Where(o => o.Status == OrderStatus.Ready).OrderBy(o => o.Id).ToList();
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i].Visible = i < ready.Count;
            if (i < ready.Count) _slots[i].Frame = (int)Icons.ForItem(ready[i].Item);
        }

        if (state.Orders.Any(o => o.Status == OrderStatus.NeedsHand)) _bubble.ShowIcon(IconId.Heart);
        else if (state.Orders.Any(o => o.Status == OrderStatus.Preparing)) _bubble.ShowIcon(IconId.Hourglass);
        else _bubble.HideBubble();
    }

    public InteractionPrompt? GetPrompt(Player player)
    {
        var state = GameManager.Instance?.Session?.State;
        if (state == null) return null;

        var ready = OldestOrder(state, OrderStatus.Ready);
        var byHand = OldestOrder(state, OrderStatus.NeedsHand);
        var preparing = state.Orders.FirstOrDefault(o => o.Status == OrderStatus.Preparing);
        var me = state.GetPlayer(player.PlayerId);
        bool handsFull = me?.CarriedOrderId != null;

        if (ready != null || byHand != null)
        {
            if (handsFull) return new InteractionPrompt("Hands full", Enabled: false);
            if (ready != null) return new InteractionPrompt($"Pick up {Menu.NameOf(ready.Item)} for {StationName(state, ready)}");
            var entry = Menu.Items[byHand.Item];
            float seconds = entry.HandSeconds * (me != null ? ProgressionRules.HandStepFactor(me) : 1f);
            return new InteractionPrompt($"{entry.HandStep} ({entry.Name})", HoldSeconds: seconds);
        }
        if (preparing != null)
            return new InteractionPrompt($"Preparing {Menu.NameOf(preparing.Item)}...", Enabled: false);
        return null;
    }

    /// <summary>Picking up comes first; with nothing ready, the hold finished a hand step (same order as GetPrompt).</summary>
    public void Interact(Player player)
    {
        var session = GameManager.Instance.Session;
        if (OldestOrder(session.State, OrderStatus.Ready) != null) session.PickUpOrder(player.PlayerId);
        else if (OldestOrder(session.State, OrderStatus.NeedsHand) != null) session.FinishByHand(player.PlayerId);
    }

    private static OrderState OldestOrder(CafeState state, OrderStatus status) =>
        state.Orders.Where(o => o.Status == status).OrderBy(o => o.Id).FirstOrDefault();

    private static string StationName(CafeState state, OrderState order) =>
        state.GetEquipment(order.StationId)?.DisplayName ?? order.StationId;
}
