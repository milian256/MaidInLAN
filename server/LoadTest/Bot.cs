using System.Diagnostics;
using System.Text.Json;
using MaidInLAN.Core;
using Microsoft.AspNetCore.SignalR.Client;

/// <summary>
/// One fake player. It connects like the game does, sends its position about 15 times a second
/// and plays the café through the same hub methods as a human (take order, pick up, serve, repair).
/// Everything it sees is written into <see cref="Stats"/>.
///
/// Threads: SignalR calls the "Snapshot" and "Event" handlers on a background thread, the play loop runs
/// on another one. Both only touch the bot's fields while holding <see cref="_lock"/>.
/// </summary>
public class Bot(int number, Uri url, LoadTestOptions options)
{
    public int Number { get; } = number;
    public BotStats Stats { get; } = new();
    public string? RoomCode { get; private set; }
    public int PlayerId { get; private set; }
    public int LastMoney { get; private set; }
    public int LastOrdersServed { get; private set; }

    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    // The walkable room is tiles x 0-13, y 0-7 (32 px each); bots wander around inside it.
    private const float MinX = 16, MaxX = 13 * 32 + 16, MinY = 16, MaxY = 7 * 32 + 16;
    private const float WalkSpeed = 90f; // px per second, close to the player's walking speed

    private readonly object _lock = new();
    private readonly Random _random = new(1000 + number);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private HubConnection? _connection;
    private readonly string _token = Guid.NewGuid().ToString(); // every bot is its own player

    private CafeState? _state;
    private double _lastSnapshotAt = -1;
    private int _snapshotCount;
    private bool _readySent;

    // The one command the bot is waiting for an answer to (a bot does one thing at a time, like a person).
    private string? _pendingCommand;
    private CafeEventType _pendingSuccess;
    private double _pendingSince;

    private float _x, _y, _targetX, _targetY;

    /// <summary>Connects and opens a new café. Returns its code, or null if that failed.</summary>
    public Task<string?> HostAsync(CancellationToken stop) => EnterAsync(code: null, stop);

    /// <summary>Connects and joins the café with this code. Returns the code, or null if that failed.</summary>
    public Task<string?> JoinAsync(string code, CancellationToken stop) => EnterAsync(code, stop);

    private async Task<string?> EnterAsync(string? code, CancellationToken stop)
    {
        _connection = new HubConnectionBuilder().WithUrl(url).Build();
        _connection.On<CafeState>("Snapshot", OnSnapshot);
        _connection.On<CafeEvent>("Event", OnEvent);
        _connection.Closed += error =>
        {
            if (error != null) lock (_lock) Stats.Disconnects++;
            return Task.CompletedTask;
        };

        var started = Stopwatch.StartNew();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await _connection.StartAsync(timeout.Token);
            JoinResult result = code == null
                ? await _connection.InvokeAsync<JoinResult>("CreateRoom", _token, timeout.Token)
                : await _connection.InvokeAsync<JoinResult>("JoinRoom", code, _token, timeout.Token);

            if (!result.Ok)
            {
                lock (_lock) Stats.JoinRefusals.Add(result.Error);
                await _connection.DisposeAsync();
                _connection = null;
                return null;
            }

            Stats.JoinMs = started.Elapsed.TotalMilliseconds;
            RoomCode = result.Code;
            PlayerId = result.PlayerId;
            _x = _targetX = _random.NextSingle() * (MaxX - MinX) + MinX;
            _y = _targetY = _random.NextSingle() * (MaxY - MinY) + MinY;
            return result.Code;
        }
        catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)
        {
            lock (_lock) Stats.Errors.Add($"join: {e.GetType().Name}: {e.Message}");
            if (_connection != null) await _connection.DisposeAsync();
            _connection = null;
            return null;
        }
    }

    /// <summary>Plays until <paramref name="stop"/> fires, then leaves the café.</summary>
    public async Task PlayAsync(CancellationToken stop)
    {
        if (_connection == null) return;
        Stats.StartedAt = _clock.Elapsed.TotalSeconds;

        // Position: 15 times per second, like the game (it sends every 4th physics frame).
        var positionLoop = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / 15));
            try
            {
                while (await timer.WaitForNextTickAsync(stop))
                {
                    Walk(1.0f / 15);
                    await SendAsync("ReportPosition", _x, _y);
                }
            }
            catch (OperationCanceledException) { }
        });

        // Actions: one at a time, with "thinking/walking" time in between.
        try
        {
            while (!stop.IsCancellationRequested)
            {
                // At least 50 ms: nobody presses E faster, and the loop must give the other bots a turn.
                int wait = Math.Max(50, options.ThinkMs / 2 + _random.Next(options.ThinkMs + 1));
                await Task.Delay(wait, stop);
                await ActAsync();
            }
        }
        catch (OperationCanceledException) { }

        await positionLoop;
        Stats.StoppedAt = _clock.Elapsed.TotalSeconds;
        lock (_lock)
        {
            if (_pendingCommand != null) Stats.Unanswered++;
            _pendingCommand = null;
        }
        await _connection.DisposeAsync(); // the server sees a normal disconnect
    }

    private void Walk(float delta)
    {
        lock (_lock)
        {
            var at = new Point2(_x, _y);
            var target = new Point2(_targetX, _targetY);
            if (at.DistanceTo(target) < 2)
            {
                _targetX = _random.NextSingle() * (MaxX - MinX) + MinX;
                _targetY = _random.NextSingle() * (MaxY - MinY) + MinY;
                return;
            }
            var next = at.MoveTowards(target, WalkSpeed * delta);
            _x = next.X;
            _y = next.Y;
        }
    }

    /// <summary>Looks at the newest snapshot and does the most useful thing, like a player would.</summary>
    private async Task ActAsync()
    {
        string? method = null;
        object[] args = [];
        CafeEventType success = default;

        lock (_lock)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (_pendingCommand != null)
            {
                if (now - _pendingSince < CommandTimeout.TotalSeconds) return; // still waiting for the answer
                Stats.Unanswered++;
                _pendingCommand = null;
            }

            var state = _state;
            if (state == null) return;

            // In the lobby, wait until the café is full (or 5 s), so the day doesn't start before the others joined.
            int humans = state.Players.Count(p => p.Id < StaffRules.FirstStaffActorId && !p.IsAway);
            bool everyoneHere = state.Phase != ShiftPhase.NotStarted
                                || humans >= Math.Min(options.PlayersPerRoom, 4)
                                || now - Stats.StartedAt > 5;

            if (state.Phase != ShiftPhase.Running && !_readySent && everyoneHere)
            {
                // Like pressing "Open the café" in the lobby or "Next day" after a day. Not timed: no answer of its own.
                _readySent = true;
                method = "SetReady";
                args = [true];
            }
            else if (state.Phase == ShiftPhase.Running)
            {
                _readySent = false;
                var me = state.GetPlayer(PlayerId);

                if (me?.CarriedOrderId is int orderId && state.GetOrder(orderId) is { } carried)
                {
                    (method, args, success) = ("ServeOrder", [carried.CustomerId], CafeEventType.OrderServed);
                }
                else if (state.Equipment.Where(e => e.IsBroken).ToList() is { Count: > 0 } broken)
                {
                    var eq = broken[_random.Next(broken.Count)];
                    (method, args, success) = ("RepairEquipment", [eq.Id], CafeEventType.EquipmentRepaired);
                }
                else if (state.Orders.Any(o => o.Status == OrderStatus.Ready))
                {
                    (method, args, success) = ("PickUpOrder", [], CafeEventType.OrderPickedUp);
                }
                else if (state.Customers.Where(c => c.Phase == CustomerPhase.WantsToOrder).ToList() is { Count: > 0 } waiting)
                {
                    var customer = waiting[_random.Next(waiting.Count)];
                    (method, args, success) = ("TakeOrder", [customer.Id], CafeEventType.OrderTaken);
                }
            }

            if (method == null) return;
            if (method != "SetReady")
            {
                _pendingCommand = method;
                _pendingSuccess = success;
                _pendingSince = now;
            }
        }

        await SendAsync(method, args);
    }

    private async Task SendAsync(string method, params object[] args)
    {
        var connection = _connection;
        if (connection == null || connection.State != HubConnectionState.Connected) return;
        try
        {
            await connection.SendCoreAsync(method, args);
            lock (_lock) Stats.MessagesSent++;
        }
        catch (Exception e)
        {
            lock (_lock) Stats.Errors.Add($"send {method}: {e.GetType().Name}: {e.Message}");
        }
    }

    private void OnSnapshot(CafeState state)
    {
        // Measuring the size costs CPU, so only every 10th snapshot. SignalR's JSON uses the web defaults.
        int bytes = _snapshotCount % 10 == 0 ? JsonSerializer.SerializeToUtf8Bytes(state, WebJson).Length : 0;

        lock (_lock)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (_lastSnapshotAt >= 0) Stats.SnapshotGapsMs.Add((now - _lastSnapshotAt) * 1000);
            else Stats.FirstSnapshotAt = now;
            _lastSnapshotAt = now;
            _snapshotCount++;
            Stats.Snapshots++;
            if (bytes > 0) Stats.SnapshotBytes.Add(bytes);

            _state = state;
            LastMoney = state.Money;
            LastOrdersServed = state.Stats.OrdersServed;
        }
    }

    private void OnEvent(CafeEvent e)
    {
        lock (_lock)
        {
            Stats.Events++;
            if (e.PlayerId != PlayerId || _pendingCommand == null) return;

            // The answer to our command: either it worked, or the server said no (often another bot was faster).
            bool worked = e.Type == _pendingSuccess;
            if (!worked && e.Type != CafeEventType.ActionRejected) return;

            double ms = (_clock.Elapsed.TotalSeconds - _pendingSince) * 1000;
            Stats.CommandMs.Add(ms);
            if (worked) Stats.CommandsDone[_pendingCommand] = Stats.CommandsDone.GetValueOrDefault(_pendingCommand) + 1;
            else Stats.Rejected++;
            _pendingCommand = null;
        }
    }
}

/// <summary>What one bot measured. Only read after the bots have stopped.</summary>
public class BotStats
{
    public double JoinMs { get; set; }
    public double StartedAt { get; set; }
    public double FirstSnapshotAt { get; set; } = -1;
    public double StoppedAt { get; set; }
    public int Snapshots { get; set; }
    public int Events { get; set; }
    public int MessagesSent { get; set; }
    public int Rejected { get; set; }
    public int Unanswered { get; set; }
    public int Disconnects { get; set; }
    public List<double> SnapshotGapsMs { get; } = new();
    public List<int> SnapshotBytes { get; } = new();
    public List<double> CommandMs { get; } = new();
    public Dictionary<string, int> CommandsDone { get; } = new();
    public List<string> JoinRefusals { get; } = new();
    public List<string> Errors { get; } = new();

    /// <summary>From the first snapshot to the end of the test, so a feed that stops early counts as slow.</summary>
    public double SnapshotsPerSecond =>
        FirstSnapshotAt >= 0 && StoppedAt > FirstSnapshotAt ? (Snapshots - 1) / (StoppedAt - FirstSnapshotAt) : 0;
}
