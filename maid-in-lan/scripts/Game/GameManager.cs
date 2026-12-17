using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.World;

namespace MaidInLAN.Game;

/// <summary>
/// Root of the Main scene. Owns the café session (the rules + state) and ticks it.
/// Everything else finds it through GameManager.Instance.
///
/// This is the ONE place that decides whether we play with the local simulation or (later)
/// with the server: swap `new LocalCafeSession(...)` for a server-backed ICafeSession.
/// </summary>
public partial class GameManager : Node
{
	public static GameManager Instance { get; private set; }

	/// <summary>Which employee this client controls. With a server, the server assigns it.</summary>
	[Export] public int LocalPlayerId { get; set; } = 1;

	/// <summary>0 = different every time. Set a number to replay the same shift (useful when debugging).</summary>
	[Export] public int RandomSeed { get; set; }

	/// <summary>Save progress at the end of each day. The smoke test turns this off.</summary>
	[Export] public bool AutoSave { get; set; } = true;

	/// <summary>Set by the title screen before Main is loaded: the save to continue, or null for a new game.</summary>
	public static SaveData SaveToLoad { get; set; }

	public static ICafeSession ServerSession { get; set; }

	public ShiftRules Rules { get; } = new();
	public ICafeSession Session { get; private set; }
	public LocalCafeSession LocalSession => Session as LocalCafeSession;

	private CafeWorld _cafe;

	/// <summary>Forwarded session events. Subscribe in _Ready - it exists before the session is created.</summary>
	public event Action<CafeEvent> CafeEventRaised;

	/// <summary>Multiplayer only: the connection to the server is gone. The text says why.</summary>
	public event Action<string> ConnectionLost;

	public override void _EnterTree() => Instance = this;

	public override void _ExitTree()
	{
		if (Instance == this) Instance = null;
		// Leaving the game (e.g. back to the title screen) also leaves the server.
		(Session as ServerCafeSession)?.Leave();
	}

	public override void _Ready()
	{
		var slots = CollectSlots();

		_cafe = GetNode<CafeWorld>("Cafe");
		Session = ServerSession ?? new LocalCafeSession(slots, Rules, RandomSeed == 0 ? null : RandomSeed, SaveToLoad);
		ServerSession = null;
		if (Session is ServerCafeSession server)
		{
			LocalPlayerId = server.MyPlayerId;
			_cafe.GetNode<Player>("Entities/Player").PlayerId = server.MyPlayerId;
			server.ConnectionLost += reason => ConnectionLost?.Invoke(reason);
		}
		SaveToLoad = null;
		RefreshLayout();
		Session.EventRaised += e =>
		{
			// Handy when debugging: every café event appears in Godot's Output panel.
			if (OS.IsDebugBuild()) GD.Print($"[cafe] {e.Type}: {e.Message}");
			if (e.Type == CafeEventType.ShiftEnded) SaveProgress();
			CafeEventRaised?.Invoke(e);
		};
		// Alone we open the café ourselves. On a server the day is already running (the server decides).
		if (LocalSession != null) Session.StartShift();
	}

	public override void _Process(double delta) => Session?.Update(delta);

	public void StartNextShift()
	{
		SaveProgress(); // skill points, staff and buildings may have changed on the summary screens
		RefreshLayout(); // new PCs and furniture change where people can walk
		Session.StartShift();
	}

	/// <summary>
	/// The level decides which places exist; the rules (and the save) decide what is built there.
	/// Children's _Ready runs before ours, so every station and slot has already joined its group.
	/// </summary>
	private List<SlotInfo> CollectSlots()
	{
		var slots = new List<SlotInfo>();
		foreach (var station in GetTree().GetNodesInGroup(ComputerStation.Group).OfType<ComputerStation>()
					 .OrderBy(s => s.StationId.Length).ThenBy(s => s.StationId)) // pc2 before pc10
			slots.Add(new SlotInfo(station.StationId, station.DisplayName, SlotKind.PcStation, station.BuiltAtStart ? 1 : 0));
		foreach (var decor in GetTree().GetNodesInGroup(DecorSlot.Group).OfType<DecorSlot>())
			slots.Add(new SlotInfo(decor.SlotId, decor.DisplayName, SlotKind.Decor, 1, decor.StartItem));
		return slots;
	}

	/// <summary>
	/// The level as data for the server (dev tool, see scripts/Dev/LevelExporter.cs).
	/// The walkable floor is measured with EVERYTHING built (every PC, widest furniture in every lounge spot):
	/// the server never has to update it when someone builds, staff just never walk through future furniture.
	/// </summary>
	public LevelData ExportLevel()
	{
		var slots = CollectSlots();

		var everythingBuilt = new CafeState();
		foreach (var slot in slots)
			everythingBuilt.Slots.Add(new SlotState
			{
				Id = slot.Id, DisplayName = slot.DisplayName, Kind = slot.Kind, Level = 1,
				Decor = slot.Kind == SlotKind.Decor ? DecorItem.VendingMachine : DecorItem.None,
			});
		_cafe.ApplyBuildState(everythingBuilt);
		var layout = _cafe.BuildLayout();
		_cafe.ApplyBuildState(Session.State); // put the level back as it was

		return LevelData.From(slots, layout);
	}

	/// <summary>Makes the level match what is built, then tells the rules where everything is (for the AI).</summary>
	private void RefreshLayout()
	{
		_cafe.ApplyBuildState(Session.State);
		if (LocalSession != null) LocalSession.Layout = _cafe.BuildLayout();
	}

	/// <summary>Saves between days. A day that is still running is never saved (quitting mid-day loses it).</summary>
	public void SaveProgress()
	{
		// Headless runs are automated tests - they must never overwrite a real player's save.
		bool headless = DisplayServer.GetName() == "headless";
		if (AutoSave && !headless && LocalSession != null && Session.State.Phase == ShiftPhase.Ended)
			SaveSystem.Save(LocalSession.CreateSaveData());
	}

	public void GoToTitle()
	{
		SaveProgress();
		GetTree().Paused = false;
		GetTree().ChangeSceneToFile("res://scenes/main/TitleScreen.tscn");
	}

	// Developer shortcuts - only in debug builds (i.e. when run from the editor).
	public override void _UnhandledInput(InputEvent @event)
	{
		if (!OS.IsDebugBuild() || LocalSession == null) return;
		if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;

		var state = Session.State;
		switch (key.Keycode)
		{
			case Key.F1:
				LocalSession.DebugSpawnCustomer();
				break;
			case Key.F2:
				var playing = state.Customers.FirstOrDefault(c => c.Phase == CustomerPhase.Playing);
				if (playing != null) LocalSession.DebugBreak(playing.StationId);
				break;
			case Key.F3:
				LocalSession.DebugBreak(LocalCafeSession.NetworkId);
				break;
			case Key.F4:
				var customer = state.Customers.FirstOrDefault(c => c.Phase == CustomerPhase.Playing);
				if (customer != null) LocalSession.DebugMakeCustomerOrder(customer.Id);
				break;
			case Key.F5:
				LocalSession.DebugEndShift();
				break;
			default:
				return;
		}
		GetViewport().SetInputAsHandled();
	}
}
