using Godot;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.UI;

public partial class TitleScreen : Control
{
    private const string MainScene = "res://scenes/main/Main.tscn";

    public override void _Ready()
    {
        var continueButton = GetNode<Button>("%ContinueButton");
        var newGameButton = GetNode<Button>("%StartButton");
        GetNode<Button>("%QuitButton").Pressed += () => GetTree().Quit();
        VolumeSliders.AddTo(GetNode<Container>("Center/VBox"), before: GetNode("Center/VBox/Note"));
        AudioManager.Instance?.PlayMusic(MusicTrack.Title);

        SaveData save = SaveSystem.Load();
        continueButton.Visible = save != null;
        if (save != null)
        {
            continueButton.Text = $"Continue (Day {save.Day + 1})";
            continueButton.Pressed += () => StartGame(save);
            newGameButton.Text = "New game (overwrites save)";
            continueButton.GrabFocus();
        }
        else
        {
            newGameButton.GrabFocus();
        }
        newGameButton.Pressed += () => StartGame(null);
    }

    private void StartGame(SaveData save)
    {
        GameManager.SaveToLoad = save;
        GetTree().ChangeSceneToFile(MainScene);
    }
}
