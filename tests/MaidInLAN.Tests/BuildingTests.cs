using System.Collections.Generic;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

/// <summary>Tests for the building commands (BuyPc, UpgradeSlot, BuyDecor), which only work between days.</summary>
public class BuildingTests
{
    [Fact]
    public void BuyPc_WithTooLittleMoney_IsRejected()
    {
        // Arrange: a café with one empty PC spot (level 0 = nothing built yet) and only $50.
        var slots = new List<SlotInfo> { new("pc1", "PC 1", SlotKind.PcStation, StartLevel: 0) };
        var session = new LocalCafeSession(slots, seed: 1);
        session.State.Money = 50;

        var events = new List<CafeEvent>();
        session.EventRaised += e => events.Add(e);

        // Act: try to buy a PC (costs $120).
        session.BuyPc("pc1", playerId: 1);

        // Assert: nothing was built, nothing was paid, and the player got told why.
        Assert.Equal(0, session.State.GetSlot("pc1").Level);
        Assert.Equal(50, session.State.Money);
        Assert.Contains(events, e => e.Type == CafeEventType.ActionRejected);
    }

    [Fact]
    public void BuyPc_RejectionGoesToThePlayerWhoAsked()
    {
        // Arrange: the same café, again with too little money.
        var slots = new List<SlotInfo> { new("pc1", "PC 1", SlotKind.PcStation, StartLevel: 0) };
        var session = new LocalCafeSession(slots, seed: 1);
        session.State.Money = 50;

        var events = new List<CafeEvent>();
        session.EventRaised += e => events.Add(e);

        // Act: this time player 2 tries to buy.
        session.BuyPc("pc1", playerId: 2);

        // Assert: the "not enough money" message is for player 2, not player 1.
        Assert.Contains(events, e => e.Type == CafeEventType.ActionRejected && e.PlayerId == 2);
    }
}
