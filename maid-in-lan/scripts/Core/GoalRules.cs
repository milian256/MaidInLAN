using System;
using System.Collections.Generic;
using System.Linq;

namespace MaidInLAN.Core;

public enum GoalType { ServeOrders, FixCrashes, HappyCustomers, EarnMoney, FinishWithSatisfaction, NoAngryCustomers }

public enum GoalStatus { Active, Completed, Failed }

public class GoalState
{
    public GoalType Type { get; set; }
    public string Description { get; set; } = "";
    public int Target { get; set; }
    public int Progress { get; set; }
    public GoalStatus Status { get; set; }
    public int RewardMoney { get; set; }
    public int RewardPrestige { get; set; }
}

/// <summary>
/// Daily goals: three random objectives per day that get harder as the days go on.
/// Progress is read from the day's statistics, so the rest of the rules don't need to know about goals.
/// </summary>
public static class GoalRules
{
    public const int GoalsPerDay = 3;

    public static List<GoalState> CreateDailyGoals(int day, Random rng)
    {
        return Enum.GetValues<GoalType>()
            .OrderBy(_ => rng.Next())
            .Take(GoalsPerDay)
            .Select(type => Create(type, day))
            .ToList();
    }

    private static GoalState Create(GoalType type, int day)
    {
        var goal = new GoalState { Type = type, RewardMoney = 10 + 3 * day, RewardPrestige = 3 };
        switch (type)
        {
            case GoalType.ServeOrders:
                goal.Target = Math.Min(4 + day, 14);
                goal.Description = $"Serve {goal.Target} orders";
                break;
            case GoalType.FixCrashes:
                goal.Target = Math.Min(2 + day / 3, 6);
                goal.Description = $"Fix {goal.Target} crashes";
                break;
            case GoalType.HappyCustomers:
                goal.Target = Math.Min(2 + day / 2, 8);
                goal.Description = $"{goal.Target} happy customers";
                break;
            case GoalType.EarnMoney:
                goal.Target = Math.Min(30 + 10 * day, 150);
                goal.Description = $"Earn ${goal.Target}";
                break;
            case GoalType.FinishWithSatisfaction:
                goal.Target = 60 + Math.Min(3 * day, 25);
                goal.Description = $"Close at {goal.Target}%+ mood";
                goal.RewardPrestige = 4;
                break;
            case GoalType.NoAngryCustomers:
                goal.Target = 0;
                goal.Description = "No angry customers";
                goal.RewardPrestige = 4;
                break;
        }
        return goal;
    }

    /// <summary>
    /// Updates progress of all active goals. Goals that can only be judged at closing time are
    /// decided when <paramref name="endOfDay"/> is true. Returns the goals that changed status.
    /// </summary>
    public static List<GoalState> Evaluate(CafeState state, bool endOfDay)
    {
        var changed = new List<GoalState>();
        var stats = state.Stats;
        foreach (var goal in state.Goals.Where(g => g.Status == GoalStatus.Active))
        {
            switch (goal.Type)
            {
                case GoalType.ServeOrders: goal.Progress = stats.OrdersServed; break;
                case GoalType.FixCrashes: goal.Progress = stats.Repairs; break;
                case GoalType.HappyCustomers: goal.Progress = stats.HappyCustomers; break;
                case GoalType.EarnMoney: goal.Progress = stats.MoneyEarned; break;
                case GoalType.FinishWithSatisfaction: goal.Progress = (int)state.Satisfaction; break;
                case GoalType.NoAngryCustomers: goal.Progress = stats.AngryCustomers; break;
            }

            GoalStatus status = goal.Type switch
            {
                GoalType.NoAngryCustomers when goal.Progress > 0 => GoalStatus.Failed,
                GoalType.NoAngryCustomers or GoalType.FinishWithSatisfaction when !endOfDay => GoalStatus.Active,
                _ when goal.Progress >= goal.Target => GoalStatus.Completed,
                _ when endOfDay => GoalStatus.Failed,
                _ => GoalStatus.Active,
            };
            if (status != GoalStatus.Active)
            {
                goal.Status = status;
                changed.Add(goal);
            }
        }
        return changed;
    }
}
