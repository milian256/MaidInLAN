using Microsoft.AspNetCore.SignalR;

/// <summary>Ticks every café 30 times a second and sends each one's events and snapshots to its own players.</summary>
public class RoomService(IHubContext<CafeHub> hub, RoomManager rooms, ILogger<RoomService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / 30));
        int sweepCounter = 0;

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var room in rooms.Rooms)
            {
                try
                {
                    var (events, snapshotDue) = room.Tick();
                    var group = hub.Clients.Group(room.Code);

                    // Events first, then the snapshot: the game shows an event only after the snapshot that contains it.
                    foreach (var e in events) await group.SendAsync("Event", e, stoppingToken);
                    if (snapshotDue) await group.SendAsync("Snapshot", room.State, stoppingToken);

                    // A day ended: the host's game keeps the café, so it can be opened again later.
                    if (room.TakeSaveForHost() is var (host, save))
                        await hub.Clients.Client(host).SendAsync("CafeSaved", save, stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // One broken café must not stop the others.
                    log.LogError(e, "Room {Code} failed during a tick", room.Code);
                }
            }

            // Once a second: close cafés that have been empty for a while.
            if (++sweepCounter % 30 == 0)
            {
                foreach (var code in rooms.RemoveExpired(DateTime.UtcNow))
                    log.LogInformation("Room {Code} closed (empty)", code);
            }
        }
    }
}
