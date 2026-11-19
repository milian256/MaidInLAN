using Godot;

namespace MaidInLAN.World;

/// <summary>Which way a character looks. The values are the row order of LPC sprite sheets.</summary>
public enum Facing { Up = 0, Left = 1, Down = 2, Right = 3 }

public static class FacingExtensions
{
    /// <summary>Picks the facing for a movement vector (keeps <paramref name="current"/> when not moving).</summary>
    public static Facing FromDirection(Vector2 direction, Facing current)
    {
        if (direction.LengthSquared() < 0.0001f) return current;
        if (Mathf.Abs(direction.X) > Mathf.Abs(direction.Y))
            return direction.X < 0 ? Facing.Left : Facing.Right;
        return direction.Y < 0 ? Facing.Up : Facing.Down;
    }
}

/// <summary>
/// Frame numbers in our LPC-based character sheets (see tools/build_characters.py):
/// 64x64 frames, 9 columns. Each "look" (person) has a block of rows: 4 walk rows (up, left,
/// down, right) and, for customers, 4 sit rows after that.
/// </summary>
public static class LpcSheet
{
    public const int Columns = 9;
    public const int WalkFrames = 8;          // columns 1..8 are the walk cycle, column 0 is standing
    public const float WalkFps = 10f;
    public const int ChairSitColumn = 2;      // the sit animation's "sitting on a chair" pose

    public static int Walk(int look, int rowsPerLook, Facing facing, float walkTime, bool moving)
    {
        int column = moving ? 1 + (int)(walkTime * WalkFps) % WalkFrames : 0;
        return (look * rowsPerLook + (int)facing) * Columns + column;
    }

    public static int SitOnChair(int look, int rowsPerLook, Facing facing) =>
        (look * rowsPerLook + 4 + (int)facing) * Columns + ChairSitColumn;
}
