using System.Collections.Generic;
using Godot;
using MaidInLAN.Core;
using MaidInLAN.Game;

namespace MaidInLAN.Audio;

/// <summary>Every sound effect in the game. The file for each one is listed in AudioManager.SfxFiles.</summary>
public enum Sfx
{
    OrderTaken,
    OrderPickedUp,
    OrderReady,
    CustomerArrived,
    CustomerWantsOrder,
    Coin,
    CustomerAngry,
    EquipmentBroke,
    EquipmentRepaired,
    GoalCompleted,
    GoalFailed,
    LevelUp,
    StaffHired,
    StaffFired,
    Built,
    Rejected,
    ShiftStarted,
    ShiftEnded,
    UiClick,
}

public enum MusicTrack
{
    None,
    Title,
    Cafe,
}

/// <summary>The two volume sliders. Each one controls an audio bus (see default_bus_layout.tres).</summary>
public enum AudioChannel
{
    Music,
    Effects,
}

/// <summary>
/// Global audio player, registered as an autoload in project.godot, so it exists in every scene and
/// the music keeps playing while scenes change.
///
/// - Sound effects: <c>AudioManager.Instance.Play(Sfx.OrderTaken)</c>. Café events (order taken,
///   PC broke, ...) are turned into sounds automatically in <see cref="SoundForEvent"/>, so gameplay
///   code doesn't need to know about audio.
/// - Music: <c>AudioManager.Instance.PlayMusic(MusicTrack.Cafe)</c> crossfades to that track.
/// - Footsteps are positional (they come from the person walking), so they live in <see cref="Footsteps"/>.
/// - Volumes are saved to user://settings.cfg (separate from the savegame).
/// </summary>
public partial class AudioManager : Node
{
    public static AudioManager Instance { get; private set; }

    public const string MusicBus = "Music";
    public const string SfxBus = "SFX";

    private const string SfxFolder = "res://audio/sfx/";
    private const string SettingsPath = "user://settings.cfg";
    private const int SfxVoices = 8;          // how many effects can play at the same time
    private const float PitchVariation = 0.08f; // ±8 % so repeated sounds don't sound robotic
    private const float MinRepeatSeconds = 0.06f; // the same sound twice within this time plays once
    private const float MusicFadeSeconds = 1.2f;
    private const float MusicVolumeDb = -6f;

    /// <summary>
    /// Loudness correction in dB and file name(s) in audio/sfx/ for each sound. A sound with several
    /// files plays a random one each time, so sounds you hear constantly don't repeat exactly.
    /// </summary>
    private static readonly Dictionary<Sfx, (float VolumeDb, string[] Files)> SfxFiles = new()
    {
        [Sfx.OrderTaken] = S(0f, "order_taken_1.ogg", "order_taken_2.ogg", "order_taken_3.ogg"), // one is picked at random
        [Sfx.OrderPickedUp] = S(-3f, "order_picked_up.ogg"),
        [Sfx.OrderReady] = S(-4f, "order_ready.ogg"),
        [Sfx.CustomerArrived] = S(-18f, "customer_arrived.ogg"), // the door creak is shrill, keep it in the background
        [Sfx.CustomerWantsOrder] = S(-10f, "customer_wants_order.ogg"),
        [Sfx.Coin] = S(-6f, "coin.ogg"),
        [Sfx.CustomerAngry] = S(-8f, "customer_angry.ogg"),
        [Sfx.EquipmentBroke] = S(-3f, "equipment_broke.ogg"),
        [Sfx.EquipmentRepaired] = S(-3f, "equipment_repaired.ogg"),
        [Sfx.GoalCompleted] = S(-6f, "goal_completed.ogg"),
        [Sfx.GoalFailed] = S(-8f, "goal_failed.ogg"),
        [Sfx.LevelUp] = S(-6f, "level_up.ogg"),
        [Sfx.StaffHired] = S(-4f, "staff_hired.ogg"),
        [Sfx.StaffFired] = S(-4f, "staff_fired.ogg"),
        [Sfx.Built] = S(-2f, "built.ogg"),
        [Sfx.Rejected] = S(-10f, "rejected.ogg"),
        [Sfx.ShiftStarted] = S(-4f, "shift_started.ogg"),
        [Sfx.ShiftEnded] = S(-8f, "shift_ended.ogg"),
        [Sfx.UiClick] = S(-8f, "ui_click.ogg"),
    };

    private static (float VolumeDb, string[] Files) S(float volumeDb, params string[] files) => (volumeDb, files);

    /// <summary>
    /// Sounds that are much quieter when an AI employee causes them, so hired staff don't flood the
    /// café with the same sound. Add more event sounds here if they get annoying too.
    /// </summary>
    private static readonly HashSet<Sfx> QuieterForStaff = new() { Sfx.OrderTaken };
    private const float StaffVolumeDb = -14f;

    private static readonly Dictionary<MusicTrack, string> MusicFiles = new()
    {
        [MusicTrack.Title] = "res://audio/music/title_ambient.ogg",
        [MusicTrack.Cafe] = "res://audio/music/cafe_lofi.ogg",
    };

    private static readonly string[] FootstepFiles =
    {
        "res://audio/sfx/footsteps/wood_01.ogg",
        "res://audio/sfx/footsteps/wood_02.ogg",
        "res://audio/sfx/footsteps/wood_03.ogg",
    };

    private readonly Dictionary<Sfx, List<AudioStream>> _sfx = new();
    private readonly Dictionary<Sfx, ulong> _lastPlayedMsec = new();
    private readonly List<AudioStreamPlayer> _voices = new();
    private readonly List<AudioStream> _footsteps = new();
    private readonly RandomNumberGenerator _rng = new();

    // Two music players so one can fade out while the other fades in.
    private AudioStreamPlayer _musicA, _musicB;
    private MusicTrack _currentTrack = MusicTrack.None;
    private Tween _musicFade;

    private readonly Dictionary<AudioChannel, float> _volumes = new()
    {
        [AudioChannel.Music] = 0.6f,
        [AudioChannel.Effects] = 0.8f,
    };

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always; // keep the music (and button clicks) going while paused
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;

        // Let go of the sounds, otherwise Godot reports them as "leaked" when the game closes.
        _musicFade?.Kill();
        foreach (var player in GetChildren())
            if (player is AudioStreamPlayer p) { p.Stop(); p.Stream = null; }
        _sfx.Clear();
        _footsteps.Clear();
    }

    public override void _Ready()
    {
        _rng.Randomize();
        foreach (var (sound, info) in SfxFiles)
        {
            _sfx[sound] = new List<AudioStream>();
            foreach (var file in info.Files)
                if (LoadOrReport(SfxFolder + file) is AudioStream stream) _sfx[sound].Add(stream);
        }
        foreach (var path in FootstepFiles)
            if (LoadOrReport(path) is AudioStream step) _footsteps.Add(step);
        foreach (var path in MusicFiles.Values)
            LoadOrReport(path);

        for (int i = 0; i < SfxVoices; i++)
        {
            var voice = new AudioStreamPlayer { Bus = SfxBus };
            AddChild(voice);
            _voices.Add(voice);
        }
        _musicA = new AudioStreamPlayer { Bus = MusicBus };
        _musicB = new AudioStreamPlayer { Bus = MusicBus };
        AddChild(_musicA);
        AddChild(_musicB);

        LoadSettings();

        // Autoloads join the tree before the first scene, so we see every node that is added later.
        GetTree().NodeAdded += OnNodeAdded;
    }

    /// <summary>Audio files that could not be loaded (checked by the smoke test).</summary>
    public List<string> MissingFiles { get; } = new();

    private AudioStream LoadOrReport(string path)
    {
        var stream = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
        if (stream == null)
        {
            MissingFiles.Add(path);
            GD.PushWarning($"Missing audio file: {path}");
        }
        return stream;
    }

    // ------------------------------------------------------------------ sound effects

    /// <param name="extraVolumeDb">Added to the sound's normal volume, e.g. negative for quieter.</param>
    public void Play(Sfx sound, float extraVolumeDb = 0f)
    {
        if (!_sfx.TryGetValue(sound, out var variants) || variants.Count == 0) return;

        // Several events can arrive in the same frame (e.g. two coins); one sound is enough.
        ulong now = Time.GetTicksMsec();
        if (_lastPlayedMsec.TryGetValue(sound, out ulong last) && now - last < MinRepeatSeconds * 1000) return;
        _lastPlayedMsec[sound] = now;

        var voice = FreeVoice();
        voice.Stream = variants[_rng.RandiRange(0, variants.Count - 1)];
        voice.VolumeDb = SfxFiles[sound].VolumeDb + extraVolumeDb;
        voice.PitchScale = RandomPitch();
        voice.Play();
    }

    /// <summary>How many different files a sound picks from (checked by the smoke test).</summary>
    public int VariantCount(Sfx sound) => _sfx.TryGetValue(sound, out var variants) ? variants.Count : 0;

    /// <summary>A random footstep sound. Footsteps plays it on its own positional player.</summary>
    public AudioStream RandomFootstep() =>
        _footsteps.Count == 0 ? null : _footsteps[_rng.RandiRange(0, _footsteps.Count - 1)];

    public float RandomPitch() => 1f + _rng.RandfRange(-PitchVariation, PitchVariation);

    /// <summary>A player that is not busy, or (if all are busy) the one that started first.</summary>
    private AudioStreamPlayer FreeVoice()
    {
        AudioStreamPlayer oldest = _voices[0];
        foreach (var voice in _voices)
        {
            if (!voice.Playing) return voice;
            if (voice.GetPlaybackPosition() > oldest.GetPlaybackPosition()) oldest = voice;
        }
        return oldest;
    }

    // ------------------------------------------------------------------ café events -> sounds

    private void OnNodeAdded(Node node)
    {
        switch (node)
        {
            case GameManager game:
                game.CafeEventRaised += OnCafeEvent;
                game.TreeExiting += () => game.CafeEventRaised -= OnCafeEvent;
                break;
            case BaseButton button:
                // Every button in the game clicks, including ones created later in code.
                button.Pressed += () => Play(Sfx.UiClick);
                break;
        }
    }

    private void OnCafeEvent(CafeEvent e)
    {
        // Calm music on the summary screens between days, café music while the shift runs.
        if (e.Type == CafeEventType.ShiftStarted) PlayMusic(MusicTrack.Cafe);
        if (e.Type == CafeEventType.ShiftEnded) PlayMusic(MusicTrack.Title);

        // Only beep at the person playing, not when an AI employee tries something.
        int? me = GameManager.Instance?.LocalPlayerId;
        if (e.Type == CafeEventType.ActionRejected && e.PlayerId != me) return;

        if (SoundForEvent(e.Type) is not Sfx sound) return;
        bool byStaff = e.PlayerId != null && e.PlayerId != me;
        Play(sound, byStaff && QuieterForStaff.Contains(sound) ? StaffVolumeDb : 0f);
    }

    /// <summary>Which sound each café event makes (null = silent). Change sounds here.</summary>
    public static Sfx? SoundForEvent(CafeEventType type) => type switch
    {
        CafeEventType.ShiftStarted => Sfx.ShiftStarted,
        CafeEventType.ShiftEnded => Sfx.ShiftEnded,
        CafeEventType.CustomerArrived => Sfx.CustomerArrived,
        CafeEventType.CustomerWantsToOrder => Sfx.CustomerWantsOrder,
        CafeEventType.OrderTaken => Sfx.OrderTaken,
        CafeEventType.OrderReady => Sfx.OrderReady,
        CafeEventType.OrderPickedUp => Sfx.OrderPickedUp,
        CafeEventType.OrderServed => Sfx.Coin,
        CafeEventType.CustomerLeftHappy => Sfx.Coin,
        CafeEventType.CustomerLeftAngry => Sfx.CustomerAngry,
        CafeEventType.EquipmentBroke => Sfx.EquipmentBroke,
        CafeEventType.EquipmentRepaired => Sfx.EquipmentRepaired,
        CafeEventType.GoalCompleted => Sfx.GoalCompleted,
        CafeEventType.GoalFailed => Sfx.GoalFailed,
        CafeEventType.LevelUp => Sfx.LevelUp,
        CafeEventType.StaffHired => Sfx.StaffHired,
        CafeEventType.StaffFired => Sfx.StaffFired,
        CafeEventType.Built => Sfx.Built,
        CafeEventType.ActionRejected => Sfx.Rejected,
        CafeEventType.OrderNeedsHand => Sfx.OrderReady,
        CafeEventType.MoeBonus => Sfx.GoalCompleted,
        _ => null,
    };

    // ------------------------------------------------------------------ music

    /// <summary>Crossfades to a track. Asking for the track that is already playing does nothing.</summary>
    public void PlayMusic(MusicTrack track)
    {
        if (track == _currentTrack) return;
        _currentTrack = track;

        // The louder player fades out; the new track starts on the other one.
        bool aIsLouder = _musicA.Playing && (!_musicB.Playing || _musicA.VolumeDb >= _musicB.VolumeDb);
        var fadeOut = aIsLouder ? _musicA : _musicB;
        var fadeIn = fadeOut == _musicA ? _musicB : _musicA;

        _musicFade?.Kill();
        _musicFade = CreateTween().SetParallel();
        if (fadeOut.Playing)
            _musicFade.TweenProperty(fadeOut, "volume_db", -60f, MusicFadeSeconds);

        if (track != MusicTrack.None && GD.Load<AudioStream>(MusicFiles[track]) is AudioStream stream)
        {
            if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
            fadeIn.Stream = stream;
            fadeIn.VolumeDb = -60f;
            fadeIn.Play();
            _musicFade.TweenProperty(fadeIn, "volume_db", MusicVolumeDb, MusicFadeSeconds);
        }
        _musicFade.Chain().TweenCallback(Callable.From(fadeOut.Stop));
    }

    public MusicTrack CurrentTrack => _currentTrack;

    /// <summary>Muffles the music (low-pass filter on the Music bus), e.g. while the pause menu is open.</summary>
    public void SetMusicMuffled(bool muffled)
    {
        int bus = AudioServer.GetBusIndex(MusicBus);
        if (bus >= 0 && AudioServer.GetBusEffectCount(bus) > 0)
            AudioServer.SetBusEffectEnabled(bus, 0, muffled);
    }

    // ------------------------------------------------------------------ volume settings

    /// <summary>Volume from 0 (silent) to 1 (full).</summary>
    public float GetVolume(AudioChannel channel) => _volumes[channel];

    public void SetVolume(AudioChannel channel, float volume)
    {
        _volumes[channel] = Mathf.Clamp(volume, 0f, 1f);
        ApplyVolume(channel);
        SaveSettings();
    }

    private void ApplyVolume(AudioChannel channel)
    {
        int bus = AudioServer.GetBusIndex(channel == AudioChannel.Music ? MusicBus : SfxBus);
        if (bus < 0) return;
        float volume = _volumes[channel];
        AudioServer.SetBusMute(bus, volume <= 0.001f);
        AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Mathf.Max(volume, 0.001f)));
    }

    private void LoadSettings()
    {
        var config = new ConfigFile();
        if (config.Load(SettingsPath) == Error.Ok)
        {
            _volumes[AudioChannel.Music] = (float)config.GetValue("audio", "music", _volumes[AudioChannel.Music]);
            _volumes[AudioChannel.Effects] = (float)config.GetValue("audio", "effects", _volumes[AudioChannel.Effects]);
        }
        ApplyVolume(AudioChannel.Music);
        ApplyVolume(AudioChannel.Effects);
    }

    private void SaveSettings()
    {
        var config = new ConfigFile();
        config.Load(SettingsPath); // keep other settings that may be added to this file later
        config.SetValue("audio", "music", _volumes[AudioChannel.Music]);
        config.SetValue("audio", "effects", _volumes[AudioChannel.Effects]);
        config.Save(SettingsPath);
    }
}
