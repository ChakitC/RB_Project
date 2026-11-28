# Melee Combo

## Roma player graph (2026-11-16)

`Assets/Data/Combat/ComboSkills/Roma_PlayerCombo_Graph.asset` is assigned to
`ChaDef.Roma.playerComboSkill`. It shares the four execution Skills from
`Roma_AutoAttack_Test02_Combo`: Start -> Action1 -> Action2 -> Action3 -> Action4.
Every connection uses `<Mouse>/leftButton`; Action4 ends without a repeat edge.
Actions 1 and 2 retain their existing input windows. Action3 uses 65–95% in the
graph because its linear entry had no input window. Each transition needs a fresh
press inside the source action's window and waits for completion.

The linear container, animation profile and shared execution assets remain
unchanged for AI/legacy use. This graph contains melee only; Roma's Ultimate and
the shared heavy attack are not added as new branches.

## Player Combo Graph (2026-11-14)

`SkillDefinition` Combo containers support `ComboFlowMode.Linear` (serialized
default) and `Graph`. `CharacterStats.playerComboSkill` optionally assigns a
Graph to the controlled player. Empty assignments keep the existing input and
linear combo behavior. AI still resolves the animation profile's linear combo;
do not replace that profile reference with a Graph asset.

Each `SkillComboStep` is one action with a stable ID, a Melee/Skill execution
kind, its referenced single Skill, graph position, and normalized input window.
`ComboGraphEdge` connects `$start` or an action ID to another action ID and holds
physical Input System button paths (alternative bindings are OR, not chords).
The same Skill can be used in several nodes with different timing/branches.
Graph skills retain native payloads, animation, hitboxes, VFX and targeting.

`PlayerComboGraphInputRouter` resolves each fresh physical press once across
native and graph callbacks, limited to the paired PlayerInput devices. Graph
buttons override their native commands while the node is active. The acceptance
window is `[open, close)`: early/late input is consumed without buffering or
erasing a previous choice. The latest valid press replaces the single pending
target; completion alone advances it. Holding, loops, or self-links never advance
automatically. Interruption, input loss, character/life change or disable clears
the pending choice. The next press starts at `$start`.

Before entry, aimed/sliding gunfire has native priority. Aerial Start/Loop uses
the node's explicit release binding; that press cannot also select a branch.
Aerial Loop retains native aim/shoot. Its graph acceptance window is evaluated
only in Cast/Hit. A failed aerial aim/release follows the skill's normal ground,
obstruction and expiry rules. A graph does not bypass action admission or targeting.

`MeleeComboSession` owns sequencing. `MeleeController` owns the request lifecycle
for both kinds and uses `IsMeleeActionActive` to distinguish melee movement/state
from a skill node. `CharacterSkillManager.TryStartGraphStep` executes through the
existing cast orchestrator, with an independent runtime Skill instance, no
energy/charge reservation and no cooldown stamp. Ordinary slot costs are unchanged.
`ComboGraphUpgradeResolver` reads saved upgrades using the node's slot/option IDs,
even if another option is equipped. It never borrows a Helper/selected-slot snapshot.
Missing or ambiguous upgraded sources reject execution rather than dropping upgrades.

Open **Tools > RB > Skills > Combo Setting Graph**, or double-click a Graph
asset. The **Combo Designer** uses a custom UI Toolkit canvas (no GraphView or
additional graph package). Select a character, add actions from its library or
drag Skill assets. **Add Next** chooses a new/existing action and its button in
one operation; dragging the output handle onto a card opens the same chooser.
Cancel creates nothing. Choosing an existing route adds an alternative button
without replacing its ID. Connection labels and Details show readable button names;
the picker offers keyboard/mouse/gamepad controls and **Listen** for a fresh press.
Escape, focus loss and window disposal stop listening. Axes are not accepted.

Connections support manual reroute points. Double-click a visible wire segment
to insert a point in that segment's order, then drag the point to shape the wire.
Click a point and press Delete/Backspace to remove only that point; Escape cancels
an active drag. Adding/removing a point and each completed drag are Undo/Redo edits.
Select a connection and use **Reset Route** in Details to remove all its points.
Button labels sit above wires so they do not block double-clicking straight paths.
`ComboGraphEdge.reroutePoints` stores ordered graph-space positions in the same
draft and SO; old assets default to an empty route. Points stay where placed when
nodes move or Auto Arrange runs. Frame All includes the points. These positions
only affect authoring visuals; edge IDs, inputs, destinations and execution remain
unchanged. Play Mode permits selection but disables point editing. Open drafts
from before this field was added can still Save without losing the external-change guard.

Input/Cast windows are displayed as 0–100% while retaining normalized SO values.
New nodes default to 65–95%; connection and aerial release buttons must be chosen.
Advanced contains melee cancel/I-frame/Parry/approach fields. Unique upgrade
sources auto-fill; ambiguous sources remain explicit. **Graph > From Linear**
creates a new container with shared Skills; **Graph > Assign to Character** saves
and assigns only the selected character.

Wheel zooms around the cursor; middle drag or Space+drag pans. Shift/box selection,
group dragging, Delete, Undo/Redo, Frame All and F (Frame Selection) are supported.
Middle drag also pans when starting over a connection label or Add Next button.
Opening/reloading waits for a valid canvas size before framing; an unfinished
layout must never write NaN into the view transform and hide connections or break dragging.
**Auto Arrange** uses a deterministic left-to-right traversal; cycles do not recurse
indefinitely, and disconnected nodes are placed separately. It changes only
positions, is one Undo operation, and never runs automatically on an existing graph.

Changes live in an Undo/Redo draft until Save. Revert reloads the source.
Save validates IDs, endpoints, input controls, duplicate outgoing buttons,
execution animation/payload and upgrades; external source changes block stale
draft overwrite. Authoring is disabled in Play Mode. The Timeline button opens
the existing editor on the execution Skill for animation/hitbox/VFX edits, using
a temporary **Timeline Preview** stage and an unpacked character copy;
these shared Skill changes affect every node referencing that asset. Graph
windows and edges stay in the Graph editor. **Open Timeline** can use an unsaved,
incomplete graph draft as long as the selected execution Skill and character prefab
exist; opening it does not save the graph. The existing Timeline draft guard still
controls switching Skills. Graph source/draft IDs and existing authoring data are
retained separately from the character preview. **Save All** writes Skill/payload
data only, never applies the preview character back to its prefab or saves the
main scene. **Close Preview** offers Save/Discard/Cancel. Leaving the stage with
pending edits retains the workspace; **Reopen Preview** resumes it. Graph data is
retained across domain reload. During Play Mode, navigation/selection remain available
but authoring, binding capture and Save are disabled.

The initial Aires assignment is
`Assets/Data/Combat/ComboSkills/Aires_PlayerCombo_Graph.asset`:

| From | Button | To |
| --- | --- | --- |
| Start | Left mouse | Melee 1 |
| Start | Keyboard 1 | Aires Skill 2 |
| Melee 1 | Left mouse | Melee 2 |
| Melee 2 | Left mouse / Keyboard 1 | Melee 3 / Aires Skill 2 |
| Melee 3 | Left mouse | Melee 1 |
| Aires Skill 2 Cast | Left mouse | Melee 1 |

Skill 2 releases with Keyboard 1. Melee 1/2 copy their existing windows; Melee 3
and Skill 2 use 0.65–0.95. Aires Skill 2 currently has no upgrade tree. Other
characters remain on the old system until assigned a valid Graph. No runtime
graph code branches on a character name; the example authoring utility alone
knows Aires asset paths. This version supports player button-driven combos,
not AI graph decisions, hold/chord gestures, arbitrary condition nodes or networking.

## Aires replacement animation sources (2026-11-12)

The three execution assets now reference the new FBXs directly under
`Assets/Animation/Ch_Aires/Meleecombo/`, not the archived `Old/` models.
Actions 1/2 retain the current authored cuts 0–44 and 46–134 (60 fps),
and Action 3 retains 0–130. Generic avatar creation, root-motion bone `root`,
0.1 compression tolerances and the original per-clip root/loop settings are
carried forward. Hitbox data, all five current hit windows (2/2/1), chain,
cancel and approach settings are unchanged. The table below records initial
authoring, not these subsequently tuned cuts/windows.

Aerial clips are now in `Aires_Skill_Jump.fbx`; see `SKILL_SYSTEM.md`.
Archived FBXs remain available for comparison, with no serialized gameplay
references to their GUIDs remaining.

## Aires umbrella binding on import (2026-11-11)

The melee FBX's model starts with `Umballa.001` / `Off` at 100 (closed), while
the production character starts at 0 (open). Unity can omit that property from
a trimmed Action before the take's first blend-shape key, so the FBX preview
looks closed even though the same clip leaves the gameplay model open.

`AiresUmbrellaAnimationPostprocessor` carries the source renderer's `Off` weight
into a constant `SkinnedMeshRenderer.blendShape.Off` curve only when that binding
is missing. It applies to models under `Assets/Animation/Ch_Aires/Meleecombo/`.
Existing opening/closing curves, clip ranges and asset references are retained.
Re-exporting/reimporting these FBXs repeats the repair; no copied `.anim` files
or runtime scripts are needed. Idle's existing zero curve reopens the umbrella.

## Aires three-action Light combo (2026-11-11)

`Aires_AnimProfile.lightMeleeSkill` references
`Assets/Data/Combat/ComboSkills/Aires_Melee_Combo.asset`. Its execution assets and
embedded hitbox payloads are under `Assets/Data/Combat/MeleeSkills/AiresMelee/`.
Heavy and fallback slots retain their previous settings.

| Action | Imported clip | Source frames (60 fps) | Duration | Initial HitStart / HitEnd frames within Action |
| --- | --- | --- | --- | --- |
| 1 | Aires_MeleeCombo_Test_Root Action_1 | 0–53 | 0.883 s | 15–24, 38–47 |
| 2 | Aires_MeleeCombo_Test_Root Action_2 | 54–134 | 1.333 s | 23–57 |
| 3 | Aires_MeleeCombo_Action_3_Root | 0–130 | 2.167 s | 55–96 |

These reference the original FBX subclips without changing importer settings or
the Skill Start/Loop/Cast subclips in the same FBX. Playback uses native speed and
a 0.04-second fade. Each press buffers at most one next Action; the current Action
finishes before advancing. Actions 1/2 use a normalized chain window of 0.35–0.98;
Action 3 has no repeat window. Dash cancellation opens after the last HitEnd.
No I-frame or melee Parry windows are authored. Character collision remains on,
Action 3 preserves vertical root motion, and all Actions use a 0.8 m approach stop
distance with no extra slide assistance.

Initial combat tuning is one caster-root Box, center (0,1,1), size (1.6,1.8,1.8),
one damage application per hit window, and a damage coefficient of 1. Each Action
owns its payload; no other character's hitbox data is shared. These timings and
volumes are starting values, not final balance. No extra VFX or audio is authored.

Open `Assets/Tests/AiresMelee/Aires_Melee_Timeline.prefab`, select its Aires child,
and use Animation / VFX Timeline. Choose Step 1–3 in Entry to adjust hitboxes,
markers, chain/dash windows or effects, then Save All. The preview keeps the
production Aires model as a nested prefab.

## Facing the attack source on knockback (2026-11-01)

Accepted knockback faces the actor root toward the attack's source position at
impact. `KnockbackData.AttackOrigin` is separate from `HitPoint`: animated contact
points on the victim's side or back must not determine facing. `KnockbackFactory`
and `KnockbackData.FromOrigin` retain their supplied origin. The constructor's
optional `attackOrigin` argument allows direct callers to provide it without
changing existing call sites. Missing, non-finite or horizontally coincident
origins fall back to the opposite of the planar push direction; world zero is a
valid origin. Facing does not change the authored displacement, duration or VFX
contact point, and does not continuously track the attacker after impact.

An interrupting hit still cancels the active melee Action and clears buffered
combo input before knockback starts. Regression coverage includes the actual
Rector Heavy execution hitting Roma during Light Action 1, with straight and
offset positioning, plus root/nested motor and legacy payload cases.

## Planar character blocking during melee (2026-11-01)

Player.prefab enables `CharacterMovementMotor.planarCharacterCollision`. Roma's
three Light Actions and GRS02's Skill 2 now have **Ignore Character Collision
During Root Motion** disabled. Character bodies block or slide against one another
on XZ; character contact cannot contribute a vertical step/depenetration impulse.
World collision and authored vertical motion still use the existing controller or
body sweep. Bodies whose vertical intervals do not overlap can pass above/below
one another. Capsule bodies use circular footprints; box bodies use conservative
XZ bounds.

GRS02_Skill1_Test.prefab also enables this mode and has an upright `LocomotionBody`
under the actor root, outside VisualModel. CharacterVisualController binds that
body through the existing CharacterColliderRefs and disables only the old model
body; animated hit zones remain enabled and retain their references. Skill 2's
root-motion driver can push Player bodies. It advances into a recipient only by
the distance the recipient's movement motor actually accepts, so a wall behind
Roma also blocks GRS02. Other character layers remain blocking without being pushed.

The mode is opt-in on the movement motor; other prefabs retain their existing
movement behaviour. Explicit Ignore Character Collision settings still work for
actions that intentionally pass through actors. This supersedes using collision
ignore as the fix for Roma's airborne Action 3. Neither mode changes I-frame or
damage/hitbox timing.

### Explicit collision-ignore actions

Each basic melee Action applies its execution Skill's
`IgnoreCharacterCollisionDuringRootMotion` setting through the shared root-motion
policy. While enabled, the player's CharacterController excludes character layers;
manual character separation respects that controller mask as well. Environment
collision remains active, so floors and walls still block movement. The previous
mask is restored on completion or interruption, and the next Action applies its
own setting. This is independent of I-frame damage protection.

The previous mask is preserved independently of the planar movement mode. The
authoring checkbox is no longer needed to prevent character-induced lift on the
Player/GRS02 prefabs above.

## Multiple Dash / I-frame windows (2026-10-30)

Each Action supports multiple independent Dash and I-frame ranges. Select a range
and use **+ Add Window** / **Delete Window**, or right-click its Timeline row for
**Add Window Here** / **Delete Window**. All Dash ranges share one **Dash Window**
row; all I-frame ranges share one **I-frame Window** row. Click an interval or use
the details panel's **Window** selector to choose its numbered Open/Close handles
and seconds/frame fields. Overlapping intervals can be selected through the overlap
menu or the selector; right-click offers per-window commands. Changes use the existing draft,
Undo/Redo, Revert and Save All flow. Numbering follows authoring order, not time.

Runtime enables the respective behavior if the current Action time is inside any
valid range (Open inclusive, Close exclusive). Overlapping/touching ranges form a
continuous window; gaps remain closed. Deleting one range does not alter others.
Deleting the final range leaves a disabled 0/0 placeholder so a new range can
always be authored. Old `dashWindowN` / `iFrameWindowN` remain window 1; additional
ranges live in `additionalDashWindowsN` / `additionalIFrameWindowsN`. Existing
settings, APIs and prefab fields are retained, ID repair preserves all ranges,
and older open draft snapshots gain empty lists without losing pending edits.

## I-frame window (2026-10-30)

Each combo Action exposes **I-frame Window** alongside Dash Window in the Timeline.
Set Open/Close in seconds or frames, or drag their handles, then Save All. Its
`SkillComboStep.iFrameWindowN` is independent of the dash/chain ranges; 0/0 (the
default for existing assets) or equal endpoints disables it. ID repair preserves
all ranges and open draft snapshots gain disabled defaults without losing edits.

`HealthSystem.IsInvincible` includes `ctx.MeleeController.IsIFrameWindowOpen` in
the existing damage-prevention path, in addition to its explicit flag and tokens.
The read-only query checks the active request's normalized playback time at the
point of damage: Open inclusive, Close exclusive. It introduces no timer/token
that can lag a frame or remain after interruption. Disabled controllers, completed
actions, dash cancellation and combo changes no longer satisfy that request's
window; protection from Dash/Parry/other tokens remains independent. This window
does not change collision layers or itself trigger the Dash Perfect Dodge system.
It applies to runtime damage only; Timeline preview is for authoring the timing.

## Dash cancellation window (2026-10-30)

Each combo step has a normalized `dashWindowN` range, exposed as **Dash Window**
beside Chain Window in the Animation / VFX Timeline. Drag Open/Close or edit their
seconds/frames, then Save All. The ranges are independent and saved on the combo
root. Equal endpoints disable dash cancellation; old/unconfigured steps default
to 0/0. Step-ID repair preserves both ranges. Existing open draft snapshots are
upgraded with disabled dash ranges without discarding other pending work.

`MeleeController.IsDashWindowOpen` reads the current playback request's normalized
time (inclusive Open, exclusive Close), so animation speed and pause do not require
an independent timer. StateHub exposes it to action admission. Dash still requires
normal life/control/menu, chain limit, stamina and movement-clearance checks.
Only an accepted Dash cancels Melee through StateHub's cancellation flags; rejection
leaves the attack and its queued input intact. Cancellation shuts down the attack's
hitboxes/playback and clears its one queued combo step and retained target. The next
attack starts a fresh combo. Presses outside the window are not buffered for Dash.

Roma's three trial Actions initially allow Dash after their last saved HitEnd through
clip end. The window can be moved earlier to permit cancellation during active hits;
accepted cancellation closes those hitboxes immediately. Other combo assets retain
their previous disabled setting until a window is authored.

## Initial overlaps and impact placement (2026-10-30)

Hit Start enables its groups, updates the payload anchor and synchronizes Physics
transforms before the existing overlap query. A target already inside the hitbox
can receive damage immediately, without waiting for TriggerEnter or a physics tick.
The same hit caches, damage acceptance and defensive-parry interception remain in use.

Overlap queries now carry the detecting collider into contact processing. Impact
position comes from that shape's center projected onto the target collider, so
height follows the authored attack volume rather than the actor's feet. If the
center is inside the target, a ray starts outside its bounds on the attacker's
side and intersects that target alone. Convex targets have an outside ClosestPoint
fallback; concave meshes use an additional ray, retaining the query origin only
if neither ray finds a surface. This is collider-surface placement, not skinned-mesh
surface detection. Trigger callbacks without a source shape use the nearest active
shape of the step. Impact VFX still require successful damage and obey Spawn Policy.

## Player controls

Left-click without Aim starts a Light basic attack, except during Slide where it
fires the equipped gun. Each subsequent melee click queues
at most one following action; advancement waits until the current action completes.
The authored chain window retains its acceptance/expiry rules and no longer cuts
the current animation short. Holding the
button does not generate additional presses. E retains the Heavy basic attack;
Light and Heavy do not switch during an active combo.

The first input uses the shared `PlayerTargetingController` soft target to
face the nearest eligible living hostile when not aiming, within the shared
target selector's search range (30 m by default) and with line of sight from the player.
The former 4 m `meleeSearchDistance` no longer rejects an already selected target
for facing; that serialized field remains only as a legacy fallback when no shared
selector exists. Facing uses this full range. Each Action has a separate short-range
movement allowance described below.
Un-aimed selection covers all directions, including off-screen enemies; accepted
right-mouse Aim switches selection to the screen reticle and camera line of sight. Without an
eligible target, the player initially faces the camera's planar direction.
`PlayerMovementCC.PrepareMeleeFacing` captures that target for the whole Light or
Heavy combo. While melee is active, ordinary movement/camera facing is suppressed;
the actor follows only that target's planar position outside the close-range hold described below, even when camera orbit moves
the reticle away. `PlayerTargetingController` retains its committed target for the
whole combo, so shared target queries and the arrow agree with melee facing.
It skips both nearest/reticle rescoring while the combo is active, including between Actions.
The arrow hides when that same target is off-screen, rather than marking another
enemy. Buffered clicks do not reacquire a target or camera heading.
With no initial target, or after the target dies, disables, or becomes untargetable,
the actor keeps its attack heading; a recycled target cannot be reacquired in the
same combo. Camera orbit remains available. Normal facing resumes on completion
or interruption, and a fresh combo selects a new target. Existing rotation/control
blocks still apply. Damage and contact still use the Action's authored hitboxes.

### Player approach on each Action

In the **Animation / VFX** Timeline, choose the Action in **Entry** and click
the **Melee Approach** row. Enter **Max Slide Distance (m)**, **Stop Distance
(m)**, **Start Frame** and **End Frame** in the details panel, or drag the two
range handles. Frame 0 is the start of the selected Action's clip. **Save All**
writes that step's settings to the combo root. **Revert All** discards the draft.

The same values are available under **Combo Steps** in the Inspector. Each step has an
**Approach Window N** (open/close in normalized clip time), **Approach Max
Distance** (extra metres available), and **Approach Stop Distance** (metres
from the player root to the near edge of the target's movement body). Zero
allowance or an empty window disables assistance on that step. If the target
lacks a movement body its context position supplies the distance.

**Stop Distance also limits inward Root Motion for the entire Action**, including
outside the slide frame window and with zero Max Slide Distance. The driver reads
the currently playing step, so all Actions use their own value. Planar movement
toward the original combo target is shortened along its original path, never
deflected around the target. Sideways/retreating movement that does not approach
the target and vertical motion retain their existing collision/vertical policies.
The planar stop also applies during airborne Actions. Starting inside the distance
does not snap the player backward. Missing/dead targets and canceled melee release
the constraint. The skill's Ignore Character Collision setting still applies to
other actors; it cannot bypass the selected target's Stop Distance.

Facing holds the current heading when the target's near edge is within Stop
Distance (or the player's body radius, whichever is larger), plus 0.05 m.
Tracking resumes beyond that distance plus 0.2 m. This hysteresis survives Action
changes and prevents a nearby target crossing the player's pivot from causing a
180-degree reversal. New combos and disabled movement reset the hold.

Roma Test02 exposes these settings independently for all four Actions; use the
Timeline's current values for tuning. A buffered press starts no movement.
When the next Action actually starts, it measures a fresh gap to the original
combo target and credits the clip's forward root travel up to the window end.
Only a positive shortfall within the allowance is added, eased over the window.
This also works on animation-only Actions without a HitStart marker.

The extra motion stays on XZ, follows the request's playback time and goes
through the player's movement motor. Each Action captures its own destination.
A retreating target can evade the swing, and an approaching target shortens
the extra travel. Target loss, interruption and disabling movement end the
assist. A missed or blocked step does not carry unused distance into the next.

`PlayerInputHandler.OnFire` retains the existing Shoot UnityEvent binding. Hold
right mouse before left-click to shoot the equipped gun, or left-click while sliding.
Un-aimed held fire stops when Slide ends; holding Aim permits it to continue.
Releasing either mouse
button stops held fire; releasing Aim while left mouse remains held does not
start melee. Disabling the handler clears Aim and fire intent. Normal action
admission still blocks new presses during menus, stun, and incompatible actions.
Pressing and holding Aim during melee now retains a pending Aim request. It starts
automatically once the entire combo, including its queued action, finishes and Aim
admission allows it. Releasing Aim, disabling input, opening a menu/pause, or losing
control cancels that pending request. If left mouse is also still held when Aim is
accepted, firing starts automatically through normal weapon admission. This also
works when left mouse was held from the melee press before Aim. Aim alone never
fires, and releasing left mouse before completion leaves only the pending Aim.
Left-clicks during blocked Aim do not extend the Light combo or fire early.
Basic attack assets come from the active character profile's `lightMeleeSkill`
(or `meleeSkill` fallback); characters without either cannot perform Light attacks.

## Roma Test02 four-action Light combo (2026-11-04)

Roma's Light slot now points to
`Assets/Data/Combat/ComboSkills/Roma_AutoAttack_Test02_Combo.asset`.
Its four execution assets are under
`Assets/Data/Combat/MeleeSkills/RomaAutoAttackTest02/`. They reference the
`Roma_AutoAttack_Test02.fbx` subclips in imported frame order.

| Action | Original frames (30 fps) | Unity FBX import frames (60 fps) | Migrated authoring data |
| --- | --- | --- | --- |
| 1 | 0–14 | 0–28 | First 4 VFX markers of the former first action |
| 2 | 14–48 | 28–96 | Remaining 9 VFX markers of the former first action |
| 3 | 50–100 | 100–200 | Former second action, including its 5 hit windows and 12 VFX markers |
| 4 | 100–130 | 200–260 | Former third action and its 7 VFX markers |

The execution skill descriptions refer to the original 30 fps frames. The
Timeline stores marker times and combat windows in normalized clip time.
Doubling the FBX import frame numbers preserves each clip's start and duration
in seconds. The gap from frame 96 to 100 at 60 fps corresponds to the original
gap from frame 48 to 50.

Open `Assets/Tests/RomaAutoAttack/Roma_AutoAttack_Test02_Timeline.prefab`,
select its Roma child, and use the project's Animation Event VFX Timeline.
Select Step 1–4 in **Entry** to edit the matching action.

Steps 1, 2 and 4 each own an embedded `AnimationOnlySkillPayloadDef` so they can
play before a hitbox is authored. Step 3 owns the original hitbox payload. Use
**Add Hitbox** in the project Timeline when authoring a step's first hit.
The previous Test combo and preview prefab remain available; the older setup
below describes that retained version.

## Roma three-action trial

Roma's Light slot now uses `Assets/Data/Combat/ComboSkills/Roma_AutoAttack_Test_Combo.asset`.
Its three execution Skills and their separate embedded hitbox payloads live in
`Assets/Data/Combat/MeleeSkills/RomaAutoAttack/`. Milano keeps the original two-step
combo, and Roma's Heavy/fallback slots are unchanged.

The source clips are Generic subassets in
`Assets/Animation/Ch_Roma_Anim/Test Auto Attack/Roma_AutoAttack_Test.fbx`.
Runtime and Timeline now reference these FBX subassets directly. The current
importer ranges were retained when switching back from the corrected `.anim` clips:

| Step | Source frames (30 fps) | Duration |
| --- | --- | --- |
| Action 1 | 0–16 | 0.533 s |
| Action 2 | 17–56 | 1.300 s |
| Action 3 | 57–130 | 2.433 s |

Clicks while one action is playing reserve only its next step. Repeated clicks
do not accumulate additional steps: a burst during Action 1 plays Actions 1 and 2,
then stops unless another click arrives during Action 2. Each Action reaches its
playback completion before the buffered step begins. An extra press
during Action 3 cannot repeat that final action. A fresh click after completion
starts Action 1. Clips run at native speed with a 0.04 s transition. Existing
root-motion handling is active, so the attacks move the actor; assist only turns
the actor and does not magnetically move it to the target.

Hit timing is a trial starting point. Each action retains the previous Light
damage coefficient and one-hit-per-step front Box (center 0/1/1, size 1.2/1.6/1.5).
Use the skill timeline to tune these windows and shape against the kick/spin.
Switching back to the FBX changes only the three clip references; existing
normalized hit/VFX timing and combo windows are retained.

### Edit Roma in the project Timeline

Open `Assets/Tests/RomaAutoAttack/Roma_AutoAttack_Timeline.prefab` in Prefab Mode
and select its `Roma` child. It already has `SetAnimationVfxData` bound to the
runtime `Roma_AutoAttack_Test_Combo` and an explicit character root. The outer
preview wrapper is EditorOnly; the production Roma model prefab is unchanged.

Open **Tools > RB > Animation VFX > Animation Event VFX Timeline**. In
**Animation / VFX**, select Step 1, 2 or 3 in **Entry** to scrub/play its clip,
edit HitStart/HitEnd and Chain Window, or add VFX. The **Hitbox** tab exposes
the same three attacks under **Light**, with their existing group and shape.
This combo uses the existing per-entry editor; the Rush-only All view does not
combine its three clips into one strip.

Use **Save All** to commit timing, VFX and hitbox drafts. Chain Window saves to
the combo root, while each action's events/effects/geometry save to its execution
Skill and payload. These are the same assets the runtime reads; no export or
duplicate timing data is involved. Switching an entry with pending changes uses
the Timeline's existing Save All / Discard / Cancel prompt.

## Shared action admission (2026-10-06)

CharacterActionPolicy reads meleeCanInterruptReload from the existing animation profile.
Accepted melee steps use SkillCastRequest.OnAccepted to cancel Reload/Sprint/Slide/fire
before playback notifications. A rejected step does not cancel those activities.
Skill-only control locks still do not block basic melee. New combo presses are denied
while a menu is open, but an accepted step may finish; stun cancels ordinary melee.

## Step Data

`SkillDefinition` owns optional Combo data (`comboEnabled`, `comboSteps`).
Each `SkillComboStep` owns an `executionSkill` reference, its chain window,
buffer-expiry rule, and stable editor entry GUID. The referenced
`SkillDefinition` owns the clip, duration (`baseCastTime`, zero means native
clip duration), impact settings, and timeline VFX. Its embedded
`PrefabHitboxSkillPayloadDef` owns an inline `SkillHitboxLayoutData`, shared by
the same runtime used for ordinary Skills.
The retired `MeleeComboSO` assets, type, and hidden Animation Profile fields have
been removed. Runtime reads `meleeSkill`, `lightMeleeSkill`, and `heavyMeleeSkill`. Existing leaf
Skill assets keep their GUIDs, payloads and shared references. No animation or
damage data is copied into the combo root. Nested combos are invalid. A basic
attack slot also accepts a standalone Skill (one step without repeat).

Use **Combo > Assign Missing Step IDs** on the root Skill after adding or
duplicating steps. Reordering retains existing IDs. The basic-attack sequencer
owns input buffering; this migration does not introduce paid multi-step active
casts. Ordinary active-skill entry points reject a combo root before spending
resources. Assign the root to a Basic Attack slot; standalone active Skills
keep their existing cost and playback policy.

## Timeline And VFX

Melee clips support repeatable `HitStart` and `HitEnd` pairs plus shared `Vfx`
markers. The shared timeline exposes Hitbox events and an editable Chain Window;
range values are clamped and ordered in `0..1` before the owning struct is
assigned back into the list.

`Vfx` occurrences are numbered chronologically from zero. Multiple actions may
target one occurrence, and an empty marker is valid.

## Runtime Lifecycle

`MeleeController` owns `MeleeComboSession` and sends each selected step through
`CharacterSkillManager.TryStartMeleeStep`. Playback uses `Locomotion_Skill` and
request-scoped Skill timeline events. `SkillHitboxSequenceRuntime` is the sole
owner of collider creation, contact sampling, damage, hit caches, and hit/kill
events. Each controller caches one runtime/layout per payload. Repeating a
previously used step reuses its collider objects. Groups bind directly to their
configured anchors so animated bones and nonuniform scale remain part of the
actual transform hierarchy. The runtime explicitly owns cleanup of those groups
even when they are outside its host hierarchy. Missing/destroyed bones cannot
leave an active hit window; the next execution resolves anchors again.

Player input uses `StateHub.RequestMeleePress`: the first press starts the combo,
and subsequent presses feed its input buffer. AI's `RequestOnMelee` remains a
start-only command and does not restart an active combo. Changing Light/Heavy
mid-combo is ignored. The last step repeats only when its chain window permits
it. Old request callbacks cannot advance a new step.

Every advance, completion, interruption, or disable closes the current hitbox
window and VFX session. The shared executor still reports the semantic animation
mode and playback kind as Melee, preserving state/transition rules.

## Basic Attack Rules

`SkillExecutionKind.BasicMelee` is a command context, independent of
`SkillTag.Melee`. An Active skill tagged Melee remains a normal paid skill.
Basic attacks do not reserve, resize, consume, or recharge the shared charge
pool and do not spend energy. They retain Melee admission/reload/fire-intent
rules, live character/weapon damage and critical stats at hit time, the legacy
stagger fallback (half skill-base damage), and `CombatSourceKind.Melee`.
Each HitStart opens a new hit cache and attack/chain identity. Skill voice and
blockable pre-cast remain separate. Defensive Parry now opts in through the
current step's inline Skill Defensive Parry settings, including its optional windup. The same
request-scoped hitbox binding and timed approach accept Basic Melee playback.
An interrupted request clears the combo buffer; continuation keeps the normal
combo rules. Steps with Can Be Blocked disabled do not inherit a previous step's window.

## Migration And Authoring

`Ally_Helper` uses the shared `AllyAI` subtree. Ally behavior graphs no longer carry the retired `MeleeAttack` branch. Enemy melee continues to use `StartMelee`.

Migration and legacy cleanup are complete. Seven root Skills live under
`Assets/Data/Combat/ComboSkills`; their eight execution Skills remain under
`Assets/Data/Combat/MeleeSkills` with the original GUIDs and embedded payloads.
Four Animation Profiles use the new Basic Attack slots. Create and edit a
`SkillDefinition` with Combo enabled for new combos; the one-time migration
menus and old timeline adapter have been removed.

The cleanup backup is outside Assets at
`../.codex-temp/melee-legacy-cleanup-20260920`, including retired assets/scripts,
their meta files, affected profiles, SHA-256 manifests, and the old-to-new map
in `../BuildArtifacts/melee-legacy-cleanup.txt`. It is an archive, not an asset
folder to import into the current project. Cleanup verified each step's execution
reference, ID, chain window and buffer rule before removing the old asset.

Edit the root Skill's Combo list for ordering/buffering, then select a Step in
the Timeline for animation, Hitbox, VFX and Parry. `SkillComboVfxTimelineSource`
routes edits to the selected leaf Skill and Chain Window edits to the root.
Chain edits reject stale source snapshots, use Undo, and save only the root;
VFX and Parry saves target only the selected leaf asset. Child Skills are hidden
from the main picker when reachable through a combo Entry.
Use `SetSkillHitBoxData` for both Basic Melee and Skills. Groups select Payload,
CasterRoot, or AnimatorRoot space plus a relative anchor path. AnimatorRoot uses
the current visual model Animator via `ctx.Visual.ModelAnimator`, falling back
to `ctx.AnimBrain.BoundAnimator` for actors without a visual module. This avoids
serializing the actor wrapper path when a prefab also has a placeholder Animator.
`MeleeController.targetMask` retains the actor-specific basic-attack layer filter;
ordinary Skills use their payload mask. The `Use Caster Melee Hitboxes` switch
and context hitbox reference no longer exist.

The completed character-hitbox migration copied shapes/anchors into execution
Skills and preserved actor masks. Its import-only `MeleeHitboxTrigger` schema
and migration tool are now retired, after checking for remaining serialized
references. The earlier geometry backup remains outside Assets under
`../.codex-temp/unified-hitbox-assets`.

The eight existing skills now have layouts: five preserve Rector/GR04 geometry
(including the Rector heavy fallback), and three generic Roma/Milano steps use
an approved starter Box centered at `(0, 1, 1)`, size `(1.2, 1.6, 1.5)` in
CasterRoot space. These starter dimensions need animation/balance tuning.

All seven existing combos (eight steps) were migrated. The missing clip from the
retired `Assets/Character/GRS_02/Rector_MeleeComboSO.asset` was replaced with Rector's
`Rector_HavyAttack` as an explicitly approved placeholder; its original hit
windows and impact values remain intact. Review that character's animation
timing when its intended clip becomes available.

## Roma Auto Attack clip basis

Roma Action 2's six VFX cues use GenericBone `root/c_traj` with WorldSpace
placement (2026-10-29). Their offsets/rotations were converted at each VFX event's
clip time from the authored preview pose; prefab, timing, scale and lifetime are
unchanged. The FBX's raw trajectory starts roughly 3.94 m forward and sits around
3.5 m during these cues. CasterRoot offsets authored against that preview placed
effects several metres too far ahead when the runtime extracts that trajectory.
Bone-relative placement preserves the effect's distance from the animated model;
WorldSpace still leaves each burst at its spawn pose. The final cue also no longer
uses the weapon muzzle fallback of CastOrigin.

Roma's three test Actions now use the original FBX subassets directly, as requested.
The previous corrected `.anim` files remain under
`Assets/Animation/Ch_Roma_Anim/Test Auto Attack` but are not assigned to these Skills.

The source previously inspected had `root` and `c_traj` bases different from Roma Battle Idle. Blending
their local rotations and trajectory displacement directly rotates the model
underground while the player capsule stays grounded. `RomaAutoAttackClipBuilder`
rebases those two nodes to the Idle basis and compensates their immediate children,
including `root.x` and `Roma.Carrots`, preserving the rendered pose. Imported FBX
quaternion playback is sampled at 240 Hz before conversion because copying its
editable rotation curves alone does not reproduce compressed playback exactly.
Only constant rotation channels are collapsed (1e-7 component tolerance); moving
channels keep the sampled poses. Position curves retain their keys/tangents;
Animator root-motion curves are copied.

To explicitly opt back into corrected derivatives, run **Tools > Animation > Rebuild Roma
Auto Attack Clips** in Edit Mode. This rebuilds the three derived clips in place
(preserving GUIDs) and binds only the three Roma execution Skills. It does not
change source frame ranges or timeline marker data. The converter rejects animated
parent bases or incompatible position-key layouts rather than guessing a conversion.
Run `RomaAutoAttackGroundingTests` in Edit Mode and `PlayerNormalAttackTests` in
Play Mode after regenerating. Grounding tests cover both root-motion settings and
each Action returning to Idle; production input tests stop after one, two or three
clicks and inspect the actual skinned mesh during the return blend.

## Passive next-attack snapshot

Basic-melee HitStart reserves and commits the next-attack passive bonus for the
activated step. That step retains AttackId, ChainId and its damage multiplier
through all contacts, including multiple targets and the cooperative defensive-block
damage snapshot. Duplicate activation while the step is already active does not
reserve again. Interrupting before HitStart spends nothing; a released miss spends
the reservation. Standard skills and Follow-Up executions do not take this path.
