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
    public int Version { get; set; } = 3; // 2: added Staff, 3: added Slots
    public string SavedAtUtc { get; set; } = "";
    /// <summary>The last COMPLETED day.</summary>
    public int Day { get; set; }
    public int Money { get; set; }
    public int Prestige { get; set; }
    public List<PlayerState> Players { get; set; } = new();
    public List<StaffState> Staff { get; set; } = new();
    public List<SlotState> Slots { get; set; } = new();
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
