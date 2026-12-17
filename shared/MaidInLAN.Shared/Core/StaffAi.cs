using System.Collections.Generic;
using System.Linq;

namespace MaidInLAN.Core;

/// <summary>
/// The "brain" of all hired employees. Every frame each employee is in one of three activities:
///
///   Idle    -> look for the most important unclaimed task for my role, plan a path to it
///   Walking -> follow the path; on arrival start working
///   Working -> wait for the work time, then send the SAME command a human player would send
///
/// A task is "claimed" by the employee doing it, so two employees never walk to the same job.
/// If the job disappears (a human was faster, the customer left), the employee simply drops it.
/// </summary>
public class StaffAi
{
    private readonly LocalCafeSession _session;

    public StaffAi(LocalCafeSession session) => _session = session;

    private CafeState State => _session.State;
    private CafeLayout Layout => _session.Layout;

    public void Update(float dt)
    {
        if (Layout?.Grid == null) return; // no level information -> staff can't move
        foreach (var staff in State.Staff)
        {
            var actor = State.GetPlayer(staff.Id);
            if (actor == null) continue;

            if (staff.Task != StaffTaskType.None && !IsStillNeeded(staff, actor))
                StopTask(staff);

            switch (staff.Activity)
            {
                case StaffActivity.Working:
                    staff.WorkTimeLeft -= dt;
                    if (staff.WorkTimeLeft <= 0)
                    {
                        Complete(staff);
                        StopTask(staff);
                    }
                    break;

                case StaffActivity.Walking:
                    // Walking to the idle spot can be interrupted by real work.
                    if (staff.Task == StaffTaskType.GoIdle && TryStartTask(staff, actor)) break;
                    WalkAlongPath(staff, dt);
                    if (staff.Path.Count == 0) Arrive(staff);
                    break;

                default:
                    if (!TryStartTask(staff, actor)) GoIdle(staff);
                    break;
            }
        }
    }

    // ------------------------------------------------------------------ choosing work

    private bool TryStartTask(StaffState staff, PlayerState actor)
    {
        var (type, target, point) = staff.Role == StaffRole.Server ? ChooseServerTask(staff, actor) : ChooseTechTask(staff);
        if (type == StaffTaskType.None) return false;
        StartTask(staff, type, target, point);
        return true;
    }

    private (StaffTaskType, string, Point2) ChooseServerTask(StaffState staff, PlayerState actor)
    {
        // 1. Carrying something? Deliver it.
        if (actor.CarriedOrderId is int orderId && State.GetOrder(orderId) is { } carried &&
            ServicePoint(carried.StationId) is Point2 deliverAt)
            return (StaffTaskType.Deliver, carried.CustomerId.ToString(), deliverAt);

        // 2. Ready orders waiting at the counter (that no other employee is already fetching)?
        int ready = State.Orders.Count(o => o.Status == OrderStatus.Ready);
        int fetching = State.Staff.Count(s => s != staff && s.Task == StaffTaskType.PickUp);
        if (ready > fetching)
            return (StaffTaskType.PickUp, "counter", Layout.CounterPoint);

        // 3. Orders that need a hand step at the counter (ketchup heart...), one employee per order.
        int needHand = State.Orders.Count(o => o.Status == OrderStatus.NeedsHand);
        int finishing = State.Staff.Count(s => s != staff && s.Task == StaffTaskType.HandStep);
        if (actor.CarriedOrderId == null && needHand > finishing)
            return (StaffTaskType.HandStep, "counter", Layout.CounterPoint);

        // 4. Customers who want to order - the most impatient first.
        var customer = State.Customers
            .Where(c => c.Phase == CustomerPhase.WantsToOrder && !IsClaimed(staff, StaffTaskType.TakeOrder, c.Id.ToString()))
            .OrderBy(c => c.Patience)
            .FirstOrDefault();
        if (customer != null && ServicePoint(customer.StationId) is Point2 orderAt)
            return (StaffTaskType.TakeOrder, customer.Id.ToString(), orderAt);

        return (StaffTaskType.None, "", default);
    }

    private (StaffTaskType, string, Point2) ChooseTechTask(StaffState staff)
    {
        // The router first (it hurts everybody), then PCs with a waiting customer, then empty ones.
        var broken = State.Equipment
            .Where(e => e.IsBroken && !IsClaimed(staff, StaffTaskType.Repair, e.Id))
            .OrderBy(e => e.Kind == EquipmentKind.Network ? 0 : State.GetCustomerAtStation(e.Id) != null ? 1 : 2)
            .FirstOrDefault();
        if (broken != null && ServicePoint(broken.Id) is Point2 repairAt)
            return (StaffTaskType.Repair, broken.Id, repairAt);
        return (StaffTaskType.None, "", default);
    }

    private bool IsClaimed(StaffState self, StaffTaskType type, string target) =>
        State.Staff.Any(s => s != self && s.Task == type && s.TaskTarget == target);

    private bool IsStillNeeded(StaffState staff, PlayerState actor)
    {
        switch (staff.Task)
        {
            case StaffTaskType.TakeOrder:
                return int.TryParse(staff.TaskTarget, out int c1) && State.GetCustomer(c1)?.Phase == CustomerPhase.WantsToOrder;
            case StaffTaskType.PickUp:
                return actor.CarriedOrderId == null && State.Orders.Any(o => o.Status == OrderStatus.Ready);
            case StaffTaskType.Deliver:
                return actor.CarriedOrderId is int id && State.GetOrder(id) is { } o && o.CustomerId.ToString() == staff.TaskTarget;
            case StaffTaskType.Repair:
                return State.GetEquipment(staff.TaskTarget)?.IsBroken == true;
            case StaffTaskType.HandStep:
                return actor.CarriedOrderId == null && State.Orders.Any(o => o.Status == OrderStatus.NeedsHand);
            default:
                return true;
        }
    }

    // ------------------------------------------------------------------ doing work

    private void StartTask(StaffState staff, StaffTaskType type, string target, Point2 destination)
    {
        staff.Task = type;
        staff.TaskTarget = target;
        staff.Activity = StaffActivity.Walking;
        staff.Path = Pathfinder.FindPath(Layout.Grid, staff.Position, destination)
                     ?? new List<Point2> { destination }; // no path found: walk straight (better than freezing)
    }

    private void GoIdle(StaffState staff)
    {
        if (!Layout.IdlePoints.TryGetValue(staff.Role, out var spot)) return;
        if (staff.Position.DistanceTo(spot) < 2f) return; // already there
        StartTask(staff, StaffTaskType.GoIdle, "", spot);
    }

    private static void WalkAlongPath(StaffState staff, float dt)
    {
        float budget = staff.Speed * dt;
        while (budget > 0 && staff.Path.Count > 0)
        {
            var next = staff.Path[0];
            float distance = staff.Position.DistanceTo(next);
            if (distance <= budget)
            {
                staff.Position = next;
                staff.Path.RemoveAt(0);
                budget -= distance;
            }
            else
            {
                staff.Position = staff.Position.MoveTowards(next, budget);
                budget = 0;
            }
        }
    }

    private void Arrive(StaffState staff)
    {
        if (staff.Task == StaffTaskType.GoIdle)
        {
            StopTask(staff);
            return;
        }

        float seconds = staff.Task switch
        {
            StaffTaskType.TakeOrder => StaffRules.TakeOrderSeconds,
            StaffTaskType.PickUp => StaffRules.PickUpSeconds,
            StaffTaskType.Deliver => StaffRules.ServeSeconds,
            StaffTaskType.HandStep => State.Orders.Where(o => o.Status == OrderStatus.NeedsHand).OrderBy(o => o.Id)
                .Select(o => Menu.Items[o.Item].HandSeconds).FirstOrDefault(),
            _ => State.GetEquipment(staff.TaskTarget)?.Kind == EquipmentKind.Network
                ? _session.Rules.NetworkRepairSeconds
                : _session.Rules.ComputerRepairSeconds,
        };
        staff.Activity = StaffActivity.Working;
        staff.WorkTimeTotal = staff.WorkTimeLeft = seconds / staff.Skill;
    }

    /// <summary>The employee finished the work: send the same command a human player would.</summary>
    private void Complete(StaffState staff)
    {
        switch (staff.Task)
        {
            case StaffTaskType.TakeOrder:
                _session.TakeOrder(staff.Id, int.Parse(staff.TaskTarget));
                break;
            case StaffTaskType.PickUp:
                _session.PickUpOrder(staff.Id);
                break;
            case StaffTaskType.Deliver:
                _session.ServeOrder(staff.Id, int.Parse(staff.TaskTarget));
                break;
            case StaffTaskType.Repair:
                _session.RepairEquipment(staff.Id, staff.TaskTarget);
                break;
            case StaffTaskType.HandStep:
                _session.FinishByHand(staff.Id);
                break;
        }
    }

    private static void StopTask(StaffState staff)
    {
        staff.Task = StaffTaskType.None;
        staff.TaskTarget = "";
        staff.Activity = StaffActivity.Idle;
        staff.Path.Clear();
        staff.WorkTimeLeft = staff.WorkTimeTotal = 0;
    }

    private Point2? ServicePoint(string id) => Layout.ServicePoints.TryGetValue(id, out var p) ? p : null;
}
