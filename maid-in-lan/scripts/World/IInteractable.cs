using Godot;

namespace MaidInLAN.World;

/// <summary>What the player would do by pressing the interact key.</summary>
/// <param name="Text">Shown above the object, e.g. "Take order".</param>
/// <param name="Enabled">False = shown greyed out as information ("Preparing...").</param>
/// <param name="HoldSeconds">0 = instant; otherwise the key must be held this long (repairs).</param>
public readonly record struct InteractionPrompt(string Text, bool Enabled = true, float HoldSeconds = 0f);

/// <summary>
/// Implemented by any node the player can interact with. The node needs a child Area2D on the
/// "interaction" physics layer (layer 2) so the player's sensor can find it.
/// </summary>
public interface IInteractable
{
    /// <summary>Return null when there is nothing to do right now.</summary>
    InteractionPrompt? GetPrompt(Player player);

    void Interact(Player player);

    /// <summary>Global position where the prompt label is drawn.</summary>
    Vector2 PromptPosition { get; }
}
