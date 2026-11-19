using System;

namespace MaidInLAN.Core;

/// <summary>
/// The stamina rule as one small, pure function: same input -> same result, no Godot, no hidden state.
/// That makes it easy to test, and the server can run exactly the same code later.
///
///   sprinting  -> stamina drains; at 0 the player becomes "exhausted"
///   not sprinting -> after a short delay stamina refills; exhaustion ends at ExhaustedRecoverAt
/// </summary>
public static class StaminaRules
{
    public static void Apply(PlayerState player, bool isMoving, bool wantsToSprint, float delta, ShiftRules rules)
    {
        bool canSprint = !player.IsExhausted && player.Stamina > 0;
        player.IsSprinting = isMoving && wantsToSprint && canSprint;

        if (player.IsSprinting)
        {
            player.Stamina = Math.Max(0f, player.Stamina - rules.StaminaDrainPerSecond * delta);
            player.StaminaRegenDelayLeft = rules.StaminaRegenDelay;
            if (player.Stamina <= 0f)
            {
                player.IsExhausted = true;
                player.IsSprinting = false;
            }
            return;
        }

        if (player.StaminaRegenDelayLeft > 0f)
        {
            player.StaminaRegenDelayLeft -= delta;
            return;
        }

        player.Stamina = Math.Min(player.MaxStamina, player.Stamina + rules.StaminaRegenPerSecond * delta);
        if (player.IsExhausted && player.Stamina >= rules.ExhaustedRecoverAt)
            player.IsExhausted = false;
    }
}
