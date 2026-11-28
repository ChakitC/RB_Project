# Skill System

## Duplicating a skill in the Project window

Duplicate the skill asset, then rename the copy. Unity assigns the copy a unique
skill ID at creation, including new IDs for copied embedded skills that share an
existing ID. The ID stays stable when the file moves or is renamed. A display
name that matched the source filename follows the new filename. A custom display
name stays as authored. The Animation Event VFX Timeline source picker shows the
asset name and adds the display name in parentheses when they differ.

## Aerial Cast recoil distance (2026-11-15)

`SkillAerialTrajectory.Map` scales planar motion only through Impact to reach the
locked aim point. After Impact, it anchors the source displacement relative to
the authored impact sample at that point, rotating it toward aim without scaling.
Forward follow-through, sideways motion and recoil therefore retain their authored
distances regardless of aim range, including zero-distance aim. The character is
not returned to the takeoff point. Vertical correction still blends to supported
landing height, and the existing movement motor still constrains collisions.

## Skills executed by a player Combo Graph (2026-11-14)

Graph nodes reference single Skill assets directly, independently of equipped
slots. Melee nodes use BasicMelee execution; Skill nodes use StandardSkill and
retain native multi-phase playback (including Aerial Start/Loop/Cast and Target
Rush). Both use the shared cast orchestrator, ignore energy and charges, and do
not stamp cooldowns. A graph cast creates an independent runtime instance so it
cannot resize or overwrite normal slot/Helper charge or upgrade state.

Saved upgrades resolve from explicit `upgradeSlotId` / `upgradeOptionId` on the
node. A source must still reference the same Skill. The option's tree override
or the Skill's own tree is used even when the option is unequipped. A Skill with
an upgrade tree needs a valid source; ambiguous IDs and missing progress modules
reject the graph cast. No save format changes are required.

Graph input timing and transition completion are described in
[MELEE_COMBO.md](MELEE_COMBO.md#player-combo-graph-2026-11-14).
Normal slot casting, cooldowns, charge pools, AI and Helper entry points retain
their previous behavior.

## Aires split animation migration (2026-11-12)

`Aires_Skill_2` now references `Aires_Skill_Jump.fbx` directly under
`Assets/Animation/Ch_Aires/Meleecombo/`. Existing subclip names are retained.
Pose matching places the old skill section at a source offset of -134 frames:
Start 1–35, Loop 38–52, Cast 61–125 (60 fps). Start and Loop keep their previous
durations; the new source ends Cast at 1.066667 s instead of 1.25 s.
Impact/cast point are now 0.28125 and turn end is 0.1125, retaining 0.3 s contact
and 0.12 s turn preparation. Loop remains looping; Start keeps original Y,
while Loop/Cast use relative Y to avoid doubling the hover height. Generic
avatar/root `root` and compression tolerances are preserved. No gameplay code,
payload, aim settings, VFX or cutscene references changed.

The following 2026-11-11 timing entry describes the archived combined source.

## Aires revised source animation timing (2026-11-11)

The revised `Aires_MeleeCombo_Test_Root.fbx` ends at frame 270 (60 fps).
Pose comparison with the previous FBX confirms that melee Actions 1/2 and aerial
Start/Loop retain their source timing. Cast now includes a longer follow-through
and recoil. Its importer range is **195–270**, duration **1.25 seconds**, so Unity
does not cut off the return animation at the previous frame 231.

Impact remains source frame **213**, 18 frames / 0.3 seconds into Cast:
`aerial.impactNormalized` and `castPointNormalized` are **0.24**. Cast turn end is
**0.096**, preserving the previous 0.12-second turn preparation. Impact root height
remains 0.7 m. The extended source motion after contact is preserved, including
its additional forward follow-through before recoil. Source clip IDs, melee
hitbox/Parry authoring, and Loop/Cast relative-height import settings are retained.

## Aires aim tracking begins during Start (2026-11-11)

Start now follows the player's live aim with the same damped body yaw as Loop.
The existing `loopTurnSmoothTime` (0.16 s) and `loopTurnMaxSpeed` (720 deg/s)
settings apply to both phases; serialized names are retained. Yaw velocity is
carried across Start -> Loop rather than reset at the transition.

Only rotation is newly admitted during Start. Movement and gunfire still wait
for Loop, the hover timer and marker still begin at Loop, and the authored Start
root motion still owns takeoff displacement. `PlayerMovementCC` yields facing
to the aerial runtime throughout the skill. Pause, menus and Rotate control
blocks still prevent tracking. Cast retains its captured target and eased turn.


## Aires aerial turn smoothing (2026-11-11)

The Aerial Inspector exposes `loopTurnSmoothTime` (0.16 s),
`loopTurnMaxSpeed` (720 deg/s), and `castTurnEndNormalized` (0.2).
Loop uses damped shortest-angle yaw on the actor animation clock and respects
Rotate admission. The upper-body aim rig supplies the remaining yaw toward aim,
distributed across the configured spine/chest bones and limited by the character
profile's maximum upper-body yaw. This extra yaw applies to aerial Loop only.

Cast captures the current body orientation and the accepted aim direction without
snapping the body. Its root-motion evaluation eases from the captured orientation
to the locked direction over the authored preparation window (currently 9.6%
of the revised clip, 0.12 s). Turn completion must be before Impact. Facing then stays fixed through
strike and recoil, regardless of later aim changes. The trajectory and payload use
the locked aim, not the temporarily interpolated body facing. Clip pause/speed
therefore affects turning and movement together. The existing relative-height
import fix and normal gun damage are unchanged.


## Aires Start-to-Loop visual continuity (2026-11-11)

On `Aires_MeleeCombo_Test_Root.fbx`, the `Skill Loop` and `Skill Cast` import
entries must disable **Keep Original Position Y** (`keepOriginalPositionY=false`).
Keep the Y root-motion extraction unbaked (`lockRootHeightY=false`), Loop Time on
for Loop and vertical root motion enabled on the skill. Start retains its original
import settings. Loop/Cast therefore use relative starting height rather than the
absolute height of their frames in the source FBX.

The source Loop starts at Y=3.690284 m. Keeping that original height placed it in
the displayed skeleton on top of the actor's completed takeoff, so the visible
model jumped to about 7.4 m while its controller stayed at 3.7 m. Changing only
Animator.applyRootMotion did not remove this offset. The fix is in those two import
entries; the shared root-motion driver is unchanged. Hover still releases movement
ownership to the player and Cast still uses the sampled source trajectory.


## Aires aerial shoot and aimed dive (2026-11-11)

`Assets/Data/Skills/Aires/Aires_Skill_2.asset` now uses an animation-only aerial
execution. Aires' default **Active** option in `ChaDef.Aires.asset` references it,
replacing Skill 1 in that option at the user's request. The previous Skill 1 tree
override is cleared from that option. Ultimate and Passive entries are unchanged.
The Skill 2 asset GUID and legacy `aires.skill.2.morph` ID remain stable; the old
Morph payload subasset is retained but is no longer assigned.

Press Active once for Start, then move on XZ and aim/fire normally during Loop.
Press Active again to dive early, or wait for the 3-second Loop timeout. A fresh
press during Start queues the dive for Loop entry. Recast belongs to the existing
request and does not reserve/spend another charge or Energy. Takeoff commits the
cost once (currently 10 Energy, 0 cooldown); interruption after takeoff does not
refund the movement benefit. Dive adds **no damage**; ordinary gun shots keep
their existing behavior.

Author the `Aerial` group under **Animation & Timing** in the Skill Inspector:

- Start: `Skill_Start` (frames 135-169) from `Aires_MeleeCombo_Test_Root.fbx`.
- Loop: `Skill Loop` (172-186), with Loop Time enabled in the importer.
- Main Skill Clip: `Skill Cast` (195-270). Keep vertical root motion enabled.
- Defaults: Loop Duration 3 s, Movement Multiplier 1, Max Aim Distance 12 m,
  Ground Mask Default, Max Ground Slope 55 degrees, Ground Probe Height 8 m.
- Impact Normalized 0.24 and Impact Root Height 0.7 m align the strike with the
  ground aim. This is a movement calibration, not a damage event or endpoint.
  Tune it against the actual contact pose if the source animation changes.

The green ground marker follows the live weapon aim, clamps planar range and
requires support, capsule clearance and an unobstructed curved approach. Cast
locks the accepted point. The sampled root trajectory reaches it at Impact and
retains the source clip's recoil/return afterward; it does not pin the actor at
the strike position. Collision uses the existing movement motor. A blocked Cast
ends rather than accumulating correction through geometry. Rejected early aim
consumes that press; invalid aim at timeout ends hover and restores gravity.

Start/Cast block walking and shooting. Loop permits walking, aiming and firing;
other skill/melee/dash/reload/sprint/crouch/slide/chain/parry actions are blocked.
Pause freezes the actor clock; stun, cancellation, disable and binding teardown
release the gravity token and marker. The first version requires a PlayerContext,
CharacterController, movement/vertical motors and weapon aim source. Ally/AI aerial
execution is not implemented. Start/Loop are Inspector transitions; the existing
main skill timeline still authors Cast events only.

## Target Rush: Start / Loop / Hit

Enable **Target Rush** under the Skill Inspector's Animation & Timing section.
Assign Start and Loop transitions; the existing `skillClip` is Hit. Enable Loop
Time on the Loop animation import settings. Existing skills default to disabled;
no asset migration or prefab component is required.

**Hit Pre Blend** optionally mixes in Hit before travel finishes.
Enable it per Skill and set **Hit Blend Lead Time** in actor-clock seconds
(default 0.1 s, finite and positive when enabled). For Travel Duration = 0.25 s
and lead = 0.1 s, blending starts after 0.15 s of Loop travel. A lead longer than
travel is clamped to travel duration. The feature defaults off for existing skills.
**Hit Preblend Mode** selects **Hold First Pose** (the compatible default) or
**Play Hit**. Hold First Pose keeps Hit at time zero. Play Hit advances the Hit
pose using travel elapsed inside the lead interval, multiplied by Hit clip speed;
Hit gameplay, VFX and AudioCue markers run automatically on this same clock;
there is no additional per-skill Hitbox option. Loop still owns phase queries,
Parry offers and movement until arrival, and root displacement stays disabled.
At arrival Hit continues from its current clip time at full weight without a
second fade or replaying gameplay/media. Cast Point can release the payload during
the blend; energy/charge settle once at release while Rush continues moving until
arrival. HitStart at or after Cast Point opens its authored hitbox immediately,
including a window entirely within the blend. A shared-time Cast Point runs before
HitStart. Crossing several markers in one frame executes each once in time order.
Inspector, Timeline Save All and cast preflight reject HitStart before Cast Point
and a lead which consumes the whole Hit clip. Hit Parry windows should retain an
eligible interval after arrival; a window already passed in the clip will not reopen.
Timeline validates the merged Hitbox/Timing working copy before writing any asset;
a rejected save retains all drafts. Move HitStart later or Cast Point earlier;
reduce Hit Blend Lead Time if it consumes the whole clip, then Save All again.
In the Hitbox workspace, Rush skills show a live **Hit timing** guide. The red
region precedes Cast Point; HitStart can coincide with it. Yellow marks estimated
arrival as a visual reference, not a Hitbox limit. Orange marks Cast Point; early hit windows
turn red with **Too early**. Cast Point (Hit clip seconds) and Blend Lead
(actor-clock seconds) can be edited here as undoable drafts. Save All also
rejects HitStart before Cast Point so the payload is armed when its window opens.
This guide is specific to Rush; it does not impose StandardSkill Cast Point
rules on shared Basic Melee assets, whose payloads are armed before playback.
Pause/world slow affect travel, pose time and blending together. A frame crossing
the blend interval samples its final time before arrival; a near-target Loop skip
still starts Hit from zero using its existing fade. Same-phase Parry cancels the
pose/media, closes any active blended hitbox, and suppresses pre-blending for the
rest of that request. Consumed gameplay markers do not replay, while later authored
hitbox windows remain available. Loop-to-Hit
Parry adopts the prepared Hit pose/time/weight and completes the blend during approach.
Cancellation, disable and model rebind dispose the temporary pose and active hitboxes.
Cancellation after a successful early release does not refund the committed cost.
Hold First Pose keeps its gameplay markers waiting until ordinary Hit playback.
Timeline All remains a phase authoring preview; pre-blend depends on runtime
travel and is verified by casting in TestSkill.

Choose FollowTarget to pursue the captured `SkillTargetHandle`, or LockedPosition
to capture the approach endpoint when Start finishes. Neither mode selects a new
target. LockedPosition still plays Hit if the living target dodges; a whiff does
not refund a successfully released hitbox skill. Defaults are **Travel Duration =
1 second**, 1.5 m stop distance, 15 m travel, 2 s maximum travel time and 0.75 m
height tolerance. Stop distance
is measured horizontally between actor roots and grows to fit both body colliders.

Travel Duration replaces movement Speed in the Inspector. It counts actor-clock
seconds in Loop only, excluding Start/Hit, pause and Parry suspension. A stationary
destination is reached in that duration regardless of starting distance; FollowTarget
adjusts speed from the remaining distance/time as the target moves. Targets entering
the stopping distance can finish earlier. Collision, support and maximum distance
checks still apply; this does not guarantee arrival through obstacles. Travel Duration
must be finite, positive and no greater than Max Duration. Existing serialized `speed`
values remain hidden for compatibility but no longer affect movement. Assets without
`travelDuration` default to 1 second; metres/second are not reinterpreted as seconds.
Adjust the duration per skill (and raise Max Duration for durations above its limit).

Start prepares facing without displacement. At its end, an already close caster
enters Hit; otherwise Loop moves through the existing `CharacterMovementMotor`.
Movement checks a straight collision corridor and ground support, plus NavMesh
continuity for navigation actors. It does not route around obstacles. A blocked
route, missing support, lost target lifetime, death, interruption or travel limit
cancels before release. Start/Loop disable root displacement. Hit restores the
skill root-motion policy and freezes the rush direction in the payload's facing
snapshot and aim direction.

Player input forwards the selected Targeting context; AI supplies its normal
explicit target. Active field Ally Party Commands use that Player target and the
Ally's current position, without warp placement or fades. Missing/invalid targets
and blocked approach reject before command acceptance, with no player-relative
fallback. Accepted commands keep the existing CP and command cooldown rules;
Energy/Charge remain refundable until Hit's Cast Point. Helper, Chain, Cutscene,
Basic Melee/Combo and immediate casts are unsupported
for Rush and reject before their gameplay side effects.

The existing Timeline offers Start (`rush.start`), Loop (`rush.loop`) and Hit
(`main`). Each has independent normalized time. Only Hit owns Cast Point,
Placement Point, Hitbox and payload markers. Start/Loop accept VFX, AudioCue and Parry Window
tracks. Hit keeps its old markers and VFX. All phases share the asset draft,
Undo/Redo, Save All, Discard and external-change conflict checks.

AudioCue markers support OneShot, StartLoop and StopLoop, with an AudioCue asset,
loop key and follow-character/world-position choice. Playback uses AudioService
and AudioHandle. Loop-phase VFX/audio markers execute once per phase entry.
Changing phases stops the outgoing loops; one-shots may finish naturally.
Interruption also stops outstanding request-owned one-shots. Audio preview starts
only with Preview; scrubbing is silent and stopping preview disposes its isolated
preview scene. Select Loop and enable Loop playback to inspect repeated poses.

For Rush skills, **Entry → All — Start → Loop → Hit** shows the three entries
on one continuous ruler, including VFX, AudioCue, Cast/Placement Point and Hitbox
markers. Play, Pause, Stop, Space and scrubbing cross phase boundaries. Timing
accounts for each transition's speed and authored start/end range. **Loop cycles**
(1–8, default 2) and **Repeat All** affect preview only; gameplay uses the Skill's
Travel Duration to approach the target. Prefix animation is sampled in place, so this
view previews the sequence rather than simulating a target pursuit.

**Expected Hit** in All and the individual Loop entry marks normal travel's end
using Travel Duration and the Loop transition's speed. The grey area after it is
outside normal travel; markers remain visible and editable. The full-clip preview
still shows complete animation cycles, so its Hit block is not the gameplay
arrival boundary. The summary shows travel seconds, cycle seconds and the arrival
percentage (which can exceed 100% for multiple cycles). These are actor-clock times:
pause/world slow affect wall time, nearby targets can skip Loop, and accepted Parry
can change the phase timing.

Warnings identify Loop Parry windows that cannot open or only partially overlap
normal travel, plus VFX/AudioCue markers beyond arrival. They are advisory, because
Parry approaches can alter playback, and do not prevent saving. Cross-phase Impact
markers are not treated as normal-travel events. In Loop Parry details, including
Entry All, **Cover Rush Travel** sets Open to zero and Close to the arrival
percentage, capped at a full repeating cycle. This edits only the selected draft
range; Undo/Redo, Save All and Discard retain their normal meaning. It preserves
Impact Phase/time, outcomes and timing overrides. The action is disabled for
conflicts, multiple Loop windows, a nonzero authored Loop start, or a Close that
would pass a same-phase Impact; it never merges windows or shifts Impact silently.
When an authored Loop start is nonzero, All warns and hides its travel overlay
because gameplay enters Loop at zero while the full-clip preview starts later.

Select a VFX, AudioCue or Hitbox marker in All to edit its details in the same
window; drag it to retime it. The details panel shows the owning phase and uses
that phase's local seconds/frames (AudioCue also exposes normalized time).
Dragging maps the combined ruler back to the original phase and clamps there;
Loop markers stay in the first cycle. Snap to Frame and Alt bypass are supported.
VFX cue reordering retains its effects; Hitbox timing updates the existing payload
draft. Undo/Redo, Save All, Discard and conflict checks use the shared draft.
Selecting or scrubbing another phase does not redirect the selected marker's edits.
Double-click a phase block to open its individual Entry. All remains window-local:
the serialized entries are still `rush.start`, `rush.loop`, `main`. Audio stays
silent while scrubbing; Loop media markers execute only in their first cycle.

Rush Parry windows can be authored in **Start, Loop and Hit**. In All, use
**+ Parry at Playhead**, then drag Open/Close/Impact on the Parry row or edit the
selected window in the details panel. Individual entries use **Add Event / Parry**
or the Parry row context menu. Times belong to the selected phase; Loop windows
repeat each cycle until consumed by a successful Parry in that request. Editing a
repeat in All changes the same authored window. Windows must be ordered and must
not overlap within a phase. Existing windows default to Hit without migration.

Contact uses actual body interception in Start/Loop and the existing damage
hitbox interception in Hit; its Open/Close range must include the intended
hitbox contact. Timed Approach temporarily suspends Rush movement
and phase advancement, then hands motion back on Continue Skill. Interrupt Skill
cancels through the existing request/cost policy. Start/Loop windows may have no
Hitbox Steps; Hit windows retain their step bindings. Optional Impact defaults to
the same phase and must follow Close and precede its End/next window. For a Start
window in Timed Approach, enable **Use Impact marker** and choose **Impact Phase →
Loop** in the details panel. Open/Close remain in Start; Impact time uses the Loop
clip. In **Entry All**, drag the pink Impact across the Start/Loop boundary to
change its phase, or drag it within Loop to retime it. A deferred Impact is drawn
only in the first Loop cycle, even when preview shows multiple cycles. Dragging
back into Start clamps at Close. Start directly to Hit and backward routes are unsupported.

For a **Loop** window, Timed Approach also offers **Impact Phase → Hit**. Entry All
can drag Impact across Loop/Hit while retaining Open/Close in Loop. On acceptance
the cast enters Hit and blends from its current prepared pose/time/weight, then
advances to the Hit Impact over the captured approach duration. The guard approach
owns movement; Hit root motion is off until it finishes. The Hit Impact must be
later than the maximum Play Hit pre-blend time and before the Hit clip End. For
Continue Skill, assign Hitbox Steps to suppress the parried strike; Hit continues
afterward without resuming Rush pursuit. Interrupted/continued Hit still processes
Cast Point once and settles resources normally if that marker was crossed.

After accepting this window, Start finishes in place while the defender prepares.
Timed Approach in Rush Start/Loop reads the accepted cast's remaining **Travel
Duration**, overriding Parry's Timed Approach Seconds. Start has the full budget;
Loop uses only time not yet travelled (0.8 s minus 0.3 s travelled = 0.5 s).
This is independent of the Loop clip's length or cycle count. The duration is
captured on Parry acceptance; Impact chooses the animation pose reached at the
end of that approach, not an additional delay. Deferred Start-to-Loop still waits
for Start to finish before spending the approach duration. Hit and non-Rush
Parry retain Timed Approach Seconds; recoil/knockback timings are unchanged.
The existing suspension/Continue policy remains: Parry owns movement during its
approach and Continue resumes the paused Rush after same-phase/Start-to-Loop impact.
Loop-to-Hit Continue stays in Hit instead.
Each Parry Window also has **Timing Mode** in its Timeline details, including
Entry All (select that window's Open, Close or Impact). **Inherit** is the default
and retains the rules above. **Custom** exposes **Approach Duration (s)** for that
window: a finite positive, full actor-clock duration once approach begins. It is
not reduced by earlier Loop travel. Start-to-Loop still waits for Start to finish;
Impact chooses the pose reached when the custom duration ends. Custom also works
for Timed Approach in Hit/non-Rush windows. Contact and Cooperative retain their
existing timing; this override applies only to Timed Approach. The per-window
settings participate in Undo/Redo, Save All, Discard and draft conflict detection.
Existing assets default to Inherit without asset migration. Old saved draft
baselines are upgraded to these defaults without discarding pending edits.
The request enters Loop even when the original target is already within Hit range.
Parry then owns the guarded approach until the first Loop Impact. Acceptance stays
valid after Start Close; no additional Parry can be accepted during this wait.
Continue returns control to Rush; Interrupt cancels it. Losing the request, target
lifetime or defender cleans up the wait and approach through the existing policy.
Without an accepted Parry, Rush retains its normal travel and close-range skip.
No Parry releases a payload while the logical phase is Start/Loop; Loop-to-Hit
enters Hit before its Cast Point. Use Start for preparation instead of Parry
Windup Seconds. Cooperative and legacy Pre-Cast Interruption remain unsupported
for Rush; Cooperative needs the damage snapshot that prefixes have not released.
Continue still obeys Rush collision checks: a defender remaining in the route can
block the resumed rush. A prefix window with no Hitbox Steps does not suppress
the later Hit attack; bind intended steps explicitly when that is desired.

`SkillCastRequest.AllowTargetRush` is an admission capability set by approved
normal-slot and directed-party paths. It defaults to false for external callers.
Do not enable it on Helper or Chain paths. `SkillTargetRushRuntime` is a plain
per-cast object; no new serialized peer references are introduced.

### Playable TestSkill scene

Open `Assets/Tests/DefensiveParry/TestSkill.unity` and press Play. Its existing
party/arena fixture now also has `TargetRushTestController`. The **Target Rush** tab in the right-hand panel
casts its assigned Rector through `CharacterSkillManager.TryStartCastSlot`, targeting the
spawned Player. Switch to **Parry** for a manual skill trial.

- **C** casts, **R** recreates the actors, **X** cancels, **B** toggles a real wall.
- **F1** switches between mouse-operated test controls and normal Player input.
  **D** or the Dodge button moves the target 5 m right while the test menu is open.
- Select **Follow Target** or **Locked Position**, then Reset before comparing.
  Optional toggles trigger a dodge or wall after Loop starts. Phase history,
  payload releases, commits and actual Player damage are shown in the panel.
- The two independent Skill assets live in `Assets/Tests/TargetRush/`. Each owns
  its copied heavy-attack hitbox payload. They use Rector's actual
  `Attack_Start` / looping `Move` / `HavyAttack` clips, with AudioCue markers on
  Start and Hit. Open either asset in the existing Timeline to edit its phases.
- Test tuning uses 6 m/s, 3 s travel and 3 m heavy-hit stand-off so the approach
  is easy to observe with Rector's large body; core Skill defaults are unchanged.
  Damage is 20 before defense, cooldown 2 s and Energy cost zero. This fixture
  does not exercise Party Command CP accounting. Unity's TimeScale toolbar still
  controls simulation speed; the panel displays the current multiplier.

Only the spawned enemy's runtime slot is replaced. Production Skill assets,
character definitions and prefabs are not edited by the test controls. Reset
releases cast listeners and removes the obstruction before recreating actors.

## Skill animation ownership

Animation-driven execution resolves only `SkillDefinition.skillClip`. A missing or
invalid transition rejects animation playback; the cast request's existing
immediate/external-animation policy still decides whether execution may continue.
There is no fallback to Character Animation Profile. Aires Active and Feno Minigun
Turret now own copies of their former Roma_Grenade transition, including fade,
speed, start time and events. Existing authored Skill clips are preserved; Combo
roots remain clipless and use the selected execution step's clip.
Parameterless animation/helper commands have been removed: callers must supply a
SkillDefinition. The helper input dispatches a configured Party Command; with no
command available it does not summon an actor to play a fallback pose.

## Skill Inspector authoring (2026-10-21)

Assets/Create/Game/Skill creates a Single skill with an empty Composite. Choose
Add Component in Gameplay & Effects to configure its first action. Choose Combo
to author a sequence or graph of execution skills.

The Inspector orders Skill Type, Identity, Gameplay & Effects, Animation & Timing,
and Advanced. Gameplay stats follow the execution and its options; Composite
includes every child, including upgrade-gated children. Unknown/missing/cyclic
execution shows all stats. Show All Settings reveals stored values without changing
them. Hidden values are never reset. Multiple selection edits common fields only.

Replacing execution requires confirmation and preserves root settings and combo
step assets. The replaced embedded execution graph is removed in one Undo group.
References from other assets or loaded objects block removal. Unsaved newly added
sub-assets are recognized by their owner path, before Unity updates IsSubAsset.
Undo registration occurs after adding the new sub-asset so Redo restores its binding.

Animation & Timing groups the clip/transition, cast duration, release and placement
percentages, helper facing, chain continuation, and marker summary. Advanced contains party
placement, Parry, Cutscene, feedback and upgrade tree configuration. Existing
validation is shown once in the relevant section. Execution options still use
Odin's payload drawers; root properties use Unity serialized fields.
Hitbox payload fields use Unity's serialized drawers as well, retaining the existing
HitboxStep drawer without Odin's list bridge. The skill-payload LayerMask drawer
preserves all 32 bits (including Everything and unnamed layers) until an explicit
edit; opening or repainting the Inspector must never normalize a saved mask.

Open Animation Event VFX Timeline passes the selected skill and stable combo entry
to the existing window. Select an existing scene/prefab-stage SetAnimationVfxData
when no matching current target is available. No component is created automatically.
Pending Timeline drafts lock Inspector edits, including multi-selection; Resolve
Timeline Changes uses the existing Save All / Discard / Cancel workflow.

## Skill definition naming (2026-10-21)

`SkillDefinition` is the shared executable skill asset type (formerly
`SkillGemDefinition`), including active skills, basic attacks and combo steps.
`SkillDefinitionBase` remains the common base contract. The rename preserves
script/asset GUIDs, serialized field names and existing skill IDs; existing skill
assets and prefab bindings need no recreation. `MovedFrom` records the previous
runtime type name for Unity serialization/API migration. Partial classes, custom
Editor, reflection lookups and the `SkillDefinition.Tests` assembly use the new name.

## Action acceptance and continuation (2026-10-06)

CharacterSkillManager obtains a CharacterActionPolicy decision before a new cast.
SkillCastRequest.OnAccepted applies that decision once after readiness/reservation
and animation preparation, before playback/start notifications. Rejected starts preserve
Reload/Sprint/Slide/firing. OnStarted remains separate for post-start presentation.
Continuation validates the same runtime skill and uses StateHub.CanContinue, so menus
do not cancel accepted wind-ups and a cast cannot reject itself for its own playback.
Stun/life loss still cancel ordinary casts. Later payload failure refunds resources under
the existing settlement rules without restoring the previous character action.

## Runtime Responsibilities

`CharacterSkillManager` is the component-facing API for player, AI, Helper and
party commands. It resolves character references through `CharacteContext`,
builds cast requests, forwards cast events, handles disable/death, and bridges
loadout selection to the existing save and run-lock systems.

Its runtime collaborators are ordinary C# objects, with no additional prefab
components or serialized configuration:

| Owner | Responsibility |
| --- | --- |
| `CharacterSkillLoadoutRuntime` | Resolved command/Helper slots, selected upgrades, and cached external/proc/party-combo runtime entries |
| `SkillChargeRegistry` | Shared charge pools, keyed by skill definition for the component lifetime |
| `SkillCastOrchestrator` | Cast admission, pending wind-up, payload execution and reservation settlement |
| `SkillCastAnimationBinding` | Playback commands, request-filtered cast-point/interruption signals and subscription cleanup |
| `SkillInstance` / `SkillCastReservation` | Cast stats, payload invocation and resource reservation/commit/refund |

The manager passes stats, target identity, authored fallback slots and skill
progress into the loadout runtime. Before replacing a selected slot/entry, the
loadout raises an invalidation notification; the manager cancels the matching
pending cast. Loadout code does not own the orchestrator or resolve character
components. Selection persistence and permission checks are supplied as delegates.

The manager shares one charge registry with its loadout and orchestrator. A
loadout rebuild or variant switch cannot replace that registry. Standalone
orchestrators used by Helper/Chain Attack retain their existing constructor and
own a registry for their lifetime. Existing charge APIs forward to that registry.

Animation binding unsubscribes from the exact brain it originally observed,
even when the driver's current brain changes. Pending subscriptions end at cast
release/cancellation; animation and payload timeline listeners may continue past
that point. External playback retains its existing owner. BasicMelee still arms
the payload synchronously before the first animation frame.

## Shared Basic Melee Execution

Combo steps store `playerParryEnabled` and `playerParryWindowsN` separately from
Dash and I-frame ranges. `MeleeController.IsPlayerParryWindowOpen` samples the
current request's animation clock, so cancellation, completion and disabled
playback close the window immediately. StateHub projects `MeleeParryWindowOpen`
into action facts. Parry admission rejects melee outside that window and requests
Melee cancellation on acceptance inside it. Input always calls the existing
`InterruptionCommandController.TryExecuteParryInput`; no damage interception or
latched input is stored in MeleeController/HealthSystem.

Existing enemy offers, defender selection, placement, animation and reservation
checks still determine whether a command can start. Self-guard readiness can
inspect a cancellable melee without changing it. After preflight and reservation,
`DefensiveParryController.TryBeginSelf` clears that combo before entering the
normal Parry animation. Other accepted command paths use the existing admission
cancellations; direct accepted DefensiveParryAttack requests also clear melee.
Rejected requests preserve playback and queued input. The next melee press after
recovery starts at step 1.

The enemy's request owns Approach, Impact, affected hitbox steps and On Success.
Interrupt ends its skill/root motion and remaining hits; Continue retains later
strikes. Both use shared Parry animation, audio/VFX, camera, Hit Lag, recoil and
cleanup. An open player window without an accepted command grants no protection.

`SkillCastRequest.ExecutionKind` defaults to `StandardSkill`; `BasicMelee` is
used only by the combo controller's dedicated manager entry point. It is passed
through `ActiveSkillCastInfo`, playback request state, and `SkillCastContext`.
Skill tags do not select the cost or admission policy. Existing callers retain
their previous defaults.

A basic melee cast arms its hitbox payload synchronously before frame-zero
timeline events and never touches the shared charge pool or energy. It uses the
shared skill animator and hitbox damage runtime while retaining Melee state,
live character/weapon stats, source metadata, and interruption rules.
Every hitbox payload uses `SkillHitboxLayoutData` and the same runtime builder.
Each group can attach to the payload, caster root, or current model Animator
using a relative path. Bones resolve before execution succeeds; a missing anchor
returns an authoring failure rather than silently falling back to the body.
Active shapes are sampled when a hit window opens and after animation updates.
Basic attacks cache one host/layout per payload on the controller and keep their
actor-specific target mask; ordinary skills retain the payload mask.
Their VFX sessions close on Melee terminal
playback signals, and skill voice/pre-cast/defensive-block listeners exclude the
basic execution kind. See `MELEE_COMBO.md` for authoring and migration.

In the SkillDefinition Inspector, **Presentation → Apply Clip Root Yaw** lets the
animation rotate the caster during skill playback. XGRH01_Action.b.r and
XGRH01_Action.b.l use this setting for their opposing turns. The activation
zone follows the resulting actor facing.

## AI Activation Zone

A SkillDefinition can own one fixed pre-cast box. Open its Skill Animation VFX
Timeline with a preview character or model that binds CharacterPositionCollider.
Expand **Activation Zone** and enable it. Direction is caster-relative yaw in
degrees (0 forward, +90 right, 180 back). For a rear zone, set Direction to 180
and enter the gap from the rear body edge. Move (W) can also drag the box straight
through the caster, keeping its orientation. Gap is signed from the selected edge,
Side Offset moves right, Width and Depth are full world-metre dimensions, and
Min/Max Height are measured from the bottom of the body. The standing point of
the current AI target counts on any face of the box.

Scrub the animation for reference. Use Move (W), Rotate (E) or the resize faces
(R) in the Scene view. The volume uses the actor's pre-cast pose throughout the
preview. Undo/Redo edits the draft. Save All writes the skill, and Revert All
reloads its saved values. The sample zones use heights -0.25 to 2 m and zero
gap. Rector Skill 1 is 2 × 2 m, XGRH01 Action04 is 3 × 2 m, and Action05 is
1.2 × 0.8 m with a -0.75 m side offset. The XGRH01 test model provides a bound
body for previewing both actions.

## Asset Ownership

Each active skill is authored through one visible `SkillDefinition` asset.
Each executable skill owns one embedded Composite. Its ordered PayloadSteps reference unique gameplay payloads in the same asset. Linear and Graph Combo containers own their child skill references and have no root execution.

`SkillDefinition` owns:

- identity, tags, description, and icon
- base stats and per-level overrides
- animation, cast timing, and pre-cast configuration
- Animancer-driven timeline VFX events and their local placement data
- the embedded execution payload

`SkillInstance` owns per-character runtime state such as level, support gems,
calculated stats, and cooldown timestamps. Runtime state must not be written to
the definition or its payload.

Skill playback and cancellation commands are issued through
`CharacterAnimDriver`. `CharacterAnimBrain` remains available through
`CharacterAnimDriver.Brain` and `SkillCastContext.AnimBrain` for request-scoped
events, normalized-time queries, timeline payloads, and interruption tracking.

## Character Skill Loadouts

Player/Ally combat loadouts are authored on `CharacterStats`. A migrated
Stryker owns one `Active` slot and one `Ultimate` slot, plus any separate
`Passive` slots. Each `CharacterSkillLoadoutSlot` defines a stable `slotId`,
`slotKind`, optional label, hotkey, default option index, and any number of
selectable `CharacterSkillLoadoutOption` entries. Each option points at a
`SkillDefinitionBase`, an optional stable `optionId`, and an optional Skill Tree
override. Active and Ultimate options must resolve to `SkillDefinition`;
Passive options must resolve to `PassiveDefinition`.

`CharacterSkillManager` supplies `ctx.baseStats.skillSlots` to
`CharacterSkillLoadoutRuntime`. `CharacterStats` is authoritative for every slot it
defines, even when the prefab has a `CharacterSkillManager.autonomousSlots` entry
with `skillAsset` assigned at the same index. Prefab-authored
`autonomousSlots` entries are used only as legacy fallback slots when
`CharacterStats` does not define that index.

Runtime skill switching uses `CharacterSkillManager.TrySelectSkillOption(...)`.
The loadout runtime rebuilds the affected `SkillInstance` after notifying the
manager to cancel a pending cast from that slot. The manager persists
`{ slotId, optionId }` to the owning character progress
when requested. It never writes the selected option back into the
`CharacterStats` asset.

Loadout selection is a Basement operation. `MapRunSession` snapshots selected
option IDs per `characterId` when a run starts. While that snapshot is active,
the manager rejects Stryker selection, `AssignSkillToSlot`, and `ClearSlot`;
refresh, respawn, and role swaps continue to resolve the same snapshot. Helper
Command/Proc selection remains on its existing path. Returning to the Basement
or aborting the run releases the snapshot.

When `optionId` is empty, runtime lookup falls back to the selected
`SkillDefinition.skillId`. Keep option ids unique within one slot so saved
selections can be restored after reload. Invalid saved selections fall back to
the slot's default configured option.

## Player Skill Input

`CharacterSkillManager` sits on the player, every ally, every enemy, and every
summon prefab, so it never reads keyboard/gamepad input directly — a shared
`Update()` polling actual keys would fire the same hotkey on every character in
the scene at once. Player-initiated skill casts come only from the input layer:
`PlayerInputHandler.OnSkillSlot1/2/3` retains the existing New Input System
callbacks. For a migrated loadout, manager input 0 resolves the `Active` slot,
input 1 resolves the `Ultimate` slot, and input 2 is rejected. The same resolver
is used by Player input, Ally AI, party commands, and the charge HUD, so Passive
slots cannot become castable because their list position changed. Legacy,
Enemy, and Summon loadouts retain their authored index behavior. A Player cast
does not spend CP; commanding
an ally's skill goes through `PartyCommandController` instead, which does
spend CP.

`CharacterSkillLoadoutSlot.hotkey` (`CharacterStats.skillSlots[].hotkey`) is
legacy data with no runtime effect — it is not read by input or by
`CharacterSkillManager`. Leave it at `None` when authoring new slots; do not
use it to drive HUD hotkey labels.

## Creating And Editing Skills

Create a skill through **Assets > Create > Game > Skill**, then select **Add Component** under Gameplay & Effects. An empty Composite is an authoring draft. Add at least one component before casting. Component rows support ordering, upgrade gates and Undo. Use the Skill Tree ability cards for node-owned abilities.

For a legacy single payload use **Convert Existing Execution To Composite** in the Inspector. **Tools > RB > Skills > Preview Composite Migration** lists candidates. **Convert Legacy Executions To Composite** wraps each assigned embedded payload in its own asset and preserves its local ID. Existing Composites and Combo containers are skipped. Resolve external references or Timeline drafts at the reported path before retrying.

## Supported Payloads

Current payload implementations are:

- `ProjectileSkillPayloadDef`
- `PrefabHitboxSkillPayloadDef`
- `ApplyStatusSkillPayloadDef`
- `SpawnPickupSkillPayloadDef`
- `MorphSkillPayloadDef`
- `TauntSkillPayloadDef`
- `HealAreaSkillPayloadDef`
- `SummonSkillPayloadDef`
- `BarrierSkillPayloadDef`
- `AnimationOnlySkillPayloadDef`
- `TargetedDeliverySkillPayloadDef`

Reusable dependencies remain normal asset references. Examples include
projectile prefabs, `ProjectileConfig`, `StatusEffectDef`, audio cues, VFX
prefabs, and pickup prefabs.

For a Projectile step, choose **Projectile Type (Prefab)** for the collider and
projectile behaviour. In the same step, **Presentation** holds one-line prefab
pickers for **Flash**, **Trail** and **Hit**. An empty slot skips that
effect. Split projectiles inherit these settings, and skill grenade explosions
use the step's Hit VFX. Multiple skills can share one projectile prefab.
Weapon shots use the VFX defaults on the Projectile component.

Action06 enables **Fade Trail After Impact** in the Projectile step. When a shot
hits or expires in gameplay, the trail detaches and stops emitting. Its existing
particles finish their authored lifetimes while the projectile can already be reused.

Projectile Presentation fields remain editable in the Skill Inspector while a
Timeline draft is open. With pending edits, use the **Projectile VFX** fields
at the top of the Inspector. Changes (including clearing an effect) update the
open draft and survive **Save All** alongside pending marker and launch edits.
Conflicting edits to the same field still require resolution.

In Edit Mode, play or scrub the main Timeline to preview the projectile's Flash,
Trail and Hit in the Scene view. The preview samples the muzzle at each release
and follows the authored shot pattern, speed and motion. Select a ProjectileRelease
marker to adjust **Preview impact distance (m)**. Shots show Hit VFX where they
cross that preview plane. The default **0 (Auto)** uses the distance travelled at
launch speed in 0.6 seconds, capped at 80% of the configured lifetime. A positive
distance fixes the plane in metres. At impact or expiry the trail stops emitting
at the last flight position and its existing particles finish. Expiring before
the plane skips Hit.
The plane belongs to the editor window. Previewing does not cast the skill.

### Composite Payloads And Steps

`CompositeSkillPayloadDef` holds the ordered list of steps for every executable skill. The root owns helper facing and chain continuation for the cast.

Gameplay callers read facing, continuation, and placement through
`SkillDefinition.HelperFacingMode`, `GetChainContinueMode()`,
`GetChainContinueNormalizedTime()`, and `TryGetTargetPlacement()`. Existing root
payload fields remain the serialized backing store, so existing assets need no
field migration. Combo containers do not expose a leftover root payload's policies.

Composite placement can be explicitly configured on the root with
`overrideTargetPlacement` and a positive, finite `targetStandOffDistanceAtCastPoint`.
Without that override, legacy placement inference supports exactly one ungated
child provider. Multiple providers or an upgrade-gated provider are validation
errors and return no placement; reordering children cannot select a winner.
An explicit root override is independent of which child upgrades are unlocked.

`SkillEffectStep` is a plain `[Serializable]` class (not a `ScriptableObject`),
gated by an optional `requiredUpgradeId` read from `SkillCastContext.HasUpgrade`.
`PayloadStep` is the only orchestration step type: it wraps any existing
`SkillPayloadDef` (embedded as its own sub-asset in the same skill file) and
executes it unchanged. This is how an existing single-effect payload (e.g.
`TauntSkillPayloadDef`) gets reused inside a composite without being ported to
a new type. Step owns orchestration (order, gate); payload owns gameplay
behavior — a direct-gameplay step type that fuses the two (the retired
`HealAreaStep` was the last one) is a blocking authoring error (see
**Node-Centric Ability Authoring** below). `HealAreaSkillPayloadDef` heals and
optionally applies `StatusEffectDef`s to either `Self` (the caster) or
`Allies`. Ally targeting enumerates active `CharacteContext` instances, filters
to `AITargetIdentity.Player` / `Companion`, and checks distance from the caster
without querying physics colliders. Healing and status references are resolved
through each target's context and scaled by `FinalSkillStats.healPower`.

Standard skill payloads run at the configured cast point unless they explicitly
defer themselves. Basic Melee executes its payload before playback. An effect
that must act at another animation moment spawns a
request-scoped runtime listener such as `TauntSkillRuntime`. Payloads declare
their required timeline event names; the skill Inspector treats a missing
marker on `skillClip` as a blocking error, while the runtime warning remains as
a final safeguard.

**Open Special Shoot Points** arms an enemy's next opening marker. Set Point
Count, Active Duration (seconds, zero inherits) and Timeout Status on the
payload. A follow-up skill can select the same asset in **Advanced → Remove
Self Status On Completion**. The caster consumes the status on successful
skill playback completion for that request, including when its AI branch has ended.

Payloads whose listener starts at payload execution can override
`RequiresTimelineEventAfterCastPoint(eventName)`. `TauntSkillPayloadDef` and
`TargetedDeliverySkillPayloadDef` require every `TauntApply` / `DeliveryRelease`
marker to be strictly after Cast Point for StandardSkill;
equal times are rejected because callback ordering at the same time is not a
safe authoring contract. BasicMelee arms the listener before playback, so finite
marker times at or after zero are valid, including markers before the authored
Cast Point. `GetExecutionCastPointNormalized(kind)` and
`IsTimelineListenerReadyAt(kind, time)` express this shared runtime contract.
Composites propagate this requirement from their children. Hitbox markers retain
their existing timing rules. Validation reports the authored times without moving
markers or changing Cast Point.

`SkillDefinition.TryFindPayload<T>` walks the composite's steps
(`PayloadStep.Payload`) to find a wrapped payload of a given type; malformed
nested composites are not followed, so cycles cannot hang Inspector validation;
use it instead of `payload as T` when a system needs to know whether a skill
has, for example, a `ProjectileSkillPayloadDef` anywhere in its execution.

Author components in the Skill Inspector or use Ability Cards for node-owned abilities.

Under **Gameplay & Effects → Effect Steps**, each row shows its execution order,
effect type and required upgrade ID (or **no upgrade required**) while folded.
Expand a row to edit its payload or change its order. Existing steps start folded
when the Inspector opens, and adding a component opens its new row.

Step *structure* — add, reorder, remove, and set `requiredUpgradeId` — can
also be authored from **Tools > RB > Skills > Active Skill Tree Editor**'s
**Skill Steps** toolbar toggle, without leaving the tree window. It edits the
owning skill's composite in place. Each step row is a foldout: collapsed shows
the step type, its `requiredUpgradeId`, and — for a `PayloadStep` wrapping a
`HealAreaSkillPayloadDef` — the target mode in the header, the same
reasoning a wrapped payload type is already shown for. A `PayloadStep`'s
wrapped payload is **not** editable from this panel — it shows a "Select '\<Type\>' Payload"
button that pings the payload sub-asset instead. This is a deliberate scope
limit, not a missing feature: rendering the wrapped payload's own
`Editor.OnInspectorGUI()` inline (directly, or via
`UnityEditor.UIElements.InspectorElement`, which falls back to an internal
`IMGUIContainer` for any editor — Odin's included — that doesn't implement
`CreateInspectorGUI()`) hits a still-open Unity engine bug where a `ScrollView`
resets its scroll offset whenever a sibling/descendant `IMGUIContainer`'s
measured height changes, which happens on essentially every repaint while the
window has focus (confirmed reproducing through at least Unity 6000.0.8f1;
this project is on 6000.0.58f2). Deep payload fields (prefabs, numbers, status
lists) stay in the skill Inspector's Effect Steps section.
The panel is only enabled when the open tree resolves to exactly one owner and
that owner is a `SkillDefinition` with an embedded `CompositeSkillPayloadDef`
root — a tree shared by multiple skill Variants, a tree owned by a
`PassiveDefinition`, or a skill whose root payload is not yet a composite all
show a disabled explanation instead. Converting a single-payload skill to a
composite is not offered from this panel; do that from the skill inspector
first. The panel tracks its own dirty/save state separate from the tree's,
since it edits a different asset. `SkillPayloadAssetUtility` only performs the
Undo-aware sub-asset mutation and marks the owner dirty; it never calls the
global `AssetDatabase.SaveAssets()`. The invoking Inspector/window owns the
Save or Discard decision, so editing a skill cannot silently save dirty tree or
project assets.

A composite can wrap one `ProjectileSkillPayloadDef` and one
`PrefabHitboxSkillPayloadDef` together. The projectile uses the skill's
projectile count and speed, and each Hit scales skill damage by its step's
Damage Multiplier. Projectile Parry applies to the shot.
`CompositeSkillPayloadDef.CollectValidationIssues` reports an error for a second
projectile, hitbox sequence or `MorphSkillPayloadDef`, when a
`PayloadStep` has no payload assigned, when a `PayloadStep` wraps another
composite (no nesting), when two steps reference the same child payload, and
when a wrapped payload's
`helperFacingMode`/`chainContinue*` are non-default — copy those values up to
the composite root instead, since the composite is the unique owner. These are
blocking authoring errors, not warnings. The embedded-payload validator allows
any number of `SkillPayloadDef` sub-assets when every one is reachable from the
embedded root and each `PayloadStep` uniquely owns its child. External/shared
children and unreachable embedded payloads (orphans) are errors. Existing
orphans are reported for manual recovery; they are never deleted by validation.
Replacing or removing an embedded Composite root deletes only its reachable
embedded descendants, children first, through the same Undo transaction.

### Node-Centric Ability Authoring

A designer adds, edits, duplicates, or removes a node-owned ability from the
selected node in **Tools > RB > Skills > Active Skill Tree Editor** without
opening the skill Inspector or the raw **Skill Steps** panel. All of this lives
under `Assets/Scripts/Editor/ActiveSkill/AbilityAuthoring/`.

**Descriptors.** Every payload type available to the normal designer picker
must have exactly one registered `IPayloadDesignerDescriptor` (concrete
descriptors extend `PayloadDesignerDescriptorBase<TPayload>`, which derives
`PayloadType` from the generic parameter so a descriptor cannot map to the
wrong or an abstract type). A descriptor owns:

- `DisplayName` / `Description` / `Category` — designer-facing labels, never
  the C# type name.
- `ApplySafeDefaults(payload, context)` — initializes a freshly created draft
  to a state that is either valid immediately, or valid once the designer
  supplies a clearly required asset reference. Safe defaults must never
  fabricate a reference or silently pick an arbitrary project asset.
- `DrawWizard(draft, context)` — curated `SerializedObject`-based fields, not
  every serialized property.
- `BuildSummary(payload, context)` — a `PayloadGameplaySummary` (a headline
  sentence plus detail/warning lines) in gameplay language, never a dump of
  field names and values.
- `CollectAuthoringIssues(payload, context, issues)` — usually a thin wrapper
  around the payload's own `CollectValidationIssues`, reported as
  `PayloadAuthoringIssue` (`Error`/`Warning`/`Info`; see **Validation** below).

`PayloadDesignerDescriptorRegistry` discovers descriptors through `TypeCache`,
same lazy-static-field-per-domain-reload pattern as
`SkillPayloadAssetUtility.GetPayloadTypes` — no `[InitializeOnLoad]`. It
reports a duplicate-descriptor or invalid-payload-type mapping as a registry
diagnostic, and excludes `CompositeSkillPayloadDef` from the normal picker
unconditionally. A concrete `SkillPayloadDef` type with no registered
descriptor never appears in the normal wizard picker.

**Wizard.** `ActiveSkillAbilityWizardWindow` is a dedicated `EditorWindow`
(`OpenCreate`/`OpenEdit`), not embedded inside the tree window's
`IMGUIContainer`/`ScrollView`, so its optional Advanced foldout can safely
show a full nested payload inspector without tripping the scroll-reset bug
documented above. Create mode shows a type picker, then builds a transient
`HideAndDontSave` draft and calls `ApplySafeDefaults` exactly once. Edit mode
copies the real payload's serialized values into a transient draft instead.
Validation recomputes on every field change; **Create/Apply is disabled while
any Error exists**, and a Warning shows one confirmation dialog before commit.
The draft is destroyed on every exit path — Cancel, a successful commit, the
window being closed, or an exception — never left as an orphaned
`HideAndDontSave` object. Duplicate has no wizard step: it clones a source
step's payload and mints a new id server-side with nothing to review, so the
node card's **Duplicate** button calls it directly.

**Node ability cards.** The selected node's **Gameplay Effects** section
(see **Active Skill Tree Authoring** below) shows one card per node-owned
ability, resolved live from `node.grantedUpgradeIds` matched against the
owning skill's composite steps — never a separate serialized card list. A
granted id with no matching `PayloadStep`, or a step whose payload has no
descriptor, is not shown as a card (the former already reports as an "unused
id" warning in **Unlocked Abilities**; the latter cannot have been authored
through the normal flow and is an Advanced/Developer-mode concern). Each card
shows the descriptor's display name and gameplay summary, warnings/errors from
`CollectAuthoringIssues`, and **Edit** / **Duplicate** / **Remove** buttons.
The stable internal id is shown only inside an **Advanced** foldout on the
card, never in the normal card body. This section is blocked entirely (with an
Error) when the tree resolves to more than one owning skill — node-centric
mutation requires an unambiguous owner.

**Stable binding ids.** `AbilityBindingIdGenerator` creates
`<skillId>.<nodeId>.<payloadSlug>`, normalized lowercase/dot-separated, with a
deterministic `.2`, `.3`, ... suffix on collision within the owning skill/tree
pair. Once created, an id is stable: renaming the node, editing the payload's
configuration, or replacing its type never rewrites an existing binding.
Duplicating an ability always mints a new id.

**Atomic authoring service.** `NodeAbilityAuthoringService` is the only writer
— the wizard and node cards never touch the skill or tree assets directly.
Every operation is one Undo group and either fully succeeds or rolls back to
the group's start with no orphaned sub-asset:

- `ConvertToCompositePreservingExecution` — the first `+ Add Ability` on a
  single-payload skill converts it to a `CompositeSkillPayloadDef`
  automatically, reusing the existing root payload object (never cloned or
  destroyed) as the new always-active `PayloadStep` at index 0. The three
  root-owned execution fields (`helperFacingMode`, `chainContinueMode`,
  `chainContinueNormalizedTime`, all private on `SkillPayloadDef`) are copied
  to the new composite through `SerializedObject` and reset to their
  composite-child defaults on the child, matching the invariant
  `CompositeSkillPayloadDef.CollectValidationIssues` already enforces.
- `CreateNodeAbility` — auto-converts if needed, generates the id, embeds a
  fresh copy of the wizard's configured draft (never the draft object itself),
  and binds the id to both `node.grantedUpgradeIds` and the new step's
  `requiredUpgradeId` as one transaction.
- `ApplyEditedAbility` — commits the draft's values onto the real payload
  in place; no new object is created.
- `DuplicateNodeAbility` — clones the source payload's configuration into a
  new embedded object with a new id; no two steps ever reference the same
  child payload object.
- `RemoveNodeAbility` — reference-safe: never destroys a payload another step
  in the same composite still references, and never revokes a node's grant
  while any remaining step still gates on that id.

None of these call `AssetDatabase.SaveAssets()`; the tree window owns
Save/Discard, same convention as the Skill Steps panel and the Status Effect
Wizard.

### Conditional Status On Payloads

`ApplyStatusSkillPayloadDef` and `TauntSkillPayloadDef` both support a
`Conditional Status Effects` list in addition to their unconditional one: each
entry pairs a `requiredUpgradeId` with a `StatusEffectDef` (and stack count),
applied only when `SkillCastContext.HasUpgrade(requiredUpgradeId)` is true.
`ApplyStatusSkillPayloadDef` applies conditional entries to the caster;
`TauntSkillPayloadDef` applies them to each taunted enemy.
`HealAreaSkillPayloadDef` has the same conditional list for the target it
heals. This is how
an Active Skill Tree node changes a skill's *behavior* (see **Active Skill
Loadout and Upgrade Trees** below) rather than only its numbers.

#### Status duration and tick time semantics

Status duration and periodic ticks run on a **single owner-local clock** accumulated by each
`StatusEffectController` (`_statusClock`), not on `Time.time`. Every frame the controller picks its
delta the same way the rest of the codebase does — `ctx.UsesWorldSlow` (never a context subtype
check):

- `UsesWorldSlow == true` (enemies, allies) → `TimeSlowManager.WorldDeltaTime`, so the status drains
  at the world's slowed rate. A 5s status on an enemy under `0.1x` slow loses ~0.3s over 3 real
  seconds.
- `UsesWorldSlow == false` (player, or anyone holding a `PushWorldSlowExemption()`) →
  `Time.deltaTime`, i.e. real rate — ~3s lost over 3 real seconds.

Because the clock is *accumulated* rather than sampled, `PushWorldSlowExemption()` /
`PopWorldSlowExemption()` mid-effect only changes the rate from that frame on: no clock
discontinuity, no burst of catch-up ticks, no stalled tick. `TimeSlowManager.WorldTime` is never
used for status scheduling for exactly this reason.

Both branches are still scaled by `Time.timeScale`, so HitLag and pause freeze duration *and*
periodic ticks together. At `WorldTimeScale == 1` behavior is identical to the old `Time.time`
scheduling. Permanent statuses (`EffectiveDuration <= 0`) are unaffected; duration refresh, stacking,
and tick-interval changes all resolve against this same clock, and `StatusEffectInstance.TimeLeft` —
what the status UI reads — therefore counts down in the owner's time automatically.

Disabling a `StatusEffectController` stops its `Update`, so the clock stops with it; re-enabling
resumes from where it left off without firing ticks for the skipped wall-clock time.

#### Application ownership (StatusEffectDef vs StatusApplicationSpec)

Every authored status application — skill payloads, `HealAreaSkillPayloadDef`,
`MorphSkillPayloadDef`, `ApplyStatusOnHitModule`, `PassiveActionDefinition`,
`ApplyStatusPickupEffectDef` — holds a `StatusApplicationSpec` and calls the
`StatusEffectController.ApplyEffect(spec, source, fallbackDuration)` overload.
The `StatusEffectDef`-only overload exists solely for systems that have no
authored application (currently `StatusEffectPickUp`); **skill, passive, pickup
effect, and projectile code must not call it.**

The split of ownership is fixed:

| Owned by `StatusEffectDef` | Owned by `StatusApplicationSpec` |
| --- | --- |
| `effectId`, icon, category, VFX profile | initial `stacks` |
| `stackMode`, `maxStacks`, `separatePerSource` | `modifiers` |
| control blocks, locomotion pose, stunned state | `duration` |
| `tags`, trigger rules | tick damage / heal |
| default values for every channel below | tick interval |

Never express a difference in `stackMode`, `maxStacks`, control behavior, tags,
trigger rules, or presentation from an application — if those must differ, author
a separate `StatusEffectDef`. Two applications sharing a Def are the *same status
identity*; differing magnitude alone is never a reason to clone the asset.

**Duration precedence**, in order:

1. the application's own duration override (including an explicit `0` = permanent)
2. `FinalSkillStats.effectDuration` from the skill / upgrade tree, when `> 0`
3. `StatusEffectDef.duration`

The skill-level value is passed to `ApplyEffect` as `fallbackDuration`; it is
never merged into the serialized spec.

#### Override channels

`StatusApplicationSpec` has four independent override channels — **modifiers**,
**duration**, **tick damage**, and **tick interval** — each with its own
serialized enable flag. Overriding is optional: an entry that is never edited
keeps tracking its `StatusEffectDef`, and existing assets behave identically
until a designer opts in.

Because each channel has an explicit enable flag, `0` is a real value once the
override is on — it is not a "use the default" sentinel:

- duration `0` = permanent
- tick damage `0` = damage/heal disabled for this application
- tick interval `0` = ticking disabled for this application

The modifiers channel additionally supports an **explicit empty override**,
meaning this application intentionally applies no stat modifiers.

The Inspector shows each relevant channel's effective value plus its source
(**From Status Effect Def** or **Application Override**). Duration is always
visible. Tick damage and tick interval stay hidden when the Def has no active
tick and the application has no tick override; **Add Tick Override** reveals and
enables both fields, while **Reset Tick To Status Effect Def** clears the group
and hides it again when the Def still has no tick. While a visible channel tracks
the Def, the displayed value is the Def's. The first edit copies the value the
designer is looking at into the application, turns the enable flag on, and stores
what they typed — without ever mutating the `StatusEffectDef`. Modifiers work the
same way: the first edit, add, remove, or reorder clones the whole list. Each
override has a Reset control that returns it to tracking the Def.
Changing the Effect while any channel is overridden asks whether to reset every
override to the new Def, keep them all, or cancel.

There is no legacy status schema left: the flat `effect`/`stacks` fields, the
`ResolvedSpec()`/`ResolvedStatusSpec()` fallbacks, `HealAreaStep`'s plain
`List<StatusEffectDef>`, and the one-off migration tool have all been removed.
`StatusApplicationSpec` is the only shape an authored application has.

This means the same `AtkDown.asset` can be authored once (identity, icon, VFX,
`stackMode`, `controlBlocks`) and reused by a weak skill (`-10% ATK`) and a strong
one (`-40% ATK`) without cloning the asset. **Debuff modifiers must use
`ModifierOp.Multiply`** (e.g. `0.75` for -25%) — it stacks multiplicatively and
diminishes toward but never reaches 0. `ModifierOp.AddPercent` sums linearly across
sources and can drive a stat negative before the engine's `Mathf.Max(0f, ...)` floor
kicks in.

`StatusEffectDef.separatePerSource` (default `false`) controls whether multiple
actors applying the *same* effect share one instance (existing behavior) or each get
their own instance with independent duration and magnitude, combined automatically
through `StatsHub`'s modifier aggregation. Only enable it on effects where every
applying source is a genuine, distinct actor. **Taunt Defs must enable it** so each
taunter keeps its own instance and expiry can fall back to the previous taunter (see
`Docs/SYSTEMS/AI_AND_TARGETING.md`). **Do not enable it** on morph-granted
effects (`MorphSkillRuntime` removes by definition on revert, which would also strip
other sources' instances), or on pickup-granted effects (the pickup `GameObject`
itself is the "source", not the collecting actor, so per-source keys would defeat
stacking). `StackMode.StrongestOnly` compares applications with the same modifier
shape (same stat + operation) and keeps the stronger one; it never lets a weaker or
shorter reapplication shrink the remaining duration.

`StatusEffectController.ApplyTick` now treats a negative `tickDamage` as a
heal (routed through `HealthSystem.Heal` via `CharacteContext.HealthSystem`)
instead of silently no-op'ing. A regen-style `StatusEffectDef` (positive
`tickInterval`, negative `tickDamage`) heals the effect's target once per
tick.

`SpawnPickupSkillPayloadDef` ground-snaps every spawned pickup after applying
its lateral spread. Configure **Ground Layers** with world-floor layers only;
the default is the project's `Ground` layer. Keeping character layers out of
this mask makes a pickup aimed at a character land on the floor beneath them
instead of spawning on top of their controller.

### Barrier Payload

`BarrierSkillPayloadDef` deploys one or more `BarrierRuntime` shells that absorb
hostile projectiles. It lives in `Assets/Scripts/Combat/Barrier/` and is reusable
across skills — nothing in it is specific to any one character.

`BarrierAnchorMode` decides what a barrier attaches to:

| Mode | Anchors on |
| --- | --- |
| `Caster` | the caster |
| `SpawnedEntitiesFromCurrentCast` | one barrier per entity spawned earlier in this same cast |
| `CastPosition` | the cast origin, pinned in world space |

`SpawnedEntitiesFromCurrentCast` reads `SkillCastExecutionState.SpawnedSummons`,
so a spawning step must run **earlier in the same composite**. It never searches
the scene.

Radius comes from `FinalSkillStats.areaRadius` (or a fixed fallback), lifetime
from `FinalSkillStats.effectDuration`, and HP from
`baseHealth + anchorMaxHealth * anchorMaxHealthShare`.

Barrier behavior:

- Lifetime ticks on `WorldDeltaTime`, so it slows with world-slow exactly like
  the summon it protects. `Update` delegates to `TickLifetime(worldDeltaTime)`,
  which keeps the time source injectable.
- **A broken barrier never regenerates.** Recovering one needs a fresh cast.
- There is no HP bar. Feedback is presentation-only, driven by the `Damaged`
  and `Ended` events.

A barrier ends on HP zero (`Broken`), lifetime expiry (`Expired`), or a lost
anchor (`AnchorLost`). Anchor liveness is decided **per mode**, not inferred from
which references happen to be null:

| Anchor mode | Stays alive while |
| --- | --- |
| `Caster` | the owner resolves and its `HealthSystem.IsAlive` (an owner with no HealthSystem is never judged dead) |
| `SpawnedEntitiesFromCurrentCast` | the anchor summon is still `IsActive` |
| `CastPosition` | always — there is no anchor to lose, so only HP and lifetime end it |

Health is read through `CharacteContext.HealthSystem`, per the project's
reference-resolution rules.

#### Faction rule

Blocking asks **"are these two known to be on opposing sides?"**
(`BarrierFactionUtility.AreHostile`), never "are they not friendly". A negated
friendliness test would treat every unknown actor as hostile.

`AITargetIdentity.Auto`, `Generic`, and `Neutral` have no side, so projectiles
from them always pass through — as does anything whose `CharacteContext` cannot
be resolved. `AreFriendly` is likewise a positive test and is **not** the inverse
of `AreHostile`.

See [Projectile Barriers](WEAPON_SYSTEM.md#projectile-barriers) for the blocking
rules and the physics-layer setup.

### Morph / Awakening Payload

`MorphSkillPayloadDef` is a temporary form change: a visual swap plus an optional
self status buff. It never writes to `CharacterStats`/`baseStats`, weapon data,
hitboxes, or scaling. Visuals change through an override layer and stats change
through the `StatusEffect` layer (`StatusEffectController` already feeds `StatsHub`
as an `IStatModifierProvider`). The payload applies at the normal skill cast
moment, defers the actual animator/model swap by one frame, and reverts
automatically after `duration`.

`Change Mode` controls which visual data changes:

- `AnimationOnly`: applies a temporary `CharacterAnimProfileSO` override.
- `ModelOnly`: rebuilds the character model from `Morph Model Prefab`.
- `Both`: changes the model and animation profile together.

Changing the model or animation profile causes `CharacterAnimBrain` to rebind on
the next update. Any active skill animation is intentionally interrupted at that
cast moment and returns to the locomotion state for the new form. If the cast is
interrupted before the deferred apply runs, the runtime host is destroyed without
leaving a morph active. If the character dies or is despawned during morph, the
host shuts down, clears the override, and removes any morph status.

Author morph skills as embedded payloads on the owning `SkillDefinition`.
Set a positive `duration`, assign `Morph Anim Profile` for animation-changing
modes, and assign `Morph Model Prefab` for model-changing modes. The optional
controller and avatar fields override the model animator runtime controller and
avatar; when they are empty, the current `CharacterStats` values are used.

Morph can also apply status effects to the caster for the transformed duration.
Fill `Status Effects (while morphed)` with one or more `StatusEffectDef` entries
(each with a stack count). They are applied through `StatusEffectController` when
the morph activates and removed when it reverts (on `duration`, interrupt before
apply, or death). Status effects that carry stat modifiers are how a morph raises
stats such as attack, defense, or speed without touching `baseStats`. The morph
owns the buff lifetime, so author the `StatusEffectDef` as permanent (or with a
duration at least as long as the morph) and give it an `effectId` that does not
collide with normally applied buffs, because `RemoveEffect` matches by definition
reference and then by `effectId`.

## Cast Target Contract

A cast can be aimed at one specific character. That character travels with the cast as a
`SkillTargetHandle` (`Assets/Scripts/Player/Skill/Targeting/SkillTargetHandle.cs`), never as a raw
`CharacteContext` reference.

The reason is that a destroyed Unity object reads as fake-null, which is indistinguishable from
"the caller never supplied a target" - and those two cases have to settle the cast transaction in
opposite directions:

| State | `WasAssigned` | Meaning | Transaction |
|---|---|---|---|
| No target ever supplied | `false` | Broken wiring | Payload returns `Failed(MissingRuntimeContext)`, everything refunds |
| Target locked, still alive | `true` | Normal | Effects land on arrival |
| Target locked, then destroyed | `true` | Gameplay outcome | Cast still costs, no effects land |

API:

- `TryResolveLiveContext(out CharacteContext)` - owns the fake-null check and clears its own cached
  reference. Callers must never write `context == null` themselves.
- `TryResolveEffectTarget(out CharacteContext)` - additionally requires the target be active and
  alive. Existence and eligibility are separate questions: a downed ally still has a live
  reference, so a delivery still flies to them, but nothing lands.
- Character handles capture `CharacteContext.LifeGeneration`. Disabling and re-enabling a pooled
  actor invalidates every handle from the previous enabled lifetime even when the Unity object and
  instance ID are unchanged. `TryResolveLiveTarget` is for cleanup that must distinguish "killed
  by this cast" from "pooled into a new life".
- `ResolveDeliveryPoint(float clearance)` - world point above the target's head, resolved lazily.
  While the target lives it recomputes from bounds and refreshes its cache; once the target is gone
  the cached point is returned. That cached point is the last one the system successfully resolved,
  **not** the position at the exact frame of destruction - without a per-frame ticker that frame is
  not observable.
- `OriginalInstanceId` is diagnostics only. Never look an object back up by instance id and
  substitute it for the original target: a cast locks one actor and must not silently retarget.

The handle rides on `SkillCastRequest.PrimaryTarget`, every lifecycle snapshot's
`ActiveSkillCastInfo.PrimaryTarget`, and the payload's `SkillCastContext.PrimaryTarget`.
The cast-info constructor keeps its existing arguments and adds an optional target
handle at the end. `CharacterSkillManager.TryStartCastSlot(int, SkillTargetHandle)`
adds explicit target binding while preserving the one-argument API. AI slot tasks
capture their context sensor's current actor once at start. Opted-in Enemy melee
steps also bind that target when they create their request. Defensive Parry sends
an offer only to that locked Player; it never reacquires a target during playback. It is deliberately **not** stored in `SkillCastExecutionState`,
which is scratch space for passing output between payloads inside one cast, not cast input.

## Cast Cost Policy

`SkillCastCostPolicy` (`Assets/Scripts/Player/Skill/SkillCastCostPolicy.cs`) replaces the two-state
`ignoreResourceCosts` boolean with three:

| Policy | Energy | Charge |
|---|---|---|
| `Normal` | paid | required |
| `IgnoreEnergyAndCharge` | free | empty pool does not block |
| `IgnoreEnergyRespectCharge` | free | required |

`IgnoreEnergyAndCharge` is exactly what `ignoreResourceCosts: true` has always meant, and the
boolean still maps to it, so guaranteed interruptions and chain-attack steps are unchanged.

`IgnoreEnergyRespectCharge` exists for assists that cost the party nothing but must stay on their
own cooldown. It is the policy used by helper assists driven through
`CharacterSkillManager.TryStartExternalSkill`.

Both the boolean and the enum are accepted by `SkillCastRequest`; an explicitly non-`Normal` policy
wins, because the only way to ask for one is to pass it.

### Targeted Delivery Payload

`TargetedDeliverySkillPayloadDef` carries an object from the caster's hand to the cast's locked
target, then heals and buffs them on arrival. It contains no reference to any particular caster, so
a player, a companion, or a summoned helper can all drive the same asset.

Authoring:

| Group | Field | Notes |
|---|---|---|
| Delivery | Delivery Prefab | Presentation only. A Rigidbody or Collider on it is a validation error. |
| Delivery | Launch Anchor | `CastOrigin`, `ChildPath`, or `HumanoidBone`. Falls back to the cast origin with a warning. |
| Flight | Speed / Min / Max Duration | `duration = Clamp(distance / speed, min, max)` |
| Flight | Arc Height | Sine hump: zero lift at both ends, full height at the midpoint. |
| Flight | Arrival Clearance | Extra height above the target's bounds. |
| Flight | If Target Is Lost | `PresentAtLastKnownPoint` (default) or `DespawnImmediately`. |
| Arrival | Heal Mode | `None`, `Flat`, or `PercentMaxHealth`. A flat amount of 0 falls back to the skill's Heal Power stat. |
| Arrival | Status Effects | Standard `StatusApplicationSpec` list plus a conditional route. |
| Feedback | Impact VFX / Audio | Optional. |

Runtime (`TargetedDeliveryRuntime`) lives on its own root GameObject, not on the caster - a helper
is deactivated the moment its animation ends, and a delivery parented to it would freeze or vanish.

```
Attached --DeliveryRelease--> InFlight --> Finished
        \--interrupt/timeout--> Finished (nothing lands)
```

- The payload returns `Succeeded` only once the object exists and every subscription is live. The
  cast transaction commits on that result, so returning earlier would stamp a cooldown for a
  delivery that could never arrive.
- Interrupt **before** release: the object is destroyed, nothing lands, and the cooldown is **not**
  refunded - the cast already passed its cast point and committed.
- Interrupt **after** release: the object belongs to the world and finishes its flight regardless.
- The release marker is accepted exactly once, so a duplicate marker cannot relaunch a delivery.
- Two backstops: an attached timeout (animation ended with no marker - logs an authoring warning
  once) and an in-flight timeout (`maxFlightDuration` plus a margin).
- No Rigidbody, no Collider, no physics query anywhere in the flight.

Requires a `DeliveryRelease` timeline event on the clip, authored **after** `castPointNormalized` so
the object is in hand before it detaches.

## Timeline VFX

Skill-level animation VFX are authored in the scene or Prefab Mode through
`SetAnimationVfxData`, with the `SkillDefinition` selected as the source and
entry `main`. The serialized runtime list remains owned by
`SkillDefinition`, but it is hidden from the normal skill inspector and is
written through the shared `Save VFX Data` action.

Each authoring entry binds a zero-based VFX cue index to one of these actions:

- `OneShot`: spawn the assigned prefab once
- `StartLoop`: spawn and retain a VFX prefab under a required loop key
- `StopLoop`: stop every active VFX instance stored under the matching loop key

Placement is stored as local position, local Euler rotation, and local scale
relative to the selected anchor. Supported anchors are caster root, cast origin,
aim transform, a child path under the character root, and a Humanoid bone.
Each cue also selects an anchor mode: `WorldSpace` resolves the spawn pose once,
while `FollowAnchor` parents the spawned instance to that anchor after spawning.

`SkillVfxAuthoringSlot` owns one timeline cue index and contains any number of
`SkillVfxAuthoringEntry` children. Each entry owns one VFX action, anchor, loop
settings, and one direct prefab-instance child that supplies the prefab asset and
visual placement. Saving flattens all entries back into `SkillVfxEvent` records;
entries in the same slot receive the same cue index. Runtime does not read
`SetAnimationVfxData`, slots, or authoring entries.
`SetAnimationVfxData` tracks the source asset and entry that own its current
scene hierarchy. Changing the assigned Skill immediately replaces the current
VFX slots and entries with data rebuilt from that Skill. Create/Sync performs
the same replacement every time, preventing stale scene entries from being
saved into another Skill. Unsaved hierarchy edits are discarded by replacement
and can be restored with Unity Undo.

The skill definition collects timeline requirements from both its execution
payload and its VFX entries. Projectile, helper, and chain skills therefore bind
their VFX Animancer events even when the payload itself does not require hitbox
events. `SkillVfxPresenter` maps animation request ids to sessions owned by the
shared `AnimationVfxPresenter`; the shared presenter does not depend on
`SkillDefinition`. Loop instances are isolated per session and are stopped
when that request ends or is interrupted.
Request completion and interruption use each StartLoop's `sessionEndMode`:
`Immediate` preserves existing data behavior, while `FinishParticles` detaches and
stops emission, transferring the bounded tail to the VFX pool. Explicit StopLoop
cues retain their own finish/extra-life settings. Session groups hold rental leases,
so a late cleanup cannot affect a new rental. Scene unload/pool shutdown clears tails.
OneShot cues expose `lifetimeMode` (Auto by default) and `explicitLifetime`; Explicit
is an exact cutoff, while Auto keeps the existing estimate/minimum/extra-life rule.
Authoring, cue conversion and preview preserve these fields.

Payload runtimes created when the cast point is reached can only receive named
timeline events that occur after `castPointNormalized`. When such a runtime
subscribes to `SkillTimelineEventRaised` (for example `TauntSkillRuntime` waiting
for `TauntApply`), author the cast point before the required event. A timeline
event placed before or at the cast point may fire before the runtime listener
exists and must not be used to trigger that payload.

Target placement has its own optional timing under **Presentation > Target
Placement**. `placementTimingSource` is `Legacy` by default for compatibility;
`HitStart` resolves the first HitStart marker and `Custom` uses
`placementPointNormalized`. Missing HitStart in explicit HitStart mode uses that
authored placement value, not Cast Point. Field Ally Chain, targeted Helper, and
Interruption use this time to derive their animation start pose. Cast Point remains
the payload release beat, including its transaction, Chain continuation, pre-cast,
sound, and Combo presentation consumers. Placement does not start a hitbox or
synthesize a timeline event. Basic melee's immediate payload arming is unchanged.

Use the same Animancer event name, `Vfx`, at every VFX time in the clip. Runtime
maps occurrences to cue indices in chronological order: the first `Vfx` event is
cue 0, the second is cue 1, and so on. Multiple entries may share one cue index
when several actions should run at the same occurrence. There is no numbered VFX
event-name compatibility path.

The main-skill timeline exposes independent Cast Point and Placement Point rows.
Dragging Placement Point, setting it at the playhead, or setting it through the
row context menu selects Custom placement and saves with Undo support, without
moving release or hitbox markers. Point lanes can supply their own read/write
bindings; existing single-point adapters keep using `PointValue`/`SetPointValue`.
The Placement marker displays the resolved timing source, including a missing
HitStart fallback; Legacy displays Cast Point (Interruption retains its HitStart
preference). Placement is not an Animancer event and is absent from cutscene and
basic-melee Combo timelines.

The editor timeline at
`Tools > RB > Animation VFX > Animation Event VFX Timeline` uses a scene or
Prefab Mode `SetAnimationVfxData` target. The old Skill menu is an alias to the
same window. It samples the assigned Skill Definition's clip through Unity
Animation Mode, edits the same
Animancer event sequence stored in `skillClip`, and triggers scene VFX previews
when playback crosses VFX markers. Dragging repeated `Vfx` markers across each
other reorders the associated cue groups. Event timing is not duplicated in the
VFX placement data. Scrubbing the timeline playhead across a VFX marker also
previews its cue in either direction; moving an event marker itself does not.
The editor window creates non-saved playback instances and manually advances
their ParticleSystems, so preview rendering does not depend on the authored VFX
GameObject being selected in the Hierarchy. Preview lifetime is based on particle
duration, start delay, start lifetime, and `IsAlive`; it is not inferred from
`isPlaying`, because manual `Simulate` calls leave a ParticleSystem paused.
Cartoon FX Remaster instances additionally register `CFXR_Effect`'s editor
preview update hook without selecting the effect in the Inspector.
The Skill Animation VFX Timeline window owns the only editor update subscription
used by authoring previews. It subscribes while animation playback or VFX work is
active, ticks the shared preview coordinator at 75 FPS, then performs one player
loop request and Scene view repaint. The Timeline window itself redraws at up to
30 FPS during preview; animation/event sampling keeps the 75 FPS scheduler.
Authoring entries cache their ParticleSystems
and only simulate the latest delta time. The window reports active previews,
ParticleSystems, CFXR callbacks, and measured preview update FPS. Completed preview clones are deactivated and reused by
their authoring entry so repeated timeline crossings do not instantiate the same
prefab every time. One-shot clones have looping disabled without modifying the
source prefab; `StartLoop` clones preserve each ParticleSystem's authored loop
setting. Preview cleanup runs when the window closes, Play Mode
starts, scripts reload, or the Editor quits, including unregistering Cartoon FX
editor callbacks and removing orphaned playback objects.
Preview startup enables the Scene View's Effects and Particle Systems options so
normal playback clones are not filtered by editor view settings.
Editor loop previews are registered as groups by loop key. Multiple `StartLoop`
entries in the same cue and key play together; a later Start cue replaces the
previous group. `StopLoop` stops the whole matching group and optionally simulates
its remaining particles. The system does not enable ParticleSystem looping;
looping behavior must be authored in each prefab. Scrubbing rebuilds loop state from all VFX
cues at or before the playhead; only one-shot cues are replayed when crossing a
marker in either direction.

## Camera Shake Markers

For damage-confirmed shake, set **Camera Shake Strength** on an individual
HitStart/Hit in Animation Event VFX Timeline. `HitboxStep.cameraShakeStrength`
defaults to 0 (off); a positive value invokes the existing Cinemachine impulse
once on the first applied damage of that Hit activation, independently of Impact
VFX. See [Per-Hit Camera Shake](../ARCHITECTURE/ANIMATION_VFX.md#per-hit-camera-shake-2026-10-31)
for authoring, save and multi-target behavior. Timed markers below are independent.

Place one or more `ShakeCamera` Animancer events in the main skill clip to
trigger camera shake at those points. `SkillDefinition` scans the clip for
`ShakeCamera` markers and arms the timeline binding automatically — skills
without the marker do not produce missing-marker warnings.

`GameplayCameraController` handles the shake with Cinemachine impulses through
`AddImpulse(shakeImpulsePerMarker)`. Each marker generates an impulse; the
controller's aiming multiplier also applies. The impulse source defines the
shake envelope and duration (see `CAMERA.md`).

`ShakeCamera` markers in the cutscene character clip are not bound. Only the
main skill clip fires `ShakeCamera`. Camera shake fires for player, field ally,
and summoned helper skills. Enemy skills are not subscribed.

## HitLag Markers

Place a `HitLag` Animancer event in the main skill clip to trigger a global
micro-freeze (`Time.timeScale` dip) at that point. `SkillDefinition` scans
the clip for `HitLag` markers and arms the timeline binding automatically —
skills without the marker produce no freeze. Per-skill tuning fields on
`SkillDefinition` control the freeze: `HitLag Duration` (default `0.06s`,
unscaled), `HitLag Time Scale` (default `0.05`), and the optional
`HitLag Shape` curve. No marker = off for this interruption-marker path.

`HitLag Shape` is an `AnimationCurve` envelope whose X axis is normalized
progress (0 = start, 1 = end) and Y axis is a blend factor (0 = normal speed,
1 = full depth at `HitLag Time Scale`). The effective scale per request is
`Lerp(1, hitLagTimeScale, Clamp01(curve.Evaluate(progress)))`. When the curve
is null the manager falls back to its serialized `_defaultHitLagShape`,
which defaults to `Constant(1.0)` (step behavior identical to pre-curve).

`GlobalTimeScaleManager` owns `Time.timeScale` and composes pause, HitLag,
and the default `1f` scale. Overlapping HitLag requests use the lowest
(strongest) scale until all expire.

In the Editor, `GameplayTimeScaleToolbarBridge` connects the TimeScale Toolbar to
the manager's read-only `HasActiveTimeScaleOverride` query. Active HitLag requests
and pause tokens take priority over the toolbar, including Forced Override,
Reset, settings changes and Play Mode entry. While gameplay owns the clock, the
toolbar shows the effective scale with its controls disabled and preserves the
selected debug speed. Forced Override resumes that speed after ownership ends.
The query does not create a manager and adds no toolbar dependency to player builds.

`TimeSlowManager.WorldTimeScale` is a separate opt-in axis and is not affected.
It uses the same curve-driven envelope formula for finite-duration world slows
(e.g. perfect-dodge slow in `DashSystem`). Infinite-duration slows (cutscene)
hold at full depth until manually reset.

The marker-driven path is wired through Guaranteed Interruption in
`AllyInterruptionController` and `PlayerInterruptionController`. The HitLag fires exactly
once per interruption execution, only after the block is confirmed
successfully. If the `HitLag` marker arrives before `HitStart`, it is pended
and fires on block-confirm.

Per-Hit damage feedback is a separate opt-in path on
`PrefabHitboxSkillPayloadDef.HitboxStep`: `hitLagEnabled`, `hitLagDuration`,
`hitLagTimeScale`, `hitLagUseCurve` and `hitLagCurve`. It needs no HitLag marker
and also works for normal melee combos. `SkillHitboxSequenceRuntime` requests
lag after successful damage, once per Hit activation across all targets and
colliders. Its latch resets when the Hit closes/reopens or its pooled runtime is
reused. Disabled/zero-duration settings, misses and prevented damage do not
request lag. Constant mode and empty curves pass the manager's default envelope;
Curve mode uses the same normalized-time/slowdown-blend axes as the marker path.
Overlaps with Parry/other Hits use the manager's strongest-request composition,
not a sum of durations or multiplied scales. Existing Parry settings are retained.
Author this feedback in the Timeline's **Hit Lag** category under Camera Shake.

---

`PrefabHitboxSkillPayloadDef` owns its hitbox groups and shapes as inline
serialized data. Runtime hitbox execution does not depend on a separate hitbox
layout asset. This keeps layout, step group keys, targeting, anchor, and timeline
configuration inside the same visible skill asset.

## Adding A Payload Type

Add each payload class in its own `.cs` file and inherit `SkillPayloadDef`.
Implement `ExecuteWithResult(SkillCastContext)` — it is abstract, so the payload
must say whether it produced a gameplay effect (see **Cast Execution
Transaction**) — and override `CollectValidationIssues(List<string>)` when the
type has required authoring data. Override timeline and presentation properties only when the execution
requires them.

The editor discovers concrete payload subclasses through Unity `TypeCache`, so
new types appear in `Execution Type` automatically. Do not add a payload enum or
central type switch. Do not add `CreateAssetMenu` to payload classes because
payloads must be created through their owning skill asset.

## Validation

Use `Tools > RB > Skills > Validate Embedded Payloads` to check ownership,
payload count, payload-specific configuration, and prefab-hitbox group keys.
Validation reports errors without modifying assets.

## Validation Contract

A valid non-combo execution skill must satisfy all of the following:

- `payload` is assigned
- the payload is a sub-asset of the same `SkillDefinition` asset
- every embedded `SkillPayloadDef` sub-asset in the file is referenced by the
  root payload or by a `CompositeSkillPayloadDef` step (no orphaned payloads)
- payload-specific required references and timeline configuration are valid
- timeline VFX entries have valid cue indices, required prefabs, anchors, and
  matching loop keys
- prefab-hitbox payloads contain a valid inline layout and every step group key
  resolves to a group in that layout
- no direct-gameplay `SkillEffectStep` remains in a composite — `PayloadStep`
  is the only supported step type (see **Node-Centric Ability Authoring**
  above)

Combo roots instead own a non-empty list of non-combo execution skills and must
have no root payload. `ValidateMelee` checks each step's animation, stable ID,
chain window, payload configuration, and required timeline markers through
`CollectValidationIssues` using BasicMelee timing. Errors include the step number and ID;
runtime melee startup rejects invalid steps before starting the combo. Editor
validation additionally checks each referenced skill's embedded ownership graph.

`TryGetExecution(out payload)` and `TryGetCombo(out steps)` expose the two shapes
explicitly. `TryGetExecution` refuses Combo roots even when an old root payload
is still assigned. Existing serialized fields and melee convenience APIs remain
compatible. Cast startup and `SkillInstance` use the execution API to prevent
accidental execution of a Combo container.

`CollectValidationIssues(issues, kind, includeAuthoring)` produces structured
`SkillValidationIssue` values with a code, severity, owning skill, location,
Combo step ID, payload, and optional required upgrade ID. Runtime checks validate
execution configuration; authoring adds skill IDs, warnings, and Editor asset
ownership. Transient in-memory definitions have no persisted ownership to check.
Inspector status, the embedded-payload validation tool, and Skill Tree authoring
consume these common results. Node descriptors retain their node-specific checks;
matching diagnostics are deduplicated by message and owning node, so a separate
ungated payload's identical error stays visible at skill level.

`SkillCastOrchestrator` calls `ValidateExecution(kind, out reason)` before reserving
resources or starting animation. Invalid authored definitions are rejected even
if a payload previously could have produced a partial effect. `TryReserveCast`
continues to handle accounting separately; direct payload execution is a lower-level
API and does not run the orchestrator's definition checks. The old string collectors
remain compatibility adapters; the required-timeline adapter defaults to StandardSkill.
`SkillExecutionUsageIndex` resolves authoring modes from Combo steps, animation
profiles, character loadout/chain slots, helper/chain/party-combo definitions, and
direct references in saved prefabs/scenes. Batch validation and Skill Tree authoring
use this index. A skill used in both modes is checked in both, with mode labels on
the diagnostics. Unreferenced skills default to StandardSkill. Dynamic bindings
created only at runtime must supply their execution kind to the common collector.
The index is rebuilt synchronously by batch validation. The Skill Inspector uses
`TryHasKnownUsage` to queue an incremental rebuild on Editor updates (a 4 ms work
budget between assets). Prefab/scene dependencies are queried one container at a
time, rather than blocking an Inspector draw on the entire project. A single asset
query can exceed that budget. The Inspector shows `Checking skill usage...` until
the complete snapshot is published; it does not report Ready or validate against
partial usage data. Repeated draws share the pending build. A blocking validation
request completes a fresh snapshot and cancels pending Inspector work.

Project changes, saved scenes, Undo/Redo and explicit `Invalidate` cancel pending
work and invalidate the snapshot. Undo property edits invalidate only possible
execution bindings (Combo steps/mode, melee profile bindings, character skill slots,
helper/chain owners, and direct Skill references or component-array size changes).
Ordinary damage, animation timing and Transform edits retain the usage snapshot;
skill diagnostics still update on Inspector draws. Tools that change bindings
programmatically can call `Invalidate`.

The Inspector follows a single known usage automatically and shows all known
usage errors in Execution Authoring. **Preview As** / **Preview Status** describe
the selected mode only; an unreferenced skill can be previewed manually. Preview
settings are nonserialized and never choose runtime execution. Combo validation
always supplies BasicMelee for its children. `ValidateSkillForExecution` remains
available for tools that already know the execution context.

The Inspector reports `Combo (N steps)` and displays step skills and their errors.
Root execution creation/replacement is hidden in Combo mode. A leftover root
payload can still be removed with the existing confirmation and Undo workflow.
Root Cast Cue, Skill Clip, and Cast Point are hidden in Combo mode. Switching
Combo off restores normal execution authoring.

`NodeCentricPayloadValidator` folds descriptor registry health and per-payload
authoring issues into the same `SkillUpgradeValidationIssue` list
`SkillUpgradeTreeValidator` already produces, so the Active Skill Tree
Editor's Save action, node badges, and inline issue list all see one
consolidated result — see **Unified Authoring Validation** in
`Docs/VALIDATION.md` for the full severity model.

For C# validation, run only `Assets/Scripts/CheckAssemblyBuild.ps1` as described
in `Docs/VALIDATION.md`.

---

## Cutscene Skill Cutscene

Cutscene Skills add a two-phase presentation on top of the normal skill flow:

**Phase 1 — Cutscene:** a dedicated character animation and camera animation play
while the main scene is hidden. No gameplay effects occur yet.

**Phase 2 — Execution:** the scene returns to normal, the character plays the
attack/buff animation, and the payload fires at `castPointNormalized` as usual.

### Enabling a Skill as Cutscene

Open the `SkillDefinition` asset and expand the **Cutscene Skill** foldout:

1. Enable **Is Cutscene Skill**.
2. Assign `characterCutsceneClip` — a `ClipTransition` played on the cutscene
   character rig. Add `Vfx` markers to this clip to drive cutscene VFX spawning
   (see **Authoring Cutscene VFX** below).
3. Assign `cameraCutsceneClip` — the `AnimationClip` played on the cutscene
   camera rig.
4. Tune `worldSlowScale` (default 0.05), `fadeInDuration`, `fadeOutDuration`,
   and `barThickness` as needed.

The foldout is hidden for non-cutscene skills; they require no additional setup.

### Authoring Cutscene VFX

Cutscene VFX are authored via the same `SetAnimationVfxData` tool as regular
skill VFX:

1. In the cutscene scene, add a `SetAnimationVfxData` component (on the
   cutscene character object or any authoring holder).
2. Set **Source Asset** = the `SkillDefinition`.
3. Set **Entry** = **"Cutscene VFX"** (only visible when **Is Cutscene Skill**
   is enabled).
4. Set **Character Root** = the cutscene character rig root.
5. Add `Vfx` markers to `characterCutsceneClip` at the desired spawn times, then
   use **Load / Sync VFX Data** to generate authoring slots for each marker.
6. Place VFX prefabs in the slots, position them relative to the cutscene
   character's bones (using the same anchor types as regular skill VFX).
7. Press **Save VFX Data** — data writes to `CutsceneDef.cutsceneVfxEvents`
   inside the `SkillDefinition`.

At runtime, `CutsceneSkillPresenter` fires each `Vfx` event via Animancer and
spawns the corresponding prefabs, automatically moving them to the **"Cutscene"**
layer so the cutscene camera can see them.

### Animation Clip Structure

The `skillClip` for an Cutscene Skill must contain these Animancer event markers
in order:

| Marker | Animancer event name |
|--------|----------------------|
| Cutscene start | `CutsceneSkillStart` |
| Cutscene end | `CutsceneSkillEnd` |
| Skill fires | `castPointNormalized` (existing cast-point event) |

`castPointNormalized` must be **after** `CutsceneSkillEnd` so gameplay effects
only trigger once the cutscene has finished.

### Runtime

`CutsceneSkillPresenter` serves both **skill cutscenes** and the
**ChainReady intro cutscene**. The stage logic (camera, world-slow, letterbox,
visibility override) is source-agnostic; a `CutsceneSource` enum (`Skill`,
`ChainIntro`) ensures that `CastCancelled` only ends a skill-sourced cutscene
and never a chain intro, and vice-versa. The chain intro path uses
`TryBeginChainIntro`/`EndChainIntro` instead of timeline events.

It resolves its owner through `CharacteContext`, then
listens to the resolved `CharacterSkillManager.CastStarted` and
`CharacterAnimBrain.SkillTimelineEventRaised`. It also auto-resolves scene
presentation references from `Camera.main`, `CutsceneCamera`,
`CutsceneCameraRig`, and `CutsceneCharacter` when serialized overrides are left
empty. On `CutsceneSkillStart` it:

- Calls `TimeSlowManager.StartSlow(worldSlowScale, float.MaxValue)` (enemies slow,
  player animation continues normally because `PlayerContext.UsesWorldSlow = false`).
- Adds external `Move`, `Shoot`, and `Rotate` control blocks through `StateHub`
  until the cinematic stage ends or is force-ended. New skill starts are
  rejected by `CutsceneDirector.IsCinematicPlaying`; the active cutscene skill
  remains valid until its cast point.
- Disables `GameplayCameraController` (main follow camera) and enables the cutscene camera.
- Plays `characterCutsceneClip` (`ClipTransition`) and `cameraCutsceneClip`
  (`AnimationClip`) via `AnimancerComponent.Play()` in unscaled time mode.
- Fades in the letterbox overlay (black bars + solid background, unscaled time).
- Hides the global player HUD through `UIManager.Instance`; this is required
  because the HUD is screen-space UI and is not hidden by camera culling masks.
- Binds `Vfx` Animancer event callbacks on the cutscene character state; each
  `Vfx` event spawns the corresponding `cutsceneVfxEvents` cues, using
  `AnimationVfxAnchorResolver` for placement and `SetLayerRecursive` to put them
  on the **"Cutscene"** layer.

On `CutsceneSkillEnd` it reverses all of the above, restores the player HUD, and
re-enables the main camera.
If the cast is cancelled mid-cutscene, `CastCancelled` triggers a fast 0.05 s exit.

### Concurrency Arbitration

The camera, the global `TimeSlowManager`, the camera `cullingMask`, the player
HUD visibility, and the letterbox overlay are shared resources, so two
characters triggering a cutscene-skill at the same time (or back-to-back) would
fight over them. A single `CutsceneDirector` singleton arbitrates one
"cinematic stage" with an
`Idle → Active → Cooldown` state machine:

- Before any takeover, `CutsceneSkillPresenter.BeginStage` calls
  `CutsceneDirector.Instance.TryBegin(this)`. The grant is **first-come,
  first-served** — while the stage is `Active` (owned by another presenter) or in
  `Cooldown`, the request is rejected and `BeginStage` returns `false`.
- A **rejected** skill cutscene performs **no** cinematic takeover. A rejected
  ChainReady intro causes the chain to start immediately without any cutscene.
- `EndStage` and `ForceEndStage` call `CutsceneDirector.Instance.End(this)`
  to release the stage. `End` is owner-checked and idempotent. Releasing starts a
  cooldown that rejects new cinematics for `cinematicCooldownSeconds` (designer-
  tunable, default 0.35 s) to prevent back-to-back cinematic whiplash.
- The cooldown is measured in **unscaled real-time** (`Time.unscaledTime`) because
  the world is slowed during a cutscene; scaled time would stretch it ~20×.

The director is created lazily on first access, so no scene setup is required. A
designer may drop a `CutsceneDirector` onto the System/bootstrap object to tune
`cinematicCooldownSeconds`; the lazy singleton picks up the placed instance.

### Scene Setup

See `Docs/PREFABS_AND_AUTHORING.md` — **Cutscene Skill Cutscene Scene Objects**
for the required hierarchy, layer, and component wiring.

## Pre-Cast Hold Mechanism

`CharacterAnimDriver` exposes the Pre-Cast Hold command facade used by the
Guaranteed Interruption Command. `CharacterAnimBrain` owns the underlying hold
state that freezes an enemy's skill animation playhead before the cast point,
preventing the cast-moment Animancer event from firing.

- `TryAcquirePreCastHold(requestId, speedMultiplier, safetyMarginNormalized)`
  slows the animation to `speedMultiplier` and clamps `NormalizedTime` to
  `castPoint - safetyMargin`. Once the ceiling is reached, speed is set to 0.
- The hold operates on `AnimancerState.Speed` / `NormalizedTime` (per-clip),
  not `animancer.Graph.Speed`, so world-slow composes multiplicatively.
- `ReleasePreCastHold(handle)` restores the original state speed.
- The hold is automatically cleared when the skill locomotion state exits.

The `SkillCastOrchestrator` cancellation invariants are unchanged — the hold
prevents the payload from releasing by freezing time, not by suppressing
orchestrator logic.

## Two-Phase Reservation Parry

`PreCastParryController` supports a two-phase block for the interruption
command:

1. **`TryReserveParry`**: acquires a Pre-Cast Hold on the enemy animation,
   closes the pre-cast window/indicator, and returns a `PreCastParryReservation`.
   While reserved, `CanParryActiveCast()` returns false (window is closed),
   preventing duplicate commands.
2. **`CompleteReservedParry`**: releases the hold and calls
   `TryCancelActiveCast(Blocked)` via the shared `DoParryInternal` core.
   Fires `CastParried` once on success. A confirmed block (direct `TryParryCast`
   or via `CompleteReservedParry`) consumes the blocked skill's cooldown (see
   `stampCooldown` below), so the enemy cannot immediately retry the same skill.
3. **`CancelReservedParry`**: releases the hold without cancelling the enemy
   cast. If the same unreleased cast is still active, its pre-cast window and
   presentation are reopened. This path does **not** stamp cooldown, since the
   cast was never actually cancelled.

If the enemy's cast is cancelled externally while reserved, `OnCastCancelled`
releases the hold and clears the reservation (no double-block). If the cast
payload somehow releases while reserved (invariant violation), a
`Debug.LogError` is logged and the reservation is cleaned up.

## External Skill API

`CharacterSkillManager` exposes two methods for systems that start skills on
behalf of a character without going through the loadout/slot path:

- `CanStartExternalSkill(CharacterSkillEntry, ignoreResourceCosts)`: preflight
  check (alive, not blocked by animation, skill can cast). When
  `ignoreResourceCosts` is `true`, the energy/cooldown `CanCast` check is
  skipped (used by Guaranteed Interruption so the player can interrupt without
  sufficient energy).
- `TryStartExternalSkill(CharacterSkillEntry, debugSource, requiredTimelineEvent, usePlanarRootMotion, ignoreResourceCosts, stampCooldown)`:
  delegates to the existing `TryBeginEntryCast` internal method. The timeline
  event and planar root-motion flags are optional. When `ignoreResourceCosts`
  is `true`, the cast reserves no energy and an empty charge pool does not stop
  it. When `stampCooldown` is `false`, the reservation refunds its charge even on
  commit, so the skill's cooldown is not consumed (used by player interruption to
  avoid affecting the main skill cooldown). Both parameters default to the
  backward-compatible values (`false` / `true`).
  A pending cast cancelled with `SkillCastCancelReason.Blocked` (enemy pre-cast
  block, see Two-Phase Reservation Parry above) settles with
  `SkillCastReservation.CommitChargeOnly()` at the moment of the block, unless
  `stampCooldown` is `false` for that request: the cooldown burns, the energy is
  refunded, and the payload never ran because cast point was never reached. Other
  cancel reasons (`Stunned`, `Staggered`, `AnimationInterrupted`, `Disabled`,
  `CharacterDown`, `CharacterDead`, `InvalidState`) refund everything. See
  **Cast Execution Transaction** for the full settlement table.
  Planar translation and yaw are scoped to that animation request and are
  cleared on normal completion, interruption, disable, or destruction.

Each `SkillDefinition` also exposes **Ignore Character Collision During Root
Motion** under **Presentation**. It defaults to enabled. While that skill or
chain-skill animation owns root motion, `RootMotionCCDriver` temporarily adds
the `Player`, `Enemy`, and `Ally` layers to the actor
`CharacterController.excludeLayers`. Ground, terrain, and obstacle collision
remain active, so clips may keep their intended Y displacement without using
other character bodies as ground or steps. The collision override is
request-scoped and is released on normal completion, interruption, component
disable, or destruction.

`CharacterAnimBrain.PlaybackEvent` reports request-scoped `Started`,
`CastMoment`, `AdvanceMoment`, `Completed`, and `Interrupted` phases. Systems
that own a specific external request must filter by both playback kind and
request id instead of relying on the legacy parameterless completion event.

## Active Skill Loadout and Upgrade Trees

Each `CharacterStats.skillSlots` entry is a stable Skill Slot. Author a unique,
non-empty `slotId` and set `slotKind`. Player/Ally Strykers require exactly one
`Active` and one `Ultimate`; Passive slots remain additional entries and do not
count toward that limit. Each configured `CharacterSkillLoadoutOption` in a slot
is a Skill Variant and needs a unique, non-empty `optionId`. Assign the default
`SkillUpgradeTreeDefinition` on `SkillDefinition.upgradeTree`. A Variant can
optionally replace it with `CharacterSkillLoadoutOption.upgradeTreeOverride`;
all runtime and UI paths use `ResolvedUpgradeTree` (override first, then Skill
Asset default). Tree and node IDs are persistent save keys and must not be
renamed after release without a save migration.

`CharacterActiveSkillProgress` is the shared runtime owner and is resolved
through `CharacteContext.ActiveSkillProgress`. Skill Points are shared by every
Slot and Variant on that character, in both roles - a Helper's command slot and
proc slots draw from the same pool a Stryker's command slots do.
The default grant is one point for each character level after level 1, controlled
by `CharacterStats.skillPointsPerLevel`. Old saves are caught up once by
the `skillProgressInitialized` flag; the catch-up grant subtracts points
already spent across every tree before topping up, so a save whose flag is
missing or reset does not receive its lifetime grant twice.

Progress is keyed by `slotId` + `optionId`. Stryker slots use their authored
`slotId` unchanged; Helper slots are namespaced by `CharacterSkillLoadoutKeys` as
`helper:command:<slotId>` and `helper:proc:<slotId>`. Every Variant keeps its own
unlocked nodes, switching Variants never refunds, and Reset refunds only the tree
it was asked for, by each node's recorded `paidCost`.

`CharacterSkillLoadoutSaveMigration` remaps legacy keys before any progress model
reads or reconciles tree data. Its per-character version is stored in
`CharacterProgressData.combatLoadoutMigrationVersion` and copied by `DeepClone`.
Conflicting destination tree keys are preserved under their legacy key and leave
that character incomplete; migration never unions mutually exclusive nodes or
silently discards a paid cost.

When `CharacterContextPartyLoader` assigns a party member's `baseStats`, it
reloads `CharacterActiveSkillProgress` for that character ID. A full progress
reload rebuilds every resolved command slot so field allies receive the same
unlocked upgrade IDs as the corresponding lobby character.

Progress is saved by `{slotId, optionId, treeId}`. Each unlocked node stores its
paid cost. Resetting the current Variant clears its whole tree and refunds those
saved costs, even when the authored costs have since changed. If a Variant is
assigned a different `treeId`, the old paid costs are refunded and the new tree
starts empty. A saved node missing from the current asset — whether because the
node was deleted from the tree or the tree was reassigned — has no gameplay
effect and is pruned from the save with its paid cost refunded the next time
that Variant's progress is read, regardless of whether `treeId` changed. A
prerequisite ID left dangling by a deleted node is an authoring error caught by
**Validate Active Skill Trees**; the surviving nodes that required it are not
cascade-refunded.

All prerequisite IDs on a node use AND semantics. A node may additionally list
`mutuallyExclusiveNodeIds`; `ActiveSkillProgressModel.CanUnlock` rejects it once
any listed node is already unlocked, and the reason string surfaces in the node
detail panel (the node itself renders as its normal Locked state — no special
UI is required). Exclusion is enforced bidirectionally at runtime: `CanUnlock`
also rejects a node if an already-unlocked node lists it as excluded, even if
this node's own list does not list that node back. Authors should still keep
`mutuallyExclusiveNodeIds` reciprocal on both sides — **Validate Active Skill
Trees** errors otherwise — but the runtime does not depend on that being done
correctly. This is how a shared trunk fans out into exclusive branches; use
`CharacterActiveSkillProgress.ResetTree`/the in-UI respec action to switch
branches, since it fully refunds the paid points.

A node may also list `grantedUpgradeIds` — free-form strings such as
`"aires3.self_guard"` with no stat effect of their own. Every id granted by an
unlocked node is aggregated into `SkillUpgradeStatSnapshot.UpgradeIds` and
exposed at cast time as `SkillCastContext.HasUpgrade(id)`. This is the channel
`SkillEffectStep.requiredUpgradeId` and payload conditional-status lists (see
**Composite Payloads And Steps** above) read to gate *behavior*, separate from
the numeric `statModifiers` a node also carries. Use
`"<skillslug>.<feature>"`, lowercase and dot-separated, as the naming
convention.

Clicking a node only selects it and shows requirements plus a before/after stat
preview. Points are spent only after the separate Unlock confirmation. The tree
can change Skill Level and the supported skill stats: Damage, Area Radius,
Projectile Count, Mana Cost, Cast Time, Cooldown, Crit Chance, Stagger Power,
Effect Duration, and Heal Power. `AreaRadius` and `EffectDuration` are single
values for the whole skill — a node that raises either affects every effect
that reads them, not just one. `ProjectileCount` rounds its aggregated
`(base + add) * mul` result to the nearest integer, rounding a `.5` result up
rather than using banker's rounding, so a `x1.5` modifier behaves the same on
both odd and even base counts. `StatType` is serialized by enum index; new
members must always be appended at the end, never inserted. Tree modifiers are
deterministic:

`Skill Level -> (base + sum(tree additions)) * product(tree multipliers) -> Support modifiers -> Character stats`

The upgrade snapshot is attached to `SkillInstance`; it never mutates the source
`SkillDefinition` or tree ScriptableObject. Selecting a Variant saves
immediately. In gameplay, `CharacterSkillManager` rebuilds only the affected
slot; lobby editing uses the same `CharacterProgressData` save contract.

### Active Skill Tree Authoring

Open **Tools > RB > Skills > Active Skill Tree Editor** to create/open a tree,
add, duplicate, delete, drag, and connect nodes, edit properties, frame the
graph, validate, and save. Multiple incoming connections become the node's AND
prerequisite list. The runtime data contains only serializable node records and
does not depend on GraphView. A node displays its assigned `icon` Sprite directly
in the graph and refreshes the preview when the Inspector value changes.
`uiPosition` is the node center in both authoring and runtime layouts. Set
`visualScale` from `1.0` to `2.0` to enlarge a node for visual emphasis without
changing its gameplay rules or saved progress. Right-click empty graph space to
add a node; if the owning skill declares an upgrade id no node grants yet, the
context menu offers "Grants \<id\>" entries that create the node pre-wired with
that `grantedUpgradeIds` entry. The **Skill Steps** toolbar toggle switches the
right pane to the composite step panel described in **Composite Payloads And
Steps** above.

Selecting a node shows a **Gameplay Effects** section, in reading order —
gameplay first, authoring tools last: the node's stat modifiers, then
**Unlocked Abilities** (a raw diagnostic listing every site that reacts to a
granted id, described below), then the node-owned **Ability Cards** plus
**+ Add Ability** (see **Node-Centric Ability Authoring** above), then a
collapsed **Advanced / Developer** foldout.

**`+ Add Ability` is the only authoring entry point in the normal designer
flow.** Everything that can author the same gameplay a second way lives inside
the Advanced / Developer foldout — currently the **Additional Gated Status
Effects** wizard (see **Status Effect Wizard** below), which used to sit in the
normal flow and overlapped `+ Add Ability` for the "add a status effect" case.
The toggle is persisted per user in `EditorPrefs`, defaults to off, and is
loaded in `OnEnable` (reading `EditorPrefs` from a `ScriptableObject` field
initializer throws).

A status effect is now edited wherever it actually lives:

| Where the status lives | Where the designer edits it |
| --- | --- |
| Bundled inside a node-owned ability's payload | that ability's card → **Edit** |
| Gated onto an always-active payload | skill-level **Always Active Skill Effects** → **Edit** |
| A standalone status ability of its own | `+ Add Ability > Apply Status to Self` |

### Always Active Skill Effects

A blank-gated `PayloadStep` runs unconditionally, so it is owned by the skill,
not by any node (plan section 14.4) — attaching it to whichever node happens to
be selected would be a lie. It therefore gets its own skill-level section,
shown in the tree editor **when no node is selected**, listing every
blank-gated step with its descriptor summary, authoring issues, and an
**Edit** button that opens the ability wizard in always-active mode (null node,
titled "Edit Always-Active Effect").

This section is also the supported home for a pattern Ability Cards
structurally cannot represent: a conditional status that a node's granted id
gates *inside* a payload that itself always runs (for example
`Aires_Skill_3`'s Taunt and Tea Buff payloads, where 8 of the skill's 10
conditional status entries live). Ability Cards only resolve steps whose own
`requiredUpgradeId` a node grants, so those entries have no card — the card
counts them and points the designer at the owning payload instead.

**Unlocked Abilities** shows every site in the owning skill/passive that
reacts to each `grantedUpgradeIds` entry. One id used by several sites lists
all of them. Sites are found by `UpgradeIdUsageScanner`, which walks the
owning asset's `SerializedObject`s — including embedded payload sub-assets,
which a single `SerializedObject` never follows into — looking for
`requiredUpgradeId` (and `upgradeId` inside a `TriggeredPassiveDef`'s
`upgradeOverrides`). Nothing is added to the runtime types for this, so a
newly authored gated field is picked up automatically instead of disappearing
from the report when someone forgets to override a collector.

**Unlocked Abilities** never repeats a conditional status application that an
**Additional Gated Status Effects** card (below) already covers — the two
panels resolve overlapping data (a route application is both a
`requiredUpgradeId` site the scanner finds and a route entry the wizard
collects), and showing it twice just doubles the reading without adding
information. The match is exact — same owning asset, same application's own
property path — never a text comparison, so it cannot misfire on similar
wording. An id whose only usage is a directly-gated status application skips
its **Unlocked Abilities** row entirely; an id that also gates a non-status
behavior (a step, a payload, a passive rule) still lists that remaining
behavior. An id nothing reacts to at all still shows its row with the
"nothing listens for this id" warning, since that is an authoring problem, not
a duplicate. A status embedded in a step's own unconditional list — for
example `HealAreaSkillPayloadDef.statusSpecApplications`, gated only by the step's own
`requiredUpgradeId` rather than by an id of its own — is never collected by
**Additional Gated Status Effects**, so it is never a candidate for this
dedup: it stays reported on the **Unlocked Abilities** card for the step's
gate, because editing it means editing the step, not the wizard.

Status applications are summarised with their resolved numbers — `Apply
Aires3_TeaGuard to Self`, then modifier/duration/stack/tick/trigger-rule lines each
marked `From Status Effect Def` or `Override` so it is clear which channel owns
the value (see **Override channels** above). Every status summary names its target
(`Self`, `Allies`, or `Taunted Enemies`); an unknown future application site is
shown as `<unresolved target>` rather than silently omitting the target. Trigger
rules report their actual runtime stack/refresh behavior; the summary does not
infer unimplemented behavior
from a status or node name. A recognized step type can also describe its own
bare gate instead of the generic `Enable <Step>` fallback: a `PayloadStep` wrapping `HealAreaSkillPayloadDef`
gate reports its target mode (`Heal Self` or `Heal nearby Allies`), which
`FinalSkillStats` channel each of Heal Power and Area Radius reads from, and
any unconditional status it applies once unlocked, with the same
modifier/duration/stack/tick lines as a conditional application. An
unrecognized step type still falls back to `Enable <Step>` rather than
guessing behavior from its class name. Selecting a node whose granted id gates
one of these sites also shows a **Required Path Preview**: it walks that
node's `requiredNodeIds` back to the tree root, folds every prerequisite plus
the selected node into a `SkillUpgradeStatSnapshot` with the same formula
`SkillInstance.GetFinalStats` uses, and previews the resulting Heal Power
and/or Area Radius against the owning skill's base values. It is labelled
"Required Path Preview", not "Final", because an optional sibling node picked
up later can still change the eventual totals; a shared tree also names the
owning skill next to the preview since base stats can differ per skill. A
value that resolves to 0 or less (or an Allies-mode gate with 0 Area Radius,
or a status application missing its Status Effect Def) shows as a warning on
the card without changing any runtime rule. The location line uses
`Configured In: Taunt Payload (Step N)` so it cannot be mistaken for another
effect. Each site's **Edit** button
opens the Skill Steps panel, expands and highlights the owning step; sites that
live outside a composite step (passive rules, a payload's own fields) select and
ping their source asset instead.

#### Status Effect Wizard

> **Advanced / Developer only.** This block used to sit in the normal node
> flow, where it was a second way to author the same gameplay `+ Add Ability`
> covers. It now lives inside the **Advanced / Developer** foldout. It is kept
> rather than deleted because it still owns capabilities no descriptor's raw
> `conditionalStatuses` field provides: creating a new `StatusEffectDef` asset
> inline, the scope repairs (**Promote To Global** / **Label As Unique** /
> **Duplicate As Unique**), duplicate-`effectId` detection, cross-skill unique
> validation, and the destination selector when one target has several routes.
> Reach for it when repairing legacy/unlabelled status data or when a route
> needs a status asset that does not exist yet.

**Advanced / Developer** contains the **Additional Gated Status Effects**
parry: a `+ Add Additional Status Effect` button
plus one card per conditional status application already gated directly by
one of the node's granted ids. "Additional" distinguishes these from a status
bundled inside an unlocked ability's own step, which the card above already
reports. When no application is directly gated yet, the block reads "No
additional status effect is directly gated by this node. Status effects
bundled with the unlocked ability are shown above." instead of an empty list,
so a designer who only sees a HealArea-style bundled status is not left
wondering why this block is blank. Each card reads top to bottom in the order
a designer needs — what it does, the resolved numbers, then where it comes
from: the resolved application (`Apply MaxHPBuff to Self`), its
modifier/duration/stack/tick lines (the same `From Status Effect Def`/`Override`
lines **Unlocked Abilities** uses, so the two panels never disagree), `Gate:
<upgrade id>`, `Source: <route field label> — Step N` (or `Skill payload` for a
route on the skill's root payload), the status' scope, and three buttons —
**Edit** (reopen the wizard on that application), **Open Source** (select/ping
the payload or composite that stores it), and **Remove**.

The wizard (`ActiveSkillStatusEffectWizardWindow`) is the single window a designer
needs to add a buff from a node. It has four sections:

- **Context** — owning skill (a picker only when the tree is shared by several
  skills), the selected node, and the upgrade gate. The gate is either an id the
  node already grants or a new one; a new id is added to `grantedUpgradeIds`
  as part of the same operation, so the id is never typed twice.
- **Status Identity** — *Use Existing* (any `StatusEffectDef` the skill is allowed
  to use) or *Create New*. **Create New authors a numeric status only** — stat
  modifiers, duration, ticking, stacking. Control blocks, taunt tags, and
  triggered stacking need a hand-authored Def, so those cases must pick an
  existing status.
- **Application** — target, destination, stacks, modifiers, duration, tick. Only
  the channels the designer actually edits get their override flag enabled; the
  rest keep following their runtime source (duration uses the skill/taunt
  fallback before the `StatusEffectDef`; tick damage and tick interval each keep
  an independent override flag; see **Override channels** above).
- **Preview** — every asset and field the commit will write, plus blocking errors
  and warnings. Scope repairs such as **Promote To Global**, **Label As Unique**,
  and **Duplicate As Unique** are staged in the preview and are not executed until
  the commit button. Therefore **Cancel leaves the project untouched**, and a
  commit collapses into a single undo group (including a status asset it created).

All writes go through `ActiveSkillStatusEffectAuthoringService`, never through the
window, and use `SerializedObject`/`SerializedProperty` — the route lists are
private on their payloads/steps and embedded payloads are separate sub-assets, so
no runtime API is widened for authoring.

#### Status Targets And Routes

A destination is one `ConditionalStatusRoute` field
(`Assets/Scripts/Player/Skill/Status/`). The route owns the list of
`ConditionalStatusApplication` (`requiredUpgradeId` + `StatusApplicationSpec`),
applying the unlocked ones through `ApplyUnlocked`; it never discovers actors
itself — the owning behavior resolves the `StatusEffectController`, the source
object and the fallback duration first.

**Who the status lands on is declared next to the field**, with
`[SkillStatusRouteTarget]`, either as a fixed target or as the name of a member
that returns one:

| Target | Declared on |
| --- | --- |
| `Self` | `ApplyStatusSkillPayloadDef.conditionalStatuses`, and `HealAreaSkillPayloadDef` when its mode is `Self` |
| `Allies` | `HealAreaSkillPayloadDef.conditionalStatuses` when its mode is `Allies` |
| `Taunted Enemies` | `TauntSkillPayloadDef.conditionalStatuses` |

`SkillStatusRouteResolver` walks only the *skill structure* — root payload,
`CompositeSkillPayloadDef` and `PayloadStep` — and finds routes by reflection
(`SkillStatusRouteMetadata`, cached per `Type`). It knows no concrete payload
type, so a new payload or step that carries a `ConditionalStatusRoute` is picked
up by the wizard, the tree summary and `UpgradeIdUsageScanner` without any change
to those files. A route whose target metadata is missing or broken is reported as
a **blocking issue** (`SkillStatusRouteResolutionResult.Issues`) — it never falls
back to `Self`. Each route's `RouteKey` combines the container type, the step
index and the list's property path, so one payload may hold several routes with
the same target without their keys colliding.

A target with no route is disabled in the wizard. **The wizard never creates a
step or payload to make a target available** — inserting a step changes the
skill's execution order, which is a design decision, not a side effect of adding a
buff. When a skill has more than one route for the same target (for example two
Apply Status steps), a **Destination** selector appears, labelled with the step
number. Changing the destination of an existing application moves it: the old
entry is deleted and the new one written in one undo group. Removing an
application deletes only that entry — the `StatusEffectDef` asset is always kept,
because other skills may still use it — and if nothing else in any owner of the
tree (active skill or passive) listens for its gate id, the window offers to drop
the id from the node.

#### Status Effect Scope

A `StatusEffectDef`'s reuse policy is carried by **asset labels**, not by a
serialized field (it is authoring-only data, and a new field would force every
existing status asset to re-serialize):

| Label | Meaning |
| --- | --- |
| `StatusScope.Global` | any skill may use it |
| `StatusScope.Unique` | only the owning skill may use it |
| `StatusOwner.<Skill GUID>` | names that owner |
| *(no label)* | legacy — still usable, reported as a warning |

New statuses are created under `Assets/Data/StatusEffects/Buffs`, `.../Debuffs`,
or `.../Control` when Global, and `Assets/Data/StatusEffects/Unique/<SkillName>`
when Unique. Using a unique status from a skill that does not own it is a
blocking error; the wizard offers **Promote To Global**, **Duplicate As Unique**,
or **Choose Another Status**. Reducing a Global status to Unique is refused while
more than one skill still references it. `effectId` must be unique across the
project.

Labels live in the asset's `.meta` file, which Unity's Undo does not cover — a
scope change alone cannot be undone with Ctrl+Z; press the opposite scope button
to revert it. Everything else the wizard writes (the application, the granted id,
a newly created status asset) is inside the single undo group.

Use **Tools > RB > Skills > Validate Embedded Payloads** before committing
skill assets. It validates the complete root-to-child ownership graph rather
than requiring exactly one sub-asset: every referenced payload must be embedded
in the owning skill, every embedded payload must be reachable, and a child may
belong to only one `PayloadStep`. It also reports missing required payload
timeline markers on the skill clip.

Use **Tools > RB > Skills > Validate Active Skill Trees** before committing
content. Errors include missing/duplicate stable IDs, missing/self/cyclic
prerequisites, invalid cost/level, unsupported stats, unstable loadout IDs, and
an upgrade id the payload declares that no node grants. A node with no effect,
overlapping runtime node bounds, a graph that auto-fits below the readable scale,
a granted id nothing consumes, and the same id granted by two nodes that are not
mutually exclusive are warnings. Visual Scale outside `1.0` to `2.0` is an error.
**Tools > RB > Skills > Run Active Skill Core Smoke Tests**
checks catch-up (including the already-spent deduction), shared points,
prerequisites, Variant isolation, refunds, tree replacement, pruning a node
removed from the asset without a `treeId` change, a failed unlock still
persisting reconciliation, default/override Tree resolution, stat stacking,
granted upgrade-id aggregation, mutually-exclusive rejection (both declared
and one-way), Effect Duration/Heal Power stacking, Projectile Count rounding,
scaled-node layout including the authored-vs-resolved size write-back, frame
fallback, validation, per-issue `NodeId` attribution, grant severities and the
cross-node duplicate rule, `UpgradeIdUsageScanner` resolving both passive rule
sites and the real skill's embedded status applications (including a
`HealAreaSkillPayloadDef` gate reading as `Heal nearby Allies` with its unconditional
`Aires3_AllyGuard`/Armor `+20%` reported and the nested conditional
`aires3.ally_regen` application staying a separate, non-duplicated usage), and
`RequiredPathPreviewResolver` folding a multi-level prerequisite chain
(including a `mul: 0` trunk node zeroing every later add, matching the
runtime formula), excluding a sibling node that is not on the required path,
resolving safely against a prerequisite cycle and a dangling prerequisite
id instead of hanging, and **Unlocked Abilities** hiding a granted id whose
only usages are status route applications already shown on a Status Effects
card while keeping a non-status gate (a `HealAreaSkillPayloadDef`'s own gate) visible on
the same node.

Use **Tools > RB > Skills > Validate Status Effect Scopes** to check the whole
project's status ⇄ skill relationships: unlabelled (legacy) statuses are warnings,
a unique status used by a non-owner and a duplicated `effectId` are errors.
**Tools > RB > Skills > Run Status Effect Authoring Smoke Tests** covers scope
classification, cross-skill unique rejection, duplicate `effectId`, route
resolution for Self/Allies/Taunted Enemies, multiple destinations on one target,
validate/preview and staged scope repairs writing nothing, creating a status asset
with a new gate id, independent tick-channel override flags, reusing an existing gate id, duplicate-application
blocking, source navigation, moving an application between targets, a destination
whose step was deleted, the shared-tree owner requirement, shared-owner gate usage,
undo/redo cache invalidation, and remove freeing its gate id. It builds and deletes its own assets under a
temporary folder without calling global `AssetDatabase.SaveAssets()`.

## Command Skill Cast Facing

### Player-directed Ally and Helper skills

`PartyCommandController` routes Ally command slots, Helper command slots and explicit
Helper skill commands through `PartyCommandSkillExecution`. Each skill configures
`Gameplay > Party Command Placement` in its Inspector:

| Setting | Behavior |
| --- | --- |
| Placement Mode: Player Target | Capture the Player's committed target and enter skill range. |
| Placement Mode: Around Player | Find a clear pose within Player Distance of the captured Player position, preferring the nearest pose to the caster. |
| Placement Mode: In Front Of Player | Start Player Distance ahead of the captured Player position and forward, with lateral alternatives. |
| No Target Placement | For Player Target only: Around Player or In Front Of Player when no target is selected. This is a per-skill setting, not alternation between casts. |
| Player Distance | Radius for Around Player or forward distance for In Front Of Player, including fallback placement. Default 3 m. |
| Target Distance | Existing target stand-off at the Placement Point; payload placement can override it. |

Defaults preserve Player Target with In Front Of Player fallback. Around Player
and In Front Of Player ignore a selected enemy, carry no character target handle,
and face the captured Player forward. They do not change a payload's recipient rules.
Around Player searches three rings at full, two-thirds and one-third radius;
blocked candidates are rejected and a completely blocked region rejects the command.

In Player Target mode, the caster carries the same `SkillTargetHandle` into the cast. AI target selection cannot
replace it during the animation. Losing the target's enabled lifetime before release
cancels the pending cast rather than acquiring another enemy.

An active caster already in range keeps its exact current position (including Y)
and turns toward the captured target. Range is evaluated at the sampled Placement
Point using the configured stand-off/body clearance; a lunge that would overshoot
the target is repositioned. The current pose is preferred only when target line of
sight, body clearance, full trajectory, NavMesh support and reservations pass.
For player-relative modes, an active caster keeps its pose when already inside
the Around Player radius, or within 0.35 m horizontally of the front point, with
at most 1 m height difference and the same body/trajectory/NavMesh checks.
Warp candidates are tried when the current pose cannot be used. Inactive helpers
still use summon placement. `CharacterPlacementRequest.Candidate.PreservePosition` validates the
original pose without snapping its start onto NavMesh; other candidates still snap.

The separate `PartyHudPresenter` also uses this execution path for columns 2/3
(tap Active, hold Ultimate). It explicitly keeps the selected battle slot instead
of substituting the character's manual command entry; its charge pool and costs
remain owned by `CharacterSkillManager`.

Field allies that need to warp use their context's `CharacterVisibilityController`:
fade out at the original pose, move while hidden, fade in, then start the skill.
The controller's authored durations apply (default 0.18 s each). In-range casts skip
both fades. Helpers retain their existing summon appearance without a second fade.
Actors without a visibility controller retain the immediate placement fallback.
During the fades, the member and placement remain reserved and repeated commands
are rejected. Target/actor validity and skill availability are checked throughout;
cancellation restores the original pose and visibility and releases the reservation.
Skill charges are consumed by the cast after arrival. Party command points and the
command cooldown still apply on acceptance, as for other pending commands.
`WaitingForPlacement` means the warp was accepted, with RequestId 0 until the actual
cast starts; it is not an active `CharacterSkillManager` cast yet.

Without a character target, aim is a fixed world point 6 m ahead of the chosen
caster pose in the captured Player forward direction. Player movement/rotation or
new AI targets during the fade/wind-up do not move that captured placement or aim.

`SkillDefinition.partyCommandTargetDistance` is the caster stand-off at the skill's
Placement Point (default 1.5 m). A payload's `TryGetTargetPlacement` contract takes priority.
Placement increases that minimum when necessary to clear the target's authored body
and the caster footprint, so stationary casts do not start inside large enemies.
Targeted animated skills use the sampled trajectory to derive their starting pose;
player-relative skills start at the configured pose and then apply their natural root motion. Root motion
is not stretched. Starts are snapped to NavMesh within 1 m to accommodate differences
between actor root height and baked surfaces. Initial warps use the locomotion
CharacterController footprint when available, falling back to the authored position
collider; animated position colliders can otherwise dip below the floor. The trajectory
uses the skill's character-collision policy and still checks world geometry and other
placement reservations. No valid pose means no cast or command-point spend.

Player-directed casts preserve authored vertical root motion (including Aires' jump).
Placement samples the full trajectory and aligns the contact point horizontally from
a grounded start; it does not subtract jump height from the starting position. An
explicit `RootMotionCCDriver.ZeroY` setting still selects planar sampling. Airborne
poses use the shared resolver's vertical-trajectory checks, including landing support.

Field allies reserve their `FieldAllyMember` and suspend autonomous movement until the
cast animation finishes. Helper commands retain the Helper manager's activation,
protection and hide lifecycle. Aim overrides and placement reservations are released
on completion, rejection, interruption and disable. Autonomous AI skills, Helper procs,
Chain Attack and Party Follow-Up retain their own entry points and targeting rules.

This supplies placement, aim and an optional character target; each payload retains its
own recipient rules. A payload that requires a friendly character (for example a targeted
healing delivery) still needs a valid recipient and cannot become an untargeted attack.

Player command-slot and entry casts whose payload uses `FaceDetectedTargetOnCast` capture a
`SkillFacingSnapshot` when the request is accepted, before any animation wait. The snapshot holds
either the explicit target already supplied by the command, the committed
`PlayerTargetingController.CurrentTarget` (within the 6 m facing-assist range), or the planar
camera-forward fallback from that same moment. It travels separately from
`SkillCastRequest.PrimaryTarget`; ordinary self/ground/friendly skills are not assigned an enemy
recipient merely to support facing.

At payload execution, `PrefabHitboxSkillPayloadDef` resolves only that snapshot. A changed Aim or
UI selection cannot redirect the wind-up; a dead, despawned, or pooled target falls back to the
captured direction and no second actor is selected. Skills using `KeepCurrentFacing` retain their
existing facing. `Aires_Skill_3` enables this behavior so its animation and world-space VFX align
with the command-time decision.

## Test Stage Damage And Energy Contract

`SkillDefinition.damageCoefficient` scales a skill from the caster's final
character Damage stat without coupling it to weapon damage. Final authored
damage starts from:

`level-resolved base damage + StatsHub.GetSkillBaseDamage() * damageCoefficient`

Upgrade-tree and support modifiers then modify that result. Skill critical
chance comes from the character through `StatsHub`; tuned Test Stage skills use
0 authored base critical chance.

`SkillUserSystem` uses 100 maximum Energy, regenerates 3 Energy per second, and
waits 2 seconds after spending before regeneration resumes. The rule is shared
by player-controlled and AI-controlled party actors. Room travel does not
restore Energy.

Current tuned skills are:

| Skill | Damage formula | Cost | Cooldown | Notes |
| --- | --- | ---: | ---: | --- |
| Roma Ultimate | `100 + Damage * 20` | 60 | 50s | 80 stagger |
| Aires Skill 1 | `100 + Damage * 12` | 25 | 10s | 60 stagger |
| Aires Taunt | 0 | 25 | 15s | radius 10, duration 4s, line of sight required |
| Elite Knockback | `20 + Damage * 0.9` | 0 | 10s | existing hit step remains 2x |
| Boss Heavy Combo | `55 + Damage * 0.55` per hit | 0 | 18s | three existing hits |
| Boss Projectile | `90 + Damage * 1` | 0 | 6s | existing projectile payload |

Boss Skill 2 remains the existing self-buff with zero skill damage and a
25-second cooldown. `Aires.Skill.2.Morph` remains an unequipped placeholder;
do not add gameplay effects or put it back into the default loadout until its
design is complete.

## Summon Skill Payload

`SummonSkillPayloadDef` is the runtime entry point for summon skills. It requires
an active `MapRunController`, resolves a `SummonController` on the caster, and
places spawned instances below the map's transient `SummonWorldRoot`. It does
not use `SummonRegistry` or `PartyRuntimeBinder`.

The payload snapshots count, lifetime, damage inheritance, healing power, area
radius, effect duration, max HP, and inherited upgrade IDs into
`SummonSpawnContext`. The controller enforces the per-skill cap and a total
active cap of 12, evicting the oldest eligible instance first. When no active
map exists, or when no spawn offset resolves to a valid placement, the payload
reports failure and the cast commits nothing — see
[Cast Execution Transaction](#cast-execution-transaction). In a composite
payload, sibling payloads still execute even when the summon step fails.
Placement layout orientation is configured independently from facing: caster
forward, aim direction, or world axes can drive the spawn-offset layout.

### Summon max HP

With `overrideMaxHealth` enabled the payload resolves

```
maxHealth = (baseMaxHealth + ownerMaxHealth * ownerMaxHealthShare)
```

then applies any `StatType.SummonMaxHP` aggregate from the Active Skill tree.
The result reaches the summon as a **flat `StatType.MaxHP` modifier** supplied
by `SummonedEntityRuntime` (an `IStatModifierProvider`).

> **Authoring requirement:** because the value is applied as a flat modifier on
> top of the prefab's own stats, the summon prefab's base max HP must be
> authored to `0` for the formula to land exactly. A non-zero prefab base HP is
> added on top.

### Summon cap

The effective per-skill cap is `perSkillCap` plus any `StatType.SummonCap`
aggregate from the tree, floored at 1.

### Inherited upgrade IDs

`inheritedUpgradeIds` lists upgrade IDs the summon should carry. At cast time
only the IDs the caster actually owns are copied onto `SummonedEntityRuntime`,
readable through `SummonedEntityRuntime.HasUpgrade(string)`. Summon-side modules
gate on this snapshot rather than reaching back into the owner's live selection,
so a summon keeps the build it was deployed with.

`SummonSkillPayloadDef.CollectUpgradeIds` declares these IDs, so the upgrade-ID
scanner and tree validation see them as used.

### Feno Minigun Terret

`Feno.Skill_MinigunTerret` points to the `MinigunTerret_Summon` prefab variant
and is assigned to Feno skill slot 2. Its root payload is a
`CompositeSkillPayloadDef` with two steps:

| Step | Gate | Payload |
| --- | --- | --- |
| Summon | always active | `SummonSkillPayloadDef` |
| Barrier | `feno.skill.minigunterret.part_c.barrier` | `BarrierSkillPayloadDef` |

Skill-level values: 25 energy, 12-second cooldown, 1 base charge, base radius 3,
base effect duration 10, caster-forward `(0, 0, 2)` spawn offset, one summon,
per-skill cap 1. Summon max HP is `200 + ownerMaxHP * 0.25` (475 for Feno at
level 1).

`MinigunTerret_Summon` runs a dedicated Behavior Designer subtree,
`Assets/Scripts/AI/MinigunTerretAI.asset` (overridden on the prefab's `AI
System/BehaviorTree` component in place of the generic `AllyAI.asset`). It
reuses the same Dead/Down gating and `HasEnemyFromSensor` target-acquisition
conditional as the generic ally tree, then runs `AiRotateToTarget` to yaw the
`Row` bone (yaw-only, unclamped, ~220°/sec) toward the acquired target. The
tree's `RotateRoot` shared variable is bound per-instance (not in the shared
asset) to the `Row` transform via a `SharedVariable` override on that
component. `WeaponMuzzleBinding` on the turret visual root references its
barrel-tip FirePoint under Row/Terret/FirePoint.Bone. The muzzle follows the model
and WeaponSystem computes its shot direction through the shared aim resolver.

The shared WeaponSystem launch path supports the turret muzzle and AI source.
The rotation-only behavior tree still needs to request firing to produce shots.
Part B retains its data/runtime contract — see
[Upgrade-Gated Status On Hit](WEAPON_SYSTEM.md#upgrade-gated-status-on-hit).

Its Active Skill tree is `Feno.Skill_MinigunTerret_Tree`:

| Node | Effect |
| --- | --- |
| `reinforced_chassis` | `SummonMaxHP` x1.30 |
| `calibrated_weapon` | `Damage` x1.25 |
| `extended_deployment` | `EffectDuration` +5s |
| `part_a` | `MaxCharges` +1, `SummonCap` +1 |
| `part_b` | grants `feno.skill.minigunterret.part_b.armor_piercing_rounds` |
| `part_c` | grants `feno.skill.minigunterret.part_c.barrier` |

The three trunk nodes have no prerequisites and can be bought in parallel. Each
Part requires all three and is mutually exclusive with the other two Parts, so a
full build spends 4 points.

## Cast Execution Transaction

A cast is a transaction that spans the **whole** wind-up, not a single instant.
Resources are reserved when the cast starts and settled exactly once when it
ends, whichever way it ends.

### Reservation lifecycle

`SkillInstance.TryReserveCast` takes the cast's charge out of the pool and its
energy out of the caster up front, and freezes the stats and upgrade selection it
was priced with. `SkillUpgradeStatSnapshot.CreateReadOnlyCopy()` copies both stat
modifiers and upgrade IDs; adding nodes to that copy is rejected. The reservation
keeps its own stats copy and exposes defensive copies through `Stats`, so a payload
cannot change the cooldown eventually committed by mutating a returned stats object.
`ExecuteReserved` uses the reservation's upgrades even if the instance's selection
is replaced or mutated during wind-up. `TryReserveCast` returns a
`SkillCastReservation`, which the caller must settle exactly once:

| Settle | Charge | Energy | Used by |
| --- | --- | --- | --- |
| `Commit()` | onto its cooldown | spent | payload reported success |
| `CommitChargeOnly()` | onto its cooldown | refunded | blocked pre-cast |
| `Release()` | refunded | refunded | everything else |

Every settle operation — and every reserve — is **idempotent**, so a cast that is
cancelled and then torn down again never refunds twice.

The orchestrator releases unsettled reservations in `finally` blocks at startup
and release, including exceptions in `OnStarted`, release callbacks and payloads.
A failed released cast stops its animation and reports execution failure. Pending
cancellation settles resources even if stopping animation throws. Direct
`SkillInstance.Cast` also releases its hold if payload execution throws.

After commit, exceptions in committed observers or the cast cue are logged and
do not refund resources or turn the result into rejection. Committed/failure
observers are invoked individually so one failing observer does not suppress the
others. `SkillUserSystem.EnergyChanged` follows the same observer rule during
reservation, commit, and refund. Resource cleanup does not undo world effects a
faulty payload already produced before throwing.

Two consequences are deliberate:

- **A reserved charge is gone immediately.** `SkillInstance.CanCast`,
  `TryGetChargeStatus`, and therefore the HUD all report the skill as
  unavailable while it winds up, so a second press cannot spend the charge the
  first cast is holding.
- **The stats snapshot is frozen.** A buff or debuff that lands mid-wind-up
  changes nothing about the cost, damage, radius, effect duration, or cooldown of
  a cast that was already priced. It applies to the next cast.

`SkillUserSystem` owns the energy side. `CurrentEnergy` / `currentEnagy` report
**spendable** energy (pool minus reservations); `StoredEnergy` is the raw pool
before reservations. `ISkillUser` was not extended — implementations that are not
a `SkillUserSystem` (for example `ChainSkillUserProxy`) keep the old
check-now / spend-at-commit behaviour.

### Event order

For an animated cast:

```
precheck → reserve → animation driver accepts → OnStarted → CastStarted
        → cast point → CastReleased → payload → Commit | Release + CastExecutionFailed
```

- If the animation driver refuses and there is no immediate fallback, the
  reservation is released and **neither `OnStarted` nor any cast event fires**.
  `OnStarted` has side effects on the caster (weapon stow, facing snap), so it
  must never run for a cast nothing accepted.
- `CastReleased` always means "reached the cast point", nothing more. A payload
  that then produces nothing is reported separately through
  `CastExecutionFailed`, and its reservation is rolled back.
- The immediate (no wind-up) path follows the same order; its cast point is now.

### Payload result contract

`SkillPayloadDef.ExecuteWithResult` is **abstract**. Every payload — production
code and test probes alike — answers for itself, because a payload that silently
returned early would otherwise charge the player for nothing. `Execute` remains
as a non-virtual fire-and-forget wrapper for callers that do not read the result.
`SkillEffectStep` follows the same shape.

What counts as success:

| Payload | Succeeds when |
| --- | --- |
| Projectile | at least one projectile is live |
| Prefab hitbox | the hitbox sequence is built and armed on its timeline events |
| Morph / Taunt | the runtime listener exists and is armed |
| Heal / area effects | the effect ran, **even over empty ground** |
| Summon / Barrier | at least one entity was actually deployed |

A valid cast that simply found no target still **succeeds and still costs**:
missing is a gameplay outcome the player owns, not a refusal the game refunds.
What does refund is missing configuration or context (`MissingAuthoringData`,
`MissingRuntimeContext`), a spawn/init failure, and a gameplay refusal such as
blocked placement (`PlacementBlocked`).

Failure reasons are `NoEffect`, `PlacementBlocked`, `MissingAuthoringData`,
`MissingRuntimeContext`, and `Rejected`. `SkillExecutionResult.PublicMessage`
maps them to a short player-facing line (`PlacementBlocked` →
`"Cannot deploy here"`); `DebugMessage` carries the verbose reason and is never
shown to the player.

`CompositeSkillPayloadDef` treats sibling steps as independent: a failing step
never stops the ones after it, and the composite commits as soon as **one**
enabled step succeeded. Steps that fail after that are logged with their index
and reason, but the effects that did land are never made free. A composite whose
enabled steps all fail — or that has no enabled step at all for the current
upgrade selection — fails as a whole and commits nothing. For a single component, a thrown exception reaches the direct `SkillInstance.Cast` caller after the reservation is released.

`SkillCastOrchestrator` raises `CastExecutionFailed`, re-exposed by
`CharacterSkillManager`, which `SkillCastFeedbackPresenter` renders.

### Caster context

`SkillCastContext.CasterContext` resolves the caster's `CharacteContext` and
calls `ResolveReferences()` **once per cast**; `CasterEventBus` and
`CasterStatusEffects` come from it. Payloads and the runtimes they spawn —
projectiles, hitbox sequences, morph, taunt — read peer modules from there rather
than running their own `GetComponent*` search.

This matters because character prefabs are not uniform: a module may sit on the
context root, above it, or on a child branch such as `GamePlayStats_System`. A
one-direction lookup matches some layouts and silently drops every `OnHit` /
`OnKill` for the rest. `CharacterContextModuleLookup` is the shared fallback when
no context is available, and sweeps the actor tree from its root as a last
resort so sibling layouts still resolve.

### Blocked pre-cast, and the summon exemption

Blocked pre-cast still consumes its cooldown — that rule is deliberate and
unchanged for ordinary skills. `SkillCastOrchestrator.SettleCancelledCast` calls
`CommitChargeOnly()`, so the cooldown burns and the **energy is refunded**.

**Skills tagged `SkillTag.Minion` are exempt.** A summon skill interrupted before
its cast point deployed nothing into the world, so it must cost nothing: the
reservation is released in full. Every other cancel reason (`Stunned`,
`Staggered`, `AnimationInterrupted`, `Disabled`, `CharacterDown`,
`CharacterDead`, `InvalidState`) also releases in full, and a request with
`stampCooldown: false` never burns a cooldown on any path.

### Cast execution state

`SkillCastContext.ExecutionState` (`SkillCastExecutionState`) is scratch space
shared by every payload in one cast. `SummonSkillPayloadDef` registers what it
spawned; `BarrierSkillPayloadDef` reads that list directly instead of searching
the scene.

## Active Skill Charges

`SkillDefinition.baseMaxCharges` (modified by `StatType.MaxCharges`) resolves
into `FinalSkillStats.maxCharges`. A skill with one charge behaves exactly like
the plain cooldown this replaced.

`SkillChargeState` holds the pool. Recharge is **sequential, not parallel**:
spending two charges at `t=0` with a 12s cooldown returns them at `t=12` and
`t=24`, never both at `t=12`.

- Unlocking a charge makes it available immediately.
- Losing one clamps the pool but keeps the oldest recharge segment running —
  no timer is ever restarted.
- A cooldown of 0 never actually spends a charge.

### One pool per skill

There is exactly **one** `SkillChargeState` per `SkillDefinition` per character.
`SkillChargeRegistry` owns the dictionary. `CharacterSkillLoadoutRuntime` binds
every `SkillInstance` it builds to the matching pool via `SkillInstance.BindCharges`.
The registry is shared with the manager's orchestrator.

Two loadout slots holding the same skill therefore draw from — and display — the
same charges: casting from slot A immediately makes slot B unavailable.

`SkillInstance` is the **only** place a charge is ever taken. The orchestrator
reserves through `SkillInstance.TryReserveCast` and settles through the returned
`SkillCastReservation`; it never deducts a second time.

A charge held by a cast that is still winding up is already out of the pool, so
`CanCast` and the HUD both report the skill as unavailable from the moment the
cast starts — not from its cast point.

Everything reads that one pool:

| Caller | Path |
| --- | --- |
| Command slot | `CanStartCastSlot` → `SkillInstance.CanCast` |
| Helper manual command / external cast | `CanStartPlayerCommandSkill`, `CanStartExternalSkill` |
| HUD | `CharacterSkillManager.TryGetSlotChargeStatus` |

`SkillSlot.runtimeSkill` is Unity-serialized, so a prefab can supply an instance
that never went through the factory. `EnsureCommandRuntimeSkill` /
`EnsureRuntimeSkill` re-bind any instance reporting `HasBoundCharges == false`.

### The helper manual command is character-owned

Despite the legacy `PlayerCommandSkill` name, this entry is **not** prefab-authored and does not
belong to the player. It is built at runtime from the Variant selected in
`ctx.baseStats.helperCommandSlot`, and only when that character's
`partyRole` is `Helper`. `CharacterStats.skillSlots` is authoritative for command slots the same
way, so both halves of a character's loadout come from the same asset with the same slot/variant
shape.

- The serialized `CharacterSkillManager.playerCommandSkill` field has been removed. There is no
  prefab fallback: a command slot with no configured option means the character has no manual
  command.
- The runtime entry goes through `CreateRuntimeSkill` / `BindSharedCharges` like any other, so it
  draws from the same shared charge pool as a command slot holding the same skill.
- Swapping `ctx.baseStats` rebuilds the entry. A cast still running against the previous
  character's instance is cancelled with `SkillCastCancelReason.InvalidState`; the same swap also
  invalidates it through `IsSkillEntryCastStillValid`.
- Call `CharacterSkillManager.RefreshCharacterOwnedLoadout()` after changing `ctx.baseStats` from
  outside. The helper actor is deactivated between summons, so its own `Update` cannot notice.

`chainAttackSkill` is untouched by all of this and remains prefab-authored.

### Helper proc slots and Skill Trees

`CharacterStats.helperProcSlots` is a list of `HelperProcLoadoutSlot`. Each slot holds
`HelperProcLoadoutOption` variants, and exactly one variant per slot is equipped at a time —
selected by the player on the Skill screen, persisted through `CharacterSkillSelectionStore`, and
resolved by `CharacterSkillLoadoutRuntime.RefreshHelperLoadout` through the manager.

- `AppendConfiguredHelperChainDefinitions` returns only the selected variant of each slot. An
  authored-but-unselected variant never reaches `AllyHelperProcController`.
- A proc's Skill Tree is `SkillHelperDef.executionSkill.upgradeTree`. The resolved
  `SkillUpgradeStatSnapshot` is cached on a runtime `CharacterSkillEntry` keyed by
  `SkillHelperDef`, so each selected proc variant keeps its own slot/option snapshot. Plain summon,
  party-health delivery, and Helper Chain Attack all start through
  `CharacterSkillManager.TryStartHelperProcSkill`.
- Proc entries still bind to the same shared `SkillChargeState` keyed by
  `SkillDefinition`. This separates snapshot identity from charge identity: two variants can
  carry different upgrade ids without creating independent cooldown pools.
- `CharacterActiveSkillProgress.TreeChanged` for a `helper:` key re-applies the affected variant, so
  a node unlocked in the lobby reaches the next assist without a rebuild of the whole loadout.

**Switching a variant never resets a cooldown.** Charges live in the shared registry keyed by
`SkillDefinition`, and the external entry for that definition is cached for the component's
lifetime; a switch swaps the snapshot on the existing `SkillInstance` rather than replacing it.
`AllyHelperProcController._nextReadyTimeByDef` (the proc's internal cooldown) is likewise keyed by
`SkillHelperDef` and is deliberately not cleared when a variant is unequipped. Queued party-health
requests for an unequipped variant *are* dropped, because they would otherwise fire for a proc the
player no longer has.

A cast or animation request still running against the variant being unequipped is cancelled with
`SkillCastCancelReason.InvalidState`, and the Helper manager clears its pending request before the
new variant can execute.

Querying a skill that has never been cast returns a **full** pool (`1/1`, `2/2`),
not a failure — the pool is created on demand.

### Time base and persistence

Charges use `Time.time`, so they keep ticking through the custom world-slow used
by hitlag and skill cutscenes and only stop on a real pause. State lives in
`CharacterSkillManager`, so it survives room transitions.

Charges are **not** written to save data. `CharacterSkillManager.OnLoad` calls
`ResetAllChargesToFull()` before rebuilding runtime skills, so a loaded run
always starts with full pools.

`SkillInstance.TryGetChargeStatus` returns a `SkillChargeStatus` for UI.
`ignoreResourceCosts` and `stampCooldown: false` paths keep their existing
behavior.

### HUD readout

`ActiveSkillChargePresenter` is the combat HUD readout for one command slot. It
owns no timer of its own: `CharacterSkillManager.TryGetSlotChargeStatus` is its
single source for cooldown state, and `TryGetSlotSkillDefinition` supplies the
icon. Two slots holding the same skill therefore always agree.

What it shows:

| Pool state | Icon | Charge number | Radial overlay |
| --- | --- | --- | --- |
| Full | Skill icon, or skill name when none is authored | Shown, `1` included | Hidden |
| Recharging, charge left | Same | Shown | Alpha `0.35` |
| Recharging, empty | Same | Hidden | Alpha `0.65` |

The overlay holds the fraction of the running recharge still owed, so the wedge
it clears sweeps clockwise from 12 o'clock. A white flash plays only on the
empty → usable edge; banking a spare charge on top of a usable one is not a
state change worth a cue.

A cast that is winding up already holds its charge, so the readout shows it as
spent from the start of the cast rather than at the cast point. If that cast is
then interrupted, the charge comes straight back.

The radial overlay means **cooldown and charges only**. The separate view alpha
uses `CanStartCastSlot` for readiness, including energy, animation and cutscene
locks. The UI does not duplicate those rules.

Charge status resolution rebuilds `FinalSkillStats`, so the presenter re-reads it
on a `0.1s` interval and displays the returned remaining/duration directly.
The UI does not extrapolate a second timer. Bind refreshes immediately when the
controlled character changes; later readiness/charge changes appear within 0.1s.

### Player / Ally loadout UI

The existing uGUI Skill Loadout screen presents `Active`, `Ultimate`, `Passive`, and `Combo`
in one bottom type selector. The left panel selects variants of the chosen type;
the right panel shows upgrades in that variant's tree. There is no Upgrades tab
or separate Passive/Upgrades region. Unmapped legacy entries preserve their
authored data and tree keys but do not become extra UI tabs.
Missing or ambiguous semantic mappings show **Not available yet**; the UI never
guesses a skill from its old index or asset name. Feno is configured; Aires/Roma
remain pending the mappings listed in the handoff.

`CharacterSkillLoadoutAccess` checks the active run lock and an active
`BasementContext`. Both session selection and Player/Ally manager mutation use
this permission. Helper Command/Proc retains its previous permission behavior.
Browsing trees and buying upgrades remain separate from changing the loadout.
Rejected selections re-read the equipped value. A lobby view opened during a
run reads the run snapshot, while runtime views read their character manager.

HUD `slotKind` maps Active to input 0 and Ultimate to input 1 through the manager.
Player/Ally with incomplete mapping cannot fall back to old cast indices. The
third HUD slot is inactive and the layout has space for two. Input labels use
the bound actor's Input System actions where present, with the authored action
asset as fallback. Labels use effective physical binding paths (including rebind
overrides), so keyboard layout changes do not introduce unsupported HUD glyphs.
Ally Party Command names/icons resolve the same skill as
its existing readiness and execution path. Helper and Party Follow-Up UI are separate.
`UIManager` requests a fresh command label on player binding and ally registration/
unregistration, so the previous actor's label is not retained after a party change.

## Party Follow-Up Skill Entry

Party Follow-Up execution uses `CharacterSkillManager.TryStartPartyFollowUpSkill` and
a dedicated runtime entry keyed by `PartyFollowUpSkillDef`. The entry deliberately
uses its Combo-owned upgrade snapshot (`party-combo` / `comboId`), shares the skill's normal charge
pool, ignores Energy, and still stamps cooldown on commit. Callers receive
request-scoped commit, failure, and cancellation callbacks; `CastReleased` is
not a commit signal. See [Party Follow-Up Skill System](PARTY_FOLLOW_UP.md).

### Gameplay VFX ownership (2026-10-07)

Defensive block impact and targeted-delivery impact now spawn through VfxSpawner.
Their positive authored lifetimes use Explicit and normal game time, preserving the
previous Destroy(seconds) clock instead of adding world slow. Targeted delivery's
legacy zero lifetime remains untimed until scene cleanup; the inspected production
Milano Skill 3 payload uses 3 seconds. Use a positive authored duration for bounded
impact effects. Cooperative block cleanup retains a VfxLease rather than destroying
the returned object. Projectile ball, pre-cast window, status loops and animation
loops also retain leases. Grenade/status/pre-cast fallback paths no longer bypass the
central spawn switch. Indicators and editor preview objects retain their own owners.

## Projectile Designer presets at skill release

The release's Shot Pattern overrides the payload's optional Shot Pattern. Its entries supply the
count and local launch poses at the resolved cast/marker origin. Without a pattern
the payload uses its existing projectile-count stat and spread angle. The release
chooses its ProjectileConfig from the marker override or payload/prefab default.
Assign Projectile Motion there. All entries inherit the same captured target point
and target lifetime, and the payload reports one successful release if any shot spawns.

From a selected release, **Open Projectile Designer** binds the Scene handles to its marker ID and samples the cast origin at its release frame. **Skill Aim** retains target-directed launch. **Character Forward on Ground** projects the character's release-frame forward onto the horizontal plane. Motion can still use the locked target. Pattern and Motion edits are draft-local until Timeline **Save All** embeds the edited assets in the skill. Editing inherited motion also copies its effective Projectile Config, including speed and collision modules.

During authored Motion, each projectile sweeps its own path with a kinematic Rigidbody. This lets several shots start at the same position even when their visual prefabs have solid child colliders. Returning the projectile to the pool restores its original body mode.

A release can retain its Projectile Config and inherit the skill's speed with **Use skill speed**. Older releases with an explicit config keep its Base Speed. Editing a payload fan's launch offset retains its world-up spread at other aim elevations. Generating a new Fan or Ring explicitly uses the pattern's local firing plane.

## Projectile Defensive Parry

Main-clip StandardSkills with a projectile payload expose a **ProjectileRelease** track. Right-click the track to add a release at the cursor, or select its label and add at the playhead. Drag a marker to retime it. Its details control the release time and optional Parry Window. **Save All** persists the markers and windows together. A window belongs to the marker's persistent ID, including when two markers cross. Deleting a marker also removes its window in the same Undo operation.

Right-click a release marker and choose **Duplicate ProjectileRelease**, or use the same button in **Event Details**. When markers overlap, choose the release by its number and time in the submenu. The Timeline selects the copy on the next free frame, or a previous free frame at the end of the playable clip. The copy keeps the launch settings, shared preset links and skill defaults. Marker-specific projectile overrides and any linked Parry Window are copied independently. Open and Close shift with the new release and stay within the clip. One Undo removes the copy and its window.

Select a **ProjectileRelease** marker to edit its volley. Enable **Override Launch Offset** and enter coordinates in meters relative to Cast Origin, or click **Create / Select Launch Position** and move the Scene handle at the release frame. Moving the handle enables the override for that marker. A zero offset fires from Cast Origin. Clear the override to inherit the payload offset. With an empty track, the **Cast Point** handle edits the payload offset.

Assign a **Projectile Config** asset on the marker to use its behavior and Base Speed for that volley. **Use skill speed** overrides the speed source independently. Leave the config empty to use the payload's config (or the projectile prefab's config) and the skill's Projectile Speed. Click **Save All**. Each marker retains its offset and config when retimed.

With both Pattern fields empty, each release uses the skill's Projectile Count and the payload's Spread Angle. Three simultaneous projectiles use one marker with Count 3. Three distinct volleys use three markers. With an empty track the projectile still fires once at Cast Point. Other composite steps retain their own timing. The first opened hitbox or successful volley commits the reserved cost once. Interruption closes an active hitbox and cancels outstanding releases. A shot already in flight continues independently.

**XGRH01_Action06** uses **Skill Aim** with zero pattern rotation. At release the center shot aims from the offset muzzle to the locked target's body. Four straight shots flank it at ±10° and ±20°. The marker config sets speed to 95 m/s and the straight motion ends after 90 m or earlier on impact. The two scythe swings and the volley share one cast cost. The Parry window follows the release ID. A command accepted in that window intercepts one projectile on contact with the player or their guarding ally.

While a defender guards an accepted projectile volley, the same cast's melee hitboxes deal damage to that defender without applying knockback. Other actors take the hitbox's configured knockback. The protection ends when the guard ends or the volley is resolved.

**CastReleased** signals the Cast Point. **CharacterSkillManager.ProjectileReleased(requestId, markerId)** signals a successful spawn once per volley. A legacy Cast Point volley supplies a null marker ID.

A command reserves one shot of one eligible volley. When windows overlap, the closest estimated time to impact wins, with Timeline order breaking ties. Successful Parry requires actual contact with the guarded player or ready substitute ally. Remaining shots can damage, hit a barrier or trigger a correctly timed Perfect Dodge. Each subsequent volley needs its own command. A guard already assigned to a released volley can follow it past the end of the cast.
