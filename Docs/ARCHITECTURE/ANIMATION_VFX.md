# Animation VFX

## Opening from a Skill Inspector (2026-10-21)

SkillAnimationVfxEditorWindow.OpenForSkill(skill, entryId) is the Editor entry point
for the Skill Inspector. It opens the existing Timeline window; it does not embed
a second timeline or duplicate animation data. Combo buttons pass the stable step
ID, so the existing adapter edits the step skill and the owner's Chain Window.

A matching current SetAnimationVfxData can be reused. Otherwise the window retains
a pending skill/entry request and asks for an explicit existing Authoring Component.
For ambiguous combo entries the user chooses an entry. Cancelling keeps the previous
binding. Persistent prefab assets cannot be used directly as preview targets; use
a scene instance or open prefab stage. The flow does not add components.

Source changes use the existing combined draft confirmation. HasInspectorDraft and
PrepareInspectorEdit coordinate Inspector edits with VFX, Hitbox and Parry drafts,
including a child skill edited through its combo entry. All asset values continue
to be owned by the existing adapters and serialized fields.

## Runtime Ownership

`AnimationVfxPresenter` is the shared runtime for animation-driven VFX. It reads
`IAnimationVfxCueSource` and does not depend on Skill, Melee, Dash, Reload, or an
editor authoring component.

Each animation owner starts a session and retains its
`AnimationVfxSessionToken`. `HandleCue` affects only that session, and
`EndSession` immediately cleans up any loops left by that animation. Multiple
sessions may use the same loop key without affecting each other.

`AnimationVfxAnchorContext` supplies the character root, cast origin, aim
transform, and Animator. The shared presenter must not discover Skill-specific
references itself.

`GenericBone` resolves a stored transform path below the context Animator root,
so the same cue contract works with Generic rigs as well as Humanoid rigs.
`WorldSpace` samples the bone pose once. `FollowAnchor` uses
`AnimationVfxFollowAnchor` to update world position and rotation in `LateUpdate`
without parenting the VFX to the bone, so animated or non-uniform bone scale is
not inherited. Other anchor modes retain their existing parenting behavior.

## Timeline Binding

### Hierarchy selection and slot ownership

Both tabs follow an unambiguous existing authoring target when unlocked, including
bones, nested models and an explicitly assigned external VFX root. Unlocking
immediately checks the current selection. `Use Selection` is explicit and can
switch a locked window; the normal Save All / Discard / Cancel guard still applies.
A container with multiple targets, an unrelated object or an unconfigured model
keeps the current draft and shows why the selection cannot be opened. Setting up
an unconfigured character requires the `Set Up Selected Character` button.

VFX slots retain Editor-only serialized owner, source asset and entry references.
New slots record that identity when created. Legacy slots already beneath a unique
owner adopt it when the Timeline session opens; names/prefabs/cue indices are never
used to guess ownership. Adoption and effect cue lookup include inactive parents,
so hidden Cutscene groups retain their entry and slot indices after reordering.
Selecting a bound slot or its effect follows the recorded
owner and selects the corresponding event, including Main/Cutscene switches within
the same draft. Flat Combo slots also retain their specific step identity.

The Timeline reports detached slots. `Repair Slot Ownership` restores a slot under
its recorded source/entry root in one Undo operation, keeping all effects and their
world poses. Unknown, ambiguous, missing-source or cross-scene bindings require
manual resolution; they are not silently assigned to the current character.
Misplaced slots are excluded from the wrong owner's preview and block saving or
rebuilding affected authoring data until resolved. Selecting another character
does not repair, delete or adopt its slots as a side effect. Standalone Cutscene
sources use their selected entry even when the preview's main-mode flag is active.

### Hitbox workspace

In the Hitbox tab, start with a Hit in the left browser, choose its Group/Shape,
then edit geometry and timing in the details panel. Clicking a Hit in the browser,
timeline, or selecting its shape in Scene View uses the same selection path and
seeks to the middle of the Hit. Clicking never changes timing or Hierarchy selection.
Dragging begins after four pixels and previews the edited time until release.

At 1200 pixels or wider, the browser, timeline and details are three columns.
The browser starts at 240 pixels (200–360), details at 360 (320–520), and the
timeline fills the remaining center space, retaining at least 400 pixels. Dividers
are fixed at 6 pixels; they never absorb the timeline's extra width. Below 1200, details move below the browser
and timeline. Dividers and independent scroll views resize each working area.
Editor-only workspace state retains dimensions, selected Hit ID, GroupKey, shape,
foldouts and scroll positions across recompilation. Clean sessions also retain
their Hit IDs. Undo/Redo resolves selections against the restored draft.

The attack picker retains a valid directly assigned source/entry even when it is
absent from Character Stats. Its cache refreshes after target rebinding or source
changes without reloading the draft. Hit rows reserve enough height for their two
lines, using a style without the mini button's fixed single-line height.

`+ Hit` inserts at the playhead and uses the selected group when available.
`Add Existing Group` toggles assignments; `Create Group` creates a Box, Sphere or
Capsule and assigns it in one Undo. Group edits affect every listed Hit sharing
that group. `Make Group Unique for This Hit` copies its anchor and shapes, gives
it a new key, and rewires only the selected Hit in one Undo. `Duplicate Hit`
continues to share groups. Unassigned groups remain under `Unused Groups`.

Hit details contain seconds, frames, duration, affected payloads, assignments,
damage and basic knockback. Group details contain Follow/Bone, shared Hit names,
`Solo Group` and `Focus Shape in Scene`. Shape details expose type, transform and
collider dimensions. `Resize Collider` changes collider geometry; Transform Scale,
Collider Center, policy, knockback curves/reactions and `Repair markers` are under
the initially collapsed `Advanced` section.

Transport, frame stepping, playhead, Snap, Zoom and Fit sit above the timeline.
The overflow menu contains other Event commands and `Revert Hitbox Changes`.
Reverting Hitbox discards shapes, group assignments/settings and Hit timing while
keeping VFX and other timing drafts. The global Save All/Revert All/status bar is
the only save status. Delete/Backspace acts on Hits only while their browser or
timeline has focus and no text field is being edited. Active coloring and the
`ACTIVE` caption are separate from the selected outline. Lock still keeps the
window bound when another Hierarchy object is selected.

### Animation and VFX editing

Hitbox Scene preview uses green for active groups and gray for inactive groups,
including the selected group. Selection is indicated by edit handles and a
`SELECTED` label with the group name, currently active hit numbers, and
`ACTIVE` / `INACTIVE` status; selection never overrides the activity color.

Timeline authoring uses `+ Add Event` beside playback controls, or the same
commands in the right-click menu. Events are added at the playhead. The VFX lane
remains visible when empty. Empty VFX events are valid; an unconfigured effect
must pass validation before saving. No prefab is chosen automatically.

Click a marker to select and seek without changing Hierarchy selection. Event
Details shows seconds/frames and every attached effect: Prefab, Action, Anchor Point,
Transform and action-specific fields. `Select in Hierarchy` is explicit. The
panel starts at 320 pixels, has a draggable divider, and moves below the timeline
under 1000 pixels. Source summary and preview diagnostics are collapsible.

Changes to Anchor Point, its bone/path, After Spawn and the other serialized effect
fields in Event Details resample the preview on the next editor tick at the
current playhead. The active Main/Cutscene section and playing/paused state are
preserved. This previews the draft without Save All; effects still obey their
event times and lifetime, so an inactive effect is not forced visible.

Scrubbing and continuous Play initialize each VFX preview at its exact event
time, including frames that skip over a marker. The Timeline temporarily samples
the configured character/camera animation at that event time to capture the
placement and anchor binding, then restores the current playhead pose in a
finally block. World Space keeps that initial pose; Follow Anchor retains the
same initial binding and follows the restored current pose. Continuous playback
does not rebind existing effects every frame. Main and Cutscene use their own
clip lengths. This affects editor preview only and does not save or retime drafts.
Particle simulation remains separate: this guarantees anchor/placement parity,
not identical historical world-space particle trails when seeking.

Skill Main previews default to **Party Command** motion, matching helper casts.
The skill's **Preserve Vertical Root Motion** setting retains authored jump height
when enabled; otherwise existing skills retain horizontal displacement and yaw.
The Brain and preview both honor this setting. Yaw and collision policy are retained
when height is enabled; the normal movement motor handles vertical ownership and
world collision. Bone animation remains intact in either mode.
The mode is shown beside Source details / Preview diagnostics; expand it to choose
**Full Clip** or **In Place** using Skill Preview Motion. This is a window setting,
not a saved skill field. The separate Preserve Vertical Root Motion checkbox edits
the skill working copy and is committed with Save All. It defaults off for existing
assets and applies to skill playback, including helper/Party Command requests;
it does not globally enable vertical motion for every helper skill. Cutscene and
non-Skill sources retain Full Clip preview motion.
For models beneath a character context, preview moves the actor root and retains
the model's local attachment pose, then restores both when preview stops.
This reproduces motion policy on unobstructed ground; runtime collisions, placement
teleports, and externally overridden cast/aim transforms still depend on game state.

The Timeline's **Anchor Point** labels describe their reference: **Character Root**
(`CasterRoot`), **Skill Cast Point** (`CastOrigin`), **Aim Reference** (`AimTransform`),
**Character Child Path** (`CustomChildPath`), **Humanoid Bone**, and **Animator Bone Path**
(`GenericBone`). Enum values and saved fields are unchanged. **Resolved To (Preview)**
shows the actual resolver's full Transform hierarchy path. Missing path/bone/runtime
bindings show an explicit Character Root fallback warning. This is preview context,
not a guarantee that runtime resolves to the same object.
**After Spawn** offers **Stay at Spawn Position** (`parentToAnchor=false`) and
**Follow Anchor Point** (`parentToAnchor=true`); changing labels does not convert
existing entries. Selecting Animator Bone Path still defaults to following, as before.

Character Root and Skill Cast Point are distinct anchors. Use Character Root for effects
authored relative to the character, regardless of its equipped weapon. Skill Cast Point
comes from the runtime skill user; when `useWeaponMuzzleForCastOrigin` is enabled,
it resolves to the equipped weapon's FirePoint. A model-only authoring scene has
no skill user and falls back to its root, so that preview cannot establish muzzle
parity. The event panel explains this distinction beside the Anchor Point field. Changing
an entry's Anchor preserves its authored placement and remains a draft until
Save All; it does not change the runtime meaning of Cast Origin for other skills.

Markers have a minimum 20-pixel hit target, a selected outline and full-name
tooltips. Overlapping hits open a selection menu. A drag starts after 4 pixels;
one completed drag is one Undo. Delete removes the selected editable event and
its effects unless a text field is active. Undo/Redo preserves event ownership.

`Snap to Frame` defaults on and uses the active clip's frame rate. Alt temporarily
bypasses snapping. Enabling snap never retimes existing data. Left/Right arrows
or frame buttons step the playhead; the time field seeks directly. `Frames`
changes ruler labels, Ctrl+wheel zooms around the cursor, and `Fit` restores the
complete range. Horizontal scrolling and zoom share coordinate conversion for
markers, ruler, playhead, context insertion and Hitbox. Main and Cutscene use
their own rates. Invalid duration/rate disables frame controls with a reason.

The Source Asset picker maps items using their final IDs after `AddChild` (Unity
assigns hierarchy-derived IDs). VFX dirty
detection ignores preview transform round-off up to 0.0001 units (position/scale)
or degrees (rotation); other cue settings are compared exactly. Actual pending
edits still require Save All, Discard, or Cancel before switching sources.

`AnimationVfxEventBinder` binds the shared Animancer event name `Vfx` on a
runtime event sequence. Occurrences are numbered from zero in sequence order.
Several cue records may share one cue index, and a marker may intentionally have
no cue records.

Animation owners are responsible for ending their own session on completion,
interrupt, cancellation, failed playback, state exit, and disable.

`MeleeComboSO.Step` owns an optional embedded `AnimationVfxTrack`.
`CharacterAnimBrain` starts one VFX session for the active step, binds `Vfx`
markers on the same runtime sequence as hit and chain callbacks, and ends the
session before replay, advance, combo exit, interrupt, or disable.

`CharacterAnimProfileSO` owns separate embedded tracks for `Dash Forward`,
`Dash Backward`, and `Reload` while retaining the existing `ClipTransition`
fields. Dash and Reload states own their session tokens and clean them up on
replay, completion, state exit, interruption, profile change, or disable.
Upper-body Reload and Dash can therefore keep independent sessions active at
the same time, including when both tracks use the same loop key.

Cutscene skill VFX uses the shared `AnimationVfxPresenter` with the `Cutscene`
GameObject layer override, but opts out of `TimeSlowManager.WorldTimeScale`.
Cutscene presentation slows the world behind the character, while the cutscene
animation and its VFX should play at presentation speed.

## Editor Source Adapters

`IAnimationVfxTimelineSource` is the shared editor contract for source/entry
identity, `ClipTransition`, VFX cues, validation, save ownership, and lane
descriptors. V2 provides `SkillVfxTimelineSource` and
`MeleeComboVfxTimelineSource`. V3 adds
`CharacterAnimProfileVfxTimelineSource` with stable entries `dash.forward`,
`dash.backward`, and `reload`.

Open `Tools > RB > Animation VFX > Animation Event VFX Timeline`. The old Skill
timeline menu opens the same window. Skill contributes Cast Point plus
conditional Pre-Cast and Hitbox lanes. Melee contributes repeatable
HitStart/HitEnd events and an editable normalized Chain Window. Character
profile entries contribute no gameplay lanes; they use Animation, VFX, and
Other Events only.

The top-row `Lock` toggle pins the Timeline to its current authoring target when
Hierarchy selection changes. `Locked` remains set across script recompiles and
Animation/VFX-Hitbox switches. Turn it off to follow subsequent selections again.
`Use Selection`, the target field and source/entry controls remain explicit ways
to change the target while locked, with the usual pending-draft confirmation.

Event Details shares the window's IMGUI layout tree with the timeline, so its
scroll view receives the final available size. It appears beside the timeline
at widths of 1,000 pixels or more, with a resizable 320-pixel default width;
below that it appears underneath. The selected event's time and VFX fields stay
visible and editable within the panel as the window is resized.
The inner scroll viewport fills the panel's available height, including the
bottom layout on narrow windows. Long effect lists scroll independently of the
timeline, down to the final effect and Add/Revert controls. The 110-pixel minimum
is a lower bound, not a fixed viewport height.

`SetAnimationVfxData` is the only scene authoring component. It owns generic
source/entry selection, hierarchy placement, preview state, validation, and
save/load actions. Skill, Melee, and Character Profile data all flow through
their `IAnimationVfxTimelineSource` adapters.

The timeline window uses deterministic editor sampling rather than firing a VFX
and allowing it to advance on editor time. It samples the animation pose first,
reconstructs OneShot and loop state from every `Vfx` marker up to the playhead,
then simulates each ParticleSystem to its elapsed cue time. The temporary
preview clone pins each ParticleSystem with `useAutoRandomSeed = false`, a fixed
`randomSeed`, and `useUnscaledTime` so resampling the same playhead time
reproduces the same particle state without flicker; the source prefab asset is
not modified. Forward playback advances the cached systems incrementally at 75
FPS; scrubbing, rewinding, and playback-loop wrap restart simulation at the
requested time. Pause leaves the sampled animation and VFX state frozen, while
Stop, source changes, window close, and Play Mode transitions clear the timeline
preview.

Timeline sampling and manual preview are separate modes. Entry preview buttons
and `Play All VFX` retain realtime editor-clock playback. Starting either mode
stops the other so they cannot control the same temporary playback instances.
Runtime event binding and `AnimationVfxPresenter` are unaffected.

### Draft and save boundary

Every Timeline edit stays in an Editor draft until `Save All`: event timing,
Cast/Placement Points, Chain Window, VFX, Hitbox and Parry. The status bar lists
pending categories; errors appear below it. `Revert All` reloads all categories.
`Revert VFX Changes` in Event Details restores the current section's VFX markers
and effects while keeping other timing, Hitbox and Parry drafts. Revert dialogs
name their scope; unchanged sections have disabled buttons.

`AnimationTimelineDraftSession` owns transient copies of the root, combo execution
skill and affected payloads. It wraps the existing source adapters and suppresses
their Save inside the session. Session IDs preserve event identity through sorting,
including coincident events and multiple effects per marker. Preview reads draft
transitions and authoring hierarchy entries. Runtime formats remain unchanged.

Save follows read, draft edit, validate, apply to copies, commit, then save.
Preflight checks VFX, Hitbox, Parry, source validity and external changes before
touching any source. Hitbox markers merge with other draft events. Callbacks and
the End Event stay intact. Only changed owners are saved with SaveAssetIfDirty,
including combo owner/execution skill when needed. External edits block Save All
and retain the draft; Revert All explicitly reloads current source values.

Animation/VFX-Hitbox and Main-Cutscene switches retain the session. Changing the
character, Source or Entry, or closing the window, resolves pending edits with
Save All / Discard / Cancel. Serialized transient sessions survive recompiles;
Undo/Redo includes draft timing and scene authoring objects. Authoring Inspector
save/revert/source-selection commands route through the active Timeline session.
Non-VFX children below the configured source root are not removed.

After an accepted change to a different source asset, authoring replaces the old
source's slots across the entire source root, including inactive Main/Cutscene
containers and legacy flat slots. Ownership validation runs before this cleanup;
another actor's slots are not cleared. Source selection and slot replacement undo
together. Cancel or a failed Save All leaves the current draft and hierarchy intact.
Switching Main/Cutscene within the same skill retains the session, event IDs and
both modes' effects. Reverting VFX for one mode still rebuilds only that mode.

Generic bone paths are stored in the existing custom-path field for serialized
compatibility, but are interpreted relative to the Animator rather than the
character context root. The authoring entry's `Use Selected Bone` button accepts
only a Transform below the preview Animator and writes the Animator-relative
path. Selecting `GenericBone` defaults the entry to `FollowAnchor`; authors may
still switch it to `WorldSpace`.

Melee step GUIDs are editor identity only. Run
`Tools > RB > Animation VFX > Assign Missing Melee Step IDs` when IDs are empty
or duplicated. The command changes IDs only.

## Animator Clip Playback

`IAnimationVfxCue` carries an optional `AnimClip` (`AnimationClip`). When set,
`AnimationVfxPresenter` calls `PlayAnimClip` after spawning the VFX instance:
it looks for an `Animator` via `GetComponentInChildren`, then gets or adds an
`AnimancerComponent` on that Animator's GameObject and calls `animancer.Play(clip)`.
No `AnimancerComponent` is required on the prefab beforehand — it is added at
runtime if absent. The clip's own `wrapMode` determines looping behavior.
For OneShot cues, `AnimationVfxPresenter` passes the clip length to
`VfxSpawner` as the minimum lifetime, so pooled VFX are not returned before the
animated VFX clip can finish. If no `Animator` is found on the instance, the
call is silently skipped.

In the editor, `SkillVfxAuthoringEntry.SamplePreviewAnimClip` samples the clip
via `AnimationClip.SampleAnimation` at the current preview time. OneShot cues
clamp to `clip.length`; StartLoop cues wrap with modulo. The helper is called
from `UpdateVisualPreview` (realtime preview) and `SampleTimelinePreview`
(timeline scrub preview). No `Animator` component is required for editor
sampling — `SampleAnimation` writes transforms directly.

`AnimationVfxCue` and `SkillVfxEvent` both serialize `animClip`. The authoring
entry's `Configure` and `CreateAnimationData` methods round-trip it through
save/load. The Inspector field is shown only when the action is not `StopLoop`.

## VFX Pooling

`VfxPool` is a component on the `GamePlaySystem` prefab, sitting alongside
`VfxSpawner` on the same GameObject. `VfxSpawner` resolves it through
`EnsurePool()` from `Awake`, from runtime-created spawners, and before each VFX
instantiate request, falling back to `AddComponent` only when the pool is absent
(e.g. runtime-created spawners in tests). The `Max Per Pool` field on the
`VfxPool` Inspector controls the idle-instance cap per prefab and defaults to
20.

`VfxSpawner` also owns the presentation policy for damage numbers. The
`Show Player And Companion Damage Numbers` Inspector flag is disabled by
default, suppressing numbers on targets whose `CharacteContext.TargetIdentity`
is `Player` or `Companion` while leaving enemy and generic targets unchanged.
Runtime settings may toggle the same policy through
`ShowPlayerAndCompanionDamageNumbers`. Damage-number call sites must pass the
resolved `IDamageable` target so the spawner can apply this policy centrally.

`VfxPool` manages a per-prefab `Stack<GameObject>`. All VFX that flow through `VfxSpawner`
(`SpawnVfx`, `SpawnLoopingVfx`, `StopLoopingVfx`) are automatically pooled; no
call-site changes are required.

`PooledVfxHandle` is added to each VFX instance the first time it is
instantiated. It caches the particle system array, loop flags (captured before
any `CalculateLifetimeAndDisableLoops` mutation), trail renderers, and the
original `localScale`. Scale is applied as `_originalLocalScale * scale` inside
`PrepareForReuse` — the `*=` pattern from the old `InstantiateVfx` is removed
to prevent compounding scale across reuses. New instances are instantiated with
the requested position, rotation, and parent so `Awake`/`OnEnable` see the first
spawn pose.

**Lifecycle for pooled instances:**

1. `VfxPool.Get` pops an idle instance (or calls `Instantiate(prefab, pos, rot,
   parent)` if the stack is empty), then calls
   `handle.PrepareForReuse(pos, rot, parent, scale)`.
2. `PrepareForReuse` clears any `AnimationVfxFollowAnchor`, stops any
   `AnimancerComponent` under the VFX, restores loop flags, sets
   parent/pose/scale, activates the object, and calls `ps.Play` with a fresh
   random seed on each particle system.
3. When the VFX's lifetime expires, `WorldTimeScaledVfx.Update` calls
   `handle.ReturnToPool()` instead of `Destroy`. For immediate removal,
   `StopLoopingVfx(allowParticlesToFinish: false)` does the same.
4. `ReturnToPool` clears any follow-anchor helper, stops any VFX Animancer
   playback, stops and clears all particle systems, clears trail renderers,
   reparents the instance to the VfxSpawner transform with
   `worldPositionStays = false`, deactivates it, and pushes it back to the
   stack. If the stack already holds `MaxPerPool` (20) entries, the instance is
   destroyed instead.

**Safety invariants:**

- `_isPooled` on `PooledVfxHandle` guards against double-return from concurrent
  paths (e.g. `StopLoopingVfx` and `WorldTimeScaledVfx.Update` racing).
- `VfxPool.Get` null-checks each popped instance and skips destroyed ones,
  protecting against VFX that were parented to an enemy and destroyed with it.
- Idle instances live under the VfxSpawner GameObject (DontDestroyOnLoad) so
  they survive scene unloads and parent-object destruction.
- `WorldTimeScaledVfx.OnEnable` resets `_destroyAfterLifetime = false` and
  re-caches `_handle` on every activation, so pool reuse does not carry over
  stale lifetime state from a previous use.
- Runtime-added `AnimationVfxFollowAnchor` components are disabled when no anchor
  is configured and are re-enabled only when a `GenericBone` `FollowAnchor` cue
  configures them again, so a later `WorldSpace` cue cannot keep following an old
  bone.
- Runtime-added or prefab-authored `AnimancerComponent` instances under a pooled
  VFX are stopped before reuse and on return to the pool, so a cue with no
  `AnimClip` cannot continue playback from a previous cue.

## Skill Compatibility

Skill assets continue to serialize `SkillVfxEvent` in `SkillDefinition`.
`SkillVfxCueSource` exposes that existing list through the shared runtime
contract without duplicating or migrating asset data. `AnimationTimelineBinding`
owns Skill/Chain/Melee VFX leases keyed by playback channel and generation. It
ends those leases during session cleanup, before public terminal observers run.
`SkillVfxPresenter` retains its component identity for existing prefabs and forwards
cast cancellation/disable cleanup to Brain's internal facade. It no longer owns a
second session dictionary or subscribes to the public playback/VFX event stream.
Disabling it still suppresses main-skill VFX and ends its leases. Cutscene stage
VFX and camera ownership remain with `CutsceneSkillPresenter`.

Skill continues to serialize only `SkillVfxEvent`; its adapter does not create a
second VFX list.
