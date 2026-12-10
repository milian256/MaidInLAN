using Godot;
using Microsoft.AspNetCore.SignalR.Client;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.UI;

public partial class TitleScreen : Control
{
    private const string MainScene = "res://scenes/main/Main.tscn";
    private HubConnection _connection;
    private CafeState _serverState;
    private int _myPlayerId;

    public override void _Ready()
    {
        ConnectToServer();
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

    private async void ConnectToServer()
    {
    _connection = new HubConnectionBuilder()
        .WithUrl("http://localhost:5009/cafe")
        .Build();

    _connection.On<string>("EventRaised", text => GD.Print("[server] " + text));

    _connection.On<CafeState>("Snapshot", state => _serverState = state);

    await _connection.StartAsync();
    _myPlayerId = await _connection.InvokeAsync<int>("Join");
    GD.Print("Connected to the server!");
    }

    private void StartGame(SaveData save)
    {
        GameManager.SaveToLoad = save;
        if (_serverState != null && _myPlayerId != 0)
        {
            GameManager.ServerSession = new ServerCafeSession(_connection, _serverState, _myPlayerId);
        }
        GetTree().ChangeSceneToFile(MainScene);
    }
}
