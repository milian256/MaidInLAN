using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR;

public class CafeHub(RoomManager rooms) : Hub
{
    // The room and player number of whoever is calling right now (null = not in a room yet)
    private CafeRoom? Room => Context.Items.TryGetValue("room", out var room) ? (CafeRoom?)room : null;
    private int PlayerId => Context.Items.TryGetValue("playerId", out var id) ? (int)id! : 0;

    // ---- Kahoot style: host a new café, or join one with its code ----
    // token: a secret the game generated once and keeps. The same token gets the same player back
    // (XP and skills) when you rejoin after a disconnect, or when the host opens a saved café again.

    public async Task<JoinResult> CreateRoom(string token)
    {
        if (Room != null) return JoinResult.Fail("You are already in a café.");

        var room = rooms.Create(DateTime.UtcNow);
        if (room == null) return JoinResult.Fail("The server is full right now. Try again in a few minutes.");

        return await Enter(room, token);
    }

    /// <summary>Opens a café the host saved earlier (their game got it from "CafeSaved"). It gets a new code.</summary>
    public async Task<JoinResult> HostSavedCafe(string token, SaveData save)
    {
        if (Room != null) return JoinResult.Fail("You are already in a café.");
        if (save == null || save.Version > SaveData.CurrentVersion)
            return JoinResult.Fail("That save is from a newer version of the game.");

        var room = rooms.Create(DateTime.UtcNow, save);
        if (room == null) return JoinResult.Fail("The server is full right now. Try again in a few minutes.");

        return await Enter(room, token);
    }

    public async Task<JoinResult> JoinRoom(string code, string token)
    {
        if (Room != null) return JoinResult.Fail("You are already in a café.");

        var room = rooms.Find(code);
        if (room == null) return JoinResult.Fail("There is no café with that code. It closes 3 minutes after everyone has left.");

        return await Enter(room, token);
    }

    private async Task<JoinResult> Enter(CafeRoom room, string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return JoinResult.Fail("Your game sent no player id. Update the game.");

        var result = room.TryAddPlayer(Context.ConnectionId, token);
        if (!result.Ok) return result;

        Context.Items["room"] = room;
        Context.Items["playerId"] = result.PlayerId;
        // A group = everybody in this room. Snapshots and events go to the group, not to everyone.
        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);

        // The host was away when a day ended: give them the save now.
        if (room.IsHost(token) && room.LatestSave is { } save) await Clients.Caller.SendAsync("CafeSaved", save);
        return result;
    }

    // Runs automatically when someone closes their game
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        Room?.RemovePlayer(Context.ConnectionId, DateTime.UtcNow);
        return base.OnDisconnectedAsync(exception);
    }

    // ---- Commands. Only enqueue; the player number comes from the connection, never from the message. ----

    private void Do(Action<ICafeSession, int> command)
    {
        var room = Room;
        if (room == null) return;
        int me = PlayerId; // read now: the hub object is gone when the command runs
        room.Enqueue(session => command(session, me));
    }

    public void TakeOrder(int customerId) => Do((s, me) => s.TakeOrder(me, customerId));
    public void PickUpOrder() => Do((s, me) => s.PickUpOrder(me));
    public void FinishByHand() => Do((s, me) => s.FinishByHand(me));
    public void MoeMoeKyun() => Do((s, me) => s.MoeMoeKyun(me));
    public void ServeOrder(int customerId) => Do((s, me) => s.ServeOrder(me, customerId));
    public void RepairEquipment(string equipmentId) => Do((s, me) => s.RepairEquipment(me, equipmentId));
    public void ReportPosition(float x, float y) => Do((s, me) => s.ReportPosition(me, new Point2(x, y)));

    public void SpendSkillPoint(Skill skill) => Do((s, me) => s.SpendSkillPoint(me, skill));
    public void HireStaff(int candidateId) => Do((s, me) => s.HireStaff(candidateId, me));
    public void FireStaff(int staffId) => Do((s, me) => s.FireStaff(staffId, me));
    public void BuyPc(string slotId) => Do((s, me) => s.BuyPc(slotId, me));
    public void UpgradeSlot(string slotId) => Do((s, me) => s.UpgradeSlot(slotId, me));
    public void BuyDecor(string slotId, DecorItem item) => Do((s, me) => s.BuyDecor(slotId, item, me));
    public void BuyKitchen(KitchenItem item) => Do((s, me) => s.BuyKitchen(item, me));

    // "Next day": the day starts when everybody in the café has pressed it. (Ready can be taken back.)
    public void SetReady(bool ready) => Do((s, me) => ((LocalCafeSession)s).SetReady(me, ready));

    // What the player's keys say: walking? holding sprint? The server works out the stamina itself.
    public void SetMovement(bool isMoving, bool wantsToSprint)
    {
        var room = Room;
        if (room == null) return;
        int me = PlayerId;
        room.Enqueue(_ => room.SetInput(me, isMoving, wantsToSprint));
    }
}
