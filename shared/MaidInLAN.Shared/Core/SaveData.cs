using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MaidInLAN.Core;

/// <summary>
/// Everything that survives between days. Saved at the end of every day; "Continue" starts the next one.
/// Later the server stores the same data in its database instead of a file.
/// </summary>
public class SaveData
{
    /// <summary>Increase when the format changes, so old saves can be converted or rejected.</summary>
    /// <summary>2: added Staff, 3: added Slots, 4: 32 px world (staff walk speeds doubled-ish), 5: added Kitchen,
    /// 6: added PlayerTokens.</summary>
    public int Version { get; set; } = CurrentVersion;

    public const int CurrentVersion = 6;
    public string SavedAtUtc { get; set; } = "";
    /// <summary>The last COMPLETED day.</summary>
    public int Day { get; set; }
    public int Money { get; set; }
    public int Prestige { get; set; }
    public List<PlayerState> Players { get; set; } = new();
    public List<StaffState> Staff { get; set; } = new();
    public List<SlotState> Slots { get; set; } = new();
    public List<KitchenItem> Kitchen { get; set; } = new();

    /// <summary>
    /// Online cafés only: which player number belongs to which player, so everybody gets their own
    /// XP and skills back when the host opens the café again. Key = SHA-256 of the player's secret token
    /// (never the token itself, so the host can't pretend to be someone else), value = player id.
    /// </summary>
    public Dictionary<string, int> PlayerTokens { get; set; } = new();
}

/// <summary>Converts SaveData to and from JSON text (System.Text.Json, enums written as names).</summary>
public static class SaveSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(SaveData data) => JsonSerializer.Serialize(data, Options);

    public static SaveData FromJson(string json) => JsonSerializer.Deserialize<SaveData>(json, Options);
}
