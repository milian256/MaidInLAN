using System.Collections.Concurrent;
using MaidInLAN.Core;

/// <summary>
/// One café with its own players, like one Kahoot game. Nothing in here knows about SignalR,
/// so it can be tested with plain unit tests.
///
/// Threads: hub methods run on many threads and only call <see cref="TryAddPlayer"/>,
/// <see cref="RemovePlayer"/> and <see cref="Enqueue"/>. Only the tick loop calls <see cref="Tick"/>.
/// </summary>
public class CafeRoom
{
    public const int MaxPlayers = 4;

    private readonly LocalCafeSession _session;
    private readonly ConcurrentQueue<Action<ICafeSession>> _commands = new();
    private readonly List<CafeEvent> _events = new();
    private readonly Dictionary<string, int> _players = new(); // connection id -> player id
    private readonly Dictionary<int, (bool IsMoving, bool WantsToSprint)> _input = new(); // only used on the tick thread
    private readonly object _lock = new();
    private int _lastPlayerId;
    private bool _closed;
    private DateTime _emptySince;
    private int _ticks;

    public string Code { get; }

    public CafeRoom(string code, LevelData level, DateTime now)
    {
        Code = code;
        _emptySince = now;

        // The real level: the same places and walkable floor as in the game (exported to level.json).
        _session = new LocalCafeSession(level.Slots) { Layout = level.ToLayout() };
        _session.EventRaised += e => _events.Add(e);
        // No StartShift here: the café waits in the lobby until every player is ready (see Tick).
    }

    public int PlayerCount
    {
        get { lock (_lock) return _players.Count; }
    }

    /// <summary>Gives the new player a number, or says why not (full / room already closed).</summary>
    public JoinResult TryAddPlayer(string connectionId)
    {
        int id;
        lock (_lock)
        {
            if (_closed) return JoinResult.Fail("That café has closed.");
            if (_players.Count >= MaxPlayers) return JoinResult.Fail("That café is full.");
            id = ++_lastPlayerId; // numbers are never reused, so an old player can't be confused with a new one
            _players[connectionId] = id;
        }
        Enqueue(session => ((LocalCafeSession)session).AddPlayer(id));
        return JoinResult.Success(Code, id);
    }

    public void RemovePlayer(string connectionId, DateTime now)
    {
        int id;
        lock (_lock)
        {
            if (!_players.Remove(connectionId, out id)) return;
            if (_players.Count == 0) _emptySince = now;
        }
        Enqueue(session =>
        {
            ((LocalCafeSession)session).RemovePlayer(id);
            _input.Remove(id);
        });
    }

    /// <summary>What the player's keys say right now (walking? holding sprint?). Call it from a command, i.e. on the tick thread.</summary>
    public void SetInput(int playerId, bool isMoving, bool wantsToSprint) => _input[playerId] = (isMoving, wantsToSprint);

    /// <summary>Puts a command into the mailbox. It runs on the next tick.</summary>
    public void Enqueue(Action<ICafeSession> command) => _commands.Enqueue(command);

    /// <summary>
    /// One step of 1/30 s: run the mailbox, move the café on.
    /// Returns the events of this tick (they must be sent BEFORE the snapshot) and whether a snapshot is due.
    /// </summary>
    public (List<CafeEvent> Events, bool SnapshotDue) Tick()
    {
        while (_commands.TryDequeue(out var command)) command(_session);

        // The server owns stamina: it applies every player's last known keys, once per tick.
        if (_session.State.Phase == ShiftPhase.Running)
        {
            foreach (var player in _session.State.Players.Where(IsHuman))
            {
                _input.TryGetValue(player.Id, out var keys);
                _session.UpdateMovement(player.Id, keys.IsMoving, keys.WantsToSprint, 1.0 / 30);
            }
        }

        _session.Update(1.0 / 30);

        // Lobby (before day 1) and between days: the next day starts when every player in the café is ready.
        if (_session.State.Phase != ShiftPhase.Running)
        {
            var players = _session.State.Players.Where(IsHuman).ToList();
            if (players.Count > 0 && players.All(p => p.IsReady)) _session.StartShift();
        }

        var events = new List<CafeEvent>(_events);
        _events.Clear();

        _ticks++;
        return (events, _ticks % 3 == 0); // 10 snapshots per second
    }

    public CafeState State => _session.State;

    /// <summary>Hired staff are also in State.Players (with numbers from 100 up); only humans count for ready and stamina.</summary>
    private static bool IsHuman(PlayerState player) => player.Id < StaffRules.FirstStaffActorId;

    /// <summary>Closes the room if nobody has been in it for <paramref name="wait"/>. True = it is closed now.</summary>
    public bool TryCloseIfEmpty(DateTime now, TimeSpan wait)
    {
        lock (_lock)
        {
            if (_players.Count > 0 || now - _emptySince < wait) return false;
            _closed = true;
            return true;
        }
    }
}
