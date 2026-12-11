# InteractKit (Godot C# addon)

Host-validated world interaction for Godot 4 / C#: the server-side gate that
decides whether a player may use a thing, hold-to-interact progress, and prompt
selection.

Dependency-free, and Godot-free in fact — nothing here has `using Godot`.

## Files

| File | Role |
|------|------|
| `InteractionTypes.cs` | `InteractionRejection`, `InteractionRequest`, the `IInteractable` seam. |
| `InteractionGate.cs` | `InteractionGate` — the host's accept/refuse decision, and host-self id coercion. |
| `InteractionHold.cs` | `InteractionHold` (hold-to-interact progress) and `PromptFormatter`. |

No `Log.cs`: the only output is the one-time liveness marker. Rejections are returned, not printed — see below.

## The flow this supports

```
local peer presses Use
      ↓  your RPC
host  → InteractionGate.Evaluate(request, target)
      ↓  Accepted
host  → broadcast confirmed to every peer
      ↓
every peer applies the effect
```

The module owns the middle step only. Finding the target under the crosshair,
measuring the distance, casting for line of sight, sending the RPCs — that all
names your types and your scene, so it stays yours. Resolve those inputs, then
funnel every interaction path through `Evaluate` so the *rules* live in one place.

## Install

```bash
git submodule add git@repo.billbert.co:artifactory/InteractKit.git addons/InteractKit
```

Submodule only: do not copy or edit the kit's files. If you already committed the
folder inline, `git rm -r --cached addons/InteractKit` first; `git submodule add`
refuses a path that is already in the index.

## Wiring

No autoload and no setup step. Keep one `InteractionGate` on the host and run
every interaction request through it before acting:

```csharp
using Godot;
using InteractKit;

public partial class InteractionHost : Node
{
    private readonly InteractionGate _gate = new(reach: 4.5f);   // prints "[InteractKit] live" once

    public bool TryInteract(long senderId, Node3D? body, Node3D target)
    {
        var verdict = _gate.Evaluate(new InteractionRequest(
            SenderId: senderId,
            ClaimedPeerId: senderId,
            DistanceToTarget: body is null ? float.MaxValue : body.GlobalPosition.DistanceTo(target.GlobalPosition)));
        GD.Print($"interaction {verdict}");
        return verdict == InteractionRejection.Accepted;
    }
}
```

Running the game prints `[InteractKit] live` once, when the first kit object is
created or `PromptFormatter` is first used. The kit has no Godot dependency, so
it writes the marker with `System.Console.WriteLine`, which lands on the same
stdout as `GD.Print`.

## API

```csharp
using InteractKit;

// Once.
private readonly InteractionGate _gate = new(reach: 4.5f);

// On the host, inside your RPC handler.
var senderId = InteractionGate.ResolveSenderId(Multiplayer.GetRemoteSenderId(),
                                               Multiplayer.GetUniqueId());
var body = FindBody(senderId);

var verdict = _gate.Evaluate(new InteractionRequest(
    SenderId: senderId,
    ClaimedPeerId: claimedPeerId,
    // No body found -> MaxValue -> the reach check fails. Never skip it.
    DistanceToTarget: body is null ? float.MaxValue
                                   : body.GlobalPosition.DistanceTo(target.GlobalPosition),
    HasLineOfSight: CastForLineOfSight(body, target),
    TargetDisabled: target.Disabled,
    CooldownRemainingSeconds: target.Cooldown,
    WithinRateLimit: _limiter.Allow(senderId, "interact", 12, 1000),
    SessionAllowsInteraction: Session.State == SessionState.Playing),
    target);

if (verdict != InteractionRejection.Accepted) { LogRefusal(verdict, senderId); return; }
BroadcastConfirmed(targetPath);
```

Client-side, per frame:

```csharp
var target = ResolveFromRaycast(hit);              // yours
Prompt.Text = PromptFormatter.For(target, "[hold]") ?? "";

if (_hold.Advance(target, Input.IsActionPressed("interact"), delta))
    RequestInteract(target);                        // the hold completed this frame
ProgressBar.Value = _hold.Progress;
```

## Design notes

**Identity is checked first, on purpose.** A sender claiming to act for another
peer is the only rejection here that indicates malice rather than circumstance.
Checking it before reach means a spoof attempt is reported as
`SenderMismatch` rather than masked by an `OutOfReach` that happened to trip
first — which is the difference between noticing an attack and not.

**The reach check must fail closed.** When you cannot resolve the interactor's
body, pass `float.MaxValue`. The source system did exactly this and commented on
it; the alternative — skipping the check when the body is missing — is a hole
that opens precisely when something is already wrong.

**Host-self id coercion is not optional.** Godot reports a remote sender id of 0
when a method is invoked locally rather than arriving over the wire, which is
what happens when the host uses something in its own world. Left uncoerced, that
0 fails every identity check and *the host cannot open its own doors* — a bug
that only appears when someone hosts and plays at the same time.
`ResolveSenderId` exists for that one line.

**Rejections are returned, not logged.** The module has no opinion about your
logging, and a refusal that is normal in one game (`OnCooldown`) is worth an
alert in another (`SenderMismatch`). You decide which is which.

**Hold completion latches.** `Advance` returns true on exactly one frame. Without
the latch, a progress meter sitting at 1.0 keeps reporting completion every frame
the button stays down, and the door opens and shuts sixty times a second.

**Changing target resets the hold.** A hold is against one object. Carrying
progress across would let a player charge on an easy target and release on a hard
one.

**A disabled target shows no prompt at all**, rather than a greyed one — a player
should never be invited to press a button that does nothing.

## Porting caveats

This unifies **three separate implementations** you had written:

| Source | What it contributed |
|---|---|
| `TerryLingers/scripts/managers/InteractionManager.cs` + `scripts/interaction/` | The request → validate → broadcast round trip, the `Interactable` contract, host-self id coercion, fail-closed reach. |
| `BrutalArena/Scripts/Interaction/` (identical in `3DMultiplayerTemplate`) | Rate limiting, line-of-sight, session-state gating. |
| `Astracide/Scripts/Environment/Interactions/BaseInteractable.cs` | Hold duration, cooldown, the hold/tap prompt split. |
| `KitLive.cs` | Prints the `[InteractKit] live` marker once per process. |

- **Every manager was left behind.** All three are `Node` autoloads whose bodies
  are RPC plumbing and scene lookups — `NetworkedManagerBase`, `FirstPersonController`,
  `NetworkPlayer`, `NetworkPhysicsObject`, `PhysicsPropManager`, `SessionManager`,
  `RpcSecurity`, `DebugLogger`, `GameConstants`. What survived is the decision each
  one made in the middle.
- **`Interactable : Node3D` → the `IInteractable` interface.** The source base
  class tagged its parent into a group in `_Ready` and called a manager singleton
  from `RequestInteract`. Neither survives a move between projects.
- **Astracide's `InteractionComponent`/`BaseInteractable` contributed vocabulary,
  not code.** Its `_Process` cooldown tick, `AudioStreamPlayer3D` auto-creation,
  `InteractionStarted`/`Completed`/`Cancelled` signals and `CurrentInteractor`
  field are all node behaviour. `CooldownTime` and `RequiresHold`/`HoldDuration`
  are the parts that were really rules.
- **The rate limiter is not included.** `BrutalArena`'s copy is the same one
  `RpcGuardKit` already ships; `InteractionRequest` takes a `WithinRateLimit`
  bool so you can use whichever you have without this module depending on either.
- **Line of sight is a bool, not a cast.** The check needs a physics world and an
  exclusion list of the interactor's own colliders. Do it yourself and pass the
  answer.
- **`InteractionTargeting.Resolve` was left behind** — resolving a raycast collider
  to an interactable is four lines of group-membership and child-scanning against
  your node types, and it differs between all three sources.

**Worth knowing:** BrutalArena's manager also dropped every physics prop held by a
departing peer on `PeerDisconnected`, because otherwise `HeldByPeer` stays set to a
dead id forever, gravity stays off, and every future grabber is refused. That is
real and this module does not cover it — it is ownership lifecycle, not
interaction. If your interactables can be *held*, you need the equivalent.

## Provenance

Extracted from three implementations across `TerryLingers`, `BrutalArena` /
`3DMultiplayerTemplate` and `Astracide`. The catalog listed this as B5 and noted
`CATALOG.md`'s rank-22 row only knew about one of the three. Reading all three
together is what produced the gate's check order: no single one of them had all
of identity coercion, fail-closed reach, rate limiting and session state.
