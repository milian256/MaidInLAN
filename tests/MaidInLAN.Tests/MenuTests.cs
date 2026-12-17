using System;
using System.Collections.Generic;
using System.Linq;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

/// <summary>Tests for the maid-café menu: kitchen equipment (BuyKitchen), prestige unlocks and evening-only alcohol.</summary>
public class MenuTests
{
    private static LocalCafeSession NewCafe(int money = 1000, int prestige = 0)
    {
        var session = new LocalCafeSession(new List<SlotInfo>(), seed: 1);
        session.State.Money = money;
        session.State.Prestige = prestige;
        return session;
    }

    [Fact]
    public void EveryMenuItemHasAnEntry_AndEveryMachineMakesSomething()
    {
        foreach (MenuItem item in Enum.GetValues<MenuItem>())
            Assert.True(Menu.Items.ContainsKey(item), $"{item} has no Menu entry");
        foreach (KitchenItem machine in Enum.GetValues<KitchenItem>())
        {
            Assert.True(BuildCatalog.Kitchen.ContainsKey(machine), $"{machine} has no BuildCatalog entry");
            Assert.Contains(Menu.Items.Values, m => m.Needs == machine);
        }
    }

    [Fact]
    public void NewItem_IsOnlyOrdered_AfterItsEquipmentWasBought()
    {
        var session = NewCafe();
        Assert.DoesNotContain(MenuItem.GreenTea, Menu.Orderable(session.State, hour: 15));

        session.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);

        Assert.Contains(KitchenItem.TeaKettle, session.State.Kitchen);
        Assert.Equal(1000 - BuildCatalog.Kitchen[KitchenItem.TeaKettle].Cost, session.State.Money);
        Assert.Contains(MenuItem.GreenTea, Menu.Orderable(session.State, hour: 15));
    }

    [Fact]
    public void BuyKitchen_BeforeTheCafeLevelUnlocksIt_IsRejected()
    {
        var session = NewCafe(); // café level 1, the dessert fridge needs level 4
        var events = new List<CafeEvent>();
        session.EventRaised += e => events.Add(e);

        session.BuyKitchen(KitchenItem.DessertFridge, playerId: 2);

        Assert.Empty(session.State.Kitchen);
        Assert.Equal(1000, session.State.Money);
        Assert.Contains(events, e => e.Type == CafeEventType.ActionRejected && e.PlayerId == 2);
    }

    [Fact]
    public void BuyKitchen_WithTooLittleMoney_OrDuringTheDay_OrTwice_IsRejected()
    {
        var poor = NewCafe(money: 10);
        poor.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);
        Assert.Empty(poor.State.Kitchen);

        var busy = NewCafe();
        busy.StartShift();
        busy.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);
        Assert.Empty(busy.State.Kitchen);

        var twice = NewCafe();
        twice.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);
        twice.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);
        Assert.Single(twice.State.Kitchen);
        Assert.Equal(1000 - BuildCatalog.Kitchen[KitchenItem.TeaKettle].Cost, twice.State.Money);
    }

    [Fact]
    public void Alcohol_IsOnlyOrderedInTheEvening()
    {
        var session = NewCafe(prestige: PrestigeRules.Levels[1].PointsRequired); // café level 2
        session.BuyKitchen(KitchenItem.DrinksFridge, playerId: 1);

        var afternoon = Menu.Orderable(session.State, hour: Menu.AlcoholFromHour - 1);
        Assert.Contains(MenuItem.MelonSoda, afternoon);
        Assert.DoesNotContain(MenuItem.Beer, afternoon);
        Assert.DoesNotContain(MenuItem.LemonSour, afternoon);

        var evening = Menu.Orderable(session.State, hour: Menu.AlcoholFromHour);
        Assert.Contains(MenuItem.Beer, evening);
        Assert.Contains(MenuItem.LemonSour, evening);
    }

    [Fact]
    public void Kitchen_IsSavedAndLoaded()
    {
        var session = NewCafe();
        session.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);

        var loaded = new LocalCafeSession(new List<SlotInfo>(), seed: 1, save: session.CreateSaveData());

        Assert.Equal(new[] { KitchenItem.TeaKettle }, loaded.State.Kitchen);
    }

    [Fact]
    public void OldSaveWithoutKitchen_LoadsWithAnEmptyKitchen()
    {
        var old = new SaveData { Version = 4, Day = 3, Money = 200, Kitchen = null };

        var loaded = new LocalCafeSession(new List<SlotInfo>(), seed: 1, save: old);

        Assert.Empty(loaded.State.Kitchen);
        Assert.Equal(200, loaded.State.Money);
    }

    [Fact]
    public void Customers_OrderTheNewItems_OnceTheKitchenHasThem()
    {
        // A café with one PC, a tea kettle and a long day: sooner or later someone wants green tea.
        var slots = new List<SlotInfo> { new("pc1", "PC 1", SlotKind.PcStation) };
        var session = new LocalCafeSession(slots, seed: 7);
        session.State.Money = 1000;
        session.BuyKitchen(KitchenItem.TeaKettle, playerId: 1);
        session.StartShift();

        var wanted = new HashSet<MenuItem>();
        for (int i = 0; i < 20000 && session.State.Phase == ShiftPhase.Running; i++)
        {
            session.Update(0.05);
            foreach (var c in session.State.Customers.Where(c => c.WantedItem != null))
            {
                wanted.Add(c.WantedItem.Value);
                session.TakeOrder(1, c.Id); // keep things moving so new customers come
            }
        }

        Assert.Contains(MenuItem.GreenTea, wanted);
        Assert.All(wanted, item => Assert.True(Menu.Items[item].Needs is null or KitchenItem.TeaKettle, $"{item} was ordered"));
    }
}
