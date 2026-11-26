using Godot;
using MaidInLAN.World;

namespace MaidInLAN.Audio;

/// <summary>
/// Footstep sounds for someone who walks (player, staff, customers). Positional: it pans to where the
/// person is, and people further away are quieter.
///
/// Usage: create one in _Ready with <see cref="Attach"/>, then call <see cref="Update"/> every frame
/// with the same walk timer that drives the walk animation, so the steps match the legs.
/// </summary>
public partial class Footsteps : AudioStreamPlayer2D
{
    /// <summary>The walk cycle has 8 frames and two steps (left foot, right foot): one step every 4 frames.</summary>
    private const int FramesPerStep = LpcSheet.WalkFrames / 2;

    private int _lastStep = -1;

    public static Footsteps Attach(Node2D owner, float volumeDb)
    {
        var footsteps = new Footsteps
        {
            Bus = AudioManager.SfxBus,
            VolumeDb = volumeDb,
            MaxDistance = 700f, // the whole café is about 640 px wide
        };
        owner.AddChild(footsteps);
        return footsteps;
    }

    public void Update(float walkTime, bool moving)
    {
        if (!moving)
        {
            _lastStep = -1; // the next time they start walking, the first step sounds right away
            return;
        }

        int step = (int)(walkTime * LpcSheet.WalkFps) / FramesPerStep;
        if (step == _lastStep) return;
        _lastStep = step;

        var audio = AudioManager.Instance;
        if (audio == null) return;
        Stream = audio.RandomFootstep();
        PitchScale = audio.RandomPitch();
        Play();
    }
}
