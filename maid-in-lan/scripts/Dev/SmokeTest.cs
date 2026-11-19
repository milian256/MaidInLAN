using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;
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
/// Exit code 0 = all checks passed.
/// </summary>
public partial class SmokeTest : Node
{
    private GameManager _game;
    private Player _player;
    private Node2D _cafe;
    private string _shotDir;
    private int _failures;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--screenshots=")) _shotDir = arg.Substring("--screenshots=".Length);

        var main = GD.Load<PackedScene>("res://scenes/main/Main.tscn").Instantiate<GameManager>();
        // No random customers/breakdowns - the test creates them itself.
        main.Rules.FirstCustomerDelay = 9999;
        main.Rules.FirstBreakdownDelay = 9999;
        main.RandomSeed = 1;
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
            float walked = await MeasureRun(start, sprint: false);
            float sprinted = await MeasureRun(start, sprint: true);
            Check(sprinted > walked * 1.4f, $"sprinting is faster ({walked:0} px vs {sprinted:0} px in 0.5 s)");
            Check(me.Stamina < me.MaxStamina, "sprinting uses stamina");
            _player.GlobalPosition = start;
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

            // --- end of shift summary
            session.DebugEndShift();
            await Frames(3);
            Check(_game.GetNode<Control>("Hud/Summary").Visible, "shift summary is shown");
            await Screenshot("07_summary");
            _game.StartNextShift();
            await Frames(3);
            Check(state.Phase == ShiftPhase.Running && state.ShiftNumber == 2, "next shift starts");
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
