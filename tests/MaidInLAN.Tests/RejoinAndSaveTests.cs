using System;
using System.Linq;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

/// <summary>
/// Online: players keep their player (XP, skills) when they rejoin with the same token, and the host
/// gets a save of the café at the end of every day that can be opened again later.
/// </summary>
public class RejoinAndSaveTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CafeRoom NewRoom(SaveData save = null) => new("ABCD", TestLevel.Get(), Start, save);

    private static void Ready(CafeRoom room, params int[] players)
    {
        foreach (int id in players) room.Enqueue(s => ((LocalCafeSession)s).SetReady(id, true));
        room.Tick();
    }

    private static void EndDay(CafeRoom room)
    {
        room.Enqueue(s => ((LocalCafeSession)s).DebugEndShift());
        room.Tick();
        Assert.Equal(ShiftPhase.Ended, room.State.Phase);
    }

    [Fact]
    public void Rejoining_WithTheSameToken_GivesTheSamePlayerBack()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("conn1", "token-a").PlayerId;
        room.Tick();
        room.State.GetPlayer(a).Level = 4; // pretend they levelled up

        room.RemovePlayer("conn1", Start);
        room.Tick();
        var again = room.TryAddPlayer("conn2", "token-a");
        room.Tick();

        Assert.Equal(a, again.PlayerId);
        Assert.False(room.State.GetPlayer(a).IsAway);
        Assert.Equal(4, room.State.GetPlayer(a).Level);
    }

    [Fact]
    public void AnotherToken_IsAnotherPlayer()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("conn1", "token-a").PlayerId;
        int b = room.TryAddPlayer("conn2", "token-b").PlayerId;
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Rejoining_BeforeTheServerNoticedTheOldConnectionDropped_TakesOver()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("old", "token-a").PlayerId;
        var again = room.TryAddPlayer("new", "token-a");
        room.Tick();
        Assert.True(again.Ok);
        Assert.Equal(a, again.PlayerId);
        Assert.Equal(1, room.PlayerCount);

        // The old connection's disconnect arrives late: the player must stay in.
        room.RemovePlayer("old", Start);
        room.Tick();
        Assert.False(room.State.GetPlayer(a).IsAway);
    }

    [Fact]
    public void PlayersWhoAreAway_DoNotBlockTheNextDay()
    {
        var room = NewRoom();
        int a = room.TryAddPlayer("conn1", "token-a").PlayerId;
        int b = room.TryAddPlayer("conn2", "token-b").PlayerId;
        room.Tick();
        room.RemovePlayer("conn2", Start);
        room.Tick();

        Ready(room, a);

        Assert.Equal(ShiftPhase.Running, room.State.Phase);
        Assert.True(room.State.GetPlayer(b).IsAway);
    }

    [Fact]
    public void EndOfDay_SendsTheHostASave_WithHashedTokens()
    {
        var room = NewRoom();
        int host = room.TryAddPlayer("host-conn", "host-token").PlayerId;
        room.TryAddPlayer("friend-conn", "friend-token");
        room.Tick();
        Assert.Null(room.TakeSaveForHost()); // nothing before a day ended
        Ready(room, host, 2);
        EndDay(room);

        var sent = room.TakeSaveForHost();
        Assert.NotNull(sent);
        Assert.Equal("host-conn", sent.Value.ConnectionId);
        Assert.Equal(1, sent.Value.Save.Day);
        Assert.Equal(2, sent.Value.Save.PlayerTokens.Count);
        Assert.DoesNotContain("host-token", sent.Value.Save.PlayerTokens.Keys); // only hashes leave the server
        Assert.Null(room.TakeSaveForHost()); // sent once
        Assert.True(room.IsHost("host-token"));
        Assert.False(room.IsHost("friend-token"));
    }

    [Fact]
    public void HostAway_AtTheEndOfTheDay_GetsTheSaveLater()
    {
        var room = NewRoom();
        int host = room.TryAddPlayer("host-conn", "host-token").PlayerId;
        int friend = room.TryAddPlayer("friend-conn", "friend-token").PlayerId;
        room.Tick();
        Ready(room, host, friend);
        room.RemovePlayer("host-conn", Start);
        room.Tick();
        EndDay(room);

        Assert.Null(room.TakeSaveForHost()); // nobody to send it to now...
        Assert.NotNull(room.LatestSave);      // ...the hub sends this when the host comes back
    }

    [Fact]
    public void SavedCafe_OpensAgain_AndEveryoneGetsTheirPlayerBack()
    {
        // Day 1 with two players; the friend levels up.
        var first = NewRoom();
        int host = first.TryAddPlayer("h1", "host-token").PlayerId;
        int friend = first.TryAddPlayer("f1", "friend-token").PlayerId;
        first.Tick();
        Ready(first, host, friend);
        first.State.GetPlayer(friend).Level = 3;
        EndDay(first);
        var save = first.TakeSaveForHost()!.Value.Save;

        // Through JSON, like on the host's disk.
        save = SaveSerializer.FromJson(SaveSerializer.ToJson(save));

        // Later: a new room from the save. Everybody starts away; the café waits in the lobby.
        var again = NewRoom(save);
        again.Tick();
        Assert.Equal(1, again.State.Day);
        Assert.Equal(save.Money, again.State.Money);
        Assert.Equal(first.State.Money, save.Money);
        Assert.All(again.State.Players.Where(p => p.Id < StaffRules.FirstStaffActorId), p => Assert.True(p.IsAway));

        var hostBack = again.TryAddPlayer("h2", "host-token");
        var friendBack = again.TryAddPlayer("f2", "friend-token");
        var stranger = again.TryAddPlayer("s2", "someone-new");
        again.Tick();

        Assert.Equal(host, hostBack.PlayerId);
        Assert.Equal(friend, friendBack.PlayerId);
        Assert.Equal(3, again.State.GetPlayer(friend).Level);
        Assert.NotEqual(host, stranger.PlayerId);
        Assert.NotEqual(friend, stranger.PlayerId);
        Assert.True(again.IsHost("host-token"));

        // Day 2 starts when the three who are here are ready.
        Ready(again, host, friend, stranger.PlayerId);
        Assert.Equal(ShiftPhase.Running, again.State.Phase);
        Assert.Equal(2, again.State.Day);
    }
}
