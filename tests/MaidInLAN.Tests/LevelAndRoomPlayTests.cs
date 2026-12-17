using System;
using System.Linq;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

public class LevelTests
{
    [Fact]
    public void Level_HasTheSlotsOfTheGame()
    {
        var level = TestLevel.Get();
        Assert.Contains(level.Slots, s => s.Id == "pc1" && s.StartLevel == 1);
        Assert.Contains(level.Slots, s => s.Id == "pc7" && s.StartLevel == 0); // can be built
        Assert.Contains(level.Slots, s => s.Kind == SlotKind.Decor);
    }

    [Fact]
    public void Level_EveryPcCanBeReachedFromTheDoor()
    {
        var level = TestLevel.Get();
        var layout = level.ToLayout();
        foreach (var slot in level.Slots.Where(s => s.Kind == SlotKind.PcStation))
        {
            Assert.True(layout.ServicePoints.TryGetValue(slot.Id, out var point), $"no service point for {slot.Id}");
            Assert.NotNull(Pathfinder.FindPath(layout.Grid, layout.Door, point));
        }
        Assert.NotNull(Pathfinder.FindPath(layout.Grid, layout.Door, layout.CounterPoint));
    }

    [Fact]
    public void Level_SurvivesAJsonRoundTrip()
    {
        var level = TestLevel.Get();
        var again = LevelData.FromJson(level.ToJson());
        Assert.Equal(level.Slots, again.Slots);
        Assert.Equal(level.BlockedRows, again.BlockedRows);
        Assert.Equal(level.Door, again.Door);
        Assert.Equal(level.IdlePoints, again.IdlePoints);
    }
}

public class RoomPlayTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CafeRoom NewRoom() => new("ABCD", TestLevel.Get(), Start);

    private static void Run(CafeRoom room, int ticks)
    {
        for (int i = 0; i < ticks; i++) room.Tick();
    }

    /// <summary>A new café waits in the lobby: everybody presses ready, then day 1 starts.</summary>
    private static void StartFirstDay(CafeRoom room, params int[] players)
    {
        foreach (int id in players) room.Enqueue(s => ((LocalCafeSession)s).SetReady(id, true));
        room.Tick();
        Assert.Equal(ShiftPhase.Running, room.State.Phase);
        Assert.Equal(1, room.State.Day);
    }

    /// <summary>Ends the day the way a real shift end does, then lets the room notice.</summary>
    private static void EndDay(CafeRoom room)
    {
        room.Enqueue(s => ((LocalCafeSession)s).DebugEndShift());
        room.Tick();
        Assert.Equal(ShiftPhase.Ended, room.State.Phase);
    }

    [Fact]
    public void Room_HasTheRealSlots()
    {
        var room = NewRoom();
        Assert.NotNull(room.State.GetSlot("pc7"));
        Assert.Equal(0, room.State.GetSlot("pc7").Level);
    }

    [Fact]
    public void NewRoom_WaitsInTheLobby_WithoutCustomers()
    {
        var room = NewRoom();
        room.TryAddPlayer("a");
        Run(room, 30 * 20); // 20 seconds: customers would have come by now in a running day
        Assert.Equal(ShiftPhase.NotStarted, room.State.Phase);
        Assert.Equal(0, room.State.Day);
        Assert.Empty(room.State.Customers);
    }

    [Fact]
    public void FirstDay_StartsOnlyWhenEveryoneInTheLobbyIsReady()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("a").PlayerId, b = room.TryAddPlayer("b").PlayerId;

        room.Enqueue(s => ((LocalCafeSession)s).SetReady(a, true));
        Run(room, 3);
        Assert.Equal(ShiftPhase.NotStarted, room.State.Phase); // b is not ready yet

        room.Enqueue(s => ((LocalCafeSession)s).SetReady(b, true));
        room.Tick();
        Assert.Equal(ShiftPhase.Running, room.State.Phase);
        Assert.Equal(1, room.State.Day);
    }

    [Fact]
    public void EmptyRoom_DoesNotStartByItself()
    {
        var room = NewRoom();
        Run(room, 30);
        Assert.Equal(ShiftPhase.NotStarted, room.State.Phase);
    }

    [Fact]
    public void NextDay_StartsOnlyWhenEveryPlayerIsReady()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("a").PlayerId, b = room.TryAddPlayer("b").PlayerId;
        StartFirstDay(room, a, b);
        EndDay(room);

        room.Enqueue(s => ((LocalCafeSession)s).SetReady(a, true));
        Run(room, 3);
        Assert.Equal(ShiftPhase.Ended, room.State.Phase); // b is not ready yet

        room.Enqueue(s => ((LocalCafeSession)s).SetReady(b, true));
        room.Tick();
        Assert.Equal(ShiftPhase.Running, room.State.Phase);
        Assert.All(room.State.Players, p => Assert.False(p.IsReady)); // fresh day
        Assert.Equal(2, room.State.Day);
    }

    [Fact]
    public void NextDay_StartsWhenTheOnePlayerWhoIsNotReadyLeaves()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("a").PlayerId, b = room.TryAddPlayer("b").PlayerId;
        StartFirstDay(room, a, b);
        EndDay(room);

        room.Enqueue(s => ((LocalCafeSession)s).SetReady(a, true));
        room.RemovePlayer("b", Start);
        Run(room, 2);
        Assert.Equal(ShiftPhase.Running, room.State.Phase);
    }

    [Fact]
    public void Ready_IsIgnoredWhileTheDayIsRunning()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("a").PlayerId;
        StartFirstDay(room, a);
        room.Enqueue(s => ((LocalCafeSession)s).SetReady(a, true));
        room.Tick();
        Assert.False(room.State.GetPlayer(a).IsReady);
    }

    [Fact]
    public void Sprinting_DrainsStaminaOnTheServer_AndItComesBack()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("a").PlayerId;
        StartFirstDay(room, a);

        room.Enqueue(_ => room.SetInput(a, isMoving: true, wantsToSprint: true));
        Run(room, 30); // one second
        var player = room.State.GetPlayer(a);
        Assert.True(player.IsSprinting);
        Assert.True(player.Stamina < player.MaxStamina);

        room.Enqueue(_ => room.SetInput(a, isMoving: false, wantsToSprint: false));
        Run(room, 30 * 20);
        Assert.False(player.IsSprinting);
        Assert.Equal(player.MaxStamina, player.Stamina, 0.5f);
    }

    [Fact]
    public void HiredStaff_WalkAroundTheRealLevel_AndDoNotBlockTheNextDay()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("a").PlayerId;
        StartFirstDay(room, a);
        EndDay(room);

        var candidate = room.State.Candidates.First();
        room.Enqueue(s => ((LocalCafeSession)s).HireStaff(candidate.Id, a));
        room.Tick();

        room.Enqueue(s => ((LocalCafeSession)s).SetReady(a, true));
        room.Tick();
        Assert.Equal(ShiftPhase.Running, room.State.Phase); // the hired actor does not need to press "ready"

        // Staff start the day at the door, then walk to their idle spot (or to work).
        var startedAt = room.State.Staff.Single().Position;
        Run(room, 30 * 20);
        var now = room.State.Staff.Single().Position;
        Assert.True(now.DistanceTo(startedAt) > 20f, $"staff did not move: {startedAt} -> {now}");
    }
}
