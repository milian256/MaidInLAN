using System;
using Godot;
using MaidInLAN.Core;

namespace MaidInLAN.Game;

/// <summary>
/// Reads and writes the save file. "user://" is Godot's per-user data folder, e.g.
/// ~/.local/share/godot/app_userdata/MaidInLAN/ on Linux or %APPDATA%\Godot\app_userdata\MaidInLAN\ on Windows.
/// </summary>
public static class SaveSystem
{
    /// <summary>Single player.</summary>
    public const string SavePath = "user://savegame.json";
    /// <summary>The online café this player hosted last (the server sends it at the end of every day).</summary>
    public const string OnlineSavePath = "user://online_cafe.json";

    public static bool Exists(string path = SavePath) => FileAccess.FileExists(path);

    public static void Save(SaveData data, string path = SavePath)
    {
        if (string.IsNullOrEmpty(data.SavedAtUtc)) data.SavedAtUtc = DateTime.UtcNow.ToString("o");
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushError($"Could not write save file: {FileAccess.GetOpenError()}");
            return;
        }
        file.StoreString(SaveSerializer.ToJson(data));
    }

    /// <summary>Returns null if there is no save or it can't be read.</summary>
    public static SaveData Load(string path = SavePath)
    {
        if (!Exists(path)) return null;
        try
        {
            using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            return SaveSerializer.FromJson(file.GetAsText());
        }
        catch (Exception e)
        {
            GD.PushWarning($"Save file is damaged and was ignored: {e.Message}");
            return null;
        }
    }
}
