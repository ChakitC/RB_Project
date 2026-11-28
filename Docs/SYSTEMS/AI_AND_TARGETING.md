# AI And Targeting
## Owner Context in Behavior Trees

Declare a Graph-scoped `SharedVariable<CharacteContext>` named `Ctx`, default null.
Bind every owner-consuming custom Task's `context` field to this variable, including
Tasks nested in Stacked Action/Conditional. A repeating graph begins with:

```text
Repeater
  Sequence
    InitializeAIContext -> Ctx
    Existing AI behavior
```

`InitializeAIContext` alone discovers the owner through
`CharacterContextModuleLookup.ResolveContext` and prepares its common references.
It caches the owner and `LifeGeneration`: ordinary repeats and pause/resume keep
the prepared owner; full restart and a pooled new life prepare it again. Missing
owner or invalid binding clears the output, fails the branch, and logs one error
per initializer instance. Initialization does not require navigation, shooting,
or skill modules that a particular actor does not use.

Consumers validate with `AIContextBinding.Read` without owner hierarchy lookup.
Missing Ctx or a required module returns Failure. Target/player/point lookups keep
their separate meanings. Common owner peers come from `ctx.stateHub`,
`NavigationAgent`, `MovementMotor`, `WeaponSystem`, `SkillManager`, `AITargetSensor`,
`AgentMoveDriver` and `AimAxisDriver`; Enemy SpecialShootPoints and Ally
InterruptionController remain subtype references. Formation Tasks also bind their
`InCombat` field directly, rather than finding a BehaviorTree/container at runtime.

Consumer Awake/tree-start callbacks tolerate an unset Ctx. Sensor and life-state
events attach after Ctx is available and rebind without duplicates when peers
change. Actions retain their execution context, modules and generation for cleanup;
a previous pooled lifetime cannot stop fire or restore navigation on a new one.
`CanAct` creates/reset CombatState on first valid activation after tree start or
life change; ordinary conditional evaluation does not replace the state.

Use exposed Graph variables for nested Subtree references. Add the native variable
override from the child's `Ctx` to the parent's Graph `Ctx`; do not move Ctx to
GameObject/Scene/Project scope. Each actor referencing one Subtree asset still has
its own runtime context. See [Opsive scope](https://opsive.com/support/documentation/behavior-designer-pro/variables/scope/)
and [Subtree overrides](https://opsive.com/support/documentation/behavior-designer-pro/subtrees/).

**Tools > RB > AI > Migrate Owner Context** explicitly migrates Subtrees, inline
prefab trees and scene trees, preserving existing nodes/GUIDs and behavior settings.
**Validate Owner Context** checks declaration type/scope, consumer bindings and
paths that can run consumers before initialization. Reopen after saving and verify
the same node count, GUIDs and bindings; the installed Opsive IGraph setter needs
an array whose runtime type is `ITreeLogicNode[]`.

Keep the initializer to the **left** of its sibling behavior. Graph Designer uses
horizontal placement to update sibling execution order during editing/saving; an
initializer to the right can run after CanAct, leaving Ctx null and failing the
autonomy branch. Migration now repairs an existing initialization Sequence without
rebuilding its behavior nodes, and validation rejects unsafe horizontal placement.

This order also applies to the legacy `Aires_Behavior` and `AllyAI` graphs. Their
non-combat follow branch starts when the planar player distance exceeds the Graph
`followMax` (currently 5), then follows the party formation slot. A nearby idle ally
is expected; a distant ally with null Ctx must have its initialization order
repaired and saved outside Play Mode before restarting the runtime tree.

Defensive Parry can expose several authored windows per skill request. Incoming
threat selection still uses the current attack direction/range and safe placement;
only the active, unconsumed window is actionable. Damage rejection is scoped to
that window's hitbox steps and victim life, so a previous hit does not disable all
later guard opportunities. Physical guards expire with their accepted window.
Continue Skill outcomes release approach control back to the original skill and
suppress only the selected steps; Interrupt Skill outcomes retain the full cancel
and enemy knockback. Defender recovery must finish before another reservation.

AI targeting is based on target identity, target state, target scoring, and
memory. Common identity should come from `CharacteContext.TargetIdentity`.

## Main Files

- `Assets\Scripts\AI\Ai Taget And Sensor\IAITargetable.cs`
- `Assets\Scripts\AI\Ai Taget And Sensor\AITargetInfo.cs`
- `Assets\Scripts\AI\Ai Taget And Sensor\AITargetSensor.cs`
- `Assets\Scripts\AI\Ai Taget And Sensor\AITargetingProfileDef.cs`
- `Assets\Scripts\AI\Ally Context Scripts\AllyContext.cs`
- `Assets\Scripts\AI\Ally Context Scripts\AgentMoveDriver.cs`
- `Assets\Scripts\Enemy\EnemyContext.cs`
- `Assets\Scripts\AI\ChainAttack`
- `Assets\Scripts\AI\Helper Proc`

## Skill activation zones

Use `IsTargetInSkillZone` with the graph's `Ctx` binding. It evaluates the standing
point of the sensor's current eligible target against the pre-cast box on the
skill currently assigned to its Slot Index. Missing body binding, invalid target
life, empty slot, disabled or invalid zone return Failure. Each reevaluation uses
the current slot and sensor snapshot. Other actors inside the volume do not count.

Place the zone check after any wait or turn, immediately before `SkillReady`
and `TryCastSkillFromSlot`, all with the same Slot Index. Add
`IsCurrentTargetVisible` where the attack requires sight. Use a Sequence with
no conditional abort for the cast so leaving the box does not interrupt playback.
The two example prefabs under `Assets/Tests/SkillActivationZone` use separate
test trees. Rector casts slot 0. XGRH01 checks slots 1 (left stomp), 0 (scythe),
2 (XGRH01_Action.b.r), and 3 (XGRH01_Action.b.l) in that order, then waits
briefly if no branch can start.

## Skill Readiness Condition

`SkillReady` is a Behavior Designer conditional node. Set its `Slot Index`
to the same value as the associated `TryCastSkillFromSlot` node. It resolves
the owning `CharacteContext` and checks `ctx.SkillManager.CanStartCastSlot`.
It returns `Success` when that slot can start a cast, otherwise `Failure`,
including when the context or skill manager is missing. It does not start
a cast or spend skill resources.

In the `TryCastSkillFromSlot` inspector, **สกิล** displays the slot number and
the preview actor's skill. Stacked graph nodes show the same slot and skill
unless their contained task has a custom name. For standalone subtrees, select
**ตัวละครตัวอย่าง** to preview another loadout. When the owner is known the
picker is under **ข้อมูลกราฟ**. Without a preview you can still enter a slot number.
Edit Mode shows the authored default loadout and Play Mode shows the live slots.

**เป้าหมาย** defaults to the sensor's current target. Pick a graph target to use
that actor instead. **ใช้ผลการเล็ง** can require the target recorded by
`FaceSkillTarget`. **เมื่อเริ่มร่าย** determines what happens when the cast is
accepted. Choose **ไม่เปลี่ยนเงื่อนไข**, **ตั้ง** or **ล้าง**. XGRH01's stomp sets
`Basic Required After Stomp`, and its three basic attacks clear that variable.

Place it after the range condition and before the casting `ParallelSelector`
in a `Sequence`. If the cast is wrapped in `ReturnSuccess` to stop a parallel
rotation task, keep `SkillReady` outside that decorator so an unavailable
skill fails the sequence and lets the parent selector try its next branch.
Readiness is a pre-cast check, not a guarantee that the cast will succeed.
Avoid a Self conditional abort on this readiness gate during casting: casting
can itself make the slot unavailable and cause the branch to abort.

## Target Identity

`AITargetIdentity` values:

- `Auto`
- `Generic`
- `Player`
- `Companion`
- `Enemy`
- `Neutral`

`AITargetInfo` resolves identity in this order:

1. explicit `targetIdentity`, when not `Auto`
2. legacy `targetRole` values for player/companion
3. parent `CharacteContext.TargetIdentity`
4. `Generic`

Common code should use `ctx.TargetIdentity` or `IAITargetable.TargetIdentity`
instead of hard-coded context subtype checks.

`FieldAllyMember.ActorRole` is only a chain registry and sequence-selection
key. Player- or companion-specific behavior must use the member's
`CharacteContext.TargetIdentity`.

## Target Info

`AITargetInfo` implements `IAITargetable` and exposes:

- aim point and chain attack point
- alive state
- targetable state
- team id
- target identity
- combat role
- base target priority
- threat multiplier

When `aimPoint` is not assigned in the Inspector, `AITargetInfo` searches the
character hierarchy for a transform named `spine_02.x` and uses it as the aim
point. If that bone is unavailable, it falls back to the `AITargetInfo`
transform. An explicitly assigned `aimPoint` always takes priority.

It also supports untargetable tokens. Systems can acquire and release tokens
without fighting over one boolean field.

## Player Soft Target

`PlayerTargetingController` is the only shared enemy selector for player commands.
It enumerates `CharacterContextRegistry.ActiveContexts` rather than
colliders, keeps only active living hostile `CharacteContext` actors, and commits at most one
`CurrentTarget` after Cinemachine finishes updating the gameplay camera. Repeated reads through
`CurrentTarget` or `TryGetTarget` validate the committed actor but never scan or retarget.

Without active `WeaponSystem.IsAiming`, selection picks the nearest eligible enemy
by 3D distance between context positions, regardless of screen position, using LOS
from the player's scoring point. A closer enemy wins on the next commit; equal
distances keep the current target. With right-mouse Aim accepted, selection uses
distance from the centre reticle in screen pixels divided by screen height, with
camera LOS; world distance is a range gate and tie-break in that mode.
The authored defaults are 30 m maximum range,
0.15 acquire radius, 0.18 release radius, 0.015 switch advantage, and 0.10 seconds of unscaled
switch stability (screen hysteresis/delay apply only while aiming). LOS uses a
non-alloc raycast and fails closed if its buffer fills. Gameplay pause/menu/cinematic
input gates hide selection. An active melee combo retains its original target
across all Actions and skips both selection modes until completion/interruption;
losing that actor leaves the combo targetless rather than choosing another enemy.
Outside melee, input suppression clears selection. Normal projectile direction continues to use
`PlayerContext.aimTarget` and is not magnetized toward `CurrentTarget`.

`PlayerTargetIndicatorView` listens to the same post-camera commit and renders one non-raycastable
uGUI arrow above the selected actor's cached live bounds. Manual ChainReady, Guaranteed
Interruption, melee facing, and player PrefabHitbox facing consume this shared target. If their own
range/window/layer rule fails, they fail or use their documented camera-forward fallback; they do
not choose a second enemy.

## Target Sensor

`AITargetSensor` coordinates actor bindings, scan timing and committed snapshots.
Its plain C# collaborators are `AITargetPerception` (registry discovery and LOS),
`AITargetSelector` (scores and selection policy), and `AITargetMemory` (retained
selection, last-seen observations and decaying threat).

Discovery reads `CharacterContextRegistry.ActiveContexts`, measures radius from
context positions, and checks `CharacterFactionUtility.AreHostile` before the
actor root layer mask. Optional team-ID filtering is an additional restriction.
Colliders are only used for sight obstruction: colliderless actors are discoverable,
there is no 64-actor limit, and props/standalone `IAITargetable` objects are excluded.
`maxHits` remains serialized for compatibility and no longer caps discovery.

`AITargetHandle` captures the context and its `LifeGeneration`. Inactive, disabled,
dead, downed, untargetable and recycled actors cannot retain selection or threat.
Context unregister immediately invalidates the old life. Disabling the sensor clears
its targeting and threat memory; reenabling schedules a fresh scan. Actor ownership
is determined by context identity, not a shared scene/container Transform root.

`Snapshot` is one immutable `AITargetSnapshot`. It includes current, best-visible
and last-seen handles, the aim position, real LOS, current visibility, distances,
last-seen position/time and selection reason (`None`, `Score`, `Memory`, `Taunt`).
Consumers read one snapshot per evaluation. `CurrentTargetContext` exposes the
actor; legacy Transform properties/events still return `TargetInfo.transform`
when assigned. All snapshot/debug fields are committed before either change event.
Reentrant scan requests get one deferred pass, then continue on the next Update.

Normal acquisition requires range, authored FOV and LOS. A lost target is retained
for the profile grace period at its last observed position. Only actual visible
observations update last-seen data. `VisibleTarget` is the highest-scoring visible
candidate, which can differ from the retained target during the lock period.
`HasLineOfSight` is real geometric LOS to the selected target, including Taunt;
turning off acquisition's LOS requirement does not fabricate a clear firing path.

Taunt takes precedence over scores and retarget locks, including outside the
ordinary radius/FOV. It never fabricates LOS. The aim driver follows the taunter's
known aim position separately from last-seen memory; firing/cast guards that require
LOS still reject an occluded taunter. `tauntScoreBonus` remains serialized for
compatibility, but a valid Taunt no longer competes numerically with other scores.

The scan clock accumulates unscaled elapsed time multiplied by world slow only
when `ctx.UsesWorldSlow` is true. Pause stops this clock; hit-lag does not. Status
lifetimes remain on the existing owner-local status clock. Scoring values,
hysteresis and ordinary retarget timing retain their existing profile settings.

`AITargetSensor.ResolveFor` resolves within the owning context, honors explicit
Ally/Summon bindings and rejects ambiguous unbound sensors. Authoring validation
is available at **Tools > RB > AI > Validate Target Sensors**. See the sensor
section of `PREFABS_AND_AUTHORING.md` for masks and prefab requirements.

## Taunt resolution

Taunt state lives entirely in status effects on the character's own
`StatusEffectController`. The sensor holds **no** taunt `StatusEffectDef` of its own and never
applies the status itself: `TauntSkillPayloadDef.tauntStatus` is authored on the skill, and
`TauntSkillRuntime` applies that spec to each target and then calls
`AITargetSensor.OnTauntApplied(casterRoot)` so the sensor re-resolves, re-registers threat,
force-scans, and clears the aim-target override.

Any `StatusEffectDef` tagged `StatusEffectTags.Taunt` ("Taunt") counts as a taunt — there can be
several Taunt Defs with different VFX or modifiers, and they still compete as one taunt state.
`TauntSkillPayloadDef` validation errors if its Def is missing the tag, has `separatePerSource`
off, or does not use `StackMode.RefreshDuration`.

`UpdateTauntState` re-derives the taunter from scratch on every resolve / cache invalidation:

- **Latest wins.** Each `StatusEffectInstance` carries a monotonic `ApplicationSequence`; the
  tagged instance with the highest sequence wins. Re-applying an existing instance bumps its
  sequence (`MarkReapplied`), so a refresh counts as the newest taunt. List order is never used.
- **Fallback on expiry.** When the newest taunt expires, the next-highest still-active tagged
  instance takes over.
- **Same caster refreshes.** Re-taunting from the same source refreshes that source's instance
  (`StackMode.RefreshDuration`).
- **Different casters keep separate instances** via `separatePerSource`, which is what makes the
  fallback above possible.
- **Dead or unresolvable sources are skipped.** If `instance.Source` was destroyed or does not
  resolve to a valid tracked `CharacteContext`, the sensor moves on to the next instance.

Taunt duration comes from the skill (`fallbackDuration`) unless the application overrides it, so it
ticks in the taunted actor's own **owner-local status clock** (`StatusEffectController.Tick`) rather
than the sensor's HitLag-immune owner-aware scan clock. The status clock
follows `WorldDeltaTime` for actors under world slow and `Time.deltaTime` for actors holding a
world-slow exemption, so a taunt on a slowed enemy drains slowly while HitLag and pause freeze it
either way. See **Status duration and tick time semantics** in `SKILL_SYSTEM.md`.

### Who can be taunted

Faction is checked **first**, before the LayerMask, the range check, and the line-of-sight
raycast. `CharacterFactionUtility.AreHostile(caster, target)` is the single shared team rule —
`BarrierFactionUtility` is now a thin wrapper over it, so barriers and taunt cannot drift apart on
who counts as an enemy. `Auto`, `Generic`, `Neutral`, and same-side actors are never taunted, no
matter what the LayerMask includes. The mask stays as a **secondary** filter so an author can still
narrow a taunt further; it is not the faction rule and no serialized relation policy was added.

Then the sensor is asked first: `AITargetSensor.CanAcceptTaunt(casterRoot)` is a non-mutating
preflight of the same checks `OnTauntApplied` performs. If the sensor could never track this
caster, the taunt status is not applied at all — otherwise it would sit on an enemy that keeps
ignoring it. Conditional follow-up statuses (`ConditionalStatusRoute`) only fire when the Taunt
status was applied **and** `OnTauntApplied` accepted the source, so an upgrade cannot pay off a
taunt that never happened.

`TauntSkillRuntime` discovers targets through active `CharacteContext` instances and checks range
from the context transform; physics is used only for the layer filter and the optional
line-of-sight raycast. The caster's own context comes from `SkillCastContext.CasterContext`, and
each target's `StatusEffectController` through `CharacterContextModuleLookup`, so prefabs that keep
the controller on a child branch are handled the same as those that keep it on the root.

`AITargetingProfileDef` can override scoring and policy values. Local sensor
fields are fallback settings when no profile is assigned.

`HasEnemyFromSensor` uses the sensor's retained `CurrentTarget`, not only the
currently visible target. A brief field-of-view or line-of-sight interruption
therefore keeps the behavior tree in combat until the targeting profile's grace
period expires. Invalid, untargetable, or dead targets are still cleared
immediately.

## Ally Context And Movement

### Face target before casting a skill

Use `AiFaceTarget` (`Assets/Scripts/AI/Ally TEST Scripts/AiFaceTarget.cs`) in a
Sequence: select target -> `AiFaceTarget` -> skill task. Bind `target` to the same
shared GameObject variable consumed by the skill. It reads that variable each
update; it does not independently select a target from the sensor.

The task returns `Running` while turning and `Success` once the remaining angle
is within `angleTolerance` (default 3 degrees), including when already facing
the target. Coincident positions also succeed because there is no direction to
correct. Missing target/context/StateHub, blocked `CanRotate()`, or a nonpositive
`rotateSpeed` while still misaligned return `Failure`, preventing the next skill
task in the Sequence from running.

`rotateSpeed` defaults to 720 degrees/second; `ignoreYAxis` defaults to true.
`rotateRoot` optionally selects a model/pivot; otherwise the task transform rotates.
Rotation uses the owner's `UsesWorldSlow` clock. Optional NavMesh stopping and
auto-rotation suppression default to enabled and restore their previous settings
on task completion/abort (stopping requires an active agent on a NavMesh).
The following skill task owns movement/facing during its cast; this task does not
keep tracking after success. Existing `AiRotateToTarget` retains continuous tracking.

`AllyContext` adds:

- `AITargetSensor`
- `NavMeshAgent`
- `AgentMoveDriver`

`AgentMoveDriver` drives stable move animation state from `NavMeshAgent`
movement and writes normalized speed plus local direction into `StateHub`.
`CharacterAnimDriver` forwards that intent to `CharacterAnimBrain` during
`LateUpdate`.

It also supports companion separation from the player by resolving the player
through `CharacteContext.TargetIdentity == Player`.

### Agent Transform Suspension

`NavMeshAgent.updatePosition` makes the agent rewrite the transform from its own
NavMesh-projected position every frame. Any system that needs to drive the actor
directly — root motion, knockback, or an airborne launch — must take the agent off
transform duty first, or its motion is silently erased on the next frame. Syncing
`agent.nextPosition` alone is not sufficient.

`CharacterMovementMotor.AcquireAgentSuspension(agent, position, rotation)` /
`ReleaseAgentSuspension(token, resumeAutonomy)` own the shared agent baseline.
Root motion, knockback, airborne movement and defensive approach each hold a
token. Position and rotation are restored when their last owner releases; navigation
remains stopped until all tokens end. Separation's timed pause takes a stop-only
token. Knockback's request to resume normal autonomy waits until all owners finish.

`AgentMoveDriver.AcquireAgentTransformSuspendToken()` and its release method remain
public forwarding APIs. `IsAgentTransformSuspended` reads the shared motor, and
companion separation skips itself while another system holds the transform.
Each token retains the agent it captured, so a model rebind restores the previous
agent. Off-mesh/disabled stop restoration remains pending until the agent becomes
available; actor disable releases tokens, and stale releases cannot cancel new ones.

`CharacterVerticalMotor` uses these tokens for its airborne window and re-`Warp`s
the agent on landing, since an actor launched over a ledge can come down somewhere
the agent has no valid mesh position for. See
`Docs/PREFABS_AND_AUTHORING.md` for the authoring side.

### Ally Burst Shooting

`Assets\Scripts\AI\Ally TEST Scripts\AiShoot.cs` owns the firing portion of
the ally combat loop. It uses the graph-provided target together with the
ally's `AITargetSensor`; it does not perform another target scan.

Before firing, the task requires the target to remain alive and targetable,
inside the configured planar `minFireRange` / `maxFireRange`, and in line of
sight when `requireLineOfSight` is enabled. When `faceTarget` is enabled, the
ally turns toward the target's `IAITargetable.AimPoint` and does not start the
burst until it is within `aimToleranceDegrees`. The configured `fireDuration`
therefore measures actual firing time rather than including the initial turn.

A blocked firing solution stops held fire immediately. If the solution does
not recover within `fireSolutionLossTimeout`, the task returns failure so the
Behavior Tree can choose a movement or reposition branch. Losing the target
uses `returnSuccessWhenTargetLost`. Normal completion fires for
`fireDuration`, waits for `waitDuration`, then returns success so the combat
tree can evaluate the target and position again.

The task restores the `NavMeshAgent.updateRotation` value and cancels held
fire on every normal or aborted exit. Its timers use world time for actors
whose context has `UsesWorldSlow` enabled.

### Party Formation

`PartyFormationController` on the Player owns the out-of-combat companion
layout. Formation identity comes from `CharacterContextPartyLoader.PartyIndex`,
not `FieldAllyMember.ActorRole`:

| Party index | Triangle slot | Single-file slot |
| ---: | --- | --- |
| 1 | rear-left `(-1.5, 0, -1.8)` | `(0, 0, -1.8)` |
| 2 | rear-right `(1.5, 0, -1.8)` | `(0, 0, -3.2)` |
| 3 | rear-center `(0, 0, -3.2)` | `(0, 0, -4.6)` |

The layout follows the Player's planar movement heading and retains the last
heading while the Player is stationary. It samples the desired slots at 10 Hz.
If the triangle is blocked for 0.5 seconds it collapses into a single file; the
triangle must remain clear for 1.5 seconds before it expands again.

`Aires_Behavior` and `AllyAI` use an explicit formation Selector: `WarpToFormation`
first, then `MoveToFormationSlotNavMesh` (displayed as FollowFormation). Both bind
`Ctx`, `player`, `InCombat`, and the graph-scoped `FormationFollowState`. State is
created per tree/actor life, reset on a fresh tree start, and retained across pause.
Follow only navigates; when distance or invalid-path time requires catch-up it
records the reason and fails, handing the next traversal to Warp. Warp returns
Failure when unnecessary, Running during playback, and Success after arrival.
The existing `MoveToPlayerOffsetNavMesh` and `RandomMoveAroundPlayerNavMesh`
retain compatibility formation behavior through the same warp runtime; their
offset/random fallback remains available without a formation controller.
Formation movement starts outside 1.25 m, stops inside 0.6 m, and throttles
destination changes instead of recalculating a path every frame.

Formation movement yields to combat, active skill/root-motion playback,
reserved or busy sequence actors, interruption, knockback, stun, down, and
death. A companion more than 15 m from its slot, or without a complete path for
2 seconds, may warp to a sampled slot only when none of those higher-priority
states is active. Catch-up warp reuses the Chain Attack utility animation
channel: the companion plays Utility Warp Out at its old position, moves to the
sampled formation slot at the animation cast moment, then plays Utility Warp In
before formation control resumes. The formation runtime holds a Field Ally
reservation throughout the transition and cancels cleanly if combat or another
higher-priority state begins. If either utility animation cannot start, the
runtime falls back to the existing safe instant warp so the companion cannot
remain stranded away from the party.

Warp start admission requires a free actor. Continuation validates the captured
context life, module bindings, reservation owner, and utility playback request;
it does **not** recheck ordinary `CanMove()`, which its own protected playback
deliberately denies. Combat, stun, external control locks, knockback, life changes,
skills, interruption, cinematics, and ownership loss still abort. A stop-only
MovementMotor token holds navigation through Warp Out/In. Cleanup cancels only
the owned request and releases only owned tokens/reservations; old-life callbacks
cannot modify a reused actor. Animation commands go through AnimDriver.

Missing events are bounded by the clip duration plus the Brain's watchdog grace.
Both watchdogs spend clamped animation delta rather than unscaled WorldTime, so
render hitches cannot expire a clip before it advances. Timeout is checked after
the exhausted frame has had an animation-evaluation opportunity; a stalled graph
still times out. No render-scale reduction or longer authored grace is needed.
Failures set a 0.5-second retry cooldown; cooldown and invalid-path elapsed time
respect the actor's world-slow policy and stop during global pause. LastFailure
on graph state records cancellation/timeout diagnostics. Normal catch-up keeps
the existing 15 m distance and 2-second invalid-path thresholds. Destinations are
sampled again before teleport. Graph migration is the explicit, idempotent
`Tools/RB/AI/Split Companion Follow and Warp` command; it preserves graph asset
GUIDs and unrelated combat nodes.

## Enemy Context

`EnemyContext` adds:

- enemy collider
- `AgentMoveDriver`
- `NavMeshAgent`
- `EnemyDropper`
- animator
- forced infinite reserve ammo flag

Enemy world-slow behavior is handled through `ctx.UsesWorldSlow` and the enemy
context's own world-slow application. Common systems should not branch on
`EnemyContext` unless they need enemy-only fields.

## Root Motion Trajectory Placement

All character relocation now has a central placement boundary under
`Assets/Scripts/Combat/Placement`. `CharacterPlacementRequest` carries the
actor footprint, target-anchor snapshot, candidate poses, collision masks,
root-motion policy, and optional reservation owner. `CharacterPlacementResolver`
evaluates static or sampled trajectories with deterministic lexicographic
scoring: wall penetration, actor penetration, collision sample count, preferred
angle, NavMesh snap distance, then authored candidate order. The resolver uses
the existing character-position collider first and does not include arms,
weapons, or skinned meshes in the placement footprint.

When every candidate intersects something, the resolver still returns the
least-penetrating valid candidate instead of treating collision as an automatic
failure. Detailed penetration is sampled across swept motion, and rotation-only
segments receive intermediate footprint checks as well; segments that translate
and rotate use the same interpolated pose sweep. Summon placement holds a
transient registry reservation only while its spawn batch commits, syncs the
new colliders, and then releases it so the live collider becomes authoritative.

`ChainAttackTeleportUtility`, `TargetedSkillPlacementResolver`, and
`SummonPlacementResolver` keep their feature-specific public contracts while
building requests directly for the central resolver. Shared footprint
conversion, null-safe anchor snapshots, and resolver defaults live in the
placement module; legacy pose-validator callbacks remain supported because
those callbacks intentionally mutate the actor while probing a candidate.
Existing profile fields and public methods remain valid; no migration of
serialized assets is required.

Chain Attack and Guaranteed Interruption share placement code under
`Assets\Scripts\AI\TargetedSkillPlacement`. Their execution lifecycles remain
separate. Placement is represented by one immutable
`TargetedSkillPlacementResult` containing the mode, start pose, expected impact
pose, accepted yaw, and failure reason.

The target pose is sampled once before the attack animation starts. The result
is retained for the whole execution; target movement after that point does not
re-snap or re-resolve the actor.

Chain actor visibility is driven through `CharacterVisibilityController`. A
teleport conceals the actor immediately before the pose snap, then the active
Chain animation fades it in. Exit modes that return, warp, or deactivate the
actor schedule their fade-out from the request-scoped Chain playback timing so
the fade finishes near the end of that animation. Starting another playback,
teleporting, interrupting, or disabling the actor cancels the old schedule, so
a stale Chain request cannot hide a later animation.

The Helper role runs its follow-up through the skill playback channel rather
than `FieldAllyTransitionController`. Both owners use
`CharacterPlaybackAutoHideSchedule` for the request-scoped visibility timing,
while each owner resolves the correct animation channel: Chain for field allies
and Skill for the Helper. If an unscaled fade finishes during slowed gameplay,
the hidden Helper remains active until that request completes; only then may the
manager deactivate it.

The resolver samples the attack clip through a hidden clone of the active
Animator rig and a manual `PlayableGraph` at approximately 30 Hz. Accumulated
planar `Animator.deltaPosition` and yaw are cached by clip and Avatar. When a
Chain Attack begins from Utility Warp-Out, the remaining Utility tail and the
Attack clip are composed into one ordered transaction, with the attack impact
time remapped into the composed timeline. If the effective playback policy
disables planar root motion, placement uses a static trajectory instead of
predicting motion that playback will not apply.

Targeted Helper casts receive their target stand-off distance from the
execution payload through `SkillPayloadDef.TryGetTargetPlacement`. For
`TargetedDeliverySkillPayloadDef`, the authored distance describes the Helper
pose at the skill placement point. `AllyHelperManager` subtracts the sampled
root-motion transform at that point to derive each animation start candidate,
then sends the full trajectory to the central resolver. The Player prefab's
`minSummonRadius` remains only part of the generic fallback ring around the
Player and does not define targeted-skill spacing.

The existing teleport profile `anchorPositionOffset` defines the actor pose at
the placement point (the actor root pose, not the weapon contact point).
`SkillDefinition.placementTimingSource` selects the alignment time independently
of payload release: `Custom` uses `placementPointNormalized`; `HitStart` uses the
first named marker, with `placementPointNormalized` as its independent fallback.
The default `Legacy` preserves existing assets: Field Ally Chain and targeted Helper
use Cast Point; Guaranteed Interruption uses `HitStart`, falling back to Cast Point.
Explicit placement timing does not move Cast Point, HitStart/HitEnd, Chain
continuation, resource commit, pre-cast holds, audio, or Combo presentation.
The system derives the required animation
start pose from the sampled impact transform, then tests target-relative yaw
candidates using one shared "direct-first ±15° sweep" algorithm
(`TargetedSkillSnapSidePriority`), used identically by legacy teleport,
root-motion placement, Guaranteed Interruption, Chain Attack, and Helper Chain
Attack:

`baseYaw, baseYaw±15, baseYaw±30, ... baseYaw+180`

`baseYaw` is the angle toward the side the actor currently stands on, relative
to the target anchor, when the caller supplies the actor's current position
(Player/Ally interruption do this). Chain Attack and Helper Chain Attack do not
supply an actor position, so `baseYaw` is `0` (the profile's
`anchorPositionOffset` direction) and the sweep proceeds the same way. This
sweep tries the actor-facing side first to reduce warping across the target,
then falls back through the full 360° ring before failing — there is no
separate "configured angles vs. fallback angles" split anymore. The legacy
`probeOrientation` / `allowFallbackToBaseRotation` / `orientationAngles` fields
have been removed from both `ChainAttackTeleportProfileDef` and
`HelperChainAttackSequenceDef`; every profile always sweeps. The legacy
clearance box is still opt-in per profile via `clearanceHalfExtents` /
`obstacleLayers` (exposed through `HasClearanceProbe`).

Each candidate must have clear start and impact poses against the configured
obstacle mask and must keep the sampled full-clip trajectory clear. The
designated target collider may be ignored only for the impact pose and the
sample segment that reaches it; all other obstacles remain blocking throughout
the trajectory. Every sample and sweep between adjacent samples is checked.
The actor footprint is checked on the NavMesh across the full trajectory for
mobile Player, Ally, and Helper actors. Older profile flags remain readable for
asset compatibility but cannot place a mobile actor off NavMesh.

Accepted attacks snap to the derived start pose and enable request-scoped
planar root motion. Player movement is applied through `RootMotionCCDriver`;
party and interruption ally movement is applied through
`RootMotionNavMeshDriver`. Both consume XZ translation and yaw only for this
request. The sequence does not call `FaceTarget` after placement, so the
sampled animation reaches the impact pose without a corrective snap. Clips with
no extracted displacement or yaw retain the legacy teleport flow.

Sampling or trajectory-validation errors fail placement explicitly. Legacy
teleport is used only when sampling succeeds and the clip has no meaningful
planar movement or yaw; errors never silently fall back to teleport.

Field Ally Chain and Interruption pose diagnostics run in LateUpdate when playback
first reaches the placement time, independently of Cast/HitStart callbacks. They
compare the sampled pose at the observed playhead time, including motion after
the placement beat when a frame crosses it. A planar error above `0.05m` or yaw
error above 2 degrees emits a warning. Interrupted/completed requests stop
observation; this diagnostic never triggers a payload or changes the actor pose.

The separate legacy Helper Chain teleport still uses `HelperChainAttackSequenceDef`
offset placement through `ChainAttackTeleportUtility`; it does not derive S from
the attack trajectory. Explicit placement timing applies to targeted Helper casts
and Field Ally Chain, not that static teleport path.

This flow does not read a motion bone, alter an FBX importer, bake a trajectory
asset. Placement timing is optional per-skill authoring. Field Ally and Ally Interruption
placements pass the shared `CharacterPlacementReservationService` when their
central path is active. The reservation is committed only after no-warp or
in-place fallback chooses the final returned pose, so the registry describes
the pose actually used by playback; it is released on completion, interrupt,
cancel, or disable. The registry resets at subsystem startup and prunes
destroyed Unity-object owners. Helper chain attacks still use the existing
helper command lifecycle, while their static teleport path now
benefits from the central scored clearance resolver.

## Time Rules

Systems that should respect world slow should use:

- `TimeSlowManager.Instance.WorldTime`
- `TimeSlowManager.Instance.WorldDeltaTime`
- `TimeSlowManager.Instance.WorldTimeScale`

Systems that need to know whether this actor uses world slow should ask:

```csharp
bool usesWorldSlow = ctx == null || ctx.UsesWorldSlow;
```

The player context currently returns `false`; the base context returns `true`.

## Adding AI Behavior

When adding AI behavior:

1. Resolve actor references through `CharacteContext`.
2. Use `AITargetSensor` for target selection instead of duplicating scan logic.
3. Use `AITargetInfo` or `IAITargetable` for target metadata.
4. Add ally-only references to `AllyContext`.
5. Add enemy-only references to `EnemyContext`.
6. Avoid common code branches based only on `PlayerContext`, `AllyContext`, or
   `EnemyContext`.

### Behavior Designer Subtree Variables

Tasks stored in an external Behavior Designer Subtree must share data through
Graph-scoped variables declared by that Subtree. The parent `BehaviorTree`
inherits those variables and may override their initial values per prefab.

Do not bind Subtree task fields directly to GameObject- or Scene-scoped
variables. Those scopes are unavailable while the standalone Subtree asset is
being edited and serialized, so reopening or saving the graph can discard the
binding. Keep only one active `BehaviorTree` component for each authored AI
graph on a GameObject, and remove any `UnknownSharedVariable` entry after its
original variable type or obsolete authoring data has been verified.

### Approaching and circling a target

`ApproachTarget` under **AI/Movement** follows the current sensor target using
the actor's NavMeshAgent. Bind `context` to the graph variable `Ctx` after
`InitializeAIContext`. Set `Stopping Distance` in horizontal metres between
actor roots. By default the action succeeds inside that distance (0.12 m arrival
tolerance). Set an optional `Minimum Distance` to start a retreat when a target
gets closer. Retreat aims for `Stopping Distance` and uses the normal NavMesh path.
For melee, enable `Use Planar Actor Distance` on both `Castinrange` and
`FaceSkillTarget` so range checks use the same actor roots as movement.
The caller's attack branches own skill readiness, range and zone checks.

`Assets\Scripts\AI\Movement\TargetOrbitNavMesh.cs` provides the
`TargetOrbitNavMesh` Behavior Designer action for controlled movement around a
shared `GameObject` target. It keeps the actor inside a configured
`minRadius`/`maxRadius` band, probes clockwise or counter-clockwise NavMesh
waypoints, and continuously replans so a moving target remains the orbit
center. `Random` direction is chosen once when the task starts.

Enable `Use Sensor Target` to follow the owning actor's current target.
Enable `Randomize Radius` to pick a radius inside the band once per run.
Set `Min Travel Distance` and `Max Travel Distance` to pick the length of each
orbit in horizontal metres actually walked. With both limits at zero,
duration or a tree abort ends the orbit.

The action can optionally face the actor toward the target while strafing.
When facing is disabled, the action leaves `NavMeshAgent.updateRotation`
unchanged. A positive `duration` also ends the orbit after that much active
actor time. Set it to zero for distance-only patrols. Movement locks and
root motion pause the action and its timer.

Navigation feel is controlled by `repathInterval` and `lookAheadAngle`. Failed
probes retry progressively shorter look-ahead angles without reversing the
configured orbit direction. A failed periodic probe keeps following the current
valid path; the failure timeout starts only when no usable path remains.
`pathFailureTimeout = 0` fails immediately; a positive value allows retries for
that many active seconds.

`moveSpeed = 0` leaves speed ownership with the character movement system. A
positive value acquires a request-scoped speed override from
`AgentMoveDriver`, which remains responsible for applying world slow. The
override and all temporary NavMeshAgent settings are released when the task
ends or is aborted.

### Enemy M_GR_01 Patrol-Orbit-Shoot Tree

`Assets\Scripts\AI\Enemy_M_GR_01_PatrolOrbitShoot.asset` is assigned to the
`BehaviorTree` on `Assets\Prefab\GameEnemy\Enemy_M_GR_01 Variant.prefab`.
The P0 graph retains its existing asset GUID and repeats these priorities:

1. `HasEnemyFromSensor` writes the sensor's retained target to the graph-scoped
   `CurrentTarget` variable. Brief line-of-sight interruptions use the targeting
   profile's grace period instead of dropping combat immediately. This
   variant's sensor scans the `Player` and `Ally` layers, so companions are
   valid targets and compete with the player through normal scoring.
2. `MoveToCombatRange` approaches or retreats into 5-7 m with 0.5 m hysteresis;
   `IsCurrentTargetVisible` permits `TargetOrbitNavMesh` only while the selected
   actor is actually visible. It orbits for 2.5
   active-world seconds while facing the target. It replans every 0.25 seconds,
   keeps a valid current path when a periodic probe misses, and uses a 3-second
   path-failure timeout so the orbit phase can still finish before firing.
3. `AiShoot` faces `CurrentTarget` horizontally at 720 degrees per second,
   fires for 1.5 seconds, and waits for 0.75 seconds before the combat cycle
   reevaluates. It temporarily disables `NavMeshAgent` automatic rotation and
   restores the previous setting when the task ends.
4. Lost sight first permits repositioning using `Snapshot.AimPosition` during
   grace. After selection expires, a fresh last-seen observation is investigated
   and searched once. When search is complete, `Patrol` selects random NavMesh points
   within 6 m of the locked spawn-area center and waits 1 second at each point.

`CanAct` guards the complete autonomy branch with Both aborts. Recovery precedes
Combat; Combat uses Both aborts for target validity and admission, and the visible
orbit branch uses Self aborts for sight loss. Shooting readiness is not a branch
abort condition: the reload cycle can finish. Search yields to higher-priority
Combat. A 0.5 s actor-clock wait limits repeated failed position probes. Movement
speed stays with `AgentMoveDriver`; the example's `moveSpeed` remains zero.

### P0 task contracts

Each task is authored separately under `Assets/Scripts/AI/CombatP0`. Enemy and
Ally share context-based references and the existing Sensor; no Tactical Pack or
`IAttackAgent` integration is introduced.

| Task | Contract |
| --- | --- |
| `CanAct` | Initialized, alive, no stun/knockback/skill/root-motion/external control or sequence reservation. Reload alone stays eligible. |
| `CanShootTarget` | Pure current-handle/generation, eligibility, LOS, planar range, weapon and shoot-admission query. Reload entry requires `allowReloadCycle` (default false). Optional aim check defaults off. |
| `MoveToCombatRange` | Approach/retreat into the band; Running while moving, Failure for invalid paths or 6 s timeout. |
| `FindFiringPosition` | At most 12 deterministic probes at 5/7 m; complete path, agent type/areas/edge clearance, perceived-point LOS. Shortest route wins; candidate order breaks ties. Does not move. |
| `MoveToFiringPosition` | Move to the chosen target-life-bound point; recheck range/LOS during travel; invalidated points fail. |
| `HasLastSeenPosition` | Pure eligible last-seen life, observation age <=10 s and unconsumed observation key. Used when Combat has no retained target. |
| `InvestigateLastSeenPosition` | Freeze the observation's position/time/life at entry; never follow the unseen Transform. |
| `SearchArea` | Up to 3 points in a 3 m radius, 0.5 s look at each; Investigate + Search + search Recovery share an 8 s budget. |
| `IsNavigationStuck` | Pure read of a related navigation failure; includes path failure/timeouts so Recovery can handle them. Never orders movement. |
| `RecoverNavigation` | At most 2 attempts per logical goal; recompute, try a nearby nudge, then return to the original destination. Failure cooldown 0.5 s; no Warp or enabling an off-mesh agent. |
| `IsCurrentTargetVisible` | Pure `ReadSnapshot.IsCurrentVisible` plus selected handle validation. |

`ReadSnapshot` reads the committed Sensor snapshot without its legacy invalidation
scan. `ObservationClock` exposes the Sensor clock; `HasLineOfSightFrom` uses the
authored origin offset, obstacle mask, trigger policy and owner exclusion without
scanning, retargeting or changing memory.

Graph variables are `Ctx`, `CurrentTarget`, `InCombat` and `CombatState`.
`SharedVariable<AICombatState>` groups target handles, destinations, failure/retry
data and observation search keys. Its fields are runtime-only; `CanAct` replaces
the value at actual tree start and actor-life changes, not at every Repeater pass.
Tasks hold their own navigation tracker and release only their path/rotation
ownership; cleanup validates the owning life and respects a new sequence or
root-motion owner. Target changes invalidate prior destinations and firing data.

`AICombatNavigation` admits only complete routes. Repath interval is >=0.25 s;
stuck means <0.2 m progress for 1.5 active seconds, and path pending is capped at
2 s. Pause and movement/control handoffs do not accrue stuck time. P0 orbit and
patrol enable this helper only when `combatState` is graph-bound. Action clocks
respect `ctx.UsesWorldSlow` and pause; observation age uses the Sensor clock.
Completed/timed-out/exhausted searches consume their identity/generation/time key
without deleting Sensor threat or memory.

## Guaranteed Interruption Command

The player can press the Interruption Command input (default G) to interrupt
an enemy that is currently inside a blockable Pre-Cast window. The command
selects either the **player** or a **ready ally** as the executor. Once the
command is accepted, the block is guaranteed regardless of collider or damage
outcome.

### Actor Selection (Decision Tree)

`InterruptionCommandController` picks the executor in this order:

1. Compute XZ distance from player to target anchor.
2. If player is ready (`PlayerInterruptionController.IsReadyForInterruption()`)
   **and** within `playerInterruptRange` (default 4 m):
   - Player placement succeeds → **Player executes**.
   - Player placement fails → fall back to ally selection. If no ally is
     available → `TeleportFailed` (no unsafe warp).
3. Otherwise (player far or not ready):
   - Ally selection succeeds → **Ally executes** (unchanged from before).
   - No ally available **and** player is ready → player warp branch: if
     placement succeeds → **Player executes (warp)**; placement fails →
     `TeleportFailed`.
   - No ally available **and** player not ready → `NoAvailableInterrupter`.

`InterruptionExecutorKind` (Ally / Player) is set on
`InterruptionCommandExecution` so subscribers can distinguish the executor.

### No-Warp Current-Pose Placement

The resolver (`TargetedSkillPlacementResolver.TryResolve`) still computes the
ideal placement first (root-motion or legacy). When the caller passes a
`noWarpStartDistance > 0` together with the actor's current position, the
resolver then checks whether the actor is already within that XZ distance of
the ideal start pose. If so, it re-validates the same
obstacle/sweep/NavMesh/trajectory checks (`ValidateTrajectory`,
`IsProbePoseClear`, `IsProbePoseOnNavMesh`) from the actor's current position
instead of the ideal one. When that check passes, the result carries
`RequiresPositionSnap = false`: the actor keeps its current position (only Y
comes from the current pose) and snaps rotation to the ideal `startRotation`,
so it turns into the attack angle immediately without a positional jump. When
the actor is outside the threshold, or the current-pose check fails (e.g. an
obstacle blocks the trajectory from there), the resolver falls back to the
original ideal placement with `RequiresPositionSnap = true` (the existing warp
flow, including `HideVisualForSnap`/fade).

`InterruptionCommandController` exposes this threshold as
`noWarpStartDistance` (default `0.5`m; `0` disables no-warp and always warps).
It is forwarded to both `PlayerInterruptionController.TryResolvePlacement` and
`AllyInterruptionController.TryResolvePlacement` overloads that accept it.
Ally selection in `TrySelectAlly` prefers any candidate that does not require
a position snap over one that does, even if the warping candidate is closer
to the target; ties within the same warp/no-warp group are broken by distance
as before.

#### No-Warp In-Place (Near Target) Fallback

If the actor does not qualify for the ideal-start no-warp above (e.g. the
skill has a long lunge so the ideal start pose is far away) but is already
within `noWarpTargetDistance` (XZ) of the target anchor, the resolver falls
back to a second no-warp tier: it accepts the actor's current pose as a
**Legacy** placement (`UsesRootMotion == false`, `RequiresPositionSnap ==
false`), facing the anchor, after the same obstacle/NavMesh checks (allowing
overlap with the target itself). Because the result is `Legacy`, the
controllers start the skill with `usePlanarRootMotion: false`, so the actor
plays the attack in place instead of driving root motion forward and
overshooting past the target it is already hugging.

Precedence order (evaluated in this order per branch, root-motion or legacy):
1. Actor within `noWarpStartDistance` of the ideal start pose → no-warp
   root-motion/legacy (full animation trajectory kept).
2. Actor not within (1) but within `noWarpTargetDistance` of the target
   anchor → in-place Legacy fallback (root motion disabled, no warp, no
   fade).
3. Neither → original warp flow (`HideVisualForSnap` → snap to ideal start →
   fade in).

`noWarpTargetDistance = 0` disables the in-place fallback entirely (tier 1
and tier 3 behave exactly as before this addition). Ally selection in
`TrySelectAlly` treats in-place candidates as no-warp candidates (via
`RequiresPositionSnap == false`), so they win over warp candidates using the
same tie-break described above.

Chain Attack (`FieldAllyTransitionController`) does not pass
`preferredActorPosition`/`noWarpStartDistance`/`noWarpTargetDistance` to the
resolver, so it keeps the defaults (`0`) and its behavior is unchanged.

### Flow — Ally Path

1. `InterruptionCommandController` (on the player) snapshots the committed
   `PlayerTargetingController.CurrentTarget` and requires that same enemy to have an active
   blockable pre-cast window (`PreCastParryController.CanParryActiveCast()`). It never scans for
   another open enemy when the selected target is ineligible.
2. Scans qualifying allies once. Each candidate resolves one
   `TargetedSkillPlacementResult`; the selected ally and that same result are
   returned together. Placement is not resolved a second time.
3. Reserves the ally (`FieldAllyMember.TryReserve`) and the block
   (`PreCastParryController.TryReserveParry`) which acquires a Pre-Cast Hold
   on the enemy animation, freezing the playhead before the cast point.
4. Ally suspends its BehaviorTree and NavMeshAgent, hides through the optional
   `ASPHelperDitherFader`, then applies the selected placement start pose once.
   Root-motion placement uses
   the skill's placement point (`HitStart` in Legacy mode) and does not call `FaceTarget` after
   the snap; legacy teleport placement still faces the target. The ally then
   locks aim on the target and starts fading in with its interruption skill via
   `CharacterSkillManager.TryStartExternalSkill`, explicitly requiring the
   `HitStart` timeline event even when the skill payload does not normally use
   timeline events. These actor modules are read
   through `AllyContext`; `FieldAllyMember` is used only for shared ally
   reservation and chain coordination.
5. The guarantee is committed only after the ally skill animation request
   starts successfully. Before that boundary, failure restores the ally's
   original pose and autonomy and calls
   `PreCastParryController.CancelReservedParry(...)`. This releases the hold
   and reopens the same pre-cast window when the enemy cast is still valid; the
   enemy cast is not cancelled.
6. After guarantee commit, `HitStart`, timeout, interruption, or early
   animation completion can complete the reserved block at most once. Timeout
   and interruption before `HitStart` do not apply knockback.
7. At the ally skill's real `HitStart` timeline event, the reserved block is
   completed through `CompleteReservedParry`, which calls
   `TryCancelActiveCast(Blocked)`. Force-replace knockback is applied only when
   that block completion succeeds. If the skill clip has a `HitLag` marker and
   the block succeeded, `AllyInterruptionController` fires a one-shot HitLag
   micro-freeze through `GlobalTimeScaleManager`. The marker may be at or after
   `HitStart`; if it arrives before, the freeze is pended and fires on
   block-confirm. Cancelled, failed, or never-impacted executions produce no
   HitLag.
8. Completion and interruption are matched through request-scoped
   `CharacterAnimBrain.PlaybackEvent` signals.
9. After a successful block at `HitStart` and normal ally skill completion, the interruption
   controller rebases the ally context root to the configured motion bone
   (`c_traj` by default) while preserving the visible world pose. During the
   blend back to locomotion, `LateUpdate` compensates the visual root so the
   motion bone remains fixed in world XZ/yaw with no end-of-skill fade-out.
10. When the motion-bone pose stabilizes, the accumulated visual compensation
   is committed into the context root and the visual root returns to its cached
   local pose without moving on screen. Autonomy and the reservation are then
   restored. A timeout commits the current pose as recovery.

All exits converge on idempotent cleanup that restores BehaviorTree,
NavMeshAgent, Rigidbody, CharacterController usage, visibility, aim override,
root-motion policy, and ally reservation. If an interruption fade is stopped by
disabling the actor or fader, the material is restored to fully visible. An
explicit helper/chain fade-out-and-deactivate keeps the material hidden until
the next animation lifecycle begins.

`InterruptionTargetContext` carries a life-aware `SkillTargetHandle` captured before placement or
animation delay. Both Player and Ally executors validate that exact enabled lifetime before facing,
`HitStart`, knockback, and block completion. If the target was pooled, cleanup releases the
executor/reservations without cancelling or completing the `PreCastParryController` now belonging
to the new life; fallback may change the executor but never the target snapshot.

### Flow — Player Path

1. After target is found, `InterruptionCommandController` resolves placement
   through `PlayerInterruptionController.TryResolvePlacement` (same
   `TargetedSkillPlacementResolver` as ally).
2. Reserves the block (`PreCastParryController.TryReserveParry`). Player does
   not use `FieldAllyMember` reservation.
3. `PlayerInterruptionController.BeginInterruption` caches the original pose,
   suspends `PlayerMovementCC` so character separation and aim rotation cannot
   displace the sampled root-motion trajectory, optionally hides via
   `ASPHelperDitherFader`, snaps to the start pose, and starts the interruption
   skill via `TryStartExternalSkill` with
   `ignoreResourceCosts: true` and `stampCooldown: false` — the interrupt
   reserves no energy and its reservation refunds the charge even on commit, so
   it does not affect the main skill's cooldown.
4. `RootMotionCCDriver` moves the player via root motion during the skill.
   After completion the player **stays at the end-of-animation position** — no
   snap-back, no visible-root rebase.
5. Guarantee commit, block completion, knockback, HitLag, timeout, and
   fallback logic are identical to the ally path.
6. Cleanup restores visibility and the prior `PlayerMovementCC.enabled` state;
   no BehaviorTree/NavMeshAgent/Rigidbody restoration is needed for the player.

### Reservation Interaction

- **PartyCommand**: `TryGetAllyCommandSlotBlockReason` checks `IsReserved`
  alongside `IsBusy`, so a reserved ally cannot be used for party commands.
- **ChainAttack**: `ChainAttackCoordinator.RunStep` already calls
  `member.TryReserve(runtime)` which fails for a foreign-token reservation.
  No chain code change is needed.
- An ally reserved for interruption cannot be selected for either system until
  the interruption completes or is cancelled.

### Debug Logging

The interruption flow has opt-in Inspector logs on all three participating
controllers:

- `InterruptionCommandController.logInterruptionFlow` logs one command summary
  under `[PreCast.Command]`, including `attemptId`, committed-target validation, ally
  scan counts, player readiness/distance, and the final command result.
- `PreCastParryController.logPreCastFlow` logs the enemy cast, pre-cast window,
  hold reservation, and block lifecycle under `[PreCast.Target]`.
- `AllyInterruptionController.logInterruptionFlow` logs warp, external skill,
  `HitStart`, block completion, visible root rebase settle/commit, fallback,
  and cleanup under `[PreCast.Ally]`.
- `PlayerInterruptionController.logInterruptionFlow` logs snap, external skill,
  `HitStart`, block completion, fallback, and cleanup under `[PreCast.Player]`.

Use `requestId` and `reservationId` to correlate target and ally messages.
Normal success logs are disabled by default to avoid Console noise. Command
failures caused by missing configuration, no available ally, failed safe-pose
placement, or rejected skill start still emit a warning with the ally scan and
safe-pose failure reason, including the last rejected yaw and placement check.

## ChainReady Manual Chain Dispatch

When an enemy's stagger meter fills, it enters **ChainReady** instead of
stunning immediately. During this window the player can aim at the ChainReady
enemy and press **F** (the Interact action) to start a **Manual Chain Attack**
on that explicit target.

### F-key dispatch flow

1. `PlayerInputHandler.OnInterrace` checks for a ChainReady target first via
   `PartyCommandController.TryExecuteChainReadyChainAttack`.
2. `TryExecuteChainReadyChainAttack` snapshots the single committed player target through
   `ChainAttackTargetingUtility.TryResolveLockedTarget`, then checks that actor's
   `StaggerMeter.IsChainReady`. It never prefers a different ChainReady enemy.
3. If no ChainReady target is aimed, `NoReadyTarget` is returned and F falls
   through to normal Interact/Revive.
4. If a ChainReady target is aimed, F is **Consumed** regardless of whether
   the chain actually starts (CP/cooldown/busy blocks still eat the press).
5. On success, `ChainAttackProcController.TryStartChainReadyManualSequence`
   calls `StaggerMeter.BeginChainExecution` to pause the ChainReady timeout.
   If `SkillChainDef.HasChainReadyIntroCutscene` is true, an **intro cutscene**
   plays first (camera, world-slow, letterbox, VFX via `CutsceneSkillPresenter`).
   The chain's first step only starts after the cutscene completes. If the intro
   is interrupted, the chain aborts and the original transaction follows its refund/stagger
   policy. A life-generation handle prevents a pooled actor from inheriting that transaction.
   If the feature is off, the clip is unassigned, or the
   `CutsceneDirector` is busy, the chain starts immediately (no cutscene).
6. A second F press during the intro or chain is blocked by
   `meter.IsChainExecutionActive` (set at step 5).

### Auto-proc blocking

`ChainAttackProcController.CanProc` blocks auto-proc chains when
`context.Target` has a `StaggerMeter` in ChainReady state. This reserves
the window for the player's manual F chain.

Aim-derived chain starts use the same committed target for `CanStart` and `TryStart`. Event/proc
paths that supply an explicit actor keep that actor, and autonomous helper combat continues to use
its own `AITargetSensor`.

### Chain completion → Stagger handoff

`ChainAttackCoordinator.SequenceFinished` fires at the single coroutine exit.
`ChainAttackProcController.OnSequenceFinished` listens for the pending
ChainReady target and calls `StaggerMeter.CompleteChainReadyAndEnterStagger`,
which transitions seamlessly from ChainReady lock to Stun lock without
restoring the agent in between.
The safety-hold invariant remains an unconditional error because a cast must
never release while its pre-cast hold reservation is active.

## Where Helper Procs Come From

`AllyHelperProcController` builds its proc list from exactly one source: the runtime helper's own
character asset, reached as

```
AllyHelperManager.HelperSkillManager -> ctx.baseStats.helperProcSlots
```

`Ally_Helper.prefab` and every party-slot rig are shared, so the previous prefab-authored
`helperDefinitions` array and the collection pass over the other party members' skill managers have
both been removed. A proc that is not on the loaded helper character does not exist.

The list is cached and rebuilt only when `AllyHelperManager.HelperLoadoutChanged` or
`CharacterSkillManager.HelperProcLoadoutChanged` fires - the helper rig or its selected variant
changed - or when the helper's `CharacterSkillManager` reference itself changes. The combat-bus
handler runs on every published event, so it must not re-resolve the list each time.

`FieldAllyManager` registration and the per-member `HealthSystem` subscriptions are unrelated to
this and stay: they are how the threshold trigger finds a recipient.

## Party Health Threshold Helper Proc

`SkillHelperDef.triggerMode` chooses what makes a helper proc fire:

- `CombatEventProc` (default) - the original behaviour: matches a `PassiveEventType` on the combat
  bus, rolls `procChance`, and honours `internalCooldownSeconds`.
- `PartyHealthThreshold` - fires deterministically when an eligible party member's health ratio
  drops to or below `partyHealthThreshold`. **No proc roll**: an assist the player relies on to
  survive must not be a coin flip.

The two modes never overlap. A threshold def is skipped by the combat-bus path entirely, so the
same situation cannot fire it twice.

### Eligibility and selection

- `eligibleRoles` defaults to Player / PartySlot1 / PartySlot2. An empty list falls back to that
  default rather than silently disabling the trigger.
- The Helper role is **never** eligible: it is the actor performing the assist, so it cannot also
  be the recipient.
- Down and dead members are excluded - healing a downed ally would bypass the revive rules.
- Selection is the lowest health ratio at or below the threshold. Ties go to whoever is closer to
  the player, so repeated evaluations of the same situation always pick the same recipient.

### Evaluation is event-driven

`AllyHelperProcController` never polls per frame. It re-evaluates on:

- `HealthSystem.HealthChanged` for every registered `FieldAllyMember`
- `FieldAllyManager.MemberRegistered` / `MemberUnregistered`
- an **earliest-deadline charge wakeup** - after a cast commits, the charge pool already knows
  exactly when the next charge lands (`SkillChargeStatus.NextChargeRemaining`). If several threshold
  procs are waiting, the scheduler keeps the earliest deadline and replaces a later timer when a
  sooner charge becomes available. It re-queries rather than assuming, because max charges and
  cooldown both come from stats that could have changed while it waited.
- a queue drain that runs **only** while a request is waiting for a busy helper, since there is no
  event for "the helper stopped being busy". A queued request is fully re-validated on release,
  never replayed blindly - if nobody is hurt any more, it is dropped.

### Cooldown ownership

A threshold proc does **not** stamp `internalCooldownSeconds`. Its cooldown is the execution
skill's own charge pool, stamped when the cast transaction commits at its cast point. Two timers
for one assist would put it on two different clocks.

Note that these are genuinely different clocks: `AllyHelperProcController`'s legacy cooldowns run
on `TimeSlowManager.WorldTime`, while `SkillChargeState` runs on `Time.time`. A threshold proc
therefore obeys `Time.time`, matching every other skill cooldown in the game.

`internalCooldownSeconds` is untouched and still authoritative for `CombatEventProc` defs.

### Target lock and helper placement

`AllyHelperManager.TrySummonAllyHelperToTarget` locks the target **before** the helper is even
placed, and never re-resolves it afterwards. An assist that re-picked its recipient halfway through
the animation would heal whoever happened to be worst off at the moment of impact rather than the
one the player watched it fly toward.

Placement evaluates eight deterministic bearings on a ring around the target, starting on the far
side relative to the player so the helper does not spawn between the player and whoever they are
watching. When the execution skill has an animation clip, the cached planar root-motion trajectory
and cast-point impact are part of the same preflight; the actual Helper skill request also enables
planar root motion. The central resolver sweeps between trajectory samples and rejects a NavMesh
snap that would move the predicted impact away from the locked target.

A single candidate landing in a wall therefore does not reject an otherwise reachable target: the
resolver scores the ring and chooses the best valid/least-penetrating result. Character colliders
are treated as actor overlap even when the broad world and actor layer masks overlap.

If no bearing produces a NavMesh position, placement falls back to the usual ring around the
player. If the animation-aware preflight still has no safe candidate, it is a failure: no cast, no
reservation, and above all no cooldown are consumed because nothing was deployed.

Helper, Field Ally, Summon, and Interruption placement all read the shared
`CharacterPlacementReservationRegistry`. Summon reservations are transaction-scoped:
the batch syncs Physics and releases its handles before returning, while the
longer-lived Field Ally/Interruption reservations release on completion,
cancellation, disable, or interruption. Transient summon reservations are
deduplicated against their actor colliders while the batch is still resolving.

### Metered vs legacy helper casts

`AllyHelperManager` routes configured Helper procs through
`CharacterSkillManager.TryStartHelperProcSkill` at the existing animation request id. Plain combat
procs use `IgnoreEnergyAndCharge` with `stampCooldown: false`, preserving their free/uncapped
behavior while still carrying the selected snapshot. Party-health procs use
`IgnoreEnergyRespectCharge` with `stampCooldown: true`, so they remain free to party energy but
respect the execution skill's charge pool. Helper Chain Attack proc steps use the same proc entry
and policy as the trigger that started them.

All public Helper execution entry points acquire one `helperExecutionStartInProgress` guard before
activating the rig. Registration callbacks therefore observe the Helper as busy: threshold requests
may queue when configured, while combat-event requests that cannot queue are rejected safely. The
guard is released in `finally`, and character swap, disable, death, interruption, and variant
switches clear pending casts and restore autonomy/protection through the same abort ownership.

## Summon Targeting

Summons use `SummonContext` with `AITargetIdentity.Companion`, but they do not
participate in party runtime, party formation, pickup collection, or persistent
progression. Their runtime team id is copied from the caster's resolved
`AITargetInfo`, so normal team filtering continues to work without treating a
summon as a party slot.

Mobile summons are warped by `MapRunController` on a committed room transition;
stationary summons despawn at that boundary. Character targeting remains
context-based, while placement clearance uses the summon footprint and explicit
physics overlap checks.

## Special Shoot Point Behavior Tree Tasks

Category `Enemy/Special Shoot Point`, under
`Assets/Scripts/AI/SpecialShootPoint/`. All three are thin adapters: the round
state machine, timers, pool, and outcome live on `SpecialShootPointController`
and are never mirrored into mutable graph variables.

| Task | Kind | Behaviour |
|---|---|---|
| `TriggerSpecialShootPointRound` | Action | Optional `SharedVariable<int> pointCountOverride`, clamped to the profile maximum and the usable anchor count. `Success` only when the controller accepts and starts a round |
| `IsSpecialShootPointRoundActive` | Conditional | `Success` while the round is Telegraph, Active, or Resolving |
| `CompareSpecialShootPointRoundOutcome` | Conditional | Serialized `expectedOutcome` (`Succeeded`, `TimedOut`, `Cancelled`) compared against the latest resolved round |

The trigger deliberately does **not** stay `Running` for the four-second
challenge. It reports immediately, so the tree stays free to keep fighting while
the round plays out, and the round's own state machine owns the timing.

Both conditionals return the same pure result from `OnUpdate()` and
`OnReevaluateUpdate()`, so they behave identically as a plain guard and under
conditional abort. `SpecialShootPointTaskUtility.Resolve` looks the controller up
through `EnemyContext` first, because enemy prefab hierarchies are not uniform
and the tree is not guaranteed to sit on the same object as the controller.

Outcomes are stamped with the round's request id, and
`CompareSpecialShootPointRoundOutcome` records which round was in flight when its
branch began, so a tree can never consume the result of an older activation.

### Anchor selection has no visibility filter

Anchors are chosen from a shuffle bag with no line-of-sight or front-facing
filter: an occluded or back-facing anchor is a valid random result, and the
player is expected to move. There is no aim assist and no projectile magnetism.

### Cancellation and Chain priority

A trigger is rejected outright while a Chain Attack is active, and an active
chain is never interrupted by the Special Point Mini Stun. Death, down, a
cinematic, or an unrelated stagger that fills the meter first cancels the round
with no reward. See `Docs/SYSTEMS/SPECIAL_SHOOT_POINTS.md` for the full matrix.
## Party Follow-Up Ownership And Targeting

Field allies continue choosing only their normal AI combat actions. Party Follow-Up
triggers create player-facing opportunities; AI never accepts those offers or
auto-casts Combo Skills. On player acceptance, `PartyFollowUpSkillExecutor`
acquires the ally's shared hard reservation and applies a transient autonomy
scope, then restores Behavior Tree/NavMesh/component state and releases the
same reservation on every exit path.

Each offer stores a `SkillTargetHandle` resolved from the triggering combat
fact according to `PartyFollowUpTargetPolicy`. Input does not re-read aim or
lock-on, so a valid accepted offer executes against that snapshot. Actor
discovery and status checks resolve `CharacteContext`; physics is used only by
the placement/collision rules where geometry is part of the gameplay rule.

See [Party Follow-Up Skill System](PARTY_FOLLOW_UP.md) for the full flow and authoring
contract.

## Defensive charge interception

`InterruptionCommandController.TrySelectDefensiveParryAttack` selects an incoming
opted-in charge from active enemy contexts without requiring aim or a committed
target. Its projected charge lane must overlap Player, with the earliest estimated
contact prioritized; distance and instance ID break ties. Range, world LOS, floor,
party capability, reservation and safe placement still apply. The ready cue uses
the same selector, including when normal targeting has no target. Legacy interruption
retains committed-target selection. `DefensiveParryAttack` routes the selected
production Rector charge to an available Aires in the issuing Player's party, then
to Player self guard if no companion can begin. Both receivers use the same impact
rules and settings. The receiver stays fixed once accepted; a missed warp does not
automatically invoke Player fallback. It supports
already-released hitbox execution. The defender does not extend or own the enemy's
pre-cast timing. The optional caster-owned preparation hold is disabled on Rector
(`RectorCharge.windupSeconds = 0`) so the skill plays continuously. The incoming
threat/ready cue and guard command remain available from the command window start;
the production profile uses a 0.5 s timed approach after acceptance. Receiver
selection also validates the straight approach path and endpoint before showing
the bright cue. The attacker keeps Skill playback but hands displacement to
`DefensiveParryApproachMotor`, which owns agent/movement/Rigidbody settings and a
Move/Rotate/Shoot token. It deliberately does not block Skill use internally before
release, because the original pending cast must still settle its reservation; the
exclusive Skill animation already rejects new ordinary skills. Matching hitbox
execution is suppressed on acceptance or later Bind. Other attacks remain active.
At the deadline a ready guard receives Impact once; interruption or a blocked path
cancels instead. The motor restores its owned state before knockback takes over.
A zero approach duration retains the physical-contact path.
`SkillHitboxSequenceRuntime.StopExecution(requestId)` deactivates that execution
synchronously before knockback; interception runs before target damage processing.
Applied Player damage closes eligibility for that Player/life on the same request.
A same-frame contact-order probe vetoes interception when Player's swept collider
bounds contact first. Initial overlap on activation requires the ready guard to
be ahead of Player; an already applied hit still vetoes it. This prevents a late success after
damage without canceling the missed enemy attack or granting immunity.
See [Rector Defensive Parry Test](DEFENSIVE_PARRY_TEST.md) for range, placement,
phase ownership, tuning and the isolated test scene.

The bright ready cue uses the same selection/placement query as input. Busy,
reserved, inactive and unsupported companions cannot offer Parry; a ready Player
may self guard. A separate dim telegraph remains visible during the incoming attack
window when no receiver is ready. Neither state displays a key prompt. Rejection never
falls through to the legacy pre-cast interruption. The shared transient scope disables AI/movement but
keeps collisions and vulnerability; its owner reservation excludes Chain/Combo/
Helper execution. Profile or life changes invalidate the accepted guard session.
