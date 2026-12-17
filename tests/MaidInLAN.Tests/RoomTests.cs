using System;
using System.Linq;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

public class RoomTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_GivesFourLettersWithoutConfusingOnes()
    {
        var manager = new RoomManager(TestLevel.Get(), new Random(1));
        for (int i = 0; i < RoomManager.MaxRooms; i++)
        {
            var room = manager.Create(Start);
            Assert.Equal(4, room.Code.Length);
            Assert.All(room.Code, c => Assert.True(char.IsAsciiLetterUpper(c) && c != 'I' && c != 'O'));
        }
        Assert.Equal(RoomManager.MaxRooms, manager.Rooms.Select(r => r.Code).Distinct().Count());
    }

    [Fact]
    public void Create_StopsAtTheRoomLimit()
    {
        var manager = new RoomManager(TestLevel.Get());
        for (int i = 0; i < RoomManager.MaxRooms; i++) Assert.NotNull(manager.Create(Start));
        Assert.Null(manager.Create(Start));
    }

    [Fact]
    public void Find_IgnoresCaseAndSpaces()
    {
        var manager = new RoomManager(TestLevel.Get());
        var room = manager.Create(Start);
        Assert.Same(room, manager.Find(" " + room.Code.ToLowerInvariant() + " "));
        Assert.Null(manager.Find("ZZZZ" == room.Code ? "AAAA" : "ZZZZ"));
        Assert.Null(manager.Find(null));
    }

    [Fact]
    public void Room_IsFullAfterFourPlayers()
    {
        var room = new CafeRoom("ABCD", TestLevel.Get(), Start);
        for (int i = 0; i < CafeRoom.MaxPlayers; i++) Assert.True(room.TryAddPlayer("c" + i).Ok);

        var fifth = room.TryAddPlayer("c5");
        Assert.False(fifth.Ok);
        Assert.Equal("That café is full.", fifth.Error);
    }

    [Fact]
    public void Room_GivesEachPlayerTheirOwnNumber_AndNeverReusesOne()
    {
        var room = new CafeRoom("ABCD", TestLevel.Get(), Start);
        var a = room.TryAddPlayer("a");
        var b = room.TryAddPlayer("b");
        Assert.NotEqual(a.PlayerId, b.PlayerId);

        room.RemovePlayer("a", Start);
        var c = room.TryAddPlayer("c");
        Assert.NotEqual(a.PlayerId, c.PlayerId);
        Assert.NotEqual(b.PlayerId, c.PlayerId);
    }

    [Fact]
    public void Tick_AddsPlayers_AndMarksPlayersWhoLeaveAsAway()
    {
        var room = new CafeRoom("ABCD", TestLevel.Get(), Start);
        var a = room.TryAddPlayer("a");
        room.Tick();
        Assert.False(room.State.GetPlayer(a.PlayerId).IsAway);

        // They stay in the café (so they can come back with their skills), but away.
        room.RemovePlayer("a", Start);
        room.Tick();
        Assert.True(room.State.GetPlayer(a.PlayerId).IsAway);
    }

    [Fact]
    public void Tick_AsksForASnapshotEveryThirdTick()
    {
        var room = new CafeRoom("ABCD", TestLevel.Get(), Start);
        var due = Enumerable.Range(0, 6).Select(_ => room.Tick().SnapshotDue).ToArray();
        Assert.Equal(new[] { false, false, true, false, false, true }, due);
    }

    [Fact]
    public void EmptyRoom_ClosesOnlyAfterTheWait()
    {
        var manager = new RoomManager(TestLevel.Get());
        var room = manager.Create(Start);
        room.TryAddPlayer("a");

        // someone is inside: never closes
        Assert.Empty(manager.RemoveExpired(Start.AddHours(1)));

        // they leave: still open for a while, then gone
        room.RemovePlayer("a", Start);
        Assert.Empty(manager.RemoveExpired(Start + RoomManager.EmptyRoomLifetime - TimeSpan.FromSeconds(1)));
        Assert.Equal(new[] { room.Code }, manager.RemoveExpired(Start + RoomManager.EmptyRoomLifetime));
        Assert.Null(manager.Find(room.Code));
    }

    [Fact]
    public void ClosedRoom_RefusesNewPlayers()
    {
        var room = new CafeRoom("ABCD", TestLevel.Get(), Start);
        Assert.True(room.TryCloseIfEmpty(Start.AddHours(1), TimeSpan.FromMinutes(3)));
        Assert.False(room.TryAddPlayer("late").Ok);
    }
}
