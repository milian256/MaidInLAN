using Godot;

namespace MaidInLAN.UI;

public partial class TitleScreen : Control
{
    public override void _Ready()
    {
        var start = GetNode<Button>("%StartButton");
        start.Pressed += () => GetTree().ChangeSceneToFile("res://scenes/main/Main.tscn");
        GetNode<Button>("%QuitButton").Pressed += () => GetTree().Quit();
        start.GrabFocus();
    }
}
