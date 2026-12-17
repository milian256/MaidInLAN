using System.Collections.Generic;
using System.Linq;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

/// <summary>
/// Tests for the maid-café specialities: the hand step at the counter (e.g. the ketchup heart on omurice)
/// and the "Moe moe kyun!" bonus right after serving one.
/// </summary>
public class HandStepAndMoeTests
{
    /// <summary>A running day with one customer at PC 1 who wants <paramref name="item"/> (the order is taken).</summary>
    private static (LocalCafeSession Session, CustomerState Customer, OrderState Order) TakenOrder(MenuItem item)
    {
        var session = new LocalCafeSession(new List<SlotInfo> { new("pc1", "PC 1", SlotKind.PcStation) }, seed: 1);
        session.StartShift();
        session.DebugSpawnCustomer("pc1");
        var customer = session.State.GetCustomerAtStation("pc1");
        customer.Phase = CustomerPhase.WantsToOrder;
        customer.WantedItem = item;
        session.TakeOrder(1, customer.Id);
        return (session, customer, session.State.GetOrderForCustomer(customer.Id));
    }

    private static void Run(LocalCafeSession session, float seconds)
    {
        for (float t = 0; t < seconds; t += 0.05f) session.Update(0.05);
    }

    [Fact]
    public void Omurice_WaitsForTheKetchupHeart_AfterTheStove()
    {
        var (session, _, order) = TakenOrder(MenuItem.Omurice);
        var events = new List<CafeEvent>();
        session.EventRaised += e => events.Add(e);

        Run(session, Menu.Items[MenuItem.Omurice].PrepSeconds + 0.2f);
        Assert.Equal(OrderStatus.NeedsHand, order.Status);
        Assert.Contains(events, e => e.Type == CafeEventType.OrderNeedsHand);

        session.FinishByHand(1);
        Assert.Equal(OrderStatus.Ready, order.Status);
    }

    [Fact]
    public void Coffee_HasNoHandStep()
    {
        var (session, _, order) = TakenOrder(MenuItem.Coffee);
        Run(session, Menu.Items[MenuItem.Coffee].PrepSeconds + 0.2f);
        Assert.Equal(OrderStatus.Ready, order.Status);
    }

    [Fact]
    public void FinishByHand_WithFullHands_IsRejected()
    {
        var (session, _, order) = TakenOrder(MenuItem.Parfait);
        Run(session, 1f);
        session.State.GetPlayer(1).CarriedOrderId = 12345; // pretend to carry something else
        var events = new List<CafeEvent>();
        session.EventRaised += e => events.Add(e);

        session.FinishByHand(1);

        Assert.Equal(OrderStatus.NeedsHand, order.Status);
        Assert.Contains(events, e => e.Type == CafeEventType.ActionRejected && e.PlayerId == 1);
    }

    /// <summary>Takes the order, waits for it, finishes the hand step if needed, picks it up and serves it.</summary>
    private static (LocalCafeSession Session, CustomerState Customer) Served(MenuItem item)
    {
        var (session, customer, order) = TakenOrder(item);
        Run(session, Menu.Items[item].PrepSeconds + 0.2f);
        if (order.Status == OrderStatus.NeedsHand) session.FinishByHand(1);
        session.PickUpOrder(1);
        session.ServeOrder(1, customer.Id);
        Assert.Equal(CustomerPhase.Playing, customer.Phase);
        return (session, customer);
    }

    [Fact]
    public void MoeMoeKyun_RightAfterServingASpeciality_GivesATip()
    {
        var (session, customer) = Served(MenuItem.MelonSoda);
        int money = session.State.Money;
        var events = new List<CafeEvent>();
        session.EventRaised += e => events.Add(e);

        session.MoeMoeKyun(1);

        Assert.Equal(money + session.Rules.MoeTip, session.State.Money);
        Assert.Contains(events, e => e.Type == CafeEventType.MoeBonus && e.CustomerId == customer.Id);
        Assert.Null(session.State.GetPlayer(1).MoeCustomerId);
    }

    [Fact]
    public void MoeMoeKyun_OnlyOnce_AndNotTooLate()
    {
        var (once, _) = Served(MenuItem.StrawberryCake);
        once.MoeMoeKyun(1);
        int money = once.State.Money;
        once.MoeMoeKyun(1);
        Assert.Equal(money, once.State.Money);

        var (late, _) = Served(MenuItem.StrawberryCake);
        Run(late, late.Rules.MoeWindowSeconds + 0.1f);
        money = late.State.Money;
        late.MoeMoeKyun(1);
        Assert.Equal(money, late.State.Money);
    }

    [Fact]
    public void NormalItems_HaveNoMoeBonus()
    {
        var (session, _) = Served(MenuItem.Coffee);
        Assert.Equal(0, session.State.GetPlayer(1).MoeTimeLeft);
        int money = session.State.Money;
        session.MoeMoeKyun(1);
        Assert.Equal(money, session.State.Money);
    }

    [Fact]
    public void HiredServer_DoesTheHandStep()
    {
        var level = TestLevel.Get();
        var session = new LocalCafeSession(level.Slots, seed: 1) { Layout = level.ToLayout() };
        session.State.Money = 1000;
        session.State.Candidates.Add(new StaffState { Id = 900, Name = "Mika", Role = StaffRole.Server, Speed = 120, Skill = 1, DailyWage = 10 });
        session.HireStaff(900, 1);
        session.StartShift();

        session.DebugSpawnCustomer("pc1");
        var customer = session.State.GetCustomerAtStation("pc1");
        customer.Phase = CustomerPhase.WantsToOrder;
        customer.WantedItem = MenuItem.Omurice;
        session.TakeOrder(1, customer.Id);
        var order = session.State.GetOrderForCustomer(customer.Id);

        // Nobody human touches it: the employee draws the heart, picks it up and serves it.
        Run(session, 30f);
        Assert.True(session.State.GetOrder(order.Id) == null || order.Status != OrderStatus.NeedsHand,
            $"order still {order.Status}");
        Assert.True(customer.OrdersReceived > 0, "the employee did not serve the omurice");
    }
}
