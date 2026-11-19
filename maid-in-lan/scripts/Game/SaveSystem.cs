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
    public const string SavePath = "user://savegame.json";

    public static bool Exists() => FileAccess.FileExists(SavePath);

    public static void Save(SaveData data)
    {
        data.SavedAtUtc = DateTime.UtcNow.ToString("o");
        using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushError($"Could not write save file: {FileAccess.GetOpenError()}");
            return;
        }
        file.StoreString(SaveSerializer.ToJson(data));
    }

    /// <summary>Returns null if there is no save or it can't be read.</summary>
    public static SaveData Load()
    {
        if (!Exists()) return null;
        try
        {
            using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
            return SaveSerializer.FromJson(file.GetAsText());
        }
        catch (Exception e)
        {
            GD.PushWarning($"Save file is damaged and was ignored: {e.Message}");
            return null;
        }
    }
}
