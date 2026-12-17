using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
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
    private readonly Dictionary<string, int> _players = new(); // connection id -> player id (only connected players)
    private readonly Dictionary<string, int> _tokens = new();  // SHA-256 of a player's token -> player id (also away players)
    private string? _hostTokenHash;                            // whoever opened the café gets its save
    private volatile SaveData? _latestSave;
    private string? _saveToSendTo;                             // host connection, set by Tick when a day ended
    private readonly Dictionary<int, (bool IsMoving, bool WantsToSprint)> _input = new(); // only used on the tick thread
    private readonly object _lock = new();
    private int _lastPlayerId;
    private bool _closed;
    private DateTime _emptySince;
    private int _ticks;

    public string Code { get; }

    /// <param name="save">An online café saved earlier (the host's game sends it back), or null for a new café.</param>
    public CafeRoom(string code, LevelData level, DateTime now, SaveData? save = null)
    {
        Code = code;
        _emptySince = now;

        // The real level: the same places and walkable floor as in the game (exported to level.json).
        _session = new LocalCafeSession(level.Slots, save: save) { Layout = level.ToLayout() };
        _session.EventRaised += e => _events.Add(e);
        // No StartShift here: the café waits in the lobby until every player is ready (see Tick).

        if (save != null)
        {
            // Everybody from the save is away until they join again with their token.
            foreach (var player in _session.State.Players.Where(IsHuman)) player.IsAway = true;
            foreach (var (hash, id) in save.PlayerTokens ?? new()) _tokens[hash] = id;
            _lastPlayerId = _session.State.Players.Where(IsHuman).Select(p => p.Id).DefaultIfEmpty(0).Max();
        }
    }

    /// <summary>The café as it was at the end of the last day (for the host to keep), or null before that.</summary>
    public SaveData? LatestSave => _latestSave;

    /// <summary>Is this the token of the player who opened the café?</summary>
    public bool IsHost(string? token)
    {
        if (token == null) return false;
        lock (_lock) return _hostTokenHash == Hash(token);
    }

    /// <summary>
    /// After a day ended: the host's connection and the save to send there (once). Null when there is nothing
    /// to send, or the host is away (they get <see cref="LatestSave"/> when they come back).
    /// </summary>
    public (string ConnectionId, SaveData Save)? TakeSaveForHost()
    {
        lock (_lock)
        {
            if (_saveToSendTo == null || _latestSave == null) return null;
            var result = (_saveToSendTo, _latestSave);
            _saveToSendTo = null;
            return result;
        }
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public int PlayerCount
    {
        get { lock (_lock) return _players.Count; }
    }

    /// <summary>
    /// Gives the player a number, or says why not (full / room already closed).
    /// <paramref name="token"/> is a secret the game generated once and keeps: a known token gets its old
    /// player back (same XP and skills). Without a token every join is a new player.
    /// </summary>
    public JoinResult TryAddPlayer(string connectionId, string? token = null)
    {
        int id;
        lock (_lock)
        {
            if (_closed) return JoinResult.Fail("That café has closed.");
            string? hash = token == null ? null : Hash(token);

            if (hash != null && _tokens.TryGetValue(hash, out id))
            {
                // Coming back. If the old connection is still registered (the server hasn't noticed that it
                // dropped yet), the new one takes over.
                foreach (var old in _players.Where(p => p.Value == id).Select(p => p.Key).ToList()) _players.Remove(old);
                if (_players.Count >= MaxPlayers) return JoinResult.Fail("That café is full.");
            }
            else
            {
                if (_players.Count >= MaxPlayers) return JoinResult.Fail("That café is full.");
                if (_lastPlayerId + 1 >= StaffRules.FirstStaffActorId) return JoinResult.Fail("That café has had too many players.");
                id = ++_lastPlayerId; // numbers are never reused, so an old player can't be confused with a new one
                if (hash != null) _tokens[hash] = id;
            }
            _players[connectionId] = id;
            if (hash != null) _hostTokenHash ??= hash; // the first player to enter opened the café
        }
        Enqueue(session => ((LocalCafeSession)session).AddPlayer(id));
        return JoinResult.Success(Code, id);
    }

    /// <summary>Someone left or lost the connection: their player stays in the café, marked away.</summary>
    public void RemovePlayer(string connectionId, DateTime now)
    {
        int id;
        lock (_lock)
        {
            if (!_players.Remove(connectionId, out id)) return;
            if (_players.ContainsValue(id)) return; // they are already back on a new connection
            if (_players.Count == 0) _emptySince = now;
        }
        Enqueue(session =>
        {
            ((LocalCafeSession)session).SetAway(id);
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
            foreach (var player in _session.State.Players.Where(p => IsHuman(p) && !p.IsAway))
            {
                _input.TryGetValue(player.Id, out var keys);
                _session.UpdateMovement(player.Id, keys.IsMoving, keys.WantsToSprint, 1.0 / 30);
            }
        }

        _session.Update(1.0 / 30);
        // However the day ended this tick (clock, mood at 0, a debug command): save it for the host.
        if (_events.Any(e => e.Type == CafeEventType.ShiftEnded)) SaveForHost();

        // Lobby (before day 1) and between days: the next day starts when every player in the café is ready.
        // Players who are away don't count.
        if (_session.State.Phase != ShiftPhase.Running)
        {
            var players = _session.State.Players.Where(p => IsHuman(p) && !p.IsAway).ToList();
            if (players.Count > 0 && players.All(p => p.IsReady)) _session.StartShift();
        }

        var events = new List<CafeEvent>(_events);
        _events.Clear();

        _ticks++;
        return (events, _ticks % 3 == 0); // 10 snapshots per second
    }

    public CafeState State => _session.State;

    /// <summary>A day just ended: write the café the way single player saves it, plus who is who.</summary>
    private void SaveForHost()
    {
        // A deep copy: CreateSaveData shares the live objects, and this save is sent later from another thread.
        var save = SaveSerializer.FromJson(SaveSerializer.ToJson(_session.CreateSaveData()));
        save.SavedAtUtc = DateTime.UtcNow.ToString("o");
        foreach (var player in save.Players) player.IsAway = false; // a property of the connection, not of the save
        lock (_lock)
        {
            save.PlayerTokens = new Dictionary<string, int>(_tokens);
            _latestSave = save;
            int? hostId = _hostTokenHash != null && _tokens.TryGetValue(_hostTokenHash, out int h) ? h : null;
            _saveToSendTo = _players.Where(p => p.Value == hostId).Select(p => p.Key).FirstOrDefault();
        }
    }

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
