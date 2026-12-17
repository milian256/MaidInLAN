using System;
using System.IO;
using MaidInLAN.Core;

namespace MaidInLAN.Tests;

/// <summary>The real level the server uses (server/MaidInLAN.Server/level.json, copied next to the tests).</summary>
public static class TestLevel
{
    public static LevelData Get() => LevelData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "level.json")));
}
