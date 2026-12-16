using System;
using System.Linq;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;
using MaidInLAN.World;

namespace MaidInLAN.UI;

/// <summary>
/// Hire / fire screen, opened from the end-of-day summary. Shows hired staff and today's applicants.
/// Buttons only send commands (HireStaff / FireStaff); the list is rebuilt from the state afterwards.
/// </summary>
public partial class StaffPanel : Control
{
    /// <summary>Raised when the player presses "Back".</summary>
    public event Action Closed;

    private VBoxContainer _hiredList, _candidateList;
    private Label _hiredTitle;

    public override void _Ready()
    {
        _hiredList = GetNode<VBoxContainer>("%HiredList");
        _candidateList = GetNode<VBoxContainer>("%CandidateList");
        _hiredTitle = GetNode<Label>("%HiredTitle");
        GetNode<Label>("%RoleInfo").Text =
            $"Server: {StaffRules.Describe(StaffRole.Server)}\nTechnician: {StaffRules.Describe(StaffRole.Technician)}";
        GetNode<Button>("%StaffBackButton").Pressed += () =>
        {
            Visible = false;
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
        Refresh();
        GetNode<Button>("%StaffBackButton").GrabFocus();
    }

    private void Refresh()
    {
        var session = GameManager.Instance.Session;
        var state = session.State;
        foreach (var child in _hiredList.GetChildren().Concat(_candidateList.GetChildren())) child.QueueFree();

        int wages = state.Staff.Sum(s => s.DailyWage);
        _hiredTitle.Text = $"Your staff ({state.Staff.Count}/{StaffRules.MaxStaff}) - wages ${wages} every evening";
        foreach (var staff in state.Staff)
            AddRow(_hiredList, staff, "Fire", true, () => session.FireStaff(staff.Id, GameManager.Instance.LocalPlayerId));
        if (state.Staff.Count == 0) _hiredList.AddChild(new Label { Text = "Nobody yet - you run the café alone.", Modulate = new Color(1, 1, 1, 0.6f) });

        bool full = state.Staff.Count >= StaffRules.MaxStaff;
        foreach (var candidate in state.Candidates)
            AddRow(_candidateList, candidate, "Hire", !full, () => session.HireStaff(candidate.Id, GameManager.Instance.LocalPlayerId));
        if (state.Candidates.Count == 0) _candidateList.AddChild(new Label { Text = "No applicants left today.", Modulate = new Color(1, 1, 1, 0.6f) });
    }

    private void AddRow(VBoxContainer list, StaffState staff, string action, bool enabled, Action onPressed)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(new TextureRect
        {
            Texture = Icons.Get(staff.Role == StaffRole.Server ? IconId.Coffee : IconId.Wrench),
            CustomMinimumSize = new Vector2(16, 16),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
        });
        row.AddChild(new Label { Text = $"{staff.Name} ({staff.Role})", CustomMinimumSize = new Vector2(140, 0) });
        row.AddChild(new Label
        {
            Text = $"speed {staff.Speed:0}  skill {staff.Skill:0.0}",
            CustomMinimumSize = new Vector2(130, 0),
            Modulate = new Color(1, 1, 1, 0.75f),
        });
        row.AddChild(new Label { Text = $"${staff.DailyWage}/day", CustomMinimumSize = new Vector2(64, 0) });
        var button = new Button { Text = action, Disabled = !enabled };
        button.Pressed += () =>
        {
            onPressed();
            Refresh();
        };
        row.AddChild(button);
        list.AddChild(row);
    }
}
