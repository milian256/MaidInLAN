using System.Collections.Concurrent;
using MaidInLAN.Core;

/// <summary>All open cafés, found by their 4-letter code.</summary>
public class RoomManager
{
    public const int MaxRooms = 5;
    public static readonly TimeSpan EmptyRoomLifetime = TimeSpan.FromMinutes(3);

    // No I, O (look like 1 and 0). Typed codes are turned into capitals before the lookup.
    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";

    private readonly ConcurrentDictionary<string, CafeRoom> _rooms = new();
    private readonly object _createLock = new();
    private readonly LevelData _level;
    private readonly Random _random;

    public RoomManager(LevelData level) : this(level, Random.Shared) { }
    public RoomManager(LevelData level, Random random)
    {
        _level = level;
        _random = random;
    }

    public IEnumerable<CafeRoom> Rooms => _rooms.Values;
    public int Count => _rooms.Count;

    /// <summary>Opens a new café (or a saved one) with a fresh code, or returns null when there are too many already.</summary>
    public CafeRoom? Create(DateTime now, SaveData? save = null)
    {
        lock (_createLock)
        {
            if (_rooms.Count >= MaxRooms) return null;

            string code;
            do code = NewCode(); while (_rooms.ContainsKey(code));

            var room = new CafeRoom(code, _level, now, save);
            _rooms[code] = room;
            return room;
        }
    }

    public CafeRoom? Find(string? code)
    {
        if (code is null) return null;
        return _rooms.TryGetValue(code.Trim().ToUpperInvariant(), out var room) ? room : null;
    }

    /// <summary>Closes and removes every room that has been empty for too long. Returns the closed codes.</summary>
    public List<string> RemoveExpired(DateTime now)
    {
        var closed = new List<string>();
        foreach (var room in _rooms.Values)
        {
            if (room.TryCloseIfEmpty(now, EmptyRoomLifetime) && _rooms.TryRemove(room.Code, out _))
                closed.Add(room.Code);
        }
        return closed;
    }

    private string NewCode()
    {
        var chars = new char[4];
        for (int i = 0; i < chars.Length; i++) chars[i] = Letters[_random.Next(Letters.Length)];
        return new string(chars);
    }
}
