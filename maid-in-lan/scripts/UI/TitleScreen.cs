using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Microsoft.AspNetCore.SignalR.Client;
using MaidInLAN.Audio;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.UI;

public partial class TitleScreen : Control
{
    private const string MainScene = "res://scenes/main/Main.tscn";
    private const string SettingsPath = "user://settings.cfg";
    private const string DefaultAddress = "localhost:5009";
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(10);

    private Button _continueButton;
    private Button _newGameButton;
    private Button _joinButton;
    private LineEdit _addressEdit;
    private Label _joinStatus;
    private bool _joining;

    public override void _Ready()
    {
        _continueButton = GetNode<Button>("%ContinueButton");
        _newGameButton = GetNode<Button>("%StartButton");
        _joinButton = GetNode<Button>("%JoinButton");
        _addressEdit = GetNode<LineEdit>("%AddressEdit");
        _joinStatus = GetNode<Label>("%JoinStatus");
        GetNode<Button>("%QuitButton").Pressed += () => GetTree().Quit();
        VolumeSliders.AddTo(GetNode<Container>("Center/VBox"), before: GetNode("Center/VBox/Note"));
        AudioManager.Instance?.PlayMusic(MusicTrack.Title);

        SaveData save = SaveSystem.Load();
        _continueButton.Visible = save != null;
        if (save != null)
        {
            _continueButton.Text = $"Continue (Day {save.Day + 1})";
            _continueButton.Pressed += () => StartLocalGame(save);
            _newGameButton.Text = "New game (overwrites save)";
            _continueButton.GrabFocus();
        }
        else
        {
            _newGameButton.GrabFocus();
        }
        _newGameButton.Pressed += () => StartLocalGame(null);

        _addressEdit.Text = LoadAddress();
        _joinButton.Pressed += JoinServer;
        _addressEdit.TextSubmitted += _ => JoinServer(); // Enter in the field = Join
    }

    /// <summary>Single player: the café is simulated on this PC, as before.</summary>
    private void StartLocalGame(SaveData save)
    {
        GameManager.SaveToLoad = save;
        GetTree().ChangeSceneToFile(MainScene);
    }

    /// <summary>
    /// Multiplayer: connect, ask the server for a player id, wait for the first snapshot,
    /// then start the game with a ServerCafeSession.
    /// </summary>
    private async void JoinServer()
    {
        if (_joining) return;

        string address = _addressEdit.Text.Trim();
        if (address == "") address = DefaultAddress;

        Uri url;
        try
        {
            url = HubUrl(address);
        }
        catch (UriFormatException)
        {
            ShowStatus($"\"{address}\" is not a valid server address.", error: true);
            return;
        }

        SetJoining(true);
        ShowStatus($"Connecting to {url.Authority}…", error: false);

        HubConnection connection = new HubConnectionBuilder().WithUrl(url).Build();

        // Network handlers run on a background thread: they only hand the data over,
        // the await below continues on Godot's main thread.
        var firstSnapshot = new TaskCompletionSource<CafeState>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable snapshotHandler = connection.On<CafeState>("Snapshot", state => firstSnapshot.TrySetResult(state));
        connection.On<string>("EventRaised", text => GD.Print("[server] " + text));

        using var timeout = new CancellationTokenSource(JoinTimeout);
        try
        {
            await connection.StartAsync(timeout.Token);
            int myPlayerId = await connection.InvokeAsync<int>("Join", timeout.Token);

            ShowStatus("Joined! Loading the café…", error: false);
            CafeState state = await firstSnapshot.Task.WaitAsync(timeout.Token);

            // From now on ServerCafeSession listens for snapshots itself.
            snapshotHandler.Dispose();
            SaveAddress(address);
            GameManager.SaveToLoad = null;
            GameManager.ServerSession = new ServerCafeSession(connection, state, myPlayerId);
            GetTree().ChangeSceneToFile(MainScene);
        }
        catch (Exception e)
        {
            await connection.DisposeAsync();
            if (!IsInsideTree()) return; // the title screen is gone already
            ShowStatus(ErrorMessage(e, url), error: true);
            SetJoining(false);
        }
    }

    /// <summary>"192.168.0.5:5009" → "http://192.168.0.5:5009/cafe". A full URL is used as it is.</summary>
    private static Uri HubUrl(string address)
    {
        if (!address.Contains("://")) address = "http://" + address;
        var builder = new UriBuilder(address);
        if (builder.Path is "" or "/") builder.Path = "/cafe";
        return builder.Uri;
    }

    private static string ErrorMessage(Exception e, Uri url) => e switch
    {
        OperationCanceledException => $"{url.Authority} did not answer in time. Is the server running?",
        HttpRequestException => $"Could not reach {url.Authority}. Check the address and that the server is running.",
        _ => $"Could not join: {e.Message}",
    };

    private void SetJoining(bool joining)
    {
        _joining = joining;
        _joinButton.Disabled = joining;
        _addressEdit.Editable = !joining;
        _continueButton.Disabled = joining;
        _newGameButton.Disabled = joining;
    }

    private void ShowStatus(string text, bool error)
    {
        _joinStatus.Visible = true;
        _joinStatus.Text = text;
        _joinStatus.Modulate = error ? new Color(1f, 0.45f, 0.45f) : Colors.White;
    }

    private static string LoadAddress()
    {
        var config = new ConfigFile();
        config.Load(SettingsPath);
        return (string)config.GetValue("network", "address", DefaultAddress);
    }

    private static void SaveAddress(string address)
    {
        var config = new ConfigFile();
        config.Load(SettingsPath); // keep the audio settings in the same file
        config.SetValue("network", "address", address);
        config.Save(SettingsPath);
    }
}
