using System;
using System.Collections.Generic;
using System.Linq;

namespace MaidInLAN.Core;

/// <summary>
/// LOCAL DEVELOPMENT SIMULATION - runs all café rules inside the game client.
///
/// This is NOT multiplayer and NOT a backend. It exists so the game is playable now.
/// Later these exact rules should run on the ASP.NET Core server (the server becomes
/// authoritative) and the client switches to a session that talks HTTP/JSON.
/// See docs/ARCHITECTURE.md.
/// </summary>
public class LocalCafeSession : ICafeSession
{
    public const string NetworkId = "network";

    public CafeState State { get; } = new();
    public event Action<CafeEvent> EventRaised;

    private readonly ShiftRules _rules;
    private readonly Random _rng;
    private int _nextCustomerId = 1;
    private int _nextOrderId = 1;
    private float _spawnTimer;
    private float _breakdownTimer;
    private int _nextCandidateId = 1;
    private readonly StaffAi _staffAi;

    /// <param name="slots">The café's buildable places as designed in the level (PC spots, lounge spots...).</param>
    /// <param name="save">Progress to continue from, or null for a new game.</param>
    public LocalCafeSession(IEnumerable<SlotInfo> slots, ShiftRules rules = null, int? seed = null,
        SaveData save = null)
    {
        _rules = rules ?? new ShiftRules();
        _rng = seed.HasValue ? new Random(seed.Value) : new Random();
        _staffAi = new StaffAi(this);

        if (save != null)
        {
            State.Day = save.Day;
            State.Money = save.Money;
            State.Prestige = save.Prestige;
            State.Players.AddRange(save.Players);
            State.Staff.AddRange(save.Staff ?? new List<StaffState>()); // version 1 saves had no staff
            State.Kitchen.AddRange(save.Kitchen ?? new List<KitchenItem>()); // before version 5 there was no kitchen
            if (save.Version < 4)
            {
                // Saves from before the switch to 32 px tiles store walking speeds for 16 px tiles.
                foreach (var staff in State.Staff) staff.Speed *= 1.75f;
            }
        }
        if (State.GetPlayer(1) == null)
            State.Players.Add(new PlayerState { Id = 1, Name = "Player 1" });
        CreateSlots(slots, save?.Slots);
        foreach (var slot in State.Slots.Where(s => s.Kind == SlotKind.PcStation && s.Level > 0))
            AddComputer(slot);
        State.Equipment.Add(new EquipmentState { Id = NetworkId, DisplayName = "Router", Kind = EquipmentKind.Network });
    }

    /// <summary>Slots come from the level; a save only changes their level / furniture.</summary>
    private void CreateSlots(IEnumerable<SlotInfo> slots, List<SlotState> saved)
    {
        var all = slots.ToList();
        if (all.All(s => s.Kind != SlotKind.Counter)) all.Add(new SlotInfo(BuildCatalog.CounterSlotId, "Counter", SlotKind.Counter));
        if (all.All(s => s.Kind != SlotKind.Router)) all.Add(new SlotInfo(NetworkId, "Router", SlotKind.Router));

        foreach (var info in all)
        {
            var fromSave = saved?.FirstOrDefault(s => s.Id == info.Id);
            State.Slots.Add(new SlotState
            {
                Id = info.Id,
                DisplayName = info.DisplayName,
                Kind = info.Kind,
                Level = fromSave?.Level ?? info.StartLevel,
                Decor = fromSave?.Decor ?? info.StartDecor,
            });
        }
    }

    private void AddComputer(SlotState slot) =>
        State.Equipment.Add(new EquipmentState { Id = slot.Id, DisplayName = slot.DisplayName, Kind = EquipmentKind.Computer });

    private int SlotLevel(string id) => State.GetSlot(id)?.Level ?? 1;

    public ShiftRules Rules => _rules;

    /// <summary>Positions and walkable floor of the café. Without it, hired staff stand still.</summary>
    public CafeLayout Layout { get; set; }

    /// <summary>The persistent part of the state, for saving at the end of a day.</summary>
    public SaveData CreateSaveData() => new()
    {
        Day = State.Day,
        Money = State.Money,
        Prestige = State.Prestige,
        Players = State.Players.ToList(),
        Staff = State.Staff.ToList(),
        Slots = State.Slots.ToList(),
        Kitchen = State.Kitchen.ToList(),
    };

    // ------------------------------------------------------------------ shift flow

    public void StartShift()
    {
        State.Phase = ShiftPhase.Running;
        State.Day++;
        State.LastDay = null;
        State.Goals = GoalRules.CreateDailyGoals(State.Day, _rng);
        State.ShiftTimeLeft = _rules.ShiftDuration;
        State.Satisfaction = _rules.StartSatisfaction;
        State.ShiftEndReason = "";
        State.Stats = new ShiftStats();
        State.Customers.Clear();
        State.Orders.Clear();
        foreach (var e in State.Equipment) { e.IsBroken = false; e.BrokenFor = 0; }
        foreach (var p in State.Players)
        {
            p.CarriedOrderId = null;
            p.MaxStamina = ProgressionRules.MaxStamina(p);
            p.Stamina = p.MaxStamina;
            p.IsSprinting = p.IsExhausted = false;
            p.IsReady = false;
            p.MoeCustomerId = null;
            p.MoeTimeLeft = 0;
        }
        foreach (var s in State.Staff)
        {
            // Everyone starts the day at the door with nothing to do.
            s.Position = Layout?.Door ?? default;
            s.Activity = StaffActivity.Idle;
            s.Task = StaffTaskType.None;
            s.Path.Clear();
        }
        State.Candidates.Clear();

        _spawnTimer = _rules.FirstCustomerDelay;
        _breakdownTimer = _rules.FirstBreakdownDelay;
        Raise(new CafeEvent(CafeEventType.ShiftStarted,
            $"Day {State.Day} ({GameClock.Weekday(State.Day)}) - doors are open!"));
    }

    public void Update(double delta)
    {
        if (State.Phase != ShiftPhase.Running) return;
        float dt = (float)delta;

        State.ShiftTimeLeft -= dt;
        if (State.ShiftTimeLeft <= 0)
        {
            State.ShiftTimeLeft = 0;
            EndShift("Shift complete!");
            return;
        }

        _spawnTimer -= dt;
        if (_spawnTimer <= 0)
        {
            TrySpawnCustomer(null);
            _spawnTimer = RandRange(_rules.CustomerSpawnMin, _rules.CustomerSpawnMax)
                          * State.PrestigeLevel.SpawnIntervalFactor;
        }

        _breakdownTimer -= dt;
        if (_breakdownTimer <= 0)
        {
            TryBreakSomething();
            _breakdownTimer = RandRange(_rules.BreakdownMin, _rules.BreakdownMax);
        }

        UpdateOrders(dt);
        UpdateMoeWindows(dt);
        UpdateCustomers(dt);
        _staffAi.Update(dt);
        UpdateEquipment(dt);
        UpdateGoals(endOfDay: false);

        if (State.Satisfaction <= 0)
            EndShift("Customers are furious - the café had to close early!");
    }

    private void EndShift(string reason)
    {
        if (State.Phase == ShiftPhase.Ended) return;
        var levelBefore = State.PrestigeLevel;
        int prestigeBefore = State.Prestige;

        UpdateGoals(endOfDay: true);
        State.Prestige = Math.Max(0, State.Prestige + PrestigeRules.DayEndGain(State));
        var levelAfter = State.PrestigeLevel;

        int wages = State.Staff.Sum(s => s.DailyWage);
        State.Money -= wages; // may go negative: hiring too many people costs!
        int decorIncome = State.Slots.Where(s => s.Decor != DecorItem.None).Sum(s => BuildCatalog.Decor[s.Decor].DailyIncome);
        State.Money += decorIncome; // arcade and vending machines earn a little by themselves
        State.Candidates = StaffRules.CreateCandidates(State.Day, _rng, _nextCandidateId,
            State.Staff.Select(s => s.Name).ToList());
        _nextCandidateId += StaffRules.CandidatesPerDay;

        var report = new DayReport
        {
            Day = State.Day,
            GoalsCompleted = State.Goals.Count(g => g.Status == GoalStatus.Completed),
            GoalsTotal = State.Goals.Count,
            GoalMoney = State.Goals.Where(g => g.Status == GoalStatus.Completed).Sum(g => g.RewardMoney),
            WagesPaid = wages,
            DecorIncome = decorIncome,
            PrestigeGained = State.Prestige - prestigeBefore,
            PrestigeLevelBefore = levelBefore.Level,
            PrestigeLevelAfter = levelAfter.Level,
        };
        foreach (var level in PrestigeRules.Levels.Where(l => l.Level > levelBefore.Level && l.Level <= levelAfter.Level))
            report.Unlocked.AddRange(Menu.Items.Values.Where(m => m.RequiredPrestigeLevel == level.Level).Select(m =>
                m.Needs is { } needs && !State.Kitchen.Contains(needs)
                    ? $"{m.Name} (buy a {BuildCatalog.Kitchen[needs].Name})"
                    : m.Name));

        State.LastDay = report;
        State.Phase = ShiftPhase.Ended;
        State.ShiftEndReason = reason;
        Raise(new CafeEvent(CafeEventType.ShiftEnded, reason));
    }

    /// <summary>Checks daily goals and pays out rewards for newly completed ones.</summary>
    private void UpdateGoals(bool endOfDay)
    {
        foreach (var goal in GoalRules.Evaluate(State, endOfDay))
        {
            if (goal.Status == GoalStatus.Completed)
            {
                // Rewards go straight to the cash register (not into "MoneyEarned", which goals count).
                State.Money += goal.RewardMoney;
                State.Prestige += goal.RewardPrestige;
                Raise(new CafeEvent(CafeEventType.GoalCompleted,
                    $"Goal done: {goal.Description}! +${goal.RewardMoney}, +{goal.RewardPrestige} prestige",
                    Amount: goal.RewardMoney));
            }
            else
            {
                Raise(new CafeEvent(CafeEventType.GoalFailed, $"Goal failed: {goal.Description}"));
            }
        }
    }

    // ------------------------------------------------------------------ commands (player actions)

    public void UpdateMovement(int playerId, bool isMoving, bool wantsToSprint, double delta)
    {
        var player = State.GetPlayer(playerId);
        if (player == null) return;
        StaminaRules.Apply(player, isMoving, wantsToSprint && IsRunning(), (float)delta, _rules);
    }

    /// <summary>
    /// Multiplayer: "I am ready for the next day." Only counts while no day is running: before the first day
    /// (the lobby) and between days. (The room decides when all are ready.)
    /// </summary>
    public void SetReady(int playerId, bool ready)
    {
        if (State.Phase == ShiftPhase.Running) return;
        var player = State.GetPlayer(playerId);
        if (player != null) player.IsReady = ready;
    }

    /// <summary>A player joins, or comes back (a player who was away gets their old state back).</summary>
    public void AddPlayer(int id)
    {
        var player = State.GetPlayer(id);
        if (player == null)
            State.Players.Add(new PlayerState { Id = id, Name = $"Player {id}" });
        else
            player.IsAway = false;
    }

    /// <summary>
    /// A player left or lost the connection. They stay in the state (marked away) so they can rejoin
    /// with their XP and skills; anything they were carrying goes back to the counter.
    /// </summary>
    public void SetAway(int id)
    {
        var player = State.GetPlayer(id);
        if (player == null) return;

        if (player.CarriedOrderId is int orderId && State.GetOrder(orderId) is { } order)
        {
            order.Status = OrderStatus.Ready;
            order.CarriedByPlayerId = null;
        }
        player.CarriedOrderId = null;
        player.IsAway = true;
        player.IsReady = false;
        player.IsSprinting = false;
        player.MoeCustomerId = null;
        player.MoeTimeLeft = 0;
    }

    public void ReportPosition(int playerId, Point2 position)
    {
        var player = State.GetPlayer(playerId);
        if (player == null) return;
        player.Position = position;
    }

    public void TakeOrder(int playerId, int customerId)
    {
        var customer = State.GetCustomer(customerId);
        if (!IsRunning() || customer == null || customer.Phase != CustomerPhase.WantsToOrder || customer.WantedItem == null)
        {
            Reject(playerId, "There is no order to take here.");
            return;
        }

        var item = customer.WantedItem.Value;
        State.Orders.Add(new OrderState
        {
            Id = _nextOrderId++,
            CustomerId = customer.Id,
            StationId = customer.StationId,
            Item = item,
            Status = OrderStatus.Preparing,
            PrepTimeLeft = Menu.Items[item].PrepSeconds * BuildCatalog.CounterPrepFactor(SlotLevel(BuildCatalog.CounterSlotId)),
        });
        customer.Phase = CustomerPhase.WaitingForOrder;
        customer.Patience = customer.PatienceMax = PatienceFor(customer, _rules.DeliveryPatience);

        Raise(new CafeEvent(CafeEventType.OrderTaken, $"{StationName(customer.StationId)} ordered {Menu.NameOf(item)}.",
            customer.StationId, customer.Id, playerId));
        GiveXp(playerId, ProgressionRules.XpTakeOrder);
    }

    public void PickUpOrder(int playerId)
    {
        var player = State.GetPlayer(playerId);
        if (!IsRunning() || player == null) return;
        if (player.CarriedOrderId != null)
        {
            Reject(playerId, "Your hands are full!");
            return;
        }

        var order = State.Orders.Where(o => o.Status == OrderStatus.Ready).OrderBy(o => o.Id).FirstOrDefault();
        if (order == null)
        {
            Reject(playerId, "Nothing is ready yet.");
            return;
        }

        order.Status = OrderStatus.Carried;
        order.CarriedByPlayerId = playerId;
        player.CarriedOrderId = order.Id;
        Raise(new CafeEvent(CafeEventType.OrderPickedUp,
            $"Picked up {Menu.NameOf(order.Item)} for {StationName(order.StationId)}.", order.StationId, order.CustomerId,
            playerId));
    }

    public void ServeOrder(int playerId, int customerId)
    {
        var player = State.GetPlayer(playerId);
        var order = player?.CarriedOrderId is int orderId ? State.GetOrder(orderId) : null;
        var customer = State.GetCustomer(customerId);
        if (!IsRunning() || order == null || customer == null || customer.Phase != CustomerPhase.WaitingForOrder)
        {
            Reject(playerId, "Nothing to serve here.");
            return;
        }
        if (order.CustomerId != customerId)
        {
            Reject(playerId, $"Wrong customer - this {Menu.NameOf(order.Item)} is for {StationName(order.StationId)}.");
            return;
        }

        int price = PrestigeRules.PriceOf(order.Item, State.Prestige);
        int tip = State.Satisfaction >= 70 ? 2 : State.Satisfaction >= 40 ? 1 : 0;
        tip += ProgressionRules.ServiceTipBonus(player);
        if (customer.IsPro) tip += _rules.ProTipBonus;
        bool fast = customer.Patience > customer.PatienceMax / 2;
        Earn(price + tip);
        AddSatisfaction(_rules.ServeBonus + (fast ? _rules.FastServeBonus : 0));
        State.Stats.OrdersServed++;

        State.Orders.Remove(order);
        player.CarriedOrderId = null;
        customer.OrdersReceived++;
        customer.WantedItem = null;
        customer.Phase = CustomerPhase.Playing;
        customer.PhaseTimeLeft = RandRange(_rules.PlayTimeMin, _rules.PlayTimeMax);
        customer.Patience = customer.PatienceMax = 0;

        // Specialities served by a human (not by hired staff) open a short "Moe moe kyun!" window.
        bool moe = Menu.Items[order.Item].Moe && State.GetStaff(playerId) == null;
        player.MoeCustomerId = moe ? customer.Id : null;
        player.MoeTimeLeft = moe ? _rules.MoeWindowSeconds : 0;

        Raise(new CafeEvent(CafeEventType.OrderServed,
            fast ? "Served fast - they loved it!" : $"Served {Menu.NameOf(order.Item)}.",
            customer.StationId, customer.Id, playerId, price + tip));
        GiveXp(playerId, ProgressionRules.XpServe + (fast ? ProgressionRules.XpFastServeBonus : 0));
    }

    public void FinishByHand(int playerId)
    {
        var player = State.GetPlayer(playerId);
        if (!IsRunning() || player == null) return;
        if (player.CarriedOrderId != null)
        {
            Reject(playerId, "Your hands are full!");
            return;
        }
        var order = State.Orders.Where(o => o.Status == OrderStatus.NeedsHand).OrderBy(o => o.Id).FirstOrDefault();
        if (order == null)
        {
            Reject(playerId, "Nothing to finish here.");
            return;
        }

        order.Status = OrderStatus.Ready;
        Raise(new CafeEvent(CafeEventType.OrderReady,
            $"{Menu.NameOf(order.Item)} for {StationName(order.StationId)} is ready at the counter.",
            order.StationId, order.CustomerId, playerId));
        GiveXp(playerId, ProgressionRules.XpTakeOrder);
    }

    public void MoeMoeKyun(int playerId)
    {
        var player = State.GetPlayer(playerId);
        var customer = player?.MoeCustomerId is int id ? State.GetCustomer(id) : null;
        if (!IsRunning() || customer == null || player.MoeTimeLeft <= 0)
        {
            Reject(playerId, "Too late for moe moe kyun.");
            return;
        }

        player.MoeCustomerId = null;
        player.MoeTimeLeft = 0;
        Earn(_rules.MoeTip);
        AddSatisfaction(_rules.MoeSatisfactionBonus);
        Raise(new CafeEvent(CafeEventType.MoeBonus, "Moe moe kyun!", customer.StationId, customer.Id, playerId, _rules.MoeTip));
    }

    private void UpdateMoeWindows(float dt)
    {
        foreach (var p in State.Players.Where(p => p.MoeTimeLeft > 0))
        {
            p.MoeTimeLeft -= dt;
            if (p.MoeTimeLeft <= 0)
            {
                p.MoeTimeLeft = 0;
                p.MoeCustomerId = null;
            }
        }
    }

    public void RepairEquipment(int playerId, string equipmentId)
    {
        var eq = State.GetEquipment(equipmentId);
        if (!IsRunning() || eq == null || !eq.IsBroken)
        {
            Reject(playerId, "That doesn't need fixing.");
            return;
        }

        eq.IsBroken = false;
        eq.BrokenFor = 0;
        AddSatisfaction(_rules.RepairBonus);
        State.Stats.Repairs++;

        var customer = eq.Kind == EquipmentKind.Computer ? State.GetCustomerAtStation(eq.Id) : null;
        if (customer != null && customer.Phase == CustomerPhase.Playing)
            customer.Patience = customer.PatienceMax = 0;

        Raise(new CafeEvent(CafeEventType.EquipmentRepaired,
            eq.Kind == EquipmentKind.Network ? "Network is back online!" : $"{eq.DisplayName} is running again.",
            eq.Id, customer?.Id, playerId));
        GiveXp(playerId, eq.Kind == EquipmentKind.Network ? ProgressionRules.XpRebootNetwork : ProgressionRules.XpRepairPc);
    }

    public void SpendSkillPoint(int playerId, Skill skill)
    {
        var player = State.GetPlayer(playerId);
        if (player == null || !ProgressionRules.TrySpend(player, skill))
            Reject(playerId, "No skill point available for that.");
    }

    public void HireStaff(int candidateId, int playerId)
    {
        var candidate = State.Candidates.FirstOrDefault(c => c.Id == candidateId);
        if (IsRunning() || candidate == null)
        {
            Reject(playerId, "You can only hire between days.");
            return;
        }
        if (State.Staff.Count >= StaffRules.MaxStaff)
        {
            Reject(playerId, $"The café has room for at most {StaffRules.MaxStaff} employees.");
            return;
        }

        int actorId = Math.Max(StaffRules.FirstStaffActorId, State.Players.Max(p => p.Id) + 1);
        candidate.Id = actorId;
        State.Candidates.Remove(candidate);
        State.Staff.Add(candidate);
        State.Players.Add(new PlayerState { Id = actorId, Name = candidate.Name });
        Raise(new CafeEvent(CafeEventType.StaffHired,
            $"{candidate.Name} joins as {candidate.Role} (${candidate.DailyWage}/day)."));
    }

    public void FireStaff(int staffId, int playerId)
    {
        var staff = State.GetStaff(staffId);
        if (IsRunning() || staff == null)
        {
            Reject(playerId, "You can only change staff between days.");
            return;
        }
        State.Staff.Remove(staff);
        State.Players.RemoveAll(p => p.Id == staffId);
        Raise(new CafeEvent(CafeEventType.StaffFired, $"{staff.Name} left the café."));
    }

    // ------------------------------------------------------------------ building (between days)

    public void BuyPc(string slotId, int playerId)
    {
        var slot = State.GetSlot(slotId);
        if (!CanBuild(slot, SlotKind.PcStation, playerId)) return;
        if (slot.Level > 0)
        {
            Reject(playerId, "There is already a PC here.");
            return;
        }
        int builtPcs = State.Slots.Count(s => s.Kind == SlotKind.PcStation && s.Level > 0);
        if (!TryPay(BuildCatalog.NewPcCost(builtPcs), playerId)) return;

        slot.Level = 1;
        AddComputer(slot);
        Raise(new CafeEvent(CafeEventType.Built, $"New PC installed: {slot.DisplayName}!", slot.Id));
    }

    public void UpgradeSlot(string slotId, int playerId)
    {
        var slot = State.GetSlot(slotId);
        if (!CanBuild(slot, null, playerId)) return;
        if (slot.Kind == SlotKind.Decor || slot.Level < 1 || slot.Level >= BuildCatalog.MaxLevel)
        {
            Reject(playerId, "This can't be upgraded any further.");
            return;
        }
        if (!TryPay(BuildCatalog.UpgradeCost(slot.Kind, slot.Level), playerId)) return;

        slot.Level++;
        Raise(new CafeEvent(CafeEventType.Built, $"{slot.DisplayName} upgraded to level {slot.Level}!", slot.Id));
    }

    public void BuyDecor(string slotId, DecorItem item, int playerId)
    {
        var slot = State.GetSlot(slotId);
        if (!CanBuild(slot, SlotKind.Decor, playerId)) return;
        if (item == DecorItem.None || slot.Decor == item)
        {
            Reject(playerId, "That is already there.");
            return;
        }
        if (!TryPay(BuildCatalog.Decor[item].Cost, playerId)) return;

        slot.Decor = item; // replaces whatever stood there before (no refund)
        Raise(new CafeEvent(CafeEventType.Built, $"{BuildCatalog.Decor[item].Name} placed in {slot.DisplayName}.", slot.Id));
    }

    /// <summary>Buys kitchen equipment, so customers can order what it makes (between days only).</summary>
    public void BuyKitchen(KitchenItem item, int playerId)
    {
        if (IsRunning())
        {
            Reject(playerId, "Building is only possible between days.");
            return;
        }
        var entry = BuildCatalog.Kitchen[item];
        if (State.Kitchen.Contains(item))
        {
            Reject(playerId, $"The café already has a {entry.Name}.");
            return;
        }
        int level = BuildCatalog.KitchenRequiredPrestige(item);
        if (State.PrestigeLevel.Level < level)
        {
            Reject(playerId, $"The {entry.Name} unlocks at café level {level}.");
            return;
        }
        if (!TryPay(entry.Cost, playerId)) return;

        State.Kitchen.Add(item);
        Raise(new CafeEvent(CafeEventType.Built,
            $"{entry.Name} installed - new on the menu: {BuildCatalog.KitchenMakes(item)}.", BuildCatalog.CounterSlotId));
    }

    private bool CanBuild(SlotState slot, SlotKind? requiredKind, int playerId)
    {
        if (IsRunning())
        {
            Reject(playerId, "Building is only possible between days.");
            return false;
        }
        if (slot == null || (requiredKind != null && slot.Kind != requiredKind))
        {
            Reject(playerId, "You can't build that here.");
            return false;
        }
        return true;
    }

    private bool TryPay(int cost, int playerId)
    {
        if (State.Money < cost)
        {
            Reject(playerId, $"Not enough money (${cost} needed).");
            return false;
        }
        State.Money -= cost;
        return true;
    }

    private void GiveXp(int playerId, int amount)
    {
        var player = State.GetPlayer(playerId);
        if (player == null) return;
        int levels = ProgressionRules.AddXp(player, amount);
        if (levels > 0 && State.GetStaff(playerId) == null) // staff level silently (for now)
            Raise(new CafeEvent(CafeEventType.LevelUp,
                $"Level up! You are now level {player.Level} - spend your point after the shift.", PlayerId: playerId));
    }

    // ------------------------------------------------------------------ simulation

    private void UpdateOrders(float dt)
    {
        foreach (var order in State.Orders.Where(o => o.Status == OrderStatus.Preparing))
        {
            order.PrepTimeLeft -= dt;
            if (order.PrepTimeLeft <= 0)
            {
                order.PrepTimeLeft = 0;
                var entry = Menu.Items[order.Item];
                if (entry.HandSeconds > 0)
                {
                    order.Status = OrderStatus.NeedsHand;
                    Raise(new CafeEvent(CafeEventType.OrderNeedsHand,
                        $"{entry.Name} for {StationName(order.StationId)}: {entry.HandStep} at the counter!",
                        order.StationId, order.CustomerId));
                    continue;
                }
                order.Status = OrderStatus.Ready;
                Raise(new CafeEvent(CafeEventType.OrderReady,
                    $"{Menu.NameOf(order.Item)} for {StationName(order.StationId)} is ready at the counter.",
                    order.StationId, order.CustomerId));
            }
        }
    }

    private void UpdateCustomers(float dt)
    {
        // ToList(): we may remove customers while looping.
        foreach (var c in State.Customers.ToList())
        {
            switch (c.Phase)
            {
                case CustomerPhase.Arriving:
                    c.PhaseTimeLeft -= dt;
                    if (c.PhaseTimeLeft <= 0)
                    {
                        c.Phase = CustomerPhase.Playing;
                        c.PhaseTimeLeft = RandRange(_rules.PlayTimeMin, _rules.PlayTimeMax);
                    }
                    break;

                case CustomerPhase.Playing:
                    if (State.GetEquipment(c.StationId)?.IsBroken == true)
                    {
                        // Can't play - the clock is ticking until someone repairs the PC.
                        c.Patience -= dt;
                        if (c.Patience <= 0) LeaveAngry(c, "gave up on their broken PC");
                        break;
                    }
                    c.PhaseTimeLeft -= dt;
                    if (c.PhaseTimeLeft <= 0)
                    {
                        bool wantsMore = c.OrdersReceived == 0 || (c.OrdersReceived < _rules.MaxOrdersPerCustomer && _rng.NextDouble() < 0.5);
                        if (wantsMore) StartWantingToOrder(c);
                        else LeaveHappy(c);
                    }
                    break;

                case CustomerPhase.WantsToOrder:
                case CustomerPhase.WaitingForOrder:
                    c.Patience -= dt;
                    if (c.Patience <= 0)
                        LeaveAngry(c, c.Phase == CustomerPhase.WantsToOrder ? "got tired of waiting to order" : "never got their order");
                    break;

                case CustomerPhase.Leaving:
                    c.PhaseTimeLeft -= dt;
                    if (c.PhaseTimeLeft <= 0) State.Customers.Remove(c);
                    break;
            }
        }
    }

    private void UpdateEquipment(float dt)
    {
        foreach (var eq in State.Equipment.Where(e => e.IsBroken))
        {
            eq.BrokenFor += dt;
            if (eq.Kind == EquipmentKind.Network)
                AddSatisfaction(-_rules.NetworkDownDrainPerSecond * dt);
            else if (State.GetCustomerAtStation(eq.Id) != null)
                AddSatisfaction(-_rules.BrokenPcDrainPerSecond * dt);
        }
    }

    private void StartWantingToOrder(CustomerState c)
    {
        var items = Menu.Orderable(State, GameClock.TimeOfDay(State, _rules).Hour);
        c.WantedItem = items[_rng.Next(items.Count)];
        c.Phase = CustomerPhase.WantsToOrder;
        c.Patience = c.PatienceMax = PatienceFor(c, _rules.OrderPatience);
        Raise(new CafeEvent(CafeEventType.CustomerWantsToOrder, $"{StationName(c.StationId)} wants to order!",
            c.StationId, c.Id));
    }

    private bool TrySpawnCustomer(string stationId)
    {
        var free = State.Equipment
            .Where(e => e.Kind == EquipmentKind.Computer && !e.IsBroken && State.GetCustomerAtStation(e.Id) == null)
            .Where(e => stationId == null || e.Id == stationId)
            .ToList();
        if (free.Count == 0) return false;

        var station = free[_rng.Next(free.Count)];
        bool isPro = _rng.NextDouble() < State.PrestigeLevel.ProCustomerChance;
        var c = new CustomerState
        {
            Id = _nextCustomerId++,
            StationId = station.Id,
            IsPro = isPro,
            Look = isPro ? 4 : _rng.Next(4), // row 4 of customers.png is the black-and-gold pro look
            Phase = CustomerPhase.Arriving,
            PhaseTimeLeft = _rules.WalkTime,
        };
        State.Customers.Add(c);
        Raise(new CafeEvent(CafeEventType.CustomerArrived,
            isPro ? "A pro gamer arrived - impatient, but big tips!" : "A customer arrived.", station.Id, c.Id));
        return true;
    }

    private void TryBreakSomething()
    {
        var network = State.GetEquipment(NetworkId);
        float networkChance = _rules.NetworkBreakChance * BuildCatalog.RouterBreakFactor(SlotLevel(NetworkId));
        if (network != null && !network.IsBroken && _rng.NextDouble() < networkChance)
        {
            Break(network);
            return;
        }

        // Prefer PCs somebody is playing on - that's where it hurts (and where it's funny).
        var candidates = State.Equipment
            .Where(e => e.Kind == EquipmentKind.Computer && !e.IsBroken)
            .Where(e => State.GetCustomerAtStation(e.Id)?.Phase == CustomerPhase.Playing)
            .ToList();
        if (candidates.Count == 0) return;

        // Upgraded PCs break less often: pick randomly, weighted by each PC's break weight.
        var weights = candidates.Select(e => BuildCatalog.PcBreakWeight(SlotLevel(e.Id))).ToList();
        float roll = (float)_rng.NextDouble() * weights.Sum();
        for (int i = 0; i < candidates.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0)
            {
                Break(candidates[i]);
                return;
            }
        }
        Break(candidates[^1]);
    }

    private void Break(EquipmentState eq)
    {
        eq.IsBroken = true;
        eq.BrokenFor = 0;
        var customer = eq.Kind == EquipmentKind.Computer ? State.GetCustomerAtStation(eq.Id) : null;
        if (customer != null)
            customer.Patience = customer.PatienceMax = PatienceFor(customer, _rules.RepairPatience);

        string msg = eq.Kind == EquipmentKind.Network
            ? "The router crashed - the whole café is lagging!"
            : $"{eq.DisplayName} crashed! Bluescreen!";
        Raise(new CafeEvent(CafeEventType.EquipmentBroke, msg, eq.Id, customer?.Id));
    }

    private void LeaveHappy(CustomerState c)
    {
        c.Phase = CustomerPhase.Leaving;
        c.PhaseTimeLeft = _rules.WalkTime;
        int fee = _rules.SessionFee + BuildCatalog.PcSessionFeeBonus(SlotLevel(c.StationId)); // better PCs, higher fee
        Earn(fee);
        AddSatisfaction(_rules.HappyLeaveBonus);
        State.Stats.HappyCustomers++;
        Raise(new CafeEvent(CafeEventType.CustomerLeftHappy, "A happy customer paid for their session.",
            c.StationId, c.Id, Amount: fee));
    }

    private void LeaveAngry(CustomerState c, string reason)
    {
        c.Phase = CustomerPhase.Leaving;
        c.PhaseTimeLeft = _rules.WalkTime;
        c.LeftAngry = true;
        c.WantedItem = null;
        AddSatisfaction(-_rules.AngryLeavePenalty);
        State.Stats.AngryCustomers++;

        var order = State.GetOrderForCustomer(c.Id);
        if (order != null)
        {
            if (order.CarriedByPlayerId is int pid && State.GetPlayer(pid) is { } carrier)
                carrier.CarriedOrderId = null;
            State.Orders.Remove(order);
        }

        Raise(new CafeEvent(CafeEventType.CustomerLeftAngry, $"Customer at {StationName(c.StationId)} {reason}.",
            c.StationId, c.Id));
    }

    // ------------------------------------------------------------------ debug helpers (local only)

    public void DebugSpawnCustomer(string stationId = null) => TrySpawnCustomer(stationId);

    public void DebugBreak(string equipmentId)
    {
        var eq = State.GetEquipment(equipmentId);
        if (eq != null && !eq.IsBroken) Break(eq);
    }

    /// <summary>Skips the waiting: makes the customer seated and immediately wanting an order.</summary>
    public void DebugMakeCustomerOrder(int customerId)
    {
        var c = State.GetCustomer(customerId);
        if (c != null && c.Phase is CustomerPhase.Arriving or CustomerPhase.Playing) StartWantingToOrder(c);
    }

    public void DebugEndShift() => EndShift("Shift ended early (debug).");

    public void DebugGrantXp(int playerId, int amount) => GiveXp(playerId, amount);

    public void DebugAddPrestige(int amount) => State.Prestige += amount;

    // ------------------------------------------------------------------ helpers

    private bool IsRunning() => State.Phase == ShiftPhase.Running;

    private float PatienceFor(CustomerState c, float basePatience) =>
        basePatience * (c.IsPro ? _rules.ProPatienceFactor : 1f) * (1f + BuildCatalog.PatienceBonus(State.Comfort));

    private void Earn(int amount)
    {
        State.Money += amount;
        State.Stats.MoneyEarned += amount;
    }

    private void AddSatisfaction(float amount) =>
        State.Satisfaction = Math.Clamp(State.Satisfaction + amount, 0f, 100f);

    private string StationName(string id) => State.GetEquipment(id)?.DisplayName ?? id;

    private float RandRange(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

    private void Reject(int playerId, string message) =>
        Raise(new CafeEvent(CafeEventType.ActionRejected, message, PlayerId: playerId));

    private void Raise(CafeEvent e) => EventRaised?.Invoke(e);
}
