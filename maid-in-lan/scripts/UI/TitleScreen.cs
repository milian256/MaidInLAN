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
    // The online café, hosted on our server. Players can not change it in the game.
    // Developers can test against a local server by starting Godot with the environment variable
    //   MAID_SERVER=localhost:5009
    private const string ServerAddress = "https://maid.178-104-127-98.sslip.io";
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(10);

    private Button _continueButton;
    private Button _newGameButton;
    private Button _hostButton;
    private Button _hostSavedButton; // only there when this PC hosted an online café before
    private Button _joinButton;
    private LineEdit _codeEdit;
    private Label _joinStatus;
    private bool _joining;

    public override void _Ready()
    {
        _continueButton = GetNode<Button>("%ContinueButton");
        _newGameButton = GetNode<Button>("%StartButton");
        _hostButton = GetNode<Button>("%HostButton");
        _joinButton = GetNode<Button>("%JoinButton");
        _codeEdit = GetNode<LineEdit>("%CodeEdit");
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

        _hostButton.Pressed += () => EnterOnlineCafe(OnlineMode.HostNew);
        _joinButton.Pressed += () => EnterOnlineCafe(OnlineMode.Join);
        _codeEdit.TextSubmitted += _ => EnterOnlineCafe(OnlineMode.Join); // Enter in the field = Join
        _codeEdit.TextChanged += text => // codes are capitals; the cursor stays where it is
        {
            int caret = _codeEdit.CaretColumn;
            _codeEdit.Text = text.ToUpperInvariant();
            _codeEdit.CaretColumn = caret;
            UpdateJoinButton();
        };

        // Thrown out (connection lost, game closed)? The last code is already filled in: one click to rejoin.
        _codeEdit.Text = OnlineProfile.LastCode;
        UpdateJoinButton();

        // The online café we hosted last can be opened again (with a new code; everybody keeps their skills).
        SaveData onlineSave = SaveSystem.Load(SaveSystem.OnlineSavePath);
        if (onlineSave != null)
        {
            _hostSavedButton = new Button { Name = "HostSavedButton", Text = $"Host saved online café (Day {onlineSave.Day + 1})" };
            _hostButton.AddSibling(_hostSavedButton);
            _hostSavedButton.Pressed += () => EnterOnlineCafe(OnlineMode.HostSaved, onlineSave);
            _hostButton.Text = "Host new online café (replaces saved)";
        }
    }

    private enum OnlineMode { HostNew, HostSaved, Join }

    private void UpdateJoinButton()
    {
        string last = OnlineProfile.LastCode;
        _joinButton.Text = last.Length == 4 && _codeEdit.Text == last ? "Rejoin" : "Join with code";
    }

    /// <summary>Single player: the café is simulated on this PC, as before.</summary>
    private void StartLocalGame(SaveData save)
    {
        GameManager.SaveToLoad = save;
        GetTree().ChangeSceneToFile(MainScene);
    }

    /// <summary>
    /// Multiplayer, Kahoot style. Host = open a new café and get a code. Join = enter a friend's code.
    /// Connects, asks the server, waits for the first snapshot, then starts the game with a ServerCafeSession.
    /// </summary>
    private async void EnterOnlineCafe(OnlineMode mode, SaveData saved = null)
    {
        if (_joining) return;
        bool host = mode != OnlineMode.Join;

        string code = _codeEdit.Text.Trim().ToUpperInvariant();
        if (!host && code.Length != 4)
        {
            ShowStatus("Enter the 4-letter code of the café you want to join.", error: true);
            return;
        }

        Uri url = HubUrl(OS.GetEnvironment("MAID_SERVER") is { Length: > 0 } custom ? custom : ServerAddress);

        SetJoining(true);
        ShowStatus(host ? "Opening a café…" : $"Joining {code}…", error: false);

        HubConnection connection = new HubConnectionBuilder().WithUrl(url).Build();

        // Network handlers run on a background thread: they only hand the data over,
        // the await below continues on Godot's main thread.
        var firstSnapshot = new TaskCompletionSource<CafeState>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable snapshotHandler = connection.On<CafeState>("Snapshot", state => firstSnapshot.TrySetResult(state));

        using var timeout = new CancellationTokenSource(JoinTimeout);
        try
        {
            await connection.StartAsync(timeout.Token);
            string token = OnlineProfile.Token; // the server gives the same token the same player (XP, skills) back
            JoinResult result = mode switch
            {
                OnlineMode.HostNew => await connection.InvokeAsync<JoinResult>("CreateRoom", token, timeout.Token),
                OnlineMode.HostSaved => await connection.InvokeAsync<JoinResult>("HostSavedCafe", token, saved, timeout.Token),
                _ => await connection.InvokeAsync<JoinResult>("JoinRoom", code, token, timeout.Token),
            };

            if (!result.Ok)
            {
                await connection.DisposeAsync();
                if (!IsInsideTree()) return;
                ShowStatus(result.Error, error: true);
                SetJoining(false);
                return;
            }

            OnlineProfile.LastCode = result.Code;
            ShowStatus($"Café {result.Code}! Loading…", error: false);
            CafeState state = await firstSnapshot.Task.WaitAsync(timeout.Token);

            // From now on ServerCafeSession listens for snapshots itself.
            snapshotHandler.Dispose();
            GameManager.SaveToLoad = null;
            GameManager.ServerSession = new ServerCafeSession(connection, state, result.PlayerId, result.Code);
            GetTree().ChangeSceneToFile(MainScene);
        }
        catch (Exception e)
        {
            await connection.DisposeAsync();
            if (!IsInsideTree()) return; // the title screen is gone already
            ShowStatus(ErrorMessage(e), error: true);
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

    private static string ErrorMessage(Exception e) => e switch
    {
        OperationCanceledException => "The server did not answer in time. Is it running?",
        HttpRequestException => "Could not reach the server. Check your internet connection.",
        _ => $"Could not join: {e.Message}",
    };

    private void SetJoining(bool joining)
    {
        _joining = joining;
        _hostButton.Disabled = joining;
        if (_hostSavedButton != null) _hostSavedButton.Disabled = joining;
        _joinButton.Disabled = joining;
        _codeEdit.Editable = !joining;
        _continueButton.Disabled = joining;
        _newGameButton.Disabled = joining;
    }

    private void ShowStatus(string text, bool error)
    {
        _joinStatus.Visible = true;
        _joinStatus.Text = text;
        _joinStatus.Modulate = error ? new Color(1f, 0.45f, 0.45f) : Colors.White;
    }
}
