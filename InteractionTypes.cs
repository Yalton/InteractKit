namespace InteractKit;

/// <summary>Why an interaction request was accepted or refused.</summary>
public enum InteractionRejection
{
    Accepted = 0,

    /// <summary>The target is switched off. Not an attack — a door that is currently locked.</summary>
    Disabled = 1,

    /// <summary>The target is still cooling down from its last use.</summary>
    OnCooldown = 2,

    /// <summary>The interactor is too far away.</summary>
    OutOfReach = 3,

    /// <summary>Geometry between the interactor and the target — reaching through a wall.</summary>
    NoLineOfSight = 4,

    /// <summary>
    /// The sender claimed to be acting as a different peer. A spoof attempt, or a bug that
    /// would look exactly like one — log it either way.
    /// </summary>
    SenderMismatch = 5,

    /// <summary>The sender is sending faster than allowed.</summary>
    RateLimited = 6,

    /// <summary>The session is not in a state where interaction is legal.</summary>
    WrongSessionState = 7,

    /// <summary>The target's own rule refused. See <see cref="IInteractable.ValidateOnHost"/>.</summary>
    RefusedByTarget = 8,
}

/// <summary>
/// What the host knows about one interaction request at validation time.
/// </summary>
/// <remarks>
/// Every field is resolved by the caller before this reaches the gate, because every one of
/// them needs the scene tree. That is the split that makes the rules testable: looking things
/// up is host work, deciding is not.
/// </remarks>
/// <param name="SenderId">Who actually sent the message, per the multiplayer layer.</param>
/// <param name="ClaimedPeerId">Who the message says it is acting for.</param>
/// <param name="DistanceToTarget">
/// Interactor to target, in world units. Pass <see cref="float.MaxValue"/> when the
/// interactor's body cannot be found — the check must fail closed, never open.
/// </param>
/// <param name="HasLineOfSight">False if geometry blocks the path.</param>
/// <param name="TargetDisabled">The target's own enabled flag.</param>
/// <param name="CooldownRemainingSeconds">Seconds until the target may be used again.</param>
/// <param name="WithinRateLimit">Whether the sender is inside their allowance.</param>
/// <param name="SessionAllowsInteraction">Whether the session state permits interaction at all.</param>
public readonly record struct InteractionRequest(
    long SenderId,
    long ClaimedPeerId,
    float DistanceToTarget,
    bool HasLineOfSight = true,
    bool TargetDisabled = false,
    float CooldownRemainingSeconds = 0f,
    bool WithinRateLimit = true,
    bool SessionAllowsInteraction = true);

/// <summary>
/// What the host validates before letting an interaction through.
/// </summary>
/// <remarks>
/// The order matters and is deliberate: identity first, because a sender mismatch is the only
/// rejection that indicates malice rather than circumstance and you want it logged as itself
/// rather than masked by a reach failure that happens to trip first.
/// </remarks>
public interface IInteractable
{
    /// <summary>Text shown when the interactor is looking at this.</summary>
    string Prompt { get; }

    /// <summary>Switched off — no prompt, no interaction.</summary>
    bool Disabled { get; }

    /// <summary>True if this needs the button held rather than tapped.</summary>
    bool RequiresHold { get; }

    /// <summary>Seconds of hold required when <see cref="RequiresHold"/> is set.</summary>
    float HoldDuration { get; }

    /// <summary>
    /// Host-only per-target rule, run after the gate's generic checks pass. Override for
    /// role, phase or ownership rules. Return true to allow.
    /// </summary>
    bool ValidateOnHost(long senderId);
}
