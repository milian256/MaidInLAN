using System.Collections.Generic;
using Godot;
using MaidInLAN.Core;

namespace MaidInLAN.World;

/// <summary>Frame index of each icon in art/ui/icons.png (same order as tools/generate_art.py).</summary>
public enum IconId
{
    Coffee, Soda, Chips, Exclaim, Wrench, Heart, Angry, Coin, WifiOk, WifiBad, Clock, Pc, Hourglass, Check, Person,
}

public static class Icons
{
    public const string SheetPath = "res://art/ui/icons.png";
    public const int Size = 16;
    public const int Count = 15;

    private static readonly Dictionary<IconId, AtlasTexture> Cache = new();

    public static IconId ForItem(MenuItem item) => item switch
    {
        MenuItem.Coffee => IconId.Coffee,
        MenuItem.Soda => IconId.Soda,
        _ => IconId.Chips,
    };

    /// <summary>An icon as a standalone texture, for UI nodes like TextureRect.</summary>
    public static AtlasTexture Get(IconId id)
    {
        if (!Cache.TryGetValue(id, out var tex))
        {
            tex = new AtlasTexture
            {
                Atlas = GD.Load<Texture2D>(SheetPath),
                Region = new Rect2((int)id * Size, 0, Size, Size),
            };
            Cache[id] = tex;
        }
        return tex;
    }
}
