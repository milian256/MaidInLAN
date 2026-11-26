using Godot;
using MaidInLAN.Audio;

namespace MaidInLAN.UI;

/// <summary>
/// "Music" and "Effects" volume sliders. Built in code so the title screen and the pause menu can
/// both use it: <c>VolumeSliders.AddTo(someVBox, beforeNode)</c>.
/// </summary>
public partial class VolumeSliders : GridContainer
{
    public static VolumeSliders AddTo(Container parent, Node before = null)
    {
        var sliders = new VolumeSliders { Name = "VolumeSliders" };
        parent.AddChild(sliders);
        if (before != null) parent.MoveChild(sliders, before.GetIndex());
        return sliders;
    }

    public override void _Ready()
    {
        Columns = 2;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        AddThemeConstantOverride("h_separation", 8);
        AddSlider("Music", AudioChannel.Music);
        AddSlider("Effects", AudioChannel.Effects);
    }

    private void AddSlider(string text, AudioChannel channel)
    {
        AddChild(new Label { Text = text });

        var slider = new HSlider
        {
            Name = text + "Slider",
            MinValue = 0,
            MaxValue = 1,
            Step = 0.05,
            CustomMinimumSize = new Vector2(110, 12),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            Value = AudioManager.Instance?.GetVolume(channel) ?? 1,
        };
        slider.ValueChanged += value => AudioManager.Instance?.SetVolume(channel, (float)value);
        // Play a sample when the effects slider is released, so you can hear how loud it is.
        if (channel == AudioChannel.Effects)
            slider.DragEnded += _ => AudioManager.Instance?.Play(Sfx.OrderTaken);
        AddChild(slider);
    }
}
