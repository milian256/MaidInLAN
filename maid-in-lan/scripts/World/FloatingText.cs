using Godot;

namespace MaidInLAN.World;

/// <summary>Small text that floats up and fades out, e.g. "+$7". Created from code, no scene needed.</summary>
public static class FloatingText
{
    public static void Spawn(Node parent, Vector2 globalPosition, string text, Color color)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            Size = new Vector2(100, 16),
        };
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color("1c1426"));
        label.AddThemeConstantOverride("outline_size", 4);
        label.AddThemeFontSizeOverride("font_size", 13);
        parent.AddChild(label);
        label.GlobalPosition = globalPosition - new Vector2(50, 8);

        var tween = label.CreateTween();
        tween.SetParallel();
        tween.TweenProperty(label, "position:y", label.Position.Y - 24, 1.0).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "modulate:a", 0.0, 1.0).SetDelay(0.4);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }
}
