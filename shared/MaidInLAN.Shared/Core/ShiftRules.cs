namespace MaidInLAN.Core;

/// <summary>
/// All balancing numbers in one place. Tweak these to make shifts easier or more chaotic.
/// Times are in seconds, satisfaction is 0..100.
/// </summary>
public class ShiftRules
{
    public float ShiftDuration { get; set; } = 180f;
    public int OpeningHour { get; set; } = 14; // the shift is shown as a clock from opening...
    public int ClosingHour { get; set; } = 23; // ...to closing time
    public float StartSatisfaction { get; set; } = 70f;

    // Movement & stamina (Shift = sprint)
    public float SprintSpeedMultiplier { get; set; } = 1.6f;
    public float StaminaDrainPerSecond { get; set; } = 28f; // ~3.5 s of sprinting from full
    public float StaminaRegenPerSecond { get; set; } = 22f; // ~4.5 s from empty to full
    public float StaminaRegenDelay { get; set; } = 0.5f;
    public float ExhaustedRecoverAt { get; set; } = 30f;    // after running dry, sprint again from here

    // Customers
    public float FirstCustomerDelay { get; set; } = 2f;
    public float CustomerSpawnMin { get; set; } = 6f;
    public float CustomerSpawnMax { get; set; } = 11f;
    public float WalkTime { get; set; } = 2.5f;
    public float PlayTimeMin { get; set; } = 5f;
    public float PlayTimeMax { get; set; } = 11f;
    public int MaxOrdersPerCustomer { get; set; } = 2;
    public float OrderPatience { get; set; } = 30f;    // waiting for someone to take the order
    public float DeliveryPatience { get; set; } = 45f; // waiting for the food/drink
    public float RepairPatience { get; set; } = 35f;   // sitting at a broken PC
    public int SessionFee { get; set; } = 6;           // paid when a customer leaves happy
    public float ProPatienceFactor { get; set; } = 0.7f; // pro gamers have 30% less patience...
    public int ProTipBonus { get; set; } = 3;            // ...but tip more

    // Equipment
    public float FirstBreakdownDelay { get; set; } = 20f;
    public float BreakdownMin { get; set; } = 16f;
    public float BreakdownMax { get; set; } = 28f;
    public float NetworkBreakChance { get; set; } = 0.25f;
    public float ComputerRepairSeconds { get; set; } = 2.0f;
    public float NetworkRepairSeconds { get; set; } = 3.0f;

    // Satisfaction changes
    public float ServeBonus { get; set; } = 6f;
    public float FastServeBonus { get; set; } = 3f;

    // "Moe moe kyun!" after serving a maid-café speciality (MenuEntry.Moe)
    public float MoeWindowSeconds { get; set; } = 1.5f;
    public int MoeTip { get; set; } = 3;
    public float MoeSatisfactionBonus { get; set; } = 3f;
    public float RepairBonus { get; set; } = 5f;
    public float HappyLeaveBonus { get; set; } = 2f;
    public float AngryLeavePenalty { get; set; } = 12f;
    public float NetworkDownDrainPerSecond { get; set; } = 0.8f;
    public float BrokenPcDrainPerSecond { get; set; } = 0.3f;
}
