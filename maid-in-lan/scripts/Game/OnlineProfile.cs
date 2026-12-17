using System;
using Godot;

namespace MaidInLAN.Game;

/// <summary>
/// What this game remembers about online play, in the user folder (next to the save):
/// - a secret player token, created once. The server gives the same token the same player back,
///   so you keep your XP and skills when you rejoin a café or the host opens a saved café again;
/// - the code of the last café you were in, for the "Rejoin" button on the title screen.
///
/// Two game windows on one PC would share the token (and take over each other's player). For testing,
/// start the second one with the environment variable MAID_PLAYER=2: it gets its own token.
/// </summary>
public static class OnlineProfile
{
    private const string SettingsPath = "user://settings.cfg"; // shared with AudioManager, other sections are kept

    private static string TokenPath =>
        OS.GetEnvironment("MAID_PLAYER") is { Length: > 0 } slot ? $"user://player_token_{slot}.txt" : "user://player_token.txt";

    /// <summary>This player's secret token (a random GUID, created on first use).</summary>
    public static string Token
    {
        get
        {
            if (FileAccess.FileExists(TokenPath))
            {
                using var read = FileAccess.Open(TokenPath, FileAccess.ModeFlags.Read);
                string existing = read?.GetAsText().Trim();
                if (!string.IsNullOrEmpty(existing)) return existing;
            }
            string token = Guid.NewGuid().ToString();
            using var write = FileAccess.Open(TokenPath, FileAccess.ModeFlags.Write);
            if (write == null) GD.PushWarning($"Could not store the player token: {FileAccess.GetOpenError()}");
            else write.StoreString(token);
            return token;
        }
    }

    /// <summary>The code of the last café we entered, or "" if none.</summary>
    public static string LastCode
    {
        get
        {
            var config = new ConfigFile();
            return config.Load(SettingsPath) == Error.Ok ? (string)config.GetValue("online", "last_code", "") : "";
        }
        set
        {
            var config = new ConfigFile();
            config.Load(SettingsPath); // keep the volume settings
            config.SetValue("online", "last_code", value ?? "");
            config.Save(SettingsPath);
        }
    }
}
