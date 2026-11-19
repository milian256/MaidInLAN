namespace MaidInLAN.Core;

/// <summary>
/// All balancing numbers in one place. Tweak these to make shifts easier or more chaotic.
/// Times are in seconds, satisfaction is 0..100.
/// </summary>
public class ShiftRules
{
    public float ShiftDuration { get; set; } = 180f;
    public float StartSatisfaction { get; set; } = 70f;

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
    public float RepairBonus { get; set; } = 5f;
    public float HappyLeaveBonus { get; set; } = 2f;
    public float AngryLeavePenalty { get; set; } = 12f;
    public float NetworkDownDrainPerSecond { get; set; } = 0.8f;
    public float BrokenPcDrainPerSecond { get; set; } = 0.3f;
}
