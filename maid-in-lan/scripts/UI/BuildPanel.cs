using System;
using System.Linq;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;
using MaidInLAN.World;

namespace MaidInLAN.UI;

/// <summary>
/// Build screen (between days): buy PCs for empty spots, upgrade PCs / counter / router, place
/// furniture and buy kitchen equipment (which adds items to the menu). It sits at the side without dimming the café, so the marked slots stay visible.
/// Like every UI here it only sends commands and rebuilds itself from the state afterwards.
/// </summary>
public partial class BuildPanel : Control
{
    public event Action Closed;

    private VBoxContainer _list;
    private Label _info;

    public override void _Ready()
    {
        _list = GetNode<VBoxContainer>("%BuildList");
        _info = GetNode<Label>("%BuildInfo");
        GetNode<Button>("%BuildBackButton").Pressed += () =>
        {
            Visible = false;
            BuildSlotMarker.BuildMode = false;
            Closed?.Invoke();
        };
        Visible = false;
        if (GameManager.Instance != null) GameManager.Instance.CafeEventRaised += OnCafeEvent;
    }

    public override void _ExitTree()
    {
        if (GameManager.Instance != null) GameManager.Instance.CafeEventRaised -= OnCafeEvent;
    }

    /// <summary>
    /// Redraw when something was bought, hired or fired: with a server the answer to our button
    /// arrives a moment later, and another player may have changed things too.
    /// </summary>
    private void OnCafeEvent(CafeEvent e)
    {
        if (Visible && e.Type is CafeEventType.Built or CafeEventType.StaffHired or CafeEventType.StaffFired) Refresh();
    }

    public void Open()
    {
        Visible = true;
        BuildSlotMarker.BuildMode = true; // show slot names and empty-spot outlines in the café
        Refresh();
        GetNode<Button>("%BuildBackButton").GrabFocus();
    }

    private void Refresh()
    {
        var session = GameManager.Instance.Session;
        var state = session.State;
        foreach (var child in _list.GetChildren()) child.QueueFree();

        int comfort = state.Comfort;
        _info.Text = $"Cash ${state.Money}    Comfort {comfort} (customers +{BuildCatalog.PatienceBonus(comfort) * 100:0}% patience)";

        int builtPcs = state.Slots.Count(s => s.Kind == SlotKind.PcStation && s.Level > 0);
        foreach (var slot in state.Slots.Where(s => s.Kind == SlotKind.PcStation))
        {
            if (slot.Level == 0)
                AddRow(slot.DisplayName, "empty spot", $"Buy PC ${BuildCatalog.NewPcCost(builtPcs)}",
                    state.Money >= BuildCatalog.NewPcCost(builtPcs), () => session.BuyPc(slot.Id, GameManager.Instance.LocalPlayerId));
            else
                AddUpgradeRow(slot, state, session);
        }
        foreach (var slot in state.Slots.Where(s => s.Kind is SlotKind.Counter or SlotKind.Router))
            AddUpgradeRow(slot, state, session);
        foreach (var slot in state.Slots.Where(s => s.Kind == SlotKind.Decor))
            AddDecorRow(slot, state, session);

        _list.AddChild(new Label { Text = "Kitchen (new menu items)", Modulate = new Color(1f, 0.85f, 0.4f) });
        foreach (var entry in BuildCatalog.Kitchen.Values)
            AddKitchenRow(entry, state, session);
    }

    /// <summary>One machine behind the counter: what it makes, and a Buy button once the café level allows it.</summary>
    private void AddKitchenRow(KitchenEntry entry, CafeState state, ICafeSession session)
    {
        string makes = BuildCatalog.KitchenMakes(entry.Item);
        int level = BuildCatalog.KitchenRequiredPrestige(entry.Item);
        if (state.Kitchen.Contains(entry.Item))
            AddRow(entry.Name, makes, "Owned", false, null);
        else if (state.PrestigeLevel.Level < level)
            AddRow(entry.Name, makes, $"Café Lv {level}", false, null);
        else
            AddRow(entry.Name, makes, $"Buy ${entry.Cost}", state.Money >= entry.Cost,
                () => session.BuyKitchen(entry.Item, GameManager.Instance.LocalPlayerId));
    }

    private void AddUpgradeRow(SlotState slot, CafeState state, ICafeSession session)
    {
        string status = $"Lv {slot.Level} {BuildCatalog.DescribeLevel(slot.Kind, slot.Level)}";
        if (slot.Level >= BuildCatalog.MaxLevel)
        {
            AddRow(slot.DisplayName, status, "MAX", false, null);
            return;
        }
        int cost = BuildCatalog.UpgradeCost(slot.Kind, slot.Level);
        AddRow(slot.DisplayName, status, $"Upgrade ${cost}", state.Money >= cost, () => session.UpgradeSlot(slot.Id, GameManager.Instance.LocalPlayerId));
    }

    private void AddDecorRow(SlotState slot, CafeState state, ICafeSession session)
    {
        var row = NewRow(slot.DisplayName, slot.Decor == DecorItem.None ? "empty" : BuildCatalog.Decor[slot.Decor].Name);
        var choice = new OptionButton { CustomMinimumSize = new Vector2(100, 0) };
        foreach (var entry in BuildCatalog.Decor.Values)
            choice.AddItem($"{entry.Name} ${entry.Cost}", (int)entry.Item);
        choice.TooltipText = "Comfort makes customers more patient. Arcade and vending machines also earn money every day.";
        var buy = new Button { Text = "Place" };
        buy.Pressed += () =>
        {
            session.BuyDecor(slot.Id, (DecorItem)choice.GetSelectedId(), GameManager.Instance.LocalPlayerId);
            Refresh();
        };
        row.AddChild(choice);
        row.AddChild(buy);
    }

    private void AddRow(string name, string status, string action, bool enabled, Action onPressed)
    {
        var row = NewRow(name, status);
        var button = new Button { Text = action, Disabled = !enabled };
        if (onPressed != null)
        {
            button.Pressed += () =>
            {
                onPressed();
                Refresh();
            };
        }
        row.AddChild(button);
    }

    private HBoxContainer NewRow(string name, string status)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        row.AddChild(new Label { Text = name, CustomMinimumSize = new Vector2(70, 0) });
        row.AddChild(new Label
        {
            Text = status,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = new Color(1, 1, 1, 0.7f),
            ClipText = true,
            TooltipText = status, // long texts are cut off, hovering shows all of it
            MouseFilter = MouseFilterEnum.Pass,
        });
        _list.AddChild(row);
        return row;
    }
}
