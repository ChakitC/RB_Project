# Animation Command Flow

## Aerial Start facing ownership (2026-11-11)

`SkillAerialRuntime.Tick` tracks aim in both Start and Loop while advancing the
hover timer and ground marker in Loop only. `CharacterActionFacts.AerialStart`
admits Rotate through the existing life/UI/pause/control checks without admitting
Move or Shoot. `PlayerMovementCC` yields facing for every aerial phase, preventing
its normal aiming/movement yaw from overriding the smoothed Start turn. Start and
Loop share angular velocity; Cast uses its existing frozen destination snapshot.


## Aerial facing clock (2026-11-11)

`SkillAerialRuntime.Tick` owns damped Loop yaw; `ThirdPersonAimRigController`
adds bounded upper-body yaw while that Loop owns locomotion. At Cast acceptance,
the runtime snapshots start-facing and destination-facing. Its root-motion
constraint evaluates an eased quaternion interpolation using the Cast clip's
normalized time, then holds destination-facing throughout recoil. The trajectory
uses the destination snapshot throughout, and `TryGetAerialFacing` exports that
same snapshot to the payload. Neither incoming aim nor an independent wall clock
can redirect an accepted Cast. New turn settings are validated before acceptance.


## Aerial skill phase ownership (2026-11-11)

`Locomotion_Skill` creates an `AerialSkillPlayback` for the accepted request.
Its `SkillAerialRuntime` owns the phase across Start, Loop and Cast. Start plays authored root motion.
Loop disables root motion, suspends gravity and admits the normal movement and
weapon systems. The upper-body aim rig explicitly permits this Loop exception.
Loop yaw follows live aim; `PlayerMovementCC` yields facing ownership during it.
The actor animation clock drives the timeout and respects pause/world slow.

At Cast entry the runtime snapshots the valid ground point and facing. It samples
the real rig's cached vertical root trajectory, maps the strike sample to that
point, scaling only the approach. After Impact, source displacement relative to
the impact sample is rotated and anchored at the locked aim without scaling, so
follow-through and recoil distances are independent of aim range.
`RootMotionCCDriver` feeds the mapped
delta through the existing movement motor and reports the actual displacement;
the aerial runtime never also translates the actor. State exit disposes the
gravity token and marker, including cancellation, disable and model rebind.

`CharacterSkillManager.TryStartCastSlot` routes a matching fresh press to the
active aerial request before ordinary cast admission. `PlayerInputHandler` latches
skill presses until release. `SkillCastOrchestrator` settles cost and emits commit
once when takeoff starts; the later Cast Point executes the animation-only payload
using the same reservation snapshot without a second commit. No immediate or
non-StandardSkill fallback is accepted for an enabled aerial definition.

## Target Rush phase ownership

`SkillCastOrchestrator` preflights the target, clips, actor body, support and direct
approach before acceptance. It reserves Energy/Charge once and owns a
`SkillTargetRushRuntime` for the pending cast. Admission acquires the existing
movement/control and navigation suspension tokens before Start playback. Tick
uses `ctx.UsesWorldSlow`, respects pause, and cannot move twice in one frame.
The runtime snapshots `travelDuration` on admission. Loop ticks move the fraction
`min(dt, remainingTime) / remainingTime` of the current approach distance through
the existing motor and corridor/support checks. FollowTarget updates the endpoint
without restarting the clock; LockedPosition retains the endpoint captured at Loop
entry. Start/Hit and Parry suspension do not consume the travel duration. A final
partial tick reaches the endpoint, including after a hitch, without bypassing
collision checks. The legacy serialized `speed` field is retained but unused.

The driver checks the request ID before forwarding Rush commands. `TargetRushPlayback`
plays Start and optional Loop, then hands the sampled Hit time to `Locomotion_Skill`
for the main attack clip. It holds the completed Start pose until the orchestrator
starts travel or enters Hit. Phase transitions replace clip callback leases without closing
the request or emitting intermediate Completed/Interrupted signals.

Optional Rush Hit pre-blending uses a cast snapshot of the enabled lead time,
clamped to travel duration. After each movement tick the orchestrator sends the
remaining-time-derived blend progress through a request-checked Driver command.
`TargetRushPlayback` keeps the active state and event leases on Loop and asks presentation
for an unkeyed Hit pose state with speed zero. Hold First Pose retains time zero;
Play Hit sets its time from sampled blend progress, effective lead and Hit speed.
It weights that pose against the captured outgoing locomotion mixture, with no
independent fade or animation clock. Play Hit samples Hit gameplay automatically,
plus VFX/Audio through separate request-owned media sessions. A configured Hit
event sequence and request-scoped fired indices prevent replay at arrival or after
Parry; Cast Point precedes same-time markers and frame crossings preserve order.
An early successful release settles the reservation once but retains the pending
Rush context and animation binding until arrival/interruption, so movement continues.
Arrival samples the final
travel fraction, destroys the temporary pose and starts normal Hit playback at
the sampled normalized time and full weight. Media sessions and consumed cue IDs
transfer without replay; prefix loops stop, and prefix one-shots remain owned for
interruption cleanup. Authored end and root motion take over only on arrival;
remaining gameplay callbacks continue without replaying consumed ones. Preflight
rejects HitStart before Cast Point and pre-blend consuming the entire Hit clip.
Same-phase Parry restores Loop's weight and suppresses pre-blending until request
exit. A request-scoped cancellation signal closes an active blended hitbox without
discarding its sequential progress or future windows;
state exit destroys any remaining pose and unregisters its base contribution.
Ordinary casts, disabled pre-blending and near-target Loop skips use the existing
transition FadeDuration. The public phase remains Loop until arrival even while
Play Hit's gameplay/visual/media clock advances. The same actor clock drives all samples.

`TryGetSkillAnimationPhase(requestId, out phase, out normalizedTime)` reads the
actual phase clock. The legacy active-skill time query returns true with zero
during Start/Loop; remaining-duration queries return false until Hit. Only Hit
owns gameplay timeline events and the cast moment, including when its clock is
sampled during Play Hit pre-blend. The frozen approach direction
is supplied to payload facing and aim, including after Party Command release.
When a Hit marker shares the Cast Point, release runs before that marker so a
new hitbox payload is listening even at normalized time zero. Release remains
idempotent and the callback checks that the request survived payload execution.

Start/Loop suppress root displacement. Hit restores the authored root-motion
policy before movement ownership is released. Request exit stops phase loops and
disposes callback leases; interruption additionally stops tracked VFX/audio
one-shots. Disable, death, model rebind and replacement use the same existing
request interruption path. Old request IDs cannot advance or cancel a newer cast.

The phase media sessions use AnimationVfxPresenter and AudioService. VFX sessions
can opt into tracking one-shots without changing existing callers' completion
behavior. The request retains outgoing phase sessions until terminal cleanup so
an interrupted cast can also stop media from a previous phase.

The Editor's Target Rush **All** view composes these entries with
`TargetRushTimelineSequence`. It maps continuous preview seconds back to an
entry and local normalized time, without introducing a runtime entry or invoking
gameplay events. `SkillAnimationVfxEditorWindow.AllEntries` drives the existing
animation/VFX sampler and an isolated AudioService across these boundaries.
Loop repetitions are a preview setting; runtime navigation is not simulated.
`SkillAnimationVfxEditorWindow.AllEditing` keeps marker ownership separate from
the sampled phase. Combined-time drags resolve the owning entry and reuse stable
event IDs, VFX cue reordering, AudioCue draft records and Hitbox session commits.
The shared details panel resolves this selected source, not the playhead source.
One drag is one Undo group; phase bounds prevent moving cues into another entry
or a repeated Loop cycle. This changes Editor authoring only.

Rush Parry authoring additionally maps `DefensiveParryWindow.phase` to each
entry. Hit is enum value zero so existing serialized windows keep their meaning.
`DefensiveParryAttack` reads the request's actual phase/time, wrapping Loop time
for eligibility while retaining request-wide consumed window indices. Legacy Hit
time queries still return zero during prefixes and are not used for this decision.
Timed approach uses absolute animation cycle times for Loop Impact, while the
authored markers remain normalized within one cycle. `CharacterSkillManager`
forwards request-checked suspension to `SkillCastOrchestrator`; the Rush runtime
releases its navigation/control ownership before the Parry motor acquires it.
Continue releases the Parry motor before reacquiring Rush ownership and resets
the movement origin to the current position. Cancellation prevents reacquisition.

`TryGetTargetRushRemainingTravelDuration(requestId, out seconds)` on the skill
manager/orchestrator reads the pending runtime's snapshotted duration minus elapsed
movement time. It rejects stale requests, invalid targets, exhausted time and Hit.
Timed Approach admission and offer timing use this query for Rush Start/Loop;
missing time rejects before defender ownership, rather than falling back to a
separate timer. Parry captures that duration before suspending Rush. Start-to-Loop
deferral preserves the full budget while Start finishes; an accepted Loop window
uses the unspent budget regardless of animation cycles. Hit and ordinary skills
retain their existing Parry duration. No asset or clock mutation is needed.

Timed Approach first resolves the accepting window's `timingMode`. Inherit (zero)
uses the rules above; Custom snapshots that window's finite positive
`approachDuration` without subtracting earlier Rush travel. Readiness, offer timing
and accepted movement all use this same resolver. Contact/Cooperative are unchanged.
`DefensiveParryWindow.Copy` and the Timeline session preserve both fields;
legacy single-window custom authoring materializes an explicit window on save.
Timeline baseline upgrades insert only the new defaults, preserving pending edits
and real conflicts across reload. Entry All edits the selected window, independent
of the currently sampled phase.
Contact prefix interception uses the actor body, with no early damage payload.
Parry windows live in the existing shared Parry draft, with All/phase editing,
Undo, Save/Discard and conflict checks. Cooperative remains rejected for Rush.

`DefensiveParryWindow.impactPhase` defaults to `SamePhase` (zero). The supported
cross-phase routes are Start → first Loop and Loop → Hit, with Timed Approach. For Start → Loop,
`DefensiveParryAttack` holds the defender association across Start Close and asks
`SkillCastOrchestrator.TryAwaitTargetRushParryLoop` to retain the normal Start
playback. At Start completion the orchestrator captures the Rush destination,
forces Loop even at close range, and releases Rush movement ownership. A boundary
callback binds Impact before the graph advances, preventing a long frame from
skipping the first Loop cycle. The attack revalidates the guard route, starts the approach motor, and
clears the handoff flag through request-checked suspension. One playback request
and the original cost transaction span every phase. Interrupt/disable/rebind or
lost target lifetime release pending waits as well as running approach motors.

Loop → Hit captures Inherit/Custom duration while still in Loop, then calls the
request-checked manager/orchestrator `TryBeginTargetRushParryHit`. Rush relinquishes
movement/navigation and permanently marks this cast as Hit before the Parry motor
acquires its scope. The Brain adopts the prepared Hit pose through
`AnimationPlaybackOptions.PreparedState`, preserving its time, media ownership and
current weight. With no existing pre-blend it creates a zero-weight Hit at time zero.
The approach clock interpolates the Hit time to Impact and its weight to one while
retaining the outgoing Loop poses. Hit root motion stays disabled until approach
ends. Continue restores Hit speed/root motion and suppresses the selected hitbox
steps; it does not reacquire Rush pursuit. Interrupt follows normal cancellation.
Hit gameplay events retain their normal timing/cost settlement; the accepted guard
suppresses its strike through the existing execution interception. Temporary Hit
states retain their final pose during the next crossfade, then presentation retires
them and their base contribution. Disable/rebind clean them through the same path.
Preflight and authoring require the Hit Impact after the maximum Play Hit time and
before the Hit clip end. Continue requires explicit Hitbox Steps.

All authoring keeps the selected window's owning entry separate from its Impact
entry. Dragging Start Impact into Loop or Loop Impact into Hit changes phase and local time atomically
in one Undo group; Open/Close remain in Start. Existing draft snapshot strings
receive only the missing zero-valued field on reload, preserving unsaved edits
and real external conflicts.

## Playback watchdog clock (2026-10-23)

Chain/utility playback and formation warp use `AnimationPlaybackWatchdog` with
`CharacterAnimBrain.AnimationDeltaTime`. This is Unity's clamped game delta,
scaled by world slow when the actor uses it. Do not schedule these timeouts from
`AnimationTime`/`WorldTime`: WorldTime advances by unscaled elapsed time and can
outrun a playable during a render hitch or when Time.timeScale is below one.

The budget remains clip duration divided by playback speed plus the existing
grace. It advances once per frame, excludes the start frame, and expires only
when an earlier frame exhausted it. This gives the Animator a chance to deliver
cast/end events after Update or a Behavior Tree tick. Pause freezes the budget;
repeated same-frame task ticks cannot spend it twice. A stalled graph still
expires without requiring progress callbacks. The Brain retains its existing
choice to complete a released request or interrupt an unreleased one; formation
retains its owned cleanup and retry cooldown. WorldTime itself is unchanged.

## Presentation disposal during model rebind (2026-10-23)

`CharacterAnimationPresentation.DisposePresentationLayers` stops and clears its
layers, then releases the owned full-body mask without assigning a null mask to
the old layer. The native layer keeps its copied mask at zero weight until the
next bind installs a new mask. This avoids Animancer's static default-mask path
when that Unity object has been destroyed by scene unload without domain reload;
the previous null assignment could throw repeatedly and prevent utility warp
playback from initializing in MapRun.

## Queued callback lifetime (2026-10-21)

`AnimationTimelineBinding` checks the Unity host's lifetime as well as the playback
generation/lease before invoking callbacks. State-bound marker and end callbacks
also require a valid playable. Animancer can retain an invocation after an EditMode
fixture has destroyed its Brain/profile; ordinary MonoBehaviours do not always
receive teardown messages in EditMode. Such invocations must do nothing, including
not publishing cast/completion signals or re-entering locomotion with a destroyed
profile. Explicit lease release still removes dead states from bookkeeping.

`CharacterAnimBrainSmokeTests.QueuedCallbacksCannotOutliveTheirOwnerOrPlayable`
covers destruction of the Brain, the playable, and the entire fixture while keeping
the original delegates. Existing cancellation, replay and binding-generation rules
are unchanged. No serialized fields, animation assets or prefab bindings change.

## Action acceptance (2026-10-06)

Gameplay conflicts and cancellations come from CharacterActionPolicy. Animation transition
authority still handles Chain, cinematic and life overrides. Skill playback checks its clip,
transition authority and state exit, then prepares its Animancer state before invoking the
acceptance callback. Gameplay cancellations run before playback and start signals.
SkillCastOrchestrator invokes acceptance at most once and refuses recursive starts while
preparing a command. OnStarted remains the post-playback notification. Failures after
acceptance do not restore earlier Reload/Sprint; resource settlement remains unchanged.
Manual Chain intro uses the same ordering: clip/state preflight, acceptance callback,
then playback. Existing Chain/cinematic interruption priority is preserved.

## Crouch / Slide locomotion

StateHub projects the movement owner's Crouch/Slide flags through CharacterAnimDriver
into CharacterAnimBrain. Live locomotion selects optional `slide`, `crouchMove`, or
`crouchIdle` transitions before Sprint/ordinary locomotion. Missing clips fall back
to the existing directional mixer. These are in-place layer-0 transitions and do not
acquire exclusive locomotion, movement locks, or root motion; upper-body aim/fire/reload
continues through the existing action layers. Repeated frames retain the same clip
state rather than restarting it. Down/death and exclusive states retain precedence.
Slide intent also exits active Dash playback immediately through the guarded Dash
end path. This handles Ctrl during Dash without waiting for the dash animation timer;
other locomotion states are not forced out by this check.

Upper-body Reload can begin during Slide and continues when Slide starts; it
uses its existing action layer over the Slide clip without restarting or canceling
the weapon's reload. Full-body Reload remains an exclusive locomotion state.

## Sprint presentation

CharacterAnimDriver passes StateHub.IsSprinting to Brain with the existing move
speed/direction inputs. Live locomotion plays the optional profile `sprint`
ClipTransition throughout Sprint, regardless of facing or local movement direction.
Turning does not select the directional mixer or restart the run clip. A missing
sprint clip falls back to the normal mixer. Exiting Sprint blends back
without replaying Dash or claiming root motion. Gameplay speed stays in the
movement module. Roma uses the looping, in-place `Roma_Run` clip for all directions.

Roma's updated forward Dash export (0.6 seconds, with both arm/forearm `twist_2`
bones) is authored to hand off to the start of Run. Its Sprint transition starts
at normalized time 0 and crossfades for 0.15 seconds; Dash fades out while Run
fades in on the locomotion layer. Keep this entry pose when replacing either
clip. The older forward Dash export produced a 91.7-degree upper-arm flip during
the fade when aiming was inactive. The backward Dash still uses its older
skeleton export and must be checked independently when reauthored.

`RomaDashRunAnimationTests` evaluates the production model/profile through Brain
at 30, 60 and 120 Hz in both directions, asserting an overlapping fade and bounded
arm rotation through the handoff and subsequent Run loop.

## Animancer package

The project embeds Animancer **8.4.0** at `Packages/com.kybernetik.animancer`.
It was imported from `origin/v-asset`, commit
`d7510a2bc13649a9a6352e744109e1573ac74683`, on 2026-09-30, replacing 8.2.3.
The package includes its Runtime, Editor, Art, and optional `Samples~` files.

That source snapshot retained three obsolete 8.2.3 files. The import removes
`AnimancerEventParameterTypes.cs` (duplicate event parameter classes),
`TransitionLibraryEditorData.cs` (replaced by the new editor data classes),
and `Read Me v8.2.3.asset`, together with their metadata. No project scene or
asset references their old GUIDs. Other package files retain the source snapshot.
Project Animancer settings and other package versions remain as configured on
the current branch.

## Presentation transitions

`CharacterAnimationPresentation` owns layer masks, action fades and deferred
destruction of temporary animation states. `CharacterAnimBrain.Transitions.cs` is
the public facade and playback factory. Clip states use `AnimationPlayback`;
continuous mixers and sampled Parry/struggle poses use Presentation directly.
`CharacterAnimationTransitionPolicy` separates locomotion admission from
`AllowsAction` for Shoot, Reload and CommanParry. Each state retains clip and lock checks.

The configured locomotion/action indices keep their existing meanings. The Brain
reserves `max(locomotionLayerIndex, actionLayerIndex) + 1` for full-body actions,
above the upper-body layer. Do not use that layer for other systems. Masks stay
fixed for a binding: the profile's upper-body mask and a Brain-owned full-body
mask. CommanParry uses the latter. Completion/interruption fades its layer without
changing either mask; shooting/reloading can start underneath during the fade.

Existing profile/transition durations remain in use, including explicit Dash/Parry
durations and Stage Intro's intentional cut. CommanParry uses its authored End Time.
Presentation restores authored transition events on every replay before Timeline
attaches the new callbacks. This preserves End Time after cleanup has detached the
previous event sequence; Animancer only initializes that sequence when creating a state.
Gameplay events, locks and root-motion ownership end at the state transition;
visual fading does not extend them. Parry's sampled pose stays frozen on exit.
Temporary enemy struggle states remain frozen and event-free until both weight and
target weight are zero, then are destroyed. Replaying a state through the central
entry point cancels its old cleanup. Disable clears pending cleanup and action
weights; rebind/destruction also release the owned mask.

Weapon aim reads each firing state's weight and clip phase, then attenuates by
full-body coverage and visible locomotion. Aerial skill loops allow aim during
their exclusive playback. Upper-body slide reload uses a synchronized two-clip
mixer with one set of gameplay callbacks.

## Playback flow

Character animation playback uses one command path:

```text
Gameplay system -> StateHub or controller -> CharacterAnimDriver -> CharacterAnimBrain
```

## Internal modules

Each character uses one `CharacterAnimBrain` component. It binds the character's
profile and model, applies transition priority and root-motion policy, and updates
the locomotion and action layers. Plain C# objects handle the playback details.

| Module | Responsibility |
| --- | --- |
| `CharacterAnimationBinding` | Resolve context/Animancer, cache Animator/profile/graph and publish a generation-stamped reference snapshot. |
| `CharacterAnimationPresentation` | Plays clips, manages masks and fades, reads visual aim and locomotion weights, and retires temporary poses. |
| `PlaybackSessionCoordinator` | Own Skill, Utility, Chain and SpecialReaction channels, terminal-once close and the CommanParry control lease. |
| `AnimationTimelineBinding` | Collects skill marker names, binds authored and fallback pre-cast markers and clip VFX, and ties callbacks and VFX sessions to their playback generation. |
| `PlaybackSignalDispatcher` | Defer immutable notifications until a command/transition has settled; preserve order during reentrant dispatch. |
| `AnimationPlayback` | One clip slot: authored events, timing overrides, callback identity and clip VFX cleanup. |
| `SkillPlaybackTiming` | Holds the attack clip before Cast, controls approach and motor-driven Impact timing, and samples the optional enemy struggle pose. Its lifetime ends with the skill request. |
| `TargetRushPlayback` | Created for a Rush request. Owns Start/Loop/Hit phase, the sampled Hit pose and time, and the gameplay, VFX and audio markers already consumed. |
| `AerialSkillPlayback` | Created for an Aerial request. Plays takeoff and hover, reads the phase from `SkillAerialRuntime`, and hands Cast to the shared attack clip. Disposes the runtime on exit. |
| `ChainPlayback` | Uses the character's Chain channel for skill, warp and cutscene playback. Configures events, delivers Cast and Advance, and resolves a stalled clip using the actor's animation clock. |
| `SingleClipActionState` / `SingleClipLocomotionState` | Shared entry/exit lifecycle for simple states, with hooks for action rules. |
| `AnimationMixerInput` | Shared directional snapping and exponential smoothing; each mixer retains its own tuning. |

`Locomotion_Skill` closes the Skill request and owns the common attack clip,
including the handoff from a cutscene. It creates `SkillPlaybackTiming` when
a hold or approach needs it. During enemy struggle the public skill clock keeps
the attack time captured on entry while the temporary pose loops on actor time.
`MeleeController` chooses combo steps.
`Locomotion_Chain` controls entry, exit and exclusive root motion. A watchdog
timeout before Cast interrupts the request. After Cast, timeout delivers any
owed Advance before completion. The Parry state holds its request ID, profile
snapshot and timers. The Special Reaction state holds its fallback duration and
interrupt reason. `CommanParry` uses its existing action-layer control lease.

`GetDiagnosticSnapshot()` is internal and available through the existing reflection
test/tool pattern. It returns state/mode, binding and session generations, layer
weights, pending signals/temporary cleanup, callback leases and animation VFX leases.

## Character profile coverage

The table records the production profiles and their bindings at the time of the
playback extraction. All nine use the directional locomotion mixer. Roma has a
dedicated sprint clip, `Roma_Run`. The other eight keep the mixer for sprint.
Dash below refers to a forward dash. The warp check uses Chain Warp Out.

| Animation profile | Character prefab or stats binding | Forward dash | Stage Intro | Parry / Chain Warp Out | Special Reaction |
| --- | --- | --- | --- | --- | --- |
| Aires | `Aires` via `ChaDef.Aires` | `Feno_DashFoward` | `Aires_Intro.Stand` | Both play | `Aires_MiniStune` |
| Feno | `Feno` via `ChaDef.Feno`, also the `Ally` prefab default | `Feno_DashFoward` | `Feno_Intro_Sit` | Both play | `Feno_Stund` |
| Milano | `Milano` via `ChaDef.Milano` | `Roma_RolL_Forward` | `Milano_Intro_Stand` | Both play | `Roma_MiniStune` |
| Roma | `Roma`, `Dorothy`, `Abbygail`, `Roger`, `Noemi`, `Enemy_M_GR_01/02 Variant`, `Enemy_Base` default and `GRS_02` via `Stats_NB_GRS_02` | `Roma_RolL_Forward` | `Roma_Intro_Sit` | Both play | `Roma_MiniStune` |
| MinigunTerret | Inspector override on `MinigunTerret_Summon` | Keeps locomotion | `Milano_Intro_Stand` | Both decline | Timed fallback |
| Rector | `Rector` via `Enemy_B_GR_01 Stats` or `Stats_NB_GR_02_Rector` | Keeps locomotion | Holds idle mixer | Both decline | `Rector_MiniStun` |
| GRS02 | `GRS_02` via `ChaDef.GRS02` | Keeps locomotion | Holds idle mixer | Both decline | `GRS02_knockBack` |
| XGRH01 | `XGRH01_TestModel` via `ChaDef.XGRH01` or `XGRH01_TrainingStats` | Keeps locomotion | Holds idle mixer | Both decline | `XGRH01_Knockback` |
| M_GR04 | `M_GR04` via `M_GR04.Def` or `Enemy_E_GR_01 Stats` | Keeps locomotion | Holds idle mixer | Both decline | `M_GR04_Stune` |

The other optional clip slots on these profiles are listed below. Gameplay status
and the animation assigned to show it are configured separately.

| Profile | Other authored animation clips |
| --- | --- |
| Aires, Feno | Shoot pulse and hold, reload, crawl intro, stun, root, freeze, knockback and death |
| Milano | Shoot pulse and hold, reload, crawl intro, stun, freeze, knockback and death |
| Roma | Crouch idle and move, slide, CommanParry, shoot pulse and hold, reload, crawl intro, stun, freeze, knockback and death |
| MinigunTerret | Shoot pulse and hold |
| Rector | Stun, root, freeze, ChainReady, knockback and death |
| GRS02 | Stun, knockback and death |
| XGRH01 | Stun, ChainReady and knockback |
| M_GR04 | Stun, root, freeze and death |

Crouch and slide use directional locomotion when their optional clips are absent.
Downed locomotion goes directly to its crawl mixer when it has no intro clip.
A missing Special Reaction clip
keeps the gameplay lock for the requested fallback duration and emits completion
once. A completion listener can enter ChainReady when the profile provides that pose.
Rush and Aerial are selected by the skill definition. Aires uses Aerial for
[`Aires_Skill_2`](../../Assets/Data/Skills/Aires/Aires_Skill_2.asset).

The before/after comparison applies each production profile to a fresh Animancer
test rig and records admission, active mode, base-layer clip or mixer,
root-motion flag and emitted signals. The same commands were also replayed after
the extraction with each of the nine prefab models bound to the rig's Animator.
Their results matched the reference in every row. The Aires Play Mode suite additionally
exercises the character in `Assets/Scenes/TestSkill.unity`. The Target Rush suite
checks sampled Hit timing, event ordering, Parry and cleanup. The Chain Play Mode
tests freeze a clip on either side of Cast and let the watchdog expire.

## Adding a simple clip state

Use the matching single-clip base and provide the existing profile transition.
The slot clones the authored sequence on every play, applies optional timing
settings, binds VFX/OnEnd and rejects stale callbacks. For example, a new
locomotion state can use this pattern (the transition is supplied by its caller):

```csharp
private sealed class Locomotion_Example : SingleClipLocomotionState
{
    private readonly ClipTransition clip;
    public Locomotion_Example(CharacterAnimBrain owner, ClipTransition clip) : base(owner)
        => this.clip = clip;
    public override bool CanEnterState => clip != null && clip.IsValid;
    protected override void EnterPlayback()
        => playback.Play(new AnimationPlaybackOptions { Transition = clip }, onEnd: endCallback);
    protected override void OnPlaybackEnd()
        => owner.TrySetLocomotionState(owner.IsDowned ? owner.crawlState : owner.locomotion);
}
```

Override `ExitPlayback` for gameplay/root-motion cleanup and request closure.
The base stops clip callbacks/VFX first. SessionCoordinator closes the request;
SignalDispatcher publishes its terminal after the transition scope ends. The
slot itself never emits a terminal or destroys an outgoing pose.

Options are runtime data, not serialized authoring. Omitted timing overrides
preserve transition settings and existing action-layer fades. `Duration` converts
clip length to speed; `NormalizedStart`, `Speed` and `FadeDuration` are explicit
overrides. `HoldLastFrame` serves Dead, StageIntro and Knockback. Set
`InvokeAuthoredEnd` when the state previously invoked authored end callbacks
(Skill, Utility and Chain); simple states retain their previous replacement behavior.
Use `configureEvents` for cast/advance/timeline rules rather than constructing a
second sequence or assigning `OnEnd`. Authored multicast callbacks check identity
between subscribers, and exceptions do not drop the remaining valid subscribers.

Each slot owns a generation and a Timeline lease in addition to binding/session
identity. An old slot's `Stop` cannot detach a newer slot's callbacks when Animancer
reuses the same state. `Stop` and `EndVfx` are repeatable. `EndVfx` lets Reload stop
its effects before the state exits. Shared transition assets never hold actor callbacks.

Utility, SpecialReaction, Reload, CommanParry, ShootPulse, Dead, StageIntro, Dash
and Knockback use the shared bases. Skill and Chain retain their custom state
lifecycle and use slots only for clip playback. Skill cutscene/main are sequential
phases of one slot; request VFX remain owned by Timeline across the phase change.
Its concurrent temporary struggle pose stays with Presentation retirement. Crawl
uses a slot for its intro and keeps its continuous mixer. Parry, Live and ShootHold
keep their existing continuous or manually sampled lifecycle.

No Transition Library, new prefab component or asset migration is required.
`ReloadAnimationPlayback` was removed; command movement/rotation tokens now live
directly in SessionCoordinator. Private forwarding wrappers were removed while
public APIs remain.

## Ownership

- `StateHub` owns gameplay state and continuous animation intent.
- `CharacterAnimDriver` is the only component that issues playback or mutation
  commands to `CharacterAnimBrain`.
- `CharacterAnimBrain` remains the playback engine and observable event source.
- Other systems may read Brain state, sample normalized time, and subscribe to
  Brain events. They must route playback and mutation commands through Driver.

## Status Locomotion

`CharacterAnimDriver` owns status locomotion intent resolution. It subscribes to
`StatusEffectController.EffectsChanged` and holds external/stagger reaction state.
`StatusLocomotionIntentResolver` (pure class) merges active effects, external
reactions, and stagger reactions by priority into a single intent pose.
Driver sends the resolved intent to Brain via `SetStatusLocomotionIntent`.
Brain still owns clip-availability fallback and reconciles the intent after
exclusive states (knockback, skill) end.

External callers (`StaggerMeter`, `CharacterKnockbackMotor`) continue to call
`Driver.SetExternalStatusLocomotion` / `Driver.SetStaggerStatusLocomotion` with
unchanged signatures.

## Melee Combo

`MeleeController` owns melee combo policy. It holds a `MeleeComboSession` (pure
class) that tracks the active combo, step index, input buffer, chain window, and
repeat logic. `MeleeType` is a top-level enum (no longer nested in Brain).

Flow: `StateHub.RequestMeleePress(type)` → `MeleeController` selects a step →
`CharacterSkillManager.TryStartMeleeStep` → Driver → the shared Skill playback
channel. `SkillExecutionKind.BasicMelee` keeps the observable animation mode and
playback kind as Melee. `Locomotion_Skill` binds the skill's hit/VFX timeline and
the combo's chain-window callbacks; there is no separate Melee playback state.
The controller handles chain windows and terminal playback signals, closes the
previous execution, and requests the next skill. Callbacks capture request IDs
so a previous step cannot release, advance, or terminate the next step.

`CharacterAnimDriver.Brain` exposes the resolved Brain for read and event access.
The Driver command facade mirrors the Brain command signatures so request ids,
timing, root-motion flags, and return values remain unchanged.

## StateHub Intent

The Driver pushes continuous intent in `Update` at execution order **1000**,
after normal movement writers. Brain runs its FSM/mixers once in `Update` at
**1100**. Both attributes and script `.meta` overrides use those values:

- `MoveSpeed01`
- `MoveDirLocal`
- fire-hold context

Movement systems write speed and local direction to `StateHub`; they do not
write locomotion properties on Brain directly. A movement writer added later must
run before order 1000 to meet the same-frame contract. Mixers keep their previous
smoothing and use `ctx.UsesWorldSlow` through the Brain's animation clock.

`StateHub.LifeStateChanged` is the primary animation source for down, revive,
and dead transitions. Driver subscribes to `HealthSystem` life events only when
no `StateHub` is available, so a transition is never handled by both sources.
Other audio and gameplay subscribers continue to use `HealthSystem` events.

## Internal Playback Channels

`PlaybackSessionCoordinator` owns the internal `PlaybackChannel` instances for
skill, utility, chain and special reaction playback. Each channel wraps a
`PlaybackRequestState` with a `PlaybackKind` tag and shared lifecycle helpers.
Callback tokens contain channel identity, request ID, playback generation and
binding generation. Reusing an ID or rebinding the same Animator cannot revive a
previous callback. Timeline end handlers check again after authored callbacks,
which may cancel or start another playback. Accepted replacement of the same
channel exits the old state before arming the new request.

The public event surface (`SkillCastMomentReached`, `SkillCompleted`,
`SkillCastInterrupted`, `ChainCastMomentReached`, `ChainPlaybackCompleted`,
`ChainPlaybackInterrupted`, `PlaybackEvent`) is unchanged.

## Transition Priority

`CharacterAnimationTransitionPolicy` is the single place that decides whether one
animation mode may take locomotion from another. It is pure and stateless, so it
is directly table-testable, and it speaks in `CharacterAnimationMode` +
`CharacterAnimationTransitionReason`.

It owns **admission only**. Whether a state has a valid clip, and whether a state
is currently refusing to exit (a full-body reload inside its locked window, the
chain before `AllowChainStateExit`), stays with the state that owns that data.
What a caller observes is therefore `policy AND state checks` — a `true` from the
policy only means no priority rule objects.

The Brain exposes `CurrentAnimationMode` and routes every start command through
it. Commands that stop or cancel rather than start a mode use
`AllowsExternalCommand`, which is the chain-ownership rule on its own.

Rules, in the order they are applied:

1. Death is absorbing — nothing else begins once the death pose owns locomotion.
2. Chain playback yields only to `LifeStateOverride`, `CinematicOverride`, or
   `ExternalControlLoss`. A status effect does not qualify: a stun cannot cut a
   chain attack short.
3. One chain at a time.
4. A skill will not start on top of a skill, utility, or chain. Utility carries
   no such restriction, which is what lets a chain warp-out interrupt a skill.
5. A downed character refuses skill, utility, chain, full-body reload, and
   knockback. Dash and melee never carried a downed check.
6. Knockback needs a character that is still standing.
7. A hard status pose (stun, mini-stun, freeze, chain-ready) overrides anything
   except knockback; a soft pose only decorates an otherwise idle character.

Changing gameplay priority means changing this policy **and** the table in
`CharacterAnimationTransitionPolicyTests`, which was captured from the
implementation that predates the policy. See `Docs/VALIDATION.md`.

## Root Motion Ownership

`RootMotionPolicy` is an immutable value — `Active`, `PlanarOnly`, `ApplyYaw`,
`IgnoreCharacterCollision` — published by the Brain as one unit through a single
mutation point. Publishing the four flags together is the point: `Active` used to
be set by `EnterExclusiveLocomotion` while the shape flags were set by the
per-playback helpers, so an adapter could see root motion active while the shape
still described the previous playback.

The Brain **declares**; an adapter **applies**:

- `RootMotionCCDriver` for CharacterController actors
- `RootMotionNavMeshDriver` for NavMesh actors

Adapters call `RegisterRootMotionAdapter` and receive the current policy
immediately, so one attached mid-playback is not left a frame behind. While at
least one adapter is registered, only the adapter writes
`Animator.applyRootMotion`, moves the transform, and drives NavMeshAgent
`isStopped`/`updatePosition`/`updateRotation` and the collision-ignore token.

An adapter must release what it took **before** it stops owning it. That applies
to three moments, and all three are the same rule:

- **Unregistering** (`OnDisable`/`OnDestroy`) — restore the agent flags and the
  collision override first, or the actor stays frozen. A model rebuild disables
  the old driver exactly this way.
- **Rebinding** (`Configure`) — release the *previous* agent or CharacterController
  before pointing at the new one, then re-enter if the policy is still active.
  Rebinding first would strand the old one with nobody left to restore it.
- **Re-entering** — an adapter must never cache over its own overrides. Entering
  root motion twice without an intervening exit would capture
  `isStopped`/`updatePosition`/`updateRotation` as they were *left by the driver*
  and treat them as the agent's own settings, so the eventual restore re-applies
  them instead of undoing them. `RootMotionNavMeshDriver` guards this with
  `_hasCachedAgentState` so call order cannot break it.

When the last adapter unregisters, the Brain re-asserts the declared policy onto
the Animator instead of inheriting whatever the departing adapter left.

With **no** adapter registered the Brain writes `Animator.applyRootMotion`
itself, so Unity's built-in root motion still moves the Animator's transform.
That fallback is what characters with no adapter — summons, turrets, and any
prefab without a `CharacterVisualController` to attach one — have always used.

`RootMotionActive`, `RootMotionPlanarOnly`, `RootMotionYawActive`, and
`RootMotionIgnoresCharacterCollision` remain as a read-only façade over the
policy for existing consumers (movement, formation, targeting, interruption, the
vertical motor). They cannot disagree with the policy because they read from it.

## Playback Signal Dispatch

`PlaybackEvent` is the canonical stream. Every legacy per-subsystem event is
fanned out from it in one place — `RaisePlaybackSignal` in
`CharacterAnimBrain.PlaybackSignals.cs` — so a new phase or kind is wired once.
Utility and Chain warps both report `PlaybackKind.Warp` (2). Each warp command
selects its authored In or Out clip and cast point. Chain playback sets
`PlaybackSignal.IsChain` when it emits the signal, so queued events keep their
origin after the request closes. Utility warps invoke the skill callbacks and
Chain warps invoke the chain callbacks.

Signals raised while the locomotion state machine is mid-transition are queued
and flushed once the outermost transition has settled. This matters because
Animancer's `StateMachine.ForceSetState` calls `OnExitState` **before** it
reassigns `CurrentState`: a terminal event raised from inside `OnExitState`
would otherwise reach handlers while `IsChainPlaybackActive` /
`IsSkillPlaybackActive` still reported the finished playback as running, and any
handler that reacted by starting the next playback was rejected.

Guarantees:

- A handler for `ChainPlaybackCompleted` / `SkillCompleted` /
  `SkillCastInterrupted` may start the next playback immediately, in the same
  frame and the same call stack when the new current state permits it. Death and
  cinematic takeovers are already in place when interruption callbacks run.
- Queue order is preserved, so the observable event order is unchanged.
- Each request produces at most one terminal (`Completed` or `Interrupted`).
  This is enforced by `PlaybackRequestState`'s status machine
  (`Idle -> Started -> CastReleased -> Completed | Interrupted`), not by each
  call site recomputing it, so two teardown paths racing the same request in one
  frame still produce exactly one event.
- A completed request has always seen its cast moment, and a completed chain has
  always seen its advance moment: any beat the clip did not reach is delivered,
  in clip order, before the terminal.
- Explicit `CancelSkillCastRequest`, `CancelUtilityCastRequest` and
  `CancelChainPlaybackRequest` each send one `Interrupted` for the matching open
  request, after the old state exits and its resources are released. Repeated or
  mismatched cancellation does nothing. Requestless legacy playback keeps its
  separate completion behavior.
- Canonical, legacy, timeline/VFX, special-reaction and root-motion notifications
  invoke subscribers separately. Exceptions are logged; later subscribers and
  queued notifications still run. Notification payloads retain the original
  request identity even when a subscriber starts another playback.
- Disable/destruction reject reentrant playback while draining cleanup. Re-enable
  invalidates the binding and permits initialization again.

Command scopes include session close, resource release and state entry.
All locomotion transitions go through `TrySetLocomotionState`,
`TryResetLocomotionState`, and `ForceSetLocomotionState`, which own that
transition scope. Do not call `locomotionSM.TrySetState` and friends directly.

## Exclusive Locomotion Ownership

Skill, utility, chain, melee, full-body reload, knockback, stage intro, and hard
status poses take exclusive ownership of locomotion through
`EnterExclusiveLocomotion`, which returns the previous
`Animator.applyRootMotion`. **Every `EnterExclusiveLocomotion` must be paired
with an `ExitExclusiveLocomotion(previous)` in the state's `OnExitState`**, or
root motion stays disabled for the rest of the run — a NavMesh root-motion
driver never gets it back. `Locomotion_Dead` is the one exception: its
`CanExitState` is `false` during gameplay; binding teardown can force it out
and release its callback lease.

Soft status poses do not take exclusive ownership and therefore have nothing to
restore. Disabling the Brain releases exclusive locomotion as part of teardown,
so a disabled-then-re-enabled character is never parked in a state whose request
has already been cleared.

Teardown must first release every state that can *refuse* to exit — the chain
before `AllowChainStateExit`, and either reload state inside its `_lockExit`
window — or the transition silently fails and the state stays parked. Binding
teardown uses an internal unbound state which does not evaluate a destroyed model.
Re-enable rebuilds the binding, even if its Animator/profile references are unchanged.

## Context Resolution

Character prefabs must expose both `CharacterAnimDriver` and
`CharacterAnimBrain` through `CharacteContext`. Common systems resolve commands
from `ctx.AnimDriver` and read/event access from `ctx.AnimBrain` or
`ctx.AnimDriver.Brain`.

## Animation Binding

`CharacterAnimationBinding` caches context, Animancer, its graph, Animator and
profile, and supplies a `CharacterAnimationBindingSnapshot` to presentation and
timeline modules. Its per-frame initialization check is reference
comparisons only — no `GetComponent` walk and no `ctx.ResolveReferences()` — so
the steady-state cost does not scale with how many context references a prefab
leaves unassigned. (An unassigned reference makes `ResolveActorComponent` run a
full self/children/parent search *every* time it is asked, which is why this was
worth moving off the hot path.)

The full resolve runs only when:

- the Brain has not initialized yet (so a prefab whose references arrive late
  keeps retrying every frame until it succeeds),
- `animancer.Animator` no longer matches the bound `Animator` — a rebuilt model,
- the resolved profile no longer matches the bound profile — a Morph override
  through `SetAnimProfileOverride`, or a swapped `baseStats.animProfile`,
- the `AnimancerComponent` or bound `Animator` was destroyed,
- `OnEnable`, or
- something calls `InvalidateAnimationBinding()` explicitly.

`CharacterVisualController.ConfigureAnimatorRuntime` calls
`ctx.AnimDriver.InvalidateAnimationBinding()` after repointing the rig. The Brain
would notice a changed `Animator` instance on its own; the explicit call also
covers the same `Animator` coming back with a new controller or avatar.

Rebind exits the old states and releases callback/VFX/presentation resources before
building replacements. Open requests close once; their terminal notifications drain
after the new binding is ready. Explicit invalidation increments the generation even
if references are unchanged. Destroying a model releases the old session while
waiting for its replacement. If fallback finds multiple Animancer components, bind
the intended one explicitly on Brain; it reports the ambiguity instead of choosing
the first child.

The Driver emits one warning in Editor or Development builds when a facade
command is called without a resolved Brain.

## Special Point Reaction

The Special Point Mini Stun is a dedicated one-shot playback
(`CharacterAnimBrain.Locomotion_SpecialReaction`), not an extension of
`Locomotion_StatusEffect`. Status locomotion is intent-driven: it holds a pose for
as long as the intent says so, runs with `usesRootMotion: false`, and has no
notion of a clip finishing. The reaction needs request identity, complete root
motion, a terminal callback, and a watchdog, and widening the status state to
cover both would have changed every generic Mini Stun in the game.

Commands go through the Driver like every other playback:

```text
SpecialShootPointController
    -> CharacterAnimDriver.TryPlaySpecialReaction(requestId, missingClipFallbackSeconds)
    -> CharacterAnimBrain.TryPlaySpecialReaction
    -> Locomotion_SpecialReaction
    -> SpecialReactionCompleted(requestId) / SpecialReactionInterrupted(requestId, reason)
```

### Priority

`CharacterAnimationMode.SpecialReaction` and
`CharacterAnimationTransitionReason.SpecialReactionOverride` place the reaction in
the table as:

```text
Death / Down > Cutscene > active Chain Attack > Special Point Mini Stun > every other reaction
```

The reaction starts over locomotion, crawl, dash, reload, melee, skill, utility,
knockback, and both status modes. It is refused over `Dead`, `StageIntro`, a
downed character, and — through `AllowsExternalCommand`, which does not admit
`SpecialReactionOverride` — an active chain. Once it owns locomotion only
`LifeStateOverride` and `CinematicOverride` may cut it short; `StatusOverride` and
`ExternalControlLoss` deliberately may not, because the reaction *is* the stagger
reaction. `SpecialPointReactionPrioritySmokeTests` asserts the whole table.

`TryPlaySpecialReaction` returns `false` only for those refusals. A **missing clip
is not a refusal**: the state holds the gameplay lock for the profile's
`missingClipFallbackSeconds`, logs one warning, and then completes normally, so the
ChainReady handoff still happens.

### Root motion

The reaction is the first playback to need full animation translation — Y
included — *and* animation yaw. `RootMotionPolicy.WithShape` previously coupled
yaw to `planarOnly`, so a four-argument overload now authors `planarOnly`,
`applyYaw`, `ignoreCharacterCollision`, and `environmentSafe` independently. The
two-argument overload still couples yaw to planar motion for existing skill and
chain playback.

Both root-motion adapters submit translation to `ctx.MovementMotor`.
`RootMotionNavMeshDriver` requests collision sliding on every playback, including Skill
and Chain Attack. When `ctx.cc` exists the motor uses `CharacterController.Move`.
The NavMesh adapter holds a motor-owned suspension token. This also covers allies
whose animated model body is a trigger. An enabled controller can live on the
context root or below it; resolved movement is applied to the whole actor.

Without a controller, the motor sweeps the solid `CharacterPositionCollider`
against `environmentCollisionMask`. It slides the remaining translation along
blocking surfaces and sweeps each segment again, so downward animation can move
along the floor without crossing walls. Missing/disabled/trigger-only bodies
stop translation with a warning instead of applying unchecked movement. A
disabled controller also stops translation. Trigger volumes do not block sweeps.

`IgnoreCharacterCollision` excludes the Player, Enemy, and Ally layers only.
Controller exclusions already owned by other systems are preserved and restored
after the move. Put blocking world geometry on world layers with solid colliders;
controller movement uses the controller's collision settings, while body sweeps
use the driver's mask. Model rebuilds copy that mask, padding, and recovery radius.

`RootMotionPolicy.EnvironmentSafe` now only opts into recovery to a nearby valid
NavMesh position at the end of playback. Collision safety does not depend on this
flag. `ResyncAgent` alone cannot recover an actor that is no longer on the mesh.
Exit recovery waits when another movement owner still holds the transform; that
owner retains responsibility for its landing/recovery.

Adapters report full-Y ownership to the motor whenever their policy changes.
`CharacterVerticalMotor` reads this shared state: planar clips permit gravity,
while full-Y clips suppress it. Disable, destruction and model rebind release the
adapter's ownership and navigation token. The motor restores the original agent
flags only after the relevant remaining owners have released their tokens.

`RootMotionCollisionTests` covers ordinary playback against thin walls, controller
bodies on the root and children, trigger model bodies, floor and corner sliding,
character exclusions, dense hit-zone colliders, and settings copied on rebind.

The flag is latched on every *active* policy publish rather than read once at
entry: the Brain publishes `Active` from `EnterExclusiveLocomotion` and the shape
flags a moment later, so the first publish of a playback always still carries the
previous shape.

### Handoff to ChainReady

`CompleteNow` leaves the state *before* the completion signal is raised. If the
signal were raised from inside the state, the transition policy would still see
`SpecialReaction` owning locomotion and refuse the ChainReady pose. Because the
whole handoff runs in one call stack — completion → `EndSpecialPointReactionHold`
→ `EnterChainReady` — no frame passes in which AI or NavMesh resumes between the
two states. `StaggerMeter` is the single owner of that suspension across both.

See `Docs/SYSTEMS/SPECIAL_SHOOT_POINTS.md` for the round and stagger contract.

## Defensive Parry

Production timed approach keeps the original attacker's Skill request playing.
`AnimDriver.TryBeginSkillApproach(requestId, endNormalized, duration)` validates that
request, hands root motion to the gameplay motor, and fits the remaining moving
charge segment into the duration with positive playback speed. Ordinary cast-point
and timeline events remain active so costs settle normally; the attack adapter
suppresses the bound damage execution separately. The state restores its previous
playback speed on exit. No held pose or additional attacker animation state is used.
For a Continue Skill Parry window, `TryEndSkillApproach(requestId)` restores the
saved playback speed and root-motion policy without ending the Skill or replaying
its timeline. The gameplay motor releases its navigation/control scope first.
An interrupted/expired request cannot restore root motion onto a different skill.
Movement/outcome/cancellation belong to `DefensiveParryAttack` and its approach
motor; Brain only owns playback. Global pause and actor time still affect both.

`CharacterAnimationMode.Parry` runs Begin, held-pose Loop, Impact and Exit under
one request. AnimDriver owns `TryBeginParry`, `TryParryImpact` and `EndParry`;
Brain exposes `ParryPhase` and terminal `PlaybackKind.Parry` events. Gameplay
contact decisions belong to the interruption controller, not the animation.
The optional charge preparation path in `DefensiveParryAttack` acquires a zero-speed
`SkillPreCastHoldHandle` through AnimDriver at CastStarted, before the first clip
advance. It releases that handle after `SkillDefensiveParrySettings.windupSeconds`
in the caster's time domain, or on reset/invalidated playback. The normalized-zero
command window stays available while payload and charge motion wait. The defender's
Parry request is separate and continues raising its guard during this preparation.
Production Rector sets this duration to zero to preserve continuous skill playback;
the experimental 0.4 s held pose is no longer enabled.
After companion warp arrival (or immediately on accepted Player self guard), a frontal contact may transition Begin directly to Impact,
skipping Loop. `TryParryImpact` accepts Begin or Loop for the matching request;
it rejects other phases and repeated impacts. Arrival and hit geometry remain
controller-owned gates; this does not grant general damage immunity.
Parry excludes ordinary commands and yields to life/cinematic/control-loss
transitions. Its recoil motor owns displacement, with animation root motion off.
`ParryAnimationSettings.beginStartNormalized` selects the first Begin frame; playback
interpolates from there to `guardPoseNormalized`, then holds that pose for Loop.
The production Aires profile uses 0.55 to 0.65 of `Aires_Parry`: the earlier portion
contains a jump, and holding the old 0.35 frame left the model's feet airborne even
while the actor root was correctly grounded. Keep both endpoints within a grounded
guard segment when replacing the clip; disabling root motion does not remove bone animation.
Player fallback shares this Parry request and profile; it does not run the legacy
Player interruption skill or execute an Aires payload. The Player prefab's default
GuardSetting supplies the existing generic Parry clips when its character has no
override. This is prototype clip reuse, not newly authored character-specific guard
animation. Receiver control/reservation and cleanup remain controller responsibilities.
See [Rector Defensive Parry Test](../SYSTEMS/DEFENSIVE_PARRY_TEST.md).

Production skill and character profiles opt in to the same flow used by the test
scene. The party transient-execution scope owns AI/movement suspension without
invincibility or collision exclusion. The controller emits Accepted/Arrived/Impacted/
Finished events; the production Cinemachine extension owns camera presentation.

## StateHub owner notifications

StateHub projections are read-only. WeaponSystem publishes RuntimeStateChanged
when an operation commits (including coroutine steps); StateHub forwards reload
start once from the owner transition. MeleeController, DashSystem and
CharacterKnockbackMotor publish activity changes. HealthSystem publishes its
explicit LifeStateChanged, which StateHub forwards alongside Died. Existing
AnimDriver/AnimBrain request and playback flows are retained.

Debug logging and on-screen rendering now live in StateHubDebugView. StateHub
retains legacy serialized debug fields for migration, without rendering them.
