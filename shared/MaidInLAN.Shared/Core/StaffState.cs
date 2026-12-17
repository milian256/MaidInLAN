using System.Collections.Generic;

namespace MaidInLAN.Core;

public enum StaffRole { Server, Technician }

public enum StaffActivity { Idle, Walking, Working }

public enum StaffTaskType { None, GoIdle, TakeOrder, PickUp, Deliver, Repair, HandStep }

/// <summary>
/// A hired AI employee (or a job candidate). Hired staff are also "actors": they have a PlayerState
/// with the same Id, so they use exactly the same commands as human players (TakeOrder, ...).
/// </summary>
public class StaffState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public StaffRole Role { get; set; }
    /// <summary>Row in employee.png.</summary>
    public int Look { get; set; }
    /// <summary>Walking speed in pixels per second (the player walks 140).</summary>
    public float Speed { get; set; }
    /// <summary>Work speed: 1.0 = normal, 1.3 = 30% faster at taking orders, repairs, ...</summary>
    public float Skill { get; set; }
    public int DailyWage { get; set; }

    // What the employee is doing right now (reset every morning)
    public Point2 Position { get; set; }
    public StaffActivity Activity { get; set; }
    public StaffTaskType Task { get; set; }
    /// <summary>Customer id or equipment id the task is about.</summary>
    public string TaskTarget { get; set; } = "";
    public List<Point2> Path { get; set; } = new();
    public float WorkTimeLeft { get; set; }
    public float WorkTimeTotal { get; set; }
}
