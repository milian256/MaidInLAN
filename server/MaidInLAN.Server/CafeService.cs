using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR;

public class CafeService(IHubContext<CafeHub> hub, CommandQueue queue) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Make six PCs: pc1, pc2, ... pc6
        var slots = new List<SlotInfo>();
        for (int i = 1; i <= 6; i++)
        {
            slots.Add(new SlotInfo($"pc{i}", $"PC {i}", SlotKind.PcStation));
        }

        // Create the café
        var session = new LocalCafeSession(slots);

        // BLANK 1: whenever something happens, print its message
        session.EventRaised += e =>
        {
            Console.WriteLine(e.Message);
            hub.Clients.All.SendAsync("EventRaised", $"{e.Message} (customer {e.CustomerId})");
        };
        
        // BLANK 2: open the doors
        session.StartShift();

        // Tick 30 times per second, until you press Ctrl+C
        var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / 30));

        int ticks = 0;

        while (await timer.WaitForNextTickAsync(stoppingToken))        // outer loop: runs forever
        {
            // 1. Empty the mailbox
            while (queue.Commands.TryDequeue(out var command))         // inner loop: only while there's mail
            {
                command(session);
            }

            // 2. Move the café forward by one tick
            session.Update(1.0 / 30);

            // When a day ends, start the next one (so the server never goes quiet)
            if (session.State.Phase == ShiftPhase.Ended) session.StartShift();

            // 30 ticks = 1 second. Once a second, send the whole café to everyone.
            ticks++;
            if (ticks % 30 == 0)
            {
                await hub.Clients.All.SendAsync("Snapshot", session.State);
            }
        }
    }
}