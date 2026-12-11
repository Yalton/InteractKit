#nullable enable
using System;

namespace InteractKit;

/// <summary>
/// Hold-to-interact progress for a single interactor. Pure and frame-driven — feed it a delta
/// and whether the button is down, and it tells you the progress bar value and whether the
/// hold completed this frame.
/// </summary>
/// <remarks>
/// Completion fires exactly once per hold. Without that latch, a progress meter that has
/// reached 1.0 keeps reporting "completed" on every subsequent frame the button is still
/// held, and the door opens and shuts sixty times a second.
/// </remarks>
public sealed class InteractionHold
{
    /// <summary>Creates one. The first kit object in a process prints the liveness marker.</summary>
    public InteractionHold() => KitLive.Announce();

    private object? _target;
    private float _elapsed;
    private bool _fired;

    /// <summary>Fraction of the required hold completed, 0 to 1.</summary>
    public float Progress { get; private set; }

    /// <summary>True once this hold has completed and until it is released or retargeted.</summary>
    public bool IsComplete => _fired;

    /// <summary>The thing currently being held, or null.</summary>
    public object? Target => _target;

    /// <summary>
    /// Advances one frame.
    /// </summary>
    /// <param name="target">
    /// What the interactor is aiming at, or null for nothing. Changing target resets progress:
    /// a hold is against one object, and carrying it across would let a player charge on an
    /// easy target and release on a hard one.
    /// </param>
    /// <param name="holding">Whether the interact button is down.</param>
    /// <param name="delta">Seconds since the last call.</param>
    /// <returns>True on the single frame the hold completes.</returns>
    public bool Advance(object? target, bool holding, double delta)
    {
        if (!ReferenceEquals(target, _target))
        {
            _target = target;
            Reset();
        }

        if (target is null || !holding)
        {
            Reset();
            return false;
        }

        if (_fired) return false;   // already completed; wait for a release

        var required = target is IInteractable { RequiresHold: true } interactable
            ? Math.Max(interactable.HoldDuration, 0f)
            : 0f;

        // A tap-style target completes immediately rather than needing a zero-length hold.
        if (required <= 0f)
        {
            Progress = 1f;
            _fired = true;
            return true;
        }

        _elapsed += (float)delta;
        Progress = Math.Clamp(_elapsed / required, 0f, 1f);
        if (Progress < 1f) return false;

        _fired = true;
        return true;
    }

    /// <summary>Clears progress without clearing the target.</summary>
    public void Reset()
    {
        _elapsed = 0f;
        Progress = 0f;
        _fired = false;
    }
}

/// <summary>Prompt text selection.</summary>
public static class PromptFormatter
{
    // The first use of any kit type prints the liveness marker.
    static PromptFormatter() => KitLive.Announce();

    /// <summary>
    /// The prompt to show for a target, or null when there is nothing to show — no target, or
    /// a disabled one. A disabled interactable shows no prompt at all rather than a greyed
    /// one, so a player is never invited to press a button that does nothing.
    /// </summary>
    public static string? For(IInteractable? target, string? holdSuffix = null)
    {
        if (target is null || target.Disabled) return null;
        if (!target.RequiresHold || string.IsNullOrEmpty(holdSuffix)) return target.Prompt;
        return $"{target.Prompt} {holdSuffix}";
    }
}
