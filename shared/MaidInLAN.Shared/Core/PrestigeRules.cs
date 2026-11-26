using System;
using System.Linq;

namespace MaidInLAN.Core;

/// <param name="PriceBonus">0.2 = everything costs 20% more.</param>
/// <param name="SpawnIntervalFactor">Below 1 = customers arrive more often.</param>
/// <param name="ProCustomerChance">Chance that a new customer is a demanding "pro gamer".</param>
public record PrestigeLevel(int Level, string Name, int PointsRequired, float PriceBonus,
    float SpawnIntervalFactor, float ProCustomerChance);

/// <summary>
/// Café prestige: a long-term reputation score. Points are earned at the end of every day (and from
/// daily goals); reaching a new level unlocks menu items, higher prices and busier days.
/// </summary>
public static class PrestigeRules
{
    public static readonly PrestigeLevel[] Levels =
    {
        new(1, "Hidden gem", 0, 0.0f, 1.00f, 0.00f),
        new(2, "Local hangout", 40, 0.1f, 0.92f, 0.05f),
        new(3, "Popular spot", 100, 0.2f, 0.85f, 0.15f),
        new(4, "Esports hub", 200, 0.3f, 0.78f, 0.25f),
        new(5, "Legendary LAN", 350, 0.4f, 0.70f, 0.35f),
    };

    public static PrestigeLevel LevelFor(int points) => Levels.Last(l => points >= l.PointsRequired);

    /// <summary>The next level, or null at the maximum.</summary>
    public static PrestigeLevel NextLevel(PrestigeLevel level) =>
        level.Level < Levels.Length ? Levels[level.Level] : null;

    /// <summary>Progress towards the next level, 0..1 (1 at max level).</summary>
    public static float Progress01(int points)
    {
        var current = LevelFor(points);
        var next = NextLevel(current);
        if (next == null) return 1f;
        return (float)(points - current.PointsRequired) / (next.PointsRequired - current.PointsRequired);
    }

    public static int PriceOf(MenuItem item, int prestigePoints) =>
        (int)MathF.Round(Menu.Items[item].Price * (1f + LevelFor(prestigePoints).PriceBonus));

    /// <summary>Prestige earned for the day that just ended (goal rewards are added separately).</summary>
    public static int DayEndGain(CafeState state)
    {
        var s = state.Stats;
        int gain = s.HappyCustomers + s.OrdersServed / 2 - 2 * s.AngryCustomers;
        if (state.Satisfaction >= 80) gain += 5;
        else if (state.Satisfaction >= 60) gain += 2;
        else if (state.Satisfaction < 30) gain -= 3;
        return gain;
    }
}
