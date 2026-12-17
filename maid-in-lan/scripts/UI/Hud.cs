using System.Collections.Generic;
using System.Linq;
using Godot;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;
using MaidInLAN.World;

namespace MaidInLAN.UI;

/// <summary>
/// The in-game interface. It READS the café state every frame and shows it; the only commands it
/// sends are menu actions (next day, spend skill point, pause, back to title).
/// Nodes are looked up with %UniqueName - see "Access as Unique Name" in the scene tree.
/// </summary>
public partial class Hud : CanvasLayer
{
    private const int MaxRequestRows = 6;
    private const float ToastSeconds = 3f;

    // Top bar
    private Label _roomCode, _readyStatus;
    private Button _nextShiftButton;
    private Label _money, _prestige, _satisfactionLabel, _clock, _network, _pcs;
    private ProgressBar _prestigeBar, _satisfaction;
    private TextureRect _networkIcon;
    // Right column
    private Control _requestsPanel, _goalsPanel;
    private VBoxContainer _requestList, _goalList;
    private Label _level, _points;
    private ProgressBar _xpBar;
    // Bottom
    private Control _carryPanel, _toastPanel;
    private TextureRect _carryIcon;
    private Label _carry, _toast;
    // Overlays
    private Control _summary, _pause;
    private Label _summaryTitle, _summaryReason, _summaryGoals, _summaryPrestige, _skillsTitle;
    private GridContainer _summaryStats;
    private readonly Dictionary<Skill, Button> _skillButtons = new();
    private StaffPanel _staffPanel;
    private BuildPanel _buildPanel;
    private Control _rightColumn;

    private readonly List<IconRow> _requestRows = new();
    private readonly List<IconRow> _goalRows = new();
    private float _toastTimeLeft;
    private ShiftPhase? _lastPhase; // null = nothing shown yet, so the first frame always decides

    /// <summary>One line of a list: icon, text and an optional small bar.</summary>
    private record IconRow(HBoxContainer Root, TextureRect Icon, Label Text, ProgressBar Bar);

    public override void _Ready()
    {
        _money = GetNode<Label>("%Money");
        _prestige = GetNode<Label>("%Prestige");
        _prestigeBar = GetNode<ProgressBar>("%PrestigeBar");
        _satisfaction = GetNode<ProgressBar>("%Satisfaction");
        _satisfactionLabel = GetNode<Label>("%SatisfactionLabel");
        _clock = GetNode<Label>("%Clock");
        _network = GetNode<Label>("%Network");
        _networkIcon = GetNode<TextureRect>("%NetworkIcon");
        _roomCode = GetNode<Label>("%RoomCode");
        _nextShiftButton = GetNode<Button>("%NextShiftButton");
        // Online only: "2/3 ready" under the buttons of the end-of-day screen (see UpdateReadyStatus)
        _readyStatus = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
        _nextShiftButton.GetParent().GetParent().AddChild(_readyStatus);
        _pcs = GetNode<Label>("%Pcs");
        _requestsPanel = GetNode<Control>("%RequestsPanel");
        _requestList = GetNode<VBoxContainer>("%RequestList");
        _goalsPanel = GetNode<Control>("%GoalsPanel");
        _goalList = GetNode<VBoxContainer>("%GoalList");
        _level = GetNode<Label>("%Level");
        _points = GetNode<Label>("%Points");
        _xpBar = GetNode<ProgressBar>("%XpBar");
        _carryPanel = GetNode<Control>("%CarryPanel");
        _carryIcon = GetNode<TextureRect>("%CarryIcon");
        _carry = GetNode<Label>("%Carry");
        _toastPanel = GetNode<Control>("%ToastPanel");
        _toast = GetNode<Label>("%Toast");
        _summary = GetNode<Control>("%Summary");
        _summaryTitle = GetNode<Label>("%SummaryTitle");
        _summaryReason = GetNode<Label>("%SummaryReason");
        _summaryStats = GetNode<GridContainer>("%SummaryStats");
        _summaryGoals = GetNode<Label>("%SummaryGoals");
        _summaryPrestige = GetNode<Label>("%SummaryPrestige");
        _skillsTitle = GetNode<Label>("%SkillsTitle");
        _pause = GetNode<Control>("%Pause");
        VolumeSliders.AddTo(GetNode<Container>("Pause/Center/Panel/VBox"), before: GetNode("%ResumeButton"));

        GetNode<TextureRect>("%MoneyIcon").Texture = Icons.Get(IconId.Coin);
        GetNode<TextureRect>("%PrestigeIcon").Texture = Icons.Get(IconId.Star);
        GetNode<TextureRect>("%HeartIcon").Texture = Icons.Get(IconId.Heart);
        GetNode<TextureRect>("%ClockIcon").Texture = Icons.Get(IconId.Clock);
        GetNode<TextureRect>("%PcIcon").Texture = Icons.Get(IconId.Pc);
        GetNode<TextureRect>("%PersonIcon").Texture = Icons.Get(IconId.Person);

        GetNode<Button>("%NextShiftButton").Pressed += () => GameManager.Instance.StartNextShift();
        GetNode<Button>("%SummaryTitleButton").Pressed += () => GameManager.Instance.GoToTitle();
        GetNode<Button>("%ResumeButton").Pressed += () => SetPaused(false);
        GetNode<Button>("%PauseTitleButton").Pressed += () => GameManager.Instance.GoToTitle();

        // The staff screen temporarily replaces the summary.
        _staffPanel = GetNode<StaffPanel>("%StaffPanel");
        GetNode<Button>("%StaffButton").Pressed += () =>
        {
            _summary.Visible = false;
            _staffPanel.Open();
        };
        _staffPanel.Closed += () => ReturnToSummary("%StaffButton");

        // The build screen sits on the right (over the request/goal column) so the café stays visible.
        _buildPanel = GetNode<BuildPanel>("%BuildPanel");
        _rightColumn = GetNode<Control>("RightColumn");
        GetNode<Button>("%BuildButton").Pressed += () =>
        {
            _summary.Visible = false;
            _rightColumn.Visible = false;
            _buildPanel.Open();
        };
        _buildPanel.Closed += () =>
        {
            _rightColumn.Visible = true;
            ReturnToSummary("%BuildButton");
        };
        CreateSkillButtons();

        for (int i = 0; i < MaxRequestRows; i++) _requestRows.Add(CreateRow(_requestList, withBar: true));
        for (int i = 0; i < GoalRules.GoalsPerDay; i++) _goalRows.Add(CreateRow(_goalList, withBar: false));

        _summary.Visible = false;
        _pause.Visible = false;
        _toastPanel.Visible = false;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.CafeEventRaised += OnCafeEvent;
            GameManager.Instance.ConnectionLost += OnConnectionLost;
        }
    }

    public override void _ExitTree()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.CafeEventRaised -= OnCafeEvent;
            GameManager.Instance.ConnectionLost -= OnConnectionLost;
        }
        // Leaving the game from the pause menu must not keep the music muffled on the title screen.
        AudioManager.Instance?.SetMusicMuffled(false);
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
        AudioManager.Instance?.SetMusicMuffled(paused);
        if (paused) GetNode<Button>("%ResumeButton").GrabFocus();
    }

    public override void _Process(double delta)
    {
        var game = GameManager.Instance;
        var state = game?.Session?.State;
        if (state == null) return;
        var me = state.GetPlayer(game.LocalPlayerId);

        UpdateTopBar(state, game.Rules);
        UpdateRequests(state);
        UpdateGoals(state);
        UpdateEmployee(me);
        UpdateCarry(state, me);
        UpdateToast((float)delta);
        AnnounceOnlineSave();
        if (state.Phase != _lastPhase)
        {
            _lastPhase = state.Phase;
            _summary.Visible = state.Phase == ShiftPhase.Ended || IsLobby(state);
            if (_summary.Visible)
            {
                RefreshSummary(state, me);
                GetNode<Button>("%NextShiftButton").GrabFocus();
            }
        }
        // With a server, a spent skill point only shows up in a later snapshot, so keep the buttons current.
        if (_summary.Visible) RefreshSkills(me);
        UpdateReadyStatus(state, me);
    }

    /// <summary>
    /// Online, before day 1: the café waits until everybody is in. The end-of-day screen is reused as the
    /// lobby (code to share, ready button); single player starts the first day right away.
    /// </summary>
    private static bool IsLobby(CafeState state) =>
        state.Phase == ShiftPhase.NotStarted && GameManager.Instance?.Session is ServerCafeSession;

    /// <summary>Online: the next day starts when everybody has pressed "Next day". Show who is still missing.</summary>
    private void UpdateReadyStatus(CafeState state, PlayerState me)
    {
        _readyStatus.Visible = _summary.Visible && GameManager.Instance?.Session is ServerCafeSession;
        if (!_readyStatus.Visible) return;

        var humans = state.Players.Where(p => p.Id < StaffRules.FirstStaffActorId && !p.IsAway).ToList(); // not staff, not away
        int ready = humans.Count(p => p.IsReady);
        bool iAmReady = me?.IsReady == true;
        _readyStatus.Text = iAmReady
            ? $"Waiting for the others… ({ready}/{humans.Count} ready)"
            : $"{ready}/{humans.Count} ready";
        _nextShiftButton.Disabled = iAmReady;
    }

    /// <summary>Multiplayer: the server is gone. Nothing can continue, so offer the way back to the title screen.</summary>
    private void OnConnectionLost(string reason)
    {
        SetPaused(false);
        var dialog = new AcceptDialog
        {
            Title = "Connection lost",
            DialogText = $"The connection to the server was lost.\n{reason}",
            OkButtonText = "Back to title",
            ProcessMode = ProcessModeEnum.Always,
        };
        dialog.Confirmed += () => GameManager.Instance?.GoToTitle();
        dialog.Canceled += () => GameManager.Instance?.GoToTitle(); // closing the window counts too
        AddChild(dialog);
        dialog.PopupCentered();
    }

    // ------------------------------------------------------------------ top bar & right column

    private void UpdateTopBar(CafeState state, ShiftRules rules)
    {
        _money.Text = $"${state.Money}";
        _money.Modulate = state.Money < 0 ? new Color("ff4d5e") : Colors.White; // in debt
        _prestige.Text = $"Lv {state.PrestigeLevel.Level}";
        _prestigeBar.Value = PrestigeRules.Progress01(state.Prestige);
        _prestigeBar.TooltipText = state.PrestigeLevel.Name;
        _satisfaction.Value = state.Satisfaction;
        bool beforeDayOne = state.Phase == ShiftPhase.NotStarted; // online lobby: there is no day (or mood) yet
        _satisfactionLabel.Text = beforeDayOne ? "-" : $"{Mathf.RoundToInt(state.Satisfaction)}%";
        _clock.Text = beforeDayOne ? "Lobby" : GameClock.Format(state, rules);

        // Online: show the café's code so friends can join
        if (GameManager.Instance?.Session is ServerCafeSession online)
        {
            _roomCode.Visible = true;
            _roomCode.Text = $"Code: {online.RoomCode}";
        }

        bool down = state.IsNetworkDown;
        _network.Text = down ? "DOWN" : "OK";
        _network.Modulate = down ? new Color("ff4d5e") : Colors.White;
        _networkIcon.Texture = Icons.Get(down ? IconId.WifiBad : IconId.WifiOk);

        var pcs = state.Equipment.Where(e => e.Kind == EquipmentKind.Computer).ToList();
        _pcs.Text = $"{pcs.Count(p => !p.IsBroken)}/{pcs.Count}";
    }

    private void UpdateRequests(CafeState state)
    {
        var entries = new List<(IconId icon, string text, float? bar)>();

        foreach (var eq in state.Equipment.Where(e => e.IsBroken))
        {
            var c = eq.Kind == EquipmentKind.Computer ? state.GetCustomerAtStation(eq.Id) : null;
            float? p = c != null && c.PatienceMax > 0 ? c.Patience / c.PatienceMax : null;
            entries.Add((eq.Kind == EquipmentKind.Network ? IconId.WifiBad : IconId.Wrench,
                eq.Kind == EquipmentKind.Network ? "Router down" : $"{eq.DisplayName} broken", p));
        }

        foreach (var c in state.Customers.OrderBy(c => c.Patience))
        {
            string station = state.GetEquipment(c.StationId)?.DisplayName ?? c.StationId;
            if (c.IsPro) station += " PRO";
            float p = c.PatienceMax > 0 ? c.Patience / c.PatienceMax : 1f;
            if (c.Phase == CustomerPhase.WantsToOrder)
                entries.Add((IconId.Exclaim, $"{station} order!", p));
            else if (c.Phase == CustomerPhase.WaitingForOrder && c.WantedItem is MenuItem item)
            {
                string status = state.GetOrderForCustomer(c.Id)?.Status switch
                {
                    OrderStatus.Preparing => "...",
                    OrderStatus.Ready => "ready",
                    OrderStatus.NeedsHand => "by hand!",
                    OrderStatus.Carried => "carried",
                    _ => "",
                };
                entries.Add((Icons.ForItem(item), $"{station} {status}", p));
            }
        }

        _requestsPanel.Visible = entries.Count > 0;
        for (int i = 0; i < _requestRows.Count; i++)
        {
            var row = _requestRows[i];
            row.Root.Visible = i < entries.Count;
            if (i >= entries.Count) continue;
            var (icon, text, bar) = entries[i];
            row.Icon.Texture = Icons.Get(icon);
            row.Text.Text = text;
            row.Bar.Visible = bar.HasValue;
            row.Bar.Value = bar ?? 0;
            row.Bar.Modulate = bar is < 0.25f ? new Color("ff4d5e") : Colors.White;
        }
    }

    private void UpdateGoals(CafeState state)
    {
        _goalsPanel.Visible = state.Goals.Count > 0;
        for (int i = 0; i < _goalRows.Count; i++)
        {
            var row = _goalRows[i];
            row.Root.Visible = i < state.Goals.Count;
            if (i >= state.Goals.Count) continue;
            var goal = state.Goals[i];
            row.Icon.Texture = Icons.Get(goal.Status switch
            {
                GoalStatus.Completed => IconId.Check,
                GoalStatus.Failed => IconId.Angry,
                _ => IconId.Hourglass,
            });
            bool showCount = goal.Status == GoalStatus.Active && goal.Target > 0 &&
                             goal.Type != GoalType.FinishWithSatisfaction;
            row.Text.Text = showCount ? $"{goal.Description} {goal.Progress}/{goal.Target}" : goal.Description;
            row.Root.Modulate = goal.Status == GoalStatus.Active ? Colors.White : new Color(1, 1, 1, 0.55f);
        }
    }

    private void UpdateEmployee(PlayerState me)
    {
        if (me == null) return;
        _level.Text = $"Lv {me.Level}";
        _points.Text = me.UnspentPoints > 0 ? $"+{me.UnspentPoints} pt" : "";
        _xpBar.Value = (float)me.Xp / ProgressionRules.XpToNextLevel(me.Level);
    }

    private void UpdateCarry(CafeState state, PlayerState me)
    {
        var order = me?.CarriedOrderId is int id ? state.GetOrder(id) : null;
        _carryPanel.Visible = order != null;
        if (order == null) return;
        _carryIcon.Texture = Icons.Get(Icons.ForItem(order.Item));
        string station = state.GetEquipment(order.StationId)?.DisplayName ?? order.StationId;
        _carry.Text = $"{Menu.NameOf(order.Item)} > {station}";
    }

    private void UpdateToast(float delta)
    {
        if (_toastTimeLeft <= 0) return;
        _toastTimeLeft -= delta;
        _toastPanel.Modulate = new Color(1, 1, 1, Mathf.Clamp(_toastTimeLeft / 0.4f, 0, 1));
        if (_toastTimeLeft <= 0) _toastPanel.Visible = false;
    }

    private int _announcedSavedDay;

    /// <summary>We host an online café and the server just sent its save: tell the host where it went.</summary>
    private void AnnounceOnlineSave()
    {
        if (GameManager.Instance?.Session is not ServerCafeSession { SavedDay: > 0 } online) return;
        if (online.SavedDay == _announcedSavedDay) return;
        _announcedSavedDay = online.SavedDay;
        ShowToast("Café saved on your PC. Open it again with \"Host saved online café\".");
    }

    private void ShowToast(string text)
    {
        _toast.Text = text;
        _toastPanel.Visible = true;
        _toastPanel.Modulate = Colors.White;
        _toastTimeLeft = ToastSeconds;
    }

    private void OnCafeEvent(CafeEvent e)
    {
        // Arrivals happen constantly - only pro gamers are worth a message.
        if (e.Type == CafeEventType.CustomerArrived && !e.Message.Contains("pro")) return;
        // With several players, only show rejections and level-ups meant for us.
        if (e.Type is CafeEventType.ActionRejected or CafeEventType.LevelUp &&
            e.PlayerId != GameManager.Instance.LocalPlayerId) return;

        ShowToast(e.Message);
    }

    // ------------------------------------------------------------------ end-of-day summary

    private void RefreshSummary(CafeState state, PlayerState me)
    {
        // The lobby uses the same screen without the day's results, skills, staff (no applicants yet)
        // and building (a new café has no money yet).
        bool lobby = IsLobby(state);
        foreach (var node in new Control[] { _summaryStats, _summaryGoals, _summaryPrestige, _skillsTitle,
                     GetNode<Control>("%SkillGrid"), GetNode<Control>("%StaffButton"), GetNode<Control>("%BuildButton") })
            node.Visible = !lobby;
        _nextShiftButton.Text = lobby ? "Open the café" : "Next day";
        bool online = GameManager.Instance?.Session is ServerCafeSession;
        // Online the host's game keeps the café (see ServerCafeSession, "CafeSaved"); leaving saves nothing extra.
        GetNode<Button>("%SummaryTitleButton").Text = online ? "Leave café" : "Save & quit";
        if (lobby)
        {
            string code = (GameManager.Instance.Session as ServerCafeSession)?.RoomCode;
            _summaryTitle.Text = $"Café {code}";
            string next = state.Day == 0 ? "The first day" : $"Day {state.Day + 1}"; // a saved café continues
            _summaryReason.Text = $"Friends join with the code {code}.\n" +
                                  $"{next} starts when everyone has pressed \"Open the café\".";
            return;
        }

        var report = state.LastDay;
        var s = state.Stats;
        _summaryTitle.Text = $"Day {state.Day} ({GameClock.Weekday(state.Day)}) complete";
        _summaryReason.Text = state.ShiftEndReason;

        foreach (var child in _summaryStats.GetChildren()) child.QueueFree();
        AddStat("Earned", $"${s.MoneyEarned}");
        AddStat("Orders", s.OrdersServed.ToString());
        AddStat("Repairs", s.Repairs.ToString());
        AddStat("Mood", $"{Mathf.RoundToInt(state.Satisfaction)}%");
        AddStat("Happy", s.HappyCustomers.ToString());
        AddStat("Angry", s.AngryCustomers.ToString());

        if (report != null)
        {
            _summaryGoals.Text = $"Goals: {report.GoalsCompleted}/{report.GoalsTotal} done" +
                                 (report.GoalMoney > 0 ? $"  (+${report.GoalMoney} bonus)" : "") +
                                 "\n" +
                                 (report.WagesPaid > 0 ? $"Wages -${report.WagesPaid}    " : "") +
                                 (report.DecorIncome > 0 ? $"Machines +${report.DecorIncome}    " : "") +
                                 $"Cash ${state.Money}";
            var level = state.PrestigeLevel;
            var next = PrestigeRules.NextLevel(level);
            string sign = report.PrestigeGained >= 0 ? "+" : "";
            string progress = next != null ? $"{state.Prestige}/{next.PointsRequired}" : "max";
            string text = $"Prestige {sign}{report.PrestigeGained}  >  Lv {level.Level} {level.Name} ({progress})";
            if (report.PrestigeLevelAfter > report.PrestigeLevelBefore)
            {
                text += "\nNEW LEVEL! Busier days, higher prices";
                if (report.Unlocked.Count > 0) text += $", new: {string.Join(", ", report.Unlocked)}";
            }
            _summaryPrestige.Text = text;
        }
        RefreshSkills(me);
    }

    private void ReturnToSummary(string focusButton)
    {
        var game = GameManager.Instance;
        _summary.Visible = true;
        RefreshSummary(game.Session.State, game.Session.State.GetPlayer(game.LocalPlayerId));
        GetNode<Button>(focusButton).GrabFocus();
    }

    private void AddStat(string name, string value)
    {
        _summaryStats.AddChild(new Label { Text = name, Modulate = new Color(1, 1, 1, 0.7f) });
        _summaryStats.AddChild(new Label { Text = value });
    }

    private void CreateSkillButtons()
    {
        var grid = GetNode<GridContainer>("%SkillGrid");
        foreach (var skill in System.Enum.GetValues<Skill>())
        {
            var button = new Button
            {
                TooltipText = ProgressionRules.Describe(skill),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            button.Pressed += () =>
            {
                var game = GameManager.Instance;
                game.Session.SpendSkillPoint(game.LocalPlayerId, skill);
                RefreshSkills(game.Session.State.GetPlayer(game.LocalPlayerId));
            };
            grid.AddChild(button);
            _skillButtons[skill] = button;
        }
    }

    private void RefreshSkills(PlayerState me)
    {
        if (me == null) return;
        _skillsTitle.Text = me.UnspentPoints > 0
            ? $"Employee Lv {me.Level} - {me.UnspentPoints} skill point(s) to spend:"
            : $"Employee Lv {me.Level} - next point at Lv {me.Level + 1}";
        foreach (var (skill, button) in _skillButtons)
        {
            int points = ProgressionRules.PointsIn(me, skill);
            button.Text = $"+ {skill} ({points}/{ProgressionRules.MaxSkillPoints})";
            button.Disabled = !ProgressionRules.CanSpend(me, skill);
        }
    }

    // ------------------------------------------------------------------ helpers

    private static IconRow CreateRow(VBoxContainer parent, bool withBar)
    {
        var root = new HBoxContainer();
        root.AddThemeConstantOverride("separation", 2);
        var icon = new TextureRect
        {
            CustomMinimumSize = new Vector2(16, 16),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
        };
        var text = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        var bar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(26, 6),
            MaxValue = 1,
            ShowPercentage = false,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Visible = withBar,
        };
        root.AddChild(icon);
        root.AddChild(text);
        root.AddChild(bar);
        parent.AddChild(root);
        return new IconRow(root, icon, text, bar);
    }
}
