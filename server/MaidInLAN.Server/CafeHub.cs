using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR;

public class CafeHub(CommandQueue queue) : Hub
{
    private static int _lastPlayerId = 0;

    // The player number belonging to whoever is calling right now
    private int PlayerId => Context.Items.TryGetValue("playerId", out var id) ? (int)id! : 1;

    // A game calls this once, and gets its own player number back
    public int Join()
    {
        int id = Interlocked.Increment(ref _lastPlayerId);
        Context.Items["playerId"] = id;
        queue.Commands.Enqueue(session => ((LocalCafeSession)session).AddPlayer(id));
        return id;
    }

    // Runs automatically when someone closes their game
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.ContainsKey("playerId"))
        {
            int me = PlayerId;
            queue.Commands.Enqueue(session => ((LocalCafeSession)session).RemovePlayer(me));
        }
        return base.OnDisconnectedAsync(exception);
    }

    public void TakeOrder(int customerId)
    {
        int me = PlayerId;
        queue.Commands.Enqueue(session => session.TakeOrder(me, customerId));
    }

    public void PickUpOrder()
    {
        int me = PlayerId;
        queue.Commands.Enqueue(session => session.PickUpOrder(me));
    }

    public void ServeOrder(int customerId)
    {
        int me = PlayerId;
        queue.Commands.Enqueue(session => session.ServeOrder(me, customerId));
    }

    public void RepairEquipment(string equipmentId)
    {
        int me = PlayerId;
        queue.Commands.Enqueue(session => session.RepairEquipment(me, equipmentId));
    }

    public void ReportPosition(float x, float y)
    {
        int me = PlayerId;
        queue.Commands.Enqueue(session => session.ReportPosition(me, new Point2(x, y)));
    }
}
