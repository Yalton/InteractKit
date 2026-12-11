#nullable enable
namespace InteractKit;

/// <summary>
/// The host-side decision: may this interaction proceed?
/// </summary>
/// <remarks>
/// Pure. Every input is resolved by the caller, so the rules can be tested without a scene,
/// a peer, or a physics world — which matters, because these are the rules a cheating client
/// attacks first.
/// </remarks>
public sealed class InteractionGate
{
    /// <summary>Maximum interactor-to-target distance, in world units.</summary>
    public float Reach { get; }

    public InteractionGate(float reach = 4.5f)
    {
        KitLive.Announce();
        Reach = reach;
    }

    /// <summary>
    /// Evaluates one request. Returns <see cref="InteractionRejection.Accepted"/> or the first
    /// reason it failed.
    /// </summary>
    public InteractionRejection Evaluate(InteractionRequest request)
    {
        // Identity first, deliberately. A sender mismatch is the only rejection here that
        // indicates malice rather than circumstance, and it should be logged as itself rather
        // than masked by a reach failure that happened to trip first.
        if (request.SenderId != request.ClaimedPeerId) return InteractionRejection.SenderMismatch;

        if (!request.SessionAllowsInteraction) return InteractionRejection.WrongSessionState;
        if (!request.WithinRateLimit) return InteractionRejection.RateLimited;
        if (request.TargetDisabled) return InteractionRejection.Disabled;
        if (request.CooldownRemainingSeconds > 0f) return InteractionRejection.OnCooldown;

        // A caller that cannot locate the interactor's body passes float.MaxValue, so an
        // unresolvable interactor fails the reach check instead of skipping it.
        if (request.DistanceToTarget > Reach) return InteractionRejection.OutOfReach;

        if (!request.HasLineOfSight) return InteractionRejection.NoLineOfSight;

        return InteractionRejection.Accepted;
    }

    /// <summary>
    /// Convenience over <see cref="Evaluate"/> that also runs the target's own rule.
    /// </summary>
    public InteractionRejection Evaluate(InteractionRequest request, IInteractable? target)
    {
        var verdict = Evaluate(request);
        if (verdict != InteractionRejection.Accepted) return verdict;

        if (target is null) return InteractionRejection.Disabled;
        if (target.Disabled) return InteractionRejection.Disabled;

        return target.ValidateOnHost(request.SenderId)
            ? InteractionRejection.Accepted
            : InteractionRejection.RefusedByTarget;
    }

    /// <summary>
    /// Resolves the effective sender id for a request that may have originated on the host
    /// itself.
    /// </summary>
    /// <remarks>
    /// Godot reports a remote sender id of 0 when a method is invoked locally rather than
    /// arriving over the wire, which is what happens when the host interacts with something in
    /// its own world. Left uncoerced, that 0 fails every identity check and the host silently
    /// cannot use its own doors — a bug that only appears when someone hosts and plays at once.
    /// </remarks>
    public static long ResolveSenderId(long remoteSenderId, long ownUniqueId) =>
        remoteSenderId == 0 ? ownUniqueId : remoteSenderId;
}
