using Godot;

namespace MaidInLAN.World;

/// <summary>
/// Shown only in build mode: the slot's name and, for empty slots, a dashed "+" outline.
/// The Build screen switches build mode on and off for everyone via <see cref="BuildMode"/>.
/// </summary>
public partial class BuildSlotMarker : Node2D
{
    /// <summary>True while the Build screen is open.</summary>
    public static bool BuildMode { get; set; }

    private Sprite2D _outline;
    private Label _label;

    public override void _Ready()
    {
        _outline = GetNode<Sprite2D>("Outline");
        _label = GetNode<Label>("Label");
    }

    public void UpdateMarker(string name, bool isEmpty)
    {
        Visible = BuildMode;
        if (!Visible) return;
        _label.Text = name;
        _outline.Visible = isEmpty;
        // Make empty slots pulse gently so they catch the eye.
        _outline.Modulate = new Color(1, 1, 1, 0.6f + 0.4f * Mathf.Sin(Time.GetTicksMsec() / 250f));
    }
}
