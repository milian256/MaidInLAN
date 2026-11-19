using Godot;

namespace MaidInLAN.World;

/// <summary>Speech bubble with an icon and an optional patience bar. Used by stations, counter and router.</summary>
public partial class Bubble : Node2D
{
    private Sprite2D _icon;
    private Node2D _patience;
    private ColorRect _patienceFill;
    private float _time;
    private float _baseY;

    private static readonly Color Good = new("6bdc7a");
    private static readonly Color Warn = new("ffd75e");
    private static readonly Color Bad = new("ff4d5e");

    public override void _Ready()
    {
        _icon = GetNode<Sprite2D>("Icon");
        _patience = GetNode<Node2D>("Patience");
        _patienceFill = GetNode<ColorRect>("Patience/Fill");
        _baseY = Position.Y;
        Visible = false;
    }

    /// <param name="patience01">1 = full patience, 0 = about to give up; null hides the bar.</param>
    public void ShowIcon(IconId icon, float? patience01 = null)
    {
        Visible = true;
        _icon.Frame = (int)icon;
        _patience.Visible = patience01.HasValue;
        if (patience01 is float p)
        {
            p = Mathf.Clamp(p, 0f, 1f);
            _patienceFill.Size = new Vector2(Mathf.Round(16 * p), _patienceFill.Size.Y);
            _patienceFill.Color = p > 0.5f ? Good : p > 0.25f ? Warn : Bad;
        }
    }

    public void HideBubble() => Visible = false;

    public override void _Process(double delta)
    {
        if (!Visible) return;
        // Gentle bob so bubbles catch the eye; rounded to whole pixels to stay crisp.
        _time += (float)delta;
        Position = new Vector2(Position.X, _baseY + Mathf.Round(Mathf.Sin(_time * 4f)));
    }
}
