namespace MaidInLAN.Core;

public enum CafeEventType
{
    ShiftStarted,
    ShiftEnded,
    CustomerArrived,
    CustomerWantsToOrder,
    OrderTaken,
    OrderReady,
    OrderPickedUp,
    OrderServed,
    EquipmentBroke,
    EquipmentRepaired,
    CustomerLeftHappy,
    CustomerLeftAngry,
    GoalCompleted,
    GoalFailed,
    LevelUp,
    StaffHired,
    StaffFired,
    Built,
    ActionRejected, // a command was not allowed (e.g. "hands are full")
    OrderNeedsHand, // the machine is done, someone has to finish it at the counter
    MoeBonus,       // "Moe moe kyun!" after serving a speciality
}

/// <summary>
/// One-off things that happened, used for feedback (toasts, floating "+$5", sounds).
/// The persistent truth is always CafeState - events are only for presentation.
/// </summary>
public record CafeEvent(
    CafeEventType Type,
    string Message,
    string StationId = null,
    int? CustomerId = null,
    int? PlayerId = null,
    int Amount = 0);
