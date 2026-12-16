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
    private readonly object _lock = new();
    private int _lastPlayerId;
    private bool _closed;
    private DateTime _emptySince;
    private int _ticks;

    public string Code { get; }

    public CafeRoom(string code, DateTime now)
    {
        Code = code;
        _emptySince = now;

        // Same six PCs as before. Later: the real level (M0-6).
        var slots = new List<SlotInfo>();
        for (int i = 1; i <= 6; i++) slots.Add(new SlotInfo($"pc{i}", $"PC {i}", SlotKind.PcStation));
        _session = new LocalCafeSession(slots);
        _session.EventRaised += e => _events.Add(e);
        _session.StartShift();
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
        Enqueue(session => ((LocalCafeSession)session).RemovePlayer(id));
    }

    /// <summary>Puts a command into the mailbox. It runs on the next tick.</summary>
    public void Enqueue(Action<ICafeSession> command) => _commands.Enqueue(command);

    /// <summary>
    /// One step of 1/30 s: run the mailbox, move the café on.
    /// Returns the events of this tick (they must be sent BEFORE the snapshot) and whether a snapshot is due.
    /// </summary>
    public (List<CafeEvent> Events, bool SnapshotDue) Tick()
    {
        while (_commands.TryDequeue(out var command)) command(_session);
        _session.Update(1.0 / 30);

        var events = new List<CafeEvent>(_events);
        _events.Clear();

        _ticks++;
        return (events, _ticks % 3 == 0); // 10 snapshots per second
    }

    public CafeState State => _session.State;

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
