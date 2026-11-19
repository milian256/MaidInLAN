using System.Collections.Generic;
using System.Linq;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;
using MaidInLAN.World;

namespace MaidInLAN.UI;

/// <summary>
/// The in-game interface. It only READS the café state every frame and shows it; the only
/// commands it sends are menu actions (next shift, pause, back to title).
/// Nodes are looked up with %UniqueName - see "Access as Unique Name" in the scene tree.
/// </summary>
public partial class Hud : CanvasLayer
{
    private const int MaxRequestRows = 7;
    private const float ToastSeconds = 2.8f;

    private Label _money, _satisfactionLabel, _shift, _network, _pcs, _carry, _toast, _summaryTitle, _summaryStats;
    private ProgressBar _satisfaction;
    private TextureRect _networkIcon, _carryIcon;
    private Control _carryPanel, _toastPanel, _summary, _pause, _requestsPanel;
    private VBoxContainer _requestList;
    private readonly List<RequestRow> _rows = new();
    private float _toastTimeLeft;
    private ShiftPhase _lastPhase = ShiftPhase.NotStarted;

    private record RequestRow(HBoxContainer Root, TextureRect Icon, Label Text, ProgressBar Patience);

    public override void _Ready()
    {
        _money = GetNode<Label>("%Money");
        _satisfaction = GetNode<ProgressBar>("%Satisfaction");
        _satisfactionLabel = GetNode<Label>("%SatisfactionLabel");
        _shift = GetNode<Label>("%Shift");
        _network = GetNode<Label>("%Network");
        _networkIcon = GetNode<TextureRect>("%NetworkIcon");
        _pcs = GetNode<Label>("%Pcs");
        _requestsPanel = GetNode<Control>("%RequestsPanel");
        _requestList = GetNode<VBoxContainer>("%RequestList");
        _carryPanel = GetNode<Control>("%CarryPanel");
        _carryIcon = GetNode<TextureRect>("%CarryIcon");
        _carry = GetNode<Label>("%Carry");
        _toastPanel = GetNode<Control>("%ToastPanel");
        _toast = GetNode<Label>("%Toast");
        _summary = GetNode<Control>("%Summary");
        _summaryTitle = GetNode<Label>("%SummaryTitle");
        _summaryStats = GetNode<Label>("%SummaryStats");
        _pause = GetNode<Control>("%Pause");

        GetNode<TextureRect>("%MoneyIcon").Texture = Icons.Get(IconId.Coin);
        GetNode<TextureRect>("%HeartIcon").Texture = Icons.Get(IconId.Heart);
        GetNode<TextureRect>("%ClockIcon").Texture = Icons.Get(IconId.Clock);
        GetNode<TextureRect>("%PcIcon").Texture = Icons.Get(IconId.Pc);

        GetNode<Button>("%NextShiftButton").Pressed += () => GameManager.Instance.StartNextShift();
        GetNode<Button>("%SummaryTitleButton").Pressed += () => GameManager.Instance.GoToTitle();
        GetNode<Button>("%ResumeButton").Pressed += () => SetPaused(false);
        GetNode<Button>("%PauseTitleButton").Pressed += () => GameManager.Instance.GoToTitle();

        for (int i = 0; i < MaxRequestRows; i++) _rows.Add(CreateRequestRow());

        _summary.Visible = false;
        _pause.Visible = false;
        _toastPanel.Visible = false;

        if (GameManager.Instance != null) GameManager.Instance.CafeEventRaised += OnCafeEvent;
    }

    public override void _ExitTree()
    {
        if (GameManager.Instance != null) GameManager.Instance.CafeEventRaised -= OnCafeEvent;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed("pause")) return;
        if (GameManager.Instance?.Session?.State.Phase != ShiftPhase.Running) return;
        SetPaused(!GetTree().Paused);
        GetViewport().SetInputAsHandled();
    }

    private void SetPaused(bool paused)
    {
        GetTree().Paused = paused;
        _pause.Visible = paused;
        if (paused) GetNode<Button>("%ResumeButton").GrabFocus();
    }

    public override void _Process(double delta)
    {
        var game = GameManager.Instance;
        var state = game?.Session?.State;
        if (state == null) return;

        UpdateTopBar(state);
        UpdateRequests(state);
        UpdateCarry(state, game.LocalPlayerId);
        UpdateToast((float)delta);
        UpdateSummary(state);
    }

    // ------------------------------------------------------------------ sections

    private void UpdateTopBar(CafeState state)
    {
        _money.Text = $"${state.Money}";
        _satisfaction.Value = state.Satisfaction;
        _satisfactionLabel.Text = $"{Mathf.RoundToInt(state.Satisfaction)}%";

        int seconds = Mathf.CeilToInt(state.ShiftTimeLeft);
        _shift.Text = $"Shift {state.ShiftNumber}  {seconds / 60}:{seconds % 60:00}";

        bool down = state.IsNetworkDown;
        _network.Text = down ? "Network DOWN" : "Network OK";
        _network.Modulate = down ? new Color("ff4d5e") : Colors.White;
        _networkIcon.Texture = Icons.Get(down ? IconId.WifiBad : IconId.WifiOk);

        var pcs = state.Equipment.Where(e => e.Kind == EquipmentKind.Computer).ToList();
        _pcs.Text = $"PCs {pcs.Count(p => !p.IsBroken)}/{pcs.Count}";
    }

    private void UpdateRequests(CafeState state)
    {
        var entries = new List<(IconId icon, string text, float? patience)>();

        foreach (var eq in state.Equipment.Where(e => e.IsBroken))
        {
            var c = eq.Kind == EquipmentKind.Computer ? state.GetCustomerAtStation(eq.Id) : null;
            float? p = c != null && c.PatienceMax > 0 ? c.Patience / c.PatienceMax : null;
            entries.Add((eq.Kind == EquipmentKind.Network ? IconId.WifiBad : IconId.Wrench,
                eq.Kind == EquipmentKind.Network ? "Router crashed" : $"{eq.DisplayName} broken", p));
        }

        foreach (var c in state.Customers.OrderBy(c => c.Patience))
        {
            string station = state.GetEquipment(c.StationId)?.DisplayName ?? c.StationId;
            float p = c.PatienceMax > 0 ? c.Patience / c.PatienceMax : 1f;
            if (c.Phase == CustomerPhase.WantsToOrder)
                entries.Add((IconId.Exclaim, $"{station} wants to order", p));
            else if (c.Phase == CustomerPhase.WaitingForOrder && c.WantedItem is MenuItem item)
            {
                var order = state.GetOrderForCustomer(c.Id);
                string status = order?.Status switch
                {
                    OrderStatus.Preparing => "preparing",
                    OrderStatus.Ready => "READY",
                    OrderStatus.Carried => "on the way",
                    _ => "",
                };
                entries.Add((Icons.ForItem(item), $"{station} {Menu.NameOf(item)} - {status}", p));
            }
        }

        _requestsPanel.Visible = entries.Count > 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            row.Root.Visible = i < entries.Count;
            if (i >= entries.Count) continue;
            var (icon, text, patience) = entries[i];
            row.Icon.Texture = Icons.Get(icon);
            row.Text.Text = text;
            row.Patience.Visible = patience.HasValue;
            row.Patience.Value = patience ?? 0;
            row.Patience.Modulate = patience is < 0.25f ? new Color("ff4d5e") : Colors.White;
        }
    }

    private void UpdateCarry(CafeState state, int playerId)
    {
        var order = state.GetPlayer(playerId)?.CarriedOrderId is int id ? state.GetOrder(id) : null;
        _carryPanel.Visible = order != null;
        if (order == null) return;
        _carryIcon.Texture = Icons.Get(Icons.ForItem(order.Item));
        string station = state.GetEquipment(order.StationId)?.DisplayName ?? order.StationId;
        _carry.Text = $"Carrying {Menu.NameOf(order.Item)}  >  {station}";
    }

    private void UpdateToast(float delta)
    {
        if (_toastTimeLeft <= 0) return;
        _toastTimeLeft -= delta;
        _toastPanel.Modulate = new Color(1, 1, 1, Mathf.Clamp(_toastTimeLeft / 0.4f, 0, 1));
        if (_toastTimeLeft <= 0) _toastPanel.Visible = false;
    }

    private void UpdateSummary(CafeState state)
    {
        if (state.Phase == _lastPhase) return;
        _lastPhase = state.Phase;

        bool ended = state.Phase == ShiftPhase.Ended;
        _summary.Visible = ended;
        if (!ended) return;

        var s = state.Stats;
        string grade = state.Satisfaction >= 80 ? "Legendary café!" :
            state.Satisfaction >= 55 ? "Solid shift." :
            state.Satisfaction > 0 ? "Chaotic, but you survived." : "Ouch.";
        _summaryTitle.Text = $"Shift {state.ShiftNumber} over";
        _summaryStats.Text =
            $"{state.ShiftEndReason}\n\n" +
            $"Money earned: ${s.MoneyEarned}\n" +
            $"Orders served: {s.OrdersServed}\n" +
            $"Repairs: {s.Repairs}\n" +
            $"Happy customers: {s.HappyCustomers}\n" +
            $"Angry customers: {s.AngryCustomers}\n" +
            $"Satisfaction: {Mathf.RoundToInt(state.Satisfaction)}%\n\n" +
            $"{grade}   Total cash: ${state.Money}";
        GetNode<Button>("%NextShiftButton").GrabFocus();
    }

    private void OnCafeEvent(CafeEvent e)
    {
        // Arrivals happen constantly - not worth a message.
        if (e.Type is CafeEventType.CustomerArrived) return;
        // With several players, only show rejections meant for us.
        if (e.Type == CafeEventType.ActionRejected && e.PlayerId != GameManager.Instance.LocalPlayerId) return;

        _toast.Text = e.Message;
        _toastPanel.Visible = true;
        _toastPanel.Modulate = Colors.White;
        _toastTimeLeft = ToastSeconds;
    }

    private RequestRow CreateRequestRow()
    {
        var root = new HBoxContainer();
        root.AddThemeConstantOverride("separation", 3);
        var icon = new TextureRect
        {
            CustomMinimumSize = new Vector2(16, 16),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
        };
        var text = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        var bar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(28, 5),
            MaxValue = 1,
            ShowPercentage = false,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        root.AddChild(icon);
        root.AddChild(text);
        root.AddChild(bar);
        _requestList.AddChild(root);
        return new RequestRow(root, icon, text, bar);
    }
}
