namespace MaidInLAN.Core;

/// <summary>Turns the shift timer into a café clock ("Day 3 (Wed) 19:36"). Display only.</summary>
public static class GameClock
{
    private static readonly string[] Weekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

    public static string Weekday(int day) => Weekdays[((day - 1) % 7 + 7) % 7];

    public static (int Hour, int Minute) TimeOfDay(CafeState state, ShiftRules rules)
    {
        float elapsed01 = 1f - state.ShiftTimeLeft / rules.ShiftDuration;
        int minutes = (int)(rules.OpeningHour * 60 + elapsed01 * (rules.ClosingHour - rules.OpeningHour) * 60);
        return (minutes / 60, minutes % 60);
    }

    public static string Format(CafeState state, ShiftRules rules)
    {
        var (h, m) = TimeOfDay(state, rules);
        return $"Day {state.Day} ({Weekday(state.Day)}) {h:00}:{m:00}";
    }
}
