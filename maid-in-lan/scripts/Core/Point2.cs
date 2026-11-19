using System;

namespace MaidInLAN.Core;

/// <summary>
/// A 2D position in world pixels. Core can't use Godot's Vector2, so it has its own tiny type
/// (with properties, so it serializes to JSON as {"X":..,"Y":..}).
/// </summary>
public readonly record struct Point2(float X, float Y)
{
    public float DistanceTo(Point2 other) => MathF.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));

    /// <summary>Moves at most <paramref name="maxStep"/> pixels towards <paramref name="target"/>.</summary>
    public Point2 MoveTowards(Point2 target, float maxStep)
    {
        float d = DistanceTo(target);
        if (d <= maxStep || d < 0.0001f) return target;
        return new Point2(X + (target.X - X) / d * maxStep, Y + (target.Y - Y) / d * maxStep);
    }
}
