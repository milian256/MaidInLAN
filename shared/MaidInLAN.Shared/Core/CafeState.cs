using System.Collections.Generic;
using System.Linq;

// Everything in scripts/Core is plain C# and must NOT use Godot types (no `using Godot;`).
// That keeps it serializable to JSON and lets us move it into a shared library that the
// future ASP.NET Core server can also use.
namespace MaidInLAN.Core;

public enum ShiftPhase { NotStarted, Running, Ended }

public enum CustomerPhase
{
    Arriving,        // walking from the door to their PC
    Playing,         // happily gaming (or waiting for a repair if their PC is broken)
    WantsToOrder,    // shows "!" - an employee has to take the order
    WaitingForOrder, // order is being prepared / carried
    Leaving,         // walking out
}

/// <summary>NeedsHand: the machine is done, someone has to finish it by hand at the counter (MenuEntry.HandSeconds).</summary>
public enum OrderStatus { Preparing, Ready, Carried, NeedsHand }

public enum EquipmentKind { Computer, Network }

/// <summary>The complete state of one café. This is what a server would send to every client.</summary>
public class CafeState
{
    public ShiftPhase Phase { get; set; } = ShiftPhase.NotStarted;
    /// <summary>The current day (one shift per day). 0 before the first day starts.</summary>
    public int Day { get; set; }
    public float ShiftTimeLeft { get; set; }
    public int Money { get; set; }
    /// <summary>0..100</summary>
    public float Satisfaction { get; set; }
    public string ShiftEndReason { get; set; } = "";
    /// <summary>Long-term café reputation points (see PrestigeRules).</summary>
    public int Prestige { get; set; }
    public List<GoalState> Goals { get; set; } = new();
    /// <summary>Results of the day that just ended (null while a day is running).</summary>
    public DayReport LastDay { get; set; }

    /// <summary>Everyone who can act in the café: human players AND hired staff (same Id as their StaffState).</summary>
    public List<PlayerState> Players { get; set; } = new();
    /// <summary>Hired AI employees.</summary>
    public List<StaffState> Staff { get; set; } = new();
    /// <summary>People applying for a job today (hire them between days).</summary>
    public List<StaffState> Candidates { get; set; } = new();
    /// <summary>Buildable / upgradable places: PC spots, counter, router, lounge spots.</summary>
    public List<SlotState> Slots { get; set; } = new();
    /// <summary>Kitchen equipment the café owns (bought on the Build screen, never sold).</summary>
    public List<KitchenItem> Kitchen { get; set; } = new();
    public List<EquipmentState> Equipment { get; set; } = new();
    public List<CustomerState> Customers { get; set; } = new();
    public List<OrderState> Orders { get; set; } = new();
    public ShiftStats Stats { get; set; } = new();

    // Small lookup helpers so gameplay code stays readable.
    public PlayerState GetPlayer(int id) => Players.FirstOrDefault(p => p.Id == id);
    public EquipmentState GetEquipment(string id) => Equipment.FirstOrDefault(e => e.Id == id);
    public CustomerState GetCustomer(int id) => Customers.FirstOrDefault(c => c.Id == id);
    public OrderState GetOrder(int id) => Orders.FirstOrDefault(o => o.Id == id);
    public StaffState GetStaff(int id) => Staff.FirstOrDefault(s => s.Id == id);
    public SlotState GetSlot(string id) => Slots.FirstOrDefault(s => s.Id == id);

    /// <summary>Total comfort of all furniture in the café.</summary>
    public int Comfort => Slots.Where(s => s.Decor != DecorItem.None).Sum(s => BuildCatalog.Decor[s.Decor].Comfort);
    public CustomerState GetCustomerAtStation(string stationId) =>
        Customers.FirstOrDefault(c => c.StationId == stationId && c.Phase != CustomerPhase.Leaving);
    public OrderState GetOrderForCustomer(int customerId) => Orders.FirstOrDefault(o => o.CustomerId == customerId);

    public bool IsNetworkDown => Equipment.Any(e => e.Kind == EquipmentKind.Network && e.IsBroken);
    public PrestigeLevel PrestigeLevel => PrestigeRules.LevelFor(Prestige);
}

public class PlayerState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The order this employee is carrying, or null when their hands are free.</summary>
    public int? CarriedOrderId { get; set; }

    // Stamina (see StaminaRules). MaxStamina is per player so attributes can raise it later.
    public float Stamina { get; set; } = 100f;
    public float MaxStamina { get; set; } = 100f;
    public bool IsSprinting { get; set; }
    /// <summary>True after stamina ran out: no sprinting until it has recovered a bit.</summary>
    public bool IsExhausted { get; set; }
    /// <summary>Short pause after sprinting before stamina starts refilling.</summary>
    public float StaminaRegenDelayLeft { get; set; }

    // Progression (see ProgressionRules) - saved between days
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public int UnspentPoints { get; set; }
    public int SpeedPoints { get; set; }
    public int RepairPoints { get; set; }
    public int ServicePoints { get; set; }
    public int StaminaPoints { get; set; }
    
    /// <summary>Where the player's character is, in world pixels. Reported by the client every physics frame.</summary>
    public Point2 Position { get; set; }

    /// <summary>Multiplayer: this player pressed "Next day" and waits for the others. Reset when a day starts.</summary>
    public bool IsReady { get; set; }

    /// <summary>
    /// Multiplayer: the player left or lost the connection. They stay in the café (with their XP and skills)
    /// so they get the same player back when they rejoin, but they are not drawn and don't count for "ready".
    /// </summary>
    public bool IsAway { get; set; }

    /// <summary>
    /// Just served a maid-café speciality (MenuEntry.Moe) to this customer: while MoeTimeLeft runs,
    /// the player can say "Moe moe kyun!" there for a bonus (see LocalCafeSession.MoeMoeKyun).
    /// </summary>
    public int? MoeCustomerId { get; set; }
    public float MoeTimeLeft { get; set; }
}

public class EquipmentState
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public EquipmentKind Kind { get; set; }
    public bool IsBroken { get; set; }
    public float BrokenFor { get; set; }
}

public class CustomerState
{
    public int Id { get; set; }
    public string StationId { get; set; } = "";
    /// <summary>Which sprite variant to use. Purely visual, but the server picks it so everyone sees the same.</summary>
    public int Look { get; set; }
    public CustomerPhase Phase { get; set; }
    /// <summary>Counts down in Arriving / Playing / Leaving.</summary>
    public float PhaseTimeLeft { get; set; }
    /// <summary>Counts down while the customer is waiting for something (order taken, food, repair).</summary>
    public float Patience { get; set; }
    public float PatienceMax { get; set; }
    public MenuItem? WantedItem { get; set; }
    public int OrdersReceived { get; set; }
    public bool LeftAngry { get; set; }
    /// <summary>"Pro gamers" have less patience but tip better. They appear at higher prestige.</summary>
    public bool IsPro { get; set; }
}

public class OrderState
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string StationId { get; set; } = "";
    public MenuItem Item { get; set; }
    public OrderStatus Status { get; set; }
    public float PrepTimeLeft { get; set; }
    public int? CarriedByPlayerId { get; set; }
}

public class DayReport
{
    public int Day { get; set; }
    public int GoalsCompleted { get; set; }
    public int GoalsTotal { get; set; }
    public int GoalMoney { get; set; }
    public int WagesPaid { get; set; }
    public int DecorIncome { get; set; }
    /// <summary>Total prestige change of the day, goal rewards included.</summary>
    public int PrestigeGained { get; set; }
    public int PrestigeLevelBefore { get; set; }
    public int PrestigeLevelAfter { get; set; }
    public List<string> Unlocked { get; set; } = new();
}

public class ShiftStats
{
    public int MoneyEarned { get; set; }
    public int OrdersServed { get; set; }
    public int Repairs { get; set; }
    public int HappyCustomers { get; set; }
    public int AngryCustomers { get; set; }
}
