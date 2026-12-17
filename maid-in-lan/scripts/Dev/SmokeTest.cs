using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;
using MaidInLAN.UI;
using MaidInLAN.World;

namespace MaidInLAN.Dev;

/// <summary>
/// Automated play-through of the core loop using the REAL scenes and simulated key presses.
///
/// Run headless (no window):
///   godot --headless --path maid-in-lan res://scenes/dev/SmokeTest.tscn
/// Run with a window and save screenshots to a folder:
///   godot --path maid-in-lan res://scenes/dev/SmokeTest.tscn -- --screenshots=/tmp/shots
///
/// Add "-- --soak" to finish with a full random day run by the hired staff alone (prints the result).
///
/// Exit code 0 = all checks passed.
/// </summary>
public partial class SmokeTest : Node
{
    private GameManager _game;
    private Player _player;
    private Node2D _cafe;
    private string _shotDir;

    /// <summary>A free spot in the lounge where the player can stand without being in anyone's way.</summary>
    private static readonly Vector2 AsidePosition = new(368, 128);
    /// <summary>Start of a free lane along the bottom of the café, used to measure walking speed.</summary>
    private static readonly Vector2 RunLane = new(120, 240);
    private bool _soak;
    private int _failures;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--screenshots=")) _shotDir = arg.Substring("--screenshots=".Length);
            if (arg == "--soak") _soak = true;
        }

        var main = GD.Load<PackedScene>("res://scenes/main/Main.tscn").Instantiate<GameManager>();
        // No random customers/breakdowns - the test creates them itself.
        main.Rules.FirstCustomerDelay = 9999;
        main.Rules.FirstBreakdownDelay = 9999;
        main.RandomSeed = 1;
        main.AutoSave = false; // never overwrite the real save file
        AddChild(main);
        _game = main;
        _cafe = main.GetNode<Node2D>("Cafe");
        _player = _cafe.GetNode<Player>("Entities/Player");

        _ = Run();
    }

    private async Task Run()
    {
        try
        {
            await Frames(5);
            var session = _game.LocalSession;

            // --- audio: autoload, buses, files, event sounds, music
            var audio = AudioManager.Instance;
            Check(audio != null, "AudioManager autoload exists");
            Check(AudioServer.GetBusIndex(AudioManager.MusicBus) > 0 && AudioServer.GetBusIndex(AudioManager.SfxBus) > 0,
                "Music and SFX audio buses exist");
            Check(audio.MissingFiles.Count == 0, $"all audio files load ({string.Join(", ", audio.MissingFiles)})");
            Check(AudioManager.SoundForEvent(CafeEventType.OrderTaken) == Sfx.OrderTaken, "taking an order pops");
            Check(audio.VariantCount(Sfx.OrderTaken) == 3, "the order pop rotates between 3 variants");
            Check(audio.CurrentTrack == MusicTrack.Cafe, "café music plays during the shift");
            Check(_player.GetChildren().OfType<Footsteps>().Any(), "the player has footstep sounds");
            var state = session.State;
            Check(state.Phase == ShiftPhase.Running, "shift is running");
            Check(state.Equipment.Count(e => e.Kind == EquipmentKind.Computer) == 6, "6 PCs registered from the scene");

            // --- populate a few PCs so screenshots look alive
            foreach (var id in new[] { "pc2", "pc4", "pc5", "pc6" }) session.DebugSpawnCustomer(id);

            // --- movement
            Vector2 start = _player.GlobalPosition;
            await Hold("move_right", 0.5f);
            Check(_player.GlobalPosition.X > start.X + 20, $"player moves right ({start} -> {_player.GlobalPosition})");
            await Hold("move_up", 0.4f);

            // --- sprinting & stamina
            var me = state.GetPlayer(1);
            Check(me.Stamina >= me.MaxStamina, "stamina starts full");
            float walked = await MeasureRun(RunLane, sprint: false);
            float sprinted = await MeasureRun(RunLane, sprint: true);
            Check(sprinted > walked * 1.4f, $"sprinting is faster ({walked:0} px vs {sprinted:0} px in 0.5 s)");
            Check(me.Stamina < me.MaxStamina, "sprinting uses stamina");
            _player.GlobalPosition = RunLane + new Vector2(150, 0);
            Input.ActionPress("move_left");
            Input.ActionPress("sprint");
            await Seconds(0.6f);
            await Screenshot("00_sprinting");
            Input.ActionRelease("move_left");
            Input.ActionRelease("sprint");

            // Exhaustion is a pure Core rule, so test it directly with simulated time steps.
            for (int i = 0; i < 100 && !me.IsExhausted; i++) session.UpdateMovement(1, true, true, 0.1);
            Check(me.IsExhausted && me.Stamina <= 0, "sprinting until empty makes the player exhausted");
            session.UpdateMovement(1, true, true, 0.1);
            Check(!me.IsSprinting, "an exhausted player cannot sprint");
            for (int i = 0; i < 30; i++) session.UpdateMovement(1, false, false, 0.1);
            Check(!me.IsExhausted && me.Stamina > 0, $"stamina recovers after resting ({me.Stamina:0})");

            // --- collision with the walls: walk up-left into the corner for a while
            _player.GlobalPosition = start;
            await Hold("move_up", 3f, "move_left");
            var bounds = _cafe.GetNode<CollisionPolygon2D>("RoomBounds/Outline").Polygon;
            Check(Geometry2D.IsPointInPolygon(_player.GlobalPosition, bounds),
                $"player stays inside the room ({_player.GlobalPosition})");

            // --- collision with furniture: walk from the aisle straight into PC 1's chair and make sure
            //     the player never ends up inside a desk/chair footprint.
            var pc1 = _cafe.GetNode<ComputerStation>("Entities/PC1");
            _player.GlobalPosition = pc1.ApproachPosition;
            Input.ActionPress("move_up");
            bool insideFurniture = false;
            for (int i = 0; i < 20; i++)
            {
                await PhysicsFrames(4);
                insideFurniture |= IsInsideAnyFootprint(_player.GlobalPosition);
            }
            Input.ActionRelease("move_up");
            Check(_player.GlobalPosition.Y > pc1.SeatPosition.Y, "the chair blocks the player");
            Check(!insideFurniture, "player never walks into desks/chairs");

            // --- order: customer arrives at PC 1 and wants something
            session.DebugSpawnCustomer("pc1");
            var customer = state.GetCustomerAtStation("pc1");
            Check(customer != null, "customer spawned at PC 1");
            await Seconds(_game.Rules.WalkTime + 0.3f);
            await Screenshot("01_customers_arrived");
            session.DebugMakeCustomerOrder(customer.Id);
            Check(customer.Phase == CustomerPhase.WantsToOrder, "customer wants to order");

            await GoTo(pc1.ApproachPosition);
            Check(_player.CurrentTarget == pc1, "PC 1 is the interaction target next to it");
            Check(pc1.GetPrompt(_player)?.Text == "Take order", "prompt says 'Take order'");
            await Screenshot("02_take_order_prompt");
            await Tap("interact");
            Check(customer.Phase == CustomerPhase.WaitingForOrder, "order was taken");
            var order = state.GetOrderForCustomer(customer.Id);
            Check(order != null && order.Status == OrderStatus.Preparing, "order is being prepared");

            // --- pick up at the counter
            await Seconds(Menu.Items[order.Item].PrepSeconds + 0.3f);
            Check(order.Status == OrderStatus.Ready, "order became ready");
            var counter = _cafe.GetNode<Counter>("Entities/Counter");
            await GoTo(counter.ServicePosition);
            Check(_player.CurrentTarget == counter, "counter is the interaction target");
            await Screenshot("03_counter_ready");
            await Tap("interact");
            Check(state.GetPlayer(1).CarriedOrderId == order.Id, "player carries the order");

            // --- deliver
            int moneyBefore = state.Money;
            await GoTo(pc1.ApproachPosition);
            await Screenshot("04_carrying");
            await Tap("interact");
            Check(state.Money > moneyBefore, $"serving earns money ({moneyBefore} -> {state.Money})");
            Check(state.Stats.OrdersServed == 1, "orders served = 1");
            Check(state.GetPlayer(1).CarriedOrderId == null, "hands are free again");
            Check(me.Xp > 0 || me.Level > 1, $"taking and serving orders gives XP ({me.Xp} XP)");
            Check(state.Goals.Count == GoalRules.GoalsPerDay, "the day has its daily goals");

            // --- PC repair (hold interact)
            session.DebugBreak("pc1");
            Check(state.GetEquipment("pc1").IsBroken, "PC 1 broke");
            await Frames(3);
            Check(pc1.GetPrompt(_player)?.HoldSeconds > 0, "repair is a hold interaction");
            await Screenshot("05_broken_pc");
            await Hold("interact", 0.5f);
            Check(state.GetEquipment("pc1").IsBroken, "releasing early does not repair");
            await Hold("interact", _game.Rules.ComputerRepairSeconds + 0.4f);
            Check(!state.GetEquipment("pc1").IsBroken, "holding interact repairs the PC");

            // --- network outage
            session.DebugBreak(LocalCafeSession.NetworkId);
            Check(state.IsNetworkDown, "network is down");
            var rack = _cafe.GetNode<NetworkRack>("Entities/NetworkRack");
            await GoTo(rack.ServicePosition);
            Check(_player.CurrentTarget == rack, "router is the interaction target");
            await Screenshot("06_network_down");
            await Hold("interact", _game.Rules.NetworkRepairSeconds + 0.4f);
            Check(!state.IsNetworkDown, "rebooting fixes the network");

            // --- XP, levels and skill points
            session.DebugGrantXp(1, 300);
            Check(me.Level > 1 && me.UnspentPoints > 0, $"XP levels the employee up (Lv {me.Level}, {me.UnspentPoints} points)");
            float staminaBefore = me.MaxStamina;
            session.SpendSkillPoint(1, Skill.Stamina);
            Check(me.StaminaPoints == 1 && me.MaxStamina > staminaBefore, "a Stamina point raises max stamina");

            // --- prestige unlocks
            Check(!Menu.AvailableAt(state.PrestigeLevel.Level).Contains(MenuItem.Noodles), "noodles are locked at the start");
            session.DebugAddPrestige(120);
            Check(state.PrestigeLevel.Level == 3 && Menu.AvailableAt(3).Contains(MenuItem.Noodles),
                $"prestige {state.Prestige} reaches level 3 and unlocks noodles");

            // --- maid-café speciality: hand step at the counter, then "Moe moe kyun!"
            var regular = state.GetCustomerAtStation("pc1");
            regular.Phase = CustomerPhase.WantsToOrder;
            regular.WantedItem = MenuItem.Omurice;
            regular.Patience = regular.PatienceMax = 60f; // they had none left after being served
            await GoTo(pc1.ApproachPosition);
            await Tap("interact");
            var omurice = state.GetOrderForCustomer(regular.Id);
            Check(omurice?.Item == MenuItem.Omurice, "took an omurice order");
            await Seconds(Menu.Items[MenuItem.Omurice].PrepSeconds + 0.3f);
            Check(omurice.Status == OrderStatus.NeedsHand, "after the stove the omurice waits for its ketchup heart");
            await GoTo(counter.ServicePosition);
            var handPrompt = counter.GetPrompt(_player);
            Check(handPrompt?.Text.StartsWith("Draw ketchup heart") == true && handPrompt?.HoldSeconds > 0,
                $"the counter asks to hold for the ketchup heart ({handPrompt?.Text})");
            await Screenshot("04b_ketchup_heart");
            await Hold("interact", handPrompt.Value.HoldSeconds + 0.3f);
            Check(omurice.Status == OrderStatus.Ready, "holding at the counter finishes the omurice");
            await Tap("interact");
            await GoTo(pc1.ApproachPosition);
            await Tap("interact");
            Check(pc1.GetPrompt(_player)?.Text == "Moe moe kyun!", "after serving a speciality the PC offers 'Moe moe kyun!'");
            await Screenshot("04c_moe_prompt");
            int beforeMoe = state.Money;
            await Tap("interact");
            Check(state.Money == beforeMoe + _game.Rules.MoeTip, $"moe moe kyun gives a tip ({beforeMoe} -> {state.Money})");
            await Screenshot("04d_moe_bonus");

            // --- end of day: goals decided, report, summary
            session.DebugEndShift();
            await Frames(3);
            Check(state.LastDay != null && state.Goals.All(g => g.Status != GoalStatus.Active),
                "end of day decides every goal and writes a day report");
            Check(_game.GetNode<Control>("Hud/Summary").Visible, "day summary is shown");
            Check(_game.GetNode<GridContainer>("Hud/Summary/Center/Panel/VBox/SkillGrid").GetChildCount() == 4,
                "summary offers the four skills");
            await Screenshot("07_summary");

            // --- save & load (in memory: the real save file is not touched)
            var json = SaveSerializer.ToJson(session.CreateSaveData());
            var loaded = new LocalCafeSession(new[] { new SlotInfo("pc1", "PC 1", SlotKind.PcStation) }, null, 1, SaveSerializer.FromJson(json));
            var loadedMe = loaded.State.GetPlayer(1);
            Check(loaded.State.Day == state.Day && loaded.State.Money == state.Money &&
                  loaded.State.Prestige == state.Prestige && loadedMe.Level == me.Level && loadedMe.StaminaPoints == 1,
                "save/load round trip keeps day, money, prestige, level and skills");
            loaded.StartShift();
            Check(loaded.State.Day == state.Day + 1, "continuing a save starts the next day");

            // Saves from the 16 px version store slower staff speeds; loading must convert them.
            var oldSave = new SaveData { Version = 3, Day = 2 };
            oldSave.Staff.Add(new StaffState { Id = 100, Name = "Old", Speed = 80, Skill = 1 });
            oldSave.Players.Add(new PlayerState { Id = 100, Name = "Old" });
            var migrated = new LocalCafeSession(new[] { new SlotInfo("pc1", "PC 1", SlotKind.PcStation) }, null, 1, oldSave);
            Check(migrated.State.GetStaff(100).Speed > 130, "old saves get their staff speeds converted to the 32 px world");

            // --- pathfinding on the real level
            var layout = session.Layout;
            Check(layout?.Grid != null, $"the level produced a walking grid ({layout?.Grid?.Width}x{layout?.Grid?.Height})");
            var deskCell = layout.Grid.CellOf(new Point2(pc1.GlobalPosition.X, pc1.GlobalPosition.Y - 12));
            Check(!layout.Grid.IsWalkable(deskCell.X, deskCell.Y), "desk cells are blocked on the grid");
            var path = Pathfinder.FindPath(layout.Grid, layout.Door, layout.ServicePoints["pc4"]);
            Check(path != null && PathIsClear(layout.Grid, layout.Door, path),
                $"a clear path leads from the door to PC 4 ({path?.Count ?? 0} waypoints)");

            // --- hiring between days
            int serverCandidate = state.Candidates.First(c => c.Role == StaffRole.Server).Id;
            int techCandidate = state.Candidates.First(c => c.Role == StaffRole.Technician).Id;
            session.HireStaff(serverCandidate, 1);
            session.HireStaff(techCandidate, 1);
            Check(state.Staff.Count == 2 && state.Staff.All(st => state.GetPlayer(st.Id) != null),
                "hired a server and a technician (each is also an actor)");
            var staffPanel = _game.GetNode<StaffPanel>("Hud/StaffPanel");
            staffPanel.Open();
            await Frames(3);
            await Screenshot("08_staff_panel");
            staffPanel.Visible = false;

            _game.StartNextShift();
            await Frames(3);
            Check(state.Phase == ShiftPhase.Running && state.Day == 2, "the next day starts");

            // --- AI employees at work while the player stays in the lounge
            _player.GlobalPosition = AsidePosition;
            session.DebugSpawnCustomer("pc4");
            var guest = state.GetCustomerAtStation("pc4");
            await Seconds(_game.Rules.WalkTime + 0.3f);
            session.DebugMakeCustomerOrder(guest.Id);
            int servedBefore = state.Stats.OrdersServed;
            await Seconds(2.5f);
            await Screenshot("09_staff_at_work");
            await WaitUntil(() => state.Stats.OrdersServed > servedBefore, 20f);
            Check(state.Stats.OrdersServed > servedBefore, "the hired server took, fetched and served an order alone");

            session.DebugBreak("pc4");
            await WaitUntil(() => !state.GetEquipment("pc4").IsBroken, 15f);
            Check(!state.GetEquipment("pc4").IsBroken, "the hired technician repaired the PC alone");

            int expectedWages = state.Staff.Sum(st => st.DailyWage);
            session.DebugEndShift();
            Check(expectedWages > 0 && state.LastDay.WagesPaid == expectedWages, $"wages are paid at closing time (${expectedWages})");

            await TestBuilding(session, state);

            if (_soak) await SoakDayWithStaffOnly();
        }
        catch (Exception e)
        {
            _failures++;
            GD.PrintErr($"SMOKE TEST CRASHED: {e}");
        }

        GD.Print(_failures == 0 ? "SMOKE TEST PASSED" : $"SMOKE TEST FAILED ({_failures} failures)");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // ------------------------------------------------------------------ helpers

    private void Check(bool ok, string what)
    {
        if (ok) GD.Print($"  ok   {what}");
        else
        {
            _failures++;
            GD.PrintErr($"  FAIL {what}");
        }
    }

    /// <summary>Runs right for 0.5 s from <paramref name="from"/> and returns the distance covered.</summary>
    private async Task<float> MeasureRun(Vector2 from, bool sprint)
    {
        _player.GlobalPosition = from;
        await PhysicsFrames(2);
        await Hold("move_right", 0.5f, sprint ? "sprint" : null);
        return _player.GlobalPosition.X - from.X;
    }

    /// <summary>Milestone 4: buying PCs, upgrades, furniture, saving it, and using a new PC the next day.</summary>
    private async Task TestBuilding(LocalCafeSession session, CafeState state)
    {
        await Frames(3); // let the HUD notice that the day ended (a player can't be faster than that)
        state.Money = 2000; // test money
        int pcsBefore = state.Equipment.Count(e => e.Kind == EquipmentKind.Computer);
        // Stand right where the new PC's desk will be (a friend online can build there while we stand on it).
        var pc7Spot = _cafe.GetNode<ComputerStation>("Entities/PC7").GlobalPosition + new Vector2(0, -12);
        _player.GlobalPosition = pc7Spot;
        session.BuyPc("pc7", 1);
        Check(state.GetSlot("pc7").Level == 1 && state.Equipment.Count(e => e.Kind == EquipmentKind.Computer) == pcsBefore + 1,
            "buying a PC adds a working station");
        await PhysicsFrames(4);
        Check(IsInsideAnyFootprint(pc7Spot) && !IsInsideAnyFootprint(_player.GlobalPosition) &&
              _player.GlobalPosition.DistanceTo(pc7Spot) < 64,
            $"a PC built where the player stands pushes them out next to it ({pc7Spot} -> {_player.GlobalPosition})");
        session.UpgradeSlot("pc1", 1);
        Check(state.GetSlot("pc1").Level == 2, "PC 1 upgraded to level 2");
        session.UpgradeSlot(BuildCatalog.CounterSlotId, 1);
        Check(BuildCatalog.CounterPrepFactor(state.GetSlot(BuildCatalog.CounterSlotId).Level) < 1f,
            "an upgraded counter prepares faster");
        int comfortBefore = state.Comfort;
        session.BuyDecor("lounge2", DecorItem.ArcadeCabinet, 1);
        Check(state.Comfort > comfortBefore, $"furniture raises comfort ({comfortBefore} -> {state.Comfort})");
        state.Money = 0;
        session.BuyPc("pc8", 1);
        Check(state.GetSlot("pc8").Level == 0, "building without enough money is refused");
        state.Money = 2000;
        session.BuyKitchen(KitchenItem.TeaKettle, 1);
        Check(state.Kitchen.Contains(KitchenItem.TeaKettle) && Menu.Orderable(state, 15).Contains(MenuItem.GreenTea),
            "buying a tea kettle puts green tea on the menu");

        // Build screen with slot markers in the café
        _game.GetNode<Button>("Hud/Summary/Center/Panel/VBox/Buttons/BuildButton").EmitSignal(Button.SignalName.Pressed);
        await Frames(3);
        Check(_game.GetNode<Control>("Hud/BuildPanel").Visible && BuildSlotMarker.BuildMode &&
              !_game.GetNode<Control>("Hud/Summary").Visible, "the Build screen opens in build mode (summary hidden)");
        await Screenshot("10_build_mode");
        var buildScroll = _game.GetNode<ScrollContainer>("Hud/BuildPanel/VBox/Scroll");
        buildScroll.ScrollVertical = (int)buildScroll.GetVScrollBar().MaxValue; // the kitchen is at the end of the list
        await Screenshot("10b_build_kitchen");
        _game.GetNode<Button>("Hud/BuildPanel/VBox/BuildBackButton").EmitSignal(Button.SignalName.Pressed);
        await Frames(2);
        Check(!BuildSlotMarker.BuildMode && _game.GetNode<Control>("Hud/Summary").Visible, "closing it returns to the summary");

        // Buildings survive saving and loading
        var slotInfos = state.Slots.Select(sl => new SlotInfo(sl.Id, sl.DisplayName, sl.Kind, 0)).ToList();
        var loaded = new LocalCafeSession(slotInfos, null, 1, SaveSerializer.FromJson(SaveSerializer.ToJson(session.CreateSaveData())));
        Check(loaded.State.GetSlot("pc7").Level == 1 && loaded.State.GetEquipment("pc7") != null &&
              loaded.State.GetSlot("lounge2").Decor == DecorItem.ArcadeCabinet &&
              loaded.State.Kitchen.Contains(KitchenItem.TeaKettle),
            "saving keeps bought PCs, furniture and kitchen equipment");

        // Next morning: the new PC is solid, on the walking grid, and gets customers served by staff
        _game.StartNextShift();
        await Frames(3);
        var pc7 = _cafe.GetNode<ComputerStation>("Entities/PC7");
        var deskCell = session.Layout.Grid.CellOf(new Point2(pc7.GlobalPosition.X, pc7.GlobalPosition.Y - 12));
        Check(pc7.CollisionLayer == 1 && !session.Layout.Grid.IsWalkable(deskCell.X, deskCell.Y),
            "the new PC is solid and blocks the walking grid");
        _player.GlobalPosition = AsidePosition;
        session.DebugSpawnCustomer("pc7");
        var guest = state.GetCustomerAtStation("pc7");
        await Seconds(_game.Rules.WalkTime + 0.3f);
        session.DebugMakeCustomerOrder(guest.Id);
        int served = state.Stats.OrdersServed;
        await WaitUntil(() => state.Stats.OrdersServed > served, 20f);
        Check(state.Stats.OrdersServed > served, "the staff serve a customer at the new PC");
        await Screenshot("11_new_pc_in_use");
        session.DebugEndShift();
        await Frames(2);
    }

    /// <summary>A normal random day, but the player stands in the lounge: can the staff cope?</summary>
    private async Task SoakDayWithStaffOnly()
    {
        var session = _game.LocalSession;
        var rules = _game.Rules;
        rules.FirstCustomerDelay = 2f;
        rules.FirstBreakdownDelay = 20f;
        _game.StartNextShift();
        _player.GlobalPosition = AsidePosition;
        await WaitUntil(() => session.State.Phase == ShiftPhase.Ended, rules.ShiftDuration + 10f);
        var s = session.State.Stats;
        GD.Print($"  soak day {session.State.Day} (staff only): served {s.OrdersServed}, repairs {s.Repairs}, " +
                 $"happy {s.HappyCustomers}, angry {s.AngryCustomers}, satisfaction {session.State.Satisfaction:0}%, " +
                 $"earned ${s.MoneyEarned}, wages ${session.State.LastDay?.WagesPaid}");
        Check(s.OrdersServed > 0 && s.Repairs > 0, "during a whole random day the staff served orders and fixed crashes");
    }

    private static bool PathIsClear(NavGrid grid, Point2 from, List<Point2> path)
    {
        var previous = from;
        foreach (var point in path)
        {
            if (!grid.HasLineOfSight(previous, point)) return false;
            previous = point;
        }
        return true;
    }

    private async Task WaitUntil(Func<bool> condition, float timeoutSeconds)
    {
        for (float t = 0; t < timeoutSeconds && !condition(); t += 0.1f) await Seconds(0.1f);
    }

    private bool IsInsideAnyFootprint(Vector2 point)
    {
        foreach (var station in GetTree().GetNodesInGroup(ComputerStation.Group).OfType<ComputerStation>())
        {
            var shape = station.GetNode<CollisionPolygon2D>("Footprint");
            var local = shape.GlobalTransform.AffineInverse() * point;
            if (Geometry2D.IsPointInPolygon(local, shape.Polygon)) return true;
        }
        return false;
    }

    private async Task GoTo(Vector2 position)
    {
        _player.GlobalPosition = position;
        await PhysicsFrames(3); // let the interaction sensor see its new surroundings
    }

    private async Task Tap(string action)
    {
        Input.ActionPress(action);
        await PhysicsFrames(2);
        Input.ActionRelease(action);
        await PhysicsFrames(2);
    }

    private async Task Hold(string action, float seconds, string secondAction = null)
    {
        Input.ActionPress(action);
        if (secondAction != null) Input.ActionPress(secondAction);
        await Seconds(seconds);
        Input.ActionRelease(action);
        if (secondAction != null) Input.ActionRelease(secondAction);
        await PhysicsFrames(2);
    }

    private async Task Seconds(float s) => await ToSignal(GetTree().CreateTimer(s, processAlways: true, processInPhysics: true), SceneTreeTimer.SignalName.Timeout);

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task PhysicsFrames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task Screenshot(string name)
    {
        if (string.IsNullOrEmpty(_shotDir) || DisplayServer.GetName() == "headless") return;
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        DirAccess.MakeDirRecursiveAbsolute(_shotDir);
        GetViewport().GetTexture().GetImage().SavePng($"{_shotDir}/{name}.png");
    }
}
