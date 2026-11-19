using Godot;

namespace MaidInLAN.World;

/// <summary>Which way a character sprite looks. The values are the column in the sprite sheet.</summary>
public enum Facing { Down = 0, Up = 1, Side = 2 }

public static class FacingExtensions
{
    /// <summary>
    /// Picks the sprite direction for a movement vector. Side frames are drawn looking right;
    /// set Sprite2D.FlipH when <paramref name="flip"/> is true to look left.
    /// </summary>
    public static Facing FromDirection(Vector2 direction, Facing current, out bool flip, bool currentFlip)
    {
        flip = currentFlip;
        if (direction.LengthSquared() < 0.0001f) return current;
        if (Mathf.Abs(direction.X) > Mathf.Abs(direction.Y))
        {
            flip = direction.X < 0;
            return Facing.Side;
        }
        flip = false;
        return direction.Y < 0 ? Facing.Up : Facing.Down;
    }
}
