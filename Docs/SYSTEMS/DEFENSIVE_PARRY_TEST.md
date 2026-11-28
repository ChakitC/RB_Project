# Defensive Parry — production and regression scene

## Per-window custom standing position (2026-11-17)

In Animation Event VFX Timeline, select a **Parry Window** marker and enable
**Use Custom Parry Position**. In Cooperative mode, **Pair center (m)** is the
midpoint of Player and participating Ally. In Contact and Timed Approach modes,
**Defender position (m)** is the selected defender's exact standing point: an
Ally substitute uses that point while the Player stays behind the Ally relative
to the incoming attacker. A Player already safely behind keeps its approach
position; otherwise the Player is placed at a grounded point behind the Ally, with
lateral alternatives when needed for a safe landing. The Ally starts guarding
while fading out through the same CharacterVisibilityController as legacy Parry.
Both positions are applied when the Ally is hidden, then it fades in at the
custom point. The guard profile owns the same warp fade-out/in durations (currently
0.04/0.08 seconds). There is no travel slide or second animation startup. This does not
start a Player guard animation or change its facing. Self guard moves the Player
alone to the authored point. Coordinates use the
attacker context root's yaw and meters, ignoring model scale/pitch/roll.
**Facing Y** is relative yaw (180 faces back from local +Z). **Impact timing (s)**
aligns the attack impact after an Ally has warped; it does not delay the warp or
start of guarding. Self guard still slides over this duration. Cooperative shows
**Slide duration (s)** and retains its timed pair movement.
The old duration and stand-off controls do not control custom placement.

**Create / Select Position** selects a temporary Scene handle. Move/rotate it
while scrubbing the animation. Cooperative shows two approximate body circles;
other modes show one defender circle. Runtime pair spacing uses the actual actors' footprints. This handle writes directly
to the selected window's draft, never a scene Transform or a second position
asset. Undo/Redo, Copy, Save All and Revert use that same data. Changing character,
releasing the draft, closing the editor or entering Play Mode removes the handle.
Disabling the checkbox retains the authored values and restores legacy placement.
Existing windows default to disabled and require no prefab migration.

At acceptance, runtime snapshots the world destinations. The attacker stays at
its root position. Substitute Ally and protected Player use reserved, grounded
landings and warp into position; self guard and the Cooperative pair still slide.
Cooperative pair sides preserve their existing ordering when possible. Floor,
NavMesh, footprints and actor separation must be safe at every landing. Sliding
also requires a safe straight path; a warp does not require a walkable route. Invalid
placement rejects the command; a newly blocked path cancels and releases its
locks/reservations. Y is a nearby-ground hint, not permission to float. Collision
remains enabled after placement. Start-to-Loop impact waits for Loop before its
impact clock/sliding; a substitute Ally is already guarding at its custom point.
The accepted attacker stays in place during that wait. Impact progression waits
for warp arrival. Landings are revalidated after fade-out; cancellation before
arrival removes the pending callback, restores visibility and releases reservations.
Missing/disabled visibility falls back to immediate placement.

Grounded approach checks character contact through
`CharacterMovementMotor.CanTranslateWithoutCharacterContact`, using current
locomotion bodies and their layer exclusions, including native-controller Allies.
The subsequent move resolves world geometry without repeating a different native
character sweep. Walls, floors, NavMesh and actual character blockers still apply.
Two moving participants advance in interleaved steps of at most 0.05 m, so a slow
frame cannot move one actor a whole frame ahead of the other's planned position.
An interrupted slide reports its actor and reason (blocked path, external motion,
missing floor, or playback interruption) in the attack's result diagnostic.

Contact with custom placement confirms impact on arrival without requiring a
physical hitbox intersection. Timed Approach uses its authored impact playback;
Cooperative enters the existing struggle and still needs successful input.
The checkbox changes standing/approach behavior, not command range or recoil.
The authored point is relative to the attacker, so it can lie beyond a nearby
Player. Substitute placement corrects the Player's ordering rather than changing
the Ally's authored point. Both destinations must be safe and are revalidated
after reservation before either actor moves;
no safe rear position rejects that Ally candidate. Until impact the Player's
movement and rear destination are reserved; completion/cancellation releases them.
Substitute recoil then carries the Player with the Ally to preserve their ordering.
Each window keeps its own custom position and range in `DefensiveParryWindow`.

All accepted Parry modes protect the Player and participating defender from
damage through their guard/recovery scope, including legacy placement. Each
guard releases only its own HealthSystem invincibility tokens on end/cancel;
this does not grant general status immunity. Cooperative retains its existing
session protection, releasing it before failure damage is applied. In substitute
mode the Ally owns protection for the protected Player as well as itself;
success/recovery or cancellation releases both without removing other owners' tokens.

## TestSkill controls

The panel opens in the upper right. **F1** or **Resume** returns control to the
Player and collapses the panel to the current tab and its live result. Press F1
again to reopen the same tab. Toggling the panel does not restart the trial.

- **Parry** selects the Player, Enemy, skill and starting distance. **C** casts,
  **Space** requests a parry and **R** resets. A successful manual cast returns
  control to the Player automatically. For standard skills such as XGRH01_Action06,
  press **C** again after the animation ends to repeat the cast with the same actors.
  These manual casts skip the skill cooldown. AI Combat uses the authored cooldown.
  **Trial options** contains automatic
  parry, AI pause and facing. **Diagnostics** contains contact, HP and logging.
- **Target Rush** spawns the controller's assigned Rector (`rushEnemyPrefab`) independently of
  the Parry enemy and pauses automatic combat. Select Follow Target or Locked Position. Cast and compare
  the phase and Player damage. Dodge, cancel and wall controls stay in this tab.
- **Skill Zone** opens the zone choices. Use **Start Rector zone test** or
  **Start XGRH_01 zone test** to spawn the enemy and resume character control.
  The compact panel shows the last AI cast. Open it to inspect each skill zone.
- **AI Combat** lets you choose the Player, an AI-equipped enemy and the starting
  distance. **Start Fight** spawns the party and enemy and returns control to the
  Player. The enemy's own Behavior Tree chooses its target and attacks. The panel
  shows its current target and active skill. **F1** opens controls during combat.
  The **Ally AI** checkbox takes effect immediately and carries over to the next
  fight. Companions remain in the arena and can still be targeted. Change fighters
  or distance, then press **Restart Fight** or **R** to apply the new setup.
  For a manual enemy fixture, assign its encounter prefab in **Combat Prefab**.
  The picker includes entries with an enabled Behavior Tree on the combat prefab.

## Choose the Player character (2026-11-11)

In TestSkill, press **F1**, open **Player**, then choose **Aires**, **Feno** or
**Roma**. The searchable picker is available in the Defensive Parry, Target Rush
and Three Beat panels. Selection resets the trial, replacing the party and enemy
through the existing despawn/spawn path. Models, animation, weapon/skill loadout,
camera and HUD bind through the normal production party lifecycle.

In the Unity Editor, TestSkill remembers the last Player and Enemy chosen in the
runtime pickers across Play sessions and Editor restarts. Choices are stored in
local EditorPrefs, scoped to the project and scene, using asset GUIDs. Missing or
removed choices fall back to the authored scene settings. The Skill picker remembers
the last skill chosen for each enemy. Switching back to that enemy or starting Play
again restores its skill. If the skill was removed from the enemy's list or became
a combo container, the picker falls back to a compatible skill.
**Scene default** is remembered too and returns to the spawn point's normal roster
(Roma in the saved TestSkill scene). Playing this menu does not write the saved
party, CharacterStats, loadout assets or scene. Other scenes and standalone builds
keep their authored selection. Switching also cancels an active aerial skill by destroying its old
actor; no gravity suspension or ground marker transfers to the new actor.

`DefensiveParryTestHarness.testPlayers` holds scene-local choices; the optional
`playerDefinition` field authors an initial selection. The existing scene builder
refreshes playable definitions from `Assets/Scripts/CharacterStats/Asosiation`,
preserving valid custom entries. Helpers and definitions missing a gameplay model
or animation profile are excluded. The saved TestSkill scene contains all three
current choices. Selection is disabled during reset/validation or gameplay input.

`PartySpawnPoint.TrySpawnNow(CharacterStats playerDefinition, out string error)`
applies a definition only to the Player role for that spawn, before party binding
and activation. Null preserves the existing scene/saved roster. The original
`TrySpawnNow(out string error)` overload retains its previous behavior; companion
definitions are not changed by the Player choice.


## Perfect Dodge feedback in TestSkill

The current player presentation uses a 1 s world slow (initial scale 0.18,
smoothly returning to normal throughout that second),
brief color-preserving dimming, a thin blue/violet flash with glints and a short 2D
confirmation sound. Main Camera now enables URP post-processing and the scene
includes `World Slow Feedback`; the production CameraHolder already had this
wiring. The default player disables the older fullscreen wind route through
`playsPerfectDodgeFullscreenEffect`, while Heal and Parry wind remain available.
The settings and authored assets are documented under Perfect Dodge presentation
in `Docs/PREFABS_AND_AUTHORING.md`.

GRS02 Skill_2 can trigger Perfect Dodge on backward and sideways dashes whenever
its actual hit contacts the player during the dash's 0.4-second invincibility.
Movement lasts 0.5 seconds; movement alone does not imply invincibility. The
default threat scan is disabled, so a hitbox that never reaches the player does
not award a dodge.

The live scene may have the legacy `PlayerHUD` inactive. Previously the Perfect
Dodge event/reward still occurred, but its screen effect stayed transparent:
`PlayerFullscreenEffectController` tried to start its fade coroutine on the
inactive HUD. Autonomous screen effects now run fade/cleanup on their spawned
camera instance, including when the HUD is hidden during playback. No scene or
prefab toggle is needed.

On 2026-10-28, actual Skill_2 trials through `PlayerMovementCC.SetDashHeld` at
animation frames 24 and 27 confirmed backward/sideways success, prevented first
hits, free ammo, world slow, visible screen wind and no lingering effects. See
`Docs/VALIDATION.md` and `P:/Game_RB_Project/BuildArtifacts/PerfectDodgeScene/`.
The subsequent compact-presentation trial repeated all four cases, confirming
one burst/voice per success, saturation -85 at peak, return to normal by the
0.48 s feedback sample, and pool cleanup. Dodging early at frame 17 produced no
Perfect Dodge when the later hit arrived outside i-frames. The `zzz-final-*`
captures and `zzz-final.txt` record that first presentation pass.

The subsequent user-reference refinement reduces desaturation to -25, raises
dimming/vignette to 32%, removes the overbright white streak, and increases glints
from 10 to 32. The streak/core follow the actor while world-space glints remain
briefly along the dodge path. All four backward/sideways cases and the early-dodge
negative case passed again. Peak samples showed one burst with 34 particles,
one voice, world scale 0.18 and saturation -25; by 0.48 s the particles/audio and
post-processing had finished. `reference-refined.txt` and
`reference-refined-side24-0.png` in the same artifact folder show this revision.

The latest timing revision extends the overall feedback to approximately 1 s.
World speed now recovers continuously from 0.18 to 1 with an eased curve, and the
visual Volume follows that recovery. The streak lasts 0.65 s, the core 0.2 s, and
glints 0.85-1 s with fading alpha. In live trials, speed was approximately 0.31-0.32
at 0.25 s, 0.60 at 0.5 s and 0.88 at 0.75 s, then normal with no particles by
1.06 s. Pool recycling was complete at the 1.4 s sample. Evidence is in
`one-second-final.txt` and `one-second-final-*` captures in the same folder.

## Following the target during a test skill

The TestSkill room panel exposes **Follow Target During Skill** and **Turn Speed
(deg/s)**. Press **F1** to interact with the menu. The saved TestSkill scene enables
following at **720 degrees/second**. These trial settings survive Reset and skill
selection within the session; changing them in Play Mode does not edit AI tasks or
skill assets. A speed of zero pauses turning. Invalid/negative input is ignored.

While **Pause enemy / party AI** is enabled, the trial tracks the cast's primary
target on the horizontal plane until its animation request ends, including strikes
after Cast Point. Turning uses `AITargetFacing`, shared with `AiRotateToTarget` and
`AiFaceTarget`, and the actor's normal/world-slow clock. Root motion can still move
the character. Rotate control blocks (including Rush travel and Parry approach)
temporarily take priority; following resumes when they release control.

Disabling the option or enabling automatic combat gives up the trial's rotation
control. Cast cancellation, animation completion, target despawn/death, actor
lifetime changes, Reset and disabling the harness clear tracking. Rotation-only
NavMesh suspension uses the movement motor's ownership tokens, preserving other
movement/animation owners. Normal AI keeps using its own task speeds.

## Target Rush phase windows

Target Rush supports Contact and Timed Approach windows on Start, Loop and Hit.
Author them in the Animation/VFX Timeline, including All's **+ Parry at Playhead**
button and Parry row. Open/Close/Impact use phase-local time. Loop eligibility
repeats, but successful windows remain consumed for the entire request. Prefix
Contact uses the caster body; Hit keeps its hitbox-step rules. Timed Approach
suspends Rush's motor until Continue Skill returns control, or Interrupt Skill
ends the request. Energy/Charge before Hit's Cast Point follow cancellation rules.
No prefix Payload is released to create Parry offers. Cooperative requires a
released damage snapshot and is not supported on Rush. Existing ordinary skills
retain their Hit-only windows, approach behavior and Cooperative support.

For **accept in Start, Impact in Loop**, select a Start window in Timeline, choose
Timed Approach, enable Use Impact marker, then set **Impact Phase = Loop**.
Open/Close determine when the command is accepted in Start. Impact uses the first
Loop cycle's local time; it can be earlier numerically than Start Close. Start
finishes without travel, then the existing guarded approach plays in Loop. Even
a close target enters Loop for an accepted deferred Parry. Entry All lets you drag
the pink Impact between Start and Loop and edit both phases without switching
entries. Same Phase preserves existing skills. No accepted command means normal
Rush playback, including the close-range skip. This route does not support Contact
or Cooperative. Start directly to Hit is unsupported.

For **accept in Loop, Impact in Hit**, select a Loop window, choose Timed Approach,
enable Use Impact marker and set **Impact Phase = Hit**. Dragging the pink Impact
from Loop into Hit in Entry All performs the same edit. Acceptance starts blending
into Hit immediately; its pose time and existing blend weight are preserved when
Play Hit is already running. Inherit snapshots remaining Rush travel time; Custom
uses the full per-window Approach Duration. That clock brings the attacker to the
guard and advances Hit to Impact together. Root motion is off during approach.
Impact must be after the maximum Play Hit pre-blend time. Continue Skill needs
Hitbox Steps, suppresses those strikes and continues Hit without restarting Rush.
Cast Point releases/settles once when crossed, including during Play Hit pre-blend,
even when the guarded hitbox is suppressed. A previous blend release is not repeated;
cancellation before Cast Point follows the usual refund rule.

Rush Timed Approach duration comes from the current cast's **Travel Duration**:
Start uses the full duration (after waiting for Start when Impact is in Loop),
and a command during Loop uses only the remaining travel time. Impact is the pose
reached at the end of that approach. The popup's Duration setting applies to
non-Rush skills and Rush Hit, not Rush prefixes. Pause/world slow use the actor's
clock, and the existing Continue/Interrupt outcomes remain unchanged. A temporary
runtime copy with a Loop window can test mid-travel Parry without editing the
GRS02 asset's authored windows.

For separate timing per window, choose its Open/Close/Impact in **Entry All**,
then set **Timing Mode = Custom** and **Approach Duration (s)** in the details
panel. Inherit preserves the timing rules above. Custom uses its full duration
after approach begins, even when accepted mid-Loop; deferred Start-to-Loop still
waits for Start first. Impact remains the animation pose, not a second delay.
This applies only to Timed Approach. Each window saves independently through the
shared draft, with Undo/Redo, Save All, Discard and external-change conflict checks.

## GRS02 Skill_2 dual-blade test (2026-10-27)

Damage check (2026-10-28): Skill_2 still connects three hits against the player at
the saved 2.5 m start distance. Roma's Light melee in the reverse direction misses
at 2.5 m, but connects at 1 m (13.86328 damage in the checked run). The GRS02 dummy
has 50000 HP, so a single hit changes its health bar only slightly. Confirm actual
contact and numeric HP before treating a visible active Hitbox as a damage fault.

For model-bone hitboxes, use **Follow = Animator Root**. The current BladeL
path `root/c_traj` is relative to the GRS02 Animator, as are Group01 and Group02's
paths. Caster Root starts at the runtime character context; that prefab wraps the
model, so `Caster Root / root/c_traj` cannot resolve there. A standalone model can
preview that path while the spawned actor cannot. BladeL's anchor was corrected
without changing its geometry, Hit timing or the other groups. Live verification
after the correction released/committed once and landed all three strikes.

`Assets/Tests/TargetRush/GRS02/Skill_2.asset` uses the complete non-looping
`Assets/Animation/Ch_GRS02/GRS02_Skill02.fbx` clip (140 frames at 30 fps,
4.6667 seconds). It is a standard Single skill with animation root motion,
not a Target Rush sequence. The existing importer extracts about 3.21 m of
forward travel; the rising/spinning jump remains in the skeletal pose. The
skill preserves vertical root motion and ignores character-body collision
during root motion using the existing skill policies.

The embedded `GRS02 Skill_2 Hitboxes` payload contains two bone-following boxes:
`AnimatorRoot / root/c_traj/Weapon.L` and `Weapon.R`. Their local centers are
`(-0.0676, 0.3055, 0)` and `(0.0676, 0.3055, 0)`, respectively; both are sized
`(0.6, 1.0, 0.34)` m. These enclose the sampled blade meshes with a small contact
margin. Both blades share each step's hit cache, so touching both blades does
not double damage within that step.

Cast Point is frame 32. Hit windows are frames **38–49** (advancing slash),
**57–73** (rising spin), and **87–95** (descending strike). Each window deals
base damage 20 once per target, before target mitigation; all three can connect.
The initial test tuning has zero Energy cost, one-second cooldown, one charge,
zero additional stagger and no knockback. Parry, VFX and audio are unassigned.
The payload lifetime is six seconds, longer than the complete clip.

The existing GRS02 test stats now have a second `skill_2` slot. In `TestSkill`,
choose **GRS02 — Skill_1 Rush / Skill_2 Dual Blades**, then **GRS02 / Skill_2**.
The saved scene starts with Skill_2 selected at 2.5 m. Press **C** or **Cast Skill**
to cast, **R** to reset, and **F1** to release the mouse for the test panel.
The existing scene model `GRS_02` is bound to Skill_2 for Timeline/Hitbox editing.
Skill_1 remains available in the selector. Production character loadouts are
unchanged; this asset can be assigned explicitly when its tuning is accepted.

Validation: existing `SkillDefinitionTests` passed 40/40. Live TestSkill casts
at 2.5 m and 3.5 m each activated all three windows, dealt three hits
(Player HP 900 -> 843.3962), released/committed once and returned control with
no active hitbox colliders. A 10 m whiff completed with zero damage; cancellation
during windup produced no release, commit or damage and also restored control.
Unity reported no script compilation failure and no new Console errors during
these checks. See `BuildArtifacts/GRS02Skill2/` at the repository
parent for pose sampling and runtime check scripts/results. No runtime or Editor
assembly sources were changed; the default-assembly build check is not applicable.

## GRS02 Skill_1 test (2026-10-25)

For early Loop-to-Hit blending, enable **Target Rush / Hit Pre Blend** and choose
**Hit Preblend Mode**. Hold First Pose retains the old frozen-pose behavior;
Play Hit advances the Hit pose, gameplay and media during travel and continues from
that time on arrival. Hitboxes placed in the blend run automatically, provided
HitStart is at or after Cast Point; arrival is no longer a gameplay marker limit. The Hit
clip's ordinary Fade Duration is used only when no pre-blend occurred (for example
a close-range skip). A successful
same-phase Parry during the blend removes the prepared Hit pose and closes its
active hitbox immediately, without replaying its consumed markers on resume.
Loop-to-Hit instead adopts that pose and blends it forward to the selected Impact.
Pre-blend does not change
Inherit/Custom Approach Duration, Hit root motion or Energy/Charge settlement.
The GRS02 test `Skill_1.asset` uses Play Hit. After the Hitbox timing edit on
2026-10-27, HitStart is at 0.1 s and HitEnd at 0.23333 s of the Hit clip.
Hit Blend Lead Time is now 0.05 s, below HitStart, and Cast Point is at 0.06667 s
(normalized 0.057142857), arming the payload before the hit window. The former
0.5 s lead, clamped to Travel Duration 0.25 s, caused runtime validation to reject
both edited markers. Only Lead Time and Cast Point were adjusted; authored
hitbox shapes, hit markers, audio and Parry windows were retained.
Other existing Skill assets retain their prior behavior.

`Assets/Tests/DefensiveParry/TestSkill.unity` now includes **GRS02 — Skill_1 Rush /
Start Parry → Loop Impact** in the enemy selector and selects it by default.
Play, press **C** to cast, **Space** during the Start offer to Parry, and **R** to
reset. **F1** switches between test controls and Player control. The generic
test controls panel is anchored to the top-right of the Game View with a 15-pixel
margin; it keeps its 460-pixel maximum width and shrinks on narrower views. The generic
Parry test panel routes Rush through the standard skill-slot cast API; it only
assigns the spawned actor's runtime slot. Other skills keep their external-cast
path. The dedicated Rector Rush panel and its samples remain available.

The test assets are in `Assets/Tests/TargetRush/GRS02/`:

- `Skill_1.asset`: independent Skill and embedded hitbox payload, using
  `GRS02_Skill01_Start`, `GRS02_Skill01_Loop`, and `GRS02_Skill01_Hit` from
  `Assets/Animation/Ch_GRS02`. Loop Time is enabled on the supplied Loop clip.
  All three FBX importers use Generic Rig Root Node `root`, with rotation, Y and
  XZ not baked into the pose. Keep Animation's Motion Node override unset: forcing
  the raw `root` bone there uses its FBX -90-degree orientation and turns forward
  motion into vertical motion. Only Loop repeats; that supplied clip has no net
  root translation. Rush holds Start in place and uses its motor during Loop;
  Hit consumes the imported root motion through the existing animation driver.
  Hit's **Root Transform Position (XZ) > Based Upon** is **Root Node Position**
  (`keepOriginalPositionXZ=false`). Original retains its authored starting offset
  of about 0.20 m inside the model: the actor moves correctly, but that visual
  offset blends back on return to Idle. Root Node Position removes that offset
  while preserving the clip's travel. Check the skeleton root and the actor
  separately across Hit → Idle; measuring only actor travel misses this issue.
  The paired `GRS02_Idle.fbx` also needs a consistent body origin: use Generic
  Rig Root Node **root.x** (pelvis), leave Motion Node unset, use XZ **Root Node
  Position** without Bake Into Pose, and bake Rotation/Y into the pose while
  preserving Original orientation/Y. Its constant pelvis XZ offset is normalized
  by import, so Hit → Idle no longer translates the body or feet. Preserving
  Original orientation prevents the pelvis heading from turning the whole model.
  Idle remains looping, has zero extracted travel and retains its breathing pose.
  This is the shared GRS02 Idle clip, so its normalized origin applies to other
  users of that same clip. Verify pelvis and planted feet through the full blend;
  the internal skeleton root may move to compensate without moving the body.
- `GRS02_TestModel.prefab`: copy of the visual GRS02 prefab, with a non-trigger
  CharacterPosition capsule bound through CharacterColliderRefs for Rush movement.
- `GRS02_TestStats.asset` and `GRS02_Skill1_Test.prefab`: test loadout and Enemy_Base
  actor shell; production GRS02 stats and model are unchanged.

The scene's existing **GRS_02** model is bound to this Skill for Timeline editing.
Use **Entry All** for the complete Start/Loop/Hit sequence. Start accepts Parry
from frames 2–18 of 23; **Impact Phase = Loop**, at frame 24 of 40 (normalized
0.6). The accepted command interrupts the Skill before Hit. Without Parry, Rush
follows the Player at 8 m/s and starts Hit at 1.6 m. Hit's Cast Point is frame 1
of 35, with the slam hitbox active on frames 7–16. Its root-relative box is centered
at `(0, 0.7, 1.5)`, sized `(1.5, 1.4, 1.8)`; VFX and impact AudioCue align with
HitStart. The test Skill costs no Energy and has a one-second cooldown.

## Animation ownership after cleanup

Test actors and production actors use `CharacterStats.animProfile.parry`. Fixtures
must configure that inline data and call `TryBeginParry(requestId)`. The standalone
Parry animation assets and explicit-profile overload have been removed. Guard
settings still own gameplay and presentation settings, while animation overrides
continue to resolve through CharacterAnimBrain's current profile.

## Targeted Enemy offers (2026-10-23)

Defensive Parry is offered by the attacker to the Player locked in the cast's
`SkillTargetHandle`. `ActiveSkillCastInfo.PrimaryTarget` carries that same handle
through the skill lifecycle. AI slot casts and opted-in Enemy melee capture `ctx.AITargetSensor.CurrentTargetContext`
at start; later sensor changes never redirect an existing offer. Missing targets,
non-Player targets and expired target lives do not offer Parry. This does not add
area-attack recipients or alter legacy Pre-Cast Interruption.

`DefensiveParryAttack` registers idempotently with the target's existing
`InterruptionCommandController`. Selection reads this Player-local inbox, not a
scene-wide actor scan. Offers are identified by attacker, caster life and request;
selection additionally captures the current window. Receivers can be re-enabled
or replaced during the cast. Cancellation, completed/interrupted playback, death,
disable and expired lives withdraw offers; release/commit alone do not end them.
Old request callbacks cannot withdraw newer offers.

`commandRange` is retained only for serialization/API compatibility and no longer
limits eligibility or settings validity. Crossing 8 units does not consume a
window. Contact checks the existing incoming lane and physical interception;
Timed Approach and Cooperative use their existing placement/path/impact checks
without requiring the Contact lane. Floor, obstruction, action admission,
passed-hit and defender availability checks remain. The separate minimum Ally
body-gap rule still chooses self guard when too close. There is no replacement
maximum range or speed cap: a safe Timed/Cooperative path can start beyond 8 units.

The shared readiness query returns the window, defender, impact estimate and
rejection reason. A selected ready offer stays selected until it becomes
ineligible or its window changes. New selection ranks Contact by its existing
contact prediction and Timed/Cooperative by approach duration in the caster's
clock; equal times use inbox arrival order. Input revalidates before acceptance.
Accepted guards retain their original execution, interruption and impact rules.
Each consumed window stays consumed while later combo windows remain available.

After a confirmed `Continue Skill` impact, the same defender can accept the next
open window of that cast while still playing Parry impact/recovery. Readiness and
the ready cue are read-only: they retain the old guard, recoil and reservation
until a new input has a valid placement/approach. Acceptance then cancels the old
guard through its normal cleanup before binding the next window. Only the old
self-guard's own control token is excluded when checking movement/skill locks;
other owners' locks, stun, damage knockback, life, target, obstruction and consumed
window checks still apply. Unconfirmed guards and Cooperative sessions cannot
use this recovery handoff. Recovery remains unchanged when no new input arrives.

GRS02 `Skill_2` binds its three windows to Hitbox Steps `[0]`, `[1]`, `[2]`
respectively. All three now use **Interrupt Skill**: a confirmed Parry stops the
whole skill, its animation root motion and remaining hits, then applies enemy
knockback. Its existing Impact markers/timing are retained. Other skills configured
with **Continue Skill** still suppress only that strike and require another input
for later windows.

The cue displays only the selected ready offer. No dim/unavailable warning is
shown before a window or while placement is blocked; legacy unavailable fields
are retained but unused by the normal presentation flow. Fade-out does not keep
input eligible. Camera visibility affects presentation only. Cooperative input
continues to route to the active session.

Regression coverage: `DefensiveParryRangeRunnerTests` now covers range-independent
offers, lane/floor/obstruction re-entry, locked recipients, pooling, receiver
replacement, stale withdrawal, sticky selection, shared cue readiness and consumed
windows. `DefensiveParryRangeRuntimeTests` checks real-frame range movement and
playback cancellation. Skill lifecycle target propagation is covered by
`SkillCastArchitectureTests.ParryTargetHandleSurvivesCastLifecycle`.

## Rector Three Beat — one Skill asset (2026-10-18)

Use `Assets/Data/Skills/Enemies/Rector/Rector_ThreeBeat_Parry.asset` as the Enemy's
execution Skill. This is an ordinary `SkillDefinition`, not a combo container:
one cast/request and one resource settlement run all three hits. Its animation and
payload are embedded sub-assets in the same file; it does not depend on the three
older split test skills or `ThreeBeatParryTestController`.

It holds preparation for 1 second, charges, then performs the two later melee
strikes from Rector Skill 1. The embedded clip is retimed to 5.7 seconds, with
recovery space between attacks. Its forward root displacement is 2 m for the charge
and 0.6 m for each following strike, rather than the source's 10 m traversal.
Each window uses Timed Approach with an explicit impact marker matching its Hit_On;
the first two Continue Skill and the last Interrupt Skill. An accepted input releases
the initial preparation through the existing approach path. Receiver selection is
the normal companion-first/Player-fallback selection on each new press.

Successful guards recoil 1.5 m / 0.35 s. This asset also authors missed-hit knockback
at 1.5 m / 0.35 s to keep subsequent attacks reachable in the same animation; base
damage is 100. Later hits remain active after a missed or successfully guarded earlier
hit. There is no scene-driven NavMesh chase between strikes: approach and collision
follow the normal skill/Parry/root-motion systems. Production Rector Skill 1 is unchanged.

`RectorThreeBeatParry.unity` now selects this asset with the scene sequencer disabled.
Press **C** once to cast the whole skill, **Space** for each Parry, **R** to reset,
and **F1** for test controls. **Tools > RB > Defensive Parry > Create Rector Single
Skill** regenerates the asset; **Use Rector Single Skill In Test Scene** assigns it
to the open test scene. The old split assets remain for compatibility/regression work.
The general **Create or Upgrade Three Beat Test** command also defaults to this
single asset; it retains the disabled legacy sequencer and its referenced test assets.

Validation: Unity compiled the Editor authoring/tests. All 3 single-asset Edit Mode
tests passed (embedded ownership, valid execution, distinct windows/outcomes and
bounded root motion). Ten live Input System trials passed: all guarded, each single
miss, and no input, for normal party selection and Player-only availability. Every
trial recorded exactly one CastStarted, one CastCommitted and one request; complete
guards produced three successes, zero Player/party HP loss and one final knockback.
Evidence: `BuildArtifacts/ThreeBeatParry/single-skill.txt`. The second impact was also
visually inspected. Physical keyboard timing remains a manual check. No default
Assembly-CSharp sources changed for this conversion; the new code is Editor-only.

## Earlier split Three Beat fixture (2026-10-18)

Open `Assets/Tests/DefensiveParry/ThreeBeat/RectorThreeBeatParry.unity` and enter
Play Mode. **C / Start combo** runs charge → Heavy → Heavy; **R / Reset** recreates
actors, and **F1** switches between the test controls and gameplay input. Use the
normal **Parry** action (Space in the current fixture), releasing it between presses.
Auto Parry is off. The panel records each beat's receiver, result and Player HP loss.

The scene adds `ThreeBeatParryTestController` to the existing harness. Three separate
real skill requests use isolated assets under `ThreeBeat/`; production attacks and
prefabs are not changed. The charge starts at 4 m with a 1-second preparation, which
an accepted Timed Approach command releases through the existing gameplay path.
Contact occurs after the timed approach, not at button press. The two follow-ups
use the existing Heavy clip and Contact interception. Each copy owns one payload
step and one window. The first two outcomes are Continue Skill; the last interrupts
and knocks the enemy back. Defender recoil remains 1.5 m / 0.35 s.
The charge transition ends at normalized 0.25, with only the first attack's events
and VFX cues; later swings embedded in the source clip do not play. The copied
arena is 40 × 60 m with its own baked NavMesh, allowing repeated missed-hit knockback.

Receiver selection is repeated through the normal command: eligible companion first,
otherwise Player. It is not Cooperative mash gameplay. A missed input causes normal
damage/knockback and does not automatically end the round. The test copies use base
damage 100 because external Skill requests do not use the source basic-melee damage
entry. Heavy's copied Contact window closes at 0.80, after Hit_On (0.7198) and
Hit_Off (0.7878); its original window closes before contact and is not changed.

After playback and defender recovery, the sequencer waits 0.35 actor seconds and
uses Rector's NavMeshAgent and AgentMoveDriver to approach within 2.8 m. It never
teleports to the target. Incomplete paths, an 8-second follow timeout, a 15-second
recovery/playback timeout, actor loss or cinematic takeover stop the round with a
reason. Reset/cancellation releases owned attack/guard state and restores the
temporarily enabled movement driver. AI remains paused in this fixture.
Recovery includes Player action admission, animation transition eligibility and
gameplay input restoration, not just the end of knockback displacement. This keeps
the next window from being consumed while the Player is still recovering.

Recreate/upgrade only this fixture with **Tools > RB > Defensive Parry > Create or
Upgrade Three Beat Test**. In Play Mode, **Validate Three Beat (Play Mode)** runs
Input System probes for full success and individual misses, with and without eligible
companions. These inject button edges through PlayerInputHandler; they do not certify
a physical keyboard session. Additional probes cover Pause, reset during windup,
approach and recoil, Player death, and sequencer disable. Reports are written outside Assets to
`BuildArtifacts/ThreeBeatParry/playmode.txt` at the workspace root.

Validation: 14/14 focused Edit Mode tests passed (3 ThreeBeat authoring, 4 window
isolation, 7 Player recoil). Live Play Mode passed 10 success/miss combinations
and 6 cleanup/Pause cases. An additional in-memory probe passed held-before-window,
late-after-damage, repeated presses within one window, and a NavMesh-carving wall
blocking follow; see `BuildArtifacts/ThreeBeatParry/edges.txt`. Successful full rounds
recorded exactly 3 Parry successes, zero Player HP loss, and one enemy knockback
on beat 3. Physical keyboard feel is still for manual verification. Existing
Inspector/Animancer editor exceptions are separate from these gameplay results.

## Block → Parry rename (2026-10-18)

The system now uses Parry throughout runtime APIs, script filenames, Timeline menus,
HUD labels, input actions, animation profiles and production/test asset paths.
`DefensiveParryController`, `DefensiveParryAttack`, `PreCastParryController` and
`CooperativeParrySession` replace their Block names. Use `CharacterAction.Parry`,
`CharacterAnimationMode.Parry` and `SkillCastCancelReason.Parried` in callers.
The Input System action is `Parry`; its action/binding IDs and keyboard binding are unchanged.

Asset moves retain their `.meta` GUIDs. Serialized fields and prefab override paths
are migrated, and renamed serialized fields retain `FormerlySerializedAs` mappings
for older authored data. Enum ordinals and gameplay timing/outcomes are unchanged.
Animation source files were renamed without altering their animation curves or
embedded FBX clip names. Generic control blocking, obstacles and projectile barriers
keep their existing terminology.

The test scene is `Assets/Tests/DefensiveParry/RectorDefensiveParry.unity`.
Use the `Parry` Test Runner filter and the `ParryReadyCue.Tests` assembly.

Rename validation: the default assembly check passed with 0 errors / 110 warnings;
Unity compiled the Editor/test assemblies. The Parry EditMode filter passed 213/217
initially; both Roma embedded-take assertions passed after correcting the test to
retain the source FBX take name (215/217 combined). Two existing data checks remain:
the begin clip's foot reaches 0.253048718 m against a 0.25 m limit, and the Enemy
variant already references the cooperative test skill. The begin FBX and importer
are byte-identical to HEAD, its animation profile changed only field names, and
the test-skill GUID is present in the pre-rename prefab snapshot.

GUID verification passed for all 101 moved assets/folders. Seven representative
production/test prefabs passed missing-script and context-binding checks.
A Play Mode smoke after explicit actor reset/readiness passed one Timed Approach
Parry, unchanged Player/Ally HP, and guard/reservation/camera cleanup. It used the
harness's automatic command when ready, not physical keyboard input. The initial
full harness run started before Ally initialization, entered its Contact branch
against a Timed Approach skill, and produced failures; that report is retained
but is not valid evidence for the complete runtime matrix. The full matrix and
physical input remain unverified. Existing Unity Inspector/Animancer exceptions
remain separate from source compilation. Unity was returned to GameSetup.
Evidence is under `BuildArtifacts/ParryRename/` at the workspace root.

## Cooperative Parry

`Cooperative` is mode 2; Contact (0) and Timed Approach (1) retain their serialized values.
It requires a ready Player plus the first ready, opted-in Companion in party-slot order.
Both actor profiles must enable `cooperativeEnabled`; the default is false. No solo fallback
is offered. The Player stays in place, and the helper uses the first safe left/right position
computed from both body footprints. Ground, NavMesh, actor/world overlap, reservations and
the attacker's approach path are checked before readiness and again before movement.

The first bound payload step in the accepted window supplies an immutable damage snapshot.
Until that runtime is bound, the command is unavailable. Accepting suppresses the entire
request, including later-bound runtimes. The default approach lasts 0.22 seconds with 1.6 m
stand-off from the pair's midpoint. The request's animation/root motion is held at impact.

`CooperativeParrySession` owns Preparing → Struggling → Success/Failure → Finished, with
Cancelled available before resolution. `State`, `Outcome`, `Meter`, `Remaining`, `Changed`,
`PressAccepted` and `Ended` are the HUD contract. `Ended` reports the outcome exactly once;
`Outcome` remains readable after Finished. The command controller exposes `ActiveCooperativeParry`
and `CooperativeParryStarted`. The initiating press contributes no meter. Only fresh Parry
presses count; holding, preparing, paused and terminal input do not contribute.

When the session enters `Struggling`, the Player HUD plays its assigned `Screen wind` full-screen
effect once, oriented from the Player toward the incoming caster and using the cooperative
duration. This is presentation feedback only; it does not change meter, timing, or outcome rules.
The session keeps a `PlayerScreenEffectHandle` returned by `BeginScreenWindFullscreenEffect`.
It manually advances particles and fade with the meter's pause-aware real clock, including input
timestamp advances. The handle needs no HUD coroutine, so an inactive PlayerHUD can still supply
its existing prefab reference. The requested duration is exact, without a prefab/minimum-lifetime
extension. Success/failure disposes the wind immediately; cancellation and cleanup also dispose
it idempotently. Each handle owns only its instance, leaving other screen effects untouched.
The autonomous Heal/Perfect Dodge/`PlayScreenWind` APIs retain their settings and
minimum/prefab lifetime behavior; their fade/cleanup now belongs to the spawned
effect so it remains independent of HUD activation.
Owned-wind validation on 2026-09-22 passed the required build (0 errors, 93 existing warnings),
four Editor lifecycle tests and all 11 Play Mode impact trials. The fixture kept PlayerHUD
inactive; checks confirmed manual particle advance, pause, exact short duration, independent
handles, camera destruction and cleanup on success/failure/cancel/disable, with no coroutine
startup errors. Reports are under the workspace's `BuildArtifacts/cooperative-wind-*`.
Visibility follow-up: both Player UI prefabs had a `screenEffectSizeMultiplier` override of
110.8, placing the wind pattern outside the view despite successful particle playback. This
was corrected to 1.15 in `PlayerUI` and `PlayerUI_PartyHud`; a fresh Play Mode spawn was visually
verified, with the screen quad directly in front of the camera. See
`BuildArtifacts/cooperative-wind-visible.png` and `cooperative-wind-visibility.txt`.

Defaults: meter 50%, +10% per press, −20% per real second, 3 seconds, presentation world scale
0.15. The session's real clock excludes pause, including pause transitions. It advances before
input so a late press cannot undo timeout/depletion. All values belong to the skill's
`cooperative` settings and participate in Timeline draft, Save, Revert, conflict detection and
Undo. Choose **Parry > Mode > Cooperative**, then **Parry > Timed Approach Settings...**.
Cooperative always interrupts the whole request; Continue Skill is disabled and rejected on Save.

All three participants receive owned invincibility, status-application and knockback-application
tokens plus World Slow exemptions. Existing status effects continue ticking; they are not removed.
Protection tokens do not clear another owner's immunity. Success stops the request, pushes the
enemy and plays guard recoil without an automatic counterattack. Failure stops the request and
applies one captured hit to each defender through normal armor, damage and combat-event handling.
Authored hit knockback is used, otherwise 2 m / 0.4 s. Request/life/definition changes, death,
disable and forced cinematics cancel without a failure penalty. Cleanup is idempotent.

On success, each defender releases its protection and World Slow exemption when its own
Parry animation ends and its control/movement scope is restored. A fast Player recovery
does not retain immunity while waiting for a slower Ally. The session finishes after both
guards end. The recovery watchdog uses the longer accepted Impact + Exit duration, including
the recoil minimum, plus 1 second of grace. It advances with scaled gameplay time, matching
the protected guards' animation clock through HitLag/global slow motion and pause; the old
fixed 2-second real-time cutoff no longer truncates long authored recovery. Active playback
and the watchdog retain their accepted settings if an author edits a profile mid-session.

Command diagnostics distinguish an existing guard, missing/disabled Parry controller and
locked gameplay input from a physical line-of-sight obstruction. Cooperative planning reports
Player/Ally readiness, Player placement, Ally placement, attacker approach and damage snapshot
failures separately. Companion selection still uses party order and remains exempt from the
normal Ally Parry minimum body-gap distance.

Recovery validation (2026-09-28): the required build passed with 0 errors / 93 existing
warnings; all 6 Cooperative Editor tests passed. Play Mode passed all 12 outcome/cleanup
trials, Input System edges, and the added asymmetric recovery case (Player 1.12 s,
Ally 3.9 s), checking camera release at 80%, independent protection release, pause and
snapshot stability. Selection/placement was rerun successfully after isolating other eligible
party members in the unavailable-helper fixture; normal slot fallback is still tested with
them restored. Disabled-command and locked-input reason checks also passed. Reports:
`P:/Game_RB_Project/BuildArtifacts/cooperative-recovery-build.log`,
`cooperative-recovery-playmode.txt`, and `cooperative-recovery-selection.txt`.

Player input remains enabled during the session. A `PlayerMovementCC` suspension token stops
both movement and overlap separation; releasing it cannot re-enable a component disabled by
another owner. Input System event timestamps feed `PressAt` before the render update advances
the meter. Out-of-order, pre-start and post-deadline events never rewind the clock. Active-scene
changes also cancel sessions when actors survive the scene transition.

One session-owned camera frames Player and Ally using the normal Parry profile during
approach, then blends at contact to the profile's **Cooperative Struggle Camera** settings.
The default oblique rear shot puts the defenders on the left with space for the Parry prompt
on the right. The transition pauses with the session. On success, return blending starts at
80% of the Player's actual Impact playback, with no extra camera hold. Player Exit/completion
also releases the shot if an update skips the threshold. The Ally can finish its own animation
afterward; cleanup never restarts the camera hold. The session's presentation World Slow
ends at the same 80% threshold, so the boss resumes normal speed during the camera return
instead of waiting for Ally Exit. This release also runs without a camera and preserves slow
effects owned by other systems. Failure/cancel releases both the shot and its World Slow immediately.
The 2026-09-29 follow-up passed the required build (0 errors, 93 existing warnings) and
the asymmetric recovery Play Mode test: slow remains before the threshold, ends with the
camera at 80%, and stays released while Ally finishes. No-camera release, repeated cleanup,
and preservation of another owner's slow also passed. Reports are in the workspace's
`BuildArtifacts/cooperative-slow-release-build.log` and `cooperative-slow-release-playmode.txt`.
The right-side gameplay HUD fades out during struggle/success and returns when the session
ends; left status/party panels and the Parry prompt stay visible.
The camera follows the live Player position and starts at the authored offset,
moving backwards only as far as needed to fit padded body bounds inside the central 85%
of the output camera's aspect ratio. The approaching enemy does not widen the shot.
Existing obstruction checks take priority over framing, and blend return is unchanged.
The 2026-09-24 presentation check passed 27 Editor HUD/camera cases and the live
cooperative harness (selection/placement, 12 outcome/cleanup trials, Input System edges).
The live struggle capture confirmed right-panel alpha `0`; cancel/finish restored alpha `1`
and released the camera. Evidence: `BuildArtifacts/block-presentation-playmode.txt` and
`RB_Project/Captures/cooperative-struggle-presentation.png` in the workspace.
Cooperative camera shake uses the Player guard profile's **Cooperative Camera Shake**
fields. Contact starts one decaying rotational kick (1.8 degrees / 0.22 seconds / 22 Hz)
and blends in gentle struggle motion (0.12 degrees / 9 Hz). Each strength can be zero
to disable it. `CooperativeParrySession` advances the owned shake with the same real,
pause-aware clock as the meter, including timestamped input advances; world slow does
not reduce the shake frequency. Sampling adds rotation to the clean camera pose, with
no positional drift. Resolution stops both effects immediately. A win starts a separate
one-time kick from **Cooperative Success Camera Shake** on the Player guard profile:
`cooperativeSuccessShakeDegrees` (1.8), `cooperativeSuccessShakeSeconds` (0.2), and
`cooperativeSuccessShakeFrequency` (20 Hz). Zero degrees disables it. The success kick
uses real time excluding Pause while the defenders recoil; failure/cancellation never
starts it. Settings are snapshotted with the shot. Cleanup, camera disable
and cinematic takeover clear them without clearing other systems' impulses.
On that same Preparing-to-Struggling transition, the session spawns the Player guard's
`impactVfx` once at the midpoint of the two guard contact centers. This uses the existing
`impactVfxLifetime` and does not resolve the Parry or start guard recoil. No VFX is emitted
for a rejected command or cancellation before contact. Cleanup removes a surviving contact
effect; the existing success feedback remains separate. An empty VFX field is allowed.
The Player guard's `impactCue` also plays once at that initial contact point through
`AudioService`, alongside the VFX and camera kick. Struggle updates and mash presses do
not replay it. Empty cues are silent; cue volume, variation and playback limits apply
normally. The existing success sound still plays separately when the pair wins.
Initial-audio validation on 2026-09-22 passed the required build (0 errors, 93 existing
warnings). Play Mode confirmed one playing `ParryImpact` source before the outcome,
no repeat during struggle/mash, retained success sound and complete guard/camera cleanup.
Reports are under the workspace's `BuildArtifacts/cooperative-contact-audio-*`.
Contact-VFX validation on 2026-09-22 passed the required build (0 errors, 93 existing
warnings) and all 11 Play Mode impact trials, including initial position, no respawn
during struggle and cleanup. The initial flash was also visually checked in the Rector
fixture. Reports and screenshot are under the workspace's `BuildArtifacts/cooperative-contact-vfx*`.
Shake validation on 2026-09-22 passed the required build (0 errors, 93 existing warnings),
19 Editor cases and all 11 Play Mode impact trials. Checks include no shake before contact,
one-time impact, changing struggle motion, pause, zero-strength disable, owner isolation,
and cleanup after success, failure, cancellation and disable. Reports are under the
workspace's `BuildArtifacts/cooperative-shake-*`.
Close-camera validation on 2026-09-22 passed 11 Editor camera/framing/obstruction cases,
11 Play Mode impact/cleanup trials and the required build (0 errors, 93 existing warnings).
The live Rector fixture was visually checked with both defenders visible; reports and
the screenshot are under the workspace's `BuildArtifacts/cooperative-camera-*` and
`BuildArtifacts/cooperative-close-camera.png`.
`CooperativeParryHud` uses uGUI/TMP and can bind authored fields; a default overlay
is created on the Player on first use. It shows meter, remaining time, partner, the actual Input
System binding label and accepted-press feedback. `CharacterAnimProfileSO.parry.cooperativeStruggleClip`
is optional for Player/Ally; absent clips retain the held guard pose.

The enemy uses a separate per-skill `defensiveParry.cooperative.enemyStruggleClip`,
with `enemyStruggleFadeSeconds` (default 0.06 seconds). Leave the clip empty to hold
the attack's impact pose. Assign an in-place, non-Legacy clip with positive length
to loop it after the attacker and both guards reach Struggling. The fade must be
finite and nonnegative. These fields are available in the Inspector and Timeline's
Timed Approach Settings popup and use the existing draft/Save/Revert/Undo workflow.
`CharacterAnimDriver.TryBeginEnemyCooperativeStruggle` checks the active request;
`CharacterAnimBrain` owns a separate presentation state, even when the same clip is
also the attack clip. Request time stays at impact, root motion stays disabled, and
sampling the loop does not replay attack timeline events. Pause freezes the loop.
Leaving the skill on success, failure or cancellation destroys the temporary state.

Enemy-loop validation on 2026-09-22: `CheckAssemblyBuild.ps1` passed with 0 errors
and 93 existing warnings. All 33 focused Editor cases and 11 impact/approach Play
Mode trials passed, including the four enemy-loop outcomes. Reports are stored in
`BuildArtifacts/enemy-struggle-build.log`, `enemy-struggle-editmode.txt` and
`enemy-struggle-playmode.txt` at the repository's parent workspace. The sample
keeps its optional clip empty; the loop trials assign the attack clip to a temporary
skill copy to test isolation without changing production or sample animation assets.

Use **Tools > RB > Defensive Parry > Add Cooperative Test Skill** to create/update the fixture.
The existing test scene's Rector skill picker includes **Rector Skill 1 — Cooperative Parry**.
In both the Cooperative sample and its production source, each of the three Parry windows
uses the matching strike's payload step in order (0, 1, 2). The third window uses Group02.
Its asset and embedded payload are under `Assets/Tests/DefensiveParry/Cooperative`; Player/Aires
test profiles also live there. The harness overrides only spawned actor definition copies when
this sample is selected. Production skill modes, damage values and profiles are unchanged.
Run **Run Cooperative Validation** on the harness in Play Mode for selection/placement, success,
failure, pause, overlapping protection, preparing/struggling cancellation, disable, reset,
death, definition swap, control loss and Input System press/hold/release handling. The fixture
waits for bounded recoil/knockback and camera recovery before checking cleanup. Death animation
can legitimately keep a member busy; its reservation and sequence ownership must still release.
`CooperativeParryTests` covers
meter deadlines, frame-rate-independent timestamped inputs, settings snapshots and authoring rules.

Validation on 2026-09-22: the required `CheckAssemblyBuild.ps1` completed with 0 errors
(93 existing warnings). 67 Editor test cases passed across cooperative meter/authoring and
Parry geometry, timing, selection, windows, camera, grounding and production integration.
The cooperative Play Mode fixture passed 14 groups, plus an active-scene change test that
preserved an independently owned movement token. Live Contact and Timed Approach trials also
passed with one successful Parry, no Player HP loss and complete camera/control return.
Failure delivered one hit to each defender (57.08 / 49.59 HP with the fixture's different armor)
and committed/released the enemy cast once. Synthetic Keyboard state changes exercised actual
InputAction press/cancel callbacks, including the held initiating button. No new animation clips
were needed. Full run logs are in the workspace's `BuildArtifacts` directory.

## Editing Parry timing in Animation/VFX Timeline

**Player Parry Window** is a Combo Action input gate for the existing Defensive
Parry command. Press Parry (currently Space) inside it while the enemy has a valid
open offer. A successful admission/reservation ends melee and clears the buffered
follow-up before the shared guard begins. Rejection leaves melee intact. The
enemy's Approach, Impact and On Success settings govern the rest of the action;
there is no separate damage-triggered Parry. `defensiveParryEnabled`, normal
defender selection, recovery and control locks all apply. A held rejected input
does not automatically retry when the window opens.

In **Animation / VFX**, select Rector's `Rector_Skill_1` and its **Main Skill** entry.
The **Parry Window** timeline row sits below VFX. Drag **Parry Open / Parry Close**
or right-click and use **Parry > Set Parry Open Here / Set Parry Close Here**.
All Parry controls live in the timeline. Right-click within a window to target it,
then use **Parry > On Success**, **Hitbox Steps** (zero-based checkboxes), or
**Remove Window**. Right-click a gap to add a window; gap menus do not edit another
window. Drag the endpoints to extend or shorten a window. There is no settings panel above
the timeline. An asterisk on the row marks unsaved changes.
Context menus are filtered by the clicked row: Parry, VFX, Hitbox, Cast Point,
and Other Events expose only their own actions. Existing event markers have their
own selection/removal menu. The ruler and animation strip do not add combat events.
The Parry row remains available on eligible Main Skills with Parry disabled so a
first window can be added from that row.
Seconds are relative to the main animation clip, including when a preceding cutscene
is shown on the same ruler. Both endpoints are inclusive, matching runtime. Green
means the playhead is within the configured timing window; it does not simulate
guard availability, approach movement, collision, or successful interception.

Edits remain in an Editor draft until **Save All** or **Parry > Save Parry**.
**Parry > Revert Parry** reloads saved settings; Ctrl+Z / Ctrl+Y undo and redo
timing, mode, movement settings and enable/disable edits. Changing source or closing
the window prompts for pending changes. Drafts survive assembly reload. Preview
never invokes the Parry runtime. External changes to the Skill's Parry settings
require Revert before saving; unrelated Skill fields are preserved.

Each Skill stores `SkillDefensiveParrySettings` inline in its **Defensive Parry**
Inspector section. **Can Be Blocked** is the opt-in; a new Skill defaults to disabled.
There is no attack-profile asset or sub-asset to create, bind or share. Duplicating
a Skill also copies its settings. Runtime callers use `skill.defensiveParry`, which
returns null while disabled. `skill.ParrySettings` exposes the stored data, including
disabled settings. Assigning settings copies them so two Skills cannot share mutable
Parry windows through that setter.

For a new blockable attack, right-click its Parry row and select **Parry > Add Parry
Window Here**, set the endpoints, check **Hitbox Steps** and **On Success**, then save.
The first window uses the saved/default duration (0.62 normalized for a new Skill),
clipped at the end. Additional windows in gaps initially span 0.1 normalized and
suggest the next unused hitbox step; check it against the actual payload.
**Parry > Disable Parry** turns off the opt-in on Save and retains all window data
for later re-enabling. Cutscene entries cannot author Parry.

Choose **Parry > Mode**:

- **Contact**: the skill keeps its normal playback. A ready guard must
  physically intercept an allowed active hitbox before it damages the protected
  player. There is no charge-path requirement or timed movement. This is the default
  for new settings and the mode used by **Rector Melee Heavy / Step 1**.
  Once the defender arrives, forward root motion stops at its guard plane until
  contact resolves or the guard/window ends. This prevents close lunges from
  passing through the defender before HitStart. The authored guard forward offset
  is capped at the attacker's position on arrival for close starts; that offset
  remains fixed for the guard session. No new setting is required. Pending warps,
  lateral misses, retreat, and attacks without an accepted guard retain their motion.
  Reaching the guard plane alone does not count as a Parry; an allowed hitbox must
  still touch it before Player takes damage.
- **Timed Approach**: accepted input reserves a safe forward path, suppresses the
  selected attack hitboxes and moves the attacker to the guard. Impact resolves at
  the end of the movement. **Parry > Timed Approach Settings...** edits **Duration
  (seconds)** and **Stand-off distance** in the same draft; both must be finite and
  greater than zero. Duration uses the attacker's actor clock. If a frontal attacker
  is already closer than stand-off, it stays at its current position for the same
  duration before Impact; it does not move backwards to create space. Facing away,
  being behind the defender, unsafe ground and obstructed approaches remain rejected.
  **Rector Skill 1** retains **0.22 seconds** and **1.6 m**. Close Parry needs no asset change.

Other attack parameters (world mask, windup, threat prediction and knockback)
are editable in the Skill Inspector's **Defensive Parry** section. Duration belongs
to the attack, not the defender. A zero duration does not switch modes: select
**Contact** explicitly. Contact does not use duration or stand-off distance.

Combo entries edit the selected execution Skill's settings; the combo root is not
the active attack. Basic Melee uses the same request-scoped runtime as active Skills.
Choose the combo Entry first, then select its payload's zero-based Hitbox Steps.
**Interrupt Skill** cancels the active request and clears its combo buffer;
**Continue Skill** suppresses the window's hits while retaining normal progression.

`DefensiveParryActorProfile` remains character-owned through Character Stats or the
controller fallback. It owns guard animation, placement, dimensions, recoil and
feedback. An available Aires companion has priority; otherwise a ready Player can
guard in place. Receiver selection happens at input time; a failed companion warp
does not automatically switch to Player. Only Rector Skill 1 and Rector Heavy were
enabled during this migration; other Skills retain their existing behavior.

The migration preserves both attacks' timing, hit-step bindings, outcomes, threat
geometry and knockback values. Old embedded Parry Profiles, the unused external
`RectorCharge.asset`, the attack profile type and ownership helper were retired.
The backup and original JSON values are outside Assets under
`../.codex-temp/block-inline-20260920`; the migration report is
`../BuildArtifacts/block-inline-migration.txt`. `Configure Production Assets` now
uses inline settings. Rector Skill 1's `windupSeconds` remains zero; no new clip or
automatic timing/balance adjustment is required.

## Multiple Parry Windows and outcomes

`SkillDefensiveParrySettings.windows` is an ordered list with inclusive start/end
times. Leave a gap between windows and bind each zero-based Hitbox Step to only
one window. Invalid ranges, overlap, shared steps and invalid outcomes fail closed.
Empty lists preserve the legacy single range/steps and Interrupt Skill result;
existing authored Skills are not automatically split or retimed.

- **Interrupt Skill** stops the request, cancels all its hitboxes and knocks the
  attacker back, as before.
- **Continue Skill** suppresses only the window's bound hitbox steps. The defender
  still plays Impact/recoil, sound, VFX and HitLag, but the enemy is not knocked
  back and its skill continues. A timed approach restores its previous playback
  speed and root-motion policy before the next attack.

Success/consumption and applied-damage rejection are tracked per window, while
request ID and life generation still isolate casts. A hit from an earlier window
does not prevent guarding a later one, and no damage is rolled back. Matching
steps remain suppressed for the rest of this execution, including payloads bound
after command acceptance; later steps stay enabled in Continue mode. Costs and
cooldowns are still settled by the original skill once.

Each new window restarts the flare and may play the ready sound once. A physical
guard cannot carry over into a different window; it releases when its window
closes. A timed command remains bound to its accepted window until it resolves.
Cancelled Continue approaches release the guard and resume the surviving skill,
without restoring the consumed hitboxes or awarding success. Death/playback loss
still cleans up the owned motion scope.

Leave enough animation time for defender recoil/Exit and the next safe placement.
The mode-specific incoming-direction and supported-approach checks still apply;
adding windows does not turn a departing attack into an incoming one. In particular,
Rector's existing one-way charge is not automatically redesigned as a multi-hit
combo. Author window timing/steps and movement for the intended skill.

### Timed approach presentation

The full-request interruption details below describe Interrupt Skill (including
legacy profiles); Continue Skill uses the selective suppression/resume rules above.

`GuardSetting.impactCue` plays through `AudioService` once on confirmed Impact,
for both Aires and Player self guard. It does not play on command acceptance or
cancelled guards. The default `ParryImpact` AudioCue uses `RB_Project_Block_SFX`
as a global 2D one-shot in the Sfx category; volume follows the existing Sfx mix.

The command and bright cue both require a valid receiver, a supported landing and
a clear straight NavMesh/body-sweep path to the impact endpoint. Rector's profile
authors `approachStandOff` (1.6 m root-to-root in front of the guard). A frontal
attacker already inside this distance uses its current position as the endpoint
and waits for the full duration. An attacker already behind the guard is rejected.
The attack must still be incoming, inside its command window, and must not have
already damaged Player. Acceptance reserves this outcome, subject to interruption
and path validity, rather than requiring Player to catch an actual collider later.

The original Skill animation keeps running through AnimDriver's request-scoped
`TryBeginSkillApproach`. It gives up root motion and adjusts positive playback speed
only when the remaining charge segment would otherwise end too early. It keeps
the authored playback speed (including speeds below or above 1x) when the remaining
window fits the approach duration; it only slows playback to fit a shorter window.
Continue Skill restores that original speed after the approach. It retains
the cast-point/timeline so ordinary payload/cost/cooldown settlement happens once.
An already released hitbox execution stops immediately; a matching later execution
is stopped during `Bind`, before it can damage anything. No other request receives
this suppression, and neither Player nor Ally gains general invincibility.

The approach motor interpolates the attacker from its accepted position to the
fixed endpoint. Its duration and the charge animation use the caster's actor clock
(World Slow unless exempt, plus global HitLag/pause). Guard animation/recoil still
use the defender's clock. Camera blends retain their unscaled clock. The motor
checks world collision, NavMesh and floor support each step; external displacement,
guard movement, death/down, control loss, cinematic, disable or reset cancels it.
An accepted attack stays suppressed after cancellation; it never resumes damage or
awards a later timed success. A pending unreleased cast uses the existing Blocked
cancellation cost policy; already committed costs are not refunded or repeated.

At the deadline, the guard must have arrived and still own Begin/Loop. The attack
releases its movement scope, stops the original skill request, then invokes the
existing knockback/Impact/HitLag/VFX once. It never parks a charging actor at the
endpoint to wait for a late warp. Failed arrival cancels. The ordinary no-contact
guard timeout is suspended only while the timed approach owns the session.

## Shared runtime flow

Defender recoil is authored per incoming **Skill > Defensive Parry > Defender Recoil
(Player and Ally)**: `slideDistance` (default 1.5 m; zero disables movement) and
`slideSeconds` (default 0.35 s; positive). Self guard, Ally guard and both Cooperative
guards snapshot these values when accepted, so changes during a block affect only
subsequent guards. Normal Ally Parry still moves the Player by the Ally's actual
collision-limited displacement. Enemy `knockbackDistance`/`knockbackSeconds` remain
separate. Actor-profile recoil fields have been removed; recoil is authored only
on the incoming skill. Existing skills without these fields use the defaults above.

Validation (2026-10-07): required Assembly-CSharp check passed with 0 errors /
110 warnings; Unity recompilation passed. All 7
`DefensiveParryPlayerRecoilRunnerTests` Edit Mode cases passed, covering per-guard
snapshots, settings copy/validation, movement, walls, NavMesh limits and cleanup.
The four enabled Parry skill assets loaded 1.5 m / 0.35 s through AssetDatabase.
Full Play Mode combat/animation was not replayed in this settings-ownership change;
movement checks above ran in Edit Mode. Console still reports the previously
documented AutodeskInteractive shadergraph import error.

`SkillDefinition.defensiveParry` selects an attack profile. `DefensiveParryAttack`
subscribes to actual casts and binds caster, life generation and request ID to the
released hitbox execution. `InterruptionCommandController` selects an active member
from its own `FieldAllyManager.RegisteredMembers`, in party-role order, using the
loaded `CharacterStats.defensiveParry` profile. If none can reserve a safe landing,
`TrySelectDefensiveParryDefender` uses `Player.DefensiveParry.CanBeginSelf`. There is no enemy-to-ally setup
reference required in a scene. `defensiveParryEnabled` is the Player feature switch.
Rejected opted-in casts never fall through to the legacy Player interruption.

### Player CommanParry gesture

Normal Ally Parry impact also slides the protected Player with the Ally. Each frame
uses the Ally's actual planar displacement after its recoil sweep/NavMesh limits;
the Player's CharacterMovementMotor applies its own collisions and NavMesh boundary
checks. A wall can stop the Player earlier. No movement is added if the Ally is
blocked. Self guard and Cooperative Parry keep their existing recoil without this
extra follow movement. During the recoil, separate Move/Rotate and movement-suspension
tokens prevent input/overlap separation from fighting the slide. They are released
at recoil completion or cancellation; Player death, recycling, knockback or a new
Player guard also ends the follow movement.

Validation (2026-09-30): required build passed with 0 errors / 93 warnings
(`../BuildArtifacts/PlayerBlockRecoilBuild.log`); Unity compiled runtime and Editor
sources successfully. `DefensiveParryPlayerRecoilRunnerTests` passed 5/5, covering
open-ground displacement, a blocking wall, NavMesh edge, missing NavMesh and token
cleanup/self-guard exclusion. Live RectorDefensiveParry testing accepted a normal
Ally Parry and observed Impact: both Player and Ally moved -1.500 m along Z; Player
settled +0.065 m vertically on the sampled surface. After recovery CanMove/CanRotate
were true and control flags were None. The live probe used the real request API,
not keyboard input; Cooperative Parry and every terrain layout were not replayed.

`CharacterAnimProfileSO.commanParry` is an optional full-body action-layer ClipTransition.
After a normal Ally Parry request is accepted (including approach setup), the same
call starts `Player.AnimDriver.TryPlayCommanParry()`. Before starting the gesture
and its rotation lock, the Player root
faces the accepted attack's caster on the XZ plane. Rejected requests do not turn
the Player; a coincident planar target preserves the current facing. Player and
Ally start in the same frame; neither waits for the other's animation. The gesture
uses the Brain's separate full-body action layer with a fixed mask. Completion at
the transition's End Time, or interruption, fades that layer while preserving its
full-body pose. The upper-body mask stays fixed for shooting/reloading. It plays once and fades
back to locomotion/held fire. During playback it acquires a StateHub token blocking
walking and rotation. Completion, interruption, disable or destruction releases only
its own token, preserving locks from other systems. It does not reserve a skill.
Missing clips or locked animation states do not
cancel the accepted Ally Parry. Self guard and Cooperative Parry keep the Player's
guard animation and do not play this command gesture. Exclusive animations clear
the action layer as usual. Roma's production animation profile uses
`Assets/Animation/Ch_Roma_Anim/Roma_CommanParry.fbx` for testing.

Validation (2026-09-30): assembly build passed with 0 errors / 93 warnings
(`../BuildArtifacts/CommanBlockBuild.log`), and Unity compiled successfully.
Unity Test Runner Edit Mode: `CommanParryRunnerTests` passed 6/6 (0.76 s), covering
immediate start/completion, full-body mask and restoration, missing clips,
self-guard priority, Roma assignment, and lock cleanup on completion/disable while
preserving another owner's lock. Live RectorDefensiveParry probing confirmed an
accepted request with Ally in Begin, Player playing Roma_CommanParry at normalized
time 0, and CanMove/CanRotate both false in the same frame. After natural completion
both returned true and ActiveControlBlockFlags was None. The probe called the real
request API; physical keyboard input and every character combination were not tested.

Facing validation (2026-09-30): required assembly build passed with 0 errors /
93 warnings (`../BuildArtifacts/CommanBlockFacingBuild.log`); Unity compilation
completed without source errors. `CommanParryRunnerTests` passed 6/6 after the
Edit Mode fixture explicitly initialized StateHub before admission queries.
In the live RectorDefensiveParry scene, a Player starting at yaw 90 degrees faced
the caster with 0-degree error on an accepted request, stayed upright, played
Roma_CommanParry and had CanMove/CanRotate false. A rejected TargetWindowClosed
request changed rotation by 0 degrees. These checks used the real request API;
physical keyboard input and other character combinations were not retested.
Console still reported the existing URP AutodeskInteractive shadergraph load
error and a TimeSlowManager cleanup error on leaving Play Mode; these remain
outside the facing change.

Historical presentation before targeted offers (superseded 2026-10-23):
ready and unavailable cues used separate prefabs on `DefensiveParryReadyCue`:
`cuePrefab` is the gold `ParryReadyFlare`; `unavailableCuePrefab` is a smaller,
dim blue cross flare, matching the approved reference. Its asset retains the
legacy `ParryUnavailableRing` name to preserve references, but no longer draws a ring.
The blue flare uses `unavailableScreenSize` (fraction of screen height, default 0.55)
and `unavailableBrightness` (default 0.25), preserving the ready flare's aspect ratio.
Both production Player/Combat_System and Player.Test bind the two prefabs.
Each unavailable-to-ready transition restarts the gold entry flash; remaining
ready does not repeat it. The existing ready sound still plays at most once per
attack window, and unavailable warnings remain silent. Cached instances swap
without leaving both symbols visible. A missing unavailable prefab hides the
warning rather than displaying an ambiguous gold flare.

Validated 2026-10-07: default assembly build passed (0 errors, 110 warnings);
all 8 `ParryReadyCueTests` Edit Mode tests passed. In the Rector test scene,
reserving defenders changed a visible ready flare to the stationary unavailable
warning; releasing reservations restarted the gold appearance and hid the warning.
Evidence: `../BuildArtifacts/BlockCueRuntime.txt` and the Unity-rendered visual
comparison `../BuildArtifacts/BlockCueStates.png`. Full combat regression and
physical keyboard input were not rerun for this presentation-only change.
The subsequent blue-flare revision passed the same 8 Edit Mode tests and the
assembly build (0 errors, 110 warnings). Its shader compiled without errors and
was rendered in Unity: `../BuildArtifacts/BlockCueBlueStates.png`. Play Mode was
not repeated after this color/shape/size revision; the transition logic is unchanged.

The bright ready flare and input use the same readiness query on the Player's
targeted offers. There is no command-range cap. Height difference remains at most
1 m, with world LOS, NavMesh, placement and reservation checks. Selection does not
spend resources or reserve the ally; acceptance repeats
the checks and takes actor/landing reservations for the companion. Self guard takes
the Player reservation and control tokens, faces the attacker and stays in place;
it does not teleport or fade. A bright flare means input is
available, not guaranteed interception. No key prompt or dim warning is displayed.
`TrySelectDefensiveParryThreat` retains its public signature but now returns only
ready targeted offers, using the same selector as the command and cue.

Defensive Parry does not require Player aiming. The Enemy must lock that Player
in its cast request. The command reads only offers addressed to that Player and
keeps the selected ready attack for the same window. On reselection, Contact uses
estimated contact time; Timed/Cooperative use authored approach duration adjusted
by attacker clock. Arrival order breaks ties. Contact requires the incoming lane;
Timed/Cooperative use their own safe approach checks. Each candidate still needs
an available defender and safe placement.
The ready cue calls this same selector; an offscreen threat remains blockable although
its world-space flare is hidden. Legacy interruption targeting is unchanged.

Ready cue recovery (2026-09-30): the cue resolves the current `Camera.main` each
frame, falling back to the active GameplayCameraController camera if no main camera
exists. Re-enabling the component rebinds its Player context and resets presentation.
Missing instances are recreated; a disabled renderer or missing instance material
is restored from the authored root renderer. The cue does not enable its own disabled
component or change camera masks. Offscreen behavior is unchanged.
`PresentationStatus` exposes the current presentation result. Enable `logPresentation`
on DefensiveParryReadyCue to log status/readiness transitions, including MissingCamera,
MissingPrefab, Offscreen, CameraExcludesLayer and MissingRendererOrMaterial. Logging
is off by default. `Visible` describes the submitted cue, not a pixel visibility test.
The `ParryReadyCue.Tests` Edit Mode assembly covers camera replacement, re-enable,
renderer/material recovery, destroyed instances, invalid prefabs and log deduplication.
Validation for this change: the required assembly build passed with 0 errors and
93 warnings; Unity recompile reported no errors. After the initial Editor timeout,
Unity Test Runner Edit Mode was rerun on 2026-09-30: all six ParryReadyCueTests
passed (0 failed, 0 skipped; 0.30 seconds). Post-change gameplay/rendering remains
unverified; these tests validate presentation state and recovery, not rendered pixels.

`GuardSetting.readyCue` plays `RB_Project_BlockOpen_SFX` through the Sfx mix when
the actionable flare becomes visible. Offscreen flares are silent; unavailable
blue flares are no longer shown. The local cue remembers the last announced caster/request/life so it
does not repeat every frame or when the same selected attack flickers with readiness
or camera visibility; a new request or newly selected attack can announce again.

For Contact mode, before a hitbox is active, the threat predictor estimates the lane with half-width 1.5 m,
forward reach 2.3 m and speed 8 m/s. Active hitbox bounds and measured forward speed
replace those estimates when available; Player collider extents expand the lane.
This predicts a straight charge, not future steering or a guaranteed collision.
These estimates select a threat; they do not decide the timed impact moment.

Companion placement additionally requires a non-trigger world surface within 0.2 m
of the resolved NavMesh point, with an upward normal of at least 0.5. Character
colliders do not count as ground. The same pose validator runs again before the
fade-out warp commits, so a removed floor cannot leave the defender on stale NavMesh.
This is a landing support check, not a guarantee for platforms removed after arrival.
Begin samples only normalized 0.55 to 0.65 of the production Aires clip and Loop
holds 0.65, avoiding its airborne approach animation.

Both receivers use `FieldAllyMember.TryBeginTransientExecution(owner, false, false)`.
The shared scope owns suspension/restoration of AI, agent, movement and Rigidbody.
It grants neither invincibility nor collision exclusion. Chain, Helper and Combo
continue using their existing defaults and cannot claim a reserved defender.
`CharacteContext.FieldAllyMember` resolves this shared reference across prefab layouts.
The shared `DefensiveParryController` resolves `CharacteContext`; Player self guard
also holds an owner-scoped Move/Rotate/Shoot/Skill token and suspends its movement
module, including overlap separation. Cleanup restores the captured movement state
and releases only its own token. Player uses its normal time-domain exemption.
Self recoil snapshots the Player's active CharacterController footprint, falling
back to the authored body only when no controller exists. This avoids treating an
animated model capsule dipping through the floor as a wall blocking every slide.
The final displacement goes through `CharacterController.Move`, so the vertical
motor cannot overwrite a raw Transform movement on the following frame. Companion
actors without a controller retain the existing NavMesh-constrained transform path.

## Physical contact fallback, animation and reactions

- Snapshot a landing point 0.8–2.5 m ahead of Player, preserving up to 4.2 m approach
  clearance. Do not chase Player after acceptance. Recheck the point when hidden.
- Fade out 0.04 s, warp, fade in 0.08 s through `ctx.Visibility`. Begin runs during
  departure, but contact cannot succeed until arrival.
- One Parry animation request owns Begin → held-pose Loop → Impact → Exit. Frontal
  contact during Begin after arrival jumps directly to Impact. Aires skill payloads never execute.
- Swept contact tests the active charge volume before target damage iteration.
  World-space hitbox bounds are projected separately onto the guard's forward,
  lateral and vertical axes. A long hitbox does not expand lateral/vertical reach
  using its forward depth; wide or tall shallow hitboxes retain their own reach.
  Rector's 2.166667 s clip charges through normalized 0–0.62; only hitbox steps 0/1
  intercept. The following strike is excluded. Rear/lateral misses do not succeed.
- The ready guard must contact the charge before Player. The guard sweep returns a
  frame fraction and compares it with a relative sweep against Player's eligible
  collider bounds, including Player movement. Player-first contact rejects the
  guard even if its callback runs first. When a frontal hitbox opens on both a
  ready self guard and the Player at sweep fraction zero, the self guard wins
  even if the Player's hurtbox extends ahead of it at point-blank range. An Ally
  guard must still be ahead of the Player to win that tie. A previous applied
  hit always takes precedence.
  Bounds are a conservative ordering veto, not a new source of damage; ordinary
  hitbox contacts still decide damage. Rotating/animated collider shapes use their
  current bounds, rather than an exact continuous shape simulation.
- Applied damage is remembered for the victim's life within the caster/request
  execution, including damage before a command or during warp departure. That
  Player cannot later block the same request. A missed guard releases Aires and
  its camera/reservations, but leaves the enemy cast and subsequent hitboxes running.
  There is no HP rollback, extra invulnerability, cost refund or cross-attack veto.
- Success synchronously stops every hitbox for that execution and cancels playback
  and planar root motion through AnimDriver, before knockback starts. Keep already
  paid costs and cooldowns; no refund, duplicate payment or damage rollback.
- Rector uses its existing knockback motor: 2 m / 0.4 s away from Aires, force-replace,
  MiniStun reaction. Its collision mask includes the authored world layers.
- Aires slides up to 1.5 m / 0.35 s. The accepted placement footprint supplies the
  sweep geometry, including production animated trigger colliders. Recoil bones do
  not resize the sweep; solid Player/world geometry and NavMesh constrain motion.
  Close starts may leave no safe recoil distance. Translation root motion stays off.
- HitLag and impact VFX happen once. Each actor releases its own reaction independently.
  Timeout at 2 s is a miss, not a success. Death, down, control loss, cinematic,
  disable, reset, feature disable and character replacement release ownership.

Guard timeout and recoil use the defender's actor clock, matching Parry animation:
`WorldDeltaTime` when `ctx.UsesWorldSlow`, otherwise `Time.deltaTime`. The shared
knockback motor uses the same rule for displacement and reaction recovery. World
Slow therefore stretches the movement and animation together; Player and temporary
world-slow exemptions retain normal actor speed. Global HitLag still composes through
`GlobalTimeScaleManager`, and global pause holds both clocks. These durations do not
use `WorldTime`, which advances independently of HitLag. Warp fades keep their
existing presentation timing.

`Accepted`, `Arrived`, `Impacted`, and `Finished(controller, impactSucceeded)` on the
controller distinguish request acceptance from actual impact. `RequestId` and
`ProtectedPlayer` are valid for the session; legacy command Success still means
accepted. Consumers must not interpret it as blocked damage.

## Authoring

Use `Tools > RB > Defensive Parry > Configure Production Assets` for initial setup.
It binds original Rector Skill 1 and Aires definitions without changing the skill ID,
payload or costs. Attack settings live inside the Skill asset; presentation assets
live in `Assets/Data/DefensiveParry`:

- `Rector_Skill_1.asset > Defensive Parry`: normalized window, allowed hitbox steps, timed approach stand-off,
  knockback distance/time, world mask and threat-prediction width/reach/speed.
  Legacy command range remains serialized but has no effect.
- `GuardSetting.asset`: placement/guard dimensions, timeout,
  slide distance/time, warp fade, impact prefab/lifetime and global HitLag.
- `CharacterStats.animProfile > Parry`: Begin/Impact/Struggle clips, guard pose and phase/fade timing.
- `ParryReadyFlare.prefab`, material and shader: reusable gold prompt presentation.

The shared `Ally_Stryker` and `Ally_Helper` prefabs carry a controller; capability
still comes from the loaded character definition. `Player.prefab` carries the ready
cue and enabled command switch. The existing Rector variant now binds the Rector
stats definition and attack adapter. Runtime production references do not point at
`Assets/Tests/DefensiveParry`. Historical test copies remain only as legacy assets.

Tune ready-light entry/exit on `Player > DefensiveParryReadyCue`: 0.18 s appearance,
0.12 s disappearance, size, offset and brightness. Its fade-out tail cannot extend
eligibility. The billboard is reused without creating a new material every frame.

Author defender tuning on `DefensiveParryActorProfile` through
`CharacterStats.defensiveParry` (Aires uses `GuardSetting.asset`). The Controller's old
serialized tuning fields are hidden compatibility/runtime copies, not Inspector
settings. Existing prefab data and regression overrides retain those fields.
`Settings` exposes the character's profile; no scene-specific binding is required.
Profiles load on character/profile assignment; tune before Play Mode or respawn
the character to reload edits to the same asset during Play Mode.

The SO groups Animation, Placement, Guard, Recoil, Warp presentation, Impact
presentation and Global HitLag. Guard center height defaults to 1.2 m and impact
VFX lifetime to 2 scaled seconds. The current `GuardSetting.asset` uses HitLag
for 0.5 real seconds at time scale 0.1 (10% speed) for the whole world. The
code default duration is 0.06 s; the authored asset overrides it. Set duration
to zero to disable it. An optional curve
maps normalized duration to blend strength (1 = configured slow scale, 0 = normal);
an empty curve uses the global default. It fires once on confirmed impact.

## Production camera

Normal Contact and Timed Approach Parry trigger one decaying camera kick on
successful impact, alongside the existing impact sound, VFX and HitLag. Tune
**Normal Parry Camera Shake** on the defender's `DefensiveParryActorProfile`:
`normalImpactShakeDegrees` (1.2 degrees), `normalImpactShakeSeconds` (0.15 real
seconds), and `normalImpactShakeFrequency` (20 Hz). Zero strength disables it.
The shot snapshots these settings, freezes shake during Pause, and clears it on
end/cancellation or camera takeover. Repeated contact cannot restart it.
Cooperative uses its separate shake settings and does not receive this kick.

Tune **Camera** on `GuardSetting.asset`: enable/disable the shot, position
(2.65, 1.55, -1.91), Euler (-0.35, -35.39, 10.49), FOV 60,
entry 0.16 s, post-impact hold 0.12 s, exit 0.4 s. Normal and Cooperative Parry
shots follow the live Player position through movement/recoil and the return blend.
The heading stays fixed to the accepted guard direction, so Player turning does not
swing the shot. Cooperative framing still retreats enough to fit both defenders;
Ally movement does not replace Player as the camera's anchor. The prototype free-camera
shot also follows Player while blocking and retains its original-pose return behavior.
The 2026-09-29 follow check passed the required build (0 errors, 93 existing warnings)
and 18 Editor camera cases, including live Player translation, fixed heading, return blend,
Cooperative framing and wall filtering. Obstacle tests passed after removing leaked test
fixtures and rerunning with per-test teardown. Reports: workspace
`BuildArtifacts/block-camera-follow-build.log` and `block-camera-follow-tests.txt`.

**Camera Side** supports Right, Left and Auto. The production `GuardSetting.asset`
uses Auto; profiles without the new field retain Right. Right uses the authored
pose, while Left mirrors position X and Euler Y/Z (including the camera roll).
Author the pose on the right, with positive X. For the default pose, Left is
position (-2.65, 1.55, -1.91), Euler (-0.35, 35.39, -10.49).
Auto checks both candidate camera sweeps at shot entry: a clear side wins over
a blocked side; when both are blocked, a clearance-fraction difference above
0.05 prefers the less obstructed side. Otherwise the candidate nearest the live
output camera wins, with Right as the stable tie/fallback. Queries ignore the
Player, current guard and Cooperative participants, retaining world obstacles.
The selected side stays fixed through movement, impact, hold and return. Later
obstructions shorten the existing shot instead of switching sides mid-action.
Cooperative approach and struggle both use that selection and retain the existing
dolly framing for both defenders. Changes to the profile affect the next shot;
the shared profile is never mirrored in place. During a mirrored Cooperative
struggle, the authored Spacebar HUD moves to the upper left to clear the pair and
the lower-left vitals; text/artwork are not flipped. Its original layout returns
on exit, unbind or disable. The HUD queries its own camera owner through
`IsCooperativeParryShotMirrored`; an unrelated shot cannot move it.
Auto's clearance checks cover the existing camera obstacle mask. They do not
score bystander renderer bounds. During parry shots, `ThirdPersonOcclusionFader`
checks companion renderer bounds as well as colliders, so oversized hats at
either camera side fade through `ctx.Visibility` and ZLZ's
`_DitherOcclusionAlpha`. Executing companion guards remain excluded from this
fade through Impact/Exit, even after camera ownership releases. Guard acceptance
clears an existing camera fade immediately, including an ally previously hidden
beside Player; the guard's warp fade remains independent. Current Cooperative
camera participants are also excluded; parked bystanders are not. The camera releases only its own
contribution, preserving gameplay visibility and other occlusion owners.
The legacy prototype free-camera component retains its existing single pose.

`DefensiveParryController` supplies its loaded actor profile on arrival. The camera
copies all settings at shot entry and keeps them through hold/return, so changes
to a shared SO cannot alter an in-flight shot. Camera values are read anew for the
next shot. Disabling Camera suppresses the shot without disabling guard, HitLag or
knockback. Blend/hold timings continue using unscaled time. The camera's old fields
remain hidden for serialized/API compatibility; production shots use the SO.

A `DefensiveParryCameraExtension` blends the existing Cinemachine camera state.
The normal follow rig continues updating underneath, so exit returns to the live
Player-follow position even if Player moved. No separate free camera takes control.
A sphere sweep shortens the shot near walls, ignoring the protected Player's own
controller and child colliders. Walking backwards through the shot therefore does
not push the camera toward the old Player position. The nearest remaining solid
obstacle still shortens the shot, including walls behind Player on the same layer.
This filtering belongs only to the Parry shot; normal follow and aiming masks are
unchanged. Combo focus, cutscenes, NPC presentation
and another active virtual camera take priority; owner-checked cleanup prevents an
old guard ending a newer shot. The legacy `DefensiveParryCameraShot` class remains
for compatibility/tests and is not attached to the upgraded scene.

## Regression scene

### Capturing real-play Parry failures

In a normal gameplay scene, select the live **Player**, find
**InterruptionCommandController > Defensive Parry Diagnostics**, and enable
**Log Defensive Parry**. In `RectorDefensiveParry`, use the **Log Defensive Parry**
toggle in the test panel instead; the harness carries this setting to replacement
Players after Reset. Logging defaults off and does not change eligibility.

Press the normal Parry command when the failure occurs. One attempt snapshot lists
active enemies, current cast/skill/request/window, admission reason and incoming
threat status; each registered companion reports role, busy/reserved/knockback,
animation/life state and readiness or placement/approach rejection. Player fallback
is included. Companion placement snapshots include desired/snapped positions,
stand-ahead settings, body collider/footprint dimensions, world layer mask, NavMesh
snap/footprint-edge failures, physical landing-floor hits and rejected surface normals.
Detailed overlap records identify colliders by name/ID/root/layer and penetration;
the final result compares world penetration against the 0.005 m Parry tolerance.
Actor/reservation overlap is labelled as a score, not a Parry rejection gate.
This trace runs only for command snapshots or Capture Parry State, including ready
placements for comparison; normal readiness polling does not allocate log strings.
The selected guard then logs acceptance, arrival, Impact, timeout,
playback completion/interruption and cleanup. Attack instance ID plus request ID
correlate the command with later events. Events record UTC, frame and scene.

Use **Capture Parry State** in the test panel (or the component context menu) to
record a snapshot without issuing a command. This is useful with Auto Parry,
which waits for a ready receiver and therefore does not issue failed commands.
Ready-cue polling and idle frames do not produce logs.

Filter Console by `[DefensiveParry]`. Logs are also appended to one session file
under `Application.persistentDataPath/Diagnostics/DefensiveParry-<timestamp>-<id>.log`.
Use **Open Parry Log Folder** in the panel or **Open Defensive Parry Log Folder**
in the component context menu. The file survives scene changes and stopping Play;
a new play session gets a new file on its first logged event. File-write failures
warn once and leave Console logging active. Turn logging off after capturing the
case; no automatic retention/deletion is performed. Play Mode checkbox changes
are temporary unless deliberately authored into the scene/prefab before playing.

### Grounded recoil animation

Companion Parry placement now uses the enabled `ctx.cc` locomotion body, as self
guard already does. The production Aires model's `Position` collider is attached
below `root.x` and can dip into the floor during animation; it must not decide
whether a companion can warp onto a clear floor. The accepted locomotion footprint
is also retained for landing revalidation and recoil. Actors without an enabled
CharacterController retain the existing model-collider fallback. NavMesh, physical
floor support, wall checks and the 0.005 m world penetration tolerance still apply;
the fix does not raise the character or loosen collision thresholds.

`CharacterAnimProfileSO.parry.impactStartNormalized` and `impactEndNormalized` select the
part of the impact clip played over the existing `impactSeconds`/slide duration.
Defaults are 0–1 for compatibility. The production Aires profile uses 0.55–0.68 of
`Aires_Parry_Recoil`; the complete source clip contains airborne movements and must
not be sampled in full for a grounded Parry. Begin continues to use its own range.
Adjust the profile in the Inspector and check the supporting foot over the entire
selected interval. The clip import settings are unchanged.

Companion recoil applies its swept, NavMesh-checked position directly while its
autonomy is suspended. It does not call CharacterController.Move a second time,
which can push a warped companion upward when another character is close. Player
self guard still uses its CharacterController to stay in sync with vertical movement.

### Interactive controls

Open `Assets/Tests/DefensiveParry/TestSkill.unity` and enter Play Mode.
The scene starts with a visible, unlocked mouse so the panel is immediately usable.
Press **F1** to switch between test controls and character control. While test
controls are open, the fixture suspends the Player action map and clears movement,
look, fire and aim input; clicking the panel cannot also fire or rotate the camera.
Simulation and the panel's Parry/Auto Parry controls remain active. **Cast Skill / C**
returns to character control only after the cast is accepted. Invalid Skill data
shows its validation reason in the panel and keeps test controls open; a rejected
cast no longer captures the mouse. Reset/Enemy changes reapply the chosen
input mode to the new Player; disabling the fixture restores the input it suspended
and returns cursor ownership to the gameplay camera.
In the Game View test panel, click **Enemy**, select a prefab, then click **Skill**
to select one of its attacks. Both lists can be searched. Light/Heavy combo steps
appear as individual execution Skills; Cast Skill runs that selected Skill through
the external Skill pipeline, not an entire melee combo/input sequence.
Changing Enemy or Skill recreates the actors, clearing previous casts and cooldowns.
**C / Cast Skill** casts the selection, **Space / Parry** uses production Parry
input, **Shift** dashes, and **R / Reset** recreates the trial. Start distances are
1.5/2/4/6/8/10 m. **Auto block when ready** waits for actual command eligibility and
can request again for each distinct Parry Window. **Pause enemy / party AI** resets
the trial when toggled; turn it off to exercise normal actor AI.

The panel shows the selected Skill's saved Parry mode/duration, Window versus Ready,
last Parry/contact results and actor HP. Parry-disabled Skills remain selectable
and are labelled **Parry off**; the fixture never enables Parry or changes timing
on Skill assets. Save changes in the authoring Timeline before testing.

`PartySpawnPoint` uses `DefaultPartySpawnConfig` and the production prefabs/UI/binder.
Scene-local `definitionOverrides` set party index 0 (Player) to **Roma**, with Aires
in the remaining party slots so the companion Parry path stays available;
empty overrides use the saved party normally. They do not rewrite save data.
`CharacterContextPartyLoader.ConfigureRuntimeDefinitionOverride` is applied before
activation and remains authoritative during loader callbacks for that fixture.
Reset calls `DespawnParty`, waits for deferred destruction and spawns through the
same binder again. Only the harness owns manual cast/reset/auto-block controls.

`Tools > RB > Defensive Parry > Create or Upgrade Test Scene` updates the existing
scene in place, preserving arena layout. It refreshes Enemy choices from concrete
prefabs under `Assets/Prefab/GameEnemy` and their animation/loadout Skills, excluding
the shared Base and combo containers. Additional prefab/Skill references can be
added to **Test Enemies** on the scene harness; refresh preserves those additions.
The upgrade saves only the test scene, sets its Roma roster, and does not invoke
production asset configuration or save unrelated assets. Production prefabs, Skills,
input and camera are shared; no stripped test actor copies or direct ally binding are used.
Run **Run Production Smoke Tests**, **Run Contact Order Tests**, and the harness
context menu **Run Play Mode Validation**. Contact-order coverage includes damage
before input, damage during departure, and Player moving in front of an arrived
guard. See `Docs/VALIDATION.md` for results and limitations.

The guard has a configurable half-depth of 0.05 m. This matches its displayed
0.1 m Gizmo thickness and catches the measured physical-contact edge where damage
could arrive a fraction before the old zero-thickness plane. A focused test checks
both contact inside this margin and a genuine remaining gap outside it.

## Optional Parry Impact marker

Each `DefensiveParryWindow` can opt into `useImpactMarker` and an `impactNormalized`
phase-local clip time (the main clip for ordinary skills). The default is off, including for existing assets. Open/Close still
control command eligibility. Impact controls the attacker's animation pose when the
approach reaches its destination; it does not move the command window.

Impact is supported by Timed Approach and Cooperative. Same-phase Impact must be at or after
Close, before normalized time 1, before the next Parry window, and before the
clip's authored animation end. An unreachable/past marker rejects readiness.
Contact uses physical contact and does not accept an enabled Impact marker.
Rush Timed Approach also supports Start → first Loop via `impactPhase`; that
Impact uses Loop time and does not compare its local value with Start Close.

With a marker, the approach motor drives animation time from the accepted pose to
Impact using Animancer `MoveTime`, preserving intervening release/timeline events.
The actor's original playback speed is restored on continuation or cancellation.
The final pose waits for the animation/event update before resolving (up to two
render frames); it cannot overshoot into later hits on a long frame. Cooperative
holds this exact pose while struggling. Without a marker, approach playback and
its timing remain unchanged.

In Animation/VFX Timeline, right-click at the desired main-clip time and choose
**Parry > Impact > Window N > Set Impact Here**. The pink Impact handle is draggable;
its hit area sits above Open/Close so coincident Close/Impact handles can be edited.
**Remove Impact (use default timing)** restores the default behavior. The selected
window's numeric value is also available in **Timed Approach Settings**. All edits
use the Parry draft, Save/Revert and Undo/Redo, including single-window skills.

`DefensiveParryImpactTests` checks exact poses and event preservation at simulated
30/60/144 FPS and a frame longer than the approach. `DefensiveParryTimelineTests`
covers marker persistence, removal, Undo/Redo and validation. In Play Mode select
the Cooperative Rector sample, then invoke **Run Impact Marker Validation
(Cooperative sample)** on the harness. It uses a temporary skill clone to cover
Cooperative success/failure, Timed Interrupt/Continue, default playback, and cancel.
Four additional enemy-loop trials cover success, failure, cancellation and disable,
including pause, fixed request time, no repeated timeline events, no root movement,
wrong-request rejection and temporary animation-state cleanup. Timeline tests also
cover clip Save/Undo/Reload and invalid clip/fade values.

Validation on 2026-09-22: 49 focused Editor cases passed, including impact playback,
Timeline drafts and existing Parry/meter regressions. All 7 Impact Marker Play Mode
trials passed with exact marked poses, one commit/release per cast and cleanup.
`CheckAssemblyBuild.ps1` passed with 0 errors and 93 existing warnings. Logs are in
`P:/Game_RB_Project/BuildArtifacts/block-impact-{editmode,playmode}.txt` and
`block-impact-build.log`. The original unsaved scene was restored after testing.

## Character-owned Parry animation (2026-09-22)

### Aires separate Parry clips (2026-09-28)

Incoming-threat selection keeps the authored threat lane when a hitbox becomes
active and additionally checks that hitbox's actual lateral center and width.
A narrow or offset animation hitbox no longer replaces/shrinks the authored lane.
Player body size/center is resolved through context, preferring its enabled
CharacterController. This only selects a Parry candidate; command windows,
defender readiness, approach validation and actual hit interception still apply.

`InterruptionCommandController.allyParryMinimumDistance` defaults to 1.5 m.
The production `Assets/Prefab/Player/Player.prefab` currently overrides this to
**3 m**. TestSkill spawns that prefab through `DefaultPartySpawnConfig`; editing
the legacy `Assets/Tests/DefensiveParry/Player.Test.prefab` does not configure the
spawned Player. During Play, inspect the active Player's context-resolved
`interruptionCommand` (under Party_System); changing a prefab does not update
an already spawned instance until it is reset or explicitly updated.
Distance is the horizontal gap between the Player and attacker's body colliders,
resolved through their contexts (CharacterController first, then CharacterPositionCollider).
Missing/disabled bodies fall back to the corresponding actor position. Overlapping
bodies count as zero gap. This allows close-range self guard against large bosses
whose collider radii already exceed the old root-distance threshold.
At or inside that body gap, companion selection is
disabled and normal Parry uses the Player if self-guard eligibility passes.
Cooperative Parry is exempt from this distance restriction and retains its
existing Player + Ally eligibility checks. When the pair is ready, the gold
`ParryReadyFlare` adds four short diagonal rays to its long cross, forming an
eight-point star. Solo and substitute guards use the original cross. The ready cue and command use the same
selection rule. Distance is checked when selecting a defender, not after the
enemy has begun its approach, so accepted Blocks continue normally. Set the
Inspector's Ally Parry Minimum Distance to zero to disable this restriction.

Companion guard placement supports `DefensiveParryActorProfile.standSideways`.
The production GuardSetting uses 0.8 m to either side of the Player-to-attacker
heading, preferring the right candidate when otherwise equally safe. Forward
distance is unchanged, and recoil remains parallel to that heading so it passes
beside the player's original position. Both candidates use the existing world,
ground and reservation checks; zero restores centered placement. This applies
to ordinary companion guard placement, not self guard or cooperative pair placement.
Guard hit detection remains based on its actual position and authored width;
check narrow Contact attacks when tuning the offset.

`Aires_AnimProfile.parry` uses `Aires_Parry_Begin`, `Aires_Parry_Loop`,
`Aires_Parry_Impack` (the supplied filename), and `Aires_Parry_Exit`.
Begin and Impact sample the full clip range; their durations and Exit duration
match the authored clips. Loop repeats at its authored speed until impact or exit.
The optional `loopClip` falls back to the held Begin pose when empty; optional
`exitClip` falls back to the existing exit delay. Other character profiles retain
their previous behavior. Cooperative Struggle remains optional and unchanged.
Configure these fields in the character Animation Profile's Parry section.
The gameplay Parry camera starts blending out at 80% of the defender's actual
Impact playback duration, without an additional camera hold. This follows the
animation clock, including slow motion and any minimum impact duration. Exit
also releases the camera if Impact was skipped or the threshold was crossed
between updates. The defender finishes its animations and releases gameplay
reservations normally; final cleanup does not restart the shot.

Parry clip/pose/timing data now lives inline at `CharacterStats.animProfile.parry`.
`CharacterAnimBrain.ParryAnimation` uses the character's normal animation binding,
including overrides; `DefensiveParryController.AnimationSettings` reads that source.
The normal driver entry is `TryBeginParry(requestId)`. Active playback snapshots
its settings, so authoring changes cannot alter an in-progress Parry.

`DefensiveParryActorProfile.IsConfigured` validates gameplay settings only; readiness
also checks the character's Begin/Impact clips. Player fallback guard settings no
longer own clips. Legacy serialized animation references and the explicit legacy
API overload are retained for compatibility, but normal gameplay uses the character
profile. See PREFABS_AND_AUTHORING.md, Parry animation ownership, for migration.

Aires/Roma/Feno/Milano profiles were migrated and all old animation fields compared
equal after the copy. Ownership, overrides, migration Undo/idempotency, grounding and
Parry regressions passed 67 Editor cases. All 7 Impact Marker Play Mode cases passed
with the migrated data. CheckAssemblyBuild.ps1 passed with 0 errors / 93 existing
warnings. Logs: P:/Game_RB_Project/BuildArtifacts/block-animation-profile-build.log,
block-animation-profile-editmode.txt and block-animation-profile-playmode.txt.

## XGRH01 selectable enemy (2026-11-16)

In `Assets/Scenes/TestSkill.unity`, press F1, open the **Parry** tab and choose
**Enemy → XGRH01 — 9 Actions**. The Skill picker offers Action.b.l, Action.b.r
and Action01 through Action07. Choose **XGRH01_Action07** and press **C** or
**Cast skill** to try it. To add another manual test skill, select
**Defensive Parry Test Controls → Defensive Parry Test Harness → Test Enemies**,
expand the XGRH01 entry and append the skill asset to **Skills**.
A 10 m starting distance is useful for viewing this large model.
Action01 has authored weapon hitboxes and Cooperative Parry. Action04 hits
during the forward scythe swing (frames 38–51), and Action05 hits around the
left foot as it lands (frames 49–56). Both use base damage 10. Position the target
in the path of the scythe for Action04 or close to the planted foot for Action05.

Action.b.r and Action.b.l each use their own clip and embedded hitbox payload.
Both swing the scythe bound to Weapon.L, deal 100 base damage, and open and close
their two-shape hitbox at 41.89% and 70.30% of the clip. The two activation zones
have matching dimensions and opposite side offsets.

Action01 runtime repair (2026-11-16): its group uses the authored
`root/c_traj/root.x/spine_01.x/spine_02.x/spine_03.x/shoulder.l/arm_stretch.l/forearm_stretch.l/hand.l/Weapon.L`
anchor. The scene authoring model had this marker, but `XGRH01_TestModel.prefab`
did not. The test model now includes the same local transform; hitbox geometry and
timing remain as authored. Missing this anchor prevented hitbox preparation and
left Cooperative Parry reporting `Waiting for bound hitbox damage snapshot`.
Action01 also had both base damage and damage coefficient at zero; base damage
is now 10 (coefficient remains zero).

Live TestSkill validation at 2.5 m: an unguarded hit reduced Player HP from 900 to
890.566; Cooperative Parry was accepted, failure without meter presses dealt the
same damage, and successful repeated session presses kept HP at 900. These
checks invoked production runtime APIs; physical keyboard input was not replayed.
`DefensiveParryTestSelectionTests` passed 3/3. No project C# changed, so compilation
was not required. Returned to Edit Mode with the scene clean. Probe source/results
are under `P:/Game_RB_Project/BuildArtifacts/XGRH01/`.

The scene-local testEnemies entry points to Assets/Tests/XGRH01/XGRH01_TestEnemy.prefab.
Its system shell is copied from the GRS02 test actor; its own test stats and visual
prefab use XGRH01. The visual captures the scene-authored 19 hit zones and position
collider. The actor's stable LocomotionBody (radius 1.15, height 7, center Y 3.5)
replaces the visual position binding at runtime; all 19 animated hit zones remain.
No production definition, existing enemy choice or authored scene model was replaced.

XGRH01_TestAnimProfile uses a test-only static Idle pose sampled from frame zero
of Walk, because the supplied animation set has no Idle. Replace this placeholder
when a real Idle is available. Test stats use 50000 HP and no equipped weapon;
the scene model's mesh weapon stays visible. Chain Ready uses Stune in the test
profile so incidental player stagger does not request an empty transition.

Validation: no project C# changes, so no assembly build required. Unity EditMode
DefensiveParryTestSelectionTests passed 3/3. Live TestSkill selected XGRH01, spawned
its model/profile, bound LocomotionBody and 19 hit zones, and started/completed all
five action requests. The menu was visually checked. No new runtime exceptions
appeared during these trials. An Editor test-run MCP timeout occurred before the
successful test result; older Console errors remain. Damage, Parry and AI combat
were not authored or validated in that initial setup; Action01 is covered by the
runtime repair above. Returned to Edit Mode.

## SkillActivationZone in TestSkill

Open the F1 controls and open **Skill Zone**, then start the **Rector** or **XGRH_01** zone test.
Selecting an enemy spawns its zone-test prefab 5 m in front of the player and resumes
player control. The enemy runs its Behavior Tree. Companions are paused and excluded
from targeting for this trial. Both zone-test prefabs allow target acquisition without
line of sight because the arena floor can intersect the player's foot-level aim point.
The panel shows the AI target, whether the player is
inside each skill's zone, and the last skill that actually started.
The floor outlines follow the enemy and use the same footprint as the AI check.
Slot 0 is cyan and slot 1 is amber. The HUD uses the same colors and slot numbers.

Walk toward Rector from the front to trigger slot 0. For XGRH_01, approach its front
right for the scythe, or close to its front left for the stomp. From the enemy's
perspective, the rear-left zone triggers XGRH01_Action.b.r (slot 2), and the
rear-right zone triggers XGRH01_Action.b.l (slot 3). Walk into the 4 m wide
front zone extending 6–10 m from the enemy's body edge to trigger the
XGRH01_Action06 projectile (slot 4). Its loadout and Behavior Designer subtree
are named XGRH01_TestUnit under Assets/Tests/SkillActivationZone. R respawns the same
trial. F1 lets you switch enemy or return to the **Parry** tab, restoring the
manual enemy, skill and combat settings.

## XGRH01 Action06 projectile trial

In TestSkill, press **F1**, choose **Enemy → XGRH01 — 9 Actions**, then **Skill → XGRH01_Action06**. Start at 6 m or 10 m. Press **C** to cast and **Space** when the Parry cue appears. The 60 FPS clip opens the command window at frame 87, fires on the forward weapon swing at frame 105 and closes at frame 114. The straight shot uses the speed on the selected skill asset.

Compare an unguarded hit with an Ally guard or Player fallback. At long range the caster can finish the animation before the shot reaches the defender. Successful contact plays one Parry Impact and disperses the incoming shot.

To tune flight time, select the Action06 skill asset and edit **Gameplay & Effects → Projectile Speed (m/s)** before entering Play Mode. The value is sampled at launch. Changing speed leaves the clip's release frame and Parry command window in place.

To test Perfect Dodge, leave Auto Parry off and dash sideways just before the shot reaches the player, or dash forward through it. During dash invincibility, a targeted enemy skill projectile can cross either the moving player's capsule or the position they just vacated. Both trigger the usual Perfect Dodge event and feedback once per shot. A clean miss continues straight. Dashing early enough for invincibility to end before the crossing gives an ordinary miss. A shot absorbed by a barrier or dispersed by Parry cannot trigger a later dodge.

Action06 uses Bullet_GR with a 1.7 m vertical launch offset on the test enemy. The 6 m unguarded trial checks actual HP loss after armor. The 10 m World Slow trial checks contact after the shooter clip ends.

In the Skill Timeline, scrub to the release frame and select the **Cast Point** marker or a **Parry** marker in Projectile mode. Click **Create / Select Launch Position** and drag the marker in Scene view, or enter **Launch position (m)**. The three coordinates are relative to the caster's Cast Origin at release, including its rotation. Choose **Save All Changes** to commit the offset to the projectile payload. To change the release frame, right-click the Parry track at the desired frame and choose **Parry → Projectile → Set Release Here**. The Parry Open and Close frames remain independently editable.

The `ProjectileParryFlightTests` Play Mode fixture checks that a pooled shot spawns within 1 mm of the selected release offset. The late-impact and overlapping-cast cases set the speed on a test copy to 5 m/s so the projectile stays in flight past the clip end. Other cases cover direct damage, Ally guard impact audio and VFX, spread, pool reuse, walls, barriers and cancellation before release. The sideways Dash trials measure actual projectile displacement at 5 and 10 m/s and check HP and Perfect Dodge count. The forward Dash trial checks that the same shot cannot deal damage after a successful dodge.
