namespace MaidInLAN.Core;

/// <summary>The four attributes an employee can improve with skill points.</summary>
public enum Skill { Speed, Repair, Service, Stamina }

/// <summary>
/// Employee experience, levels and attributes. Every level-up gives one skill point; points are
/// spent between days. All effects are calculated here so the rules and the UI agree.
/// </summary>
public static class ProgressionRules
{
    public const int MaxSkillPoints = 5;

    // XP rewards per action
    public const int XpTakeOrder = 3;
    public const int XpServe = 8;
    public const int XpFastServeBonus = 4;
    public const int XpRepairPc = 10;
    public const int XpRebootNetwork = 15;

    /// <summary>XP needed to go from <paramref name="level"/> to the next level: 60, 100, 140, ...</summary>
    public static int XpToNextLevel(int level) => 60 + 40 * (level - 1);

    // Effects of the attributes
    public static float SpeedMultiplier(PlayerState p) => 1f + 0.06f * p.SpeedPoints;   // +6% walk speed / point
    public static float RepairTimeFactor(PlayerState p) => 1f - 0.1f * p.RepairPoints;  // -10% repair time / point
    public static int ServiceTipBonus(PlayerState p) => p.ServicePoints;                 // +$1 tip / point
    public static float HandStepFactor(PlayerState p) => 1f - 0.1f * p.ServicePoints;   // -10% hand-step time / point
    public static float MaxStamina(PlayerState p) => 100f + 20f * p.StaminaPoints;       // +20 stamina / point

    public static string Describe(Skill skill) => skill switch
    {
        Skill.Speed => "+6% walking speed per point",
        Skill.Repair => "-10% repair time per point",
        Skill.Service => "+$1 tip per served order and -10% hand-step time per point",
        _ => "+20 maximum stamina per point",
    };

    public static int PointsIn(PlayerState p, Skill skill) => skill switch
    {
        Skill.Speed => p.SpeedPoints,
        Skill.Repair => p.RepairPoints,
        Skill.Service => p.ServicePoints,
        _ => p.StaminaPoints,
    };

    /// <summary>Adds XP and handles level-ups. Returns how many levels were gained.</summary>
    public static int AddXp(PlayerState p, int amount)
    {
        p.Xp += amount;
        int gained = 0;
        while (p.Xp >= XpToNextLevel(p.Level))
        {
            p.Xp -= XpToNextLevel(p.Level);
            p.Level++;
            p.UnspentPoints++;
            gained++;
        }
        return gained;
    }

    public static bool CanSpend(PlayerState p, Skill skill) => p.UnspentPoints > 0 && PointsIn(p, skill) < MaxSkillPoints;

    public static bool TrySpend(PlayerState p, Skill skill)
    {
        if (!CanSpend(p, skill)) return false;
        p.UnspentPoints--;
        switch (skill)
        {
            case Skill.Speed: p.SpeedPoints++; break;
            case Skill.Repair: p.RepairPoints++; break;
            case Skill.Service: p.ServicePoints++; break;
            default:
                p.StaminaPoints++;
                p.MaxStamina = MaxStamina(p);
                break;
        }
        return true;
    }
}
