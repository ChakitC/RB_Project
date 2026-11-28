# Animation VFX

## Parry Window command distance (2026-11-16)

Select a Parry Window marker and edit **Max Parry Distance (m)** directly below
the **Window** selector in its details,
then **Save All**. Each window owns `DefensiveParryWindow.maxCommandDistance`:
zero means unlimited, positive values limit planar root-to-root distance between
the caster and the targeted Player. The exact boundary is included. Invalid
negative/non-finite values block saving. This is separate from approach stand-off.

The active window is the sole command-distance source for Contact, Timed Approach
and Cooperative Parry. Ready cues and input share the same eligibility check.
Leaving range hides readiness without consuming the offer; re-entering during the
same open window restores eligibility. Accepted approaches are not cancelled by
this admission-only limit. Existing windows and legacy single-window skills keep
unlimited range until authored; saving a limit materializes the legacy window.
The obsolete Skill/component `commandRange` fields are hidden and retained only
for serialized/API compatibility; runtime never reads or copies them.
Draft copy, Undo, save/reload and old snapshot migration preserve the window value.

## Combo Timeline character preview stage (2026-11-14)

Combo Designer **Open Timeline** opens `TimelineCharacterPreviewStage`, a temporary
`PreviewSceneStage`, with a completely unpacked character copy. The original
character prefab and the main scene are not authoring targets. Renderer materials
are copied for this session; gameplay MonoBehaviours, cameras and audio listeners
on the character copy are disabled. Animation sampling and VFX authoring remain
available. The requested execution Skill is bound before initializing the draft,
so old authoring slots stored in the character prefab are not imported as edits.

**Save All** commits the existing Skill draft, including its authored payload data,
through `AnimationTimelineDraftSession`. It does not save/apply the character
prefab, VFX prefab, or scene. VFX authoring objects enter their owner's scene before
Undo registration, so creating preview slots does not dirty the main scene.
Each stage belongs to one Timeline window; other windows cannot adopt its copy.

VFX playback clones also belong to the authoring entry's scene. World-space and
GenericBone-follow effects deliberately remain unparented, so they must be moved
explicitly into the preview scene instead of staying in the active main scene.
Reusing a clone after its author changes scenes refreshes this scene ownership.
This applies to both Timeline sampling and **Play Visual Preview** without changing
anchor/follow behavior or the source VFX prefab.

**Close Preview** uses the usual Save All / Discard / Cancel guard. Leaving through
Unity's stage breadcrumb with pending edits retains the character, material copies
and draft in a hidden temporary preview scene. **Reopen Preview** restores that
same workspace; Save All also works while it is hidden. A clean breadcrumb exit
or final window destruction disposes the temporary objects and materials. Script
reload disables playback without deliberately disposing the workspace. This is
session-local editing, not recovery storage for an Editor crash or restart.

The preview is restricted to Skill sources. Explicit **Edit Hitboxes** on a prefab
keeps its existing Prefab Mode workflow. Selecting another character while Timeline
Preview is open or hidden now asks **Save All / Discard / Cancel** for pending edits,
then closes the old preview and switches automatically. A clean draft switches
without a prompt. Cancel or a failed save keeps the current workspace. This also
applies to **Use Selection**, the Character field and **Set Up Selected Character**.
An unconfigured character selected outside the preview is prepared as part of the
switch; unrelated objects and ambiguous selections keep the current draft. **Lock**
still prevents automatic selection following.

## VFX marker selection selects placement (2026-11-07)

Clicking a VFX event marker now selects its existing authoring placement in the
Hierarchy, using the same selection path as **Select VFX Pivot**. One effect
selects its placement transform (the authored prefab instance when present);
zero or multiple effects select the whole Slot. Inactive slots/effects are
included. Individual effects in a group still have their **Pivot** buttons.

Selection resolves the VFX cue ordinal within the event's owning entry, including
Main, Cutscene, Combo and Rush All View. The temporary active authoring entry is
restored. Timeline-originated Hierarchy notifications are consumed so they do
not switch source/phase, seek again, or interrupt a marker drag. Timeline keyboard
focus stays in the window. Multi-marker selections, other event kinds, missing
slots and Play Mode do not trigger automatic pivot selection. Selection never
creates slots or saves data; normal external Hierarchy selection following remains.

## Shared cue conversion and Timeline cleanup (2026-11-02)

`AnimationVfxCueUtility.Clone(IAnimationVfxCue)` and
`ToSkillEvent(IAnimationVfxCue)` are the shared, runtime-safe value conversions.
They retain asset references and every cue setting, including Camera Shake, but
copy mutable curves with their keys, tangents, weights and wrap modes. Null cues
and null curves remain null. Authoring `CreateData()` converts the result of
`CreateAnimationData()`, preserving prefab resolution and placement defaults.
The Timeline factory and draft Revert use the same conversion; Revert VFX now
restores saved shake settings instead of resetting them to defaults.

Skill and Cutscene adapters share cue-list copying. The input is read before
clearing the destination, including when a reorder passes the adapter's own
list. This fixes Cutscene adapter cues disappearing after MoveCueIndex. Storage
and Undo remain owned by each adapter; no serialized layout or asset migration
is involved.

`AnimationVfxCueIndexUtility` owns only move/removal index arithmetic, shared by
AnimationVfxTrack, SkillDefinition and hierarchy slots. Owners still decide
which entries to delete, how null entries behave, and when to record Undo or
save. In particular, track removal discards null entries while Skill removal
retains them. Multiple effects on the same cue move together.

Draft Revert and timing comparison share saved-source selection for Main,
Cutscene, Rush and Combo entries. Combo Chain Window edits use the existing
action-window conflict/Undo/snapshot path. Save All preflight, event identities,
callbacks, snapshot comparison and display/preview caches retain their rules.

The cleanup review retains separate Hitbox, Parry, Rush, Audio and Camera Shake
lifecycles. Hitbox/Hit shake depend on confirmed damage, VFX shake on spawning,
Hit Lag uses real time, Rush markers belong to phases, and Audio scrubbing is
silent with phase-owned loop cleanup. Their similar-looking preview and runtime
paths are not interchangeable. No character-reference resolution or gameplay
dispatch changes are part of this cleanup.

## Timeline editor performance (2026-10-30)

The Save bar and unsaved-window indicator share a display snapshot, refreshed
at most every 100 ms while drawing. Timeline input, explicit edits, Undo/Redo
and authored VFX placement notifications invalidate it immediately. The bounded
refresh also catches script edits without notifications. Save All, source-switch
confirmation and Inspector edit guards continue reading the current data and
performing full validation; a cached Saved state cannot authorize a write.

VFX snapshots reuse ownership validation and entry/slot discovery within each
read, and resolve the common anchor context once. Cue comparisons read all
serialized settings directly, retaining the existing transform round-off
tolerance. Hierarchy/anchor validation is still fresh on every Save.

Read-only GUI and Scene passes, and each preview update, reuse their single-mode
source adapter within that pass. Cache identity includes target, draft, root,
entry, all-entry phase and mode, so switching any of them fetches fresh data. Main/Cutscene
adapters remain independent because their mode is mutable; adapters are not
retained across input events or GUI passes. Animation and particles retain the
75 Hz preview scheduler. Only the Timeline window redraw is capped at 30 Hz;
Scene view, event crossings, seeking and final transport updates keep their
existing behavior. Idle previews still unsubscribe from Editor updates.

During Hitbox dragging, forward VFX samples advance the existing preview only
when cue settings/placement, VFX marker times, clip/revision, source/entry, motion
mode and vertical root-motion policy match the previous sample. Reverse seeks,
changed inputs and mouse release perform a full sample; release also flushes
after an incremental sample when no throttled request is pending. Undo, authored
VFX component edits, project changes and Stop invalidate reuse.

Hit/Shape/Advanced details share one SerializedObject within the panel pass,
applying edits before refreshing it for the next section. This preserves direct
group/anchor edits and Undo without rebuilding separate serialized views for
each subsection. Scene preview builds activity and geometry once per pass, keeps
interactive controls in stable order, and draws each outline once in ascending
priority: inactive gray, selected inactive yellow, active green.

CPU Profiler markers: `RB.Timeline.AuthoringStatus`, `RB.Timeline.Source`,
`RB.Timeline.Tracks`, and `RB.Timeline.Preview`. Profile idle, playback, marker
dragging and VFX placement separately. Display caching does not change the
serialized Timeline data or runtime event dispatch.

## Multiple combo action windows (2026-10-30)

Every combo entry exposes a **Melee Approach** range. Selecting its row opens
the maximum slide distance and stopping distance in metres and the start and end
frames of the selected clip. The handles edit the same normalized window as the
frame fields. The draft records edits against the step's stable entry ID on the
combo root, including when two Actions use the same execution Skill.
Stop Distance constrains inward player Root Motion throughout the selected Action
as well as its extra slide. Start/End Frame and Max Slide Distance only control
the extra slide; an empty window does not disable the Root Motion stop. Distance
is measured from the player root to the target body's near edge. A close-range
facing hold prevents sudden reversal; see `SYSTEMS/MELEE_COMBO.md`.

Dash intervals share one range lane and I-frame intervals share another. Range
lanes expose a count and indexed get/set/remove callbacks alongside add; existing
single-range APIs still address index zero. The editor tracks selected and dragged
interval indices separately from the row index. The details selector, overlap menu,
handles and context commands all address that interval on the working combo owner.
Adding selects the new interval; deleting selects the next available interval.
The original range fields remain the first interval; deleting it promotes the
next one without modifying its timing. See MELEE_COMBO.md for runtime semantics.

## Combo I-frame Window (2026-10-30)

The **I-frame Window** range lane uses the same independent range binding and
Undo/Save All workflow as Dash Window. It writes `iFrameWindowN` on the combo
step, never VFX markers or the execution Skill's clip. Existing assets and older
open draft snapshots default to a disabled 0/0 range. Configure each Action's
Open/Close to enable it; see MELEE_COMBO.md for damage-time behavior.

## Combo Dash Window (2026-10-30)

Combo entries expose independent Chain Window and Dash Window range lanes.
`AnimationVfxTimelineLane` now supports optional range getters/setters, mirroring
its existing point bindings; drag handles, context-menu commands and the details
panel all use the selected lane's binding. Existing single-range sources retain
their original source-level binding. Dash timing uses the same draft/Undo/Save All
flow and persists to the combo step rather than its execution Skill or VFX markers.
Equal Open/Close disables Dash cancellation. See MELEE_COMBO.md for runtime rules.

## Hit Start: On Damage → Impact VFX (2026-10-30)

Select a **HitStart** marker in Animation / VFX to edit **On Damage → Impact VFX**.
The same controls appear in the selected Hit's HIT details in the Hitbox workspace.
Prefab, Scale and Spawn Policy edit the existing payload step's `impactVfx` through
the shared Hitbox draft, with Undo/Redo, Revert and Save All. Shared HitStart markers
show each affected payload separately. HitEnd has no duplicate impact settings.

These are damage-confirmed effects, not timed VFX events: the existing
`SkillHitboxSequenceRuntime` spawns them at the contact point only after
`DamageResult.Applied`. EveryHit emits for each successful damage application;
FirstHitPerStep emits once across all targets during that step activation;
Disabled emits none. Timeline playback alone does not simulate a damage hit.
On first prefab assignment, legacy zero scale becomes 1 and a disabled policy
becomes EveryHit. Merely viewing the controls does not modify saved settings.

## Per-Hit Camera Shake (2026-10-31)

Select **HitStart → On Damage → Camera Shake → Enable Camera Shake** in
Animation / VFX, or select a Hit in the Hitbox workspace. The same field is also
available in the payload step Inspector. Each Hit stores its own nonnegative
`cameraShakeStrength`; **0 disables shake** and larger values produce stronger
impulses. Existing assets default to 0. Changes participate in the shared draft's
Undo/Redo, duplicate/reorder, Revert and Save All.

The **Enable Camera Shake** checkbox controls both the gameplay impulse and the
timeline marker. Unchecking hides the marker and the strength/duration controls,
but retains their values; checking again restores them. First enabling an
unconfigured/zero-strength entry sets strength to **1**, retaining duration 0's
0.2-second default. Existing positive-strength settings remain enabled on load.
The serialized `cameraShakeDisabled` flag defaults to false for backward
compatibility, so older assets and unsaved drafts keep their existing behavior.

`SkillHitboxSequenceRuntime` requests `GameplayCameraController.AddImpulse` only
after `DamageResult.Applied`, once across all targets and shapes in that Hit's
activation. Misses, prevented damage and interrupted/inactive hits do not shake.
Later Hits and a new cast can shake again with their own strength. Shake works
without an Impact VFX prefab and independently of its Spawn Policy. The existing
camera's aiming multiplier still applies. Timeline preview does not apply damage
or shake the gameplay camera; its temporary preview camera can simulate these
Hits at HitStart. Timed `ShakeCamera` markers remain independent and can add an
additional impulse if authored alongside a damage-confirmed shake.

Open authoring sessions upgrade older zero-shake snapshots on domain reload,
preserving unsaved edits without introducing false source conflicts.

Each Hit also stores **Shake Duration (s)** (`cameraShakeDuration`). A positive
value sets that impulse's duration; **0 uses the existing 0.2-second default**.
Strength 0 still disables shake. Durations belong to individual signals, so a
later short Hit cannot shorten an earlier long shake that is still playing.

Both Hit and VFX also expose **Frequency (Hz)**, **Strength Mode**, and (in Curve
mode) **Strength Curve** beneath their shake duration. Positive frequency repeats
the existing Bump waveform that many times per second without changing duration;
**0 retains the original single pulse across the full duration**. For example,
10 Hz over 0.6 seconds produces six cycles. Constant mode keeps the authored
strength as the waveform's multiplier. Curve mode multiplies it by a normalized
curve: **X = elapsed time / duration (0–1), Y = strength multiplier**. Thus a
1-to-0 curve fades from full strength to zero; a 0-to-1 curve builds up. Empty
curves use a 1-to-0 fade, and selecting Curve in the Timeline initializes that
editable ramp. Negative/non-finite sampled multipliers become zero. The existing
camera aiming multiplier still applies.

These settings are stored separately per Hit/effect as `cameraShakeFrequency`,
`cameraShakeStrengthMode` (Constant = 0, Curve = 1), and
`cameraShakeStrengthCurve`. Old assets retain frequency 0 and Constant mode.
Disabling shake or switching to Constant retains the authored curve. Duration
handle edits stretch the envelope over the new duration while Hz stays fixed.
Curve keys, tangents, weights and wrap modes are copied through cue conversions;
each runtime impulse owns a curve snapshot, so later edits and overlapping hits
cannot alter a running shake. Frequency/mode/curve-only changes enable Save All
and participate in Undo/Redo, duplicate and reload just like strength/duration.

Camera Shake uses small duration endpoints in the **upper strip of its owning
track**, like Parry Impact: Hit shakes above Hitbox, and VFX shakes above VFX.
Enabled endpoints are visible without selecting an event; there is no separate
Camera Shake track. Labels identify the Hit/VFX number, effect/payload number
when needed, and duration in seconds. Drag the endpoint to resize the duration.
The start stays attached to the event; resizing does not move HitStart/HitEnd or
VFX spawn timing. Clicking an endpoint selects its owning event's details.
The Hitbox workspace places each endpoint above its own Hit row; Rush **All**
keeps endpoints above the Hitbox/VFX lanes in their respective phases.
Coincident endpoints offer a selection menu before dragging. Disabled or
zero-strength entries have no marker. Frame snap and Alt bypass,
zoom, Undo/Redo and Save All apply. A click preserves duration 0/default; a drag
stores a positive duration (at least one frame with snap, or 0.001 s without).
An arrow at the right edge indicates a duration extending beyond the visible
timeline. Its handle remains reachable and adjusts the full duration relatively,
without clipping the stored value. For Hits the endpoint is an authoring guide from
HitStart: the runtime impulse still starts only when damage succeeds.

## VFX Camera Shake (2026-10-31)

Select a **VFX** marker, then configure **On Spawn → Camera Shake** on the desired
effect: check **Enable Camera Shake**, then set **Strength**, **Duration (s)**,
**Frequency (Hz)** and **Strength Mode / Strength Curve**. These settings also
appear on `SkillVfxAuthoringEntry` and survive Undo/Redo, cloning, Save All and
conversion between skill and shared animation VFX cues. Strength defaults to 0/off;
duration 0 uses 0.2 seconds. Existing VFX therefore keep their current behavior.

`AnimationVfxPresenter` shakes once after a One Shot or Start Loop successfully
spawns during gameplay. Stop Loop, missing prefabs and ended sessions do not shake.
Loop playback does not keep generating impulses. Editor preview/scrubbing does
not shake the gameplay camera. Multiple effects at one marker can each emit their
own configured impulse, and VFX shake is independent of damage-confirmed Hit shake.
Disabling only camera shake still spawns the VFX normally and preserves its shake
settings through cue conversion, duplication and Save All.
VFX dirty detection compares strength, duration and the disabled flag explicitly.
Changing only one of these settings on an already saved effect enables **Save All**
and writes the updated cue; transform round-off tolerance does not apply to shake
settings. Undoing the sole edit returns the entry to Saved.

## Player Parry Window (2026-11-01)

Each Combo Action has a **Player Parry Window** row beside its Dash/I-frame
windows. This is the defender's manual Parry input timing; the existing **Parry
Window** row continues to describe an attack that can be intercepted by the
command-based Defensive Parry system.

Click **Enable Player Parry…** on the new row, then check **Enable Player Parry**
in Event Details. The first enabled range defaults to normalized 0.1–0.3. Drag
Open/Close to resize, or drag the middle to move the whole range while preserving
its duration. Frame snap, zoom, undo, multiple ranges and Save All use the existing
Timeline draft workflow. Disabling preserves authored ranges and hides their
markers. The bar turns green while the preview playhead is inside; preview does
not perform damage or start a gameplay Parry.

Press the existing **Parry** input (currently Space on keyboard) inside a range
to request the existing Defensive Parry command. The enemy must also have an open,
valid Parry offer and a ready defender with a safe approach. Holding a rejected
press through Open does not retry; release and press again. Open is inclusive and
Close exclusive. Outside melee, the existing command behavior is unchanged.

Acceptance cancels melee and its hitboxes immediately and clears the queued combo.
The same command-owned guard then uses the enemy's Approach, Impact marker, recoil
and On Success settings. Impact occurs at the existing contact/approach milestone,
not at button press. **Interrupt Skill** ends the enemy's animation/root motion
and remaining hits; **Continue Skill** suppresses only the accepted strike.
A fresh attack after recovery starts at Action 1. Rejected commands preserve
melee. The window alone never prevents damage and creates no separate guard or
Impact session. The feature defaults off.

## Per-Hit Hit Lag (2026-11-01)

Select a HitStart in Animation / VFX, or a Hit in the Hitbox workspace, and
expand **Hit Lag** below Camera Shake. Enable, Duration (real seconds), Time
Scale, Constant / Curve mode, and Curve are stored on each HitboxStep. Enabling
an unconfigured step initializes 0.06 seconds and 0.05 Time Scale. Disabled
settings are retained. Numeric edits commit on Enter or focus loss. Curve X is
normalized real time; Y blends from normal speed (0) to the configured Time Scale
(1). Empty curves use constant slowdown. Zero duration produces no lag.

Hit lag fires once per activation on successful damage, including ordinary melee
combos; misses and prevented damage do nothing. The yellow `Lag 0.06s` indicator
appears above its Hit only when enabled with positive duration. It marks the
trigger, not an animation-time duration: resize Duration in the details because
its units are unscaled seconds. Camera Shake's pink duration handles remain
independent. Multi-event selection adds **Hit Lag · Selected Hits** with mixed
values and single-operation Undo; HitStart/HitEnd for the same step count once.
VFX entries are not assigned Hit Lag. Save All persists the Hit draft as usual.

**Preview Hit Lag** starts Timeline playback just before that Hit. Timeline Play
also simulates a successful impact at HitStart. Preview has separate animation
and impulse clocks: the pose/playhead slows, while shake age advances without
the lag multiplier. The Camera toggle controls the companion view, not whether
lag is previewed. Pause freezes both preview clocks, Stop/scrub clears the
simulation, and subsequent loops restart it. No Editor global time scale or
gameplay damage is changed. Runtime Cinemachine impulses also use unscaled time,
so a Hit Lag never freezes or stretches camera shake.

## Camera Shake Preview (2026-11-01)

The Timeline toolbar's **Camera** toggle is on by default in Animation / VFX,
Hitbox and Rush All. Pressing **Play** opens the companion camera and plays all
enabled Hit/VFX shakes against the Timeline clock, without selecting an event
first. The camera follows the current authoring character over the shoulder.
The Timeline keeps keyboard focus, including its Space shortcut.

**Pause** freezes the shake at the current Timeline time. **Stop**, natural
completion, scrubbing, source changes and closing the Timeline remove its shake
offset. Normal Loop/Repeat All restarts the schedule; Rush Loop media cues run
once across its pose cycles, matching VFX preview. Playback Speed scales both
animation and shake time. Overlapping authored shakes add together. A Hit
simulates successful damage at HitStart; VFX requires an assigned prefab and
a One Shot/Start Loop action. Disabled/zero-strength events and Stop Loop are
excluded. Draft settings are snapshotted on each Play/resume, including unsaved
Hit timing and VFX settings. Turning **Camera** off stops linking without stopping
the animation. Closing the companion window does not reopen it until Play again.

For a single event without playing the Timeline:
Open the **Camera Shake** category for a Hit or VFX, enable shake, then click
**Preview Shake**. The companion **Camera Shake Preview** window creates a
temporary **Over Shoulder** camera following the Timeline character's position
and planar facing. No camera needs to be placed in the scene. Hit and VFX panels
pass their own authoring character explicitly, so the view does not depend on
the current Hierarchy selection or another Timeline window.

The preview reads the actor context's `baseStats.thirdPersonProfile` when present.
For standalone authoring models it resolves a unique `CharacterStats.CharacterPrefab`
reference to the model prefab (for example, Roma uses `ChaDef.Roma`). Ambiguous
matches never select the first asset; **Shoulder Camera Settings → Camera Profile**
allows an explicit preview-only selection. Without a profile, the game's default
third-person profile is used. The preview uses pivot/shoulder offsets, side,
vertical arm length and free-look distance from that profile, the scene's unique
GameplayCameraController initial pitch, and the current gameplay FOV preference.
It does not write those settings. The pivot follows the actor root, not an animated
shoulder bone. For nested actor/model layouts, the context root owns the pivot.

- **Preview Once** plays the current draft's Strength, Duration, Frequency and
  Strength Mode/Curve. **Loop Preview** re-reads the draft each cycle, with a
  0.25-second rest between cycles. Saving the skill is not required.
- **Stop** removes shake while the shoulder camera continues following the
  character. **Match Scene View** switches to a fixed copy of the current Scene
  View angle. **Over Shoulder** reattaches the view to the character.
  **Reset Camera** restores the opening view mode (normally Over Shoulder).
  In Scene View mode, moving Scene View does not change the preview until
  Match Scene View is pressed again.
- The camera renders the existing scene and any current animation/VFX preview.
  Per-event Preview Once/Loop is independent of Timeline playback; it does not
  trigger damage or spawn an effect. Timeline Play uses the existing animation
  and VFX preview alongside the camera schedule. A Hit preview assumes a
  successful hit. Disabled shake and Stop Loop VFX cannot start a shake preview.
- Preview uses the same Bump waveform and `CameraShakeImpulseSignal` modulation
  as gameplay at its baseline strength; the gameplay aiming multiplier and
  concurrent combat impulses are not simulated. The shoulder pose matches the
  undamped, unobstructed Cinemachine rig; gameplay collision avoidance, follow
  damping, aim zoom, recoil and cinematic overrides are not simulated.
  Parity tests guard both the native shoulder geometry and the native
  Cinemachine waveform/velocity against the editor sampler. Preview samples
  locally without publishing to the global impulse manager.

The disabled, hidden camera lives in a private preview scene and renders to a
temporary texture in the window. Closing the window, entering Play Mode, or
reloading scripts releases both resources and the preview scene. Preview does
not change the scene's camera, source assets, draft values or dirty status.
Hit bindings follow the Hit's stable ID so deleting/reordering Hits cannot
silently switch the preview to a neighboring Hit.

## Live placement edits in Timeline preview (2026-10-30)

In the project's **Animation Event VFX Timeline**, right-click the VFX row at
the warning frame and choose **VFX → DashFlare**. The **+ Add Event** menu also
offers this command at the playhead. In Target Rush **All**, **+ DashFlare**
opens the phase under the playhead and inserts the warning there. The marker
starts as a red One Shot 2.6 units above the caster and lasts 0.45 seconds.
The marker and Event Details show **DashFlare** as soon as it is added.
Move the marker or adjust its pivot, then choose **Save All**.

**Add Prefab** and **Empty Effect** create a One Shot with **Animator Bone Path**
set to `root` and **World Space** after spawn. The path is relative to the
character's Animator. For a rig with a different bone name, select its bone
before saving. Duplicating a cue keeps its original attachment.

**Select VFX Pivot** selects the authored prefab placement for a single-effect
marker. Each effect also has a **Pivot** button when a marker contains several
prefabs; **Select Slot (whole group)** selects their shared container. The slot
origin can be at the character's motion bone while effects have individual
offsets, so it must not be presented as the effect's own pivot. Selection uses
Unity's Pivot mode and does not move the slot or rewrite saved effect offsets.
While a World Space effect is visible, its Scene move, rotate, scale and transform
handles use the playback effect's origin at the current playhead. Dragging a
handle edits the authored placement using the parent's pose at the event time.
Before emission or after preview expiry, the ordinary placement handles return.

Moving, rotating or scaling an authored VFX entry or slot with Scene handles or
the Transform Inspector now queues a fresh sample at the current Timeline time.
Undo/Redo also refreshes an active animation preview. Requests are coalesced by
the existing preview update throttle, without resetting the playhead or playback.
Particles are resimulated from their event pose, including world-space particles,
so an already emitted burst reflects the new placement without pressing Play.
Only transforms inside this Character's authored VFX slots trigger the refresh;
animated bones and detached playback objects do not. Runtime After Spawn behavior
and serialized VFX settings are unchanged.

## Live VFX authoring preview (2026-11-13)

The Timeline observes Undo modifications and Unity ObjectChangeEvents for its
authored VFX. Moving a prefab root or slot invalidates its placement; editing
particle modules, renderers, child transforms or referenced materials invalidates
that entry's disposable clone. Affected entries replay at the current cue age
with their deterministic seeds. Event-pose binding, stop-tail timing and the
Timeline playhead remain on the existing sampling path, including World particles.
These edits do not change simulation space or save particle overrides to assets.

Notifications coalesce into the existing editor tick. A placement edit reuses the
clone; content edits rebuild only the affected entry. Unchanged entries advance
without restarting. Source fingerprints are computed on creation/edit events,
not polled every frame, and suppress duplicate notifications and preview feedback.
Undo/Redo uses the changed objects reported by Unity. A concurrent seek retains
the canonical full sample. No second editor update subscription is introduced.

## Prevent Preview/game VFX anchor drift (2026-10-29)

The Timeline's Anchor Point, Bone/Socket and Motion Bone controls evaluate the
selected VFX event's own frame before changing its anchor. They preserve the
effect's world position, rotation, scale and After Spawn mode in one Undo group.
The authoring slot follows the selected anchor while WorldSpace playback still
detaches the burst at its event time. If a marker contains several entries, the
changed entry is moved to its own marker at the same time, so the other effects
keep their anchors. Invalid anchors, zero scale, cycles and anchors outside the
recorded authoring root are rejected without changing the anchor data.

Use **Choose Bone / Socket…** for weapon attachments and
**Use Motion Bone (keep event pose)** for effects positioned around the body.
The VFX control reuses the existing Hitbox Bone Picker diagram, search, model-pose
view and weapon/socket display. It opens on the active Timeline Character's model
Animator and fills the read-only Animator path on confirmation. Cancel leaves the
VFX unchanged; changing the Timeline source, model or draft invalidates the picker.
Changing an anchor no longer automatically enables Follow Anchor. The full
event-frame conversion belongs to these Timeline controls; raw Inspector fields
remain low-level authoring fields.

Generic FBX preview reads the explicitly imported motion bone and RootT/RootQ
curves. It removes the absolute motion-bone pose and applies only displacement
from the clip origin through the existing Full Clip / Party Command / In Place
policy. Party Command retains its planar/vertical setting. Bone identity must
resolve uniquely; unsupported/non-FBX clips retain the existing sampling path.
The extracted bone's rest pose is restored relative to the model, not copied
as a prefab-local rotation: FBX clips can animate the parent axis conversion
differently from the prefab, which otherwise tips the character by 90 degrees.
This mirrors the Generic root-motion extraction used by Animator, but does not
simulate runtime collision, aim/IK, animation blending or target-dependent motion.

Save All reports non-blocking warnings for CasterRoot cues on root-motion clips
and unresolved preview anchors such as a CastOrigin with no real cast point.
Each VFX entry offers pose-preserving Bone/Socket controls next to its warning.
Intentional actor-origin/world effects can still be saved. Warnings never perform
bulk conversion of existing assets, and normal missing-data validation still
blocks invalid saves. Previously authored raw-root offsets need review; Roma
Action 2 was migrated separately before this prevention workflow was added.

## Runtime model Animator for VFX anchors (2026-10-29)

Skill VFX anchor contexts use `ctx.AnimBrain.BoundAnimator`, then
`ctx.Visual.ModelAnimator`, before an unambiguous single-Animator fallback.
The Timeline's authoring anchor context uses the same resolver. A controller
Animator on the Player root must not hide Roma's model Animator when resolving
GenericBone/HumanoidBone cues. No new context bindings are introduced.

On load/duplicate, a slot whose cues all use the same GenericBone is parented
under that bone when it is inside the slot's recorded authoring root. This keeps
the authoring placement and saved bone offset stable while scrubbing. WorldSpace
bursts still detach at their event pose during playback. Mixed-anchor slots and
model bones outside the entry's authoring root retain their existing hierarchy.

## Duplicate VFX from the Timeline (2026-10-29)

Right-click a VFX event marker and choose **Duplicate VFX**. For overlapping
markers, choose the intended event in the Duplicate VFX submenu. The new marker
stays in the same entry/phase, one clip frame later (clamped to the event limit).
Every authored cue in that slot is copied from the current draft, including
prefab, action/loop settings, attachment and pose. The copy has independent
authoring entries and is selected after insertion. Empty slots can also be copied.
Duplication is one Undo operation and remains unsaved until Save All; it is
disabled in Play Mode. `SetAnimationVfxData.CopyTimelineVfxSlotEntries` populates
the empty destination slot from a cue snapshot without replacing existing entries.

## Hit insertion and unpaired markers (2026-10-29)

Use `+ Hit` at the playhead, or `Add Hit Here`, to add an independent row even
inside another Hit. A new row spans 10% of the clip, clipped at the end. Drag
either endpoint or the entire bar to overlap, nest, or align Hits. Each row
keeps its own start, end, damage multiplier, groups and hit policy. With
Once Per Step, two overlapping rows can each damage the same target once.
Multiple shapes in a single row share that row's hit policy. The payload records
which step each chronological HitEnd closes. Older sequential payloads use
their original event ordering until their window timings are edited.

Malformed or legacy drafts retain their data. The HITS browser now lists every
unpaired marker omitted from the Hit bars, with seconds and clip-relative frames.
Clicking it seeks to its time; Delete removes that marker with Undo. Advanced >
Repair markers still edits raw normalized timing. Save continues rejecting invalid
event sequences; no markers are silently discarded on load or Save.

## Save-time runtime Hitbox Bones (2026-10-28)

The Hitbox Group's **Bone** button defaults to **Timeline Character**, using the
same Animator root as the active Character's Hitbox preview (2026-10-29). A
standalone authoring model does not need a CharacteContext to list its bones.
An explicit Runtime Character override still takes precedence; the picker also
offers discovered runtime owners and an actor prefab/scene field. Select
Timeline Character in that list to return to the current Timeline model.

Model bones default to **Follow on confirm: AnimatorRoot**; **CasterRoot — Actor
hierarchy** remains available for actor sockets. Confirmation sets Follow and the
relative Bone path together in one Undo and remembers the chosen runtime actor
(or clears the override for Timeline Character). Timeline model selection always
uses AnimatorRoot; actor sockets under CasterRoot require a runtime actor.
Selecting/browsing or cancelling does not change the
Hitbox draft. A changed runtime model, source draft or explicit character
invalidates the open picker. Prefab/model asset transforms are read-only.

Dragging a Bone accepts the Timeline model when no runtime override is assigned,
or the runtime owner's model/hierarchy. Model bone selection switches a CasterRoot
group to AnimatorRoot; foreign and ambiguous paths are rejected. Only a relative
path is stored, never a reference to a preview Transform. Shape rebasing uses the preview's current
pose when both anchor bases are available. Save uses the same Character scope
as Bone Picker: the active Timeline Character when Runtime Character is empty.

Timeline Save All validates bone anchors against the selected Character before
writing any asset, including Timing-only edits and Rush Start/Loop edits made
before opening the Hitbox session. It checks all groups, including unused groups,
because the runtime prepares every group before executing a payload. A failed
preflight reports the skill/payload/group, actor prefab or scene character,
anchor space and path; drafts remain available for correction.

With Runtime Character empty, Save validates the active Timeline Character. If
that Character has a context, its actual runtime model/hierarchy is checked;
otherwise AnimatorRoot paths are checked on the Timeline model. Other discovered
loadouts do not block this authoring save (for example, Enemy_Base cannot reject
a Roma bone). This does not certify compatibility with other character models.

Explicit runtime-owner validation discovers owners from the authoring context, loaded character loadouts,
the Test room's selected enemy and catalog skill overrides, and prefab loadouts
(including variants/nested prefabs). `Runtime Character` beneath the Save bar
adds an explicit actor for unbound prototypes; choose its CharacteContext owner,
not the standalone preview model. It supplements automatically discovered users.
With that explicit override, Save checks every discovered owner's actual model.
Nonempty CasterRoot paths still require an actor. An invalid explicit actor never
falls back silently. Empty CasterRoot paths and Payload-local groups do not
require model discovery.

Prefab dependency discovery uses `SkillHitboxPrefabDependencyIndex`. It builds a
reverse dependency graph in short Editor-update slices and reuses it across
Save All / Bone Picker requests. Asset imports, moves and deletions invalidate
the changed entries and their dependent prefabs, including variants and nested
prefabs. The postprocessor updates the graph incrementally; ordinary Skill saves
do not rescan every prefab. A query finishes pending work synchronously, so an
immediate first Save after a domain reload can still wait for the initial scan.
Only the asset dependency graph is cached: loaded actors, CharacterStats skill
bindings, prefab contexts, current runtime models and Bone paths are read and
validated on each runtime-owner Save. Timeline Character saves read the current
character's roots and paths directly. A previous successful Save cannot hide a missing Bone.

The preflight reads context Visual/AnimBrain bindings without spawning actors or
modifying their references. Automatically built visuals validate against
CharacterStats.CharacterPrefab (or the slot loader's current stats), not a
placeholder Animator on the actor. CasterRoot starts at the context; AnimatorRoot
starts at the model Animator. Replaced preview children cannot satisfy paths
under a dynamic ModelRoot. Preplaced models use the runtime anchor resolver.
For GRS02 Skill_2, `root/c_traj` belongs to AnimatorRoot.

This validates the discovered/explicit bindings and their configured models;
arbitrary runtime reassignment or form overrides still need runtime testing.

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

After melee approach applies its late displacement, `PlayerMovementCC` requests
`AnimationVfxFollowAnchor.RefreshAfterActorMovement(actorRoot)`. This resamples
only active followers whose anchors are beneath that actor root, including
effects first spawned or re-enabled from the pool earlier in the same LateUpdate
phase. Their normal LateUpdate alone may not run until the next frame. Followers
register on configure/enable and unregister on disable or clear; pool reuse as
World Space therefore cannot retain a previous actor binding. Cue timing, particle
simulation, world-space effects and the authored Follow settings are unchanged.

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

In Animation / VFX, paired HitStart and HitEnd markers have a translucent green
connector behind them, matching the height of other range lanes. Endpoint colors
remain green/red. Connectors follow previewed marker drags and viewport zoom;
unpaired or reversed intervals have no connector. Main and Cutscene pair
independently. The connector is visual only; existing marker editing and
background scrubbing are unchanged.

In the Hitbox tab, start with a Hit in the left browser, choose its Group/Shape,
then edit geometry and timing in the details panel. Clicking a Hit in the browser,
timeline, or selecting its shape in Scene View uses the same selection path and
seeks to the middle of the Hit. Clicking never changes timing or Hierarchy selection.
Moving a whole Hit begins after four pixels. Resizing an edge begins after more
than one horizontal pixel and follows mouse displacement from the original edge,
so grabbing the wider edge hit area does not jump the time to the pointer.
Hold Shift while dragging either edge for 10x finer adjustment and temporary
frame-snap bypass; changing Shift mid-drag preserves accumulated movement.
Both operations preview the edited time until release.
During Hitbox timeline dragging, animation poses and hitbox anchors keep following
the latest playhead; expensive VFX restarts are coalesced to at most 15 updates
per second, with a breathing interval after each restart. Releasing the mouse
flushes VFX to the final time on the next Editor update, including backward seeks.
Full Hitbox validation runs after the drag; Save still performs fresh validation.
Repeated moves to an unchanged snapped time do not add redundant Undo snapshots.

A yellow outline marks the Hit selected for editing; green fill independently
marks a Hit active at the playhead. A selected active Hit has both. In Scene View,
active shapes always have green wireframes, including when selected and using
Resize Collider. A selected inactive shape is yellow; other inactive shapes are
gray. The SELECTED label and edit handles still identify the selected shape.
Overlapping copies cannot cover active green: selected inactive outlines are
drawn after inactive geometry, then active outlines are drawn last. This affects only
Repaint; picking and transform controls retain their original order.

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

`+ Hit` inserts at the playhead and always creates a uniquely named group with
a default Capsule at local (0, 1, 1), following Caster Root. The new group is
assigned only to the new Hit; existing geometry and assignments remain unchanged.
The new Hit, group and shape are selected, with GROUP and SHAPE expanded for
editing. This also applies to `Add Hit Here` and `+ Hit at Playhead`. Payloads
sharing the timing each get their own new group and shape. The entire addition
is one Undo operation and stays in the draft until Save All. An overlapping or
invalid range creates nothing. Use `Add Existing Group` to opt into shared geometry.
`Add Existing Group` toggles assignments; `Create Group` creates a Box, Sphere or
Capsule and assigns it in one Undo. Group edits affect every listed Hit sharing
that group. `Make Group Unique for This Hit` copies its anchor and shapes, gives
it a new key, and rewires only the selected Hit in one Undo. `Duplicate Hit`
continues to share groups. Unassigned groups remain under `Unused Groups`.

`Copy as New Hit` in HIT details or a Hit's context menu creates a new Hit in
the next free gap (wrapping to an earlier gap if needed). It keeps the duration
and all per-Hit damage, hit-policy, knockback, Hit Lag, Camera Shake, curves and
VFX settings. Every assigned group, its Follow/Bone and all shapes are copied
with unique keys, so editing the new geometry or curves leaves the original
untouched. Shared timing duplicates all connected payload steps together and
copies each payload's own assigned groups. The new Hit and its first shape are
selected automatically. If no gap fits, the copy shares the original timing.

`Copy Hit` snapshots the selected Hit; `Paste Hit` in HIT details or `Paste Hit
at Playhead` in its context menu places an independent new Hit at the playhead.
Right-click an empty timeline area for `Paste Hit Here`. Paste preserves duration
in **seconds**, including across animation clips. It allows overlaps and touching
endpoints, and rejects ranges outside the destination clip without shortening
the copied Hit. Cross-source paste into a payload with shared timing is rejected;
use `Copy as New Hit` there to preserve all connected payload settings. Copy
does not edit the draft. Each creation is one Undo and stays pending until Save
All. The Hit clipboard survives source changes and script reloads within the
Editor session; VFX prefab references use persistent asset IDs. A missing copied
VFX asset blocks paste. Copied bone paths retain their original meaning, so check
the attachment when pasting to a different rig. Parry timing, animation/VFX lanes
and payload-level defaults are not part of a per-Hit copy.

`Copy Group` is available in the Group's `…` menu and GROUP details. Select a
destination Hit (including one in another Hitbox payload or Skill), then use
`Paste Group` in HIT details or the Hit/Group menu. Paste appends an independent
group with a unique `_Copy`, `_Copy2`, etc. key and assigns it only to that Hit.
It copies Follow/Bone and every shape's type, transform and collider settings;
the destination Hit retains its timing, damage, knockback and existing groups.
Each paste is one Undo operation and remains a draft until Save All. Repeated
pastes do not share shape data with one another or the original. The clipboard
keeps the values from Copy across source switches and script reloads during the
current Editor session. Bone paths keep their original anchor-relative meaning;
when pasting onto a different rig, choose its Bone if the path does not match.
Existing Save validation still rejects unresolved anchors.

The Group menu beneath a Hit uses `Remove Group from This Hit`: it removes only
that Hit's assignment, keeping the group's geometry and all other Hits. The menu
captures the clicked Hit, even if selection changes before its callback runs.
Removing the last assignment keeps the geometry in `Unused Groups`, where
`Delete Unused Group` permanently deletes it only if it is still unassigned.
Both operations support Undo/Redo. A Hit with no groups needs a new assignment
through `Add Existing Group` / `Create Group`, or deletion with `Delete Hit`,
before saving. Removing an assignment does not remove the Hit or its timing.

Hit details contain seconds, frames, duration, affected payloads, assignments,
damage and all knockback settings. Enabling `Knockback` in `HIT` reveals Distance,
Duration, Progress curve, Reaction and Interrupt actions together for the selected
Hit. Group details contain Follow/Bone, shared Hit names,
`Solo Group` and `Focus Shape in Scene`. Shape details expose type, transform and
collider dimensions. `Resize Collider` changes collider geometry; Transform Scale,
Collider Center, hit policy, hit-cache reset and `Repair markers` are under
the initially collapsed `Advanced` section. With a Shape selected in Hitbox mode,
press **W** to move, **E** to rotate, or **R** to resize its collider. The keys
work in the focused Timeline or Scene View. Text entry, handle drags and Scene
camera navigation retain their keyboard input.

Transport, frame stepping, playhead, Snap, Zoom and Fit sit above the timeline.
When Hit timing changes, merging markers back into the working sequence reuses
their existing StringAsset name references. Only a previously unbound event kind
falls back to an AssetDatabase lookup, once per kind in that merge. Marker IDs,
original callbacks and unrelated draft events remain attached during reordering.
The overflow menu contains other Event commands and `Revert Hitbox Changes`.
Reverting Hitbox discards shapes, group assignments/settings and Hit timing while
keeping VFX and other timing drafts. The global Save All/Revert All/status bar is
the only save status. Delete/Backspace acts on Hits only while their browser or
timeline has focus and no text field is being edited. Active coloring and the
`ACTIVE` caption are separate from the selected outline. Lock still keeps the
window bound when another Hierarchy object is selected.

### Animation and VFX editing

Hitbox Scene preview uses green for active groups, yellow for a selected inactive
shape, and gray for other inactive shapes. Selection is also indicated by edit handles and a
`SELECTED` label with the group name, currently active hit numbers, and
`ACTIVE` / `INACTIVE` status; selection never overrides active green.

Timeline authoring uses `+ Add Event` beside playback controls, or the same
commands in the right-click menu. Events are added at the playhead. The VFX lane
remains visible when empty. Empty VFX events are valid; an unconfigured effect
must pass validation before saving. No prefab is chosen automatically.

Click a marker to select and seek without changing Hierarchy selection. Event
Details shows seconds/frames and every attached effect: Prefab, Action, Anchor Point,
Transform and action-specific fields. `Select in Hierarchy` is explicit. The
panel starts at 320 pixels, has a draggable divider, and moves below the timeline
under 1000 pixels. Source summary and preview diagnostics are collapsible.

In Animation / VFX, Ctrl/Command-click or Shift-click toggles multiple editable
event markers (including VFX and HitStart/HitEnd) in one clip/phase. Selected
markers have white outlines. Drag any selected marker to translate the group;
plain-clicking another marker starts a new selection, and Escape clears it.
Select both Hit endpoints to move a complete Hit. The same event selection works
in Rush All within one phase; switching phase or Main/Cutscene starts a new group.
AudioCue markers also participate in click selection, box selection and group dragging.
Parry and range-lane handles retain their window controls. Event Details groups the
available fields by Hit, VFX and AudioCue. Each section shows its applicable target
count. **Edit Active Event Only** opens the active marker's individual controls.
Within one VFX marker, **Edit all effects together** edits its whole slot.

Choose **VFX → Choose Bone / Socket** to attach the selected spawn effects to a
bone. The editor samples each marker at its event time, preserves the effect's
world position, rotation and scale, then returns to the playhead. Effects moving
together keep their slot. Moving a subset to a different bone creates one marker
at the same time for that subset. An unavailable anchor cancels the entire edit.
Each transform axis is editable independently. Playback and lifetime fields show
the number of effects with the matching action. Stop Loop cues participate in
loop settings. Hit settings include damage, feedback and knockback. Audio cues
share action, clip reference, loop key, follow, volume and pitch controls.

The shared panel edits **Enable, Strength, Duration, Frequency, Strength Mode,
and Curve** across the selected Hit/VFX settings. Values that differ display
Mixed (`—`); only the edited field is written, and each edit is one Undo operation
across every owner. Numeric fields commit on Enter or focus loss, so typing `0.x`
does not apply an intermediate zero. Fields remain editable when shake is off or
Strength Modes differ. Mode changes preserve existing curves; empty Curve mode
retains the runtime's default 1 → 0 fade. Turning Enable off preserves settings;
turning it on initializes only zero/invalid strengths to 1, matching individual
authoring. Curves are copied per target, including key weights and wrap modes.

Every spawn effect in a selected VFX event is included. Stop Loop effects,
read-only events and events without shake settings are skipped. HitStart and
HitEnd resolve to their owning Hit step and count once when both are selected.
Bindings are resolved again from the current stable event IDs before writing,
and edits remain confined to the selected Main/Cutscene/Rush phase. Source assets
are updated by Save All.

**Align selected markers to playhead** places them at one time. The editor rejects
an alignment that would give a Hit a zero or negative duration.

Group dragging snapshots stable event IDs and initial times. Frame snap applies
to the dragged anchor; one shared delta is clamped at the clip/phase boundaries,
preserving all internal spacing, including off-frame offsets. VFX slot data is
reordered with its event. `SkillHitboxAuthoringSession.MoveMarkers` moves selected
Hit endpoints atomically before reconciling steps, preserving per-Hit settings
when an entire Hit crosses another. A drag is one Undo operation and remains a
draft until Save All.

The **Select** toolbar toggle enables box selection in Animation / VFX and Rush
All. It defaults off, preserving drag-to-scrub, and is a window preference rather
than authored data. With Select on, drag empty event-lane space to display a
translucent blue rectangle and select intersecting editable markers. Ctrl/Command
or Shift adds to the existing selection; a plain box replaces it. A plain empty
click clears selection without seeking. Dragging a marker still moves the
selected group. The ruler and animation strip always scrub in either mode.
Box selection is confined to the clip/phase where the gesture begins; read-only
markers, Parry and range controls keep their existing behavior. Escape,
focus loss, Stop, closing the window or switching source releases the box's mouse
capture. Selection itself never retimes events, moves the playhead, or dirties
the authored data.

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
changes ruler labels, the mouse wheel zooms around the cursor without Ctrl, and
`Fit` restores the complete range. Wheel up zooms in and wheel down zooms out
over the Timeline ruler/event area in Animation / VFX, Hitbox and Rush All.
Details and browser panels retain ordinary scrolling; row labels remain available
for vertical timeline scrolling. Zoom limits match the sliders (64x for Main/Hitbox,
32x for Rush All). Zoom does not seek, edit events, or change the selection.
Hold the middle mouse button over the Timeline and drag to pan its viewport.
The content follows the hand horizontally, clamped to the clip range; at Fit
there is no horizontal range to pan. Animation / VFX and Hitbox also scroll
overflowing rows vertically. Panning does not seek the playhead, move events,
change zoom or pause playback. Middle-button release (including outside the
Timeline), Escape, focus loss, Stop or closing the window releases capture.
Horizontal scrolling and zoom share coordinate conversion for
markers, ruler, playhead, context insertion and Hitbox. Main and Cutscene use
their own rates. Invalid duration/rate disables frame controls with a reason.

The Source Asset picker maps items using their final IDs after `AddChild` (Unity
assigns hierarchy-derived IDs). Reopening the picker restores the last search
text and filters the list immediately, including after restarting Unity. Selecting
an asset or dismissing the popup remembers the query for this user and project.
Clearing the search restores the unfiltered list on the next open. VFX dirty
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

Each VFX effect has its own collapsible header, with Pivot and Remove remaining
accessible while collapsed. Expanded effects show Prefab and Action directly;
other settings start in closed foldouts: **Attachment / Anchor** (anchor paths,
preview resolution and After Spawn), **Camera Shake**, **Playback / Lifetime**
(animation clip, loop key and lifetime/stop options), and **Transform** (local
position, rotation and scale). The Camera Shake header shows On/Off even when
closed. Header and category expansion are shared across VFX events in window
state, so switching events retains the open sections. Folding changes only presentation:
it does not enable/disable effects or shake, hide Timeline shake markers, edit
asset data, or add pending Save changes.

Hit details use the same foldout approach. The Hitbox workspace separates
**Timing**, **Assigned Groups**, **Damage / Hit Policy**, **Knockback**,
**On Damage / Impact VFX**, and **Camera Shake**. Timing starts open; the other
categories start closed. Hit Policy and Clear Hit Cache are under Damage / Hit
Policy rather than Advanced. Duplicate/Delete Hit stay available below the
categories. Knockback and Camera Shake show On/Off in their headers. The
Animation / VFX HitStart panel groups its existing Impact VFX and Camera Shake
controls into the same foldouts. Expansion is shared across Hits in window
preferences and between both workspaces, independently of the VFX lane.
Collapsing a category preserves its settings and leaves enabled shake markers
visible; it never enables/disables knockback, effects, damage, or shake.

An attack with no Hitbox payload shows **+ Create First Hitbox**. This button and
the toolbar's **+ Hit** create a draft payload, a Hit at the playhead, `Group01`
and one Capsule, selected for editing. The initial shape uses CasterRoot with no
bone path and a local offset of (0, 1, 1); adjust its attachment and dimensions for
the attack. The initial window spans 0.1 normalized time, clipped to the animation
end. Existing Hits may overlap the new Hit. Unpaired markers require repair
before creation. Existing unassigned HitStart/HitEnd pairs
are retained with their callbacks and receive steps in the new payload.

If a Hitbox payload already exists, **+ Hit** reuses the payload and adds a new
group/shape for the new Hit, including when unused groups already exist. For
other payload types, creation appends to an existing
Composite or wraps the previous root, preserving its execution settings and child
bindings. On a projectile skill such as XGRH01_Action06, **Create First Hitbox**
keeps the projectile, its launch position, Cast Point and Projectile Parry window.
Place HitStart after Cast Point on this skill so the sequence is armed when the
marker fires. Use **+ Hit** for subsequent strikes in the same sequence.

First creation is one Undo operation. The payload and any new Composite remain
transient until **Save All**, which embeds them in the owning execution Skill
(including the selected melee combo step). **Revert All** discards the addition;
**Revert Hitbox Changes** also removes it while preserving other timeline drafts.
Save validates the complete pending graph before creating any sub-assets. Failed
validation retains the draft and leaves the saved skill unchanged.

Hit and VFX Camera Shake Strength fields commit on Enter or when focus leaves
the field. Typing the initial `0` in `0.6` retains the previous strength and
enabled checkbox until confirmation. Confirming exactly zero disables shake
and hides its marker; Undo/Redo retains the normal serialized-property behavior.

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

Timeline dirty/conflict checks and Hitbox clip checks share
`AnimationTimelineSnapshotComparer`. It treats only trailing null Animancer
callbacks and Unity's empty null-reference record as equivalent serialization,
including Main, Rush Start/Loop and Cutscene clips. This compaction does not create
Unsaved changes, block Save All, or trigger an otherwise unnecessary write.
Real callback data/indices, event times/names, clip settings, payload bindings and
other asset fields still detect external edits. Comparisons cache unchanged input
pairs and never rewrite the retained draft or its baseline during validation.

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
