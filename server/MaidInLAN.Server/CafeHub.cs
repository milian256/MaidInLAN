using Microsoft.AspNetCore.SignalR;

public class CafeHub(CommandQueue queue) : Hub
{
    // A client can call this. It drops "player 1 takes this order" into the mailbox.
    public void TakeOrder(int customerId)
    {
        queue.Commands.Enqueue(session => session.TakeOrder(1, customerId));
    }
    
}