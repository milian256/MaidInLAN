using Microsoft.AspNetCore.SignalR;

public class CafeHub(CommandQueue queue) : Hub
{
    // A client can call this. It drops "player 1 takes this order" into the mailbox.
    public void TakeOrder(int customerId)
    {
        queue.Commands.Enqueue(session => session.TakeOrder(1, customerId));
    }

    public void PickUpOrder()
    {
    queue.Commands.Enqueue(session => session.PickUpOrder(1));
    }

    public void ServeOrder(int customerId)
    {
    queue.Commands.Enqueue(session => session.ServeOrder(1, customerId));
    }

    public void RepairEquipment(string equipmentId)
    {
    queue.Commands.Enqueue(session => session.RepairEquipment(1, equipmentId));
    }
    
}