# Validation

## Composite execution migration

Run Preview Composite Migration after saving and reloading the migrated skills. It should find zero legacy executions. Compare skill GUIDs, skill IDs, previous payload local file IDs, facing, continuation and placement before/after. Validate Embedded Payloads checks current usage modes including Basic Melee. Existing missing TauntApply / HitStart / HitEnd markers and the retained unused Aires Skill 2 Morph are tracked separately from new errors. Verify cast settlement, gated steps, scheduled releases, helper requests and the Timeline first-hitbox save/undo cycle.

The 2026-11-23 migration wrapped 39 game assets and 9 test assets. All 59 executions use Composite. The 12 Combo containers retain their step references. A second migration found zero candidates. The 8 pre-existing diagnostics on 6 assets matched the pre-migration list by path and error. In Play Mode, Abbygail's Helper command spawned one pickup. Feno's turret spawned once per cast, with zero active barriers before the upgrade and one after it.

## Projectile Designer

Run `ProjectileDesignerTests` in Edit Mode for template geometry, dragging the shared
bend with and without waypoints, Undo/Redo,
preset serialization, target loss and fast curves. Run `ProjectileDesignerPlayModeTests`
in Play Mode for a stationary target, a crossing target, a target inside the spread,
a thin wall, and a gun/skill sharing one pair of presets. The range tests compare
pre-contact Rigidbody positions with the shared evaluator at physics ticks with a
0.05 m tolerance. The gun/skill test uses a temporary gun instance and casts a skill
through the orchestrator. Existing pooling and legacy casting regressions are in
`ProjectileLifecycleSmokeTests` and `SkillCastTransactionSmokeTests`.

Run `ReleaseDesignerEditsStayLocalAcrossReorderUndoSaveAndRevert` and
`ProjectileReleaseCrossDeleteUndoSaveAndReopen` in Edit Mode for release ownership,
shared presets, marker-bound Parry and draft persistence. In Play Mode,
`DesignerFanMatchesAction06Release` casts the production Action06 in TestSkill
and compares the five ground-plane directions, release origin and pre-contact
physics samples with the predicted positions (0.05 m tolerance).
`DesignerLifetimeAndSkillSpeedOnAction06` repeats the cast on a temporary copy
with a 2.4 s lifetime and inherited 15 m/s skill speed, and checks the last expiry.
For the Editor controls, set the Action06 draft to 15 m/s and 5 s, then drag
**Time after release (s)** to 4.9 s. The animation holds its last frame while the
center shot is about 73.5 m from launch. Revert the test draft afterward.

## Timeline Event Details multi-edit

Run the EditMode filters `SelectionDetails`, `BatchCameraShake`, `HitLagBatch`,
`TimelineMultiEvent` and `TimelineBoxSelection`. The Action05 fixture clones the
skill and its payload, binds the XGRH01 model, and compares each of eight effects
at its own event time before and after attachment to Weapon.L. It checks Undo,
Redo and the saved cue poses after reimport. The shared-slot fixture covers
partial reparenting, mixed audio/event dragging and single-axis scale edits.

The PlayMode test `TimelineDraftRuntimeTests.RuntimeSelectionDetailsAction05`
runs the authoring fixture before entering Play Mode. It reloads the saved copy,
samples the eight event poses, fires the bound callbacks and checks each spawned
effect's prefab, position and rotation.

## Timeline Select Skill SO shortcut (2026-11-17)

- Added Select Skill SO at the right end of the Save All toolbar. It selects and
  pings the author's original SkillDefinition, not the temporary Timeline copy.
- Compilation: native Unity Editor compile passed. Default-assembly build and
  gameplay PlayMode tests are not applicable to this Editor-only shortcut.
- Live UI: captured the Hitbox toolbar and clicked the actual button through
  EditorWindow input. Selection resolved to
  Assets/Data/Skills/Enemies/XGRH01/XGRH01_Action03.asset; the Timeline retained
  its source and clean draft. Screenshot: ../BuildArtifacts/SelectSkillSO/toolbar.png.
- Attempted StandardSkillParryDetailsLayoutAndInput through the pipeline runner;
  it did not return a result. Its status remained running although native
  TestRunnerApi.IsRunActive returned false. This automated check is unverified;
  the compilation and direct button check above passed.

## Custom Ally warp disappearance/appearance (2026-11-17)

- Custom substitute warp shares the legacy CharacterVisibilityController path,
  guard-profile fade durations and completion callback. Guard animation begins
  during fade-out; both reserved positions are applied only after disappearance,
  then the Ally fades in. Impact progression waits for arrival. Cooperative and
  self-guard sliding retain their previous behavior.
- Both landings are rechecked after fade-out. Cancellation removes the pending
  warp callback, restores visibility and releases movement/reservation ownership.
  Disabled/missing visibility retains immediate placement as a fallback.
- Compilation: CheckAssemblyBuild.ps1 passed, 0 errors / 110 warnings; Unity
  compiled runtime and Editor sources successfully.
- Automated EditMode: ParryPositionRunnerTests 9/9 and
  DefensiveParryPlayerRecoilRunnerTests 10/10 passed. Automated PlayMode:
  DefensiveParryRangeRuntimeTests 3/3 passed.
- Live custom FX checks passed Timed Approach, Contact, cancellation during
  fade-out, obstruction inserted at the landing during fade-out, cancellation
  during fade-in and disabled-visibility fallback. Probes verified hidden state
  at the original position and at arrival, successful appearance, Player rear
  ordering, cleanup, and no delayed teleport after cancellation.
- Legacy normal warp also passed the same disappearance/appearance checks.
  Contact, Timed Approach, Cooperative, post-arrival cancellation, self fallback
  and invalid-ground regressions passed. Two initial regression commands missed
  the live offer; the cancellation/self cases passed on isolated rerun.
- Evidence is under ../BuildArtifacts/AllyCustomWarpFx/. An initial Contact
  attempt using a mode-switched Action02 had no live offer; the Contact FX check
  passed with the authored Action01 setup. These checks invoke runtime commands
  through MCP; physical keyboard input and visual review of every character's
  materials/effects were not performed. Source skill/prefab assets were not edited.

## Immediate substitute Ally warp to custom position (2026-11-17)

- Contact/Timed Approach substitute Allies now warp to the reserved custom point
  in the accepted command and immediately report arrival/start guarding. A Player
  already behind the Ally retains its position; otherwise it is placed at a safe
  rear landing in the same command. Player facing and non-guard behavior remain.
  Cooperative midpoint sliding and self-guard sliding retain their previous path.
- Warp planning/revalidation checks both landings, physical support and reservations,
  rather than requiring a walkable route. The existing duration still aligns the
  attack impact; the non-Cooperative authoring label is now Impact timing (s).
- Compilation: CheckAssemblyBuild.ps1 passed (0 errors / 110 warnings); native
  Unity compilation passed after correcting a test fixture's reservation owner.
- Automated EditMode: ParryPositionRunnerTests 9/9 and
  DefensiveParryPlayerRecoilRunnerTests 10/10 passed. The new landing regression
  accepts a safe destination behind a route wall and rejects a wall at the landing.
- Automated PlayMode: DefensiveParryRangeRuntimeTests 3/3 passed.
- Live saved Action02 at 6 m, eight angles and 15 FPS: 8/8 successful Parry.
  Every command returned with the Ally already arrived at its exact custom point,
  Player 1.1 m behind along the attack axis, and no Player guard animation.
- Six live temporary-Action01 trials passed: Contact, Timed Approach, Cooperative,
  cancellation after warp/before impact, self fallback and invalid ground. They
  also checked damage protection and cleanup of guards/reservations/protection.
- Evidence: ../BuildArtifacts/AllyCustomWarp/build.log, angles.txt, regression.txt
  and adjacent probes. No skill assets were edited. Native input devices, every
  terrain/skill variant and visual warp-effect tuning were not covered. Returned
  live TestSkill to Action02, starting distance 2.5 m, manual Parry.

## Ally arrives but custom Parry cancels (2026-11-17)

- Reproduced with the saved XGRH01_Action02 at 6 m and 15 FPS. Five of eight
  attack angles accepted an Ally guard but canceled during its slide. The native
  CharacterController sweep reported Player contact despite separated current
  locomotion bodies. Smaller steps and transform synchronization alone did not fix it.
- Approach now uses the movement motor's current-body character query and keeps
  native movement responsible for world collision. Paired slides also interleave
  short swept steps. Diagnostics identify the failed actor and cause.
- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors / 110 warnings;
  Unity compiled runtime, Editor and test sources successfully.
- Automated EditMode: ParryPositionRunnerTests 9/9 and
  DefensiveParryPlayerRecoilRunnerTests 9/9 passed. Added checks cover actual
  character blockers, live pose changes, excluded layers, walls and missing floor.
- Automated PlayMode: DefensiveParryRangeRuntimeTests 3/3 passed.
- Live TestSkill: all eight Action02 attack angles at 15 FPS reached the Ally
  destination and completed Parry successfully, using the saved skill unchanged.
- Six additional live trials passed: Contact, Timed Approach, Cooperative,
  mid-slide cancellation, self fallback and invalid-ground rejection. They checked
  protection and reservation cleanup using temporary Action01 copies; results are
  in ../BuildArtifacts/AllyCustomPosition/results.txt. No new Console errors appeared.
- Evidence: ../BuildArtifacts/ParryInterrupted/build.log, angles-before.txt,
  angles.txt and adjacent replay scripts. These angle trials invoke production
  runtime commands through MCP; physical keyboard input and every skill/terrain
  combination are not covered.

## Substitute Ally position and protected Player ordering (2026-11-17)

- Reproduced with saved `XGRH01_Action02`: at a 6 m caster distance its
  local Z 8.857247 placed the Ally 2.857 m behind the Player. The authored point
  was correct relative to the attacker; no protected-Player ordering rule existed.
- Contact/Timed Approach now place only the guarding Ally at the authored point.
  The Player does not enter a guard animation. If necessary it slides to a safe
  rear position; if already safely behind it retains its approach position.
  Cooperative retains its pair midpoint. Substitute recoil carries both actors.
- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings;
  Unity compiled runtime, Editor and test sources with no errors.
- Automated Unity EditMode: `ParryPositionRunnerTests` 8/8 and
  `DefensiveParryPlayerRecoilRunnerTests` 8/8 passed. Coverage includes directional
  ordering, crossing-path rejection, protection ownership, retained drafts, and
  recoil/token cleanup after the source cast ends.
- Live Play Mode via MCP: Contact, Timed Approach, Cooperative, mid-slide cancel,
  self fallback and invalid-ground rejection passed with temporary Action01 copies.
  Ally-only trials retained the Player's approach position/facing, used no Player
  guard animation, protected both actors, and released reservations/protection.
  Cooperative midpoint matched the authored point; the caster did not move during
  preparation. Crossing routes correctly rejected the Ally and used self fallback.
- Saved Action02 regression at 6 m passed without changing its asset: Ally arrived
  at (-0.581, 0.083, -2.857), Player at (-2.848, 0.083, -3.811). Ally remained at
  least 0.954 m ahead on the original attack axis through recovery; Player guard
  stayed inactive. The lateral offset avoids intersecting the slide paths.
  At 10 m the existing self fallback succeeded. Final reset had no active guards,
  protection, party reservations or placement reservations; no new gameplay errors.
- Evidence: `../BuildArtifacts/AllyCustomPosition/ordering-build.log`,
  `results.txt`, `behind-player-before.txt`, `behind-player.txt` and adjacent probes.
  These live checks are not a native PlayMode Test Runner suite. Arbitrary terrain,
  all skill variants and physical keyboard/controller input were not exhaustively tested.

## Parry distance snapshot false conflict (2026-11-16)

- Reproduced in the open XGRH01_Action01 Timeline: its whole-asset baseline used
  integer `0` for `maxCommandDistance`, while the unchanged source serialized
  float `0.0`. The Parry draft itself had no external conflict.
- Compilation: Unity compiled Editor/test changes with no errors. No default
  Assembly-CSharp sources changed, so its separate build check was not needed.
- Automated EditMode: `ParryPositionRunnerTests` 6/6 passed, including migrated
  zero formatting, retained pending timing/position edits, and rejection of real
  external distance/position changes.
- Live Editor: backed up all open draft snapshots under
  `../BuildArtifacts/TimelineConflict-20261116`, verified Parry values unchanged
  after compilation/tests, rebound the same scene authoring component after the
  test-runner scene reload, then invoked the normal Save All validation/commit.
  Save succeeded, both conflict flags cleared, and `hasUnsavedChanges` became false.
  Preserved max distance 7, local Y -0.367053, local Z 8.841469, yaw 180,
  slide duration 0.22 and impact normalized time 0.26738563.
- Runtime/PlayMode was not rerun: this change only affects Editor snapshot
  comparison. It does not validate whether the user's authored position is a
  safe runtime landing point.

## Custom Parry standing positions (2026-11-16)

- Compilation: `CheckAssemblyBuild.ps1` completed with 0 errors (110 existing
  warnings); Unity also compiled runtime and Editor sources without errors.
- Automated EditMode: `ParryPositionRunnerTests` 5/5,
  `DefensiveParryRangeRunnerTests` 16/16, and
  `TimelineAuthoringRunnerTests.StandardSkillParryDetailsLayoutAndInput` 1/1.
  Coverage includes yaw/meters independent of model scale, deep copy, default-off
  migration, invalid values, disabled-value persistence, Undo/Redo/Revert,
  protection-token ownership and temporary Scene-marker reuse/cleanup. The real
  IMGUI test edits Close time across all three modes, 1920/850 px widths, and
  custom positioning both enabled and disabled. Its initial clipping failure was
  fixed by keeping Open/Close above the expanded custom-position controls.
- Automated PlayMode: `DefensiveParryRangeRuntimeTests` 3/3 passed.
- Runtime through MCP in the existing TestSkill scene: XGRH01 Action01 custom
  Contact, Timed Approach and Cooperative each succeeded. Both defenders arrived
  at their authored midpoint sides; attacker displacement during preparation was
  0; protection and cleanup passed. Additional trials passed invalid ground,
  blocked path, a new obstacle during slide, explicit cancellation, single-player
  fallback, Cooperative failure damage, and disabled/custom-off legacy behavior.
  GRS02 Skill_1 Start-to-Loop custom impact also succeeded with 0 attacker
  preparation displacement. Tests used temporary skill copies, not asset edits.
- Evidence: `../BuildArtifacts/XGRH01/position-build.log`, `position-probe.txt`,
  `position-safety.txt`, `rush-position.txt`, and their adjacent probe scripts.
  No new Console errors were reported during the final checks. Play Mode is
  stopped. Full visual tuning for every skill, arbitrary NavMesh layouts and all
  cross-phase/Continue combinations remains outside this tested matrix.

## Per-window Parry command distance (2026-11-16)

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings. Unity
  also compiled the Editor and test sources successfully.
- Automated EditMode: `DefensiveParryRangeRunnerTests` 16/16 passed, covering
  inclusive distance boundaries, re-entry, per-window values, legacy-field
  independence, draft copying/Undo, invalid values and snapshot migration.
- Automated PlayMode: `DefensiveParryRangeRuntimeTests` 3/3 passed, including
  the new range gate across Contact, Timed Approach and Cooperative, plus existing
  recovery/input regressions. Cooperative range tests isolate the gate; they do
  not replay a complete cooperative struggle. Physical UI/keyboard interaction
  was not replayed.
- Console: PipelineTestRunner logged a status-file sharing violation at run
  completion; returned results still report all 3 PlayMode cases passed. This
  is a test reporting issue, not a source compilation error.

## Timeline preview character switching (2026-11-16)

- Compilation: Unity compiled the changed Editor sources successfully with no
  compile errors. No default `Assembly-CSharp` sources changed.
- Native EditMode Test Runner: `TimelineAuthoringRunnerTests.Timeline.TimelineCharacterPreview*`
  **16/16 passed**. Twelve cases cover Save / Cancel / Discard with visible/hidden
  previews and configured/unconfigured next characters, plus Lock and unrelated
  selections. Existing preview save, retention, clone reuse and production Aires
  sampling checks also passed. Confirmation choices are injected per test window;
  physical modal-button clicks and failed-save UI were not exercised.
- The save-isolation fixture now observes the existing main scene's dirty flag;
  creating an additive scene fails when the native runner owns an unsaved Untitled
  scene. The first broad run also captured a diagnostic MCP timeout during a test;
  the final filtered run above completed without failures.
- PlayMode was not run because the change affects Editor selection and authoring
  only. Updated `ARCHITECTURE/ANIMATION_VFX.md` with the switching workflow.

## Roma player graph asset (2026-11-16)

- Added and saved `Roma_PlayerCombo_Graph.asset`, assigned it to `ChaDef.Roma`,
  and opened it in Combo Designer. Graph validation passes for four actions
  and four left-mouse connections, including Start.
- Direct checks through Unity MCP exercised production `MeleeComboSession`:
  all three transitions advance after completion, early presses are rejected,
  each action stops without a queued choice, and Action4 completes the combo.
  Execution references match the original Roma Test02 Skills. The original
  linear combo and the user's unsaved Timeline draft match their prior snapshots.
- Compilation: not applicable; only serialized assets and documentation changed.
  Native Unity Test Runner / PlayMode animation and physical input were not run:
  the user has a dirty scene and an unsaved Timeline workspace, both preserved.
  Evidence and the pre-assignment CharacterStats backup are under
  `P:/Game_RB_Project/BuildArtifacts/ComboDesigner/Roma/`.

## Aerial Cast unscaled recoil (2026-11-15)

- Compilation: required `CheckAssemblyBuild.ps1` passed with **0 errors / 110
  warnings**. Unity compiled runtime, Editor fixture and test assemblies after
  fixing the fixture's access to the internal trajectory cache through reflection.
- Automated EditMode: `SkillAerialRunnerTests` **23/23 passed**. New cases cover
  0/2/6/12 m aim, rotated trajectories, continuous Impact anchoring, unscaled
  forward follow-through/sideways recoil and supported landing height.
- Automated PlayMode: `AerialRootContinuityTests` **6/6 passed** on the production
  Aires rig in TestSkill. New 2 m and 10 m casts check the actual actor endpoint
  against aim plus the rotated source impact-to-end displacement (0.15 m
  tolerance). Existing Start tracking, Loop height, Cast aim lock and cancellation
  cases also pass.
- Runtime coverage is automated flat-floor gameplay; slope, obstructed recoil and
  standalone Player builds were not re-tested. Existing movement collision and
  vertical landing correction are unchanged. Existing PrefabPalette/PathDr and
  empty asset-path Console errors are unrelated to this change.
- Test evidence and a pre-PlayMode scene copy are under
  `P:/Game_RB_Project/BuildArtifacts/AerialRecoilDistance/`.

## VFX playback visibility in Timeline Preview (2026-11-14)

- Reproduced on the user's Aires melee draft: the GenericBone-follow playback
  clone had 28 particles but lived in TestSkill's main scene; the active Timeline
  stage did not contain it. `SkillVfxAuthoringEntry` now puts new/reused playback
  clones in the authoring entry's scene while retaining their anchor semantics.
- Compilation: Unity compiled successfully; required `CheckAssemblyBuild.ps1`
  passed with **0 errors / 110 warnings**.
- Automated: **6 fixture cases passed** through Unity MCP with setup/cleanup:
  four new CasterRoot/GenericBone x WorldSpace/FollowAnchor cases cover particle
  sampling, cached clone reuse across preview scenes, standalone Visual Preview,
  cleanup and source-prefab byte preservation. Two existing
  `VfxScrubAndPlaybackUseSameEventPose` cases cover world/follow event poses across
  three anchor kinds. Native Test Runner was not started because the user has an
  unsaved Timeline workspace and the existing dirty scene; no scene was saved.
- Live Editor: sampling Aires_Melee_Action1 at normalized time 0.3768198 creates
  28 particles inside the current stage. Scene View capture visibly shows its gold
  VFX beside the character. The user's complete Timeline draft JSON still matches
  the pre-fix snapshot. Existing PrefabPalette Console errors remain unrelated.
  No PlayMode run: the changed block is Editor-only preview code.
- Evidence is under `P:/Game_RB_Project/BuildArtifacts/TimelinePreviewVfx/`.
  Animation VFX architecture documentation was updated.

## Combo Timeline temporary character stage (2026-11-14)

- Compilation: `CheckAssemblyBuild.ps1` passed, **0 errors / 110 warnings**;
  Unity also compiled the Editor sources successfully. The default assembly
  change moves new VFX authoring objects into their owner's scene before Undo
  registration; it is in the existing Editor authoring path.
- Final automated checks: all **4 `TimelineCharacterPreview*` NUnit fixture
  methods passed**, invoked directly through Unity MCP with normal fixture
  setup/cleanup. They cover unpacking nested prefabs, material isolation, Save of
  timing/VFX/new embedded hitbox payloads, byte-identical character/VFX prefab and
  material assets, a clean main scene, pending timing and VFX surviving breadcrumb
  exit/reopen, Save while hidden, resource cleanup, target isolation, clone reuse,
  and sampling the production Aires rig.
- The earlier Unity Test Runner pass exposed issues subsequently fixed. A final
  native runner pass is **not complete**: its setup asks to save the existing dirty
  TestSkill scene, and automatic approval review rejected saving that scene.
  The direct fixture run preserved it. A temporary scene copy matched the saved
  scene byte-for-byte, but the dirty flag was left for the user to resolve.
- Live Editor: Combo Designer's open Aires draft opened `Aires_Skill_2` on
  `Aires (Timeline Preview)` in a `TimelineCharacterPreviewStage`, with no Prefab
  Stage. The character prefab and graph draft matched their pre-open snapshots.
  Both the preview binding and graph draft survived an explicit script/domain
  reload. Scene View rendering shows the cloned rig. No PlayMode run: gameplay
  execution is unchanged. Interactive Cancel and Editor restart/crash recovery
  were not tested; the temporary stage is not persistent recovery storage.
- Console retained the existing third-party PrefabPalette initialization errors
  and one capture-tool output-path validation error; none came from the preview
  implementation. Fixture results and comparison snapshots are under
  `P:/Game_RB_Project/BuildArtifacts/TimelinePreview/`. Authoring docs updated.

## Combo Designer manual reroute points (2026-11-14)

- Compilation: required `CheckAssemblyBuild.ps1` passed with 0 errors / 110
  warnings after adding serialized `ComboGraphEdge.reroutePoints`. Unity also
  compiled the Editor C# and imported USS successfully. Existing obsolete API,
  third-party dependency/PrefabPalette, and passive serialization warnings remain.
- EditMode: `GraphDesigner` **36/36 passed** (18 cases plus wrappers). New coverage
  includes ordered curve anchors, route Undo/Redo, reset, source isolation,
  serialization, and legacy open-draft snapshot compatibility while still
  rejecting external route edits. Attached panel events at 1050x600, 1440x900 and
  1920x1080 exercise double-click insertion, move preview/commit, Escape, ordered
  insertion on a later segment, point-only deletion, Undo/Redo and read-only mode.
- No gameplay/PlayMode rerun: the new field stores authoring coordinates only;
  execution and input routing were not changed. Physical mouse/visual acceptance
  is not covered by these synthetic panel-event tests.
- The user's open Aires draft retains its authoring data (the added route arrays
  initialize empty). Temporary probe assets/windows were removed. Backups and
  scoped results are under `BuildArtifacts/ComboDesigner/` outside Assets.
  Authoring documentation was updated.

## Combo Designer drag and missing connections fix (2026-11-14)

- Root cause observed in the open Aires window: pan and zoom were NaN after
  framing before the first UI Toolkit layout. Node data and all seven edges were
  intact. Framing now defers to valid geometry and preserves a finite transform.
- Compilation: Unity compiled the Editor changes with no errors; Console was
  empty of errors after the scoped test run. No default-assembly changes, so
  `CheckAssemblyBuild.ps1` was not applicable.
- EditMode: `GraphDesigner` filter **24/24 passed** (12 cases plus wrappers).
  Covers framing before layout, completing the frame on first valid geometry,
  finite connection coordinates, drag/Undo, zoom, connection gestures, and
  middle-button panning over a connection label without clicking it, at all
  three supported test sizes. Shown test windows now close in `finally`, before
  fixture teardown destroys their objects, to prevent orphan native windows.
- Live Editor probe: Aires has finite pan/zoom, seven connection curves and
  generated canvas geometry (275 triangles). The open draft matches its
  pre-fix JSON backup exactly; only the user's graph window remains loaded.
- Physical mouse and visual acceptance are still unverified because another
  foreground game obscures desktop capture. No PlayMode rerun for this
  Editor-only fix; gameplay was not changed. System authoring docs updated.

## Combo Designer UI Toolkit replacement (2026-11-14)

- Compilation: Unity compiled the new Editor-only C#, UXML and USS with no
  errors. No default-assembly source changed in this UI replacement, so the
  default-assembly build script was not applicable to this increment.
- EditMode: final `MeleeSkillIntegrationTests` **96/96 passed**, including eleven
  Designer cases and their existing reflection wrappers. The
  Listen/focus-loss contract uses real Input System events:
  held keys do not bind, fresh presses do, Escape cancels and focus loss disposes.
  Designer tests cover atomic node+edge creation, conflict rejection, alternate
  buttons/ID preservation, Undo/Redo, incident-edge deletion, cycles/unreachable
  layout, curve picking, Save/reload, and device-independent physical paths.
  Attached-window UI event tests at 1050x600, 1440x900 and 1920x1080 validate
  panel sizes, cursor-anchored zoom, node drag preview/commit, Escape cancellation,
  one-step Undo, and output-port drag destination selection.
- PlayMode: `ComboGraphPlayModeTests` **4/4 passed** on the production Aires rig;
  existing `PlayerNormalAttackTests.ClicksAdvanceCombo` **1/1 passed**.
- The original open graph draft matched its pre-edit JSON backup after restoring
  the UI window during initial replacement and after subsequent domain reloads.
  Its source graph was not overwritten. The user's existing Timeline draft was
  not opened/switched during this change. Active scene was clean before runners.
- Physical mouse/gamepad and full visual acceptance remain unverified: the
  desktop capture was obscured by another foreground game. Full Timeline
  handoff was not exercised against the user's unsaved Timeline session.
  No standalone player build. Working evidence/backups live outside Assets at
  `P:/Game_RB_Project/BuildArtifacts/ComboDesigner/`.
- Console after PlayMode also reported an unrelated PrefabPalette tool-path
  initialization error during overlay teardown; its stack is outside Combo Designer.

## Live Timeline VFX edits (2026-11-13)

- Compilation: required `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings.
  Unity imported and compiled the default, Editor and test sources successfully.
- Automated EditMode: `LiveVfxPreviewTests` **6/6 passed**, covering Local/World
  particle placement at event pose, clone reuse, child/Shape/color changes,
  deterministic seeds, duplicate/unrelated notifications, unaffected sibling
  cues and actual ObjectChangeEvents through Inspector-style Undo/Redo.
  Existing anchor-edit tests **8/8 passed** (4 cases plus test-assembly wrappers),
  covering main/cutscene and paused/playing clocks and draft preservation.
- Editor production-asset probe: `Flash 11.prefab`, isolated preview scene,
  cue age 0.06 s. 60 placement updates reused the clone: mean 0.040 ms,
  maximum 0.726 ms. 10 particle-content rebuilds averaged 3.955 ms. Cue age
  stayed 0.06 s; the probe and preview scene were disposed. These timings cover
  entry invalidation/simulation, not full Editor rendering or a large VFX scene.
- No gameplay PlayMode run: this change is Editor-only preview behavior.
  No manual mouse-drag acceptance check; automated edit notifications exercised
  the live update path. Architecture/authoring behavior is documented in
  `ARCHITECTURE/ANIMATION_VFX.md`.

## Aires replacement FBX migration (2026-11-12)

- Rebound all six old clip references in three melee execution assets and
  `Aires_Skill_2` to the three replacement FBXs. Preserved melee cuts and tuning;
  split aerial cuts and rescaled Cast timing as documented in `SKILL_SYSTEM.md`.
- Compilation: Unity compiled the updated import-test fixture successfully;
  `scriptCompilationFailed=false`, no Console errors. No default-assembly source
  changed, so `CheckAssemblyBuild.ps1` was not applicable.
- Automated Unity Test Runner: umbrella import EditMode 5/5; melee integration
  EditMode 60/60 (including wrappers); aerial production-rig PlayMode 4/4.
- Live TestSkill/Aires: correct three clips, five damage events (8 each), no
  final-action repeat or ammo cost, restart and interrupt cleanup passed.
  Actor height 0.065–2.492 m; landed at 0.065 m with skeleton root Y=0.
  The reused historical probe initially expected four hits; the before snapshot
  confirms current user authoring already has five windows (2/2/1). Corrected
  only that probe expectation and reran successfully.
- Live aerial Cast ran through normalized 0.99379 over 1.069 s; nearest sampled
  impact error 0.0372 m, landed at 0.065 m, skeleton Y=0, gravity restored.
- Serialized asset/prefab/scene/controller/timeline scan found no remaining old
  FBX GUID references. Source FBXs and archived files were not changed. Play Mode
  stopped afterward. Before snapshots and runtime probes/results are under
  `P:/Game_RB_Project/BuildArtifacts/AiresAnimationMigration/`.
- No standalone Player build or manual visual review. Temporary large-target
  melee probe checks damage execution, not final hitbox reach/balance.

## Aires melee umbrella blend-shape binding (2026-11-11)

- Fixed missing constant `Umballa.001` / `blendShape.Off` bindings in imported
  melee Actions 1/2. The source preview mesh was closed (100), but the production
  model started open (0). An Editor postprocessor now preserves the source default
  when this binding is absent; existing animated umbrella curves take precedence.
- Compilation: Unity compiled the Editor postprocessor and test assembly without
  errors. No default `Assembly-CSharp` sources changed, so its build check was not
  applicable. Adding the postprocessor triggered Unity's model dependency reimport;
  unrelated source models reported existing zero-frame-rate import warnings.
- Automated Test Runner: `AiresUmbrellaAnimationImportTests` EditMode **5/5 passed**:
  Actions 1/2 close the production prefab and Idle reopens it; Skill Start, Loop
  and Cast retain their authored umbrella motion.
- Preservation: all **8,803** existing curves across both melee FBXs retained their
  key values, times, tangents and weights. Clip GUID/file IDs and lengths were
  unchanged, including the user's current Action 1/2 cuts (0–44 and 46–134).
- Runtime: in TestSkill Play Mode on the production Aires player, all **68**
  sampled Action 1/2 weights were 100. The three-action combo returned to Idle at
  0, restarting closed it to 100 again, and cancellation returned to Locomotion/0
  after its existing transition (about 0.735 s). Play Mode was stopped afterward.
  Initial probes assumed cancellation reopened within 0.5 s; the final probe
  waits for the transition rather than changing gameplay cancellation behavior.
- Source FBXs, prefab defaults, gameplay code and clip ranges were not edited.
  Updated `SYSTEMS/MELEE_COMBO.md`. Evidence, before snapshots and runtime probe:
  `P:/Game_RB_Project/BuildArtifacts/AiresUmbrellaBinding/`. No standalone build run.

## Aires revised FBX timing alignment (2026-11-11)

- Compared the previous 231-frame take with the revised 270-frame source using
  11 body bones and root curves. Melee Actions 1/2 retain their timing; the changed
  segment is aerial Cast. Expanded that subclip from 195–231 to 195–270 and
  rescaled Impact/cast point 0.5 -> 0.24 and Cast turn end 0.2 -> 0.096, preserving
  source frame 213 contact and the 0.12-second turn preparation. Existing user
  edits to melee hitboxes, chain/dash/Parry and approach settings were preserved.
- Compilation: asset/importer edits only, no project C# sources changed; the
  assembly build check was not applicable. In-memory probes compiled successfully.
- Automated Test Runner: AerialRootContinuityTests PlayMode **4/4 passed**.
- Additional production-rig runtime probe observed Cast through normalized
  0.9933 over 1.252 seconds; closest sampled Impact error was 0.070 m. The actor
  landed at Y 0.065, skeleton root returned to local Y 0, and gravity was restored.
  Melee probe also passed all three Actions, four damage windows, final-step
  non-repeat, normal landing, restart and interruption cleanup.
- Asset validation: combo and aerial execution passed. The temporary historical
  FBX used for comparison was removed; the source FBX was not modified.
  Updated `SYSTEMS/SKILL_SYSTEM.md`. Evidence and probes are under
  `P:/Game_RB_Project/BuildArtifacts/AiresMeleeRetime/`. No standalone build run.

## Aires three-action Light melee authoring (2026-11-11)

- Compilation: no default-assembly, Editor or asmdef sources changed; the assembly
  build check was not applicable. Unity was not compiling after asset creation.
  Authoring and runtime probe code compiled in memory through Unity MCP.
- Automated Unity Test Runner: MeleeSkillIntegrationTests filter **60/60 passed**
  (30 direct cases plus their regression-runner wrappers); PlayMode
  PlayerNormalAttackTests.ClicksAdvanceCombo **1/1 passed**.
- Runtime through Unity MCP in TestSkill with the production Aires player:
  correct imported clips played in order 1/2/3, each completed before chaining,
  and all three moved the actual skeleton. A temporary trigger target received
  four damage events of 8 each. An extra final-action press did not repeat Action 3;
  ammo stayed unchanged. Actor Y ranged 0.065–2.492 m, returned to 0.065 m, and the
  skeleton root returned to local Y 0. Restart began at Action 1; interruption
  cleared queued playback and subsequent damage. Play Mode was stopped afterward.
- Asset validation: ValidateMelee passed. Original source ranges and FBX importer
  settings were retained. Light profile binding changed; Heavy/fallback remained.
  Preview poses were sampled and baked on the production model for visual review.
- Limits: hit timing/volume and damage are initial tuning. The damage probe kept a
  large temporary trigger near the actor; it verifies event/payload execution, not
  final reach balance against moving enemies. No standalone Player build was run.
  Console contained an earlier unrelated projectile/Stagger status-animation error
  (null ClipTransition clip); no new melee error was observed.
- Evidence and reproducible outside-Assets probes:
  `P:/Game_RB_Project/BuildArtifacts/AiresMelee/`. Authoring is documented in
  `SYSTEMS/MELEE_COMBO.md`.

## Aires live aim during Start (2026-11-11)

- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors / 110 warnings in
  10.91 s; native Unity compilation completed without errors.
- Production-rig PlayMode: **4/4 passed**. The added Start test changes aim after
  skill acceptance, checks gradual rotation while still in Start, checks Move/Shoot
  remain blocked, pauses during takeoff and verifies yaw holds, then confirms the
  actor enters Loop facing the new aim. Existing hover-height, Cast-lock and cleanup
  tests also passed. No additional jump-height or root-motion offset was introduced.
- EditMode aerial trajectory/action admission tests: **19/19 passed**.
- Updated skill and animation-ownership docs. Test records and backups are under
  `P:/Game_RB_Project/BuildArtifacts/AerialStartTurn/`. No standalone build was run.


## Aires smoothed aiming and Cast facing (2026-11-11)

- Compilation: required `CheckAssemblyBuild.ps1` passed with 0 errors / 110
  warnings in 56.57 seconds. Native pipeline recompile completed with no errors.
- Automated PlayMode with the production Aires rig: **3/3 passed** in 14.23 s.
  The added turn regression checks a 90-degree aim change does not snap within a
  frame, the body converges, Pause holds yaw, pressing Cast does not snap facing,
  and later aim changes cannot redirect Cast/recoil. Existing skeleton-height and
  cancellation cleanup regressions also passed.
- Automated EditMode: aerial trajectory/action tests **19/19**, WeaponAim tests
  **6/6**. The authored Aires Skill 2 asset validates with 0.16-second damping,
  720 deg/s max turn speed and Cast turn end at normalized 0.2.
- Tests ran through the installed Unity Pipeline CLI because Unity MCP was not
  available. No standalone Player build or subjective manual animation review was
  performed. Upper-body yaw lead is bounded by the existing bone profile; the
  automated turn assertions measure actor orientation rather than visual style.
- Updated `SYSTEMS/SKILL_SYSTEM.md` and `ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.
  Evidence and source backups: `P:/Game_RB_Project/BuildArtifacts/AerialTurn/`.


## Aires Start-to-Loop height regression (2026-11-11)

- Reproduced in live TestSkill/Aires: controller height stayed at 3.711 m while
  skeleton root local Y blended from about 0.007 to 3.690284 m, putting its world
  height at 7.401 m. This corrects the earlier validation gap: controller-position
  probes alone did not detect the visible mesh jump.
- Final fix changes only Keep Original Position Y on the FBX Loop/Cast entries.
  The experimental shared-driver change was insufficient and was fully removed.
- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings, 22.36 s;
  Unity compiled the new Editor fixture and PlayMode bridge without errors.
- Automated production-rig PlayMode: `AerialRootContinuityTests` **2/2 passed**
  (6.50 s). Tests check skeleton height through the Start/Loop blend and 24 hover
  frames, stable controller height, movement/shoot admission, early Cast completion,
  cancellation and release of gravity/root-motion ownership. Before the import fix,
  both cases failed on 1.40-2.38 m skeleton offsets during the blend.
- Live final recheck: hover height 3.717 m, zero controller drift, maximum skeleton root Y offset 0.00654 m in Loop and 0.02379 m in Cast. Automatic Cast completed and released gravity/root motion. The probe samples controller and skeleton independently through Loop
  and automatic Cast. Before/after probe records and original importer settings
  are in `P:/Game_RB_Project/BuildArtifacts/AerialWarpFix/`.
- No standalone build was tested. The existing PrefabPalette/PathDr and empty
  asset-path errors predate this change. Updated skill import-authoring documentation.


## TestSkill Player picker (2026-11-11)

- Compilation: required `CheckAssemblyBuild.ps1` passed with 0 errors / 110
  warnings in 19.21 seconds; Unity compiled the runtime, Editor and test assembly.
- Automated EditMode: `TestPlayerSelectionTests` **3/3 passed**, covering the
  Aires/Feno/Roma catalog, duplicate filtering, invalid index/definition rejection,
  selection preservation on rejection and returning to Scene default.
- Live Play Mode: switched Aires -> Feno -> Roma -> Scene default -> Aires.
  Each previous actor was destroyed; all four party members respawned, selected
  model and skill slots matched, and the weapon/animation brain resolved. Menu
  input stayed suspended and closing F1 restored active Player input each time.
- Reset retained Aires; its Active aerial skill started. Switching to Roma during
  aerial Loop destroyed the old actor, cleared its ground marker (count 0) and
  left the new actor with gravity enabled. The real Game view picker was captured.
- These are live integration probes, not an automated PlayMode suite. No Player
  build or gamepad navigation test was run. Existing PrefabPalette/PathDr and empty
  asset-path Console errors predate this work; no new error appeared during switching.
- Saved only the three scene-local Player choices in TestSkill; Play Mode selections
  do not persist to saved roster/assets. The authored default remains Scene default.
  Updated `SYSTEMS/DEFENSIVE_PARRY_TEST.md` with usage and the spawn overload.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TestPlayerPicker/` contains the compile
log, original sources/scene, live results and the Player picker screenshot.


## Aires aerial shoot and aimed dive (2026-11-11)

- Compilation: required `CheckAssemblyBuild.ps1` passed with **0 errors / 110
  warnings** in 22.95 seconds. Native Unity compilation also completed with
  `scriptCompilationFailed=false`, including the Editor Inspector and test bridge.
- Automated EditMode: **88/88 passed**: `SkillAerialRunnerTests` 19,
  `WeaponAimTests` 6, `TargetRushRunnerTests` 52, `StateHubControlTests` 11.
  New cases cover aimed strike/recoil in four directions, zero-distance finite
  output, permitted Loop controls, blocked conflicts and stun/pause admission.
- Automated PlayMode regression: `TargetRushRuntimeTests` **56/56 passed** in
  57.51 seconds. This is existing Target Rush coverage, not an automated aerial
  integration suite; the aerial integration checks below used live Editor probes.
- Live production Player/Aires in TestSkill: Start raised the root to about 3.7 m;
  the 3-second hover timed out into Cast and the source recoil returned to ground.
  The final early-recast run moved 2.185 m while hovering and fired 12 normal gun
  shots. Recast retained request ID 1 and reached within 0.00435 m of the aimed XZ
  before retreat. This is a measured sampled pass, not a universal error bound.
- Live Pause: zero positional drift during a 0.5-second pause, recast rejected
  while paused, Loop retained. Cancellation then cleared the aerial state and
  gravity token; actor landed and Move/Shoot admission recovered.
- Live invalid-aim and wall-obstruction runs entered hover but never Cast, then
  ended safely on timeout. Disabling/re-enabling Brain during Loop released gravity
  and restored grounded control. Aim marker and actual hover pose were captured.
- Asset validation passed, Loop Time is enabled, and Aires Active points at
  `Aires_Skill_2`. No dive damage is configured. TestSkill was restored in Edit
  Mode with `isDirty=false`; scene/player test mutations were not saved.
- Console retains pre-existing PrefabPalette/PathDr and empty asset-path errors,
  plus intentional StateHub fault-injection logs. No compilation error remains.
  No standalone Player build, manual gamepad test, all-map slope/obstacle sweep,
  or Ally/AI aerial support validation was performed.

Evidence: `P:/Game_RB_Project/BuildArtifacts/AiresSkill2/` contains live probe
records, automated job results, the hover capture and original asset backups.
Authoring/ownership docs: `SYSTEMS/SKILL_SYSTEM.md` and
`ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.


## TimeScale Toolbar preserves Parry HitLag (2026-11-08)

- Reproduced Forced Override at 1.0 overwriting a live GuardSetting HitLag
  request at 0.1 on toolbar repaint, even while the Editor was paused and the
  request remained pending. The toolbar now yields to active HitLag and pause
  ownership through `GameplayTimeScaleToolbarBridge`, retaining its debug speed.
- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors / 110 warnings.
  Unity compiled the runtime query, Editor bridge, toolbar assembly and tests
  without compilation errors.
- Automated EditMode: `TimeScaleToolbarTests` **7/7 passed**, covering forced
  and passive sync, preservation of selected speed/preferences, overlapping pause
  tokens, pause release during HitLag, pending requests at scale 1, reset/release,
  and querying ownership without creating a manager.
- Automated PlayMode with Forced Override enabled at 1.0: **3/3 passed**,
  `PlayerNormalAttackTests.HitLagRequiresSuccessfulDamageOncePerActivation`,
  `HitLagKeepsCameraShakeRealTime`, and `PlayerParryWindowSuccess`.
- Live TestSkill GRS02 Skill_2 auto-parry with Forced Override enabled: one
  successful parry, 21 Editor-update samples during HitLag, minimum scale 0.1,
  zero overwritten samples, then scale 1. The sampled active interval was
  approximately 0.436 s (sampling starts after impact, not at request creation).
  The authoring scene was returned to GameSetup in Edit Mode, toolbar Forced
  Override restored to off and debug speed to 1; no production asset was saved.
- Exiting the original MapRun session before compilation logged separate
  Projectile collision-cleanup, disposed BehaviorDesigner/Entities world and
  transform-parent assertion errors. These teardown paths were not changed;
  this fix and the focused tests do not validate those issues or a Player build.
- Updated the HitLag section in `SYSTEMS/SKILL_SYSTEM.md`.

## Same-frame VFX follow after melee approach (2026-11-07)

- Fixed only the initial Follow alignment defect described below. After applying
  late approach movement, the actor resamples its active VFX followers, including
  newly enabled pooled instances. Cue timing and all authored Follow settings,
  including Action 3's stationary sword effects, were retained.
- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings. Unity
  runtime, Editor fixtures and test bridges compiled without errors.
- Automated PlayMode: **26/26 passed** (MeleeApproach 20/20 and VfxLifecyclePlayModeTests
  6/6). The production-combo regression checks the rendered-frame anchor position
  through all four Actions on two passes, requires actual Assist displacement,
  and includes new/reused VFX. The lifecycle regression checks actor ownership,
  nested anchors, disable/re-enable, stationary effects, and pool reuse as World
  Space without a stale follow binding.
- Automated EditMode: VfxLifecycleTests **11/11 passed**.
- Live TestSkill, Roma against GRS02 at 60 Hz: repeated close, 6 m approach and
  no-Assist trials with the current authored combo. All four Actions and all 35
  effects were observed in each trial. Maximum measured Follow error was
  **0.000000 m** in all three, compared with 0.114906 m before this fix. The
  approach trial retained 2.22738 m of extra movement over 24 observed frames;
  alignment was not obtained by disabling Assist. The 29 stationary effects
  retained zero world-transform drift; the other 6 followed. Runtime settings
  were restored after the probe and the Editor returned to its original stopped
  state. No production asset was saved.
- Updated `ARCHITECTURE/ANIMATION_VFX.md`. Evidence, tests and build log:
  `P:/Game_RB_Project/BuildArtifacts/RomaVfxMovementFix/`.

## Roma combo VFX versus melee approach investigation (2026-11-07)

- Investigation only: no runtime source, production cue, particle prefab or
  Follow setting changed. `AgentScripts/RomaVfxMovementProbe.cs` runs outside
  Assets using runtime config copies and restores player settings/position,
  harness state, target invincibility and capture timing afterward.
- Live TestSkill/Roma/GRS02 at 60 Hz, all four Actions: compared point-blank
  (0.83 m between roots), approach (6 m), and the same approach with extra slide
  disabled. Each trial observed all 35 authored effects: 6 follow, 29 stationary.
  Action breakdown (follow/stationary): 1 = 2/2, 2 = 2/10, 3 = 0/12, 4 = 2/5.
- All three Action 3 sword trails (cue indices 1, 3, 5) have
  `parentToAnchor=false`, so remaining at spawn is their configured behavior.
  They use GenericBone `root/c_traj`. Sword-trail particle simulation is Local,
  so World simulation is not the explanation for these stationary trails.
- A separate Follow defect was reproduced on initial spawn frames. In the 6 m
  trial, Action 1 frame 4 had 0.114906 m positional error; Assist consumed
  0.11491 m in that frame. Action 4 frame 203 had 0.007955 m error in both
  assisted trials. Each was correct on the immediately following frame.
  The no-Assist trial had zero Follow error. Existing stationary effects had
  zero world-transform drift in every trial, as configured.
- The movement assist and bone follower both use LateUpdate with execution
  order 0. VFX is configured from its current anchor during event dispatch;
  late assistance can then move the anchor after the new effect sampled it.
  Follow synchronization needs to include that final same-frame displacement.
  This investigation did not change event timing or automatically enable Follow
  on world-space impacts/ground effects.
- No Assembly build or Test Runner run was needed for this read-only runtime
  investigation. Existing Console entries about missing status-effect animation
  clips predate the probe. Evidence is in
  `P:/Game_RB_Project/BuildArtifacts/RomaVfxMovement/summary.txt` and `trace.csv`.

## VFX event selects its placement pivot (2026-11-07)

- Compilation: Unity MCP recompile completed with no errors; final Console error
  query returned zero. Only Editor code and its test bridge changed, so the
  default-assembly CheckAssemblyBuild check was not required.
- Automated EditMode: `VfxPivotSelection` **17/17 passed** (eight parameterized/
  synchronous cases through both fixture and bridge, plus one UI coroutine).
  Covers Main/Cutscene/Combo/Rush ownership, inactive slots, one/many/no effects,
  prefab placement, non-VFX event indexing, missing slots, multi-selection,
  delayed Hierarchy notifications, draft preservation, Rush All View, and actual
  marker mouse-down/drag/release without losing Timeline focus.
  `TimelineAuthoringRunnerTests.TimelineMultiEventSelectionAndDrag` **1/1 passed**.
- Editor check: the existing Roma Action 2 selected event resolved to the authored
  `CFXR4 Sword Trail PLAIN (180 Spiral)` placement through the new selection path.
  The existing draft matched its pre-change JSON snapshot after the tests and
  after rebinding the reloaded Roma target. Runtime/PlayMode tests were not run;
  this change only affects Editor selection.
- Test Runner saved/reloaded the open TestSkill scene during the run (its initial
  dirty flag became clean and its disk timestamp changed). The runner uses
  `SaveCurrentModifiedScenesIfUserWantsTo`; no scene save was issued through eval.
  Its reload invalidated scene instance IDs, so the Timeline target and selected
  event were rebound to Roma and the corresponding placement was selected.
  The pre-run window/draft snapshots and source-file backups are under
  `P:/Game_RB_Project/BuildArtifacts/TimelineVfxPivotSelection/`.
  Native computer-use access was denied, so there was no separate screenshot
  inspection; UI event assertions and live selection were checked through MCP.

## Combo Stop Distance controls native Root Motion (2026-11-07)

- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings.
  Unity compiled the runtime, Editor tooltip, and PlayMode bridge without errors.
- Automated PlayMode: final `MeleeApproach` category **19/19 passed**. Includes
  all four production Actions at point-blank and approach distances; per-Action
  stops with empty slide windows/zero allowance; nested body and controller
  targets; airborne stopping; preserving vertical/retreating travel; shortening
  diagonal inward travel without sideways deflection; close target crossing;
  target loss/interruption; existing Assist, facing and collision behavior.
  The four Stop Distance cases also passed a final rerun after adding a live
  first-Action assertion against sideways jumps over 0.2 m per 60 Hz frame.
- Automated EditMode: `RootMotionCollisionTests` **32/32 passed**.
- Broader PlayMode suite: **73/82 passed** before the final diagonal-path
  refinement. HoldingFireBeforeAimShootsAfterCombo passed its isolated rerun
  (it also passed the initial broad run). Eight remaining failures concern
  existing authoring expectations: two Rector/Roma tests require the former
  Action 1 display name, three airborne tests require the former collision-ignore
  setting, and three return-to-Idle tests fail on current raw Test02 clips. No
  production animation assets or their settings were changed for this fix.
  The runner now always tears down its fixture after a nested coroutine failure,
  avoiding leaked actors influencing later tests. Assist tests use runtime config
  copies instead of assuming that the user's Timeline values remain at defaults.
- Live PlayMode: TestSkill, Roma versus GRS02, body gap 0.03 m, all four Actions,
  authored settings and actual Root Motion at 60 Hz. Action 1's peak planar step
  fell from 0.96025 m to 0.12600 m; maximum yaw was 0 degrees. Across all four
  Actions maximum yaw fell from 177.76 to 7.82 degrees. The selected target was
  temporarily invincible to isolate movement. Runtime copies/settings were
  restored, Console contained no errors after the final run, and Roma was left
  beside GRS02 in Play Mode. Authored retreat/sideways motion is still allowed;
  this is not a global animation speed cap. Already-closer starts are not pushed
  backward to the configured stop distance.
- Docs updated: `SYSTEMS/MELEE_COMBO.md` and `ARCHITECTURE/ANIMATION_VFX.md`.
  The project-wide metadata checker inspected 34,360 files and reported 64 errors
  and 13 warnings, including missing scripts in existing third-party demo scenes;
  it is not a clean repository-wide audit. The new test partial's `.meta` was
  generated by Unity and imported successfully. Unrelated demo/reference cleanup
  was not performed. See `project-check.json` for the checker's capped report.
  Evidence: `P:/Game_RB_Project/BuildArtifacts/RomaPointBlankFix/` (build log,
  test results, per-frame CSV and live summary). Original reproduction remains
  in `P:/Game_RB_Project/BuildArtifacts/RomaPointBlankProbe/`.

## Add Hit always creates editable geometry (2026-11-03)

- Compilation: Unity compiled the changed Editor sources and test bridge with
  no errors. Console inspection found no new errors. No default Assembly-CSharp
  source changed, so CheckAssemblyBuild was not required.
- Automated EditMode: AddHit **12/12**, FirstHitbox **17/17**, HitCopy **11/11**;
  **40/40 total executions passed**. AddHit covers an existing selected group,
  no selected group, repeated additions, independent default Capsules, preserving
  unused groups on the first window, selection and expanded GROUP/SHAPE panels,
  overlap rejection without mutation, shared-timing payloads, one-step Undo/Redo,
  Save/reopen, and two actual toolbar clicks. Updated the old shared-timing test
  that intentionally expected the other payload to receive an unassigned Hit.
- Live Editor: Roma Action2's four existing Hits, Hitbox/Timeline draft JSON and
  source asset JSON matched the pre-test snapshots. The detached scene target was
  rebound without replacing the draft. The active scene remained clean; no
  production skill or scene was saved as part of validation.
- Runtime: this changes Editor authoring only. Saved groups, shape data and
  references were verified by reopening assets in EditMode; no new PlayMode
  run, manual combat tuning or standalone build was performed.
- Updated ARCHITECTURE/ANIMATION_VFX.md. Test and live-state results are under
  `P:/Game_RB_Project/BuildArtifacts/AddHitGroups/`.

## Independent Hit copy in Timeline (2026-11-03)

- Compilation: native Unity compiled the Editor feature and test bridge with
  no errors. This task changes only Editor/test sources, so the default
  Assembly-CSharp build check does not apply.
- New EditMode coverage: **11/11 passed** (five cases directly and through the
  runner bridge, plus an actual IMGUI button test). Covers complete Hit settings,
  multiple assigned groups, Follow/Bone, independent shapes and curves,
  shared-timing payload copies, duration in seconds across clips, VFX references
  restored through persistent IDs, clipboard snapshots after source disposal,
  unique repeated pastes, stale menus, overlap/out-of-range rejection, one-step
  Undo/Redo, Save All and reopening serialized data. Shared-timing clipboard
  paste is rejected without mutation; Copy as New Hit handles that case.
- EditMode regressions: HitboxGroupClipboard **11/11**, FirstHitbox **17/17**.
  Total for the three final filters: **39/39 executions**, with no failed tests.
- Live state: the user's Roma Action2 Hitbox draft, Timeline draft and source
  asset JSON remained identical to the pre-test snapshots, with two Hits and
  no pending changes. The test runner detached the scene target; the existing
  draft was rebound to Roma. The active scene remained clean and was not saved.
  A Unity Editor screen capture (`HitCopy/timeline.png` below) confirms all three
  new buttons are visible in the existing HIT details panel without overlap.
- Runtime: no runtime code or production assets changed. This task validates
  authoring and saved data; no new PlayMode run, manual combat tuning or player
  build was performed. Earlier first-Hitbox runtime checks below are separate.
- Updated ARCHITECTURE/ANIMATION_VFX.md. Full test results are under
  `P:/Game_RB_Project/BuildArtifacts/HitCopy/`.

## Create the first Hitbox from Timeline (2026-11-03)

- Compilation: Unity compiled the Editor sources and test bridge with no errors.
  No default Assembly-CSharp source changed in this task, so CheckAssemblyBuild
  was not required. No runtime schema, prefab or production skill was changed.
- Feature tests: **17/17 EditMode executions passed** (eight fixture cases both
  directly and through the runner bridge, plus one actual IMGUI button test).
  Covers empty creation, first Hit on an existing empty payload, group/shape
  selection, one-step Undo/Redo, Save/reopen and Save Undo/Redo, no sub-assets
  before Save, full/Hitbox-only Revert, VFX and callback preservation, invalid
  saves, external conflicts, incompatible payload rejection, Composite conversion
  and append, and ownership by the selected combo execution skill only.
- Broader Hitbox filter: **146/151 passed**. Four existing-fixture failures remain
  outside the changed behavior: DuplicateHitRefusesNoSpaceOrIncompleteTimingWithoutChangingDraft
  assumes an overlapping AddWindow is accepted (the existing guard rejects it);
  RealCharacterLayoutsResolveAndValidate encounters an empty execution skill on
  Enemy_Base; TimelineHidesEmptyOptionalRowsAndKeepsUnmatchedEvents and
  TimelineParryRowFollowsDraftAndRectorComboKeepsRequiredRows expect older lane
  lists without current AudioCue/Dash rows. These tests/data were not changed.
  The fifth failure was a tool timeout log injected during the running test;
  RushAllHitboxDragSavesPayloadAndNeverWritesPrefixMarkers passed **2/2** on a
  quiet rerun. Avoid eval calls while the runner owns the main-thread gate.
- The broad Commit filter passed **44/46**. Its two unrelated MapSystem failures
  (FirstStartWarpFailureCommitsNoRoom and RepeatedInteractionsNeverCommitTheRunTwice)
  are unexpected error logs from failed warp/missing SaveManager fixtures.
  Their implementation and fixtures were not modified.
- Automated PlayMode regression: SavedDraftRunsThroughRuntimeBinderAndPresenter
  and HitboxDamagesOnlyInHit each passed **1/1**. These cover the shared saved
  draft/runtime event path and hitbox damage timing, not manual tuning of the
  new default Capsule against Roma's attack animation.
- Live authoring smoke check: the currently selected Roma Test02 Action2, which
  had no payload, created a draft with one group and one shape; the source JSON
  remained identical. The probe was discarded and the previously clean TestSkill
  scene reloaded to remove authoring-preview dirtiness. The Timeline was rebound
  to Roma, with no pending draft and no scene save. The IMGUI test covers the
  empty-state button; no separate desktop screenshot was obtained.
- Updated ARCHITECTURE/ANIMATION_VFX.md. Full results are under
  `P:/Game_RB_Project/BuildArtifacts/FirstHitbox/`; counts across filters overlap.

## Timeline duplicate-code cleanup and complete cue revert (2026-11-02)

- Shared runtime-safe cue cloning/conversion, cue-index arithmetic, alias-safe
  Skill/Cutscene adapter loading, saved-source lookup and Combo edit guards.
  No serialized fields, asset GUIDs, public APIs or runtime event dispatch were
  removed or renamed. Updated ARCHITECTURE/ANIMATION_VFX.md with ownership rules
  and the reviewed lifecycle paths that intentionally remain separate.
- Before the production fix, the new Revert regression failed **1/1**: saved
  Camera Shake Strength **2.5** became **0**. Artifact: `before.xml` below.
  Revert now copies all shake values and owns a separate curve. Another new
  case covers Cutscene reorder retaining the adapter's cue list.
- Compilation: native Unity **6000.3.25f1** compiled runtime, Editor and test
  assemblies successfully. Required `CheckAssemblyBuild.ps1` passed with
  **0 errors / 111 warnings** (9m 0.90s, cold external artifact directory; 973
  default-assembly source files). Warnings include package assembly-version
  conflicts and existing source warnings; none name the new cue utilities or
  changed adapter/conversion files. Build artifacts remain outside Assets.
- Automated EditMode: **300/300 passed**, 227.20 seconds:
  TimelineAuthoringRunnerTests **245/245**, TargetRushRunnerTests **52/52**,
  AnimationVfxSourceSelectionTests **3/3**. New coverage checks complete cue
  conversion (including curve keys/weights/tangents/wraps and independent copies),
  forward/backward/no-op/invalid reorder, duplicate cue indices, owner-specific
  null removal, inactive-slot reorder/remove/Undo/Redo, retained unrelated timing
  and End Event, source isolation, and Cutscene adapter self-list copying.
- Automated PlayMode: **7/7 passed**, 6.29 seconds:
  TimelineDraftRuntimeTests **2/2**, VfxLifecyclePlayModeTests **5/5**. Covers saved
  drafts through the actual runtime binder/presenter, production effects, shake
  on successful spawn, lifetime, pause/world slow, scene cleanup and reuse.
- Editor/runtime checks use temporary test assets and programmatic IMGUI input
  from the existing suite, including dragging, clipboard, source switches,
  Save/Revert, Undo/Redo and preview transport. No physical-input or visual
  screenshot acceptance, standalone player build or manual encounter is claimed.
  The configured Unity MCP endpoint was unavailable (connection refused), so
  validation used hidden Unity batch Test Runner processes. This project had no
  running Editor at the start; other open projects were left alone.
- PlayMode cleanup reset three head-vector shader properties on six production
  materials. Restored only those test-generated changes to the verified clean
  pre-test revision. No scene, prefab, data, material, package or project-setting
  content change remains, and temporary Timeline test folders were cleaned up.
- Logs/results: `P:/Game_RB_Project/BuildArtifacts/TimelineCleanup/` contains
  `before.xml`, `editmode.xml`, `playmode.xml`, their Unity logs, and `assembly.log`.
  Native runs contain existing package/reference warnings and an Editor shutdown
  PlayableGraph warning; they are not claimed to be warning-free. No C# compile
  errors or exception headlines appeared in the final PlayMode log.

## Knockback faces the attack source during melee (2026-11-01)

- `KnockbackData` now retains an optional attack origin, supplied by the factory
  and `FromOrigin`. The motor faces that position when accepting a hit, with
  opposite-planar-push fallback for missing/invalid/coincident origins. Contact
  points, displacement, duration and interruption behavior remain independent.
- Compilation: required `CheckAssemblyBuild.ps1` passed with **0 errors / 110
  existing warnings** (45.99 s). Log:
  `P:/Game_RB_Project/BuildArtifacts/KnockbackFacing-build.log`.
  Native Unity runtime, Editor and PlayMode test compilation also passed.
- Automated EditMode: `CharacterMovementIntegrationTests` **29/29 passed**.
  Eight new cases cover root/nested motors, normal/force-replace entry points,
  side/rear/center contacts, explicit push direction independent of source,
  missing/invalid/coincident origins and a valid source at world zero.
- Automated PlayMode: `RectorHeavyKnockbackDuringRomaHitOne` **2/2 passed**
  (front and lateral offset). The production Player loads Roma; Rector.Test uses
  its existing Rector profile and Heavy combo. Actual animated hitbox contact
  damages Roma during Action 1 and triggers the authored 7 m / 1 s knockback.
  Tests assert immediate source-facing within 0.1 degrees, no rotation overwrite
  during displacement, melee/playback interruption, queued hit 2 cancellation,
  completed displacement and a fresh restart at hit 1. No attack asset was tuned.
- Initial fixture positions let the attack overshoot or miss; the final spacing
  permits real contact without injecting damage or forcing the hit callback.
  This is automated runtime coverage, not a manual full-encounter playthrough.
  Updated SYSTEMS/MELEE_COMBO.md; no prefab/scene reference changes were needed.

## Planar character blocking and GRS02 actor-root body (2026-11-01)

This supersedes collision ignore as the Roma Action 3 lift fix. Player.prefab and
GRS02_Skill1_Test.prefab opt into CharacterMovementMotor's planar character
contacts. Roma's three Light execution Skills and GRS02 Skill 2 disable Ignore
Character Collision During Root Motion. GRS02 binds its new actor-root
LocomotionBody outside the model; animated hit-zone references are retained.
The root-motion driver's Player push mask now feeds the shared motor, which clips
the source's advance to the recipient's actual world-constrained travel.

- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors / 110 existing warnings;
  log: `P:/Game_RB_Project/BuildArtifacts/PlanarCharacterCollision-build.log`.
  Native Unity compilation passed for runtime, Editor and PlayMode sources.
- Automated EditMode: 65/65 executions passed: PlanarCharacterCollisionTests
  12/12, RootMotionCollisionTests 32/32 (16 direct plus 16 runner-bridge cases),
  CharacterMovementIntegrationTests 21/21. New coverage includes root/nested
  controllers, body sweeps, character blocking without lift, push-mask filtering,
  recipient wall blocking, a wall before the recipient, vertical separation,
  starting overlap, preserved authored Y motion and stable model-body binding.
- Automated PlayMode: 21/21 passed: MeleeCollision 3/3, RomaAirborne 3/3 and
  PlayerParryWindow 15/15. The real-player fixture checks Action 3 with GRS02
  Skill 2, both with and without a wall behind Roma, retaining the airborne pose,
  horizontal body blocking and no extra root height. The optional collision-ignore
  path remains covered on cloned data. The old manual-separation fixture was
  updated to overlap the actual movement controller rather than the animated body.
- Live runtime inspection in TestSkill: Player and GRS02 both enable planar
  collision. GRS02 resolves CharacterPositionCollider to actor-root LocomotionBody;
  the old model CharacterPosition collider is disabled. Head and torso hit-zone
  triggers remain enabled. Console reported no errors. TestSkill remained clean;
  Play Mode was stopped after inspection. No full manual encounter playthrough.
- Updated SYSTEMS/MELEE_COMBO.md, PREFABS_AND_AUTHORING.md and
  ARCHITECTURE/CHARACTER_CONTEXT.md. The feature is opt-in on the movement motor;
  other prefab movement modes and unrelated asset tuning are retained.

## Melee collision policy and Roma airborne overlap (2026-11-01)

Basic Melee now applies the execution Skill's root-motion policy, including
`IgnoreCharacterCollisionDuringRootMotion`. PlayerMovementCC's manual separation
query honours CharacterController.excludeLayers, preventing it from adding a push
while the same character body is excluded from controller movement. World
collision, the animation's vertical motion and melee target-facing remain intact.

- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors / 110 existing warnings.
  Unity compilation also passed, including the new Editor fixture and PlayMode
  bridge; Console reported no errors before the tests.
- Automated PlayMode: 19/19 passed. Three MeleeCollision cases verify enabled and
  disabled settings with real controller movement, enemy blocking, wall/floor
  blocking, manual separation, preserved pre-existing masks, completion,
  interruption and a later Action with the opposite setting. The real-prefab
  RomaAirborneMeleeIgnoresGrs02Body case checks GRS02 Skill 2 overlaps Roma's
  controller during Action 3, without Parry input or extra root height, while the
  airborne pose is retained. Existing PlayerParryWindow regressions passed 15/15.
- Automated EditMode: RootMotionCollisionTests passed 32/32 executions (16 direct
  cases plus the same 16 through AnimationTransitionRegressionRunnerTests).
- Runtime scope: the new PlayMode fixture uses the production Player/Roma and
  GRS02 test prefabs and the existing Skill 2 clip. It enables player movement and
  gravity, clones only the combo/profile/execution data, and isolates Action 3.
  This is an automated overlap reproduction, not a full manual encounter replay.
- Updated SYSTEMS/MELEE_COMBO.md. No production asset tuning or prefab edits were
  required. TestSkill was clean before the test runs; no scene save was needed.

## Player melee window uses the shared Defensive Parry command (2026-11-01)

- Replaced the separate damage-triggered melee guard with Parry admission through
  StateHub and the existing command/offer/defender path. Successful acceptance
  clears melee before normal guard playback; rejection preserves it. The enemy's
  Approach, Impact and On Success remain authoritative. GRS02 Skill_2's three
  windows now use Interrupt Skill, retaining their timing and Impact markers.
- Compilation: required CheckAssemblyBuild passed, **0 errors / 110 existing
  warnings** (46.96 s). Native Unity runtime/Editor/test compilation passed.
- Automated PlayMode: **15/15 PlayerParryWindow tests passed** (5.93 s), using
  the production Player input/prefab and the GRS02 test prefab plus Skill_2 asset.
  Verified acceptance stops melee before Impact; the guard belongs to the enemy
  request; first/third Impact markers confirm once; Interrupt shuts off enemy
  playback/hitboxes and root motion does not resume after recoil. A cloned Continue
  setting retains the enemy request. Covers no press, tap, early held input,
  closed/disabled player and enemy windows, no threat, menu, obstruction, missing
  guard clips, cancellation, movement/reservation restoration and combo restart.
  Existing DefensiveParryRangeRuntimeTests also passed **2/2** (0.15 s).
- Automated EditMode: StateHubControlTests **11/11** (0.24 s), including the new
  melee Parry admission/cancellation rule, and DefensiveParryRangeRunnerTests
  **14/14** (0.62 s) covering existing offers, recovery, locks and target lifetime.
  The final Console contains the two intentional fault-injection exceptions from
  FaultingPresentationDoesNotAbortDeath; no script compilation error remains.
- The initial production-prefab fixture lacked NavMesh ground at its isolated
  position; adding its own navigation surface and spawning on that surface fixed
  the test setup. No production placement rule was relaxed. No manual visual
  combat tuning was performed. TestSkill remained clean; no scene save was needed.
  Updated ANIMATION_VFX.md, SKILL_SYSTEM.md and DEFENSIVE_PARRY_TEST.md. The earlier
  manual/damage-triggered implementations below are superseded by this entry.

## Manual input for Player Parry Window (2026-11-01)

- Corrected melee guard to require a fresh press of the existing Parry action
  inside the player's authored window. A tap arms the remaining window only;
  no input, an early held press, a later range/action or a restarted combo cannot
  automatically guard. Pressing without contact preserves melee; successful
  contact still clears the combo/hitboxes and restarts the next attack at step 1.
- Compilation: CheckAssemblyBuild passed with **0 errors / 110 existing warnings**
  (62.91 s); native Unity runtime, Editor and test compilation passed.
- Automated PlayMode: **16/16 PlayerParryWindow tests passed** (8.32 s), using the
  production Player prefab, its actual Parry binding and persistent input events.
  Added no-input, tap/release, early-held input, cross-window/step/combo held input,
  fresh second-window press and input-handler disable coverage. Existing frontal,
  rear, DoT, menu, configuration, cancellation and recovery checks also pass.
  Existing DefensiveParryRangeRuntimeTests passed **2/2** (0.39 s).
- Editor changes only update the explanatory text; the previously passing
  authoring/layout tests below were not rerun. No new serialized fields or prefab
  bindings were needed. Live visual combat tuning was not performed; runtime
  behavior was checked through the production-prefab PlayMode fixtures.
- Saved the dirty TestSkill scene before tests under the user's standing save
  instruction. Updated ANIMATION_VFX.md, SKILL_SYSTEM.md and DEFENSIVE_PARRY_TEST.md.

## Player Parry Window during melee (2026-11-01)

- Added an opt-in per-Combo Action range lane with Enable, multiple windows,
  Open/Close resizing, whole-range dragging, timing highlight and draft Save/Undo.
  Confirmed frontal incoming damage transitions the player to Parry Impact,
  cancels melee/hitboxes and clears the queued combo; the next press starts at 1.
- Compilation: CheckAssemblyBuild passed with 0 errors and 110 existing warnings;
  native Unity compilation passed for runtime, Editor and test sources.
- EditMode: **2/2 passed** (3.94 s), PlayerParryWindowAuthoring/Layout. Covers
  opt-in defaults, Open-inclusive/Close-exclusive bounds, multiple ranges,
  disable-with-retention, Save/Undo/Redo, snapshot compatibility, draft isolation,
  real window layout and actual mouse dragging preserving range length.
- PlayMode: **8/8 passed** (3.21 s) using the production Player prefab, Roma
  configuration and input actions with isolated cloned settings. Covers success,
  cancellation, disabled/outside windows, rear attacks, DoT, menu, missing clips,
  immediate Hitbox shutdown, buffered-combo clearing, first-step restart,
  reservation release and restoration of both enabled/disabled movement states.
- Initial tests identified the actor's own melee IsBusy check rejecting guards
  and the Editor draft-source wrapper hiding new controls. Both were corrected;
  no general Parry priority/admission rule was relaxed. The final Console had
  a Pipeline test-status file sharing warning/error, not a script compile error;
  the Test Runner returned complete passing results.
- Live scene remained clean; no source Save All or scene save was needed. Manual
  visual combat tuning was not performed. Updated ANIMATION_VFX.md,
  SKILL_SYSTEM.md and DEFENSIVE_PARRY_TEST.md.

## Per-Hit Hit Lag and unscaled camera impulses (2026-11-01)

- Added opt-in Hit Lag per HitboxStep, successful-damage activation latching,
  a Hit Lag details foldout, delayed numeric fields, mixed multi-Hit editing,
  yellow trigger indicators, and local Timeline preview with independent
  animation and impulse clocks. Gameplay Cinemachine impulses use real time.
- Compilation: required CheckAssemblyBuild passed, **0 errors / 110 existing
  warnings**. Native Unity Editor/test compilation passed after the final edits.
- Automated EditMode: **11/11 passed** across focused suites. HitLag **3/3**
  (final 6.71 s) covers field edits, one-step Undo/Redo, curve copies, Save/Reload,
  default initialization, VFX exclusion, old draft migration, significant versus
  float-format-only conflicts, independent preview clocks, loop reset, layout,
  transport cleanup and selected Hit preview in Rush All. Existing
  CameraShakeTimeline **4/4** (6.09 s) and HitCameraShakeAuthoring **4/4** (1.58 s)
  cover transport, phase clocks, ownership, persistence and prior migrations.
- Automated PlayMode: **2/2 passed** (1.25 s),
  `PlayerNormalAttackTests.HitLagRequiresSuccessfulDamageOncePerActivation` and
  `HitLagKeepsCameraShakeRealTime`. Actual combat damage verifies misses,
  invincibility, duplicate colliders, multiple targets, disabled settings,
  per-Hit curves/scales, cancellation and pooled reuse. Cinemachine impulse
  sampling across real frames verifies movement and expiration while global
  time remains at 0.01, followed by real-time Hit Lag expiry.
- Live authoring: original Roma Timeline/Hitbox snapshots remain identical when
  newly introduced Hit Lag fields are excluded; source conflict checks are
  clear. TestSkill stayed clean; user source Save All was not invoked. No manual
  combat playthrough or subjective visual tuning was performed. Updated
  ANIMATION_VFX.md, SKILL_SYSTEM.md and CAMERA.md.
- Initial authoring checks exposed float JSON formatting in migrated baselines;
  the fix compares the actual single-precision Hit Lag fields without rewriting
  open drafts. An attempted blanket live-baseline rewrite was rejected by
  automatic approval review and was not executed. Tests use isolated fixtures.

## Middle-button Timeline viewport panning (2026-11-01)

- Middle-button drag pans Animation / VFX, Hitbox and Rush All viewports with
  captured screen-space movement and clip bounds. Overflowing rows in Main and
  Hitbox can scroll vertically. The gesture does not seek or retime anything;
  release, Escape, focus loss, Stop and disable clean up capture.
- Compilation: native Unity Editor/test compilation passed; Editor-only sources
  changed, so CheckAssemblyBuild does not apply.
- Automated EditMode: **1/1 passed** (6.63 s), expanded
  `TimelineAuthoringRunnerTests.TimelineWheelZoomUsesMouseAnchor`. Actual middle
  mouse events cover all three views, direction, return-to-origin, both horizontal
  clamps, release outside the Timeline, Escape/focus cleanup, details exclusion,
  unchanged playheads and authored Timeline/Hitbox snapshots. Existing wheel
  zoom and cursor anchoring also pass with Select enabled. Vertical overflow
  dragging is implemented but not explicitly exercised by this fixture.
- No PlayMode/combat checks apply to viewport-only behavior. TestSkill remained
  clean; no scene or source save was needed. Updated ANIMATION_VFX.md.

## Mouse-wheel Timeline zoom without Ctrl (2026-11-01)

- Wheel input over Animation / VFX, Hitbox and Rush All timelines now zooms
  around the cursor without requiring Ctrl. Existing viewport math preserves
  cursor time and clamps to each slider's range. Details/browser scrolling is
  unaffected, and row labels can still be used for vertical timeline scrolling.
- Compilation: native Unity Editor/test compilation passed. Editor-only change;
  CheckAssemblyBuild is not applicable.
- Automated EditMode: **1/1 passed** (6.19 s),
  `TimelineAuthoringRunnerTests.TimelineWheelZoomUsesMouseAnchor`. Actual wheel
  events exercise all three workspaces: zoom in/out without modifiers, cursor
  anchoring, min/max limits, details-panel isolation, and unchanged playhead,
  selection and Timeline/Hitbox draft JSON with Select enabled.
- TestSkill was clean before the run; no user scene or source save was needed.
  No PlayMode/combat check applies to viewport-only behavior. Updated
  ANIMATION_VFX.md with wheel controls and zoom limits.

## Multi-event Camera Shake editing (2026-11-01)

- Multiple selected markers now show Edit Selected / Camera Shake with mixed
  Enable, Strength, Duration, Frequency, Strength Mode and Curve values. Writes
  affect only the changed field, preserve disabled settings and other curves,
  and use one Undo group across Hit drafts and VFX components. Hit endpoints
  deduplicate by step; all spawn effects are included, while Stop Loop effects
  and unrelated events are excluded. An action returns to individual details.
- Compilation: native Unity Editor/test compilation passed. Editor-only sources
  changed, so no default-assembly CheckAssemblyBuild run is applicable.
- Automated EditMode: **8/8 passed**. BatchCameraShake **3/3** (9.51 s) verifies
  all six fields, untouched-field preservation, mixed numeric typing through the
  real UI, per-target Undo/Redo, zero-strength Enable initialization, curve copies
  and wrap modes, Hit/VFX persistence, excluded/unselected effects, and phase
  isolation in Cutscene and Rush All. The first fixture lacked a matching Start
  Loop for its excluded Stop Loop and was corrected. Phase checks exposed and
  fixed restoration of the active authoring entry after resolving SelectedSource.
  TimelineMultiEvent **3/3** (6.85 s) and TimelineBoxSelection **2/2** (3.78 s)
  pass with the shared panel replacing individual details for groups.
- No PlayMode/combat checks: runtime shake behavior is unchanged. TestSkill was
  clean before each run; no scene save or Save All of user sources was needed.
  Updated ANIMATION_VFX.md with the shared fields, scope and confirmation rules.
- Live Editor: Roma's Timeline/Hitbox JSON and all VFX cue snapshots match the
  pre-change snapshot; Console has no errors. Selected two existing VFX events
  to show the shared panel, without changing their values.

## Toolbar box-selection tool (2026-11-01)

- Added the Select toggle to Animation / VFX and Rush All toolbars. Off preserves
  background scrubbing; on captures empty event-lane drags for a blue selection
  rectangle. Ctrl/Command/Shift boxes add, blank clicks clear, and the ruler and
  animation strip still seek. Existing selected-marker dragging takes priority.
  The box stays within its initial clip/phase and never writes authored data.
- Compilation: native Unity Editor/test compilation passed; final Console has
  no errors. No default-assembly sources changed, so CheckAssemblyBuild does
  not apply.
- Automated EditMode: **7/7 passed**. TimelineBoxSelection **2/2** (3.09 s)
  exercises actual toolbar clicks, rectangle geometry and mixed Hit/VFX selection,
  reverse-direction Ctrl addition, unchanged playhead/drafts, blank-click clear,
  Escape and mouse release, off-mode scrubbing, and Rush ruler seeking at 850 px.
  TimelineMultiEvent **3/3** (4.51 s) now verifies marker group dragging with
  Select enabled. RealWindowLayoutAndKeyboard **1/1** (1.79 s) and
  RushAllWindowDragAndDetails **1/1** (1.89 s) pass. The initial new fixture used
  VFX marker count as total event count; correcting its event enumeration resolved
  the test-only index error.
- Live Editor: Roma's Timeline/Hitbox JSON and all VFX cue snapshots match the
  pre-change snapshot. Restored its selected event and enabled Select for use.
  TestSkill stayed clean; no scene or user source Save All was needed this turn.
  No PlayMode/combat test applies to this Editor-only change. Updated
  ANIMATION_VFX.md with tool behavior and scope.

## Multiple Timeline event selection and group dragging (2026-11-01)

- Ctrl/Command/Shift-click toggles editable event selection in Animation / VFX
  and within a Rush All phase. Dragging preserves spacing, clamps the group at
  boundaries and keeps VFX slot identity. Hit endpoints move atomically before
  step reconciliation. Escape clears selection; details still edit one event.
- Compilation: native Unity Editor/test compilation passed. All changes are
  Editor/test sources; no default-assembly CheckAssemblyBuild run is applicable.
- Automated EditMode: **5/5 passed**. TimelineMultiEvent filter **3/3** (4.63 s)
  covers actual Ctrl/Shift clicks and drag input, VFX reordering and persistence,
  one-operation Undo/Redo, off-frame spacing with snap, both boundary clamps,
  mixed Hit/VFX movement, Hit settings after moving past another Hit, phase
  ownership, and Rush All clock/bounds. Existing RealWindowLayoutAndKeyboard
  **1/1** (1.77 s) and RushAllWindowDragAndDetails **1/1** (2.67 s) pass.
  The first new UI test reached Save but its dummy prefab lacked lifetime;
  adding explicit lifetime to the fixture resolved that validation failure.
- Saved dirty TestSkill under prior authorization before testing; no source
  Save All was applied to user assets. Gameplay is unchanged; no PlayMode or
  combat replay was run. ANIMATION_VFX.md documents controls and scope.

## Timeline foldout continuity and delayed shake strength (2026-11-01)

- VFX header/categories now share window preferences across VFX events; Hit
  categories share a separate set across Hits and both workspaces. Legacy
  per-event preferences seed the shared state when first accessed. Strength
  uses a serialized delayed float field, committing on Enter or focus loss.
- Compilation: native Unity Editor/test compilation passed; Console has no
  errors. Changes are Editor-only; no default-assembly build is required.
- Automated EditMode: **3/3 passed**. CameraShakeCheckboxesHideMarkersAndKeepSettings
  (3.44 s) types `0.6` character by character in actual Hit and VFX fields,
  verifies unchanged strength/markers until Enter, focus-loss commit, confirmed
  zero, Undo/Redo, checkbox behavior and persistence. VfxDetailsFillPanelAndScrollToLastEffect
  (2.32 s) and HitboxWorkspaceLayoutAndInput (11.59 s) verify category continuity
  when switching events and existing responsive layout/input behavior.
- Live Editor: Roma rebound after tests; Timeline/Hitbox JSON and all VFX cue
  snapshots match the pre-change snapshots, with `Unsaved: VFX` retained.
  Saved dirty TestSkill before tests under the user's existing authorization;
  no source Save All was performed. No PlayMode/combat checks: gameplay code
  is unchanged. Updated ANIMATION_VFX.md with lane preferences and confirmation.

## Timeline Play drives Camera Shake Preview (2026-11-01)

- Added the default-on Camera transport toggle to Animation / VFX, Hitbox and
  Rush All. Play opens the character's companion camera and samples an immutable
  per-play Hit/VFX shake schedule against the Timeline clock. Pause freezes;
  Stop/completion/scrub/source changes clear it. Overlap, speed, looping,
  cutscene-to-main offsets and Rush phase/cycle timing are supported. Preview
  assumes a successful Hit at HitStart and never publishes gameplay impulses.
- Compilation: native Unity Editor/test compilation passed; final Console had
  no errors. All changed code is Editor/test-only, so CheckAssemblyBuild does
  not apply.
- Automated EditMode: **15/15 passed**: CameraShake filter **13/13** (20.72 s),
  HitboxWorkspaceLayoutAndInput **1/1** (9.98 s), and
  VfxDetailsFillPanelAndScrollToLastEffect **1/1** (1.79 s). New coverage clicks
  the actual Play/Pause button and checks focus retention; tests also cover
  unsaved Hit/VFX overlap in both workspaces, playback speed, draft re-read on
  replay, loop wrap, scrubbing, toggle off, Rush single-spawn media, cutscene
  offsets, camera ownership between windows, and cleanup. Existing curve,
  shoulder, rendering, marker, Undo/save and layout regressions pass.
  The initial failure was closing a never-shown test window; the lifecycle test
  now creates a native window host before testing Close.
- Evidence: `../BuildArtifacts/CameraShakePreview/Timeline-EditMode.xml` is the
  official Test Runner report for the 13-test filter (the connector omitted one
  incremental result, while the XML/root summary contains all 13 passing cases).
- Live Editor: clicked Play on Roma's real Timeline. Its schedule contains seven
  enabled shake events; at 0.1250413 s the temporary shoulder camera moved
  0.0501431 units from its base pose. Pause retained the sampled signal, and Stop
  removed the link and rewound. Capture:
  `../BuildArtifacts/CameraShakePreview/TimelinePlaying.png`. TestSkill stayed
  clean, and Hitbox/Timeline JSON plus all ten VFX cue snapshots are preserved.
- No new PlayMode suite or encounter replay; gameplay code is unchanged. The
  preview simulates successful Hits and baseline camera shake, not combat damage
  admission or aim attenuation. Updated ANIMATION_VFX.md with the workflow.

## Camera Shake Preview over-shoulder follow (2026-11-01)

- Preview Shake now opens behind the explicitly bound Timeline character using
  its third-person profile. Over Shoulder follows actor position/yaw; Match
  Scene View remains a fixed alternative, and Reset restores the opening mode.
  Standalone models resolve a unique CharacterPrefab reference; context-bound
  actors use their baseStats, and ambiguous prefab matches require a preview
  profile selection rather than guessing. Settings are read without asset writes.
- Compilation: Unity native Editor/test compilation passed, with no final
  Console errors. No default-assembly source changed; CheckAssemblyBuild does
  not apply.
- Automated EditMode: **10/10 passed**: CameraShake filter **9/9** (12.93 s) plus
  HitboxWorkspaceLayoutAndInput **1/1** (8.48 s). Two new cases compare preview
  pose to actual CinemachineThirdPersonFollow at three camera sides and three
  actor yaws, moving follow targets, game FOV, shake/Stop, mode reset, both Hit/VFX
  bindings, nested/root actor layouts, unique/ambiguous standalone prefab profiles
  and context precedence. Existing signal, render, lifecycle, marker, Undo/save,
  Rush All and real IMGUI regressions pass.
- Live Editor: Roma resolves `ChaDef.Roma`, uses the current gameplay FOV (90),
  and renders from behind its right shoulder. Capture:
  `../BuildArtifacts/CameraShakePreview/Shoulder.png`. TestSkill remains clean;
  Hitbox/Timeline JSON and all ten VFX cue snapshots match the pre-test snapshot.
  The preview window is left open in Over Shoulder mode without saving sources.
- No new PlayMode suite or combat replay: this changes only Editor preview.
  Pose parity covers the unobstructed rig, not runtime obstacle avoidance,
  damping, aim zoom or cinematic overrides. Updated ANIMATION_VFX.md.

## Camera Shake Preview camera (2026-11-01)

- Added a draft-driven companion preview window for both Hit and VFX Camera
  Shake categories, with Preview Once, Loop Preview, Stop, Match Scene View and
  Reset Camera. Camera/texture/private scene resources are transient.
- Compilation: Unity native Editor/test compilation passed; final Console had
  no errors. No default-assembly sources changed, so CheckAssemblyBuild is not
  applicable. Initial test-field access errors were corrected before validation.
- Automated EditMode: **7/7 passed** in **11.00 s**, filter
  `TimelineAuthoringRunnerTests.CameraShake`. Three new cases check native
  runtime waveform parity across duration/frequency/curve combinations, immutable
  curves, Hit identity/deletion, draft preservation, real Preview Once input,
  loop re-reading edits, rendered scene pixels, Stop/Reset, and resource cleanup
  on close and the Play Mode transition callback. Four existing checkbox,
  duration handle, Undo/save, independent VFX and Rush All regressions pass.
  The first UI run exposed test input coordinates before proper window focus;
  input now uses painted control bounds in window coordinates.
- Live Editor: the current Roma Hit (strength 0.8) renders Roma in TestSkill
  through the temporary camera at exactly the Scene View base position. Sampling
  at 0.025 s moved the camera 0.0500877 units; Stop restored the base pose.
  Captures: `../BuildArtifacts/CameraShakePreview/Base.png` and `Shake.png`.
  The scene remained clean. Hitbox and Timeline draft JSON and all ten VFX cue
  snapshots match the immediate pre-test snapshot; Timeline status is Saved.
- Saved dirty TestSkill under the user's existing authorization before tests.
  No Save All was applied to source assets. No new PlayMode suite or encounter
  replay was run because only Editor/test code changed. Preview shows baseline
  shake; gameplay aim attenuation and simultaneous combat impulses are excluded.
  Updated `ARCHITECTURE/ANIMATION_VFX.md` with the authoring workflow.

## Collapsible Hit detail categories (2026-10-31)

- Hitbox details now group Timing, Assigned Groups, Damage / Hit Policy,
  Knockback, Impact VFX and Camera Shake. Timing starts open; other categories
  start closed. Knockback and shake headers show On/Off. HitStart's Animation /
  VFX details share the Impact VFX/shake foldouts. Expansion is stored per
  payload/Hit in window preferences, separate from authored data.
- Compilation: native Unity Editor/test compilation passed; final Console had
  no errors. No default-assembly sources changed, so no standalone build was
  required.
- Automated EditMode: **5/5 passed**, job
  `5f201c5216644862ab165c1d5b74917d` (20.18 s). Real IMGUI clicks cover every
  category, independent Hit expansion, switching workspaces, unchanged authoring
  snapshots and five responsive layouts. Clipboard/Paste Group, shake enable,
  duration dragging, Undo/save and Rush All regressions also pass. Collapsing
  shake settings leaves the enabled Timeline endpoint visible.
- Saved TestSkill under prior authorization before tests; rebound Roma afterward.
  The user's unsaved Hitbox draft and all ten VFX cue snapshots match the immediate
  pre-test state exactly, and source-conflict checks are clear. No Save All was
  invoked on the user's assets.
- Runtime code is unchanged; no new PlayMode run was needed for this Editor
  layout change. Layout and input were checked via the live IMGUI tests.

## Collapsible VFX detail categories (2026-10-31)

- Each effect can collapse independently. Prefab/Action remain the basic expanded
  view; Attachment / Anchor, Camera Shake, Playback / Lifetime and Transform
  start closed and remember their expansion per effect in window state. The
  shake header reports On/Off. Folding does not alter authored data or markers.
- Compilation: native Unity Editor/test compilation passed, with no errors in
  the final Console. No default-assembly source changed, so the standalone
  default-assembly build was not needed.
- Automated EditMode: **4/4 passed**, job
  `c2d416a5078943cf9ba2dbdbb86ae0b2` (8.30 s). Actual IMGUI clicks open/close every
  category and the whole effect, preserve data and remembered expansion, and
  retain enabled shake markers. Scrolling/Add controls work at five sizes from
  850 to 1920 pixels wide. Shake toggle, duration-drag and Undo/save regressions
  pass with the new layout.
- Saved TestSkill before testing under prior user authorization. After rebinding
  Roma, all ten VFX cue snapshots and the Hitbox draft exactly match the immediate
  pre-test snapshots, with no source conflicts. No Save All was invoked.
- Runtime is unchanged; no new PlayMode run was needed. Direct window screenshot
  inspection was unavailable because Computer Use was not approved for Unity;
  layout/input verification used the real IMGUI tests above.

## Per-Hit / VFX shake frequency and strength curves (2026-10-31)

- Added Frequency (Hz), Constant/Curve strength mode and a normalized strength
  curve to Hit and VFX authoring. Dirty checks, cue conversion, duplication,
  Undo/Redo and save/reload preserve these settings, including curve copies.
  Old data keeps frequency 0 / Constant mode. Snapshot upgrades insert missing
  fields individually and use the same empty-curve defaults as serialized data.
- Compilation: `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**;
  log `../BuildArtifacts/CameraShakeFrequencyCurveBuild.log`. Unity compiled the
  runtime, Editor and test assemblies. Reload briefly emitted the existing
  PrefabPalette path errors; final Console inspection returned no errors.
- Automated EditMode: **17/17 passed**, job
  `042435846fcf4f4dafa8960d9a2837e6` (18.64 s). Coverage includes six independent
  VFX shake-only save cases, exhaustive cue comparison, old-draft migration,
  Hit duplication/save, curve copy independence and real IMGUI checkbox/drag
  interaction with Curve mode active. The first run exposed an empty-curve
  migration mismatch; it was corrected before this passing run.
- Automated PlayMode: **9/9 passed**, job
  `6ed8a25eb94a4c5781c63a80eb8d5ce1` (5.85 s). Actual output-camera checks cover
  default shakes, duration, overlapping signals, 10/20 Hz sample timing,
  curve modulation, a zero curve suppressing movement, immutable in-flight
  curves, and return to rest. Existing damage-confirmed Hit and VFX lifecycle
  fixtures now exercise the new settings through their production call sites.
- Saved TestSkill under the user's prior authorization before testing; rebound
  the Roma Timeline afterward. Hitbox and Timeline drafts are clean, conflict
  checks are clear, and status is Saved. No frequency or curve was assigned to
  the user's skill assets. No manual encounter/feel tuning was performed;
  runtime motion was verified through the production camera in PlayMode tests.

## Saving shake-only VFX changes (2026-10-31)

- Fixed `SkillAnimationVfxEditorWindow.CuesMatch`: it omitted strength, duration
  and the disabled flag, so changing only camera shake on an existing saved VFX
  did not enable Save All and could skip cue replacement. All three fields now
  participate in the exact non-transform comparison.
- Compilation: native Unity Editor/test compilation passed; final Console had
  no errors. Only Editor code changed, so no default-assembly build was required.
- Automated EditMode: **8/8 passed**. Job `24eca6ab37b04d3c89c60867f88aed34`
  covers five existing comparison/cache/checkbox/save/schema cases; job
  `e0ae8cf7c4744d44b688f4c71a2b1831` covers three new saved-effect regressions.
  Each starts from an already saved VFX and changes only strength, duration or
  disabled state, checks dirty status, Undo/Redo, Save All and values after import.
  The exhaustive serialized-field comparison test also passes.
- Saved the user's pending **Roma Action 2 / VFX 1** settings using Save All:
  strength **1**, duration **0.08240282 s**, enabled. Verified the real asset's
  in-memory data and YAML file, and Timeline status is **Saved**. The remaining
  five cues retain their shake values. The dirty TestSkill scene was saved under
  prior authorization before tests to preserve the VFX authoring hierarchy.
- Runtime code is unchanged. No new PlayMode or encounter replay was performed
  for this Editor save-path correction; the preceding runtime checkbox tests
  remain the gameplay evidence.

## Camera shake enable checkboxes (2026-10-31)

- Hit and VFX details now expose **Enable Camera Shake**. Unchecked entries
  hide their marker/settings and emit no impulse, while preserving strength and
  duration. First enabling zero/unconfigured strength sets it to 1; existing
  positive-strength data remains enabled. Disabled Hits still damage and disabled
  VFX still spawns. The negative serialized flag defaults to false for compatibility.
- Compilation: `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**,
  log `../BuildArtifacts/CameraShakeToggleBuild.log`. Unity compiled runtime,
  Editor and tests successfully; final Console inspection had no errors.
- Automated EditMode: **13/13 passed**, job
  `f84d1e24ba39409bbeaba54b3b90ec0a` (13.23 s). Real checkbox clicks verify hidden
  default markers, enabled markers, stored values on disable/re-enable,
  Undo/Redo, Save All and Hit/VFX cue conversion. Existing endpoint drag tests,
  per-Hit damage/shake cases, duplicate/save tests and old-draft schema checks pass.
- Automated PlayMode: **7/7 passed**, job
  `55a0598ac2c14a388f3427a0d3396791` (4.11 s). Per-Hit tests damage targets with
  shake disabled, then re-enable on subsequent casts. The VFX lifecycle test
  suppresses a positive-strength disabled cue, then re-enables its stored duration.
  Four actual camera-motion tests and saved-draft runtime presentation also pass.
- Saved the dirty TestSkill scene under prior user authorization before tests.
  The pending Roma Action 1 Hit strengths (0.8 each) and durations (~0.1366784 and
  ~0.1144405 s) remain unsaved. After scene rebinding, the whole Hitbox draft matches
  the pre-change snapshot after normalizing only the new default-false flag;
  no source conflict remains. No Save All was applied to the user's source data.
- Live Timeline input/geometry checks verify existing enabled Hit markers remain
  visible and unchecked VFX has no shake markers. No new desktop screenshot was
  accepted: the capture surface did not show the Unity window. Layout was checked
  through actual IMGUI controls and marker bounds in the automated Editor tests.

## Camera shake endpoints above Hit and VFX (2026-10-31)

- Replaced the separate duration rows with compact 10-pixel endpoints on the
  upper strip of each owning Hitbox/VFX lane, matching Parry Impact. All authored
  endpoints are visible together; labels include their event/effect and duration.
  Hitbox workspace endpoints sit above their individual Hit rows; Rush All keeps
  each endpoint in its phase. Coincident endpoints support choosing an effect,
  then dragging it independently (right-click to choose another).
- Compilation: native Unity Editor/test assembly compile passed
  (`scriptCompilationFailed=false`), with no errors in the final Console.
  No default-assembly sources changed, so CheckAssemblyBuild was not required.
- Automated EditMode: **13/13 passed**, job
  `688be6b1d53d4db7b3dc22db8c265269` (19.45 s). Live IMGUI checks assert the endpoints
  are directly above their own event markers and that no Camera Shake lane is
  appended. Coverage also includes all Hit endpoints without selection,
  independent overlapping VFX endpoints, zoom, snap/Alt, click/default values,
  whole-drag Undo/Redo and Save All. Parry, Hitbox workspace and Rush All input
  regressions passed alongside the existing Hit/VFX data checks.
- Runtime: unchanged. No new PlayMode run for this layout/input change; runtime
  duration behavior remains covered by the preceding seven PlayMode tests.
- Saved the dirty TestSkill scene under the user's existing authorization before
  testing. Rebound the user's current **GRS_02 / Skill_2 / main** afterward;
  its Hitbox draft JSON matches the pre-test snapshot exactly, with no conflict.
- Visual check: compact Hit shake markers sit above the Hitbox ranges beside the
  existing Parry Impact examples in the user's GRS_02 timeline. Captured at
  `../BuildArtifacts/ShakeInlineBeforeTests.png`. VFX layout was also checked in
  a temporary Roma Timeline window (`../BuildArtifacts/ShakeInlineHitAndVfx.png`),
  then closed without saving source assets.

## Camera shake duration handles (2026-10-31)

- Selecting HitStart or VFX exposes Camera Shake duration rows. The pink end
  handle resizes seconds without moving event timing or changing strength.
  Hitbox and Rush All views share the same control, including frame snap/Alt,
  zoom and relative editing of durations extending beyond the visible timeline.
- Compilation: Unity compiled the Editor and test assemblies successfully
  (`scriptCompilationFailed=false`); final Console inspection had no errors.
  No default-assembly source changed, so CheckAssemblyBuild was not required.
- Automated EditMode: **11/11 passed**, job
  `fe802ef06be444d499d846aec9f41632` (13.60 s). Three live IMGUI tests cover
  Hit handles in both workspaces, zoom, click/default preservation, multi-event
  drag Undo/Redo, Save All, independent effects at one VFX marker, long clipped
  durations, Alt bypass and selected-phase editing in Rush All. Existing Parry
  handle/layout tests and six Hit/VFX data/save/schema cases also passed.
- Runtime: no runtime behavior changed; no new PlayMode run was needed for
  this Editor-only interaction. The preceding duration implementation's seven
  PlayMode checks remain the runtime evidence; this check does not replay an encounter.
- The TestSkill scene was clean before testing. Rebound Roma after Test Runner
  restored the scene; the user's pending Hit strengths **0.8, 0.8** remain unsaved,
  with effective durations **0.2, 0.2**. No user source asset was saved.
- Visual verification in the actual Roma Timeline: selected Hit and VFX duration
  handles and their details fields are visible. Captures:
  `../BuildArtifacts/ShakeDurationDragHit.png` and
  `../BuildArtifacts/ShakeDurationDragVfx.png`.

## Per-Hit duration and VFX camera shake (2026-10-31)

- Hits now expose `Shake Duration (s)` alongside strength; 0 retains the default
  0.2 seconds. VFX effects expose strength/duration under `On Spawn → Camera Shake`.
  One Shot and Start Loop shake once after successful spawning; Stop Loop, missing
  prefabs, disabled strength and ended sessions do not. Editor preview stays silent.
- `AddImpulse(strength, duration)` creates independent signal definitions so later
  short shakes cannot change a long signal already playing. Existing one-argument
  calls retain their behavior. Cue conversion and authoring save paths preserve both fields.
- Compilation: `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**;
  `../BuildArtifacts/HitVfxShakeDurationBuild.log`. Unity compiled runtime, Editor
  and test assemblies (`scriptCompilationFailed=false`). Reload emitted the known
  unrelated PrefabPalette missing Editor-folder/empty assetPath errors.
- Automated EditMode: **9/9 passed**. Job `cbbfb7f1c16f429980cecb95f4892a6c`
  covers 7 Hit/draft cases; job `61950221514e43bdaac06c8a98716abb` covers the 2
  VFX Undo/save/conversion and schema-equivalence cases. Tests include different
  durations on separate Hits, duplicate/save/reload and old open-draft upgrades.
- Automated PlayMode: **7/7 passed** in 4.19 s, job
  `7ecc044097414e7785b44f2c0575ebfa`: four `GameplayCameraImpulseRuntimeTests`,
  `PlayerNormalAttackTests.PerHitCameraShake`,
  `VfxLifecyclePlayModeTests.CameraShakeFollowsSuccessfulSpawnsAndSessionLifetime`,
  and `TimelineDraftRuntimeTests.SavedDraftRunsThroughRuntimeBinderAndPresenter`.
- Runtime checks verify actual output-camera motion through a 0.6-second impulse,
  return to rest, independent overlapping 0.6/0.1-second signals, different VFX
  strengths/durations at one marker, Start/Stop Loop and ended-session behavior.
- TestSkill was clean before both test modes. The user's pending Roma Action 1
  Hit strengths of 0.8 were preserved as an unsaved draft and rebound after testing.
- Editor visual checks confirmed both Hit duration and VFX strength/duration fields
  are visible in the actual Timeline details panel. Captures:
  `../BuildArtifacts/HitShakeDurationTimeline.png` and
  `../BuildArtifacts/VfxShakeDurationTimeline.png`.

## Runtime camera impulse initialization fix (2026-10-31)

- Follow-up to the per-Hit feature: the real PlayMode rig had a Legacy impulse
  definition with null RawSignal. `AddImpulse(1)` produced **0 events**. Cinemachine's
  Inspector Reset configures a usable source, but runtime `AddComponent` does not
  invoke it. The earlier damage-path fixture configured its own source and therefore
  did not cover production rig initialization.
- `GameplayCameraController.EnsureRuntimeRig` now explicitly creates a channel-1
  Uniform/Bump definition (0.2 s) and applies its listener at the Noise stage.
  Existing authored Hit strengths and the aiming multiplier are preserved.
- Compilation: `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**;
  `../BuildArtifacts/HitCameraShakeRuntimeFixBuild.log`. Unity also compiled the
  new Editor fixture and test assembly; final Console had no errors.
- Automated PlayMode: **7/7 passed** in 14.18 s, job
  `d57b3cd7fe9547dc92d82f5553fc9597`. New
  `GameplayCameraImpulseRuntimeTests` exercises actual controller Awake/rig creation
  at strengths 0.5 and 1, observes the Cinemachine camera-updated callback, and
  verifies output-camera movement plus return to rest. It never configures the
  source/listener. The existing five melee/held-fire regressions also pass.
- Live TestSkill runtime check after a fresh PlayMode entry: natural Roma light
  melee hit a temporary trigger target **twice**, applying **27.71875 damage**.
  Across 202 camera frames after damage, output camera displacement from its raw
  pose peaked at **0.2281036 units**, using the authored strength 1 and production
  rig settings. No direct AddImpulse call was used for this final hit check.
  Evidence: `../BuildArtifacts/HitCameraShakeActualHitProbe.txt`. Temporary target,
  stats and probe callbacks were removed; no production skill strength was changed.
- TestSkill was saved before tests under the user's existing authorization. The
  editor was returned to PlayMode for the live check. Gameplay feel still depends
  on authored strengths, but actual rendered-camera motion is now verified.

## Damage-confirmed per-Hit Camera Shake (2026-10-31)

- `HitboxStep.cameraShakeStrength` defaults to 0/off. Positive values generate an
  existing gameplay-camera impulse after applied damage, once across all shapes
  and targets per Hit activation, independently of Impact VFX. HitStart details,
  Hitbox HIT details and the payload Inspector expose the same serialized value.
- Compilation: `CheckAssemblyBuild.ps1` passed, **0 errors / 110 warnings**;
  `../BuildArtifacts/HitCameraShakeBuild.log`. Unity compiled runtime, Editor and
  test assemblies with `scriptCompilationFailed=false`; final Console had no errors.
- Automated EditMode: **7/7 passed**, job `d20dc37a70d244cba15cf31cbac5ee43`.
  `StateHubIntegrationTests.PerHitCameraShake` covers disabled/0.5/2 strengths,
  misses, prevented damage, multiple colliders/targets, separate Hit strengths,
  interrupted hits and reused casts. `TimelineAuthoringRunnerTests.HitCameraShakeAuthoring`
  covers default/invalid values, Undo/Redo, duplication, disk save/reload and
  old-schema upgrades preserving clean/dirty drafts and real external conflicts.
- Automated PlayMode: **5/5 passed** in 11.30 s, job
  `fc100c3329bc4e8abb2f6c49bf5c63e1`: `PlayerNormalAttackTests.PerHitCameraShake`,
  `RomaThreeActionCombo`, `ClicksAdvanceCombo`, `HoldingDoesNotQueueAnotherStep`
  and `HeldAimAndFireStartAfterLightCombo`.
- Runtime shake assertions inspect actual Cinemachine impulse events/signals from
  the damage path in PlayMode. This is not a manual visual assessment of camera
  feel; strengths still need tuning during gameplay. Existing prefab references
  are unchanged, and old payloads remain off until a positive strength is authored.
- Loaded TestSkill was clean before both suites. The Timeline target and selected
  Roma Action 2 HitStart were restored after Test Runner scene reloads.
- Editor visual check: the new strength field is visible directly below Impact
  VFX, with default 0 and explanatory text, without clipping. Capture:
  `../BuildArtifacts/HitCameraShakeTimeline.png`. The open draft remains clean.

## Held fire after melee and mouse fire during Slide (2026-10-31)

- `PlayerInputHandler` tracks the held Shoot button. When pending melee Aim is
  accepted after the full combo, a still-held Shoot button requests normal fire
  automatically. Aim alone does not fire. Released Shoot taps are discarded;
  Aim release, disabled input, menus and stun cancel the pending handoff.
- Slide also routes un-aimed left-click through normal weapon fire. Its momentum
  and slide clip continue. On Slide exit, held fire stops unless Aim remains held;
  the same held button never synthesizes a melee press.
- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings;
  `../BuildArtifacts/MeleeAndSlideFireBuild.log`. Unity compilation also passed.
- Automated PlayMode: **83/83 passed** in 79.61 s: PlayerNormalAttackTests **42/42**
  and PlayerSlideTests **41/41**, job `3638d1559c5b4b8d9ab4b68199c407d9`.
  Production-prefab tests use Input System mouse events to verify actual ammo
  consumption after Light/Heavy combos, Shoot held before Aim, no early shots,
  release/cancellation, and shooting during Slide. Ctrl events cover Slide exit
  with/without Aim; animation, momentum and normal melee routing are asserted.
- Runtime behavior was exercised through these PlayMode tests; no separate
  manual visual review was performed. No prefab bindings changed. TestSkill was
  saved before tests under the user's existing authorization.

## Slide facing follows Aim (2026-10-31)

- `PlayerMovementCC.HandleFacing` follows gameplay camera yaw throughout Slide,
  including Free Look, with main-camera planar forward as fallback. Existing
  smoothing and Rotate locks apply; momentum and steering are unchanged.
- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings.
  Log: `../BuildArtifacts/SlideAimBuild.log`. Unity also compiled the runtime,
  Editor fixture and test bridge successfully.
- Automated PlayMode: **78/78 passed** in 70.95 s: PlayerSlideTests **41/41** and
  PlayerNormalAttackTests **37/37**, job `61c54e1f8f534f1383b6a0182c50ca5b`.
  Facing coverage includes root/nested peers, changing camera yaw/pitch, the
  production Roma prefab with Aim on/off, Rotate locks, retained slide momentum
  and the active Roma_Slide clip. Existing collision/stamina/reload tests pass.
- The initial run exposed five fixture setup failures: replacing temporary
  InputSettings makes InputManager destroy the old settings. The slide fixture
  now saves/restores its two changed options on the original settings, matching
  the normal-attack fixture, instead of replacing/destroying the shared object.
  The complete passing rerun above includes all five previously failing cases.
- Runtime checks use actual PlayMode movement and the production prefab; no
  separate manual visual check was performed. No scene/prefab bindings changed.

## Held Aim after melee (2026-10-31)

- `PlayerInputHandler` retains Aim pressed during an active melee combo and
  retries admission until melee finishes. Releasing Aim, disabling input,
  menu/pause and control blocks discard the pending request. This does not queue fire.
- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings;
  Unity compilation also completed with `scriptCompilationFailed=false`, and
  both the runtime change and new Editor fixture methods were loaded.
- Automated PlayMode: `PlayerNormalAttackTests` passed **37/37** in 43.61 s,
  job `7665bd5b11c3489c9c0e87771aba580d`. Production-prefab Input System tests cover
  Light with a queued action, Heavy, release, disabled input, menus, stun, and
  held left mouse resuming Aim without firing. Existing attack/target tests pass.
- Runtime: the automated checks exercise real input bindings and melee playback;
  no separate manual camera/animation visual check was performed. No prefab
  bindings changed. TestSkill's existing unsaved edits were saved with explicit
  user approval before Test Runner started.
- Console: PrefabPalette path-initialization/asset-path errors appeared after
  compilation; these were separate from compilation and did not fail the tests.

## TestSkill damage-number prefab binding (2026-10-31)

- The current scene VfxSpawner had numberPrefab=null with SpawnVfx enabled.
  Assigned the existing Damage Number (Mesh) prefab and saved TestSkill via Unity.
- Runtime presentation probe: after entering Play Mode, SpawnDamageNumber at the
  enemy position with test value 123 created one active DamageNumber clone (0 -> 1).
  No gameplay damage was applied by this probe. Editor was left in Play Mode.
- Existing Console errors before this change show a missing status-locomotion
  ClipTransition during Stagger/ChainReady; this can interrupt the real hit path
  before number spawning. This setup check does not validate that separate path.
- No C# changed, so no compilation/build or automated test run was required.
  Updated PREFABS_AND_AUTHORING.md with the scene binding and presentation flags.

## Hitbox resize stalls from marker-name asset searches (2026-10-31)

The previous preview-only benchmark did not include changed-marker merging.
Live capture during the user's drag found ten source-resolution samples costing
205–239 ms. A separate benchmark using cloned Hitbox/Timeline sessions reproduced
226.53 ms per changed MergeHitbox; one StringAsset.Find cost 19.52 ms. The six-hit
sequence resolved all twelve marker names through AssetDatabase.FindAssets on
every merge. Moving the marker itself, including Undo recording, cost 0.029 ms;
Snap was off. This explains the bar lag rather than frame quantization.

MergeHitbox now retains existing event-name references before removing markers,
prefers each marker's original matching reference, and reuses current sequence
references for new markers. Missing kinds still use StringAsset.Find, at most
once per distinct kind per merge. Callback, ID, sorting and save behavior remain
in the existing merge path; no package or runtime source was edited.

- Compilation: Unity Editor compilation completed with failed=false and no errors.
- Added HitboxMergeReusesBoundNameAssetsForMovedAndNewMarkers to cover retaining
  exact bound references across timing edits and insertion, without source writes.
- Validation pending: the post-change benchmark eval timed out before producing
  merge-after.json. The requested TimelineAuthoringRunnerTests batch reports running
  but has no results yet; a blocking Editor dialog has not been ruled out. Do not
  infer a post-change speedup or test pass from the earlier measurements. The user
  was asked to Cancel any Save/Discard/Cancel dialog to retain the unsaved draft.
- No default-assembly build or PlayMode run applies to these Editor-only changes.

Evidence: `../BuildArtifacts/HitboxDragAudit20261031/` at repository-parent level,
including live-profile.json, before-summary.json and pre-fix.json. The latter
captures the user's latest unsaved draft after the live drag capture.

## Timeline performance: preview, reads, Details and Scene (2026-10-31)

- Forward Hitbox drag samples advance unchanged VFX; reverse seeks, changed
  inputs and release perform canonical full samples. Invalidating cached inputs
  retains the pending release sample; Stop explicitly cancels it.
- Read-only GUI/Scene/preview passes share source resolution within the pass.
  Details shares one SerializedObject, refreshing before each property section.
  Scene geometry is drawn once per shape in gray/yellow/green priority order;
  interactive controls retain their original traversal order.
- Compilation: Unity Editor compilation passed after the final change. Only
  Editor/test sources changed; the default-assembly build does not apply.
- Automated EditMode: full TimelineAuthoringRunnerTests passed **190/190** in
  207.26 s, covering Save/Undo, copying, actual IMGUI input and preview behavior.
  After strengthening cache-invalidation/release handling, HitboxForwardScrub
  passed **2/2** in 1.92 s. No new PlayMode run; no runtime code changed.
- Live Roma Action 3 measurement: 12 consecutive scheduled preview samples,
  normalized 0.481 through 0.492, averaged **32.16 ms full vs 4.88 ms incremental**.
  All 12 incremental samples reused VFX, with the cadence gate disabled so this
  does not measure the pose-only deferred path. Ten source reads per scope,
  averaged over 40 scopes, measured 3.82 ms uncached vs 0.14 ms shared. These are
  local method timings, not whole-Editor frame times or allocation measurements.
- Before the final visual probe, Timeline/Hitbox sessions and all three original/
  working owner pairs matched the pre-change snapshots exactly; no Save was issued.
- A temporary MCP diagnostic attempted JSON serialization of Scene outline
  matrices and recursed inside Json.NET, terminating the Editor after tests and
  measurements. That diagnostic is not project code. The user reopened Unity;
  the recovered Editor reports ready with no Console errors. Restored Roma
  Action 3 and playhead 0. All three source assets and working copies match the
  original JSON exactly. Recreated session marker IDs and baseline instance IDs
  differ as expected after restart; authoring values are unchanged. This verifies
  Timeline data, not every previously unsaved Scene edit or the lost Undo history.
- Live Scene draw queue at normalized 0.28 contains six shapes exactly once:
  four inactive, one selected inactive, one active, ordered gray/yellow/green.
  Final foreground screenshot verification was unavailable because another app
  held the screen; no final visual-parity claim is made.

Evidence is in `../BuildArtifacts/TimelineFourOptimizations20261031/` at repository
parent level: before.json, benchmark.json, source-benchmark.json and tests-summary.json.

## Animation/VFX HitStart–HitEnd connectors (2026-10-31)

Paired Hit markers now have a translucent connector behind the existing green
start and red end markers. Drawing uses the same viewport and preview-drag
coordinates as the endpoints, pairs Main/Cutscene independently, and adds no
controls or input handling.

- Compilation: Unity Editor compilation passed. Hot Reload briefly reported the
  helper missing between the two file edits; the completed Unity compilation and
  live rendered connectors confirm the final code loaded successfully.
- Visual Editor check: the open Roma Action 3 timeline shows all six connectors
  with unchanged green/red caps. Evidence:
  `../BuildArtifacts/HitboxLinks20261031/timeline.png`.
- Automated/PlayMode: not rerun for this drawing-only addition. Marker editing,
  Save/Undo, runtime data and hitbox timing are unchanged. Existing dirty work
  remains unsaved.

## Hitbox edge precision and grab offset (2026-10-31)

The user clarified that edge movement felt stepped, rather than delayed. Live
Snap was already off. Resize formerly used absolute pointer time despite a
20-pixel-wide grab area and a four-pixel drag threshold, allowing an initial
jump. Edges now accumulate mouse displacement from their original time and
begin after more than one horizontal pixel. Shift applies 0.1 sensitivity and
temporarily bypasses frame snap, without changing the Snap preference.

- Compilation: Unity Editor/test compilation passed; no default assembly changes.
- Automated EditMode: `HitboxWorkspaceLayoutAndInput` passed **1/1** (19.27 s).
  Actual mouse events grab four pixels off-center, move two pixels with Snap off,
  switch to Shift while Snap is on, and assert exact sub-frame time plus single
  Undo/Redo. Normal click selection and the existing layout/input checks pass.
- Preservation: the open Hitbox and Timeline drafts match the pre-test snapshot,
  remain dirty, and only the user's original window remains open. Restored the
  normalized playhead to 0.6330609. No production assets were saved.
- Runtime: no PlayMode test was run for this Editor input change.

## Hitbox timeline resize responsiveness (2026-10-31)

The live Roma draft measured about 33 ms per full scrub sample, versus 0.22 ms
for resolving all six group bases and 0.012 ms for their activity checks. The
dominant cost was full animation/VFX resampling, not Hitbox window lookup.
Hitbox drags now keep pose sampling responsive while coalescing VFX restarts to
at most 15 Hz, with a final exact sample after release. Full validation waits
until drag completion, unchanged marker moves skip redundant Undo snapshots,
and read-only Hitbox GUI/Scene passes use the existing display-status cache.

- Compilation: Unity Editor/test compilation passed. No default assembly sources
  changed, so CheckAssemblyBuild.ps1 does not apply.
- Automated EditMode: **7/7 passed** across HitboxDragPreview (2),
  HitboxWorkspaceLayoutAndInput (1), HitboxGroupClipboardMenuUndoRedoAndSaveAll
  (2), and PreviewStillSamplesPoseAndCrossedVfxWhenWindowRepaintIsThrottled (2).
  The workspace test now sends actual end-handle MouseDown/Drag/Up events,
  including repeated unchanged input, then verifies single-operation Undo/Redo.
  New preview coverage checks latest pose, forward/backward VFX release flush,
  release with no active particles, source isolation and Stop cleanup.
- Live measurement: full resampling 34.38 ms versus 3.34 ms for a pose-only sample
  while VFX waits. This is an eight-iteration local timing comparison, not an FPS
  measurement; full VFX work still occurs at the coalesced cadence.
- Preservation: Hitbox draft, Timeline draft and all three source/working owner
  pairs matched their pre-test snapshots. Existing dirty work remains unsaved.
- Runtime: no PlayMode tests were run; this changes Editor preview scheduling.

Evidence: `../BuildArtifacts/HitboxDrag20261031/benchmark.json`, `before.json`
and `owners-before.json`.

## Active Hitbox green has highest priority (2026-10-31)

Scene outline priority is now inactive gray, selected inactive yellow, then
active green. Selected active shapes and their Resize Collider handles remain
green; the SELECTED label and manipulation handles still identify the selection.
Timeline selection borders are unchanged.

- Compilation: Unity Editor compilation passed (Editor-only sources; no default
  assembly build needed).
- Automated: `HitboxWorkspaceLayoutAndInput` passed 1/1 (18.5 s).
- Live preview: actual Editor screenshots in
  `../BuildArtifacts/HitboxColors20261031/selected-active-priority.png` and
  `overlapping-selected-priority.png` verify green both when the active group is
  selected and when an identical inactive copy is selected. Restored the prior
  inspected selection and normalized playhead 0.2733258 after verification.
- Runtime: no PlayMode tests; changes affect Editor drawing only.

## Overlapping Hitbox copy outlines (2026-10-31)

Live Roma Action 3 had Group01 active with four inactive copies at identical
transforms and dimensions. Drawing those copies later covered the active and
selected wireframes. Repaint now redraws active outlines, then the selected
outline, without reordering or repeating interactive controls.

- Compilation: Unity Editor compilation passed. Default-assembly validation is
  not applicable to these Editor-only source changes.
- Automated: `HitboxWorkspaceLayoutAndInput` passed 1/1 (17.44 s).
- Live preview: captured the actual Editor pixels through Unity's Editor API.
  `../BuildArtifacts/HitboxColors20261031/active.png` shows the active box green
  over its inactive copies; `selected.png` shows the selected box yellow with
  the Hit 2 ACTIVE label. Both use the same production geometry and playhead.
  Restored Group01 selection and normalized time 0.2851953; the window is clean.
- Runtime: no PlayMode test was run; this changes only Scene wireframe drawing.

## Hitbox selection and active colors (2026-10-31)

Selected Hit bars now have a yellow border on all four sides, independent of
their active green fill. Selected Scene shapes and resize handles use the same
yellow; ACTIVE/INACTIVE remains explicit in the Scene label.

- Compilation: Unity Editor compilation passed; only Editor sources changed,
  so the default-assembly build check does not apply.
- EditMode: `HitboxWorkspaceLayoutAndInput` passed 1/1;
  `CachedStatusFollowsTimingUndoRedoAndSave` passed 2/2;
  `PreviewStillSamplesPoseAndCrossedVfxWhenWindowRepaintIsThrottled` passed 2/2.
  The latter two each run directly and through the test-assembly bridge.
- Live Editor: rebound the existing Roma window after the test scene reload and
  restored its normalized playhead to 0.299727529; it remains clean. No test
  windows remain. Scene-camera capture does not verify the Editor's GUI overlays,
  so final visual appearance is not independently screenshot-verified.
- Runtime: no PlayMode test was run for this drawing-only change. Console also
  reported Unity Connect token-exchange network errors, unrelated to Timeline.

## Hitbox Group Copy/Paste (2026-10-31)

The Hitbox Group clipboard copies Follow/Bone and all shape settings into an
independent group assigned to the destination Hit. Coverage checks same-Skill
and cross-Skill copies, separate payloads sharing Hit timing, repeated paste
isolation, unique keys, clicked-Hit menu identity, missing/stale targets,
Undo/Redo, Save All/reload and real Copy/Paste button input.

- Compilation: Unity Editor and test assemblies compiled successfully. Only
  Editor/test sources changed; the default-assembly build check is not required.
- Automated EditMode: **11/11 passed** for `HitboxGroupClipboard` (18.21 s).
  This includes five data cases exposed directly and through the test-assembly
  bridge, plus one GUI case. The existing `HitboxWorkspaceLayoutAndInput` also
  passed **1/1** (17.67 s), covering wide/narrow layout, selection and editing.
- Cleanup: the first run reached successful feature assertions but failed in
  teardown for hidden EditorWindows. Cleanup now calls `Close()` only when a
  host exists; shown test windows still close normally. Temporary assets and
  hidden windows left by that failed run were removed.
- Runtime: no PlayMode or standalone player build was run for this Editor-only
  change. Save validation and the runtime data format are unchanged.

Authoring instructions are in `ARCHITECTURE/ANIMATION_VFX.md`. Evidence is under
`../BuildArtifacts/HitboxGroupClipboard20261030/`: `clipboard-tests-final.json`
and `layout-test-final.json`. `live-final.json` confirms the open Roma Timing
and Hitbox drafts and their source/working assets match the pre-task snapshot,
remain unsaved without a conflict, and retain the prior playhead position.
No test window hosts remain open.

## Timeline display cache and preview scheduling (2026-10-30)

`AnimationTimelineAuthoringTests.Performance.cs`, exposed through
`TimelineAuthoringRunnerTests`, covers cached dirty status across Undo/Redo/Save,
external source conflicts and unnotified edits, VFX placement edits without an
active preview, detached slot rejection despite a warm cache, every serialized
cue field, independent Main/Cutscene adapters, and pose/VFX sampling while window
repaint is throttled. Save and source-switch guards must bypass display caches.

The runtime-Bone fixtures explicitly select Runtime Character for runtime-owner
validation and select runtime mode in the picker when testing absent/ambiguous
owners. Timeline Character has been the default authoring scope since the prior
Bone Picker update; the old fixture assumptions no longer matched that contract.
Production Bone Picker and runtime-owner resolution are unchanged by this work.

Compilation: Unity Editor compilation passed. Required `CheckAssemblyBuild.ps1`
passed with 0 errors and 111 warnings, including existing dependency-version and
unused-field warnings. Artifacts are outside Assets at
`../BuildArtifacts/TimelineOptimization20261030/`.

Automated EditMode: `TimelineAuthoringRunnerTests` passed **182/182** (206.5 s),
including the eight new cache/comparison/preview cases. This covers Save All,
Undo/Redo, external conflicts, source switching, marker dragging, Main/Cutscene
isolation, VFX placement and preview cleanup. The first run exposed stale
runtime-Bone fixture assumptions and a missing VFX test lifetime; those fixtures
were corrected. Main-thread MCP requests during that first run also timed out
and logged errors into two tests. The clean rerun used background test-status
polling and passed without Console errors.

Automated PlayMode: `TimelineDraftRuntimeTests` passed **2/2** (4.04 s): a saved
draft runs through the runtime binder/presenter, and the Aires party-command
jump retains its authored height. No separate manual playthrough or standalone
player build was performed.

Local measurement on the same open Roma Action 3 draft with ten VFX entries:
fresh `HasVfxChanges` averaged **1.518 ms before / 0.384 ms after** over 12 warm
calls. After the change, refreshing the entire display status averaged 0.950 ms;
reusing it averaged 0.000050 ms over 2,000 reads. These are Stopwatch method
microbenchmarks, not whole-window frame-time/FPS measurements or allocation
measurements. See `performance-final.json` for the measured scope.

The user's open Roma draft was preserved across Test Runner scene reloads and
rebound to the restored authoring target. Source assets, working Timing/Hitbox
data, all ten VFX entries and slots, and their transforms match the pre-test
snapshot (working Action 3 differs only in equivalent null callback padding).
The clean Parry session was recreated with identical data. The draft remains
unsaved with no conflict, and the playhead was restored to 0.6081795.
Evidence: `editmode-final.json`, `playmode-final.json`, `live-after-check.json`
and `performance-final.json` in the artifact directory above.

Follow-up: UI test cleanup now calls `EditorWindow.Close()` after releasing its
drafts. Destroying the window object alone left six native hosts displaying
"Failed to load"; those orphaned test hosts were closed. Unity compilation
passed, and `StandardSkillParryDetailsLayoutAndInput` passed **1/1** after the
cleanup change. Live inspection confirmed zero remaining test hosts and the
original Roma window/draft intact (`window-cleanup-check.json`). No gameplay
sources changed in this follow-up; the default-assembly build and PlayMode
tests were not repeated.

## Restore original FBX animation references (2026-10-29)

- Rebound all three Roma Auto Attack execution Skills directly to the matching
  Action subassets in Roma_AutoAttack_Test.fbx. Only clip references were changed.
- Kept the current importer ranges found in the Editor: 0–16, 17–56 and 57–130.
  Existing normalized timeline markers, combo behavior and hitbox data were retained.
  The previous corrected `.anim` assets remain available but are no longer assigned.
- No tests, Play Mode run or build were performed, per the user's instruction.
  No C# sources changed. MELEE_COMBO.md documents the active FBX bindings.

## Complete each melee Action before consuming a single buffered press (2026-10-29)

- MeleeComboSession caps its pending input at one action. QueuePress and opening
  the chain window only record input; NotifyStepCompleted is now the only path
  that advances/repeats a step. Authored input-window expiry and final-step repeat
  eligibility remain in force. Interrupt/restart clears the pending action.
- A burst during Action 1 produces Actions 1 and 2, then stops. Another press
  during Action 2 is needed for Action 3. Continuous rapid input plays 1/2/3 at
  their full clip durations without interrupted playback signals.
- **Compilation:** required CheckAssemblyBuild.ps1 passed with 0 errors and
  110 existing warnings (38.58 s). Unity gameplay/Editor/test compilation passed.
- **Automated EditMode:** all 27 distinct MeleeSkillIntegrationTests passed
  across the batch and focused rerun (the runner also exposes duplicate bridge
  cases). Existing early-chain assertions were updated to require completion.
  The host-reuse test now warms the graph before crossing the end time instead
  of manually emitting completion without actually exiting the animation state.
  Buffer saturation, expiry, repeat, interruption, parry and hitbox reuse pass.
- **Automated PlayMode:** all 31 distinct PlayerNormalAttackTests passed across
  the batch (30/31) and focused rerun (1/1). New production-input cases burst 20
  clicks and spam every frame, assert exact step order, no interruptions, and
  playback duration at least clip length minus a 40 ms frame-dispatch tolerance.
  The existing arm-animation smoke test now samples at 0.25 s: trimmed Action 3
  intentionally holds that arm still for its first 0.12 s, previously obscured
  by the early transition blend. Target retention and all three ground returns pass.
- **Runtime scope:** these PlayMode tests use the production Player/Roma prefab,
  input events, Animancer and melee execution. No additional manual playthrough
  or standalone build was performed. No prefab, clip or timing-asset edits.
- MELEE_COMBO.md documents completion-only advancement and the one-action buffer.
  Evidence: `../BuildArtifacts/MeleeCompleteBeforeChain/` (batch and rerun JSON).

## Roma Action 3 trimmed to frames 60–130 (2026-10-29)

- Changed only Action 3's FBX importer start frame from 14 to 60, keeping its
  end at 130. Regenerated its corrected `.anim` in place with the existing GUID.
  Native duration is now 2.3333335 seconds; Actions 1/2 remain 0–17 and 14–60.
- Remapped Action 3's HitStart/HitEnd from source frames 62/100 to normalized
  2/70 and 40/70. No VFX/audio cues were present to retime. Combo chain windows,
  hitbox shapes and other Skill settings remain unchanged.
- Compilation: Unity Editor/test assemblies compiled successfully. No default
  Assembly-CSharp source changed; no default-only build or standalone build run.
- EditMode: RomaAutoAttackGroundingTests **6/6 passed**, including the new start
  frame and marker assertions, source-pose preservation and return blends.
- PlayMode: PlayerNormalAttackTests.Roma **4/4 passed**: production three-click
  combo plus return-to-Idle after each Action with actual mesh-floor assertions.
  No separate manual playthrough was performed for this trim.
- The open Timeline retained a stale, unedited draft with no live authoring
  target. Backed it up, confirmed no timing/Hitbox/VFX edits, and refreshed its
  working source to the new clip/timing instead of committing stale data.
- MELEE_COMBO.md now documents the new range/duration and source-frame hit timing.
  Evidence: `../BuildArtifacts/RomaAction3Trim/` (test results and before snapshots).

## Roma Auto Attack returns to Idle without sinking (2026-10-29)

- Reproduced a roughly 1.5 m visual dip when Action 1 faded to Battle Idle while
  the player root stayed at Y=0.065. Isolated mixing reproduced it with root
  motion both enabled and disabled. The attack's root/trajectory bases differ
  from Idle; both levels require rebasing with child-transform compensation.
- Three derived `.anim` clips now drive the existing execution Skills and their
  Timeline entries. Source importer ranges remain 0–17, 14–60 and 14–130 at 30 fps.
  Durations remain 0.5666667, 1.5333333 and 3.8666668 seconds. JSON comparison of
  each Skill before/after confirms that only its clip reference changed.
- Imported compressed quaternion playback needs sampling before conversion to
  editable clips. Direct curve copies failed pose-preservation checks. The final
  builder samples rotation at 240 Hz, collapses only constant quaternion groups,
  preserves position keys/tangents and copies Animator root-motion curves. More
  aggressive key reduction was rejected by the pose tests and is not included.
- **Compilation:** Unity compiled the Editor builder, fixtures and test bridge
  without errors. No default Assembly-CSharp source changed, so the default-only
  CheckAssemblyBuild.ps1 was not required. No standalone player build was run.
- **Automated EditMode:** RomaAutoAttackGroundingTests passed **6/6**. Checks all
  source ranges, duration/settings/events, root-motion curves, Skill bindings,
  181 full-rig pose samples per clip (bone positions within 5 mm), and 41 return
  blend weights per Action with root motion on/off (mesh above capsule floor).
- **Automated PlayMode:** PlayerNormalAttackTests passed **29/29** on final clips.
  Includes production player/input returns after Actions 1, 2 and 3, full combo,
  nearest target selection, target retention, camera-facing and gun input.
- **Runtime:** TestSkill separately reached each requested final Action and
  returned to Idle. Minimum world-space Roma_Body vertex Y during return was
  **0.03328 / 0.04041 / 0.02777 m** for Actions 1/2/3, above the floor at Y=0.
  Reviewed the three return-blend captures. Reset the trial and left Play Mode
  ready with test controls closed. Final Console error query returned zero.
- Updated MELEE_COMBO.md with source/derived clip ownership and the Edit Mode
  rebuild menu. The original FBX and its importer settings were not modified.

Evidence: `../BuildArtifacts/RomaAutoAttackGroundFix/` contains `edit-tests.json`,
`play-tests.json`, `skill-preservation.json`, `live.csv`, `live-summary.txt` and
`action1-return.png` through `action3-return.png`. The live probe is
`AgentScripts/RomaGroundFixLiveProbe.cs` (outside Assets).

## Melee facing follows the selected target beyond 4 m (2026-10-29)

- Found a mismatch: shared nearest selection allowed targets within 30 m, while
  PlayerInputHandler still passed the legacy 4 m assist cutoff to initial facing.
  Beyond 4 m it chose camera-forward and captured no melee-facing target.
  Shared selection now owns the range; the input path passes no additional range
  cutoff when a selector exists. LOS and target validity still apply. Damage
  hitboxes and movement remain unchanged; the serialized fallback field is retained.
- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors / 110 existing warnings;
  Unity compiled the updated Editor fixture and gameplay source successfully.
- Automated PlayMode: PlayerNormalAttackTests passed 26/26. The 6 m regression
  explicitly verifies rejection by the former 4 m check, turns the camera 180 degrees
  away, and confirms real left-click input faces the selected target anyway.
- Runtime: at the user's sampled 3.23 m position the existing path faced correctly.
  After the fix, a separate TestSkill probe placed Player 6.000 m from GRS02 and
  facing away; the production melee request changed target-angle error from 180
  to 0 degrees, started the combo, and captured the same target handle.
- Reset the trial/camera after verification and left Play Mode ready. No prefab,
  scene, clip, hitbox edits or standalone build. MELEE_COMBO.md documents the change.

Evidence: `../BuildArtifacts/melee-facing-range-build.log`,
`melee-facing-range-tests.json`, `melee-facing-range-live.json`.

## Nearest player target outside Aim (2026-10-29)

- Without accepted right-mouse Aim, shared player targeting picks the closest
  eligible hostile by context-position distance in all directions, including
  off-screen/behind-camera actors. It preserves the existing 30 m search range,
  life/faction/targetability checks, and uses player-origin LOS. With Aim active,
  existing reticle scoring, camera LOS and screen-space hysteresis apply. Action
  LOS uses the same origin as selection. Active melee retains its original target.
- Compilation: required `CheckAssemblyBuild.ps1` and Unity compilation passed;
  0 errors / 110 existing assembly warnings. Editor fixture and test bridge compiled.
- Automated PlayMode: `PlayerNormalAttackTests` passed 26/26. New cases exercise
  nearest versus centre-screen priority, enemies behind the camera, camera orbit,
  real Aim input/release, distance changes/stable ties, dead/occluded/out-of-range
  candidates. Existing three-Action retention now includes a closer competing
  enemy. Input, shooting, target loss and movement-facing regressions also pass.
- Runtime: TestSkill selected GRS02 at 2.50 m while un-aimed, including after a
  180-degree camera orbit. Accepted Aim and camera alignment selected Rector at
  12.68 m; releasing Aim restored GRS02. The complete check reported PASS.
- Cleanup: restored camera/input settings, removed the synthetic input device,
  reset the trial and left TestSkill in Play Mode with controls closed. Console
  retains one probe-setup exception from initially assuming the harness's Rector
  property always identifies the farther actor; the probe now discovers it from
  the active enemies. No gameplay errors occurred during the passing run.
- No prefab/scene/animation changes or standalone execution. The current behavior
  is documented in MELEE_COMBO.md, CAMERA.md, and AI_AND_TARGETING.md.

Evidence: `../BuildArtifacts/nearest-target-build.log`, `nearest-target-tests.json`,
and `nearest-target-live.txt`. Live reproduction uses
`AgentScripts/MeleeFacingTrial.cs`, entry `MeleeFacingTrial.RunSelectionModes`.

## Shared target retained for the whole melee combo (2026-10-29)

- `PlayerTargetingController` now keeps its committed target while the owning
  MeleeController combo is active. Camera rescoring cannot change the shared
  target/arrow between Actions. Target loss leaves the combo without a target;
  selection resumes after completion/interruption. Temporary camera unavailability
  hides the target presentation without discarding the locked actor.
- Compilation: required `CheckAssemblyBuild.ps1` passed, 0 errors / 110 existing
  warnings. Unity compilation passed for the Editor fixture and test bridge.
- Automated PlayMode: `PlayerNormalAttackTests` passed 20/20. Covers all three
  Actions retaining the original target while a competitor occupies the reticle,
  release and fresh acquisition after combo end, interruption, Light/Heavy,
  targetless combos, dead/disabled/destroyed targets, recycled actors, off-screen
  indicator suppression, camera loss/recovery, and previous input/weapon cases.
  Facing recovery assertions now allow elapsed smoothing time rather than a
  frame count, avoiding frame-rate-dependent failures.
- Additional EditMode: `PlayerTargetingLifecycleTests` passed 2/3. Its unchanged
  disable/enable case expects normal MonoBehaviour lifecycle callbacks during
  EditMode object creation, so it sees an empty registry. It does not instantiate
  the changed targeting controller. Invoking that exact case in Play Mode passed;
  the registry/context production code and old fixture were not changed.
- Runtime: the TestSkill probe orbited the camera 49.30 degrees, queued all three
  real Actions, and observed the same GRS02 target every sampled active frame.
  Initial orbit facing error peaked at 0.817 degrees. Action 3 and natural combo
  completion were confirmed. Console had no errors afterward.
- Restored devices/input settings/camera, reset TestSkill, and left Play Mode
  ready with controls closed. No scene/prefab/animation assets changed; standalone
  execution was not checked. MELEE_COMBO.md and CAMERA.md describe the behavior.

Evidence: `../BuildArtifacts/melee-target-lock-build.log`,
`melee-target-lock-tests.json`, and `melee-target-lock-live.csv`.
The updated live probe is `AgentScripts/MeleeFacingTrial.cs`.

## Player melee facing ownership (2026-10-29)

- Compilation: required `CheckAssemblyBuild.ps1` passed with 0 errors and 110
  existing warnings. Unity also compiled the Editor fixture/test bridge.
- Automated PlayMode: `PlayerNormalAttackTests` passed 17/17. Added coverage for
  Light/Heavy following the original moving target after camera orbit, buffered
  clicks retaining that target, no-target/dead/disabled-target heading retention,
  recycled-target rejection, and normal facing after completion/interruption.
  Existing input, shooting, three-action clip, and target-validation cases pass.
  Target fixtures sync physics before selection and use `HealthSystem.Die()` to
  exercise the actual life-state contract, rather than only setting HP to zero.
- Runtime: in TestSkill, real `PlayerInputHandler.OnFire` callbacks and camera
  look input turned the camera 49.30 degrees while the reticle switched to another
  enemy. Player stayed facing the original GRS02 target (maximum sampled planar
  error 0.699 degrees), advanced to Action 2, and completed normally.
- Restored input settings/devices, reset the trial, and restored camera yaw/pitch.
  TestSkill remains in Play Mode with test controls closed. No prefab or animation
  assets changed. No standalone build or physical-mouse trial was run.
- Console retains two diagnostic-probe exceptions from initial attempts with no
  reticle target. After aligning the test camera, the complete live check passed;
  no gameplay/compilation errors occurred during that successful run.

Evidence: `../BuildArtifacts/melee-facing-build.log`, `melee-facing-tests.json`,
and `melee-facing-live.csv`. The live check is reproducible through the
outside-Assets `AgentScripts/MeleeFacingTrial.cs`. Behavior is documented in
SYSTEMS/MELEE_COMBO.md and SYSTEMS/CAMERA.md.

## Roma combo Timeline authoring (2026-10-29)

- Added an EditorOnly authoring wrapper at
  `Assets/Tests/RomaAutoAttack/Roma_AutoAttack_Timeline.prefab`, containing the
  existing Roma model and `SetAnimationVfxData` bound to the runtime combo.
  Opened it in Prefab Mode and the project's Animation Event VFX Timeline.
- Inspected/scrubbed all three actual Timeline entries: each resolves Roma's
  Animator, its corresponding FBX Action, authored HitStart/HitEnd and Chain
  Window with zero validation issues or pending edits. The Hitbox picker also
  lists all three under Light. Visually inspected the live Timeline window.
- Automated EditMode: `ComboDraftKeepsOwnerAndExecutionSkillIsolated` passed
  2/2 through its fixture and existing runner bridge, checking draft isolation
  and commits to combo timing versus child execution data.
- Compilation: no runtime/Editor assembly source changed; the outside-Assets
  authoring helper compiled in memory through Unity MCP. No assembly rebuild
  was required. No PlayMode/standalone rerun was needed for this preview setup;
  gameplay assets and runtime behavior were not changed in this pass.
- Left Edit Mode with the authoring prefab and Action 1 open, no pending
  Timeline draft. The main TestSkill scene remains unchanged. Console reported
  no errors. Instructions are in SYSTEMS/MELEE_COMBO.md.

Evidence: `../BuildArtifacts/RomaAutoAttack/timeline-window.png`,
`timeline-entries.json`, and `timeline-tests.json`.

## Roma AutoAttack three-action trial (2026-10-29)

- Assets: Roma Light now references a dedicated three-step combo, each with its
  own execution Skill/payload and the existing Action_1/2/3 FBX subasset.
  The authored 0–17, 14–60 and 14–130 frame ranges were retained as requested.
  Only the Light reference changed in Roma's profile; Milano and Heavy retain
  their previous assets. The new combo passes `ValidateMelee`.
- Compilation: Unity compiled the updated Editor fixture and test bridge with
  no errors. No default Assembly-CSharp source changed in this asset-authoring
  pass, so `CheckAssemblyBuild.ps1` was not required again.
- Automated PlayMode: `PlayerNormalAttackTests` passed 12/12. The added case
  drives all three real clips through input, verifies changing Roma bone poses,
  rejects final-step repeat, checks unchanged ammo and Milano's original combo.
- Live TestSkill: synthetic input through `PlayerInputHandler.OnFire` played
  Action 1, 2, 3 in order, then ended. Each step damaged the test enemy once:
  50000 -> 49986.14 -> 49972.27 -> 49958.41; ammo stayed 30. Real camera captures
  of the first kick and third flip were visually inspected. Native root motion
  moved the player to approximately (-0.74, 0.06, -4.59) in this camera/facing
  setup; no target-pull or displacement tuning was added. Hit windows and the
  inherited front Box remain trial values, not final combat balance.
- Cleanup: temporary input devices/settings were restored and actors reset to
  the configured spawn positions. TestSkill was left in Play Mode with controls
  closed and Player input active; F1 opens the test controls. Final Console had
  no gameplay errors. No standalone build or manual physical-mouse trial ran.

Evidence: `../BuildArtifacts/RomaAutoAttack/` contains `playmode-tests.json`,
`live-trial.txt`, action screenshots, the sampled pose sheet, and the previous
Roma profile. Reproduction/authoring helper: `AgentScripts/RomaAutoAttackAuthoring.cs`.

## Left-click basic attack (2026-10-29)

- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings;
  Unity also compiled the Editor fixture and dedicated PlayMode test bridge.
- Automated PlayMode: `PlayerNormalAttackTests` passed 11/11 using the production
  Player prefab, Roma definition, real Input System mouse/keyboard events and
  persistent UnityEvent bindings. Coverage includes buffered Light steps, no
  hold-to-repeat, Heavy on E, aimed gunfire, release/disable cleanup, rejected Aim,
  menu/stun gates, and soft targeting with root/nested health, range and walls.
- Automated EditMode: `MeleeSkillIntegrationTests` filter passed 52/52 (26 cases
  through both the fixture and its existing runner bridge), including actual
  hitbox damage, contact filtering, animation lifecycle and combo buffering.
- Runtime: the PlayMode checks evaluated the actual Roma model and existing
  Light combo. No manual TestSkill mouse trial or standalone build was run;
  animation/art and combo data were not changed. Profiles lacking both Light
  and fallback basic-attack skills still cannot perform a Light attack.
- The first combined PlayMode run exposed temporary InputSettings cleanup in
  the reused fixture. The new fixture now restores settings in place and the
  complete rerun passed. Console contains one Pipeline test-status-file sharing
  violation; the connector returned complete passing test results afterward.
  No gameplay or C# compilation errors were reported in the final check.

Evidence: `../BuildArtifacts/normal-attack-build.log`,
`normal-attack-playmode.json`, and `normal-attack-melee-regression.json`.
Controls are documented in SYSTEMS/MELEE_COMBO.md and SYSTEMS/WEAPON_SYSTEM.md.

## Close Ally Parry visibility recovery (2026-10-28)

- Reproduction: in TestSkill/GRS02 Skill_2, start Ally 1 about 0.30 m from
  Player so ordinary camera occlusion is already 1. After guard placement and
  recoil, Ally reaches 0.80 m from Player. Before the fix, Left/Right trials had
  57/53 frames with camera occlusion while the guard had arrived and gameplay
  alpha was zero. Residual fade survived shot entry, then camera ownership
  released at 80% Impact and companion occlusion resumed during Impact/Exit,
  reaching 1. This was camera fade, not the warp animation.
- Fix: companion guards are excluded for `ctx.DefensiveParry.IsExecuting`,
  independently of camera-shot ownership. Existing camera alpha releases
  immediately on acceptance; warp alpha and other owners remain independent.
- Compilation: required `CheckAssemblyBuild.ps1` passed with 0 errors and
  110 warnings. Unity compilation, including the Editor fixture/runner, passed.
- Automated PlayMode: `CameraOcclusionFadeRuntimeTests` passed 8/8, including
  root/nested guards beginning while fully occluded, absent camera shots,
  recovery after camera release, unaffected bystanders, preserved warp alpha,
  and normal occlusion resuming after guard execution ends.
- Live rerun: same Left/Right close-ally trials produced 304/310 arrived-guard
  frames with maximum camera occlusion 0 and no incorrectly faded guard frames.
  Both completed the parry combo. The left late-Impact screenshot was visually
  checked. Enemy/skill, profiles, distance, autoParry, controls and yaw were
  restored; temporary actor placement/movement changes were discarded by reset.
- Console: no errors. No standalone build or new EditMode camera batch was
  needed for this fader-only change; runtime checks used Unity Play Mode.

Evidence: `../BuildArtifacts/CameraFadeZLZ/close-before.csv`, `close-after.csv`,
their summary text/screenshots, `close-ally-tests.json` and `close-ally-build.log`.
CAMERA.md and DEFENSIVE_PARRY_TEST.md describe the updated visibility lifetime.

## Camera occlusion on ZLZ characters (2026-10-28)

- Compilation: required `CheckAssemblyBuild.ps1` and Unity compilation passed.
  The check produced 0 errors; Unity also compiled the new Editor fixture and
  PlayMode Test Runner bridge.
- Automated PlayMode: `CameraOcclusionFadeRuntimeTests` passed 6/6. Coverage
  includes root/nested context visibility bindings, concurrent occlusion owners,
  teleport conceal/reveal, legacy ZLZ manager coexistence, unchanged shared
  materials and lighting property blocks, model/weapon refresh, disabled Dither,
  pooling, parry bystander/participant filtering, corridor exit, camera disable,
  and replaced/destroyed visibility bindings.
- Automated EditMode: `DefensiveParryCameraRunnerTests` passed 40/40.
- Live TestSkill: Left and Right Cooperative trials passed with no Player HP
  loss and successful camera return. At the left lens, parked Ally 2 reached
  `_DitherOcclusionAlpha=1`; Player and Ally 1 stayed at 0. After recovery,
  every party actor returned to 0. Both screenshots were visually checked: the
  oversized parked hat no longer blocks the left pair, and the participating
  defenders remain visible on both sides.
- The earlier camera-side validation below records the former shader mismatch;
  this change resolves that limitation without changing the side-selection rules.
- Final Console check reported no errors. No standalone player build was run;
  rendering and runtime validation used the Editor. Profiles, enemy/skill,
  autoParry, input controls and yaw were restored; TestSkill remains ready in
  Play Mode at normal time scale with a clean scene.

Evidence: `../BuildArtifacts/CameraFadeZLZ/` contains assembly logs, automated
test results, `live-results.txt`, and the Left/Right Cooperative screenshots.
Behavior/API/authoring documentation was updated in CAMERA.md,
DEFENSIVE_PARRY_TEST.md, CHARACTER_CONTEXT.md and PREFABS_AND_AUTHORING.md.

## Parry camera sides (2026-10-28)

- Compilation: required CheckAssemblyBuild.ps1 and Unity compilation passed for
  the camera, actor profile, Cooperative HUD and Editor/Test Runner sources.
- Automated EditMode: DefensiveParryCameraRunnerTests passed 40/40, covering
  forced Left/Right, Auto nearest-side and wall clearance selection, participant
  filtering, stable ties, fixed heading/side during movement and profile edits,
  repeated shots, Cooperative framing, HUD ownership/layout restoration, and the
  existing camera/shake/obstruction regressions.
- Live TestSkill: six trials passed: GRS02 Skill_2 with Left, Right, Auto from left,
  Auto from right, and Rector Cooperative with Left/Right. Each retained its side,
  lost no Player HP and returned camera ownership. The normal trial probe waits
  for the complete multi-window animation; an earlier probe ended in the gap
  between hits and incorrectly reported the following shot as failed recovery.
- Visual checks: the left pose reflects position X and Euler Y/Z; the Cooperative
  Spacebar banner moves to the upper left without reversing text. A parked third
  companion can still block the left Cooperative camera in TestSkill. Its ZLZ
  shader uses different fade controls from the legacy ThirdPersonOcclusionFader;
  automatic bystander visibility and shader integration remain outside this change.
  Mathematical framing tests cover both defenders, not arbitrary bystanders.
- Final Console check reported no errors. No standalone player build or separate
  PlayMode Test Runner suite was run; live probes used the running Editor.
- The production GuardSetting asset changes only cameraSide to Auto relative to
  the pre-task snapshot. Test profiles, selected enemy/skill, input mode and camera
  yaw were restored, and TestSkill was left ready in Play Mode.

Evidence: `../BuildArtifacts/ParryCameraSides/` contains the assembly build log,
Test Runner results, `live-final-results.txt`, recovery diagnostics and screenshots.
Authoring and behavior are documented in PREFABS_AND_AUTHORING.md and
SYSTEMS/DEFENSIVE_PARRY_TEST.md.

## Two-Dash chain (2026-10-28)

- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors and 111 warnings
  (dependency-version conflicts and existing source warnings). Unity compilation
  also passed for runtime, Editor fixture and test-assembly sources.
- Automated EditMode: StateHubControlTests passed 10/10, including second-Dash
  admission, third-Dash/recovery denial, continuation and stun precedence.
- Automated PlayMode: 42/42 passed: DashChainTests 6, PlayerSprintTests 18,
  PerfectDodgeTests 12, PlayerSlideTests.DashEntry 5, and
  StateHubRuntimeTests.UiAndDashOwnership 1. New cases cover root/nested peers,
  real Player/Roma animation restart, fresh i-frame duration, movement ownership,
  rejected follow-ups, cancellation, pause, recovery and disable/re-enable.
- Live TestSkill: production Player/Roma accepted the second input 0.159 s after
  the first, restarted Roma_RolL_Forward at normalized time 0, and spent 20
  stamina total. A third input during movement and another immediately after
  completion were rejected without cost. A new Dash succeeded after recovery.
  The probe used SetDashHeld, then restored input, pose and stamina. The scene
  remains in Play Mode. No manual keyboard or standalone-player trial was run.
- Console: only the two deliberately faulting listeners from the passing
  FaultingPresentationDoesNotAbortDeath test were recorded as exceptions;
  the live Dash probe produced no new errors.
- Project-wide metadata scan: 34,196 files checked, 64 errors and 13 warnings.
  Its default report truncates at 50 issues; those reported issues are missing
  script references in untouched assets (including third-party demo scenes,
  Bullet.prefab and DefaultVolumeProfile). These broader reference issues were
  not repaired by this change; a clean project-wide asset scan is not claimed.
  Unity imported the new DashChainTests source and generated its .meta normally.

Evidence: `P:/Game_RB_Project/BuildArtifacts/DashChainBuild/` contains tests.json,
assembly-build-summary.txt, testskill-probe.txt and meta-check.json.
Chain behavior and tuning are documented in
ARCHITECTURE/CHARACTER_MOVEMENT_REFACTOR_PLAN.md and PREFABS_AND_AUTHORING.md.

## Timeline Save All dependency discovery performance (2026-10-28)

Save preflight previously called GetDependencies for all 3,909 project prefabs
on every click. A measured discovery pass took 1,461 ms; a separate breakdown
spent 1,486 ms reading dependencies, with stats/search/closure each under 15 ms.
The new reverse dependency cache warms in short Editor-update slices and
invalidates affected entries on asset imports, moves and deletes. Every Save
still reads current character bindings and validates actual model Bone paths.

- Compilation: Unity recompile passed, with no C# compilation errors. All
  changed sources are Editor-only; CheckAssemblyBuild was not required.
- Automated EditMode: RuntimeBone filter passed 26/26, including four runs of
  the two new cache regressions (direct fixture and test-assembly bridge).
  Coverage includes immediate imports, warm lookups without dependency rereads,
  nested prefabs, variants, changed stats/base-prefab bindings, moves, deletes,
  and a warmed Save rejecting a subsequently removed runtime Bone while keeping
  the pending draft. Existing Save preflight and Bone Picker cases also pass.
- Live Editor measurement: GRS02 Skill_2 discovery returned the same owner and
  took 8.9–13.2 ms with the cache ready. An isolated successful Save All fixture
  with runtime Bone validation took 1,679 ms before and 169 ms after. A query
  immediately after domain reload still took 1,271 ms while completing the cold
  index; the cache does not skip pending validation to hide this startup cost.
- The first test request waited until the user finished saving in Unity; its
  connector call timed out. Test status subsequently reported all four new runs
  passed, and the complete 26-test regression run completed normally. The Console
  retained that Pipeline timeout, with no source errors from this change.
- Play Mode was not rerun: only Editor asset discovery changed. Benchmarks save
  isolated temporary fixture assets, not the user's Skill_2 authoring values.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TimelineSavePerformance/`.
Cache behavior is documented in `ARCHITECTURE/ANIMATION_VFX.md`.

## Parry controls in the Hitbox workspace (2026-10-28)

- Compilation: Unity recompile passed with no Console errors. Changes are in
  Editor sources and the Editor test bridge; default Assembly-CSharp sources
  did not change, so CheckAssemblyBuild was not required.
- Automated EditMode: HitboxParry passed 5/5 (three distinct scenarios; two also
  run through the test-assembly bridge). Coverage includes add/binding, Undo,
  Save All, shared drafts, multi-Hit selection, Rush Loop-to-Hit Impact, and real
  IMGUI drag/seconds/frame input with zoom at 1920 px and 850 px widths. The
  initial coordinate assertion was adjusted for sub-pixel display-DPI rounding;
  the complete suite passed on rerun.
- Regression EditMode: HitboxWorkspaceLayoutAndInput 1/1,
  StandardSkillParryDetailsLayoutAndInput 1/1, DefensiveParryTimelineTests 18/18.
- Live Editor: inspected GRS02 Skill_2 in TestSkill. P2 highlights with Hit 2,
  P1/P3 retain separate Impact markers, and P2 correctly reports its Impact
  marker as off. Pending Timing and Hitbox drafts were compared with their
  pre-change snapshots; no production authoring values were saved by validation.
- Play Mode was not rerun: this change adds authoring controls and does not
  change runtime Parry, damage, animation, or effect behavior.

Evidence: `P:/Game_RB_Project/BuildArtifacts/HitboxParry/` (Editor screenshot and
draft comparison). Authoring instructions are in PREFABS_AND_AUTHORING.md.

## Parry HitLag at ten percent (2026-10-28)

`GuardSetting.asset` changes only `hitLagTimeScale` from 0.175 to 0.1; its 0.5 s
duration and constant blend curve remain unchanged. No C# sources changed, so
the assembly build was not rerun. A live TestSkill GRS02 Skill_2 auto-parry trial
completed three successful parries, sampled global time scale 0.1, measured the
first HitLag at approximately 0.498 real seconds, and returned to scale 1.
Actors were reset to reload the profile and the scene was left ready in Play Mode.

DefensiveParryProductionTests passed 9/10. The dependency check failed because
`Assets/Prefab/GameEnemy/Enemy_B_GR_01 Variant.prefab` references a DefensiveParry
test asset; this numeric tuning does not change asset references. That separate
prefab dependency remains unresolved. Runtime evidence:
`P:/Game_RB_Project/BuildArtifacts/PerfectDodgeScene/parry-ten-percent.txt`.

## Perfect Dodge one-second recovery (2026-10-28)

The player's slow now lasts 1 s and smoothly recovers from scale 0.18 to 1 from
the start, rather than holding its minimum. Post-processing follows the slow
blend. The existing blue/violet streak lasts 0.65 s, core 0.2 s, and glints
0.85-1 s; particle alpha fades throughout. Audio remains a short confirmation.

- Compilation: Unity compiled the changed Editor fixture with no errors. No
  default-assembly C# changed, so CheckAssemblyBuild.ps1 was not rerun.
- Automated PlayMode: PerfectDodgeTests passed 12/12. The feedback case now
  also checks that world speed increases before the effect ends, that the visual
  Volume fades at that point, and that particles remain through mid-recovery.
  The cleanup wait accommodates the longer authored particle lifetime.
- Live scene outcomes: backward/sideways at animation frames 24/27 passed 4/4;
  the early frame-17 negative case produced no PerfectDodge. All casts completed
  with no lingering pooled effects.
- Runtime presentation: actual TestSkill GRS02 Skill_2 recorded speed near 0.19
  at 0.05 s, 0.31-0.32 at 0.25 s, 0.60 at 0.5 s, 0.88 at 0.75 s and 1 by 1.06 s.
  Midpoint screenshots confirmed visible fading glints; particles and Volume
  weight were zero by 1.06 s, with the pool root inactive by 1.4 s. Each success
  still played one burst and one voice. No Console errors were captured.
- Limits: Editor only; capture I/O affects sample times. The 1 s duration is
  project tuning, not a measured ZZZ value. Dash i-frames remain 0.4 s.

Evidence: `P:/Game_RB_Project/BuildArtifacts/PerfectDodgeScene/one-second-final.txt`
and `one-second-final-side24-2.png` (approximately 0.5 s into feedback).

## Perfect Dodge visual-reference refinement (2026-10-28)

The user-supplied still guided a softer blue/violet flash, denser glints, and
retained environment color. Dedicated assets now use saturation -25, dimming 32%,
vignette 32%, and 32 world-space glints plus the actor-following streak/core.
The particle/material brightness no longer multiplies into the former white
flash. The spark shader adds a soft core for readability at small sizes.

- Compilation: asset/shader tuning only; no C# sources changed in this pass, so
  the default-assembly build was not rerun. Unity imported the shader successfully
  with no shader diagnostics. Console runtime errors: none.
- Automated PlayMode: existing PerfectDodgeTests passed 12/12, including pooled
  cleanup, once-per-dash feedback, disabled feedback and legacy compatibility.
- Runtime: actual GRS02 Skill_2 in TestSkill, using movement input, passed all
  four backward/sideways trials at animation frames 24/27. Each produced one
  PerfectDodge and one prevented hit; later hits outside i-frames dealt damage.
  The early frame-17 dodge produced no PerfectDodge.
- Presentation: peak samples recorded one burst with 34 particles, one playing
  voice, world scale 0.18, Volume weight 1 and saturation -25. At approximately
  0.48 s particles/voice were finished, world scale was 1 and Volume weight 0;
  no active pooled burst remained by cast completion. Screenshots confirmed
  retained scene color, a thin blue/violet line and denser colored glints.
- Limits: Editor validation, not a standalone build. A still image does not
  establish reference timing/audio; existing 0.32 s slow and sound remain.
  Screenshot I/O affects sample timing; it is not a frame-accurate benchmark.

Evidence: `P:/Game_RB_Project/BuildArtifacts/PerfectDodgeScene/reference-refined.txt`,
`reference-refined-backward24-0.png`, `reference-refined-side24-0.png`.

## Compact Perfect Dodge presentation in TestSkill (2026-10-28)

Player feedback now uses a 0.32 s slow/confirmation cue, a thin actor-following
flash with glints, and a dedicated desaturation/dimming profile. The numbers are
project tuning inspired by ZZZ, not claimed measurements of ZZZ. The old shared
wind/heal/parry APIs, original sound asset, i-frame duration and free-ammo duration
remain intact. TestSkill's Main Camera now enables post-processing and a World
Slow Feedback object supplies its runtime Volume.

- Compilation: required CheckAssemblyBuild.ps1 passed with 0 errors / 110
  warnings. Unity compiled gameplay, Editor and test sources successfully;
  the new local additive shader is supported and reports no shader errors.
- Automated PlayMode: PerfectDodgeTests passed 12/12. Three new cases cover the
  production burst/audio/slow, no success feedback on ordinary dash, once-per-dash
  feedback across repeated/distinct hits, pooled cleanup, the feedback-disabled
  case, and compatibility with the legacy fullscreen handler.
- Test timing: two earlier suite runs exposed frame-stall overshoot in the old
  0.25 s delayed-hit tests. The fixture now temporarily caps maximumDeltaTime at
  1/30 s, asserts the hit's actual game-time age is inside the intended late
  interval, and restores the previous setting in teardown. Production clocks
  were not changed.
- Live scene: real GRS02 Skill_2 at 2.5 m, auto-parry off, follow-target 720 deg/s,
  through PlayerMovementCC.SetDashHeld. Backward/sideways at animation frames
  24/27 passed 4/4, one prevented hit and PerfectDodge each, at 0.178-0.290 s after
  starting the dash. Later strikes still dealt damage. The early frame-17 dodge
  took its later hit outside i-frames and produced no PerfectDodge.
- Live presentation: one burst with 12 particles and one playing confirmation
  AudioSource, world scale 0.18, Volume weight 1 and saturation -85 at peak.
  By approximately 0.48 s, scale/saturation were 1/0, particles and audio had
  finished; the pooled burst was inactive by cast completion. Screen captures
  verified the thin flash and removal of the fullscreen wind. Console had no
  runtime errors. Screenshot I/O adds frame stalls, so capture sample times are
  evidence of observed states, not a frame-accurate duration measurement.
- Limits: tested in the Editor, not a standalone player. Audio playback/clip
  duration are verified programmatically; no physical speaker listening check.

Evidence: `P:/Game_RB_Project/BuildArtifacts/PerfectDodgeScene/zzz-final.txt`,
`zzz-build.log`, `zzz-final-backward24-0.png`, and `zzz-final-side24-0.png`.

## TestSkill Perfect Dodge screen feedback with hidden HUD (2026-10-28)

Live GRS02 Skill_2 backward/sideways trials already published PerfectDodge after
the old 0.15-second window, but Console reported a coroutine startup error on
inactive PlayerHUD. The camera effect's initial opacity stayed zero. The fix
moves autonomous fade/cleanup to PlayerScreenEffectLifetime on each spawned
effect; it does not change dash timing, damage geometry, settings or scene data.

- Compilation: CheckAssemblyBuild.ps1 passed, 0 errors / 110 warnings. Unity
  compilation passed, including the new Editor fixture and PlayMode bridge.
- Automated regression: all three PlayerFullscreenEffectTests failed before the
  fix and passed afterward. Covers inactive HUD at Perfect Dodge/Heal playback,
  hiding HUD during playback, visible opacity and cleanup while timeScale is 0.
- Automated existing coverage: PerfectDodgeTests passed 9/9 (PlayMode) and
  PlayerScreenEffectHandleTests passed 4/4 (Editor). Total after fix: 16/16.
- Live TestSkill: actual GRS02 Skill_2 at 2.5 m, auto-parry off, target following
  720 deg/s. Used movement's SetDashHeld input route. Backward and sideways
  dashes at frames 24/27 each prevented the first strike and published one
  PerfectDodge (4/4), 0.181-0.308 s after dash start. Subsequent strikes after
  invincibility expired dealt damage normally.
- Live feedback: world scale about 0.21 during the sampled slow curve, free
  ammo active, screen opacity 0.8 despite inactive PlayerHUD, and zero lingering
  effects at cast completion. Captures confirm visible wind and Roma's
  PERFECT DASH reward. Console reported zero errors after these trials.
- Scope: automated/live Editor validation only; no standalone build or audio
  listening check. No scene, prefab or skill asset changes are required.

Evidence: `P:/Game_RB_Project/BuildArtifacts/PerfectDodgeScene/verified.txt`,
`backward24.png`, `side24.png`, `backward27.png`, and `side27.png`.

## GRS02 three-window Parry during recovery (2026-10-28)

- Confirmed Continue Skill guards can hand off their recovery to the next open
  window of the same cast. Readiness does not cancel recovery; input performs
  cleanup before binding the next guard. Other owners' control locks remain
  effective. Skill_2 window-to-hit bindings were corrected to [0], [1], [2].
- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors and 110 warnings.
  Unity compiled the Editor and test sources successfully. Final Console still
  reports three existing PrefabPalette path/setup errors, unrelated to Parry.
- Automated: DefensiveParryRangeRunnerTests EditMode 14/14 passed (job
  8cdb68bb26ac45b48b7247161bc6645d); DefensiveParryRangeRuntimeTests PlayMode
  2/2 passed (job b146b23977fc4795b340dedc01f73251). Coverage includes chaining,
  read-only readiness, duplicate/unconfirmed guard rejection and external locks.
  The PlayMode fixture now supplies SkillUserSystem required by its skill manager.
- Live MCP Play Mode: actual GRS02 Skill_2 in TestSkill, automatic Parry disabled.
  Invoked the real interruption command when each visible ready cue appeared.
  At 2.5 m Player self-guard succeeded 3/3, including Window 2 during recovery.
  At 6 m Ally guard succeeded 3/3, including Windows 2 and 3 during recovery.
  All three cues appeared in each run; repeated same-window commands were rejected.
  Player HP remained 900 and Ally HP 1250 in both runs. Evidence:
  ../BuildArtifacts/ParryWindows/chain-probe.txt (relative to the Unity project).
  This checks command admission and gameplay; it does not simulate keyboard hardware.

## Timeline runtime Bone Picker (2026-10-28)

- Compilation: native Unity compilation passed; Console contained no errors after
  Editor and live checks. Editor-only source changes, so the Assembly-CSharp
  validation script was not applicable.
- Automated Editor: BonePicker 14/14, BoneDrop 2/2, runtime Bone Save preflight
  14/14 (30/30 total). Coverage includes actual model assets, confirmation-only
  changes/Undo, preview and foreign-bone rejection, ambiguous actors, changed
  models/stale drafts, and existing diagram/picking behavior. No PlayMode Test
  Runner suite was run for this Editor change.
- Live Editor: GRS02 Skill_2's picker automatically selected GRS02_Skill1_Test,
  enumerated 125 transforms from the persistent GRS02_TestModel prefab, and
  confirmed c_traj as AnimatorRoot/root/c_traj. Screenshot and JSON record saved.
- Live Play Mode: Skill_2 hit the player three times, released/committed once,
  had zero execution failures and cleaned up all active steps/colliders; Player
  HP 900 -> 749.0566 in this run. Reverse-direction check: Roma Light melee
  started/committed at both distances; 2.5 m missed, 1 m hit once for 13.86328
  damage (GRS02 HP 50000 -> 49986.14). A visible active Hitbox alone does not prove
  contact; the dummy's large HP pool also makes its bar change very little.
- Original saved Skill_2 and TestSkill scene bytes were retained. Restored Edit
  Mode and opened the runtime Bone Picker for continued authoring. Runtime form
  reassignment beyond configured models remains outside static validation.

Evidence: `P:/Game_RB_Project/BuildArtifacts/RuntimeBonePicker/` contains the
before snapshots, `picker.png`, `live-picker.json`, `probe-AnimatorRoot.txt`,
and `receive-damage.txt`.

## Timeline Save runtime Bone preflight (2026-10-28)

Save All now checks Hitbox bone paths against actual character/model bindings,
including Test-room overrides and prefab loadouts. See
`ARCHITECTURE/ANIMATION_VFX.md` for discovery and the optional Runtime Character field.

- Compilation: native Unity compilation passed with no errors; Console error
  count was zero after the live checks. Changes are Editor-only, so the
  default Assembly-CSharp build script was not applicable.
- Automated Editor: 14/14 runtime Bone cases passed (fixture plus test-assembly
  bridge): preview-only CasterRoot paths, both dirty and clean Hitbox drafts with
  pending Timing, correction and Save retry, source/draft preservation, root and
  nested Visual bindings, dynamic/preplaced models, missing runtime binding,
  prefab/Test-room discovery, and Rush Start without a Hitbox session. Existing
  callback-compaction Save regression passed 2/2; workspace layout/input passed
  1/1. Total: 17/17. No PlayMode Test Runner suite was run for this Editor change.
- Live Editor: the actual Skill_2 window rejected BladeL CasterRoot/root/c_traj,
  named GRS02_Skill1_Test.prefab and suggested AnimatorRoot. Restoring AnimatorRoot
  passed Save. Skill asset bytes stayed identical; drafts and scene finished clean.
- Live Play Mode: Skill_2 released/committed once, zero execution failures, steps
  0/1/2, three hits (HP 900 -> 843.3962), and clean cast/animation/collider cleanup.
  Trial reset and test controls reopened, retaining Play Mode.
- Scope: configured/discovered models were checked. Arbitrary runtime model/form
  or skill reassignment is not statically proven by this preflight.

Evidence: `P:/Game_RB_Project/BuildArtifacts/RuntimeBonePreflight/` contains
before snapshots, `live-save.json`, and `probe-AnimatorRoot.txt`.

## GRS02 Skill_2 model-bone anchor (2026-10-27)

The saved skill passed definition validation and began its animation, but its
payload failed with `MissingAuthoringData`: BladeL could not resolve CasterRoot
path `root/c_traj` on the spawned character context. Its standalone authoring
model had allowed the preview path to resolve. Changed only BladeL's anchor space
to AnimatorRoot; the path and every geometry/timing setting remain unchanged.

- Compilation: no C# changes, so no build was required. Unity loaded the changed
  asset successfully; the live check produced no Console errors.
- Automated Editor: BoneLayoutRoundTripsThroughTheSceneAuthoringTool passed both
  fixture and bridge invocations (2/2).
- Live Play Mode: before the fix, animation started and released once but failed
  execution, committed zero times and dealt no damage. After the fix, all three
  group anchors resolved, the skill released/committed once with zero execution
  failures, activated steps 0/1/2 and dealt three hits (Player HP 900 -> 843.3962).
  Completion cleared the cast, animation request and active colliders. Reset the
  trial and reopened its menu while remaining in Play Mode.
- Preservation: the asset delta is only BladeL `anchorSpace: 1 -> 2`; the saved
  TestSkill scene is unchanged.

Evidence: `P:/Game_RB_Project/BuildArtifacts/Skill2CastFailure/`.

## Perfect Dodge throughout dash i-frames (2026-10-27)

Eligibility now follows the DashSystem-owned invincibility token instead of a
separate early window. Existing player settings therefore accept hits throughout
0.4 seconds, within the 0.5-second movement. The legacy perfectDodgeWindow field
is retained but hidden/ignored; no scene, prefab or data migration is required.

- Compilation: CheckAssemblyBuild.ps1 passed with 0 errors / 110 warnings;
  native Unity compilation also passed, including the new Editor fixture and
  PlayMode test bridge. Console reported no errors after testing.
- Automated PlayMode: PerfectDodgeTests passed 9/9. Covers first damage after the
  old 0.15-second window, expiry, root/nested peers, AttackId deduplication,
  DashExecutionId attribution, zero duration, cancellation, disable, unrelated
  invincibility, late physics threat detection, remaining i-frames after movement,
  and a new dash replacing an older outstanding invincibility timer.
- Existing runtime regressions: PlayerSlideTests.DashEntry passed 5/5 (including
  production Player/Roma, nested peers, airborne and wall cases),
  PlayerSprintTests.RomaPrefab passed 1/1, and
  StateHubRuntimeTests.UiAndDashOwnership passed 1/1. Total: 16/16.
- Live Editor: confirmed DashSetting_Player remains 0.5-second movement /
  0.4-second invincibility and the original TestSkill scene is restored clean.
  No manual combat/VFX/audio review or standalone-player run was performed;
  damage and physics behavior were exercised by PlayMode tests.

## Timeline false conflict after callback compaction (2026-10-27)

Skill_2 Save All was blocked by the whole-asset Timeline baseline even though
Hitbox validation passed. The only external snapshot differences were six null
callback entries becoming an empty array and removal of Unity's empty rid -2
reference record. Timeline dirty, conflict, validation and commit checks now share
the same narrow comparison with Hitbox, covering nested ClipTransitions too.

- Compilation: native Unity compile passed; Console has no errors. Editor-only
  changes do not require the default Assembly-CSharp build check.
- Automated Editor: improved the existing Save All test so both Timeline and
  Hitbox capture their baselines before compaction. It and the new clean-draft
  test failed before the fix in both fixture/bridge invocations. Final callback
  compaction filter passed 12/12, including Rush Start/Loop, Cutscene, actual
  callback edits/moves, timing, clip/speed and payload conflicts, no-op saves and
  preservation of pending Timing/Hitbox/Parry edits.
- Live Editor: verified pending Timing and Hitbox snapshots unchanged, then invoked
  the actual Save All handler on the user's Skill_2. Save succeeded; source geometry,
  timings, Cast Point and Parry match the pending edits. All drafts are clean;
  Hit 1/2/3 retain BladeL/Group01/Group02 respectively.
- Runtime: not run; only Editor serialization comparison changed.

Evidence: `P:/Game_RB_Project/BuildArtifacts/HitboxSaveFollowup/`.

## Removing a shared Hitbox Group from one Hit (2026-10-27)

The Hit browser's former Delete Group removed the geometry and every step's
reference to it. Its menu now captures the clicked Hit ID and group key and offers
Remove Group from This Hit. Geometry remains reusable; permanent deletion is
available only under Unused Groups and rechecks that no step references it.

- Compilation: native Unity compilation passed; Console has no errors. Only
  Editor code changed, so the default Assembly-CSharp build check is not applicable.
- Automated Editor: four regression cases passed both fixture and test-assembly
  bridge invocations (8/8), covering three shared Hits, changed selection, key
  casing, repeated callbacks, Undo/Redo, last-use retention, stale unused menus,
  Save/Reload and reassignment. Existing HitboxWorkspaceLayoutAndInput passed 1/1.
- Live Editor: invoked the actual new menu callback against a copy of the user's
  pending GRS02 Skill_2 draft. Removing BladeL from Hit 2 left Hit 1 and Hit 3
  assigned and retained the geometry. Original Timing/Hitbox draft snapshots are
  unchanged, remain unsaved, and have no source conflict. Skill_2 and TestSkill
  scene bytes match pre-fix snapshots; restored the authoring target and preview.
- Runtime: not run; this change affects Editor authoring only. Existing validation
  still requires each retained Hit to have a group before saving.

Evidence: `P:/Game_RB_Project/BuildArtifacts/HitboxGroupRemoval/`.

## TestSkill target facing controls (2026-10-27)

The room exposes Follow Target During Skill and Turn Speed (degrees/second).
`AITargetFacing` supplies the shared step used by AiFaceTarget, AiRotateToTarget
and the test harness; the harness follows the animation request through completion.

- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors / 110 existing
  warnings. Native Unity compilation passed, including Editor and test assemblies.
- Automated Play Mode: `AITargetFacingRuntimeTests` passed 8/8. Coverage includes
  AI/test parity, speed changes, yaw-only aiming, toggles, automatic-AI handoff,
  overlapping navigation ownership, Rotate blocks, world slow/pause, tracking after
  release, natural completion, manager/animation cancellation, despawn, disable and
  reset. Initial failures were fixture teardown destroying animation assets before
  ending playback; fixture cleanup now ends playback first.
- Live TestSkill: GRS02 Skill_2 turned 0 degrees with Follow off; 90 degrees/second
  turned 36.47 degrees in 0.405 seconds; 720 degrees/second reached the moving target
  within 0.095 degrees. The complete clip activated all three hitbox steps, tracked
  a target move after release, and cleared tracking on completion. Cancel and actual
  Reset cleared tracking; Reset preserved the menu choices. No live Console errors.
- Preservation: Skill_2 source hash is unchanged. The scene adds only the two facing
  settings (enabled / 720); incidental preview Euler-hint serialization was restored.
  The test menu is reopened in Play Mode after the trial is reset.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TestSkillFacing/`. These checks cover
the shared turn step and room integration; they do not run every production AI tree.

## Hitbox false conflict after empty callback compaction (2026-10-27)

GRS02 Skill_2 Save All rejected a pending Hitbox draft after script reload even
though the only source snapshot difference was trailing null Animancer callbacks
and their empty `rid: -2` reference record. Hitbox conflict comparison now
normalizes only those empty records, preserving checks for real external edits.

- Compilation: native Unity compile passed; Editor/test sources only, so the
  default-assembly build is not applicable.
- Automated: the save regression failed before the fix in both fixture/bridge
  invocations. The two new cases passed 4/4 invocations after the fix, covering
  Save All with pending Timing/Hitbox/Parry and detection of real callback, timing,
  speed, clip and payload edits. SkillHitboxAuthoringTests passed 32/33; the
  existing `TimelineHidesEmptyOptionalRowsAndKeepsUnmatchedEvents` expects five
  rows but the current timeline also includes AudioCue. Row construction was not
  changed by this fix.
- Live Editor: the original drafts and source bytes matched their pre-test
  snapshots before saving. Invoked the actual Save All handler successfully on
  Skill_2; status is Saved, all three drafts are clean, and Parry values, Hitbox
  timings and the embedded payload reference were retained.
- Runtime: no Play Mode check; this change only affects Editor conflict checks.

Evidence: `P:/Game_RB_Project/BuildArtifacts/ParrySaveRecovery/`.

## Knockback after blended Hitbox damage (2026-10-27)

Reproduced GRS02 Skill_1 damaging the Player but moving it only 0.01855 m despite
an authored 5 m / 0.8 s knockback. The CharacterController corrected its height by
0.065 m on the first move. Knockback counted that vertical correction as delivered
displacement, requested it back downward next tick, then treated ground collision
as an obstacle and stopped. For flattened knockback, its progress and obstruction
accounting now use only horizontal displacement. Controller motion itself and
actual wall collision remain unchanged; no asset or prefab changes are required.

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 existing warnings;
  native Unity compilation passed after final test changes.
- Automated Editor: all four new ground-correction cases failed before the fix
  at the second-tick active assertion, then passed. CharacterMovementIntegrationTests
  passed 21/21, including production Player/Ally/Enemy references. The Knockback
  filter passed 17/17, including dedicated StateHub bridge cases and existing
  nested motor/animation checks. These filters overlap.
- Automated Play Mode: BlendHitbox passed 16/16, including a new damage-plus-5-m-
  knockback case during Blend, plus existing pause, Parry, cancellation and handoff
  cases. Detailed player capsule geometry is covered by the four focused Editor
  cases; the Blend fixture uses its existing combat rig geometry.
- Live Game: repeated the exact TestSkill Cast Skill handler on the user's
  existing GRS02 skill. HP changed 900 -> 881.1321 once; knockback now moved the
  Player 4.99313 m and remained active over 45 frames instead of stopping next frame.
  The final sub-centimetre difference is the existing completion tolerance.
- Preservation: source Skill_1 and the restored editing-scene snapshot match their
  pre-test bytes. Restored the Timeline window and selection; returned to Play Mode
  with the trial reset, matching the mode in which the issue was reported.

Evidence: `P:/Game_RB_Project/BuildArtifacts/BlendKnockback/` includes before/after
frame traces, regression results and build output. Movement accounting is documented
in `ARCHITECTURE/CHARACTER_MOVEMENT_REFACTOR_PLAN.md`.

## Automatic Hitbox gameplay during Play Hit blend (2026-10-27)

Play Hit now samples Cast Point and Hit gameplay markers during Rush travel, with
no new per-skill option. Successful early release commits once and retains movement
until arrival; consumed markers do not replay on handoff. HitStart may coincide
with Cast Point but cannot precede it. Arrival in the Hitbox guide is informational;
the red region now covers only time before Cast Point. These rules supersede the
arrival restrictions recorded in the older entries below.

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 existing warnings.
  Native Unity compilation passed after the final source changes; final
  `scriptCompilationFailed=false`, with no new Console errors during live checks.
- Automated Editor: TargetRushRunnerTests passed 52/52 and
  TimelineAuthoringRunnerTests passed 145/145, including invalid timing rejection,
  merged drafts, save/Undo, Cast Point equality and GUI layout checks.
- Automated Play Mode: TargetRushRuntimeTests passed 55/55. Fifteen new cases
  cover damage before arrival, windows across arrival, multiple windows,
  coincident Cast Point, a frame crossing the whole window, nested ownership,
  pause, cancellation, disable/reactivation, model rebind, same/cross-phase Parry,
  future windows after Parry, single settlement and post-release cancellation cost.
  The first run was 54/55 because an older test required exactly 0.3 seconds at
  arrival even when the actor had entered the stop radius early. The assertion
  now verifies continuity against actual sampled travel progress, retaining its
  tight tolerance. A new disable test was corrected to allow the existing inactive
  pooled runtime while asserting that all colliders/listeners stay inactive.
- Live Game: invoked the same Cast Skill handler as the TestSkill Game button on
  GRS_02, using a transient Skill_1 copy with Lead=0.5 s and Travel=0.25 s. Both
  HitStart (0.1 s) and HitEnd (0.233 s) fired in Loop; damage also occurred in Loop.
  Target HP changed 900 -> 881.1321 with one release, one commit and one damage hit.
  The actor continued travel and completed Start/Loop/Hit.
- Live Editor: captured the Hitbox page with a temporary 0.5 s lead draft; its
  window before arrival is valid and the automatic-blend explanation is visible.
  The draft was restored and the temporary window closed. Play Mode is stopped.
  Original Skill_1 bytes and scene snapshot hashes match before/after; the user's
  unsaved TestSkill scene and GRS_02 selection were preserved.

Evidence: `P:/Game_RB_Project/BuildArtifacts/AutomaticBlendHitbox/` contains build
output, full test results, live-cast JSON, screenshots and preservation snapshots.

## Hitbox timing guide and early authoring feedback (2026-10-27)

Rush Hitbox authoring now displays arrival/Cast Point boundaries, a red region
before the earliest valid HitStart, red invalid windows, and an always-visible
timing error notice. The guide reads merged working copies during Layout;
Cast Point and Blend Lead edits remain undoable drafts. Save All additionally
rejects Rush HitStart at/before Cast Point before writing any asset. Non-Rush
and Basic Melee authoring retain their existing timing rules.

- Compilation: native Unity compilation passed; no new Console errors.
  Changes are Editor/test sources only, so the default-assembly build is not
  applicable.
- Automated Editor tests: focused guide tests passed 9/9 invocations; the full
  TimelineAuthoringRunnerTests suite passed 145/145 in 161.37 seconds. Coverage
  includes speed/travel clamping, Hold/disabled pre-blend, strict boundaries,
  merged unsaved markers, atomic rejection, repair/save, Undo/Redo, source
  immutability and GUI layouts at 850x700, 1280x720 and 1920x983.
- Live Editor: captured the valid GRS02 Hitbox page and a temporary invalid
  working-copy example. Error notice, red window and both boundary lines are
  visible. The temporary edit was restored, the source asset is unchanged,
  and the window remains Saved on GRS02 / Skill_1 — Hit.
- Runtime: no new gameplay run; this change adds Editor feedback and save
  preflight only. The prior live cast/damage check is recorded below.

Evidence and screenshots: `P:/Game_RB_Project/BuildArtifacts/HitboxTimingGuide/`.

## TestSkill cast after Hitbox editing (2026-10-27)

Reproduced the Game panel's Cast Skill rejection using GRS02 Skill_1: HitStart
and HitEnd were before Play Hit pre-blend arrival. The old handler displayed only
Rejected/request 0 and closed test controls. It now reports Skill validation
errors and closes controls only when a cast starts. Timeline Commit checks the
merged working copy's pre-blend timing before saving any source or payload.

- Compilation: CheckAssemblyBuild.ps1 passed, 0 errors / 110 existing warnings;
  native Unity compilation passed and Console contained no new errors.
- Editor tests: TargetRushRunnerTests 53/53, new RushHitboxSaveRejectsMarkersBeforeArrival
  cases 6/6 invocations (three phases through fixture and bridge), and existing
  RushPhasesSaveTogetherAndKeepHitboxMarkersInHit 2/2. Tests cover preserved drafts,
  atomic rejection, correction followed by save, and Game rejection diagnostics.
- PlayMode test: PlayHitPreblendContinuesTime passed on rerun. The first run failed
  its pre-existing exact arrival-time assertion (0.299126267 versus 0.3 seconds,
  tolerance 0.000001). No runtime animation code or test tolerance was changed;
  frame-dependent arrival precision remains a separate test concern.
- Live Game: invoked the exact Cast Skill handler in TestSkill. The request was
  accepted, traversed Start/Loop/Hit, spawned its hitbox and reduced target HP
  from 900 to 881.1321. An invalid transient copy reported the timing errors and
  retained open controls. No new Console errors during the probe.
- Preservation: source asset differs only in Lead Time (0.5 -> 0.05 seconds) and
  Cast Point (0.22857143 -> 0.057142857). Scene snapshot hashes match before/after;
  the original unsaved scene state and clean Timeline window were restored.

Evidence: `P:/Game_RB_Project/BuildArtifacts/SkillCastAfterHitbox/`.

## Direct Target Rush Hitbox phase picker (2026-10-27)

The direct-source fallback previously added only the currently bound entry.
GRS_02 opened on rush.start therefore offered only Start, while Hitbox mode
required main/Hit. The picker now includes all three phases of the bound Rush
skill and explicitly labels main as Hit, including when Character Stats already
provides that skill. Refresh does not switch phases or duplicate entries.

- Compilation: native Unity Editor compilation passed; Editor-only change, so
  the default-assembly build was not required.
- Automated: the HitboxPicker filter passed 10/10 invocations (five distinct
  cases through the fixture and Test Runner bridge), including new with/without
  Character Stats cases. HitboxWorkspaceLayoutAndInput passed 1/1 across its
  supported sizes. Draft retention and source immutability are asserted.
- Live Editor: restored GRS_02 and selected Skill_1 — Hit. The picker offers
  Start, Loop and Hit; the Hit session contains one payload, two markers and
  one hitbox group. Pending Parry and Hitbox snapshots and source data match
  their pre-test state; no source asset was saved.
- Runtime: no new gameplay PlayMode run; only Editor picker entries changed.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TimelineHitboxPhasePicker/` contains
test results and preserved/restored authoring state.

## Use Selection reconnects a missing Timeline target (2026-10-27)

Live inspection resolved the selected GRS_02 correctly, but the Timeline had a
missing authoring reference and an unsaved Parry draft. SetAuthoringTarget asked
for Save/Discard before binding, while Save required that missing target. A
matching source asset and entry now reconnects without releasing sessions or
requiring a save. Existing VFX objects are retained. Different sources/entries,
execution skills or changes away from a live target keep the normal guard.

- Compilation: native Unity Editor compilation passed; no default-assembly
  sources changed. Final `scriptCompilationFailed=false`.
- Automated: TimelineAuthoringRunnerTests **135/135 passed** in 173.09 seconds.
  Five new cases cover a lost reference, deleted character, retained Timing/
  Hitbox/Parry drafts and VFX slots, explicit Save after recovery, plus guards
  for a different source, entry or still-live target.
- Live Editor check: invoked the same handler as Use Selection on the unique
  GRS_02 in TestSkill. It bound Skill_1 / rush.start and resolved Animator GRS_02
  and clip GRS02_Skill01_Start. Timeline, Hitbox, Parry and source snapshots match;
  Parry remains unsaved without a source conflict. Selection is now GRS_02.
- Runtime: no gameplay PlayMode run; this is Editor selection/session recovery.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TimelineSelectionRecovery/` contains
test results, live binding details and preserved/restored state snapshots.

## Timeline deleted-target cleanup and audio Pause/Resume (2026-10-27)

StopPreview now checks Unity's destroyed-object state before accessing the
authoring component. Editor updates and hierarchy changes release the owned
animation preview and isolated audio scene when the target disappears, including
while paused. Timeline/Hitbox/Parry drafts are retained. Pause keeps the audio
session's fired-cue history and pauses only its active AudioSources; Resume uses
the same voices and playback positions in single-entry and Entry All views.
Seeking, stopping or changing the audio track discards that paused session.

- Compilation: native Unity compilation passed; final
  `scriptCompilationFailed=false`. Only Editor sources changed, so the default
  Assembly-CSharp check was not required. No new Console errors appeared during
  compilation, the test run or restoration.
- Automated Editor checks: TimelineAuthoringRunnerTests **130/130 passed** in
  166.70 seconds, including eight new cases. They cover deleting either the
  component or entire actor while playing/paused, explicit Stop after deletion,
  retaining drafts, preserving another tool's Animation Mode, repeated audio
  Pause/Resume, voice identity/playback position, future one-shots/StopLoop,
  silent seeking and restarting after audio edits. Silent generated clips drive
  the real preview AudioService and AudioSources.
- User-state checks: restored TestSkill, its clean state and GRS_02 selection.
  Timeline, Hitbox and pending Parry snapshots match exactly; Parry remains
  unsaved with no source conflict. The authoring target was already missing at
  capture and remains unassigned. Scene snapshot SHA-256 and original Skill_1
  asset bytes match the pre-task copies. Animation Mode is off.
- Runtime limits: no new gameplay PlayMode run or subjective listening check;
  the change is confined to Editor preview lifecycle and transport.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TimelinePreviewLifecycle/` contains
test results, preserved user state and the restoration report.

## Clean Timeline refresh after Inspector edits (2026-10-27)

The Timeline now refreshes a clean working copy when its source changes in the
Inspector or through Undo/Redo. A source difference alone no longer locks the
Inspector. Pending Timing/Audio, Hitbox, Parry or scene VFX edits still require
explicit conflict resolution. Loaded VFX whose data, marker count or source
binding no longer matches also retains that protection. Refresh preserves scene
VFX objects and the Undo history; it does not save source assets.

- Compilation: native Unity Editor compilation passed; final
  `scriptCompilationFailed` was false. Only Editor sources changed, so the
  default-assembly build was not required. No new Console errors during the
  final Inspector suite and scene restoration. Earlier logs retain the corrected
  test compilation typo and MCP timeout while a scene-save dialog was pending.
- Automated: TimelineAuthoringRunnerTests 122/122 passed in 106.22 seconds,
  including nine new regression cases; SkillInspectorTests 22/22 passed in
  62.94 seconds. Coverage includes repeated Inspector edits, Save/Undo/Redo,
  combo child ownership, pending drafts in all five sections and incompatible
  external VFX changes. An initial Inspector run was cancelled after its
  temporary scene-save dialog blocked the runner; the clean-scene rerun passed.
- Editor check: seven SerializedObject edits on an isolated copy of GRS02
  Skill_1, with the real GRS_02 model, stayed unlocked and conflict-free.
  Fields covered damage, cooldown, clip speed, travel duration, Parry and payload
  knockback. Refresh took 3.83–5.60 ms; VFX slot identity, All view and selected
  Rush entry were preserved.
- Restoration: TestSkill's original path, unsaved state, GRS_02 binding,
  active entry and Skill_1 selection were restored. Before/restored scene
  snapshots have identical SHA-256 hashes, and the original Skill_1 asset bytes
  also match. The restored Inspector is unlocked and AnimationMode is off.
- Runtime: no new PlayMode combat run; this correction changes Editor draft
  synchronization only.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TimelineInspectorRefresh/` contains
the test results, live probe, restoration report and scene/asset snapshots.

## Skill Inspector usage-scan latency (2026-10-26)

`SkillDefinitionEditor` now requests an incremental usage snapshot, displaying
Checking skill usage until it completes. `SkillExecutionUsageIndex` scans saved
prefab/scene dependencies individually on Editor updates and publishes only a
complete result. Relevant binding changes cancel pending work; ordinary damage,
timing and Transform property edits retain the cache. Full/batch validation keeps
its synchronous API and execution-kind semantics.

- Compilation: Unity compiled the Editor and dedicated test assembly successfully;
  no new Console errors during the checks. No default Assembly-CSharp sources
  changed, so CheckAssemblyBuild.ps1 was not required.
- Automated: SkillUsageIndexTests 17/17, SkillInspectorTests 22/22 and
  SkillCastArchitectureTests.AuthoringValidationUsesActualBindings 4/4 passed.
  Coverage includes queued/partial/cancelled builds, synchronous handoff, melee,
  dual and saved-prefab usage, reference removal, unrelated edits, Inspector
  repaint/Show All, asset immutability and existing authoring Undo/Redo behavior.
- Editor measurement: the old invalid-cache lookup blocked for 1,792–1,976 ms;
  the new Inspector request returned in 0.0102 ms. A real GRS02 Skill_1 Inspector
  Layout/Repaint probe measured first draw 11.07 ms, first repaint 15.35 ms and
  median draw 5.55 ms across 748 draws, with a pending snapshot on the first draw
  and a complete known-usage result at the end. All 46 existing skills retained
  their baseline usage classifications. Skill_1 stayed clean and its bytes matched.
- Limits: this removes the synchronous whole-project scan from Inspector drawing;
  it does not remove that work. The measured sliced scan used about 1.95 s of
  total work, with median slice 4.56 ms. The 4 ms budget is checked between assets,
  so a single synchronous asset operation can overrun it (maximum measured slice
  163.97 ms). First opening after a fresh Editor process was not measured.
- Runtime: no new Play Mode combat run; only Editor validation/scheduling changed.
  Restored the original TestSkill path, unsaved state and Timeline target after
  Test Runner. Before/restored scene snapshots have identical SHA-256 hashes.

Evidence: `P:/Game_RB_Project/BuildArtifacts/SkillInspectorLatency/` contains
test results, usage baseline, timing probes and preserved asset/scene snapshots.

## Rush Timeline travel visibility (2026-10-26)

Entry All and Loop now show an advisory Expected Hit boundary and shade playback
outside normal Travel Duration. The summary accounts for Loop clip speed and
reports unreachable/partial Parry ranges and unreachable first-cycle VFX/AudioCue
markers. Cover Rush Travel edits only the selected Loop Parry draft, retaining
Impact and other settings, with guards for overlap, conflicts and same-phase Impact.
The full-clip preview still plays the selected number of cycles; this feature does
not simulate travel, shorten clips, or change runtime marker semantics.

- Compilation: Unity compiled the final Editor/test sources successfully; no new
  Console errors during the final GRS02 editor check. No default Assembly-CSharp
  sources changed, so CheckAssemblyBuild.ps1 was not required for this change.
- Automated: TimelineAuthoringRunnerTests passed 113/113 (99.21 s), including
  speed/multiple-cycle estimates, boundary conditions, draft-aware warnings,
  Cover/Undo/Redo/Save/Discard/conflicts and existing All input/layout regressions.
  After tightening the invalid-clip guard and nonzero-start display handling,
  the focused RushCoverTravel run passed 4/4 (fixture and bridge cases).
- Editor checks: an isolated preview-scene host opened the actual GRS02 asset in
  All and Loop. Its 0.525–0.975 window reported Open 0.7 s versus Expected Hit
  0.25 s. Cover set the draft to 0–0.1875 and cleared the warning, retaining
  Impact Phase Hit and normalized Impact 0.285714. Discard restored 0.525–0.975.
  All timeline/details layout heights were 332/558 px at 1280×850, with no GUI
  errors. Source JSON and asset SHA-256 remained unchanged. Native screenshot
  inspection was unavailable because Computer Use was not approved for Unity;
  Editor layout/input checks used Unity MCP and Test Runner.
- Runtime checks: no new Play Mode combat run; only Editor authoring changed.
  Near-target skips, interruption and accepted Parry can change actual phase timing,
  so these annotations are advisory rather than save-blocking validation.
- Preservation: TestSkill was restored with its original path/dirty state and
  matching before/restored SHA-256. Temporary scenes/preview host were removed.
  The first test attempt waited on a modal and was cancelled; the completed run
  used a clean temporary scene after preserving the user's unsaved scene.

Evidence: `P:/Game_RB_Project/BuildArtifacts/RushTimelineTravel/` contains test
results, the GRS02 editor check, asset hash baseline and scene snapshots.

## Loop Parry to Hit Impact (2026-10-26)

Timed Approach now supports Loop → Hit in addition to Start → first Loop.
The request enters Hit on acceptance, adopting any prepared Hit time/weight/media,
and the guard approach drives both blending and playback to Impact. Inherit uses
remaining Rush time captured in Loop; Custom uses the full window duration.
Root motion is off during approach. Continue suppresses explicit Hitbox Steps and
continues Hit rather than reacquiring Rush. The temporary main state is retired
after its outgoing fade, preserving the Hit-to-Idle pose and avoiding state leaks.
Impact Phase selection and cross-boundary dragging work in Timeline All.

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings (44.92 s).
  Unity compiled runtime, Editor and test sources; final Console checks captured
  no new errors.
- Automated: `TargetRushRunnerTests` 52/52, `TargetRushRuntimeTests` 40/40,
  `TimelineAuthoringRunnerTests` 109/109 and
  `AnimationTransitionRegressionRunnerTests` 141/141 passed. New cases cover
  target Hit clip bounds, Play Hit timing limits, Continue step validation,
  stale requests, time/weight preservation, preventing old motor resumption,
  cancellation/refund, disable/rebind and Loop-to-Hit drag/Undo/Redo/Save/Discard.
- Live GRS02/TestSkill: 9/9 passed: no Parry, early/late Loop Inherit, Custom,
  slow/pause, Continue, cancellation, Hold First Pose and legacy Start-to-Loop.
  Inherit captured 0.19872 s early and 0.09759 s late; Custom captured 0.35 s.
  Late acceptance retained Hit time 0.15241 s and weight 0.60962 exactly across
  handoff. Impact reached normalized 0.285714 (Hit 0.33333 s), with no damage
  passing the accepted guard. Captured movement durations are exact; observed
  completion includes the existing final graph/event flush frames. Continue ended
  normally with no return to Loop. All cases cleared guard/control/temporary state
  ownership. Normal no-Parry still released and hit once; early cancellation and
  Start-to-Loop released zero times. Loop-to-Hit crosses Cast Point in Hit and
  releases/commits once even when its hitbox is suppressed, matching existing costs.
- GRS02 configuration: converted the second window from Hit to Loop (normalized
  0–0.175), Impact Phase Hit, existing Impact 0.285714 and Hitbox Step 0, Inherit.
  The first Start-to-Loop window and attack markers remain unchanged. Preserved the
  latest user lead of 0.5 s (effective 0.25 s), Play Hit and Travel Duration 0.25 s.
- Preservation/limits: live trials used temporary runtime copies; the configured
  source asset remained unchanged during tests. Restored TestSkill's original path
  and dirty state. Final `TestSkill.restored.unity` matches the original snapshot's
  SHA-256; this also restores Inspector Euler hints changed by preview cleanup.
  Temporary scenes were removed.
  Full-project/all-character playthroughs were not run. New cross-phase routes
  still require Timed Approach; Contact/Cooperative and Start directly to Hit are
  unsupported. GRS02 uses a hitbox payload; other payload types were not live-tested.

Evidence: `P:/Game_RB_Project/BuildArtifacts/LoopHitParry/` contains build/test logs,
live measurements, source asset backup and scene snapshots. Updated setup and
ownership docs: `SYSTEMS/SKILL_SYSTEM.md`, `SYSTEMS/DEFENSIVE_PARRY_TEST.md`,
`ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

## Target Rush Play Hit pre-blend mode (2026-10-26)

`SkillHitPreblendMode` adds Hold First Pose (zero, compatible default) and Play Hit.
Play Hit samples pose time from the same remaining travel clock as blend weight;
arrival continues from that time without a reset or second fade. Hit VFX/Audio can
run during the blend and keep consumed cue IDs/loop handles across arrival. Cast
Point and other timeline events must be strictly after the maximum arrival time
inside Hit; preflight/Inspector also reject a lead which consumes the clip. The
logical phase stays Loop and motor owns movement until arrival. Parry abandons
the prepared pose/media and retains the existing request suppression behavior.

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings (97.13 s).
  Unity compiled runtime, Editor and test sources. An incorrect Animancer overload
  in a new test was fixed before the successful Editor compilation/test runs.
  No new runtime errors were captured in the final live checks. Existing destroyed
  Timeline-target errors were present before this task.
- Automated: `TargetRushRunnerTests` 51/51, `TimelineAuthoringRunnerTests` 108/108,
  and `TargetRushRuntimeTests` 35/35 passed. Coverage includes legacy defaults,
  old draft upgrades, invalid modes/early Cast Point/early gameplay markers/clip
  exhaustion refusing before acceptance, continued Hit time, prefix media state,
  pause, Parry suppression, cancellation, disable/rebind and the prior regressions.
- Live GRS02/TestSkill: 9/9 passed using runtime copies of the configured asset:
  normal Play Hit, Hold First Pose comparison, slow/pause, Parry during pre-blend,
  Start-to-Loop Parry, Hit Parry, cancellation, early looping AudioCue and a
  near-target skip. Hit reached approximately 0.25 s at arrival and continued;
  normal attacks released/committed once and dealt 18.86792 damage once in Hit.
  Prefix Parry/cancellation caused no release or damage. Early audio remained a
  single loop through arrival and had zero remaining loops after completion,
  accepted Parry or cancellation. Root motion remained off during travel and on
  in Hit; remaining displacement was about 0.12 m versus 0.415 m in Hold mode,
  because the first 0.25 s of Hit was consumed while the travel motor owned motion.
  The live suite was repeated with actual early-loop cancellation assertions and
  pre-blend/arrival screenshots, again 9/9. Temporary copies left the source unchanged.
- Authored GRS02 setup: user-requested lead 0.8 s retained (effective 0.25 s),
  Play Hit enabled, Cast Point at Hit 0.26667 s, HitStart/VFX/Audio/Hit Parry Impact
  at 0.33333 s, Hit Parry window 0.25–0.3 s. HitEnd is unchanged at 0.53333 s.
  Start Parry, its Loop Impact and Custom Approach Duration are unchanged.
- Preservation: restored the original dirty TestSkill scene under its original
  path; before/after SHA-256 hashes match. Removed the temporary scene asset.
  No animation import, prefab, or other Skill asset changes were made in this task.
- Limits: full-project/all-character runtime regression was not run. Timeline
  All remains phase-local authoring/preview rather than a movement simulation.
  Live early-media checks exercised AudioCue loops; no new VFX effect asset was authored.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TargetRushPlayHit/` includes build,
automated reports, live measurements, asset/scene snapshots and captured frames.
Setup/ownership docs updated in `SYSTEMS/SKILL_SYSTEM.md`,
`SYSTEMS/DEFENSIVE_PARRY_TEST.md` and `ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

## Target Rush Hit pre-blend (2026-10-26)

Skills can opt into `hitPreBlend` with positive `hitBlendLeadTime` (default 0.1 s).
The remaining travel clock controls a frozen, event-free Hit pose; real Hit time,
payload and root motion begin only at arrival. Parry suppresses the prepared pose
for the rest of its request. Existing skills default off. The GRS02 test Skill_1
is explicitly enabled with lead 0.1 s; its existing travel duration remains 0.25 s.

- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors / 110 warnings
  (41.28 s). Unity compiled runtime, Editor and test sources. No new Console errors
  were captured during the feature checks; earlier destroyed Timeline-target
  exceptions predate this work.
- Automated: `TargetRushRunnerTests` 47/47 and `TimelineAuthoringRunnerTests`
  108/108 passed. Initial `TargetRushRuntimeTests` passed 27/27. Final targeted
  pre-blend Play Mode tests passed 6/6, adding disable and model-rebind cleanup
  coverage (29 distinct runtime tests across the runs). Final targeted Edit Mode
  filter passed 4/4. Tests cover defaults/validation, draft baseline upgrade and
  conflicts, request checks, frozen pose, arrival without another fade, pause,
  cancellation, Parry suppression, disable and rebind. The rebind test was corrected
  to wait for the Brain update which consumes binding invalidation before asserting
  cleanup; no production change was needed for that test failure.
- Live GRS02/TestSkill: 6/6 trials passed: normal Hit, world slow plus pause,
  accepted Parry during the blend, cancellation during the blend, oversized lead
  clamping, and a near-target Loop skip. With travel 0.25 s and lead 0.1 s, the first
  sampled blend began with 0.09236 s remaining. Hit pose time stayed zero, weight
  rose to 0.97189 before arrival and was 1 on arrival, despite the existing Hit fade
  of 0.46667 s. Damage was 18.86792 once, only in Hit; Hit root displacement was
  about 0.415 m. Parry/cancellation released no payload and left no pose/control
  ownership behind. Near target retained the existing transition fade.
- Preservation: live trials used runtime copies. Afterwards only the two new
  fields were saved on `Assets/Tests/TargetRush/GRS02/Skill_1.asset` to make the
  tested setup available. Its other serialized content is unchanged. TestSkill
  was restored under its original path with its original unsaved state; before
  and after scene snapshots match. Temporary scene assets were removed.
- Limits: Timeline All still previews separate phase clips rather than simulating
  movement-dependent pre-blend. Full-project and all-character playthroughs were
  not run.

Evidence: `P:/Game_RB_Project/BuildArtifacts/TargetRushPreblend/` contains build,
automated test reports, six live trial records, asset and scene snapshots.
Setup/ownership documentation updated in `SYSTEMS/SKILL_SYSTEM.md`,
`SYSTEMS/DEFENSIVE_PARRY_TEST.md` and `ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

## Per-window Parry timing in Timeline (2026-10-26)

`DefensiveParryWindow.timingMode` defaults to Inherit (zero). Timed Approach
Custom uses the window's finite positive `approachDuration` as a full duration
when approach starts, without subtracting earlier Rush travel. Start-to-Loop
still waits for Start. Other modes and Inherit retain their existing rules.
Entry All and the approach popup edit the same selected-window draft. Copy/save
preserve the fields; old JSON draft baselines are upgraded without losing edits.

- Compilation: final `CheckAssemblyBuild.ps1` passed with 0 errors / 110 warnings
  (34.53 s). Unity compiled runtime, Editor and test sources. The final edit after
  behavioral tests only clarified the inherited-duration Inspector tooltip.
- Automated: `TargetRushRunnerTests` 45/45, `TimelineAuthoringRunnerTests` 108/108,
  and `TargetRushRuntimeTests` 23/23 passed. This covers per-phase and ordinary-skill
  Custom resolution, legacy defaults/copies, invalid duration rejection, selection
  in All, independent window values, Undo/Redo, Save All, Discard, source conflicts
  and old draft baseline upgrades, plus the existing Rush runtime regressions.
- Live GRS02/TestSkill: 6/6 passed using temporary runtime copies. With the source
  Skill's Travel Duration at 0.4 s, Inherit Start captured 0.4 s; Inherit mid-Loop
  captured 0.19924 s after 0.20076 s travel. Custom Start captured the full 0.6 s
  and Custom mid-Loop captured the full 0.3 s after 0.20609 s travel. Observed
  approach durations were approximately 0.618/0.324 s, including frame-boundary
  sampling. Custom slow/pause and cancellation passed, with no prefix damage or
  remaining control ownership. The source Skill JSON remained unchanged.
- UI: inspected a GUIView capture of a temporary GRS02 authoring copy. Entry All
  shows Timing Mode = Custom and Approach Duration = 0.6 in the selected Start
  window's details while its Impact is in Loop. No clipping at 1400 x 860 logical
  window size. The temporary preview/asset was removed afterward.
- Preservation: restored TestSkill under its original path; its serialized scene
  contents match the pre-task backup. An initial blocking Editor dialog delayed
  MCP requests; tests completed after the Editor resumed. No full-project or
  all-character runtime regression was run.

Evidence: `P:/Game_RB_Project/BuildArtifacts/ParryWindowTiming/` contains build and
test reports, `runtime-results.json`, `entry-all-custom.png` and scene snapshots.
Updated setup/architecture docs: `SYSTEMS/SKILL_SYSTEM.md`,
`SYSTEMS/DEFENSIVE_PARRY_TEST.md`, `ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

## Target Rush Parry shares travel duration (2026-10-26)

Timed Approach Parry in Rush Start/Loop now reads the accepted cast's remaining
travel time through a request-checked manager/orchestrator query. Start returns
the full duration; Loop returns duration minus actual movement elapsed, independent
of animation cycles. The duration is captured before Parry suspends Rush. Start
waiting, the existing Continue suspension policy, Hit/non-Rush timers and recoil
remain unchanged. Invalid/stale requests do not fall back to the Parry timer.

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings (28.55 s).
  Unity compiled runtime, Editor and test sources; no new Console errors were
  captured. Older Timeline destroyed-target exceptions were already present
  before these checks and were not introduced by this change.
- Automated tests: `TargetRushRunnerTests` 36/36, `TargetRushRuntimeTests` 23/23,
  and `DefensiveParryRangeRunnerTests` 11/11 passed. Coverage includes duration
  snapshots, Hit/non-Rush fallback, stale/cancelled IDs, remaining time across Loop
  cycles, suspension, replacement casts, geometry, damage and legacy admission.
  The new clock fixture initially double-drove the manager through Update and
  manual Tick; disabling its automatic Update fixed the test ownership issue.
- Runtime: four GRS02 trials in a copy of the current unsaved TestSkill scene
  passed. The user's Skill_1 has Travel Duration 0.4 s and Parry Duration 0.45 s.
  Start-to-Loop captured 0.4 s (observed 0.423 s after entering the approach);
  mid-Loop spent 0.20894 s and captured the remaining 0.19106 s (observed 0.220 s).
  Measurements include frame-boundary sampling. Slow/pause preserved progress
  during pause and used the same actor clock. Cancelling the approach produced no
  impact. All cases had zero payload releases/commits/damage and clean control
  ownership afterward. Source Skill JSON was unchanged; mid-Loop cases used a
  temporary runtime clone with a Loop window, preserving the authored Start/Hit
  windows and all user settings.
- Evidence: `P:/Game_RB_Project/BuildArtifacts/TargetRushParryDuration/` contains
  build/test reports, the live-scene timing report and unsaved-scene backup.
  Full-project regression and all production characters were not exercised.

Authoring/ownership docs updated: `SYSTEMS/SKILL_SYSTEM.md`,
`SYSTEMS/DEFENSIVE_PARRY_TEST.md` and `ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

## Target Rush travel duration (2026-10-26)

Movement authoring now uses `TargetRush.travelDuration` (default 1 second) instead
of metres/second. The clock starts in Loop, respects pause/world slow/Parry
suspension, and adapts FollowTarget movement to the remaining time. The old
serialized `speed` field is retained, hidden and ignored. Existing enabled test
assets deserialize with 1 second; their speed values are not converted to seconds.

- Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings.
  Unity compiled runtime, Editor and test assemblies; `scriptCompilationFailed`
  was false and no new Console errors were captured.
- Automated tests: `TargetRushRunnerTests` passed 32/32 (1.44 s), including invalid
  duration rejection before acceptance/resources, legacy serialization, phase
  behavior, Party admission and draft conflict/Undo. `TargetRushRuntimeTests`
  passed 22/22: equal 0.6 s travel from 4 m and 10 m, 1.5 s pursuit of a moving
  target, locked-point timing, repeated-tick protection, body/NavMesh movement,
  pause/slow/clamped frames, cancellation, Parry suspension and real hitboxes.
- Runtime scene checks: a preserved copy of the current unsaved TestSkill scene
  passed four GRS02 Skill_1 trials: normal Hit (one release/commit/hit,
  18.86792 damage, Hit root motion active), Start Parry to Loop, near self Parry,
  and cancellation during Loop. No prefix damage or remaining control lock;
  the Skill asset remained unchanged during the trials.
- Evidence: `P:/Game_RB_Project/BuildArtifacts/TargetRushDuration/` contains the
  build log, Play Mode results, runtime report and a backup of the unsaved scene.
  Broad full-project regression and a manual field-Ally combat session were not
  rerun; the targeted Party admission regression passed.

The scene's original path and unsaved state are restored after testing. No
animation importer, prefab, existing Skill asset or serialized GUID changes are
needed for the duration setting. Authoring details are in `SYSTEMS/SKILL_SYSTEM.md`
and clock ownership in `ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

## GRS02 Skill_1 TestSkill setup (2026-10-25)

### Idle body-origin correction

The previous Hit XZ correction was only partial: pelvis motion was incorrectly
treated as normal pose recovery. After removing Hit's initial root offset, the
body still translated `(-0.08340, 0, +0.08120)` world metres during the blend.
Hit's end pelvis XZ is zero, whereas Idle has a constant `(0.07477, -0.09845)`
local pelvis offset plus its own skeleton-root offset. The paired clips have
matching end/start orientation, so this translation is not necessary recovery.

Normalized `GRS02_Idle.fbx`'s horizontal body origin using Generic Rig Root Node
`root.x`, no Animation Motion Node override, and XZ Root Node Position without
baking XZ. Rotation/Y are baked into the pose and Original orientation/Y retained.
Original orientation is essential: the trial with computed orientation turned
the model by the pelvis heading. The final settings retain its facing and height,
looping breathing animation, and zero extracted translation/angular motion.
Only the four importer fields changed; the FBX bytes, GUID, profiles, Skill and
runtime C# were not edited. This is the shared GRS02 Idle, not a test-only clone.

- Compilation: no C# build required; Unity reports no script compilation failure.
- Automated tests: `TargetRushRunnerTests` passed 26/26 in 1.25 seconds.
- Runtime recovery: end-of-frame capture through the entire 0.25-second blend
  and onward to fully Idle measured zero actor/pelvis horizontal translation,
  zero skeleton yaw change, and maximum planted-foot movement below 0.2 mm.
  Assertions require actor/pelvis drift below 1 mm and both feet below 2 mm.
  The skeleton root counter-translates internally while pelvis/feet stay fixed;
  skeleton-root position alone is not a valid visible-slide assertion.
- Runtime regression: all four GRS02 trials passed again (normal Hit, far/near
  deferred Parry, Loop cancellation), with one normal release/commit/hit for
  18.86792 damage and no prefix damage or stuck control. Skill JSON was unchanged.
  These checks cover this GRS02 Skill_1 → Idle pair, not every other GRS02 skill.

Evidence is in `P:/Game_RB_Project/BuildArtifacts/GRS02Skill1/HipRecovery/`:
`Idle.before.meta`, `recovery.eval.cs`, `recovery.json`, `comparison.json` and
`runtime-results.txt`. The post-test recovery capture also saved `hit-end.png`
and `idle-after.png`; both were visually inspected for body/foot continuity.
The earlier measurements are preserved under
`RootMotionRecovery/after.json`. TestSkill was returned to the original Play Mode.

### Initial Hit recovery correction (partial)

The earlier actor-displacement check missed a visual recovery defect. During
Hit the actor moved correctly, but `keepOriginalPositionXZ=true` retained the
clip's initial `(0.00594, 0, 0.19919)` offset inside the skeleton. Returning to
Idle's `(0.00863, 0, 0.01725)` root pose slid the model backward by 0.18194 m,
while the actor itself stayed at its final world position. This reproduced the
reported "moves back after finishing" symptom.

Changed only `GRS02_Skill01_Hit.fbx`'s **Root Transform Position (XZ) > Based Upon**
to **Root Node Position** (`keepOriginalPositionXZ=false`). The final importer
metadata comparison shows that single field change; clip GUID, Skill, prefab,
scene and animation curves were not edited. Start/Loop retain their prior setup.

- Compilation: no C# changes; default-assembly build not required. Native Unity
  reports `scriptCompilationFailed=false`; the final Console interval had no errors.
- Automated tests: `TargetRushRunnerTests` passed 26/26 in 1.19 seconds.
- Runtime: captured end-of-frame actor, model, skeleton-root, pelvis, Animator
  delta, root-motion policy and Hit state weight across Hit → Idle. After the fix,
  end-Hit root offset was `(0, 0, 0.00015)`, actor recovery movement was under
  0.2 mm, and the root moved 0.01725 m forward into Idle instead of 0.18194 m
  backward. Assertions for actor stability, normalized Hit root and no backward
  root slide passed. This did not validate visible pelvis/foot stability, and the
  residual body translation required the Idle-origin correction above.
- Repeated the four GRS02 live-scene regression trials: normal Hit, far and near
  Start-to-Loop Parry, and Loop cancellation all passed. Hit traveled about 0.40 m,
  released/committed once and dealt one hit for 18.86792 damage. Other trials
  produced no damage and released control. Skill JSON stayed unchanged. Unity
  was returned to the user's original Play Mode in TestSkill with actors ready.

Evidence: `P:/Game_RB_Project/BuildArtifacts/GRS02Skill1/RootMotionRecovery/`
contains `before.json`, `after.json`, `comparison.json`, original metadata and
the four-trial runtime report. The measurement probe is
`GRS02Skill1/RootMotion/hit-recovery.eval.cs`. This validation covers this Enemy
sample's Hit recovery and existing Rush/Parry cases, not other characters' clips.

### Initial Root Motion setup

Root-motion follow-up: all three `GRS02_Skill01_*` FBXs now use Generic Rig Root
Node `root`, no Animation Motion Node override, and no rotation/Y/XZ Bake Into
Pose. Initially preserved original Y/XZ; the Hit XZ setting is superseded by the
recovery correction above. Rotation uses the standard computed orientation.
Forcing the raw `root` as the Animation override was rejected during validation:
its -90-degree FBX orientation diverted forward displacement onto Y. The final
Rig-root extraction keeps it horizontal; Loop remains looping and in place.

- Compilation: importer/settings-only changes; no C# build required. Unity reports
  `scriptCompilationFailed=false` after reimport.
- Automated tests: final `TargetRushRunnerTests` run passed 26/26 in 1.53 seconds.
- Runtime: repeated all four GRS02 scene trials with final importer settings;
  all passed. Start had zero actor travel, prefix root-motion policy was inactive,
  and Hit root-motion policy was active. Hit displaced the actor by
  `(-0.0775, 0, -0.4089)` world metres toward the Player, with one release/commit,
  one hit for 18.86792 damage and no prefix damage. Far/near deferred Parry and
  Loop cancellation still released control without damage. Skill asset JSON was
  unchanged. A gameplay screenshot was inspected; Play Mode ended and the clean
  Timeline was rebound to GRS02 Entry All. The existing stale Timeline target
  exception occurred during Test Runner/play scene replacement; unrelated tooling
  was not changed in this importer task.

Follow-up artifacts: `P:/Game_RB_Project/BuildArtifacts/GRS02Skill1/RootMotion/`
contains the original importer metadata, runtime probe/results and Hit screenshot.
These checks cover the GRS02 Enemy sample; no additional Player/Ally or full
obstruction/pause matrix was run for this importer-only change.

Created `Assets/Tests/TargetRush/GRS02/Skill_1.asset`, its independent embedded
hitbox payload, test stats/model/Enemy_Base prefab, and the GRS02 choice in
`Assets/Tests/DefensiveParry/TestSkill.unity`. Enabled Loop Time on
`GRS02_Skill01_Loop.fbx`. The existing scene GRS_02 model is the Timeline authoring
target. Production GRS02 stats/model are unchanged. See
[Defensive Parry test setup](SYSTEMS/DEFENSIVE_PARRY_TEST.md#grs02-skill_1-test-2026-10-25).

- **Compilation:** `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings
  in 33.10 seconds after changing the generic harness's Rush cast routing. Native
  Unity compilation also completed with `scriptCompilationFailed=false`.
- **Automated tests:** Unity Test Runner `TargetRushRunnerTests` passed 26/26
  after that edit (6.69 seconds), including deferred Start-to-Loop Impact,
  validation, cancellation, resource settlement and ordinary Rush regression.
- **Runtime checks:** MCP coroutine invoked the same `DefensiveParryTestHarness.StartCharge`
  entry used by C in the actual TestSkill scene with the new saved GRS02 assets.
  All four trials passed: normal Start → Loop → Hit (one release, one commit,
  one player hit for 18.86792 damage); Start Parry → Loop Impact at 8 m;
  close self Parry at 2 m; and cancellation during Loop. Parry/cancel trials had
  no payload release, commit or damage. All trials released movement/approach
  ownership. No damage occurred in Start/Loop; the Skill JSON stayed unchanged.
  Verified the spawned GRS02 model, stats, movement motor and bound body capsule,
  and visually inspected the Hit screenshot.
- **Authoring:** full Skill validation has no errors; its intentionally early
  Hit Cast Point (frame 1/35, before the frame-7 hitbox) emits the existing
  extreme-Cast-Point warning. Asset copying briefly reported the template's
  duplicate ID before the new unique `test_grs02_skill_1` ID was assigned.
  Existing Inspector exceptions and a stale Timeline target after Test Runner
  scene recreation were observed; the Timeline was rebound to the scene GRS_02
  model with Entry All and Loop Impact selected, with no unsaved draft. The final
  runtime/cleanup Console interval had no new errors. Existing helper/aim/weapon
  setup warnings remain; this test does not validate those unrelated systems.

Artifacts: `P:/Game_RB_Project/BuildArtifacts/GRS02Skill1/build.log`,
`runtime.eval.cs`, `runtime-results.txt`, and `GRS02_Hit.png`. Initial diagnostic
trials found the external-cast route rejected Rush; the harness now uses its
standard runtime slot path, as the dedicated Rush panel already does. The probe
also waits four spawn frames to respect the harness's input-admission delay.
This run covers the new Enemy sample, not another full Player/Ally Party Command,
pooling, obstruction or pause/slow-motion matrix. Play Mode was stopped afterward;
the saved scene keeps GRS02 selected and the user's prior model placements.

## Rush Start acceptance with Loop Impact (2026-10-25)

`DefensiveParryWindow.impactPhase` preserves SamePhase by default and supports
Timed Approach Start → first Loop. Entry All edits the owning Start window and
the separate Loop Impact, including cross-boundary dragging and Undo/Save/Discard.
The handoff binds Impact at the phase boundary before the graph can advance.

- Compilation: required `CheckAssemblyBuild.ps1` passed with 0 errors and 110
  existing warnings. Unity compiled runtime and Editor sources. Console also
  recorded Hot Reload's stale new-file diagnostics during import, Inspector
  reload exceptions and Pipeline timeouts; these are distinct from source
  compilation. Build log: `../BuildArtifacts/TargetRushCrossPhase/build.log`.
- Automated tests: Target Rush Edit Mode **26/26**, Target Rush Play Mode
  **18/18**, Parry Range/Readiness **11/11**. The full Timeline run passed
  **105/107** initially: the new test expected an unsnapped quarter-frame time,
  and the existing keyboard-input fixture missed an edit during window focus
  changes. The frame-aligned assertion was corrected; final targeted Rush Parry
  tests passed **9/9**, and the existing All drag/details fixture passed **1/1**
  on isolated rerun. The real-window Parry test drags Start Impact into Loop,
  reselects it there, and retimes it at 1280 and 850 px widths. Legacy
  Window/Timeline/Impact NUnit fixtures passed **31/31** via the Editor reflection
  harness. Tests cover close/far forced Loop, waiting past Close, stale request
  IDs, cancellation/refund/restart, first-cycle preservation across a simulated
  long frame, phase validation, shared draft conflicts and snapshot upgrades.
- Runtime checks: live TestSkill passed **9 scenarios** using unsaved skill
  clones: Ally interruption, self-guard Continue with LockedPosition, a close
  target that must enter Loop, cancellation during Start and Loop, pause, world
  slow, a wall added during Start, and target death. Every accepted window stayed
  valid after Start Close; Start remained stationary. Successful interruptions
  confirmed one Parry without payload release; Continue released/committed once.
  Cancellation and lost targets confirmed no Impact/payload and no remaining
  movement/guard lock. The initial harness inherited the Editor's 0.1 time scale
  and timed out; replay temporarily uses 1 and restores the prior scale. The
  death trial was corrected to call `HealthSystem.Die()` instead of only changing
  HP, and passed separately. See `../BuildArtifacts/TargetRushCrossPhase/live-results.txt`
  (8 passed cases plus the superseded HP-only trial) and `target-death-results.txt`
  in that directory. Source assets remained unchanged. No new Console errors
  occurred during the scene checks.
- Draft preservation: after exiting Play Mode, the original Timeline was rebound
  to `Rector.Test` without Save/Discard. Its source JSON and authored Parry
  window values matched the pre-change capture (apart from the added default
  field). It still reports **Unsaved: Parry**, with no Parry or timeline conflict.
  Evidence: `../BuildArtifacts/TargetRushCrossPhase/editor-after.json`.
- Scope: no standalone player build or exhaustive device/frame-rate matrix was
  run. Existing Play Mode fixtures cover root/nested peers, body collider/NavMesh,
  pool reuse and model rebind; the new deferred route was also checked live with
  Rector and Player/Ally guards. These checks do not claim a full project regression.


## Layered item icons, category colors and Legendary (2026-10-25)

- **Compilation:** required `CheckAssemblyBuild.ps1` passed with **0 errors /
  110 warnings**, 42.93 s. Unity Editor compilation also reports
  `scriptCompilationFailed=false`, including the Editor fixtures and new test
  asmdefs. Evidence: `../BuildArtifacts/ItemIcons/assembly-build.log`.
- **Edit Mode:** `ItemIcons.Tests` passed **12/12**, job
  `83f8733963244041b2ccad700edeadc7`. Covers production prefab bindings, all 16
  background mappings, definition/instance rarity, empty/rebind/reuse behavior,
  host tint restoration, legacy saves, Legendary affixes/caps/prices and fallbacks.
  Evidence: `../BuildArtifacts/ItemIcons/editmode-results.json`.
- **Play Mode:** **10/11 passed** in the combined Accessory, GunMenu, Supply and
  ItemIcon run (`29c5bddada484f3fb18975c908053a3b`). The actual GraphicRaycaster
  test passes with the transparent host; decorative layers do not intercept hits.
  All four GunMenu and all five Supply cases pass. Accessory's equip/unequip and
  layered image assertions pass, but its later character return-fade assertion
  fails. A focused rerun with real cutout artwork reproduces that failure at
  `BasementAccessoryTestFixture`'s `sawCharacterReturn` assertion (job
  `51da311c2d0543bb8b1831833c417003`). This screen suite is **not fully passing**;
  return-fade gameplay code was not changed in this task. Evidence:
  `playmode-first-results.json` and `accessory-retest-results.json` in the same
  artifact folder. An intermediate run timed out during domain reload before
  initialization and is not counted as a test result.
- **Rendering/assets:** rendered the actual shared prefab in disposable preview
  scenes: `rarity-category-preview.png` shows 16 combinations;
  `all-item-preview.png` shows all 24 cutouts. All PNG cutouts have real alpha.
  Imported 40 sprites, remapped 25 definitions (18 accessories / 7 weapons), and
  verified accessories retain 8 Offensive / 5 Defensive / 5 Utility, all Common.
  The shop row's nested view explicitly inherits its host's Default layer;
  other production views use UI. Final prefab assertions pass across **69**
  production icon views, with zero host/child layer mismatches. Migration is repeatable through
  `AgentScripts/LayeredItemIconAuthoring.cs` without saving unrelated scenes.
- **Limits:** no full manual drag/drop sweep or standalone player build was run.
  Console retains unrelated SkillAnimationVfxEditorWindow missing-target and
  Inspector serialized-object/cast exceptions. These are not reported as a clean
  Console. The original TestSkill scene remains active after test cleanup.

## Rush Parry windows in every phase (2026-10-25)

Start, Loop and Hit now own phase-local Parry windows. All supports adding,
selecting, dragging and editing Open/Close/Impact through the shared Parry draft.
Runtime supports Contact and Timed Approach; Cooperative remains rejected.

- **Compilation:** `CheckAssemblyBuild.ps1` passed with 0 errors / 110 existing
  warnings (55.21 s). Unity Editor compile passed; `scriptCompilationFailed=false`.
  Evidence: `../BuildArtifacts/TargetRush/parry-assembly-build.log`.
- **Automated tests:** Unity Test Runner passed Timeline Authoring **105/105**,
  Target Rush Edit Mode **20/20**, Parry Range/Readiness **11/11**, and Target Rush
  Play Mode **18/18**. After the final Editor fix, targeted Rush Parry cases passed
  **5/5**, including re-enabling from another phase and retaining the shared draft.
  The existing Window/Timeline/Impact NUnit fixtures also passed **31/31** through
  their reflection harness. Results are in `parry-validation-summary.json` and
  `parry-legacy-regression.txt` under `../BuildArtifacts/TargetRush/`.
  A broader whole-assembly attempt stalled after domain reload and was cancelled;
  it is not counted as a passing run. The focused suites above completed.
- **Runtime checks:** actual TestSkill actors passed **10/10** trials through the
  Player interruption command: Contact and Timed Approach in all three phases,
  Continue from Start/Loop using self guard with a clear route, and Continue from
  Start/Loop with an Ally blocking the route. Clear-route Continue reached Hit,
  released/committed once and applied the normal later hitbox damage. Blocked
  routes cancelled before Payload with no lingering motion or guard locks.
  Interrupt in Start/Loop released/committed zero times; Hit retained its normal
  committed cost. Evidence: `parry-live-results.txt`, `parry-contact-results.txt`.
  An initial Contact Hit probe closed at 0.6 before the fixture's Hitbox opened at
  about 0.68; extending the test window to include contact passed normally.
- **Movement coverage:** Play Mode tests use real CharacterController movement
  and NavMesh support during Parry handoff, including explicit Impact at Loop
  normalized time 2.9, resume, cancellation/refund and immediate restart. The
  existing Rush body/NavMesh, wall, ground, target life, pause/slow, damage and
  model-rebind cases also passed. The live Rector trials exercise the body/NavMesh
  path with actual guard selection, recoil and hitboxes.
- **Authoring checks:** actual IMGUI drag/details tests passed at widths 1280 and
  850. Legacy windows still default to Hit; prefix windows do not create payload
  events. Save/Discard/Undo/Redo and cross-phase isolation passed. No production
  Skill, prefab or scene was changed to enable Parry. Live checks used disposable
  Skill copies and confirmed the source JSON was unchanged.
  Combined-window capture: `../BuildArtifacts/TargetRush/rush-parry-timeline.png`
  (temporary authoring fixture, not a modified production Skill).
  Removed the temporary fixture and rebound the real Rector.Test window to
  `RectorRush_LockedPosition`, All view, retaining serialized Entry `rush.loop`.
  The user cancelled an unsaved-draft dialog during recovery; source and working
  Skill JSON matched before/after rebinding, with no conflict. The existing
  `Unsaved: Timing / VFX` state was retained; no Save All or Discard was issued.
  Console contains MCP timeout diagnostics from this recovery; compilation
  remained successful. The scene's unsaved Editor state was not saved.
- **Limits:** the complete pause/death/rebind matrix during an active Parry was
  not replayed for every actor and phase combination. Cooperative Rush is rejected
  intentionally. Continue still respects collisions, including a guard remaining
  in the route; a prefix window with no step bindings does not suppress later Hit.

## Direct marker editing in All (2026-10-25)

All now edits VFX, AudioCue and Hitbox markers through the existing details panel
and draft sessions. Selection ownership is independent of preview phase; dragging
clamps to the owning phase and the first Loop cycle. No runtime sources changed.

- **Compilation:** Unity Editor recompile passed without compiler errors.
  Changes are in Editor sources and the test asmdef bridge; the default-assembly
  `CheckAssemblyBuild.ps1` check is not applicable to this change.
- **Automated tests:** targeted All coverage **7/7 passed** (17.31 s), job
  `ec4924e2cf3d46d4a03f7dd437da222b`. Covers VFX reorder/identity/Undo/Redo,
  AudioCue phase clamping/Undo/Discard, Hitbox save and prefix isolation, plus
  existing sequence/preview tests. Real-window tests drag all three marker types
  and edit their visible time fields at widths 1280 and 850 without leaving All.
- **Regression tests:** Timeline Authoring **102/102 passed** (115.68 s), job
  `0e3884e141874bf19fffd6f4f3b83dbc`, including existing layout, input, draft,
  Save/Discard, conflict and authoring coverage. Evidence:
  `../BuildArtifacts/TargetRush/all-entry-editing-editmode.json`.
- **Live Editor check:** rebound the window to the current Rector.Test target
  in TestSkill after Test Runner recreated scene objects. Its current source is
  `RectorRush_LockedPosition`, with serialized Entry `rush.loop` preserved.
  All displays the selected HitStart's local timing in the details panel while
  retaining the combined timeline. Source JSON is unchanged, draft status Saved,
  preview stopped. Screenshot: `../BuildArtifacts/TargetRush/all-entry-editing.png`.
  Console still contains the three pre-existing Inspector serialized-object/cast
  exceptions; no compiler errors were reported.
- **Runtime scope:** this change is Editor authoring only. Gameplay movement,
  damage and cast execution were not changed or rerun in Play Mode.

## Target Rush combined All Entry preview (2026-10-25)

Editor-only overview joins Start, configurable Loop cycles and Hit. It keeps
normalized marker data and existing entry IDs intact. Double-click opens the
original Entry using the same draft. No runtime Skill/prefab migration is involved.

- **Compilation:** Unity recompile passed; `scriptCompilationFailed=false`.
  Only default Editor sources changed, so `CheckAssemblyBuild.ps1` was not
  required. Console retains the existing Inspector serialized-object/cast
  exceptions; no compiler errors were reported.
- **Automated tests:** Timeline Authoring **98/98 passed** in 99.65 seconds,
  job `596f094114594b09bc58459c9ebc97df`. New coverage checks speed/cycle/boundary
  mapping, invalid clips, preservation of the original source/draft/entry,
  Hitbox isolation, phase playback, silent scrubbing and audio/animation cleanup.
  Existing real-window input, layout, Undo/Save/Discard and authoring tests passed.
- **Live Editor checks:** the actual Rector.Test authoring target previewed
  `rush.start > rush.loop > main`, completed once and stopped cleanly. Source
  Skill JSON matched the pre-change snapshot; status remained Saved. Restored
  the target after Test Runner recreated scene objects and left the window on
  All at time zero. GUIView capture confirms the joined tracks and markers.
  No gameplay Play Mode test was run for this Editor-only feature; runtime Rush
  movement is intentionally not simulated by All preview.

Evidence: `../BuildArtifacts/TargetRush/all-entry-editmode.json` and
`all-entry.png`. Authoring instructions are in `SYSTEMS/SKILL_SYSTEM.md`.

## Playable Target Rush fixture in TestSkill (2026-10-25)

`Assets/Tests/DefensiveParry/TestSkill.unity` retains the existing party, arena,
camera and Defensive Parry controls. Added `TargetRushTestController` and a
toggleable BoxCollider wall, plus two dedicated test Skills under
`Assets/Tests/TargetRush/`. These use the real Rector model, animation clips and
owned heavy-attack hitbox payloads. Production Skill/prefab assets are unchanged.
See `SYSTEMS/SKILL_SYSTEM.md` for controls and test tuning.

- **Compilation:** `CheckAssemblyBuild.ps1` passed with 0 errors / 110 warnings
  (55.15 s; `../BuildArtifacts/target-rush-scene-build.log`). Unity recompile passed.
- **Automated tests:** Unity Edit Mode `TargetRushRunnerTests` passed **16/16**,
  job `ffe464adc1944c7ba4fcdbf2cd80b6fe`. No new Test Runner Play Mode batch was
  needed for the scene-local controls; the live-scene checks below exercised them.
- **Runtime checks:** Unity MCP drove ten trials in the actual saved TestSkill
  scene, **10/10 passed**: stationary Follow, Follow after a 5 m dodge, Locked
  dodge/whiff, wall appearing during Loop, cancel in Start/Loop/Hit, blocked
  admission, cancel then immediate restart, and close-target Start > Hit.
  Follow trials released/committed once and dealt **18.86792** damage after
  defense. Locked dodge released/committed once with zero damage. Blocked and
  pre-Hit cancelled trials released zero payloads. The cancel button now requests
  interruption through CharacterAnimDriver, which also stops the animation.
  The final runtime Console query returned zero errors. Captured Game View
  confirms the right-hand test panel does not overlap the existing debug panel.

Both test assets passed full authoring validation with no issues and own their
copied payload subassets. Trials temporarily used 1x game speed, then restored
the user's 0.1x Unity toolbar setting. Editor returned to Edit Mode. Evidence:
`../BuildArtifacts/TargetRush/testskill-{editmode,runtime}.json` and
`testskill-final.png`. Physical keyboard/mouse operation and subjective audio
quality were not manually checked; MCP invoked the same button handlers.
This is an Enemy-to-Player fixture; live Ally Party Command CP/HUD remains outside
this scene check.

## Target Rush (2026-10-25)

Target Rush is opt-in per Skill. No production Skill or prefab is enabled by the
implementation. Authoring/setup and supported routes are described in
`SYSTEMS/SKILL_SYSTEM.md`; request ownership is in
`ARCHITECTURE/ANIMATION_COMMAND_FLOW.md`.

Dedicated fixtures:

- `TargetRushRunnerTests` runs the typed `SkillTargetRushTests` Edit Mode cases:
  default-disabled compatibility, validation, admission before acceptance/cost,
  unsupported routes, close-target skip, cancellation/refund/restart, dead/recycled
  targets, current-position Party planning, phase drafts/Undo/conflicts and audio
  handle ownership.
- `TargetRushRuntimeTests` uses real Play Mode frames for FollowTarget and
  LockedPosition with root/nested modules, body collider/NavMesh, dynamic walls,
  missing ground, death/pooling, disable/rebind, pause/world slow/clamped frames,
  and real hitbox damage versus a locked-point whiff. Fixture teardown restores
  time settings and releases pause/slow tokens even after assertion failures.
- `AnimationTimelineAuthoringTests.RushPhasesSaveTogetherAndKeepHitboxMarkersInHit`
  exercises the actual Timeline window's phase switch, Save All/Discard, audio,
  and rejection of a gameplay marker added to Start.

Compilation: `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**
(`../BuildArtifacts/target-rush-build.log`). Unity recompile also passed for
Editor/test sources; the final Editor query reported `scriptCompilationFailed=false`.
Console inspection retained existing Transform/Animancer Inspector exceptions
and intentional animation-observer/root-policy exception probes. The Console as
a whole is not claimed error-free.

Automated checks:

- Broad Edit Mode run: **328/338 passed** before fixes. This included Skill Cast
  Architecture, Skill Cast Transaction, Party Commands, Animation Transition,
  Target Rush and Timeline Authoring runners. The ten failures were resolved:
  approach-only tests need a null-safe Rush guard, VFX anchor edits must retain
  playback while actual scrubbing pauses audio, and two stale Party fixtures
  needed an explicit Skill clip under the existing clip-ownership contract.
- Final affected Edit Mode rerun: **198/198 passed**, covering Target Rush,
  Party Commands, Animation Transition and the four VFX anchor-edit cases.
  Counts overlap the broad run; do not add them as unique-test totals. The new
  three-phase Save All/Discard/Hitbox-isolation case passed in the broad run.
- Final Play Mode `TargetRushRuntimeTests`: **14/14 passed**. This includes
  exactly one real damage application after Hit, zero damage for a locked-point
  dodge while still committing the cast, both movement modes, nested peers,
  body/NavMesh movement, dynamic obstruction and lifecycle cleanup. The clock
  case holds pause, applies 0.5 world slow and injects 80 ms frame stalls while
  clamping game delta to 20 ms. Early runs exposed the CharacterController's
  normal skin lift being mistaken for blocked movement, and coincident
  frame-zero HitStart preceding payload subscription; both have regression
  coverage in the final passing suite.

Runtime/asset checks through Unity MCP: read-only inspection confirmed
`Player/Player.prefab` and `Player/Ally_Stryker.prefab` use CharacterController
with nested HealthSystem peers, `AI Ally/Ally.prefab` has its health at the root,
and `GameEnemy/Enemy_B_GR_01 Variant.prefab` uses a CapsuleCollider with nested
health. Before adding the TestSkill fixture above, all **43 SkillDefinition assets had Rush disabled**. Synthetic clips
and temporary objects/assets are test fixtures, not production Skill assets.

Production encounter tuning, physical input, listening/viewing authored media,
and live Party CP/HUD behavior have not been manually exercised with a production
Rush asset. Party admission/current-position behavior and existing command
regressions are automated; CP spending code retains its existing accepted-command
path. No production Skill was created or enabled for these checks. Editor was
returned to Edit Mode, and unrelated scene/material edits were preserved.

Evidence: `../BuildArtifacts/TargetRush/` contains before/final test summaries
and the final prefab/disabled-skill audit.

## Targeted Defensive Parry offers (2026-10-23)

Enemy casts capture `SkillTargetHandle` once and send offers only to that Player.
Fixtures must provide a live target; proximity or registry membership no longer
creates eligibility. `DefensiveParryRangeRunnerTests` retains its historical name
but now verifies legacy range independence/reentry, Contact lane/floor/LOS,
target identity/life, receiver reenable/rebinding, stale callbacks, window
consumption, sticky selection and ready-only cue/input agreement. Skill lifecycle
tests check the same target handle on immediate/animated start, release, commit,
cancellation and execution failure. The Enemy melee integration test also changes
the sensor target after acceptance and verifies the request stays locked.

Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors / 110 warnings
(`../BuildArtifacts/TargetedParry/build-final.txt`). Unity MCP full recompile
completed with no compile errors, including Editor/test assemblies. Console was
inspected: intentional observer-exception tests, existing Unity/Animancer
Inspector exceptions and one MCP timeout remain in history; the Console as a
whole is not claimed error-free.

Automated checks:

- EditMode filter `Parry`: 241/243 passed. Two asset checks remain failing outside
  the changed offer code: `AuthoredBeginSegmentKeepsFeetNearGround` measures
  `foot.l` at 0.253048718 m versus a 0.25 m maximum; and
  `ProductionAssetsHaveNoDefensiveTestDependencies` detects a test dependency in
  `Assets/Prefab/GameEnemy/Enemy_B_GR_01 Variant.prefab`. No animation or prefab
  assets were changed to bypass those checks. Result:
  `../BuildArtifacts/TargetedParry/parry-final-summary.json`.
- Focused offer runner: 11/11; SkillCastArchitectureTests: 23/23;
  SkillCastTransactionSmokeTests: 26/26. These overlap the broad filter and must
  not be added together as a unique-test count.
- PlayMode `DefensiveParryRangeRuntimeTests`: 1/1, exercising range exit/reentry,
  playback cancellation and the next cast across real frames.

Runtime: MCP scripts exercised actual Rector Skill 1 and Three Beat in
`RectorDefensiveParry.unity`, using the request API with real party actors and
animation. Near (2 m), far (12 m), no Ally/self guard, temporary unready/reentry,
wall rejection then removal, lateral sidestep, no input, and Three Beat passed.
Three Beat accepted and succeeded exactly three times; no-input applied damage.
Checks verified reservations and movement/control cleanup after resolution or
cancellation (dead actors correctly remain unable to move).

Two-Enemy checks verified one accepted offer per input and stable selection.
With the unselected attack cancelled after acceptance, the selected Parry
succeeded. With both attacks left live, the other hit interrupted the guard and
damaged Player; cleanup still passed. This is retained combat behavior, not
multi-attack immunity. Evidence: `../BuildArtifacts/TargetedParry/runtime.txt`
and `runtime-sidestep.txt`; in-memory audit sources are alongside them, outside
Assets. Physical keyboard input, standalone builds and a fresh visual cue
screenshot were not tested. Contact/Cooperative, recoil and camera regressions
were covered by automated tests rather than a separate manual combat session.

Play Mode was stopped; GameSetup remained clean in memory, the previous start
scene setting and timeScale 0.1 were restored. Earlier range-cap and dim-warning
validation entries below are historical and superseded by this contract.

## Formation watchdog at low frame rates (2026-10-23 follow-up)

Resolved the render-hitch limitation recorded in the formation ownership check
below. Chain playback and formation's fallback watchdog now share a bounded
`AnimationPlaybackWatchdog` budget driven by clamped `AnimationDeltaTime`, not
unscaled `WorldTime`. The start frame is excluded; timeout is recognized after
the exhausted frame could evaluate animation events. Clip duration, playback
speed and authored grace remain the source of the timeout; no quality settings,
global clocks, serialized parameters or prefab/graph bindings were changed.

- Regression first failed on the previous implementation with `Playback
  interrupted` (`FormationWatchdog/regression-before.json`). The test deliberately
  sleeps 100ms per frame while clamping game delta to 20ms, advances a real
  utility playable, and checks both normal speed and 0.5 world slow, pause/resume,
  exactly one relocation, both casts, two completed requests and released control.
  A separately stalled graph still fails within a bounded number of frames,
  releases reservation/playback and sets retry cooldown. Temporary time settings
  are restored in a finally block.
- Compilation: required `CheckAssemblyBuild.ps1` passed, **0 errors / 110
  warnings**. Unity also compiled the new runtime file, Editor fixture and test
  wrapper with `scriptCompilationFailed=false`.
- Automated: Play Mode category `FormationFollow` **9/9 passed**, including the
  new `FormationWarpSurvivesClampedFrames`; Edit Mode AnimBrain smoke filter
  **142/142 passed**, including its existing wrappers.
- Production: GameSetup -> Test Stage 03 MapRun, loaded Aires/Feno and both real
  EveryFrame trees. Kept the original **PC_RPAsset render scale 1.5** and normal
  `maximumDeltaTime=0.3333333`. A temporary Editor callback injected 800ms hitches
  for 25 frames, then removed itself. Recorded unscaled deltas of **0.83-0.90s**
  versus animation delta **0.333s**. Requests 31/32 completed Warp Out and 33/34
  completed Warp In, with CanMove=false at each cast. Neither actor emitted an
  interruption; both were visible, movable, unreserved and free of chain
  playback afterward, with no new warp through frame 8533. No render-scale
  adjustment or asset cloning was used in this run.
- Console: **0 errors and 0 watchdog warnings** in the production run. Other
  warnings include the existing StageIntro kinematic-velocity restore messages.
  Meta audit remains **64 missing-script errors / 13 warnings** in unrelated
  assets, with no error on the new watchdog file. Editor returned to Edit Mode;
  no scene was saved and prior user changes were preserved.

Evidence: `../BuildArtifacts/FormationWatchdog/` contains `build.txt`,
`regression-before.json`, `playmode.json`, `editmode.json`, `production-events.txt`,
`production-after.json`, `production-console.json`, `production.png`, and
`meta-audit.json`. This is the validation for the watchdog follow-up; the earlier
broader enemy-suite failures below are outside this change and were not rerun.

## Formation Follow / Warp ownership (2026-10-23)

The two companion graphs now expose `WarpToFormation` before
`MoveToFormationSlotNavMesh` under a Selector. Run the Edit Mode `Formation`
filter and Play Mode category `FormationFollow` through Unity Test Runner.
The category includes `ContextFormationControlAndAbort`,
`LegacyAllyTreesFollowMovingPlayer`, the movement-ownership bridge, and five new
formation cases. The legacy-named graph test now asserts the explicit Follow
task's bindings in both production trees.

The new cases exercise real AnimBrain/Driver utility playback while CanMove is
false, a single cast-time relocation, return to follow, two actors sharing each
graph, invalid-path handoff after two seconds, absent clips, stalled events,
timeout, paused retry cooldown, rejected destinations, and teardown. Interruptions
include combat, stun, external control, down/death, external agent suspension,
module replacement, tree abort, disable/re-enable, old-life callbacks, replacement
playback, cinematic ownership, and an injected active knockback. Normal hit
admission rejects Chain playback, so the knockback case injects the motor state
to verify continuation policy without changing that existing hit-admission rule.
Reentrant cancellation also starts a new request and reservation, then verifies
that old cleanup leaves its visibility and controls alone.

Headless fixtures advance the real Animancer playable graph explicitly and use
short synthetic clips; they are separate from the production MapRun smoke check.
Root and nested peer layouts are both covered. Graph migration is invoked through
Opsive API and tested for idempotence and node GUID preservation.

Compilation, automated results and production evidence are recorded in
`../BuildArtifacts/FormationWarp/`; see the final validation results below.

Final validation results:

- Compilation: required scanned-source `CheckAssemblyBuild.ps1` passed with
  **0 errors / 110 warnings**. Unity compiled runtime, Editor and test assemblies.
- Automated: Play Mode `FormationFollow` **8/8 passed**; Edit Mode `Formation`
  **9/9 passed** (including seven PartyFormation cases, migration and menu
  formation separation); `CharacterAnimBrainSmokeTests` filter **142/142 passed**
  including the existing wrapper cases. Final JSON reports and `build-final.txt`
  are in the evidence directory.
- Production: GameSetup -> Basement -> Test Stage 03 MapRun, using the loaded
  Aires (`Ally 1`) and Feno (`Ally 2`). Intro was skipped through the rig's normal
  disable/cleanup path. Both EveryFrame trees contained one Warp and one Follow,
  bound their own Ctx, and resolved a root motor with a nested animation brain.
  Moved both to admitted NavMesh at (-23.00, -0.79, -3.70). Requests 65/66 each
  completed Warp Out with CanMove=false at the cast; 67/68 completed Warp In.
  Both were visible, unreserved, movable and free of chain playback afterward.
  Moving Player to (0.00, 0.09, 4.20) made them follow to (-1.50, 0.01, 2.40)
  and (1.50, 0.01, 2.40); no additional warp requests were emitted through
  frame 3269. Evidence: `production-events.txt`, `production-after-warp.json`,
  `production-follow-resumed.json`, and `production-after.png`.
- Rendering limitation: at the original 2560x1440 setting this Editor ran near
  1 FPS (unscaled delta ~0.7-0.9s versus clamped animation delta ~0.333s). The
  existing Brain watchdog interrupted clips before their cast, despite correct
  lease cleanup. The successful production check used a temporary cloned URP
  asset with render scale 0.25, bringing frame delta below 0.1s. The original
  pipeline was restored; no quality asset or scene was saved. The extreme-frame-
  hitch timing mismatch remains outside this formation ownership change.
- Production rebind initially exposed `ArgumentNullException: mask` in
  presentation-layer disposal. Removing its null-mask reset fixed the repeated
  initialization exception; the animation smoke suite and subsequent MapRun
  run verified the correction. Final Console contained one MCP evaluation
  timeout, with no gameplay exceptions after this correction.
- Broader AI run before final focused validation: 10/16 passed. Besides the
  subsequently fixed formation timing regression, `LiveTreeSharesAssetButNotActorState`
  failed its occluded-target assertion; NavigationAndRecovery, ReloadAndAbort,
  RealReloadCompletesWithoutHeldFire and WorldSlowPauseAndMovementHandoff then
  failed in Setup with no sensor target. These enemy-suite failures were not
  changed or claimed fixed by this task; the full AI suite is not green.
- Project meta audit reported **64 missing-script errors / 13 warnings** outside
  the new formation files (`meta-audit.json`); those unrelated assets were left
  intact. Editor was returned to Edit Mode, with prior user changes preserved.

## Animation Profile legacy cleanup (2026-10-22)

Removed character-level Skill fallback and unused left/right Dash slots, standalone
Parry animation assets, their serialized bindings, migration tool and compatibility
APIs. The two clipless production Skills (Aires Active and Feno Minigun Turret) now
own the complete former Roma_Grenade transition. Parameterless animation commands
and the helper's no-Skill pose path were removed; helper input requires a configured
Party Command. Explicit Skill execution and immediate/external-animation policies
are unchanged.

- Compilation: `CheckAssemblyBuild.ps1` passed after the final runtime edit,
  **0 errors / 110 warnings**. Unity compiled runtime, Editor and PlayMode test code
  successfully. HotReload reported transient errors while the migration type was
  being removed; the final full Unity compile has no errors.
- EditMode: **141/141** AnimationTransitionRegressionRunnerTests and **94/94**
  SkillDefinition tests passed. Coverage includes animation lifecycle, missing/null
  Skill clips, production transition ownership, Combo execution, Parry ownership,
  profile override, contact-melee interception and SkillManager contracts.
  An initial broader ParryReadyCue run was **244/245**; its only failure is the
  previously recorded `PartyHudTests.SeparatePrefabKeepsFourColumnsAndThreeHpOnlyAllies`
  assertion at line 45. The HUD prefab was not changed.
- PlayMode: **3/3** AnimationArchitectureRuntimeTests passed: real-frame movement
  intent ordering; both migrated production Skill clips reaching one cast moment,
  completing, cancelling without a cast and returning to locomotion; four-direction
  Dash and character-owned Parry/struggle/impact/completion/interruption. These are
  animation integration checks, not a full production combat playthrough. Actual
  Aires taunt and Feno summon payloads were not exercised in a live gameplay scene;
  the existing automated SkillManager and melee payload contracts passed.
- Data: all **95** captured ScriptableObject records match the baseline after only
  the intended transition migration and field removals. This comparison preserves
  separate sub-assets even when their names match. Parry data, other Skill clips,
  payload settings and the seven Combo roots are unchanged. Scoped reference diffs
  contain only the expected additions/removals; no new broken reference was found.
  Unity's prefab save upgraded old Rigidbody serialization names/version while
  preserving their values. Original clip/model files and surviving GUIDs are retained.
- Static metadata scan: **64 existing missing-script errors / 13 warnings** across
  the project; all 64 errors are outside changed files. There are no duplicate or
  malformed GUID errors. The old asset/script GUIDs and removed serialized fields
  have no remaining runtime/asset references in this scope.
- Editor: GameSetup is stopped and clean, its file hash matches the before-run
  baseline, and pre-existing unrelated edits were preserved. Test-runner changes
  to Time Scale (**0.1**) and Enter Play Mode Options (**1**) were restored. Existing
  Transform/Animator inspector and Animancer SoloAnimationEditor exceptions remain;
  this does not claim a globally error-free Console.

Evidence: repository-root `BuildArtifacts/AnimationLegacyCleanup/`, including
`build-final.txt`, `animation-final.json`, `skills-final.json`, `playmode-final.json`,
`verification.json`, `reference-diff.json`, `meta-check.json` and before/after snapshots.

## Animancer callback after test teardown (2026-10-21)

Reproduced the exact `AnimancerLayer.Play -> LocomotionState_Live -> OnSkillEnd`
NullReferenceException by capturing a skill end delegate, destroying the EditMode
fixture, then invoking the delegate. The lease/generation still matched although
the Unity Brain/profile had been destroyed. `AnimationTimelineBinding` now checks
host lifetime and playable validity before state callbacks, and host lifetime for
channel guards. Lease cleanup remains independent of playable validity.

- Compilation: `CheckAssemblyBuild.ps1` passed, **0 errors / 110 warnings**;
  Unity 6000.3.25f1 also compiled the runtime and Editor test changes successfully.
- EditMode: **138/138 animation transition regression cases**, including three new
  destroyed-host/state/fixture callback cases, and **94/94 SkillDefinition cases**
  passed. The broader two-assembly run was **332/333**. Its only failure is the
  unrelated `PartyHudTests.SeparatePrefabKeepsFourColumnsAndThreeHpOnlyAllies`
  assertion at line 45: the existing `PlayerUI_PartyHud.prefab` has `FollowUpOffers`
  active. That prefab is clean and matches Git; its configuration was preserved.
- PlayMode: `AnimationArchitectureRuntimeTests.LiveAndCrawlConsumeMovementInTheWritingFrame`
  passed **1/1**. This is a frame-order check, not a full gameplay playthrough.
- After-run checks: no recurrence of the locomotion callback exception was found
  after the final EditMode run. Expected exception-probe logs and existing Unity
  Transform/Animator/SoloAnimationEditor inspector exceptions remain distinct from
  this callback fix; the Console is not globally error-free.
- Preservation: **73 serialized files plus 73 .meta files** match the fresh
  before-run hashes. The complete audit of **2,035 objects / 20,941 reference fields**
  is unchanged, including GUID/local IDs and all **28 pre-existing missing references**.
  GameSetup is stopped, clean, and retains its original 11 roots. No asset resave or
  migration was performed for this fix.

Evidence: repository-root `BuildArtifacts/AnimancerCallback/`, including
`reproduction-before.txt`, `editmode-results.xml`, `playmode-results.xml`,
`build-result.txt`, `hashes-before.json`, `audit-before.txt`, and `audit-after.txt`.
The preliminary test run's three new cases tripped on ordinary dynamic-clip warnings
because of an overly broad explicit log assertion; the final run uses the normal
Test Runner error handling and asserts no callback effects after destruction.

## Skill Inspector reconnect and visual verification (2026-10-21)

This follow-up supersedes the incomplete Inspector checks recorded below.
Reconnected to `RB_Project` on Unity 6000.3.25f1. The previously stalled test had
actually failed: Odin normalized a Hitbox LayerMask from `-1` to the named-layer
bits during drawing. A scoped payload drawer now preserves all 32 bits until an
explicit edit. Visual review also found non-finite layout heights when Odin drew
a populated Hitbox step list; Hitbox uses Unity serialized drawers and its existing
HitboxStep PropertyDrawer directly.

- Compilation: Unity compiled the Editor/test changes successfully. No default
  Assembly-CSharp source changed, so CheckAssemblyBuild was not required.
- Automated: **94/94 EditMode tests passed again**, including real Aires Hitbox
  payload data, expanded steps, finite layout checks, Show All, collapsed sections,
  unchanged JSON/file bytes and clean dirty flags for root and embedded objects.
  Existing Hitbox/Parry smoke assertions passed **51/51** again; source-selection
  assertions passed **3/3** again. MCP disconnected/timed out while waiting, but
  completed XML and smoke reports were recovered and inspected.
- Visual: inspected actual Unity GUIView render captures for Projectile, Heal,
  Hitbox, Composite, Summon and Combo, Animation & Timing, the explicit source
  chooser, and Single/Combo Timeline tracks. Temporary copies were used; Heal and
  Summon were temporary authoring fixtures. The blank Hitbox view was corrected
  and recaptured. Captures are `Inspector-*.png` and `Timeline-*.png` under the
  evidence folder. These are Editor-rendered views, not mockups.
- Editor workflow: on temporary copies, the Inspector's serialized timing field
  passed edit/Undo/Redo/Save/reload while preserving payload/clip references.
  OpenForSkill selected the correct single/step owner. A real Parry draft locked
  Inspector editing; a cancelled source switch kept the draft and binding; Save
  All committed the draft and cleared the lock. Actions used Editor APIs. Physical
  mouse interaction remains unverified because desktop automation exposes a
  different Unity project. Full gameplay was not exercised.
- Preservation: all **73 files** match the baseline taken at the start of this
  follow-up. `GameSetup.unity` had changed before this run; that change was retained.
  All **86 loaded skill/sub-asset objects** have identical JSON and clean dirty
  flags. All **20,941 reference fields**, GUIDs/local IDs and the **28 existing
  missing references** match the follow-up baseline. No new missing reference.
  Temporary assets and the preview scene were removed. A leftover test VFX root
  was removed by exact local ID; a serialized copy of the complete live GameSetup
  then matched its original file byte-for-byte before clearing test-induced dirtiness.
  Unity finished ready, stopped and with GameSetup clean; auto-tick was restored to 16 ms.

Evidence: repository-root `BuildArtifacts/SkillInspector/recheck-tests-final.xml`,
`recheck-timeline-tests.txt`, `recheck-source-tests.txt`, `editor-workflow.txt`,
`recheck-verification.json`, before/after loaded-object snapshots and captures.
The Console is not globally error-free: expected architecture-probe logs, temporary
copy duplicate-ID logs, MCP timeouts and a post-test Animancer locomotion callback
NullReferenceException were captured. The callback is outside Inspector drawing;
the passing EditMode run does not establish full gameplay correctness.

## Skill Inspector authoring (2026-10-21)

This change is Editor/test-only. Unity 6000.3.25f1 compiled the affected assemblies
successfully; the default Assembly-CSharp build script is not required because
no default-assembly source changed in this Inspector work.

- Unity EditMode assembly `SkillDefinition.Tests`: **94/94 passed**, including
  the existing definition/architecture tests and 22 Inspector cases. Coverage
  includes execution visibility/options, conditional Composite children, cycles,
  unknown payloads, cancel/confirm, external references, Single/Combo preservation,
  embedded graph Undo/Redo and GUID/local-ID restoration, save/reload, empty creation,
  and explicit Timeline source/entry selection with a cancelled draft confirmation.
- Existing Editor smoke fixtures, invoked in Unity through their NUnit assertions:
  `SkillHitboxAuthoringTests` **33/33**, `DefensiveParryTimelineTests` **18/18**,
  and `AnimationVfxSourceSelectionTests` **3/3** passed. These cover combined Save
  All, draft isolation, Hitbox/Parry Undo/Redo/reload and existing source selection.
  The Save All fixture now specifies a one-second explicit lifetime for its empty
  VFX prefab, satisfying the existing lifetime validation without changing runtime rules.
- Asset audit: **43 skills**, **73 existing serialized files**, **2,035 objects**,
  and **20,941 reference fields**. Before/after reference audit output is identical,
  including GUIDs/local IDs. All 73 file hashes are unchanged. The **28 pre-existing
  missing references** remain identical; no new missing reference was found.
- Editor interaction is automated: a real EditorWindow hosts the actual custom
  Inspector and executes Layout/Repaint for Projectile, Heal, Hitbox, Composite,
  Summon and Combo, including Show All. Replacement/save/reload uses temporary
  assets only. A subsequent extension also asserts collapsed sections and every
  embedded object's JSON/dirty state; its targeted rerun was blocked by Unity MCP
  main-thread timeouts, so those additional assertions are not included in the
  94/94 result above. Physical mouse interaction and visual layout review of the target
  Editor remain unverified: the available desktop surface showed another project.
  Full gameplay PlayMode and standalone builds are outside this authoring change.

Evidence is under repository-root `BuildArtifacts/SkillInspector/`: `tests-final.xml`,
the three smoke reports, `audit-before.txt`, `audit-after.txt`, and
`verification-summary.json`. The Console still contains existing TransformInspector,
AnimatorInspector and Animancer SoloAnimationEditor exceptions, plus intentional
architecture-probe test logs. Do not describe the whole Console as error-free.

## Skill definition rename (2026-10-21)

- Compilation: `CheckAssemblyBuild.ps1` passed, 0 errors / 110 warnings.
  Unity recompile completed without errors, including Editor and renamed test assembly.
- Automated: `SkillDefinitionTests` passed 40/40 in Unity EditMode.
- Assets: all 43 skill assets load as `SkillDefinition`; the main MonoScript GUID
  remains `2bf1e9671b0aa4244b9b18308a3dc403`. All nine renamed metadata files
  are byte-identical. All 73 skill/direct-reference serialized files, including
  scenes, retain their pre-rename hashes after compilation and tests.
- Live asset/prefab inspection: 20,932 serialized reference fields match the
  pre-rename snapshot exactly. The 28 existing missing references are unchanged
  (enemy prefab override/projectile references and defensive-parry test meshes/
  projectile); no new missing scripts or references were introduced in this scope.
- Runtime: no PlayMode/gameplay session was run for this type-only rename.
  Scene contents were checked by file hashes; scenes were not opened for traversal.
- Console: the first audit used LoadAllAssetsAtPath on scene paths and emitted
  ReadObjectThreaded errors. The helper was corrected to load SceneAsset metadata;
  its rerun emitted no new errors. Existing Inspector/Animancer exceptions remain;
  this is not a claim that the entire Console is error-free.

Evidence: `../BuildArtifacts/SkillDefinitionRename/` contains before/after
reference snapshots, metadata/asset hashes, build log and summary. The corrected
snapshot additionally includes SceneAsset metadata references; compare non-scene
entries when diffing it against the original baseline.

## Repeated scene-save prompt: character dashboard validation (2026-10-17)

Reproduced with a clean copy of Map_TestAI: force-reimporting
`Assets/Prefab/Test_Modlue/Test_Chain.prefab` marked its scene dirty. The captured
`sceneDirtied` stack points to `ZLZ_CharacterDashboard.OnValidate` calling
`EditorUtility.SetDirty` on the head-direction binder even when its head bone was
already correct. Validation now synchronizes and dirties only a changed binding.
Actual head-bone edits still require a save; scene-save dialogs are not suppressed.

The initial Map_TestAI snapshot differed from disk only in Unity's Mesh/Renderer/
Light serialization upgrades. That snapshot was saved, but opening and playing an
old-format copy alone did not reproduce the dirty state. The prefab reimport did;
do not attribute the recurring prompt to serialization upgrades alone.

- Compilation: CheckAssemblyBuild.ps1 passed, 0 errors / 110 warnings. Unity
  compiled runtime and Editor tests successfully.
- Automated: `SceneDirtyRegressionTests` passed 3/3 (unchanged binding, changed
  binding, real Test_Chain prefab reimport). The fixture uses disposable scenes;
  Test Runner restores the original setup. Earlier setup-only failures were fixed
  to accommodate the Runner's untitled scene. Existing scripted Chain tests also
  passed 20/20 before this fix, without a Save dialog.
- Editor/runtime: GameSetup and Map_TestAI remained clean after opening and
  entering/exiting Play Mode. After the fix, two consecutive forced imports of
  Test_Chain in the production Map_TestAI scene left it clean. Save JSON hashes
  remained unchanged. Physical save-dialog interaction was not automated.
- Console still contains existing Unity Inspector and Animancer SoloAnimationEditor
  exceptions; this is not a claim of an error-free Console.

Evidence: `../BuildArtifacts/SceneDirtyInvestigation/` contains the original and
in-memory scene snapshots, the pre-fix dirty-event stack, build log and test results.
No gameplay logic or Chain selection feature was reintroduced.

## Milano Basement menu assets (2026-10-12)

- **Compilation:** no default-assembly or Editor source changes; no assembly build
  required. External runtime audit compiled through MCP without diagnostics.
  No captured Unity Console errors after the runtime run.
- **Automated:** camera bake EditMode test **1/1 passed**; Basement PlayMode
  **10/10 passed**. Full EditMode suite was not repeated.
- **Runtime:** GameSetup -> Basement, Milano slot 0, Status -> Equip -> Status ->
  Gun -> Status -> Formation passed clip, loop, camera position/orientation,
  status lens/speed, animation progression, raycast actions and restoration checks.
- **Visual: NOT passed.** Reviewed all three 1920x1080 screenshots: blank eyes in
  Status and missing/deformed face geometry in Equip/Gun. New animation FBXs use
  a 164-bone face skin versus 151 in the production model, with 13 extra facial
  bones absent from the production hierarchy. Rig/content compatibility needs
  resolution; automated menu tests do not validate facial deformation. No model,
  skin binding or animation curve workaround was applied.
- Other slots, resolutions and physical input were not checked. Temporary party
  selection restored and Play Mode stopped. Evidence: `../BuildArtifacts/MilanoMenu/`;
  helper: `AgentScripts/MilanoMenuRuntimeAudit.cs`. Authoring docs updated.

## Feno Basement menu assets (2026-10-11)

- **Compilation:** no gameplay or Editor assembly sources changed; assembly build
  was not required. The external runtime audit compiled through Unity MCP with no
  diagnostics. Unity Console had no captured errors after the runtime check.
- **Automated:** Basement PlayMode **10/10 passed** after the asset setup.
  BasementAnimation EditMode **15/17 passed** during setup; existing failures are
  Roma legacy pickup timing (expected 0, actual 0.66) and the hard-coded Aires
  camera position (expected -0.399025, actual -0.503107). Neither was modified here.
- **Runtime:** GameSetup -> Basement, Feno in slot 0: Status -> Accessory -> Status
  -> Gun -> Status -> Formation passed. Verified actual menu clips, looping,
  authored camera positions/orientations, status lens/speed, animation advancement,
  UI raycast actions and pose restoration. Reviewed all three 1920x1080 screenshots.
  Accessory/Gun shots retain the supplied close framing, including cropped ear tips.
  Other slots/aspect ratios and physical mouse input were not checked in this pass.
- Evidence: `../BuildArtifacts/FenoMenu/`; audit helper:
  `AgentScripts/FenoMenuRuntimeAudit.cs`. Temporary party selection was restored;
  Editor returned to stopped GameSetup. Setup documentation updated in
  `PREFABS_AND_AUTHORING.md`.

## Character tracking during menu camera blends (2026-10-11)

- **Compilation:** CheckAssemblyBuild.ps1 passed, **0 errors / 110 warnings**;
  Unity recompile completed including Editor fixtures. Build log:
  `../BuildArtifacts/CharacterMenu/tracking-build.log`.
- **Automated:** scoped CharacterMenu EditMode **2/2 passed**, covering intermediate
  target-aware orientations, endpoint roll, moving target reference and ignored scale.
  Basement PlayMode **10/10 passed**. Parent/child tests additionally verify both
  cameras reference the selected presentation and remove extensions after return.
- **Runtime:** production Aires Status -> Gun -> Status -> Accessory -> Status ->
  formation completed with 26-33 target-aware blend samples on each transition.
  Endpoint orientation matches the authored camera within 0.05 degrees; no extensions
  remain after return. Inspected Status/Gun midpoint screenshots with the character
  in frame. The helper invokes existing screen actions without changing inventory or
  character assignments. Physical input and separate framing reviews for the other
  seven characters were not performed. Evidence: `tracking-runtime.txt`,
  `tracking-*.png` beside the build log; helper: `AgentScripts/CharacterMenuTrackingAudit.cs`.

## Unity Test Runner scene-save preflight (2026-10-11)

Before starting either EditMode or PlayMode tests through MCP, inspect all loaded
scenes' `isDirty` state through Unity MCP. The installed Test Framework calls
`EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()` in
`SaveModifiedSceneTask` before storing the scene setup and creating its test scene.
An unsaved scene can therefore open a modal Save dialog and leave the test request
waiting for user input. Cancel aborts the test run; it does not discard scene edits.

If any scene is dirty, resolve its pending edits before launching tests. Save only
changes covered by the current task's authorization; for unrelated or unidentified
edits, ask the user how to preserve them. Do not clear the dirty flag, discard edits,
or suppress the dialog to force tests to proceed. Check again before another suite
if intervening authoring work changed the Editor state.

The user reported GameSetup's repeated Save prompt during tests/Codex work. At the
inspection on 2026-10-11, `Assets/Scenes/GameSetup.unity` was clean in the Editor,
unchanged on disk against Git, and all open Editor windows reported no unsaved
changes. The Test Runner prompt mechanism is confirmed from the installed package;
the specific edit that dirtied the scene before earlier prompts was not captured.
This investigation changed documentation only; no scene save or gameplay changes
were made, and compilation/tests were not rerun.

## Character Status opening hitch (2026-10-10)

Measured the production Aires Status opening in the Editor. Three original runs
spent 120-138 ms in BindSlot and 128-129 ms enabling the host, before camera/UI
transition. Isolating work showed the hidden legacy weapon grid binding taking
247 ms in one sample. Dedicated menus now bind on their own Open path rather than
rebuilding that grid during Status entry. After that change, three runs measured
10-13 ms binding and 11-15 ms enabling. Transition readiness remained 0.84-0.87 s,
including the unchanged authored 0.8-second camera blend.

Further isolation measured 75-77 ms in presentation opening and 91 ms constructing
fade materials for 35 other-party renderers in a separate sample. Character dither
fades now use indexed MaterialPropertyBlocks, preserving original indexed/global
overrides and shared materials; only URP Lit copies remain for transparent keywords.
Regression coverage adds mixed indexed/global block restoration and unchanged
shared materials, and updates PlayMode fade checks to read renderer overrides.

Required CheckAssemblyBuild.ps1 passed with **0 errors / 110 warnings** after both
fixes; Unity recompile also completed. New scoped EditMode regression **1/1 passed**;
Basement PlayMode **9/9 passed**, including gradual fade/return, item assignment and
camera restoration. The Editor connection briefly dropped and later timed out;
the completed EditMode result was recovered and PlayMode then ran successfully.

Final three production runs: BindSlot **10-12 ms**, enable **11-13 ms**, presentation
open **12.5 ms on the first sample / 2 ms on repeats**. Isolating fade setup for the
same 35 other-party renderers measured **0.45 ms**, versus the earlier 91 ms sample.
Camera/UI interaction became ready at **0.81-0.83 seconds**, including the unchanged
0.8-second blend. This fixes synchronous opening work rather than shortening the
authored transition. The timing helper exercises real binding/enable/open paths;
physical pointer input and a standalone build were not benchmarked.
Final production screenshot `open-performance-final.png` shows Status correctly;
all 35 other-party renderers are hidden and interaction is ready. The Editor is
left in Play Mode on Aires Status (slot 1), matching the initial user test state.
No new gameplay exceptions were captured; Pipeline request timeout logs remain.
Timing samples are Editor measurements, not standalone-build benchmarks. Evidence:
`../BuildArtifacts/CharacterMenu/timing.txt` and `open-performance-build.log`;
reproduction helper: `AgentScripts/CharacterMenuTimingAudit.cs`.

## Character Status profile menu migration (2026-10-10)

Moved production status authoring to each profile's `Menus > CharacterMenu` entry,
preserving the complete previous animation transition and adding independent camera
presets for the seven characters previously using Aires's default. The old serialized
`inMenuIdle` remains hidden for legacy hosts; integrated status uses the same menu
entry resolution as Accessory/GunMenu.

- **Compilation:** required `CheckAssemblyBuild.ps1` passed, **0 errors / 110 warnings**;
  Unity recompile completed without errors. Log:
  `../BuildArtifacts/CharacterMenu/profile-migration-build.log`.
- **Automated:** scoped CharacterMenu EditMode authoring **1/1 passed**, validating
  one status entry per production profile, assigned clips and eight independently
  editable cameras. Basement PlayMode **9/9 passed**, including parent/child return,
  restoration and per-character camera handling. The two historical GunMenu EditMode
  failures documented below were not in this scoped EditMode run and remain unresolved.
- **Runtime:** all eight characters used their menu-entry clip, speed, position,
  rotation and lens and returned to formation. Aires also opened/returned from both
  item menus and Skill Tree. A temporary cloned Aires profile used a different clip,
  speed, camera position, rotation and FOV to verify that Menus settings take effect
  instead of legacy `inMenuIdle`; child Back restored the changed clip/position.
  All temporary overrides were restored. The initial audit ran before Basement was
  loaded; the helper now waits for the scene's controllers and the rerun passed.
- **Preservation:** all save files match the fresh pre-runtime backup by hash;
  Play Mode stopped and no new runtime Console errors. Physical input, standalone
  builds and new per-character camera compositions were not exercised. Authoring
  and inventory-system documentation updated alongside this change.

## Basement direct animation transitions (2026-10-11)

- **Compilation:** `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**
  (42.19 seconds), using the existing external BasementDragSway assembly artifact
  root. Unity recompile completed without errors for runtime, Editor and tests.
- **EditMode:** Basement filter **29/32 passed**. New regression tests
  `InitialPickupAndSameModelRefreshPreservePlayback` and
  `MenuSwitchNeverRestartsIdleAndRestoresOnce` both passed. They verify all eight
  roster models start at full Pickup weight without creating an Idle state, and
  same-definition refresh preserves state, time, weights and menu ownership.
  Direct parent/child menu switches leave Idle time/target weight untouched and
  restore the original update mode only when leaving the menu session.
- **Remaining authoring mismatches:** the two documented GunMenu camera assertions
  still fail. `AllEightPrefabBindingsAndLegacyTiming` also finds Roma's legacy
  controller transition at 0 seconds while the Basement profile remains 0.66 seconds.
  Neither the legacy controller nor animation-profile timings were changed here.
- **PlayMode:** Basement filter **10/10 passed**, including parent/child menu return,
  animation playback, model replacement, unscaled sway and equipment regressions.
  The initial EditMode run stalled while the Editor main thread was blocked; it
  completed after the user intervened. Computer Use could not inspect Unity because
  that app was not approved. Subsequent MCP tests completed normally.
- **Runtime limits:** this change was exercised through Unity Test Runner's real
  PlayMode scenes, not a separate manual mouse/visual pass in production Basement.
- **Evidence:** `../BuildArtifacts/BasementDragSway/direct-transitions-build.log`,
  `direct-transitions-editmode.json` and `direct-transitions-playmode.json`.
  Authoring/API behavior updated in `PREFABS_AND_AUTHORING.md` under Basement
  character animation and Drag sway and model sizes.

## Basement drag sway (2026-10-10)

- **Compilation:** `CheckAssemblyBuild.ps1` completed with exit code 0,
  **0 errors / 111 warnings**, using the external
  `BuildArtifacts/BasementDragSway/Assembly` artifact root (932 default-assembly
  sources; dependency build elapsed 12m25.77s). Completion confirmed 2026-10-11.
  Unity recompile also completed without errors, including the new Editor fixture
  and test wrappers.
- **Automated:** `Basement` EditMode **28/30 passed**. All five new
  `BasementDragSwayTests` passed: direction/reversal/clamping/settling, size and
  30/60/120 FPS parity at 720/1080/2160 viewport heights, animated head anchoring
  with nonuniform parent scale, focus/reset, missing-rig fallback, and all eight
  production models at 0.5x/1x/2x with lifecycle/oversized-weapon checks.
  The two failures are the previously documented GunMenu camera expectations:
  `ProductionMenuPresetsMatchSources` (-0.399025 vs -0.503107369) and
  `AuthoringUsesEquipmentButtonAndReferenceLens` (0.1356294 positional difference).
  Camera data and these expectations were not changed by this feature.
- **PlayMode:** `Basement` filter **10/10 passed**, including the new actual
  LateUpdate test across all eight models at `Time.timeScale = 0`, plus existing
  animation, accessory, character-menu and GunMenu regression tests.
- **Runtime/visual:** entered through GameSetup -> Basement. The audit drove
  controlled pointer samples through the production selectable/presentation and
  exercised the real manager cancellation for all eight models at three scales
  (**24 traces**). Formation selection was seeded by the audit rather than a native
  mouse click. Roster pointer-down/begin-drag/drag/end-drag event handlers spawned
  a preview, produced sway, placed it in the nearest slot and restored selection.
  Inspected captured images for model/weapon/outline movement and stationary labels.
  No new Console errors were reported. Native physical-mouse feel remains a manual
  tuning check; automated inputs exercise the production handlers.
- **Cleanup:** stopped Play Mode and restored all 23 save files byte-for-byte from
  the pre-runtime backup. Editor remains in GameSetup: automatic approval rejected
  restoring the previously open unrelated DefensiveParry scene.
- **Evidence:** `../BuildArtifacts/BasementDragSway/` contains EditMode/PlayMode JSON,
  `Runtime/slots.txt`, `Runtime/roster.txt` and screenshots. Repeatable runtime audit:
  `AgentScripts/BasementDragSwayRuntimeAudit.cs`. Setup/tuning instructions are in
  `PREFABS_AND_AUTHORING.md`, **Drag sway and model sizes**.

## Character Menu Mind integration (2026-10-10)

### Formation animation return fade (2026-10-11)

Asset-only correction: Roma/Roger Idle fade was 0 seconds; Milano was 0.0161168575.
All three now use 0.25 seconds. No runtime C# change or assembly build was needed.
Direct invocation of MenuPoseAndSelectionRestore, MenuLoopAndMissingEntryPreservePlayback,
and MenuSwitchNeverRestartsIdleAndRestoresOnce passed (3 fixture checks, not a Test
Runner suite). Live Roma/Aires/Feno/Milano menu exits showed Idle weight increasing
from 0 through 0.35-0.40 to 1, with the outgoing menu still weighted mid-transition.
Roger's serialized fade was verified; its model was not present in this runtime check.
The separate camera tracking audit stopped on `Status: blend missing target` in
the current live session; no camera code or scene configuration was changed here.

### Camera blend-start regression (2026-10-11)

- Compilation: Unity recompile passed; CheckAssemblyBuild passed with 0 errors,
  110 warnings. Scoped CharacterMenu EditMode tests passed 3/3, including five
  successive Cinemachine updates preserving authored roll.
- Runtime: the outgoing Status camera previously lost its 13.193-degree roll on
  the first Gun blend frame (13.196-degree orientation jump). After caching the
  authored pose, that sample changes smoothly by 0.572 degrees at blend weight
  0.039. Status entry, Gun, return, Equip, return and formation all completed
  target-aware blends (31-35 samples each), retaining endpoints and cleaning up
  temporary extensions. CSV evidence: ../BuildArtifacts/CharacterMenu/blend-start-*.csv.
- Status-entry fieldOfView conversion changes the numeric value but leaves the
  output projection matrix unchanged before blending; it is not a framing jump.
- The full PlayMode test suite was not rerun for this fix. User requested keeping
  GameSetup's unsaved edits. A previously queued EditMode run completed, after
  which GameSetup reported clean; the cause of that dirty-state change was not
  established. No explicit scene save/discard was issued by the agent.

- **Compilation:** `CheckAssemblyBuild.ps1` passed with **0 errors / 110 warnings**.
  Unity recompile completed, including the new Editor fixtures/test assemblies.
  Final runtime Console check reported no new errors.
- **Automated:** Basement EditMode **22/24 passed**; PlayMode **9/9 passed**.
  The new fixture covers status authoring, parent/child return, Skill modal gating,
  selection/background/camera restoration and slot loss with a child open.
  After correcting the nested prefab's Artboard anchors, the scoped authoring
  test passed **1/1**, including centered anchors, fixed size and serialized binding.
  `ActiveSkillFeatureSmokeTests.RunFromCommandLine()` also passed.
- **Unresolved existing GunMenu expectations:**
  `BasementAnimationTests.ProductionMenuPresetsMatchSources` passes the source-bake
  comparisons but fails its old hardcoded X expectation (-0.399025 versus the
  current -0.503107369). `BasementGunMenuTests.AuthoringUsesEquipmentButtonAndReferenceLens`
  finds a 0.1356294 positional difference between the scene's legacy gun camera
  offset and the imported reference. This change does not alter that GunMenu
  source, preset or legacy offset; those two expectations remain unresolved.
- **Runtime:** GameSetup -> Basement, Aires in all four slots: name/status pose,
  advancing animation, actual button raycasts, EQUIP/GUN/SKILL open and return,
  Gold refresh and BACK to formation passed. The other seven characters passed
  name/pose/animation/raycast/BACK checks with their retained status clips.
  Aires repeated all menu flows at 1920x1080, 2560x1080 and 1440x1080; final images
  confirm proportional sprites/text and fitted letterboxing. Restored FullHD.
  UPLEVEL exercised the existing spend/refresh path on a capped character and
  restored the balance; advancing a non-capped character's level was not exercised.
  Physical Escape-key input was not injected; Back and modal Closed paths were
  exercised. Individual camera composition for the other seven characters remains
  the shared default rather than separately authored shots.
- **Data preservation:** runtime audit restores selected slots and the temporary
  Gold change. All backed-up SaveData file hashes match after the audit.
  Evidence lives outside Assets in `../BuildArtifacts/CharacterMenu/`:
  `compilation.log`, `editmode-results.json`, `playmode-results.json`, `runtime.txt`
  and full-screen PNG captures. Authoring/runtime audit scripts are in `AgentScripts`.

## Aires overlapping weapon preview (2026-10-10)

Disabled the inherited `SubmachineGun_02_Right_EditorPreview` in `AiresSelect.prefab`
through Unity MCP and in the currently running Aires presentation. The source
character prefab is unchanged. Verified the saved override is inactive and inspected
the live right-hand children to confirm only the equipped mounted weapon is active.
Asset-only change: no C# compilation required; no automated test suite was run.

## Fill missing character menu poses from Aires (2026-10-10)

Unity MCP populated empty Inmenu Idle, Accessory and GunMenu transitions in Roma,
Feno, Milano, Abbygail, Dorothy, Noemi and Roger's individual profiles from Aires.
The migration reported exactly those three additions per profile, with no changes
to existing formation Idle/Pickup or camera overrides. New menu entries use default
menu cameras. Profile references remain per-character; the shared trial is not enabled.
This is an asset-only change: no runtime/Editor source compilation was required.
Automated tests and runtime checks were not rerun per the user's preceding request.
Borrowed Generic clips retain the previously documented cross-rig visual limitations.

## Restore individual character profiles (2026-10-10)

Restored all eight production CharacterStats to their original per-character
BasementAnimation assets through Unity MCP and verified the saved references.
Aires keeps the authored Inmenu/Accessory/GunMenu transitions in its own profile;
the shared test asset remains unassigned. Updated the fixture's production-binding
expectations accordingly. No default Assembly-CSharp source changed. Automated
tests and runtime checks were not rerun, as requested; earlier shared-trial results
below describe the previous configuration.

## Formation idle / character status correction (2026-10-10)

The shared trial had incorrectly replaced Basement formation idle with Inmenu idle.
`Shared_Aires_MenuTest` now restores `Aires_Formation_Idle` and retains Pickup,
with `Aires_Inmenu_Idle` in the new optional `inMenuIdle` transition.
`UILoadLaval` owns a separate character-information session; submenu Back restores
that pose, and information-panel disable restores formation/pickup. Preview rebuilds
and slot rebinding are reconciled without restarting an unchanged status pose.

- **Compilation:** required `CheckAssemblyBuild.ps1` passed, **0 errors / 111 warnings**;
  Unity recompile reported completed with no script errors (including Editor/Tests).
  The shared asset migration ran successfully through Unity MCP and was saved.
- **Automated:** `Basement` EditMode **23/23**, PlayMode **8/8** passed.
  Includes `FormationStatusAndSubmenuRemainSeparate` and corrected shared-profile
  assertions. The initial EditMode tool call timed out while the Editor was not
  responding; on continuation its completed result was recovered and verified,
  then PlayMode was run successfully. No source edits were needed during continuation.
- **Runtime:** GameSetup -> Basement passed for all eight models across slots 0-3:
  formation idle -> pickup -> idle -> status idle -> both submenus -> Back to status
  -> information-panel close -> formation idle. Both menu clips advanced, cameras
  restored their viewport/custom blends, and no FBX camera appeared. Aires formation
  and status idle playback times were also checked for advancement. Temporary slot
  bindings were restored and Play Mode was stopped. No new Console errors since
  cursor 823 (the older MCP timeout errors remain in the Console).
- **Visual:** captured submenu shots for all eight and formation/status screenshots
  for Aires at 1920x1080. An additional capture attempt timed out entering a menu and
  produced stale Game View images; focusing Game View and repeating completed the
  full audit and replaced those captures. This run confirms state/clip restoration,
  not final art compatibility: the previously recorded cross-rig face/weapon issues
  remain. No layout/camera data changed and other aspect ratios were not rerun.

Evidence: `P:/Game_RB_Project/BuildArtifacts/BasementStatusIdleFix/` contains
`editmode-results.json`, `playmode-results.json` and `Runtime/audit.txt` plus screenshots.

## Shared Aires menu animation trial (2026-10-10)

All eight production character definitions now bind `Shared_Aires_MenuTest.asset`.
The supplied Inmenu/AccessoryMenu/GunMenu Idle clips loop; original individual
profiles and per-model Animator paths are preserved.

- **Compilation:** Unity recompile completed without script errors for the changed
  Editor fixture and Tests assembly. No default Assembly-CSharp source changed in
  this trial, so `CheckAssemblyBuild.ps1` was not rerun.
- **Automated:** `Basement` filter passed EditMode **22/22**, PlayMode **8/8**.
  The added shared-profile test verifies all eight references, menu clip names,
  loop flags, speed/start and camera references. Legacy timing checks now inspect
  the preserved original profiles independently of the active trial configuration.
- **Runtime:** GameSetup -> Basement; both production UI entry points exercised
  for Aires, Roma, Feno, Milano, Abbygail, Dorothy, Noemi and Roger across slots 0-3.
  Each selected the expected looping menu clip and its playback time advanced;
  both menus became interactive and restored camera viewport/custom blends on close.
  Temporary audit slot assignments were restored. No runtime FBX camera and no new
  Console errors since cursor 592. Editor returned to Edit Mode after the audit.
- **Visual:** captured both menus for all eight at 1920x1080. Reviewed all Accessory
  shots and Aires/Dorothy GunMenu shots. Shared body poses are visible, but Milano's
  face is malformed and weapon grips vary across rigs. The Generic clip has many
  unmatched clothing/face paths, so shared playback passing does not certify final
  character art. Other aspect ratios were not rerun for this asset-only presentation
  change; the previous layout validation below remains historical evidence.

Evidence: `P:/Game_RB_Project/BuildArtifacts/SharedAiresMenuTest/Runtime/`
contains screenshots and `audit.txt`. The current shared clips supersede the
"no menu clips supplied" state recorded in the earlier validation below.

## Basement menu presentation profiles (2026-10-10)

Accessory and GunMenu now share transition/visibility ownership and resolve per-menu
camera/animation data from the selected character's existing Basement profile.
Aires GunMenu is baked from `Aires_camera_Gunmenumene.fbx` / `Camera Gun Menu`.

- **Compilation:** `CheckAssemblyBuild.ps1 -ArtifactRoot
  P:/Game_RB_Project/BuildArtifacts/BasementMenuProfiles` passed with **0 errors,
  110 warnings** (including retained, unused legacy screen timing fields). Unity
  compiled default, Editor and test sources without script errors. The Editor's
  Hot Reload integration initially prevented normal refresh/reload; a full compile
  and reopening the saved project loaded the new assemblies before validation.
- **Automated:** the `Basement` filter passed **EditMode 21/21**, **PlayMode 8/8**.
  This includes existing equipment/ownership/persistence, selection and model-swap
  tests plus menu clip start/speed/loop/hold, fallback preserving pickup playback,
  selection restoration, nested-transform FBX bake and ambiguous Camera rejection,
  production preset parity, per-character camera override and actual blend-driven UI.
  Interrupted open, inactive screen, missing target, disabled camera manager,
  zero time scale, mutual exclusion and lens/viewport/blend restoration passed.
  A new EditMode loop test initially sampled before applying its start time; applying
  the graph at delta zero before advancing corrected the test, without runtime changes.
- **Runtime:** entered through GameSetup -> Basement. Opened and closed both menus
  for Aires, Roma, Feno, Milano, Abbygail, Dorothy, Noemi and Roger across party
  indices 0-3 (two character definitions per position). Used the production UI
  entry points with temporary in-memory slot bindings, then restored them; this
  audit did not equip items or replace saved party data. All reached interactive
  state with a valid Animator and returned the original viewport/custom blend asset.
  No reference FBX Camera was instantiated; no new Console errors during this audit.
- **Visual/layout:** captured both screens at 1920x1080, 1280x720, 1920x1200 and
  2560x1080. The initial ultrawide check exposed mismatched fixed pixel controls
  versus the artboard under MatchWidthOrHeight. CanvasScaler Expand fixes their
  alignment, and foreground letterbox bars cover overflow/hits outside 16:9.
  Full HD was restored after capture. Screenshots confirm light solid item frames
  remain distinct from saturated dashed category outlines.
- **Content still to author:** only the supplied Aires GunMenu shot and existing
  Accessory shot are baked. No new character menu clips were supplied, so production
  menu animation entries intentionally fall back to the current pose. Other
  character/menu pairs use the default shot; some rigs/poses, notably Dorothy and
  Noemi, are not framed appropriately by the Aires GunMenu fallback. Their final
  visual acceptance requires matching Blender camera presets and authored clips.
  Runtime/control checks passing does not certify those fallback shots as final art.

Evidence: `P:/Game_RB_Project/BuildArtifacts/BasementMenuProfiles-build.log`,
`P:/Game_RB_Project/BuildArtifacts/BasementMenuProfiles/test-results.json`, and
`P:/Game_RB_Project/BuildArtifacts/BasementMenuProfiles/Runtime/` (screenshots and audit.txt). Authoring and runtime inspection
scripts are retained under `AgentScripts/BasementMenuSetup.cs` and
`AgentScripts/BasementMenuRuntimeAudit.cs` and run via Unity MCP `run_script`.


## Basement presentation ownership and shared weapons (2026-10-09)

Slot selection and drag commands now enter through BasementCharacterPresentation.
The common prefab owns model, animation and weapon lifetime; slot/drag adapters
resolve equipment data and send it to BasementWeaponPresentation.

- **Compilation:** CheckAssemblyBuild.ps1 passed with **0 errors, 106 warnings**.
  Unity compiled runtime, Editor and test assemblies; the final native probe
  reported scriptCompilationFailed=false.
- **Automated tests:** Basement animation + Accessory **EditMode 12/12**
  (9 animation, 3 Accessory), **PlayMode 4/4** (3 animation, 1 Accessory).
  CharacterAnimBrainSmokeTests passed **128/128**. No failures or skips.
  Added coverage checks facade routing, independent slot/drag state, preservation
  of unrelated children, shared weapon offsets/hand changes/reuse, missing Animator
  selection, model swaps and immediate deactivation before deferred destruction.
- **Serialized references:** SlotPoint was the only serialized PartySlotVisualPreview
  owner; drag adapters are created at runtime. All four Basement slot instances had
  identity fallback mount offsets and no overrides. No external script reference
  pointed into the removed legacy Roma Select subtree. The source slot now contains
  no legacy model; cleanup compatibility APIs no longer scan/delete arbitrary
  children. Existing prefab-facing compatibility fields remain where needed.
- **Runtime:** GameSetup entered Basement with four valid owners, Animators and
  unchanged slot camera anchors. Same-character refresh reused the model. Production
  pointer handlers dragged all eight characters from the list into slots, preserving
  shared owners and deliberately named decoration children. Slot/drag weapon
  availability matched for all eight; cancel and reopen created a fresh preview.
  Idle/pickup captures were visually checked for model placement, weapons and outline.
  MapRun contained three Battle brains and zero Basement owners; returning to
  Basement restored four valid owners in Idle.
- **Limits:** Runtime drag checks dispatch production pointer handlers through MCP;
  a physical mouse pass and a full combat match are not claimed. Console still has
  unrelated PrefabPalette/PathDr and empty asset-path errors, plus expected animation
  observer/root-policy exceptions from the smoke fixture.

Evidence: ../BuildArtifacts/BasementPresentationArchitecture/ contains compilation.log,
test-results.json, slots-runtime.json, drag-runtime.json, battle-runtime.json,
return-runtime.json and idle/pickup.png. Play Mode ended in unchanged GameSetup;
the 23 backed-up save files were restored and hash-verified. Authoring and equipment
ownership guidance was updated in PREFABS_AND_AUTHORING.md and
SYSTEMS/INVENTORY_AND_ITEMS.md.

## Basement transition-driven playback (2026-10-09)

The controller now delegates Speed, Start Time and ordinary fades to
`Play(ClipTransition)`. All eight profiles explicitly set Idle/Pickup Start Time
to `0x`; initial/reset Idle still overrides fade to zero. Non-looping Pickup holds
its final pose through Animancer's normal sampling, without an end callback or
time/speed clamp. This supersedes the callback-specific assertions in the earlier
migration report below.

- **Compilation:** `CheckAssemblyBuild.ps1` passed, 0 errors and 106 warnings.
  Unity compiled runtime, Editor fixture and test assemblies successfully.
- **Automated:** `BasementAnimation.Tests` passed 8/8 and
  `BasementAccessory.Tests` 3/3. The additional case verifies custom transition
  Start Time and Speed are respected, including reset; all production profiles
  retain explicit zero start times and legacy clips/fade durations.
  `BasementAnimation.PlayMode.Tests` passed 2/2 and
  `BasementAccessory.PlayMode.Tests` 1/1.
- **Runtime coverage:** PlayMode animates all eight production models and checks
  reactivation. The non-looping test now samples actual bone position after clip
  end, waits longer to confirm the pose remains held, checks a repeated pickup
  does not restart, then releases to Idle and picks up again from the start.
- **Limits:** the full GameSetup/drag/Battle scene-transition pass from the shared
  prefab revision was not repeated for this refinement. Console still contains
  the unrelated PrefabPalette Editor path/asset exceptions.

Evidence: `../BuildArtifacts/BasementTransitionPlayback/compilation.log` and
`test-results.json`. Authoring guidance and official Animancer references are in
`PREFABS_AND_AUTHORING.md`, under Basement character animation.

## Shared Basement presentation prefab (2026-10-09)

- **Compilation:** `CheckAssemblyBuild.ps1` passed with 0 errors and 106 warnings.
  Unity compiled the runtime, Editor and test assemblies; Console had no compile
  errors. Existing PrefabPalette path exceptions can still appear after reload.
- **EditMode:** `BasementAnimation.Tests` 7/7 and `BasementAccessory.Tests` 3/3.
  Tests verify all eight model/data bindings and original clip/fade settings,
  model replacement with the same shared owner, graph destruction on clear,
  independent slot/drag states, missing Animator paths/clips, selection and outline
  availability, shared prefab references, cleanup protection and unchanged camera
  anchors. Weapon lookup must not select another Animator when the binding is absent.
  `CharacterAnimBrainSmokeTests` passed 128/128 regression cases.
- **PlayMode:** `BasementAnimation.PlayMode.Tests` 2/2 and
  `BasementAccessory.PlayMode.Tests` 1/1. Production skeletons are now instantiated
  through the common prefab and checked for Idle/Pickup and reactivation reset.
- **Runtime:** GameSetup entered Basement with one common presentation per slot.
  Exercised roster pointer/drag/drop handlers for all eight characters across four
  slots, verified the owner survived each replacement, and checked cancel/reopen.
  Pick/release preserved slot positions and Accessory camera anchors. A camera
  capture confirmed the initial lineup and weapons. Boss Rush 01 loaded MapRun
  with three Battle brains and zero Basement presentation owners. Returning to
  Basement restored four owners with valid Animators in Idle.
- **Limits:** runtime drag checks drive the production event handlers through MCP;
  they are not a manual mouse usability pass or a full boss fight. The existing
  Battle smoke suite deliberately logs observer/root-policy probe exceptions.

Evidence: `../BuildArtifacts/BasementSharedPresentation/` contains compilation,
test results, drag/scene-transition reports, a screenshot and save-restore hashes.
All 23 saved files matched their pre-runtime hashes after restoration.

For future authoring validation, run both Basement animation test assemblies and
the Accessory regressions. Check the slot and roster button reference
`BasementCharacterPresentation.prefab`; check each CharacterStats model, Basement
profile and exact Animator path. Models must have no Basement controller/Animancer,
one enabled skeleton Animator, no runtime controller, and root motion disabled.
In PlayMode also swap characters, reopen/cancel drag, mount weapons, open Accessory,
then enter Battle and return. Compilation does not validate these serialized links.

## Basement Animancer migration (2026-10-09)

- **Compilation:** `Assets/Scripts/CheckAssemblyBuild.ps1` passed with 0 errors
  and 106 warnings. Unity compiled the runtime, Editor fixture and dedicated test
  assemblies; `EditorUtility.scriptCompilationFailed` is false.
- **EditMode:** `BasementAnimation.Tests` passed 5/5 and
  `BasementAccessory.Tests` passed 3/3 in the final combined run. Coverage includes
  state changes, duplicate commands, explicit reset, missing clips/references,
  preview replacement and all eight prefab bindings/legacy blend durations.
  The `CharacterAnimBrainSmokeTests` filter passed 128/128 existing regression cases.
- **PlayMode:** `BasementAnimation.PlayMode.Tests` passed 2/2: all eight production
  skeletons animate and reset on reactivation, and a non-looping test clip reaches
  its real Animancer end callback, holds, then releases to Idle. The isolated scene
  has no camera, so instance culling is temporarily disabled for the bone assertions.
  Asset tests verify preserved authored culling. Existing
  `BasementAccessoryPlayModeTests.OpenPickCancelEquipAndRestore` passed 1/1.
- **Runtime/visual:** entered through GameSetup into Basement; checked all four
  live PartySlots' Idle/Pickup, stable slot positions and weapon anchors. Exercised
  the production roster's pointer/drag/drop handlers for all eight characters across
  the four slots and its disable/cancel cleanup. Inspected Idle/Pickup captures and
  a second lineup covering Feno, Abbygail, Dorothy and Roger. Loaded Boss Rush 01
  through `SceneLoaderSystem`: MapRun had three active Battle brains and zero
  Basement controllers. Returned through `LoadBasement`; all four preview bindings
  were restored in Idle. Savedata was backed up and restored with matching hashes.
- **Limits:** this is a scene-transition and animation smoke pass, not a full boss
  fight or frame-by-frame review of every blend. Console contains unrelated
  PrefabPalette Editor path/asset exceptions; no animation compilation errors.

Evidence is under `../BuildArtifacts/BasementAnimation/`: `test-results.json`,
`drag-runtime.json`, `battle-runtime.json`, `return-runtime.json`, and the three
PNG captures. The test report retains the initial failed culling run as well as
the passing final run; the old nested Battle Animator culling settings were
replaced with the original Basement settings. Noemi keeps its authored culling.
The original Controller assets and Battle animation sources were not modified.

## Roma Momentum Combat Surge (2026-10-06)

- **Compilation:** required `CheckAssemblyBuild.ps1` passed with 0 errors and
  110 warnings. The first sandbox attempt could not read the installed Windows
  SDK directory; the approved retry passed. Unity compiled runtime and Editor
  fixtures successfully. Existing AutodeskInteractive shadergraph import errors
  remain unrelated to these changes.
- **Automated tests:** EditMode `Passive` filter passed 133/133 (including typed
  fixtures and their test-assembly wrappers). PlayMode `Passive` passed 4/4;
  `Reload` passed 6/6. The final production Roma rerun with additional movement
  consumer assertions passed 1/1. Evidence: `../BuildArtifacts/RomaCombatSurgeTests.json`
  and `../BuildArtifacts/RomaCombatSurgeMovementTest.json`.
- **Runtime checks:** the production Player/Roma loads the updated asset, retains
  partial/full charge without attacking, rejects activation on failed shooting,
  activates on a successful projectile, and reloads both magazine/per-bullet modes
  in about 2 seconds versus authored 2.6 seconds. Animation duration resolves to
  the same 2 seconds. The actual movement consumer uses aim multiplier 0.8 during
  Surge and 0.6 after expiry. Tests verify no accumulation while active, expiry,
  refresh retention, unequip cleanup and independent root/nested contexts.
- **Visual checks:** inspected the ready and active HUD captures at 1920x1080;
  labels fit and the ring changes to a countdown. Evidence:
  `../BuildArtifacts/PassiveHud/RomaCombatSurge-ready.png` and
  `../BuildArtifacts/PassiveHud/RomaCombatSurge-active.png`.
  Combat balance, animation pose quality and other screen resolutions still need
  playtesting; these tests do not establish that five seconds is the final balance.

Updated passive, weapon and prefab-authoring documentation. Existing unrelated
working-tree edits were preserved; no context lookup or character prefab changes.

## Unified character action policy (2026-10-06)

### Compilation

`CheckAssemblyBuild.ps1` passed on the final runtime sources: **0 errors, 110 warnings**.
Evidence: `../BuildArtifacts/ActionPolicyBuild.log`. Unity compiled the Editor/test
assemblies; `EditorUtility.scriptCompilationFailed` is false. Console still reports
the existing URP AutodeskInteractive shadergraph import errors. No generated projects,
assembly definitions or validation tooling were changed.

### Automated tests

- Final EditMode run: **362/363 passed** across `StateHub.Tests`,
  `SkillDefinition.Tests`, `PartyCommands.Tests` and `ParryReadyCue.Tests`.
  The sole failure is the previously recorded
  `PartyFollowUpRunnerTests.FollowUp.PartyHudTests.SeparatePrefabKeepsFourColumnsAndThreeHpOnlyAllies`
  prefab expectation. Evidence: `../BuildArtifacts/ActionPolicyFinalEditTests.json`.
- Final normal-time PlayMode run: **78/78 passed** across `StateHub.PlayMode.Tests`
  and `AICombatP0.PlayMode.Tests`, with the time toolbar disabled and timeScale 1.
  Evidence: `../BuildArtifacts/ActionPolicyFinalPlayTests.json`.
- Slow/pause subset with the toolbar enabled at timeScale 0.1: **3/5 passed**.
  `PlayerSlideTests.Pause` and both StateHub runtime cases passed; production
  `ReloadRoma` and `ReloadEntryRoma` failed with the known null AvatarMask cleanup
  exception described below. Evidence: `../BuildArtifacts/ActionPolicyFinalSlowPauseTests.json`.
  The earlier five-case run used a disabled toolbar, which resets timeScale to 1
  on Play entry; it is not slow-time evidence. Existing unrelated slow-time issues
  were not changed. The original toolbar enabled/override settings, timeScale 0.1
  and Editor play-mode options are restored after validation.
- Policy matrices cover all appended actions, life/UI/pause/stun, individual and
  combined control flags, rejection precedence, protected playback and both reload
  modes. Denied results carry no cancellation flags. Runtime and cast fixtures cover
  rejected starts, acceptance ordering/reentry, reservation settlement, menu continuation,
  stun cancellation, persistent tokens and root/nested peers. Party command fixtures
  now create the required StateHub; shared payload probes reset before each test.

### Runtime checks and limitations

The PlayMode suite exercises production Player/Roma, reload and slide in both start
orders, FullBody reload versus accepted/rejected Dash, Dash-to-Slide momentum and
invulnerability handoff, ceilings, held-fire resumption, UI/pause, lifecycle cleanup
and AI combat fixtures. These are automated runtime assertions; no manual visual
playthrough or full animation-pose review was performed.

An additional `AllyEnemyPrefabGrouping.PlayMode.Tests` production reactivation run
failed **0/1** in animation cleanup: `CharacterAnimationPresentation.DisposePresentationLayers`
assigns a null AvatarMask, rejected by Animancer's layer mixer. This is the existing
cleanup issue documented in the Sprint validation below, outside action-policy changes.
The production prefab reactivation check is therefore not certified by this run.
Evidence: `../BuildArtifacts/ActionPolicyPrefabRuntimeTests.json`.

Updated Character Context, Animation Command Flow, movement, weapon, skill and melee
docs with admission/acceptance/continuation contracts. No prefab migration, serialized
field removal or reference-resolution changes are part of this implementation.

## Reload during Slide (2026-10-06)

- **Compilation:** `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings
  (`../BuildArtifacts/SlideReloadBuild.log`). Unity compilation passed; Console
  still contains the existing URP AutodeskInteractive shadergraph import errors.
- **Automated tests:** `StateHub.PlayMode.Tests` passed **67/67** with timeScale 1
  (`../BuildArtifacts/SlideReloadPlayMode.json`). New production Roma cases cover
  Reload during Slide and Slide during an ongoing Reload; the rejected Reload
  request test now verifies that momentum is preserved. Existing FullBody Reload
  movement ownership remains unchanged.
- **Runtime checks:** production Player/Roma continues moving and spending Slide
  stamina, keeps `Roma_Slide` on layer 0 without root motion, and completes the
  weapon's magazine refill in both start orders. Manual upper-body pose quality
  is not covered by these runtime assertions.
- **Slow-time limitation:** the initial run inherited the Editor's timeScale 0.1.
  Reload/Slide cases passed, but existing Diagonal, Duration and Sprint RomaPrefab
  tests failed (Sprint admission, measured Slide duration, and Dash timeout).
  The complete normal-time rerun passed. These slow-time failures are not repaired
  by this scoped Reload change. Evidence: `../BuildArtifacts/SlideReloadSlowPlayMode.json`.
  The user's timeScale 0.1 is restored after validation.

Updated movement, animation-flow and prefab-authoring docs: UpperBody Reload and
Slide coexist; authored FullBody Reload retains exclusive movement ownership.

## Ally and Enemy prefab system grouping (2026-10-06)

### Compilation

Required `CheckAssemblyBuild.ps1` passed on the final runtime sources: **0 errors,
110 warnings**. Unity compiled the Editor fixture and test assemblies; final
`EditorUtility.scriptCompilationFailed` is false. The first final build attempt
could not read the installed Windows SDK directories inside the shell sandbox;
the retry with SDK access passed. Evidence: workspace-parent
`BuildArtifacts/AllyEnemyPrefabGrouping/AssemblyBuildFinal.log`.

### Prefabs and serialized data

Enemy_Base, Ally_Helper and Ally_Stryker now have the six documented system groups.
The four GameEnemy variants inherit those groups. Their four EnemyLevelSystem
components and the two existing SpecialShootPointController components are moved
into GamePlayStats_System and Combat_System respectively. They remain added
component overrides with their original local file IDs. Native component moves
were rejected by Unity's prefab-instance restructuring guard; the final migration
changed the added-component host records and component GameObject references,
then imported and validated each asset through Unity, without unpacking it.

The final baseline audit covers all seven assets: **394 original non-Transform
component IDs/types/values, 3,594 original non-null serialized reference records,
412 surviving transform poses/parents, and all 163 original variant property
overrides**. No unexpected differences were found. Asset GUIDs, nested model
prefab sources, added-object topology and removed-object/component overrides are
preserved. Removed transforms are the recorded obsolete system hosts/separators;
model roots and positional anchors are retained. Previously null context bindings
filled by resolution are listed separately in `Audit.json`.

Evidence in the same artifact directory: `VariantMigration.json`, `Audit.json`,
`ObjectAudit.json`, the seven `Before-*.json` snapshots and `Baseline/` assets.
The temporary `__VariantMoveProbe` prefab and `GroupAllyEnemyPrefabs` Editor script
were removed from Assets after archiving them under `ArchivedTemporary/`.

### Automated tests

| Run | Final result |
| --- | --- |
| AllyEnemyPrefabGrouping.Tests | Edit: 18/18 passed |
| AITargetSensor.Tests | Edit: 26/26 passed |
| AICombatP0.Tests | Edit: 13/13 passed |
| PartyCommands.Tests | Edit: 37/37 passed |
| PlayerPrefabGrouping.Tests | Edit: 5/5 passed |
| Movement, formation, follow-up, DefensiveParry and Special Shoot Point filters | Edit: 191/192 passed; HUD authoring failure below |
| StateHub, AICombatP0, AITargetSensor, PlayerPrefabGrouping, UnifiedWeaponPassives and AllyEnemyPrefabGrouping Play Mode assemblies | 82/82 passed across final runs |
| PartySpawnsWhenMarkerActivatesInPlayMode, isolated empty scene | 1/1 passed through the Edit runner's EnterPlayMode test |
| PartyAuthoringAndEditModeCompositionAreValid | Failed on missing prefabs in State_1, below |

Counts are runner cases, including bridges/repeated scenarios; do not sum these
rows as unique gameplay scenarios. `Edit-Assemblies-Final.json` records the first
five rows (99/99); `Edit-Regression-Final.json` records the 192-case filter run.
`Play-Regression-Initial.json` records 80/81: LastObservation failed because its
300-frame budget expired after roughly 1.5 seconds, before navigation arrived.
Its fixture now waits up to ten real seconds with the same success assertions;
`Play-AI-Final.json` records the complete 11/11 rerun. The other 70 Play cases
passed in the initial run. `Play-Production-Final.json` adds the grouping case.

Two broader authoring checks remain failing on unchanged assets:

- `PartyHudTests.SeparatePrefabKeepsFourColumnsAndThreeHpOnlyAllies` expects the
  separate PlayerUI_PartyHud's followUpRoot to be inactive, but it is active.
  This also fails through its PartyFollowUp runner bridge.
- Party scene validation logs missing legacy Enemy_N_GR_01, Enemy_N_GR_03 and
  Enemy_NB_GR_02 prefab GUIDs while opening `State_1.unity`. These are not the
  four migrated GameEnemy variants. See `Party-Authoring-Failures.json`.

The initial broad PartySpawn run also failed when a marker was activated in the
already populated BoosTest scene. Its isolated rerun passed; see
`Party-Spawn-Isolated.json`. No gameplay scenes or HUD prefab were saved/changed
to silence these failures.

### Runtime checks and limits

The production grouping fixture loads all seven prefabs, initializes their
authored models, checks context-owned modules and reactivation, and verifies
variant level changes reach the sibling Dropper. Rector and M_GR_01 start real
Special Shoot Point rounds using their authored profiles/anchors, reach Active
with hittable points, and cancel successfully. AI and locomotion suites exercise
navigation, tree lifecycle, movement ownership, slow/pause, reload, party control
and Player regressions. Grouping tests preserve owner motor/StateHub identity:
Enemy_Base's existing Mons_GR01_MaleData model reference spawns an entire M_GR_01
actor under VisualModel, whose separate motor must not be counted as the base's.
That existing model configuration was retained rather than changing prefab data.

This is automated runtime acceptance, not a visual combat playthrough. The
isolated production/party fixtures report missing visual aim maps/VFX, hand
bindings, absent SaveManager/NavMesh, and duplicate audio-listener warnings.
Visual hiding, full production combat presentation and every gameplay scene are
not certified. The existing URP AutodeskInteractive shadergraph error remains.
Unity also crashed once while reading animation data after the first Edit run;
the Editor reconnected and subsequent validation completed.

Final state: Play Mode stopped, original clean `RectorDefensiveParry.unity`
restored, toolbar enable/override settings and time scale **0.1** restored, and
the Test Runner's Enter Play Mode option change reverted to its original value.

## Player prefab system grouping (2026-10-05)

- **Compilation:** CheckAssemblyBuild.ps1 passed on the final runtime sources:
  0 errors, 110 warnings. Unity also compiled the Editor fixture, test assemblies
  and the updated defensive-block production authoring command successfully.
- **Edit Mode:** PlayerPrefabGrouping.Tests 5/5,
  CharacterMovementIntegrationTests 17/17, and the DefensiveParryTests filter
  31/31 runner cases passed. The defensive-block filter includes bridge executions
  of existing cases; these are not 31 distinct scenarios.
- **Play Mode:** PlayerPrefabGrouping.PlayMode.Tests 1/1,
  StateHub.PlayMode.Tests 65/65 and UnifiedWeaponPassives.PlayMode.Tests 1/1 passed.
  The first locomotion run was cancelled because the Editor toolbar imposed time
  scale 0.1; the final full run used normal time. The original toolbar settings
  and time scale 0.1 were restored afterward.
- **Prefab/runtime:** 86 existing non-Transform components retain their local
  file IDs, and 3,019 original non-null serialized references survived native
  component moves. Both referencing scenes, Prototype_Map02 and
  MossyMaterialPreview, were inspected in preview scenes without saving: each
  resolves the grouped Player with eight root components and no missing scripts.
  Tests cover all 18 input callbacks, unbound context resolution, root/nested
  pickup bodies, sibling stat providers with actor isolation, guard geometry,
  production Roma module binding/visibility, status pickup and actor reactivation.
  Existing production movement/animation and actual weapon/passive firing tests
  also passed. This is not a manual playthrough of every party command/map.

Evidence: `../../BuildArtifacts/PlayerPrefabGrouping/AssemblyBuild.log`,
`FinalTests.json`, `Migration.txt` and `SceneReferences.json` in that same
artifact directory. Existing URP shadergraph/Volume Inspector errors remain in
the Editor Console; successful compilation/tests do not certify a clean Console.

The production defensive-block authoring command now reuses the context-bound
guard and its co-located cue, so running it does not recreate them on Player's root.

## Unified weapon and character passives (2026-10-05)

- **Compilation:** required CheckAssemblyBuild.ps1 passed with 0 errors and 110
  warnings. Unity compiled runtime, Editor and dedicated test assemblies.
  Build log: ../../BuildArtifacts/PassiveUnification/build.log.
- **Automated tests:** 73 distinct tests passed: UnifiedWeaponPassives.Tests
  21/21, PassiveComposition.Tests 42/42, WeaponAffixFrameworkTests 6/6,
  UnifiedWeaponPassives.PlayMode.Tests 1/1 and
  PassiveComposition.PlayMode.Tests 3/3.
- **Runtime checks:** the production Player prefab with Roma's installed passive
  was exercised through actual weapon firing. Failed projectile preparation
  preserved Fresh Chamber charges, Momentum and Echo progress. Successful firing
  committed charges and Momentum once, captured their damage on the primary
  projectile, and produced an Echo without those primary-only bonuses. Weapon
  replacement removed its grants while preserving Roma and in-flight damage.
  Existing production Roma/HUD Play Mode checks also passed. Tests cover weapon,
  accessory and character grant coexistence, duplicate grants, persistence,
  root/nested module ownership and lazy module installation for legacy actors.
- **Migration:** all 27 existing affix assets have valid composed recipes.
  Their GUIDs and all pre-existing serialized definition fields match the saved
  baseline; repeated migration did not rewrite recipes. Baseline evidence:
  ../../BuildArtifacts/PassiveUnification/AffixBaseline.json.
- **Idle cost:** 10,000 warmed weapon-preparation probes each for empty and
  static-only configurations measured zero allocated bytes, no passive state
  and no active ticker. This is a narrow idle-path measurement, not a zero-GC
  claim for active combat; active phases, chains and area effects use snapshots.

Console inspection still showed URP VolumeComponentEditor/Bloom Inspector
SerializedObjectNotCreatableException entries and an AutodeskInteractive
shadergraph import error. These were not repaired in this change; compilation
and completed Test Runner results above do not certify a clean Editor Console.
Extended combat stress/profiling and every gameplay scene remain unverified.
Controlled runtime tests use production prefabs and isolated fixtures.

## Editable passive HUD placement (2026-10-05)

`GameplayHUD/PassiveHUD` is now a direct prefab child. The builder migrates the
previous nested host while preserving its screen rectangle; subsequent runs keep
the authored root placement. The position is independent of the HP aim layout.
Unity compiled the Editor changes successfully; no default-assembly sources
changed, so CheckAssemblyBuild.ps1 was not required for this placement change.
The authoring assertion passed both directly and through the dedicated
PassiveComposition.Tests wrapper (2/2 executions). The production Roma HUD Play
Mode test passed 1/1, including live binding, visible meshes, screen bounds and
disable/re-enable. The refreshed runtime screenshot was visually reviewed.
Documentation in PARTY_HUD.md and PREFABS_AND_AUTHORING.md reflects the new path.

## Roma passive HUD (2026-10-05)

- **Compilation:** required CheckAssemblyBuild.ps1 passed with 0 errors and 110
  warnings. Unity compiled runtime, Editor fixtures and dedicated test assemblies.
  Output: ../BuildArtifacts/PassiveHud/AssemblyBuild.log.
- **Automated tests:** 52 distinct tests passed: 38 existing PassiveComposition
  Edit Mode cases, 4 PassiveHud cases, 7 GameplayHud integration/layout/spawn
  regression cases, and 3 PassiveComposition Play Mode cases. The initial Edit
  run exposed a test lifecycle issue (Edit Mode does not invoke ordinary
  MonoBehaviour activation callbacks); the corrected HUD fixture passed 4/4.
  Visual review then found missing CanvasRenderer components on custom rings;
  the fix adds RequireComponent and prefab repair, and the final production HUD
  Play Mode test checks nonempty meshes for all four rings.
- **Runtime checks:** production Player prefab loads Roma's actual installed
  grant into the production GameplayHUD prefab. Verified 48/80 Stamina,
  Momentum 32, next-attack +64%, low-Stamina Damage +20%, visible ring geometry,
  screen bounds at 1920x1080, reservation cancellation and HUD disable/re-enable.
  Edit tests cover duplicate grants/owners, upgrade refresh preserving views,
  unequip, no UI for absent prefab, no accumulator allocation from display reads,
  actual partial Perfect Dash refund, and old-lifetime cleanup. Existing aim
  layout regressions passed at 1920x1080 and 1280x720.

Evidence: ../BuildArtifacts/PassiveHud/Validation.json and
../BuildArtifacts/PassiveHud/RomaPassiveHUD-runtime.png. The screenshot is from
the isolated Play Mode fixture using production prefabs. Extended manual combat,
all aspect ratios, and visual polish/balance are not certified by these checks.
Unity MCP intermittently timed out around domain reload; focus/auto-tick recovered
the connection. Existing URP shadergraph/Volume Inspector errors remain unrelated
to this feature; test results above came from completed Unity Test Runner runs.

## Production Roma Stamina / Momentum installation (2026-10-04)

The production definition is Assets/Character/Roma/Passive/Passive.Roma_StaminaMomentum.asset.
ChaDef.Roma selects it in the appended roma.passive.stamina-momentum slot after
the existing Ultimate. The definition, recipe and four fragment subassets have
production ownership; Unity dependency inspection reports no Assets/Tests references.
The original test fixture asset remains independent. Initial tuning matches the
four values documented in SYSTEMS/PASSIVES.md.

- **Compilation:** Unity compiled the added Editor fixture and Play Mode test
  wrapper; scriptCompilationFailed is false. No default Assembly-CSharp source
  changed in this installation, so the standalone assembly build is not required.
- **Automated tests:** ProductionRomaLoadsStaminaMomentumFromCharacterSlots passed
  1/1 in Play Mode. It instantiates the production Player prefab with the actual
  Roma definition and verifies automatic slot loading, Perfect Dash refund/dedup,
  conversion, missing-stamina damage and Momentum. No SetRuntimePassives test
  injection is used. PlayerSlideTests.StaminaRoma also passed 1/1.
- **Runtime/authoring:** two configured Roma slots; loadout validation has no
  issues. Player prefab bindings resolve through the existing context. Unity
  reserialization also materializes current schema defaults on ChaDef.Roma.
  Manual HUD/VFX presentation and gameplay balance remain unreviewed.

Evidence: ../BuildArtifacts/PassiveOverhaul/ProductionRomaInstall.json.


## Composed passive overhaul (2026-10-04)

### Compilation

- Required CheckAssemblyBuild.ps1: **0 errors, 110 warnings**. The warning set
  includes legacy serialized custom-behavior fields intentionally retained for
  migration/reference compatibility. Output is outside Assets:
  ../BuildArtifacts/PassiveOverhaul/AssemblyBuild.log.
- Unity compiled runtime, Editor fixtures and both dedicated test assemblies.
  Final EditorUtility.scriptCompilationFailed is false.
- Console still reports existing URP AutodeskInteractive shadergraph/Volume
  Inspector errors. Some MCP requests timed out around domain reload; retrying
  after enabling session auto-tick recovered the connection. These are not counted
  as test passes or compiler failures.
- Scoped C# / Markdown git diff whitespace check passed. Unity-generated YAML
  retains Unity's empty-field trailing spaces.

### Automated tests

| Unity Test Runner suite | Mode | Passed |
| --- | --- | ---: |
| PassiveComposition.Tests | Edit | 38/38 |
| PassiveComposition.PlayMode.Tests | Play | 1/1 |
| StateHub.PlayMode.Tests | Play | 65/65 |
| MeleeSkillIntegrationTests | Edit | 48/48 |
| PartyFollowUpCoreSmokeTests | Edit | 26/26 |
| ProjectileLifecycleSmokeTests | Edit | 19/19 |
| WeaponAffixFrameworkTests | Edit | 6/6 |
| **Total** | | **203/203** |

The dedicated passive fixture covers empty/stat-only owners, independent actor and
grant state, local/bound fragment variables, numeric overrides, validation/cycles,
count/cooldown refresh, actual stamina spend and refunds, one Perfect Dash refund
per execution, noncompounding/shared conversion source, conversion-only cache
revision changes, the 70% boundary, attack reservation cancellation/commit,
post-reservation earnings, unequip, FIFO/dedup/chain limits, status-success branches,
area-result quantities, world-slow recipient timing, lifetime cleanup and migration.
It also exercises real normal-shot preparation and real melee HitStart/contact
processing across multiple targets and passive removal.

Play Mode exercises frame-to-frame spending, committed Momentum and timed-buff
cleanup after removing the final grant. StateHub regressions include production
Player/Roma gradual Slide stamina and Dash behavior. Existing skill/upgrade smoke
checks run inside the passive suite.

Runner evidence:
- ../BuildArtifacts/PassiveOverhaul/TestResults.json
- ../BuildArtifacts/PassiveOverhaul/PlayModeResults.json

### Migration and runtime / authoring inspection

BaselineAssets.txt records all ten original definitions; Migration.json records
10 migrated with no errors. Definition GUIDs, names, external references and
upgrade trees remain in place. A final Unity MCP dry run sees **11 definitions,
0 pending, 0 errors**: ten migrated assets plus the opt-in Roma example.

The example has exactly four fragment subassets. Unity AssetDatabase dependency
inspection finds no CharacterStats referencing it. Production Roma was not given
the example automatically.

Unity MCP inspected Assets/Prefab/Player/Player.prefab and the defensive-block test
Player prefab: both resolve PassiveController/StatsHub on the root and
StaminaSystem/CombatEventBus in GamePlayStats_System through context bindings.
Synthetic fixtures additionally cover nested StatsHub and root passive providers.

These checks do not constitute a manual visual playthrough of every character,
pickup arc, HUD transition or slow projectile/shotgun configuration. Prepared
snapshot semantics and pooled projectile lifecycle are automated checks; production
VFX/presentation and balance still require normal playtesting. Lobby stat preview
does not evaluate composed runtime recipes and remains a documented limitation.

### Test maintenance

The dedicated assemblies bridge to typed Editor fixtures because this project
keeps gameplay in Assembly-CSharp. Run the assemblies by the exact names above.
The Play Mode wrapper invokes the real-frame fixture without introducing a player
build dependency on UnityEditor or test-only components. Test helpers create and
clean up their own objects and do not install the example on production characters.


## Distance-based Slide stamina (2026-10-04)

### Compilation

- Required `CheckAssemblyBuild.ps1` passed: **0 errors, 93 warnings**.
  Log: `../BuildArtifacts/SlideStaminaBuild.log`.
- Unity compiled runtime, Editor fixtures and test assembly successfully;
  `EditorUtility.scriptCompilationFailed` is false. Console still contains the
  existing URP shadergraph loading errors. MCP briefly disconnected during reload
  and an asset query timed out; a subsequent focused query succeeded.

### Automated tests

`StateHub.PlayMode.Tests`: **65/65 passed**. Eight added stamina cases verify
per-frame actual planar distance, current-character rate changes with nested peers,
production Player/Roma, collision-constrained distance, exhaustion and regeneration,
empty-stamina Dash handoff rejection, explicit free Slide, and tiny spending amounts.
Existing Crouch, Slide, Dash/Sprint and StateHub/animation runtime tests pass.
Results: `../BuildArtifacts/SlideStaminaPlayMode.json`.

### Runtime and authoring checks

The production Player/Roma fixture measures actual displacement against gradual
stamina loss and verifies release blending stops charging. Unity MCP confirms the
existing Roma CharacterStats asset loads `slideStaminaPerUnit = 2`. UIManager already
subscribes to `OnStaminaChanged`; the existing HUD receives every spending update.
Manual HUD visual smoothness and character-specific balance tuning remain unverified.
Movement and prefab-authoring documentation now describe the new field, zero-cost
option, regeneration pause and exhaustion behavior.

## Roma Dash to Run arm continuity (2026-10-04)

- **Asset/config:** validated the user's replacement `Roma_RolL_Forward.fbx`
  (0.6 seconds and four arm/forearm `twist_2` bones). The replacement already
  removes the earlier 91.7-degree crossfade flip. Set only the Roma profile's
  Sprint normalized start to 0 explicitly, preserving its 0.15-second fade.
  The FBX replacement itself was supplied by the user, not generated by this fix.
- **Compilation:** Unity compiled the new Editor fixture and runner registration;
  `EditorUtility.scriptCompilationFailed` was false and the compile-error Console
  query was empty. No default Assembly-CSharp source changed, so the standalone
  assembly build is not applicable to this update. Existing Inspector
  `SerializedObjectNotCreatableException` messages are separate from compilation.
- **Edit Mode:** 12/12 passed: six actual Roma rig/profile cases (forward/backward
  at 30/60/120 Hz), each discovered directly and through the runner bridge.
  Assertions cover overlapping Dash/Run weights, fade completion, and all
  shoulder/upper-arm/forearm/twist/hand rotations. Maximum sampled step across
  handoff plus the following Run cycle is 43.390/21.779/11.362 degrees at
  30/60/120 Hz respectively, without the former isolated blend flip.
  Evidence: `../BuildArtifacts/RomaDashRunEditMode.json` from the repository parent.
- **Play Mode:** `PlayerSprintTests.RomaPrefab` passed 1/1 via the Unity test
  endpoint, exercising the production Player/Roma Dash-to-Sprint path.
- **Runtime limits:** these are automated real-rig and production-prefab checks,
  not a visual playthrough of every combat pose. The backward FBX still lacks
  the newer twist bones, although its tested handoff passes. Revalidate when it
  or Run is re-exported. Updated `ANIMATION_COMMAND_FLOW.md` with the entry-pose
  and crossfade contract.

## Weapon aim IK review

Open `Assets/Tests/RomaAimIK/RomaAimIK.unity` and enter Play Mode. Select Roma,
Aires or Feno in the Game view, choose a pose or enable Loop. Move Aim Target in
the Scene view to review the two SMGs, rifle or HMG during motion. The scene uses
the production character definition, weapon mount, Brain, aim rig and recoil data.
Roma has the slide clip and a slide-specific upper-body reload.
With Loop off, Reload uses the selected firing pose's movement and resumes that
pose when the Brain finishes the reload. The Loop sequence releases Slide midway
through Reload to show the transition to the standing reload clip.
`WeaponAimRuntimeTests.RomaReviewResumesPoseAfterReload` checks all three manual
firing poses and the visible upper-body clip after each reload.

Run `WeaponAimRuntimeTests.PlayerAimIK` and `AllyAimIK` for graph-rate checks at
30 and 60 Hz. They sample both the resting barrel axis and the recoil-corrected
axis at four phases. During eight-direction held fire with a near-forward target,
Roma's right upper arm should stay within 8 degrees of the blended clip's local
rotation. For aim without fire, hold the right mouse button alone in TestSkill
and walk diagonally. Check that the upper body holds the neutral grip, ammo is
unchanged and releasing the button restores the walk. The automated matrices
exercise that transition at both graph rates and check the HMG against a close,
reachable target just beyond the muzzle.
`PlayerSlideTests.BackpedalAimReleaseRoma`, `BackpedalAimReleaseAires`, and
`BackpedalAimReleaseFeno` hold backward movement while releasing ADS at 30 and
60 Hz. They check per-frame root and chest rotation and that the
character finishes the turn facing travel with the aiming layer at zero.
The Roma case equips her dual SMGs and checks each muzzle's world rotation
through the entire release, including the first frames of the unmasked walk.
The maximum allowed step is 27 degrees at 30 Hz and 13.5 degrees at 60 Hz.
For Feno, the same tests compare the trigger and support hand positions
against the original firing FBX at each sampled phase, then check that losing the
target releases aim while retaining the authored grip. The suite also exercises muzzle ownership, model changes,
pooling and turret bindings. Use `PlayerSlideTests.ReloadRoma` and
`ReloadEntryRoma` for reload timing and actual ammo during slide transitions.

On 2026-11-22, the assembly check completed with 0 errors and 110 warnings.
Edit Mode passed 28/28 across WeaponAimAuthoringTests and CommanParryRunnerTests.
Play Mode passed 8/8 across the player/ally aim matrices, four production
switch/pool cases and both Roma slide/reload entry orders. The aim matrices use
the real player and AI aim sources. Each also swaps Feno to the turret visual
and back. The reload reference comparison samples 61 poses and checks both gun
mounts within 3 mm and the spine within 0.2 degrees.

In the review scene, the neutral firing frame measured 0.03 and 0.00 degrees for
Roma, 0.06 for Aires and 0.06 for Feno. All three full-body examples reduced aim
weight to zero. The scene and the inspected character, player, companion and
turret prefabs had zero missing scripts. The three PrefabPalette/empty asset
path Console entries also occurred in the original Roma preview.

## Shared pair-offset evaluation during fades (2026-10-04)

- **Compilation:** required `CheckAssemblyBuild.ps1` passed with 0 errors and
  93 warnings. Log: `P:/Game_RB_Project/BuildArtifacts/PairOffsetBuild.log`.
  Unity compiled the Editor and test changes; the compile-error Console query
  returned no entries. URP Volume Inspector reload exceptions remain separate.
- **Edit Mode:** `CommanParryRunnerTests` passed **34/34**. Coverage includes
  evaluated mixer child weights, simultaneous base/action fades, interrupted
  three-state fades, absent profiles, order-independent rotation accumulation,
  preview/runtime evaluator parity, capture protection, full-body suppression,
  manual evaluation, pause, disable and rebind cleanup.
- **Play Mode:** `PairOffsetPlayModeTests.RomaRigDuringInterruptedSlideFade`
  passed **1/1** through the Unity MCP `unity` test endpoint. The `unityMCP`
  endpoint lost its callbacks during domain reload and reported initialization
  timeout; its status is not counted as a passing Test Runner result.
- **Actual rig:** instantiated `Assets/Character/Roma/Roma.fbx` with the Roma
  animation profile and existing offset SO. Checked the sampled bone rotation
  plus expected correction for 55 manual graph evaluations, including exit,
  reversal and graph speed 0.2 during a fade. CSV evidence:
  `P:/Game_RB_Project/BuildArtifacts/PairOffsets/RomaEditMode.csv` and
  `P:/Game_RB_Project/BuildArtifacts/PairOffsets/RomaPlayMode.csv`.
  Slide weight grows from 0.11111 to 1 over its authored 0.15-second fade;
  correction grows from about 9.40 to 84.57 degrees. At graph speed 0.2, the
  outgoing weight and correction both decrease proportionally.

The rig checks use real assets with manually evaluated graphs. They are not an
end-to-end movement/input test or a visual review of all clips. Production
prefabs, profiles, offset values and scenes were not edited by this change.

## Dash to Slide handoff (2026-10-04)

Ctrl can now interrupt a grounded, moving Dash immediately and inherit its actual
planar displacement velocity. It does not require waiting for Sprint. Airborne
or wall-blocked Dash admission fails without canceling Dash or queuing a Slide.

### Compilation

- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. Evidence:
  `P:/Game_RB_Project/BuildArtifacts/DashSlideHandoffBuild.log`.
- Unity compiled runtime, Editor and test sources successfully. Console still
  contains the existing URP shadergraph and Volume inspector reload errors.

### Automated tests

- `StateHub.PlayMode.Tests`: **56/56 passed**. Five added handoff cases cover
  same-frame Dash entry, nested controller, production Player/Roma, airborne
  rejection and a Dash stopped against a wall. Existing Crouch, Slide, Sprint,
  StateHub and animation runtime regressions also pass.
- `CrouchSlideClipsAndFallback`: **2/2 passed** in Edit Mode.
- Evidence: `../BuildArtifacts/DashSlideHandoffPlayMode.json` and
  `../BuildArtifacts/DashSlideHandoffAnimation.json`.
- Fixture teardown now also runs through NUnit teardown, preventing a failed
  nested coroutine from leaving physics objects or input settings behind.

### Runtime checks

The production Player/Roma Play Mode fixture verifies exact entry momentum,
unchanged stamina at handoff, removal of Dash invincibility, no delayed Dash
completion/Sprint restart, and immediate `Roma_Slide` playback without root motion.
These are automated runtime checks; unrestricted combat and visual hit-zone
alignment still need manual playtesting. Crouch idle/move clips remain fallback.

Updated movement, animation-flow and prefab-authoring documentation for the new
Dash admission rule, which supersedes the original no-entry-during-Dash plan.

## Roma Slide animation binding (2026-10-04)

- Assigned the new `Roma_Slide.fbx` clip to `Roma_AnimProfile.slide` through Unity.
  Enabled Loop Time; playback speed 1 and fade 0.1 seconds. The source rig remains
  Generic, consistent with Roma's existing animations. Root/trajectory curves are
  stationary and endpoint curve differences are negligible for looping.
- Unity compilation passed after updating the existing Editor fixture to assert
  the real production Slide clip. No default Assembly-CSharp source changed, so
  the standalone assembly build was not required for this asset-binding update.
- `PlayerSlideTests.RomaPrefab` **1/1 passed** in Play Mode: actual Slide clip,
  looping, advancing playback without restarts, aim/fire coexistence, no gameplay
  root motion, and Ctrl left/right input. Evidence:
  `P:/Game_RB_Project/BuildArtifacts/RomaSlideClipPlayMode.json`.
- Sampled the clip on Roma's model in an isolated preview scene; image:
  `P:/Game_RB_Project/BuildArtifacts/RomaSlidePreview.png`. Crouch idle/move clips
  remain unassigned and use fallback. Full motion-to-hit-zone visual alignment
  across combat poses is not covered by this binding check.
- Console retains URP shadergraph/Volume inspector errors around Editor reloads;
  these are not C# compile failures. Updated movement and prefab-authoring docs.

## Crouch and momentum Slide (2026-10-04)

### Compilation

- Required `CheckAssemblyBuild.ps1` passed: **0 errors, 93 existing warnings**.
  The initial sandbox invocation could not read Windows SDK discovery paths;
  the same script passed with authorized SDK access. Final evidence:
  `P:/Game_RB_Project/BuildArtifacts/CrouchSlideBuild.log`.
- Unity compilation completed successfully, including Editor fixtures and the
  dedicated Test assembly. Editor was left stopped and not compiling.

### Automated tests

- **Play Mode 51/51 passed** in `StateHub.PlayMode.Tests`: 25 Slide, 5 Crouch,
  18 existing Sprint, and 3 animation/StateHub lifecycle tests. Covers actual entry
  velocity, camera-only yaw, lateral steering, opposing brake, diagonal speed,
  duration, release blending, successful/failed Dash, walls, pause/UI/focus/disable,
  stun/down/death, ledges, root/nested peers, head clearance and shape ownership.
- **Movement Edit Mode 18/18 passed**: 17 integration tests plus the ownership
  coroutine matrix, which enters Play Mode and exercises 18 ownership scenarios.
- **Animation 2/2 passed**: the Crouch/Slide clip and fallback contract runs both
  directly and through its existing dedicated-assembly bridge. Verifies idle/move/
  slide selection, no repeated clip restart, fallback and no root-motion takeover.
- **StateHub Edit Mode 19/19 passed**, including fault-isolation contracts.
- Evidence is saved in `P:/Game_RB_Project/BuildArtifacts/` as
  `CrouchSlidePlayMode.json`, `CrouchSlideMovementRegression.json`,
  `CrouchSlideAnimationRegression.json`, and `CrouchSlideStateRegression.json`.

### Runtime and prefab checks

- The production Player prefab is bound through Unity's prefab API to the new
  `Inputmaneger` Crouch action. The Roma Play Mode case verifies both Ctrl keys
  through PlayerInput's persistent UnityEvent, aim/fire while sliding, layer-0
  fallback and disabled gameplay root motion. Its temporary input settings bypass
  Editor focus filtering only inside the fixture and are restored afterward.
- Physics fixtures verify low ceilings, safe standing, a walkable step and a
  10-degree ascending ramp using the actual controller and vertical motor. These
  are automated runtime probes, not manual traversal of every production map.
- Console inspection found expected fault-injection logs from passing StateHub
  tests, plus URP shadergraph loading/Volume inspector exceptions during Editor
  reload. These package/editor diagnostics were not changed by this work; the
  Console is not claimed to be empty.
- At this original validation, crouch/slide clips were unassigned. Ordinary
  locomotion is the temporary fallback. Final pose quality, upper-body masking
  with those future clips, and visual/hit-zone alignment remain unverified until
  the real clips are authored. No Jump or slope acceleration was added.

Updated movement, context, animation-flow and prefab-authoring documentation.

## Sprint follows camera yaw with delayed turning (2026-10-04)

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**.
- Unity finished compiling runtime, Editor fixture, and test assembly sources;
  `scriptCompilationFailed` is false.
- Evidence: `../BuildArtifacts/SprintCameraSteeringBuild.log`.

### Automated tests and runtime coverage

- **Play Mode 21/21 passed** in `StateHub.PlayMode.Tests`: 18 Sprint cases plus
  StateHub lifecycle/Dash ownership and animation frame-order coverage.
- Camera yaw now steers Sprint with a 0.25-second smoothing time and a
  360-degree/second maximum turn speed. Tests cover gradual turns, 180-degree
  reversal, the shortest turn across +/-180 degrees, rotation locks, root/nested
  peers, unchanged heading under movement-key input, and existing stop conditions.
- The production Player prefab with Roma follows camera turns at 90/180/270
  degrees while retaining the same looping `Roma_Run` playback state. Body facing
  matches travel direction; releasing Sprint restores ordinary locomotion.
- This supersedes the fixed-world-travel behavior recorded in the older entries.
  Runtime coverage is automated; a manual traversal of production stairs/slopes
  remains unverified.
- Updated movement and prefab authoring documentation. Test evidence:
  `../BuildArtifacts/SprintCameraSteeringPlayMode.json`.

## Sprint uses one run clip for every facing direction (2026-10-03)

- Removed the local-forward threshold from live Sprint presentation. Entry and
  updates play the assigned sprint clip in every direction; turning keeps the
  same playback state and time. The directional mixer resumes when Sprint ends.
- Required assembly check: **0 errors, 93 warnings**. Unity compilation completed.
- Targeted Edit Mode: **2/2 passed** (direct and adapter registrations), checking
  all eight movement directions retain Roma_Run and release restores the mixer.
- Production Player/Roma Play Mode: **1/1 passed**, including camera turns at
  90/180/270 degrees, fixed world travel, unchanged run playback, and release.
- Updated animation flow and authoring documentation. Evidence:
  `../BuildArtifacts/SprintSingleClipBuild.log`, `SprintSingleClipEditMode.json`,
  and `SprintSingleClipPlayMode.json`. These targeted checks do not rerun the
  unrelated AvatarMask cleanup failures recorded below.

## Roma Dash to Sprint (2026-10-03)

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings** after the final
  runtime changes. The sandbox initially denied access to installed SDK metadata;
  the same required script succeeded with approved elevated access.
- Unity compiled the runtime, Editor fixture and discoverable test assembly.
  No generated project or validation tooling was edited.
- Evidence: `../BuildArtifacts/SprintAssemblyBuild.log`.

### Automated tests

- **Play Mode 19/19 passed**: 16 PlayerSprintTests plus the existing StateHub
  lifecycle/Dash and animation frame-order tests. Covers tap, hold, failed/canceled
  dash, rotation with fixed travel, immediate release steering, root/nested peers,
  straight/angled walls, fire, suspension, UI, stun, down/death, disable/re-enable,
  and the production Player prefab loading Roma and its looping sprint clip.
- **Edit Mode StateHub 7/7**, **movement integration 17/17** passed.
- **Animation smoke 114/126 passed**. The new Roma sprint playback/fallback test
  passed through both direct and adapter registrations. Six existing model/profile
  rebind cases fail through both registrations (12 results): the unchanged
  `CharacterAnimationPresentation.DisposePresentationLayers()` assigns a null
  AvatarMask, which the installed Animancer layer mixer rejects. These cases run
  with Sprint disabled and fail before live locomotion updates. That cleanup
  path was not modified as part of Sprint.
- Earlier Sprint runs exposed re-enable latch handling and a wall check that
  included ordinary walking after Sprint stopped. The latch now requires release;
  wall clearance includes controller skin, and the fixture disables ordinary
  movement input before checking that Sprint does not slide around the corner.
- MCP results are saved in `../BuildArtifacts/SprintPlayMode.json`,
  `SprintStateEditMode.json`, `SprintMovementEditMode.json`, and
  `SprintAnimationEditMode.json`. The native callback reused its filename across
  runs; `SprintAnimationEditMode.xml` contains the final **movement** run only.
  Use the explicitly named JSON reports for the other runs.

### Runtime and authoring checks

- Production Player prefab uses the existing Movement_System context binding and
  Shift Dash action. Roma's profile references the imported `Roma_Run` clip with
  Loop Time/Loop Pose and root locks; no additional prefab component is needed.
- The production-prefab Play Mode test verifies Dash -> Sprint -> directional
  locomotion, animation time advancing beyond a full 0.5-second loop, and no
  gameplay root motion during Sprint.
- An additional live Editor probe observed `IsSprinting=true`, world direction
  `(0,0,1)`, looping `Roma_Run`, and `RootMotionActive=false`. A paused visual
  capture used a suspended actor to isolate the pose. Evidence:
  `../BuildArtifacts/SprintProductionRuntime.json` and `RomaSprint.png`.
- The original RectorDefensiveParry scene is restored after the probe. A visual
  traversal of production stairs/slopes remains unverified. Sprint now keeps the
  single run clip for every facing direction; the directional mixer resumes on exit.
- Existing URP AutodeskInteractive shadergraph/Volume Inspector errors remain
  separate from source compilation and the Sprint test results.

## Ally follow initializer order (2026-10-03)

- Production Test Stage 03 inspection found Ally 2 (`AllyAI`) with null Ctx:
  its initializer ran after the Selector. Ally 1 (`Aires_Behavior`) had valid Ctx
  and was initially within the existing follow distance.
- Repaired and saved `AllyAI` and the same unsafe ordering in `MinigunTerretAI`
  outside Play Mode using the native migration. All seven Subtrees pass the
  context validator, retaining their original node GUIDs. Reopening and saving
  AllyAI through BehaviorDesignerWindow retains initializer 2 before Selector 3.
- Unity compiled the Editor/test sources with no C# errors. Runtime sources
  were unchanged; the preceding assembly build result remains applicable.
- Targeted Play Mode test `LegacyAllyTreesFollowMovingPlayer`: **1/1 passed**
  (two production graphs). It verifies actor-local Ctx and NavMesh movement both
  toward a distant player and after that player changes position, with the
  formation task's player, Ctx and InCombat bindings intact.
- Native Test Runner XML finished at 07:46:50 UTC and is authoritative. The MCP
  job timed out during initialization/domain reload, but the test subsequently
  ran and passed. The first fixture attempt used manual Tick without Manual
  update mode and failed; that fixture was corrected before the passing run.
- Actual MapRun/Test Stage 03 check: both allies bind their own Ctx and Player.
  After Player moves away, Ally 2 moves from (0.90, 0.01, 1.50) to
  (5.71, -0.79, 1.18), and Ally 1 moves from (-0.90, 0.01, 1.50) to
  (6.81, -0.79, 1.18). Moving Player back makes both follow again, to
  (1.50, 0.01, 1.48) and (2.01, 0.01, -1.48), respectively.
- Evidence: `../BuildArtifacts/AllyFollow/PlayMode.xml` and
  `ProductionMovement.json`. Editor play options are restored. Play Mode is
  left running in Test Stage 03 with Ally 2 selected.

## CanAct blocked by initializer order (2026-10-03)

- Production inspection found active M_GR_01 trees with null Ctx and an
  initializer at node 35, after the autonomy Selector. CanAct correctly failed
  because initialization had not run.
- Repair keeps the initializer first under its Sequence and to the left of its
  sibling behavior. Existing node GUIDs and behavior values are retained.
  Migration can repair already migrated graphs; validation also checks horizontal
  placement before Graph Designer can save an unsafe sibling order.
- Unity compiled the changed Editor/test sources with no source errors. Runtime
  Assembly-CSharp sources were unchanged, so the runtime assembly build check
  from the preceding validation remains applicable.
- Targeted **Edit Mode 13/13** and **Play Mode 13/13** passed, zero skipped.
  Edit Mode adds a regression for an existing behavior left of zero, an
  initializer moved to the right, idempotent repair, GUID preservation and
  disabled-node remapping. The native Test Runner XML is authoritative.
- The actual P0 asset was loaded and saved through BehaviorDesignerWindow,
  then deserialized: initializer remains node 2, before the behavior Selector
  at node 3; Owner Context validation passes.
- All 7 Subtrees and 4 inline prefab trees pass validation after repair.
- Production check restarted from GameSetup, loaded the same Test MapRun config
  and entered main_01 (Sewer_Cross). Three P0 enemies received distinct Ctx values
  with matching CombatState owners. All three CanAct reevaluations returned
  Success; Patrol positions changed between observations and NavMesh velocities
  were nonzero, with no recorded navigation failure.
- Editor is left in Play Mode, paused, with a P0 enemy tree selected for inspection.
- Evidence: `../BuildArtifacts/CanActOrder/EditMode.xml`, `PlayMode.xml`,
  `ProductionMovement.json`.

## Shared AI owner context (2026-10-03)

### Compilation

- Required `Assets/Scripts/CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**.
- Unity 6000.0.58f2 compiled the runtime, Editor tools and test assemblies.
  Final `scriptCompilationFailed=false`, `isCompiling=false`; Console has no
  `error CS` entries. The existing URP shadergraph import issue remains separate.

### Automated tests

- **Edit Mode: 134/134 passed, 0 skipped**: P0/context (12), target sensor (26),
  movement integration (17), party formation (7), skill transactions (25),
  special-point reaction (27), stagger (10), and special-point smoke (10).
- **Play Mode: 13/13 passed, 0 skipped**: P0/context (10) and target sensor (3).
  The ownership bridge also executes all 18 existing movement ownership cases.
- Context cases cover missing/wrong bindings without fallback lookup, deferred
  CombatState initialization, repeated cycles, full restart, pause/resume, pooled
  life changes, module replacement and event subscription counts.
- The native nested-Subtree fixture verifies two actors sharing one parent asset
  while receiving their own Ctx in child graphs through variable overrides.
  Its assets are prepared before Play Mode through Test Runner PrebuildSetup.
- Formation checks verify task-bound InCombat, abort cleanup and preservation of
  an external movement suspension. P0 checks retain orbit/burst, reload, stalled
  navigation and recovery coverage.
- The navigation-stuck fixture now waits for game time rather than 300 frames:
  fast Editor runs could exhaust that frame count before the 1.5-second policy.
- Final Play Mode job: `ba0e6d02b5b040c282759886e679a33f`.
  Results are recorded using Unity Test Runner's native ResultsSavingCallbacks;
  XML is authoritative when the MCP job callback is lost during domain reload.

### Runtime and asset checks

- All **7 Subtrees** and **4 inline prefab trees** deserialize with one exposed
  Graph Ctx, default null, complete task bindings and valid initialization order.
  The native project validator also checked **96 scenes** in preview scenes.
- A before/after native deserialization comparison retained every original node
  GUID, type, enabled state, abort setting and task behavior value in all 11
  graphs; only context bindings, explicit formation InCombat and graph indices
  required by inserted initialization nodes are excluded from value comparison.
  Local prefab references are compared by their file IDs rather than transient
  instance IDs or temporary-copy asset GUIDs.
- The 11-prefab binding audit retained the prior sensor/driver references,
  including existing null bindings. Common declarations now belong to
  CharacteContext; central resolution handles unique optional peers.
- Consumer source inspection found no owner hierarchy lookup; remaining lookup
  calls concern targets/player objects or bootstrap resolution.
- Play Mode fixtures exercised runtime behavior in the Editor. A visual
  walkthrough of every production encounter was not performed.
- Existing UnknownTask nodes in legacy EnemyAI/MineAllyAI and the Ally prototype
  remain as before migration; this work does not repair those missing task types.
- The original active scene was preserved and temporary validation assets were
  removed. Test Runner's enter-play-mode setting was restored.
- Evidence: `../BuildArtifacts/OwnerContext/AssemblyBuild.log`, `EditMode.xml`,
  `PlayMode.xml`, `FinalGraphAudit.json`, `BehaviorPreservation.json`,
  `InlineBehaviorPreservation.json`, and `PrefabBindingBaseline.json`.

## P0 shooting AI (2026-10-03)

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. Default runtime
  sources are scanned normally; no generated project or validation-tool changes.
- Unity 6000.0.58f2 compiled runtime, Editor authoring/bridge and isolated test
  assemblies. Final `scriptCompilationFailed=false`; source compilation errors
  from intermediate fixture setup were corrected before the passing runs.
- The pre-existing URP `AutodeskInteractive.shadergraph` import error can still
  appear in Console around asset imports/Play Mode transitions; it is unrelated
  to P0 and is not reported as a source compilation failure.

### Automated tests

- **Edit Mode: 50/50 passed, 0 skipped**: `AICombatP0Tests` (7),
  `AITargetSensorTests` (26), `CharacterMovementIntegrationTests` (17).
  Final MCP job: `e6f4d86d6664491f8fefc1ef2226ef58`.
- **Play Mode: 11/11 passed, 0 skipped**: `AICombatP0RuntimeTests` (8) and
  `AITargetSensorRuntimeTests` (3). The P0 ownership bridge invokes all **18**
  unchanged `CharacterMovementOwnershipTests` scenarios with their original
  SetUp/TearDown while already in Play Mode.
- Final Play Mode MCP job: `c6e3aa8f7e0648dc8a3c63cd48b0b036`. Its completion
  callback was lost on domain reload, so the passing result is taken from native
  Test Runner XML, exported with Unity's existing `ResultsSavingCallbacks` via
  MCP. No project validation tooling was modified. The native XML contains every
  test name/result, including the ownership bridge.
- Earlier runs exposed fixture speed/FirePoint setup errors and an Editor-only
  platform constraint on the new Play Mode asmdef. These were corrected. An
  intermediate ownership matrix attempted EnterPlayMode during a fixture compile
  error and failed its NavMesh setup; the final 18-scenario bridge passed.
- Evidence: `../BuildArtifacts/P0AI/FinalAssemblyBuild.log`,
  `FinalEditMode.xml`, `FinalPlayMode.xml`, and `AuthoringAudit.json`.

### Runtime and authoring checks

The Play Mode fixtures build real NavMesh data and execute actual task lifecycles;
the two-actor fixture runs the saved Subtree through real BehaviorTree components.
Validated:

- Actual orbit followed by burst; LOS blockage stops held fire; CanAct interruption
  releases it; two actors using one Subtree have separate runtime state.
- Deterministic candidate selection, blocked/no firing point, partial/disconnected
  path rejection, invalid/recycled target life, and navigation failure/quota.
- Frozen last observation, one search consumption per observation, real reload
  completion, no firing while reloading and Failure without reserve ammo.
- Pause/movement-lock do not count as stuck; world-slow clocks honor actor
  exemptions; movement and rotation cleanup preserve a newer motor owner.
- Sensor regression covers live target eligibility, Taunt, pooling, memory/LOS,
  prefab references, clock behavior and warm-scan allocation checks.
- Unity MCP inspected `Enemy_M_GR_01 Variant` context/Sensor/agent/health/weapon
  bindings and its Subgraph. The saved graph has 34 nodes, three Graph variables
  and a valid Start connection. Asset GUID remains
  `00121cc81c970b148a4f454934ec4db0`. Fixture peers exercise root and nested layouts.

These are instrumented runtime checks, not a visual playthrough of every authored
combat room or animation asset. Production level geometry and final animation
appearance remain manual acceptance checks; no claim is made for that visual pass.

## Party Follow-Up rename (2026-10-01)

Renamed the event-driven Party Combo system to Party Follow-Up, including types,
input actions/callbacks, authoring menus, HUD labels, asset folders and documentation.
Basic Melee Combo Skills and the legacy Chain Attack keep their existing contracts.

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings** after updating the
  camera partial's renamed field. Log: `../BuildArtifacts/FollowUpRename/AssemblyBuild.log`.
- Unity recompile reported completion without source errors after the rename and
  Test Runner bridge were added. Subsequent Editor requests timed out.

### Automated tests

`PartyFollowUpRunnerTests` exposes the existing core, placement, presentation,
camera, HUD and saved-upgrade fixtures to Test Runner. The requested Edit Mode
run timed out after 300 seconds without returning results. Cancel/status requests
also timed out; no passing test count is claimed for this migration.

### Assets and runtime checks

- All **39** tracked script/folder asset GUIDs from the pre-rename snapshot still
  resolve on disk. The two Input Action IDs and both authored definition/upgrade
  IDs remain stable; Player and test-prefab UnityEvents name the new callbacks.
- Compared serialized reference lists against the captured originals: 18 of 19
  inspected files were identical. GameplayHUD adds nine GameObject name overrides
  on its nested display prefab; its existing references were retained.
- `FormerlySerializedAs` maps renamed authoring fields; `MovedFrom` records renamed
  Unity types. The upgrade save slot remains `party-combo`.
- A live reference audit and Play Mode check could not complete because Unity's
  main-thread MCP calls timed out. Rerun `PartyFollowUpRunnerTests` and
  **Tools > Validation > Validate Party Follow-Up Skills** once the Editor responds.
- Audit evidence and the original touched files are under
  `../BuildArtifacts/FollowUpRename/`; `ValidateFollowUpRename.cs` in the parent
  BuildArtifacts directory contains the prepared Unity reference audit.

## Shared animation playback and simple state lifecycle (2026-10-01)

`AnimationPlayback` now owns per-clip events, callback/VFX cleanup and timing
options. Named simple states share action/locomotion bases; Skill/Chain retain
phase/request rules. Reload's helper, the separate action admission class and
CommanParry lease wrapper were removed. Public/serialized authoring, priority,
End Time, Cancel and update order remain as before. The command-flow document
includes a minimal state example.

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings** after the final
  runtime edits. Evidence: `../BuildArtifacts/AnimationSimplification/FinalBuild.log`.
- Unity runtime, Editor and test assemblies compiled; `scriptCompilationFailed`
  and `isCompiling` were false. No generated project/tooling changes were needed.
- Existing URP `AutodeskInteractive.shadergraph` import errors remain; the
  inconsistent Screen healing prefab import and TimeSlowManager shutdown issue
  are tracked separately. This refactor does not claim to fix them.

### Automated tests

- **Edit Mode: 169/169 passed, zero skipped**. The previous 159 cases plus ten
  new cases ran through `AnimationTransitionRegressionRunnerTests`,
  `CommanParryRunnerTests` and `SkillCastArchitectureTests`.
  Evidence: `EditMode.xml`, `FinalEditResults.json` (job
  `e8b9e93384134d8788d90c560cf21d4b`).
- **Play Mode: 3/3 passed, zero skipped**: same-frame Live/Crawl intent and
  smoothing, StateHub actor/reload lifecycle and UI/Dash ownership. Evidence:
  native TestRunner `PlayMode.xml`. A temporary Editor result observer exported
  XML across domain reload and was removed afterwards.
- New tests cover slot replay/End Time, repeated Stop, stale Stop when another
  slot reuses the same Animancer state, authored-end reentry, timeline subscriber
  reentry, exception isolation, shared transitions and VFX across actors,
  Skill cutscene-to-main, Dead/StageIntro pose holding, and Dash/Knockback timing.
  Existing pose, binding, priority, cancellation, Reload and temporary-state
  checks remained enabled. Fixtures now call the owning Presentation module or
  actual bound OnEnd instead of removed private forwarding methods.
- Intermediate compile/fixture failures were corrected and rerun. One accidental
  unfiltered run used previously loaded assemblies while source compilation was
  failing and reported failures across unrelated suites; it is not counted as
  validation. The final results above are the scoped, freshly compiled runs.

### Runtime and visual checks

Fresh Unity MCP probes in `RectorDefensiveParry.unity` after the final runtime edit:

- **Roma:** CommanParry, replay during fade, shooting and world slow 0.2.
  Across 234 samples, all 114 outgoing fade samples had movement/rotation
  released; final full-body weight was zero. Actor graph speeds reflected their
  world-slow policy. Evidence: `RuntimeRoma.json`.
- **Aires/Feno:** upper/full-body Reload, repeated SpecialReaction Cancel and
  invalidation during a new reaction. Each interruption was delivered once.
  Final callbacks, VFX and pending cleanup were zero; movement/rotation and both
  navigation update flags were restored. Feno was loaded via the actual runtime
  definition/model replacement path. Evidence: `RuntimeAlliesSamples.json`.
- **Rector:** Skill approach/hold and temporary struggle using its MiniStun clip
  because the scene has no authored struggle clip. Cancel retained 19 visible
  outgoing fade samples, then destroyed the temporary playable and cleared
  pending cleanup. Evidence: `RuntimeEnemyStruggle.json`.
- **Fallback/watchdog:** missing SpecialReaction clip completed via its fallback;
  a frozen graph then completed via its watchdog. A frozen Chain cutscene also
  completed once with root motion released. Evidence:
  `RuntimeSpecialFallbackWatchdog.json`, `RuntimeChainWatchdog.json`.
- **Fixed/manual pose:** 107 rendered frames included 51 distinct evaluation
  generations; each applied generation matched. A paused normal graph remained
  at generation 76, manual Evaluate advanced to 77, and resume continued at 78.
  Evidence: `RuntimeAutomaticFixed.json`, `RuntimeFixedEvaluation.json`.
- **Defensive Parry:** one successful command/impact, Player/Ally HP 900/1250,
  guard ended, Rector root motion off and navigation position ownership restored.
  Evidence: `RuntimeDefensiveBlockResult.json`.
- **Visual:** inspected automatic Roma command pose, intermediate fade weight
  0.5499, and Idle at weight zero. Evidence: `Captures/RomaLive0.png` through
  `RomaLive2.png`, `RuntimeLiveCaptures.json`. This is representative visual
  sampling, not a review of every authored clip/camera angle.

All evidence in this section is under
`P:/Game_RB_Project/BuildArtifacts/AnimationSimplification/`. The Editor was
returned to stopped Edit Mode, the prior time scale 0.1 restored, and temporary
runtime models/profile substitutions and the result observer removed. No scene,
profile or prefab migration was made for this change. The full long-running
DefensiveParry matrix and every authored Skill/Chain/cutscene visual remain
outside these representative checks.

## Animation module separation and lifecycle fixes (2026-09-30, validated 2026-10-01)

Binding, presentation, session coordination, timeline/VFX and signal dispatch have
separate internal owners. Driver/Brain run at Update orders 1000/1100. Pair offsets
restore before graph evaluation and apply once per evaluated pose. Explicit
Skill/Utility/Chain cancellation reports one interruption after cleanup.

### Fix found during validation

On the real Roma rig, a second CommanParry used End Time `1` instead of the
profile's `0.436716437`. Animancer 8.4 assigns transition events when creating a
state; it does not restore them on every replay. Our cleanup correctly detached
callbacks but replay then created an empty event sequence. Presentation now
restores the transition's authored sequence before each action/locomotion binding.
A regression test failed on playback 2 before the fix and passes after it. Separate
coverage checks a repeated locomotion SpecialReaction after cancellation.

Two fixture issues were also corrected without weakening assertions: the moving
bone test now uses distinct clips for its two Pair Offset profiles (null clip keys
previously overwrote one profile); the staged melee guard calls the same
`ResolveActiveGuardOffset` initialization as actual arrival. The latter resolves
the previously documented `-0.55` versus `-1.95` fixture failure.

### Compilation

- Required `CheckAssemblyBuild.ps1` after the replay fix: **0 errors, 93 warnings**.
  Log: `P:/Game_RB_Project/BuildArtifacts/AnimationArchitecture/ReplayFixBuild.log`.
- Unity compiled runtime, Editor and test assemblies. `scriptCompilationFailed`
  was false. Generated projects and the build validation script were not edited.
- Console is **not clean**: the existing URP `AutodeskInteractive.shadergraph`
  import errors remain. A Play Mode shutdown also reported a leftover
  `TimeSlowManager`; this wider shutdown issue was observed but not attributed to
  this animation change or fixed here. No animation source compilation error was
  found. See `FinalRuntimeConsole.json` in the artifact directory.

### Automated tests

- **Edit Mode: 159/159 passed**, zero skipped, after the final runtime change.
  Suites: `AnimationTransitionRegressionRunnerTests`, `CommanParryRunnerTests`,
  and `SkillCastArchitectureTests`. The regression bridge includes Brain smoke,
  transition priority, root-motion collision, Melee, Parry animation ownership,
  and DefensiveParry fixtures. Evidence: `EditFinal.xml`, `EditResults5.json`.
- **Play Mode: 3/3 passed**, zero skipped, after the final runtime change:
  Live/Crawl same-frame movement and smoothing; StateHub reload/actor lifecycle;
  UI/Dash ownership. Evidence: `PlayFinal.xml`.
- MCP lost its Play Mode job callbacks during domain reload and reported a false
  initialization timeout. A temporary Editor TestRunner callback exported the
  actual native results to XML across reloads. That observer was removed after
  validation; no test assertions were skipped or suppressed.

Coverage includes reentrant cancel, repeated cancel, same-ID replay, stale/authored
callbacks, binding invalidation, destroyed model cleanup, throwing subscribers,
terminal ordering, VFX lifetime, root-motion policy publication, Reload modes,
action overlap, weighted bone rotations, full-body coverage, manual/paused
animation evaluation, temporary-state retirement and importer execution orders.

### Runtime and visual checks

Checked through Unity MCP in `RectorDefensiveParry.unity` after the replay fix:

- **Roma:** real CommanParry, replay during fade, shooting after completion and
  world slow `0.2`. Across 152 samples, movement/rotation were already released
  in 23 outgoing fade frames; final full-body weight was zero and root motion
  stayed off. Player graph speed was `1`; Aires, Feno and enemy graphs were `0.2`.
  Evidence: `RuntimeRomaAfterFix.json`.
- **Aires/Feno:** upper/full-body Reload respectively, repeated SpecialReaction
  cancel, then invalidation during a new reaction. Each cancellation was delivered
  once; final callback/VFX/cleanup counts were zero, movement/rotation allowed,
  root motion off and navigation updatePosition/updateRotation restored.
  Feno was loaded through the runtime definition/model path on Ally 2, also
  exercising actual model replacement. Evidence: `RuntimeAlliesSamples.json`.
  These profiles have no CommanParry clip; their authoring was not changed.
- **Enemy:** actual Rector skill/approach/hold followed by a temporary struggle
  using its existing MiniStun clip (this scene has no authored struggle clip).
  Cancel preserved the frozen outgoing pose as its weight decreased, then
  destroyed the playable and reduced pending cleanup to zero.
  Evidence: `RuntimeEnemyStruggle.json`.
- **Fixed/paused evaluation:** a separate Roma model rig configured Fixed before
  graph creation produced 50 evaluations across 115 rendered frames; applied
  generations always matched, without extra application on unevaluated frames.
  A paused graph kept its generation constant, one manual evaluation advanced it,
  and resume restarted evaluation. Evidence: `RuntimeAutomaticFixed.json` and
  `RuntimeFixedEvaluation.json`. Changing a running graph from Normal to Fixed
  does not test this: Animancer documents that runtime switch as unsupported.
- **Defensive Parry integration:** the real skill/command sequence succeeded once;
  Player/Ally HP remained 900/1250, guard ended, enemy root motion ended and
  navigation position ownership returned. Evidence: `RuntimeDefensiveBlockResult.json`.
- **Visual sampling:** inspected Roma from command pose through an intermediate
  fade weight `0.5487` to Idle at weight zero during automatic playback. Images
  `Captures/RomaLive0.png` through `RomaLive2.png` and timing
  `RuntimeLiveCaptures.json` are in the artifact directory. Also inspected the
  scene with Roma/Aires/Feno/enemy visible. These are representative captures,
  not an exhaustive visual review of every authored animation and camera angle.

Root/nested peers were exercised by the Player/Ally model layout and root-level
Rector, plus the automated binding/cleanup cases. No production prefab or profile
migration was made. The scene was returned to stopped Edit Mode; temporary runtime
rigs/model substitutions and the result observer were removed. The pre-existing
runtime time scale `0.1` was restored after checks run at scale `1`.

Remaining scope: the complete long-running DefensiveParry harness matrix and a
visual review of every Skill/Chain/Melee/cutscene clip were not run. Automated
priority/lifecycle coverage and the specific runtime checks above must not be
reported as an exhaustive gameplay or visual pass. The shutdown Console issue
listed above also remains open.

## Shared animation fades and fixed masks (2026-09-30)

`CharacterAnimBrain.Transitions.cs` owns presentation playback, layer fades and
temporary pose cleanup. CommanParry now uses a separate full-body action layer,
respects its authored End Time and keeps its mask throughout fade-out. Parry
keeps its sampled pose frozen on exit; temporary enemy struggle poses survive
until their outgoing blend reaches zero. Pair offsets follow each contributing
action state and the coverage of the full-body layer.

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. Log:
  `P:/Game_RB_Project/BuildArtifacts/AnimationTransitions/Build.log`.
- Unity compiled the runtime, Editor and test changes;
  `EditorUtility.scriptCompilationFailed` was false.

### Automated tests

- `CommanParryRunnerTests`: **16/16 passed**. Coverage includes authored End Time,
  actual interpolation of a leg excluded by the upper-body mask, action overlap,
  replay during fade, weighted pair offsets, delayed temporary-state destruction,
  reclaiming a state, disable/rebind cleanup, control lock ownership and Parry pose
  preservation.
- `AnimationTransitionRegressionRunnerTests`: **45/46 passed** across the existing
  `CharacterAnimBrainSmokeTests` and `CharacterAnimationTransitionPolicyTests`.
  The priority matrix, root-motion ownership and playback lifecycle checks passed.
  `CancelSkillCastRequestClearsStateWithoutATerminalEvent` failed because it expects
  no signal but receives `Skill:Interrupted:101`. The before snapshot already calls
  `InterruptActiveSkillRequest()` in `CancelSkillCastRequest`; this method was not
  changed by the fade work. The test and the cancellation paragraph in Animation
  Command Flow disagree with the existing implementation and need a separate
  contract decision.
- Results: `P:/Game_RB_Project/BuildArtifacts/AnimationTransitions/TestResults.json`.

### Runtime and prefab checks

- Inspected all 11 production prefab Brain layer indices: locomotion/action are
  0/1, so the new runtime full-body layer uses 2 without a serialized migration.
- In `Assets/Tests/DefensiveParry/RectorDefensiveParry.unity`, invoked the live
  Roma Driver's CommanParry command. The real clip reached authored normalized
  End Time `0.436716437`; full-body weight then fell through intermediate values
  to zero over the configured `0.1` second fade. Both masks stayed unchanged,
  locomotion remained active and `applyRootMotion` remained false.
- Repeated with world slow `0.2`: Roma retained graph speed `1`, the Aires allies
  and enemy used `0.2`, and Roma's outgoing layer still faded to zero. The temporary
  slow handle was released and world scale returned to `1`.
- Captures: `RuntimeRoma.json` and `RuntimeWorldSlow.json` in the artifact folder
  above. The original scene remains clean and in Play Mode as it was before this
  task. No production clips, profiles or prefabs were modified by this change.
- These checks measure live graph behavior and synthetic bone interpolation.
  Full visual review of every character/clip, including Feno, and end-to-end
  combat input sequences remain unverified. Console retains PrefabPalette and
  URP asset/tool errors; it is not globally error-free.

## Animancer 8.4.0 import (2026-09-30)

Imported `Packages/com.kybernetik.animancer` from `origin/v-asset` commit
`d7510a2bc13649a9a6352e744109e1573ac74683`. Three obsolete 8.2.3 files and
their metadata were removed; see [Animation Command Flow](ARCHITECTURE/ANIMATION_COMMAND_FLOW.md#animancer-package).
Backups and SHA-256 hashes of the 17 pre-existing changed files are under
`P:/Game_RB_Project/BuildArtifacts/Animancer840Import`. All 17 hashes were
unchanged after import. Project gameplay sources were not edited by this import.

### Compilation

- Unity 6000.0.58f2 loaded package version `8.4.0` and assembly version
  `8.4.0.39`; `isCompiling` and `EditorUtility.scriptCompilationFailed` were both
  false after refresh. Runtime and Editor assemblies compiled.
- The default-assembly check was not run because this import changed only
  package sources and documentation, not default `Assembly-CSharp` sources.
- Console also reported FBX import errors, missing dictionary keys
  `Noemi_Body`, `Feno_Body`, and `Milano_Binoculars`, and URP
  `AutodeskInteractive.shadergraph` load errors. The URP errors were present
  before import. The FBX errors require separate investigation; they are not
  evidence of successful runtime validation.

### Automated tests

Requested Edit Mode suites: `SkillManagerRefactorTests`,
`CommanParryRunnerTests`, `SkillCastArchitectureTests`, and
`SkillPlacementTimingTests`. The first job timed out before starting tests.
A retry with a 120-second initialization timeout encountered MCP command
timeouts and a disconnected Unity session. No completed results were obtained.
These suites still need to be run successfully in Unity Test Runner.

### Runtime checks

Full Play Mode gameplay and visual animation playback were not verified.
The Editor successfully loaded `AnimancerComponent` from the new assembly.

## CharacterSkillManager responsibility split (2026-09-30)

`CharacterSkillManager` now delegates loadout resolution and runtime-entry caches
to `CharacterSkillLoadoutRuntime`. `SkillChargeRegistry` owns shared pools;
`SkillCastAnimationBinding` owns pending playback subscriptions. Cast orchestration
and its public request/result types live in their own files. Existing component
APIs and serialized fields retain their names.

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. Windows SDK access
  needed the same approved escalation as earlier checks. Final log:
  `P:/Game_RB_Project/BuildArtifacts/SkillManagerRefactorBuild.log`.
- Unity compile, including Editor helpers and dedicated tests: **0 errors**.

### Automated tests

| Suite | Result |
| --- | --- |
| `SkillManagerRefactorTests` | **12/12** |
| `SkillCastArchitectureTests` | **17/17** |
| `SkillCastTransactionSmokeTests` | **25/25** |
| `SkillDefinitionTests` | **40/40** |
| `MeleeSkillIntegrationTests` | **23/24** |
| `SkillPlacementTimingTests` | **13/13** |
| `TargetedDeliverySmokeTests` | **21/21** |
| `CompositeSkillPayloadEditorTests` | **9/9** |
| `SkillChargeAndBarrierSmokeTests` | **26/26** |
| `HelperSkillLoadoutSmokeTests` | **14/14** |
| `HelperRuntimeExecutionSmokeTests` | **2/2** |
| `HelperBaseStatsLoadoutSmokeTests` | **14/14** |
| `CombatLoadoutRunLockTests` | **2/2** |
| `SkillLoadoutUiTests` | **8/9** |
| `PartyFollowUpCoreSmokeTests` | **11/11** |

Total: **237/239**. Full results:
`P:/Game_RB_Project/BuildArtifacts/SkillManagerRefactorTests.json`.
Final suite summaries, including the rerun after fixture cleanup:
`P:/Game_RB_Project/BuildArtifacts/SkillManagerRefactorSummary.json`.

The two failures are outside the extracted code:

- The previously recorded Defensive Parry Contact test still expects Z `-0.55`
  and receives `-1.95`.
- `SkillLoadoutUiTests.UnmappedCharactersDoNotInventCombatOptions("Aires")`
  expects zero Active/Ultimate options; the current Aires asset supplies two.
  This test reads the asset directly through `SkillLoadoutDescriptorFactory`,
  without the manager/loadout runtime. Its fixture, factory and asset were not
  changed by this refactor.

The new suite verifies shared charges after slot reassignment and save reload,
Helper variant cancellation and cooldown preservation (same/different execution
definitions), stale request signals after slot/disable/death cancellation,
root/nested modules, and external playback retaining its request and owner.

### Play Mode and prefab checks

- **6/6 Play Mode smoke checks passed** in an empty temporary scene: StandardSkill
  shared charges, nested modules, Helper variant switching during wind-up, external
  playback used by Helper/Chain callers, stale-signal cancellation, and BasicMelee
  combo advance/interruption. These checks evaluate real Animancer graphs explicitly.
  They do not cover a full level, input/HUD interaction, or an end-to-end Chain sequence.
- The opt-in Editor harness schedules checks across domain reload through
  `SkillManagerRefactorTestHarness.SchedulePlayModeSmoke()`, captures logged errors
  as failures, writes `P:/Game_RB_Project/BuildArtifacts/SkillManagerRefactorPlayMode.txt`,
  and exits Play Mode. Use an empty scene when running this harness.
- The initial smoke run exposed fixture teardown destroying the animation profile
  before disabling its actor. The fixture now disables the actor first; the final
  smoke run has no test exceptions. Console retains the existing URP
  AutodeskInteractive shadergraph load errors.
- Unity asset inspection confirms `CharacterSkillManager` script references and
  `autonomousSlots` / `chainAttackSkill` serialized fields on Player, Ally Stryker,
  Ally Helper and Enemy Base prefabs. Root/nested resolution is also covered by
  the fixtures. No production prefab or skill asset migration was performed.
- The original `Assets/Tests/DefensiveParry/RectorDefensiveParry.unity` scene was
  restored, clean, with the Editor stopped after the smoke run.

## Skill cast architecture repairs (2026-09-30)

This verification supersedes the test counts and Inspector labels in the earlier
architecture follow-up below. See [SKILL_SYSTEM.md](SYSTEMS/SKILL_SYSTEM.md) for
the current reservation and validation contracts.

- Failed cast startup, release callbacks, and payload exceptions settle reserved
  charge and energy. Observer exceptions are logged individually so later
  observers and resource accounting still run. A committed cast remains committed.
- Reservations capture one read-only upgrade snapshot and defensive stats copies;
  changing selected upgrades during wind-up affects the next cast.
- `DeliveryRelease`, including inside Composite payloads, must occur strictly after
  StandardSkill Cast Point. BasicMelee may use marker time zero.
- Batch validation, Skill Tree validation, and the Inspector resolve execution
  modes from asset bindings. Assets used in both modes are checked in both.
  The Inspector header now labels its selected mode **Preview As / Preview Status**.

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. The check passed
  with approved Windows SDK access; output is in
  `P:/Game_RB_Project/BuildArtifacts/SkillCastArchitectureBuild.log`.
- Unity recompile, including Editor helpers and the dedicated test assembly:
  **0 compiler errors**.

### Automated tests

| Suite | Result |
| --- | --- |
| `SkillCastArchitectureTests` | **17/17** |
| `SkillDefinitionTests` | **40/40** |
| `SkillCastTransactionSmokeTests` | **25/25** |
| `TargetedDeliverySmokeTests` | **21/21** |
| `CompositeSkillPayloadEditorTests` | **9/9** |
| `SkillPlacementTimingTests` | **13/13** |
| `MeleeSkillIntegrationTests` | **23/24** |

Total: **148/149**. The remaining failure is the same existing
`ContactMeleeInterceptsAtCloseRangeWithoutTimedApproach` case described below
(expected Z `-0.55`, actual `-1.95`). Defensive Parry production code and its
assertion were not changed.

New coverage includes exceptions before and after commit, real energy-pool
observers, immediate and animated casts, direct Cast cleanup, upgrade changes
during wind-up, stats mutation, direct/Composite Delivery timing, and assets bound
through Combo or animation profiles with optional StandardSkill usage.

### Runtime and asset checks

- Integration tests exercise actual Animancer graphs in Edit Mode. Full scene
  gameplay in Play Mode and manual Inspector interaction remain unverified.
- A fresh usage-aware Unity AssetDatabase audit of `Assets/Data` passes **31/37**
  definitions, including all **7 Combo roots**, both production Composites, and
  `Milano.Skill_3` under the Delivery timing rule. The same six incomplete assets
  listed in the earlier section remain invalid; no new asset failures appeared.
- The active `RectorDefensiveParry` test scene is stopped and clean. Temporary
  test assets were removed by fixtures; production assets were not migrated.

## SkillDefinition architecture follow-up (2026-09-30)

This follow-up supersedes the timing and validation entry-point details in the
earlier review below. The current contract is documented in
[SKILL_SYSTEM.md](SYSTEMS/SKILL_SYSTEM.md#validation-contract).

- Shared `SkillValidationIssue` diagnostics carry severity, code, owning skill,
  Combo step, payload location, and upgrade gate. Inspector, asset validation,
  Skill Tree authoring, melee validation, and cast startup use the common rules.
- StandardSkill requires Taunt markers strictly after Cast Point. BasicMelee
  executes before playback and accepts marker time 0. Standalone Inspector
  **Validate As** previews either execution kind without serializing a runtime mode.
- Explicit execution/Combo accessors prevent casting stale Combo root payloads.
  Facing, placement and continuation consumers resolve through the skill's root.
  Composite placement rejects competing or gated providers unless explicitly
  configured on the root. Existing serialized policy fields remain intact.
- Cast startup validates before animation/resource reservation. Resource reservation
  remains an independent accounting operation. Invalid definitions that previously
  produced only partial effects now fail startup; the asset findings below matter
  for gameplay and should be corrected with intentional authoring values.

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. The sandbox could
  not read the Windows SDK directory; the same check passed with approved access.
- Unity recompile, including Editor and the dedicated test assembly: **0 compiler
  errors**. Console still reports the existing URP AutodeskInteractive shadergraph
  load error; no package/shader changes were made in this work.

### Automated tests

| Suite | Result |
| --- | --- |
| `SkillDefinitionTests` | **34/34** |
| `CompositeSkillPayloadEditorTests` | **9/9** |
| `TargetedDeliverySmokeTests` | **21/21** |
| `SkillCastTransactionSmokeTests` | **25/25** |
| `SkillPlacementTimingTests` | **13/13** |
| `MeleeSkillIntegrationTests` | **23/24** |

The definition suite includes the existing node-authoring and unified-validation
smoke suites, covering preservation of root policies during conversion and
distinct attribution of identical errors on gated and ungated payloads. It also
checks real asset ownership, repeated markers, cyclic malformed composites,
placement order independence, and rejection before resource reservation.

The remaining legacy failure is unchanged from the earlier review:
`ContactMeleeInterceptsAtCloseRangeWithoutTimedApproach` expects root-motion Z
`-0.55`, receives `-1.95`; its guard fixture does not initialize the guard forward
offset. No production Defensive Parry implementation or assertion was changed.

### Runtime and asset checks

- Edit Mode integration tests evaluate actual Animancer graphs. BasicMelee starts
  through `MeleeController` and the cast orchestrator, arms a Taunt listener, and
  applies the status at marker **0** and **0.2**, before authored Cast Point **0.4**.
  StandardSkill also delivers a marker after Cast Point when both are crossed
  within one evaluated frame.
- Unity AssetDatabase audit under `Assets/Data`: **31/37** definitions have no
  blocking issues. Both production Composites (Aires Skill 3 and Feno Minigun
  Terret) and all **7 Combo roots** pass, including referenced child ownership.
- Six existing definitions have incomplete authoring; their data was not guessed
  or rewritten. With the new cast-start validation, these are rejected until fixed:

| Asset (under `Assets/Data`) | Blocking configuration |
| --- | --- |
| `PartyFollowUp/Test/Test.Feno.FollowUpTauntExecution.asset` | Missing `TauntApply` at this audit; repaired in the 2026-10-01 Ally Combo camera investigation below |
| `Skills/Aires/Aires_Active.asset` | Missing `TauntApply` |
| `Skills/Aires/Aires_Skill_2.asset` | Morph status entry 0 has no Status Effect |
| `Skills/Enemies/Mons.GR004/Skill_1_M_GR04.asset` | Missing `HitStart` and `HitEnd` |
| `Skills/Feno/Feno.Skill_Ulatimate.asset` | Missing `TauntApply` |
| `Skills/Roma/Skill.Def.Roma_Ultimate.asset` | Missing `HitStart` and `HitEnd` |

Full gameplay in the open scene and manual Inspector interaction remain unverified;
the animation checks above run in Edit Mode. Temporary test assets are removed by
their fixtures. No production asset migration is required or performed.

## SkillDefinition validation and Combo authoring (2026-09-30)

- `CollectExecutionValidationIssues` now checks payload configuration and required
  timeline markers for both normal skills and `ValidateMelee` steps. Invalid
  steps are rejected before melee playback, with the step number/ID in the error.
- Taunt requires each `TauntApply` marker strictly after Cast Point. Composites
  propagate the requirement; hitbox events keep their existing timing rules.
  Combo Inspector summaries and the embedded-payload validator support roots
  with no payload and validate the referenced execution skills.
- Compilation: required `CheckAssemblyBuild.ps1` passed with **0 errors,
  93 warnings**. Unity compiled the runtime, Editor, and dedicated test assembly
  without compiler errors. The first sandboxed build could not read the Windows
  SDK directory; the approved retry completed successfully. Console also contained
  unrelated URP `AutodeskInteractive.shadergraph` load errors.
- Automated tests through Unity MCP: `SkillDefinitionTests` **16/16 passed**
  in `SkillDefinition.Tests`; `SkillPlacementTimingTests` **13/13 passed**;
  `CompositeSkillPayloadEditorTests` **9/9 passed**. New runtime assertions reuse
  the existing typed rig helpers in `MeleeSkillIntegrationTests` through reflection
  because asmdef tests cannot reference default-assembly gameplay types directly.
- Existing melee regression cases: **23/24 passed**. The remaining failure is
  `ContactMeleeInterceptsAtCloseRangeWithoutTimedApproach` at the guard motion
  assertion: expected Z `-0.55`, actual `-1.95`. This check reaches guard movement
  after the combo starts; its fixture manually sets the guard active/arrived but
  does not initialize `activeGuardForwardOffset`. No guard implementation or
  expectation was changed as part of this task.
- Runtime checks used evaluated Animancer graphs in Edit Mode: invalid combo
  steps cannot enter playback; a real Taunt payload applies its status to an enemy
  both across separate evaluated frames and when one frame crosses Cast Point
  `0.4` and TauntApply `0.4001`. The graph must be evaluated once at zero delta
  after creating the state so its initial time is applied before measuring frames.
  Full gameplay in Play Mode and a visual Inspector interaction pass remain
  unverified; the checks above exercise isolated fixtures and Inspector state data.
- Asset checks: all seven existing `Assets/Data/Combat/ComboSkills` roots passed
  `ValidateMelee`. Aires Skill 3 and a representative Combo root also passed the
  Editor validator, including their embedded ownership graphs. No skill assets
  were migrated or edited.

## Per-skill party command placement modes (2026-09-30)

- `SkillDefinition` exposes Placement Mode, No Target Placement, Target
  Distance and Player Distance under Gameplay > Party Command Placement.
  Existing assets retain Player Target / In Front Of Player / 3 m defaults.
  Player-relative modes ignore selected enemy handles, capture Player pose and
  forward, prefer a valid current pose, and otherwise use the existing fade/cast path.
- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**;
  `../BuildArtifacts/PartyPlacementModesBuild.log`. Unity compiled successfully.
  Serialized fields and defaults were inspected on the production Aires skill asset.
- Unity Test Runner Edit Mode: **37/37 passed**, job
  `84faf6f847034eb0ac37021e13ff19f9`. Added mode cases with/without selected enemies,
  both fallbacks, per-skill distance/facing, frozen aim after Player movement,
  in-region casts without fade, blocked ring alternatives and complete rejection.
  HUD Active/Ultimate and Helper-style explicit execution retain their existing
  cost/cleanup coverage with the new modes.
- Boss Rush Play Mode, using temporary skill copies and held AI/target selection:
  Aires Around Player warped to a 3 m radius, committed and jumped 3.348 m;
  Feno In Front Of Player warped 3 m forward and committed. Both released aim.
  The real Helper manager accepted an Around Player command at 2 m, committed,
  reported success and hid the Helper. Player had a selected enemy throughout;
  player-relative plans carried no enemy handle. Helper used a temporary copy of
  Feno's turret skill to validate summon placement independently of Milano's
  healing-recipient requirement. Evidence: `../BuildArtifacts/PartyPlacementModesLive.txt`.
- Runtime probes call execution APIs, not physical keys. They do not verify every
  payload/character combination. No production skill asset was reassigned to a new
  mode. Console retains existing AutodeskInteractive shadergraph load errors.

## Fade around player-commanded ally warps (2026-09-30)

- Field ally commands now wait for the existing visibility controller to fade out,
  warp while hidden, and fade in before starting the skill. In-range commands skip
  the transition; Helper summon appearance is unchanged. Pending commands reserve
  the member/placement, reject repeated requests, and restore visibility/ownership
  when the actor or target becomes invalid.
- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**;
  `../BuildArtifacts/PartyCommandFadeBuild.log`. Unity compiled successfully.
- Unity Test Runner Edit Mode: **25/25 passed**, job
  `cfadceea4ad44c02b53d1fb014a84ec4`. Both HUD columns and both skill kinds verify
  departure/arrival ordering, no skill charge before arrival, and repeat rejection.
  Coverage also includes target loss during either fade, disable cleanup, in-range
  casts without fades, and preserving the Helper's ongoing summon appearance.
- Live `RectorDefensiveParry` Play Mode used the real HUD column 2 method with Aires
  and a captured enemy target. Frame samples showed dither increasing to 1 at the
  original pose, relocation while hidden, then dither decreasing to 0. The actual
  cast started at **0.362 s**, after arrival completed; the skill committed, jumped
  **3.314 m**, and released its aim override. Existing scene controls held AI still;
  target selection was temporarily held and restored. Play Mode was stopped after
  the probe, returning to the initial Editor mode without saving scene changes.
  Evidence: `../BuildArtifacts/PartyCommandFadeLive.txt` and `PartyFade-*.png` in
  the same directory. The before/fade-out/hidden-arrival/fade-in captures were
  visually inspected. Physical keyboard presses and every character model were
  not exercised by this probe.
- Console retains existing AutodeskInteractive shadergraph/import warnings and
  fixture warnings from models without VFX; the live Aires model has Dither enabled.

## Keep an in-range ally at its current position (2026-09-29)

- Active player-directed casters first validate their current pose. They keep
  exact XYZ and only turn when the sampled placement point reaches the target
  without overshoot, the target line is clear, and body/trajectory/NavMesh/
  reservation checks pass. Otherwise the existing warp search runs. No-target
  commands and inactive helper summons retain their existing placement behavior.
- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**;
  `../BuildArtifacts/PartyCommandInRangeBuild.log`. Unity compiled successfully.
- Unity Test Runner Edit Mode: **21/21 passed**, job
  `64edc2d0c0354e00b28aefd6742a335b`. New cases cover exact position retention
  including Y and cast facing, out-of-range warp, a wall blocking the target,
  and an inactive helper near the target still using summon placement.
- Shared placement and Combo regression fixtures: **28/28 passed** through
  direct Editor fixture invocation. The first invocation encountered the loaded
  Rector test scene's floor in two origin-based cases. Temporarily disabling
  pre-existing scene colliders during the fixtures removed that interference;
  every collider was restored in `finally`. Report:
  `../BuildArtifacts/InRangePlacementRegression.txt`.
- Live `RectorDefensiveParry` probe: Aires used the real HUD column 3 route from
  a pose within its sampled skill reach. Immediate position displacement was
  **0 m**, the skill committed, root Y rose **3.316 m**, and aim cleanup completed.
  AI and target selection were held stable for the probe and restored afterward.
  Evidence: `../BuildArtifacts/PartyCommandInRangeLive.txt`. This exercises the
  HUD method directly; physical keyboard input and every skill are not covered.

## Aires jump on player-directed commands (2026-09-29)

- Directed slot and explicit-skill requests incorrectly forced planar root motion,
  which zeroed the animation's Y delta. Both paths now preserve authored vertical
  movement. Placement uses the full sampled trajectory and aligns only XZ at the
  contact point, leaving the starting pose grounded.
- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**;
  `../BuildArtifacts/PartyCommandJumpBuild.log`. Unity compiled successfully;
  Console retains the existing AutodeskInteractive shadergraph load errors.
- Unity Test Runner Edit Mode: **17/17 passed**, job
  `a79e1c50d1f246d1a5517d451bf81ebf`. Two new real Animancer graph checks verify
  directed battle-slot and explicit-skill requests start with active root motion
  and `PlanarOnly == false`. First run timed out before initialization; retry passed.
- Live Boss Rush probe called the column 2 HUD path with production Aires skill
  and a committed boss target. Sampled jump peak was 3.129 m. Runtime actor Y
  rose from 0.063 to 3.398 m (3.336 m rise), then landed at Y 0.048. The cast
  committed and its aim override cleared. Evidence:
  `../BuildArtifacts/PartyCommandJumpY.txt`. Probe froze AI for repeatability;
  temporary state was discarded on leaving Play Mode. Other clips and physical
  keyboard input were not exercised by this jump probe.

## Party HUD keys 2/3 use directed placement (2026-09-29)

- Root cause of the remaining live report: keyboard tap/hold calls
  `PartyHudPresenter.Cast`, which still called `TryStartCastSlot` directly.
  The earlier PartyCommandController probes did not cover this HUD route.
  Both HUD ally columns now use directed placement and retain the selected
  Active/Ultimate slot, charges and costs (`useCommandSkill: false`).
- The same scene exposed stationary Feno placement inside the boss's larger
  body at the default 1.5 m stand-off. Placement now includes target/caster body
  clearance. The targeted HUD command subsequently warped Feno from
  (-28.25, 0.03, -0.62) to (-3.49, -0.21, 0.75) and committed its cast.
- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**;
  `../BuildArtifacts/PartyHudWarpBuild.log`. Unity compiled without C# errors.
- Unity Test Runner: **15/15 passed**, job
  `da561e0fc3ea4350a8c6cfcde3a44ccd`. Four new tests call the actual HUD
  `Cast` entry point for both columns and both skill kinds, with/without a target,
  and assert movement, selected-slot cooldown and aim cleanup. Another new
  test verifies clearance around a large target for a stationary skill.
- In the user's paused Boss Rush scene, the HUD column 3 call warped Feno
  9.77 m and started its turret skill. Aires initially had 1.58 seconds of
  cooldown remaining. After resuming, column 2 warped Aires and committed
  its skill. Both managers reported commit events. This was a direct HUD call,
  not a physical keyboard press. Evidence: `../BuildArtifacts/PartyHudKeysLive.txt`.
- Existing `PartyHudTests` direct invocation: **8/9 passed**. The unchanged
  prefab-structure assertion expects the authored combo root to be inactive,
  but the current prefab stores it active. Runtime binding still hides absent
  offers and that test passes. No prefab was modified for this fix.
  Report: `../BuildArtifacts/PartyHudRegression.txt`.

## Party command live placement correction (2026-09-29)

- Reproduced failed placement in Play Mode using the production Boss Rush room
  and Aires. The 5 cm NavMesh search rejected valid starts at actor-root height;
  the animated position capsule also penetrated the floor by roughly 1–2 cm.
  Commands now ground their starts within 1 m and use the locomotion controller
  footprint when available. Untargeted lunges start ahead of the Player instead
  of subtracting the clip's travel and appearing behind the Player.
- Final `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**; log:
  `../BuildArtifacts/PartyCommandGroundingBuild.log`. Unity compiled successfully.
  Console still contains the existing URP AutodeskInteractive shadergraph load errors.
- Unity Test Runner Edit Mode: **10/10 passed**, job
  `2836d2f207bc420fb75c54de5802aa6d`. Includes below-surface actor roots and a
  nested animated collider extending below the floor, with and without a target.
  The first request timed out before initialization; the retry ran all tests.
- Live Play Mode exercised `PartyCommandController.TryExecutePartyCommand`
  with production actors, animations and payloads. AI was held still, party
  actors protected, and the Player's target captured explicitly for repeatability.
  Command definitions were changed only in memory for these probes.
  Aires warped and committed `Aires_Skill_1` against the boss, reducing HP from
  100,000 to 99,667.19. Without a target, Aires started 2.999995 m ahead of the
  Player and committed its skill. Blocked or unsupported poses were rejected.
- Helper explicit commands warped with a target and without one. A runtime-only
  Feno turret skill assignment also exercised the Helper Command Slot path.
  The untargeted turret command committed successfully, hid the helper and
  cleared its aim override. Evidence: `../BuildArtifacts/PartyCommandLiveRuntime.txt`.
- Configuration limitation: the current `ChaDef.Milano` helper has no configured
  manual command entry. `Milano.Skill_3` is targeted healing delivery: it committed
  with a recipient but rejected release without one. The point-target warp does
  not change payload recipient rules. Production skill/character assets were not
  changed to fill this slot. Keyboard/UI input and every character/skill combination
  were not covered by these runtime probes.

## Player-directed party skill placement (2026-09-29)

- `CheckAssemblyBuild.ps1`: **0 errors, 93 warnings**. Log:
  `../BuildArtifacts/PartyCommandSkillBuild.log`. Unity also compiled the new
  runtime and dedicated test assembly successfully. Console reported unrelated
  URP AutodeskInteractive shadergraph load messages during refresh.
- Unity Test Runner, Edit Mode: `PartyCommands.Tests` **8/8 passed**. Covers a
  solid floor, Player-forward fallback, captured target and authored stand-off,
  changed selection, recycled target, blocked/off-NavMesh placement, competing
  aim ownership, one immediate payload execution and cooldown rejection.
  The same final fixture also passed direct invocation; report:
  `../BuildArtifacts/PartyCommandSkillTests.txt`.
- Existing `HelperBaseStatsLoadoutSmokeTests`, `SkillCastTransactionSmokeTests`
  and `PartyFollowUpPlacementTests`: **52/52 passed** through direct Editor fixture
  invocation with setup/teardown. Their Test Runner requests timed out before
  starting; these 52 results are not Test Runner results. Report:
  `../BuildArtifacts/PartyCommandRegression.txt`.
- Inspected Stryker/Helper prefab reference layouts through Unity: the field
  member lives under `ChianSystem`, so the command passes that resolved member
  explicitly. An additional immediate-cast check with a nested field member
  verified placement, successful execution, released reservation and cleared aim.
- Initial targeting-fixture failures were missing Edit Mode lifecycle setup.
  Adding a real floor also exposed conservative fallback-footprint ground
  overlap; the command now uses an above-ground fallback body without extra
  broad-phase padding. The final grounded fixture passes all eight checks.
- Live Play Mode animation, root-motion contact, Helper appear/disappear and
  production damage remain unverified: the checks above run in Edit Mode and
  use an immediate probe payload for execution, not a production animated cast.

Use this document for local C# validation. These rules are project policy.

## Multiple Parry Windows (2026-09-20)

- Added optional ordered windows, step bindings and per-window Interrupt Skill /
  Continue Skill outcomes. Legacy profiles keep their original single window.
- Editor checks passed **42/42**: 4 new window/damage/step-suppression checks,
  14 timeline draft/save/Undo/ownership checks, and 24 existing Parry checks.
  Report: `../BuildArtifacts/BlockWindowsEditorTests.txt`.
- `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings**, in
  `../BuildArtifacts/BlockWindowsBuild.log`.
- Play Mode probes use a cloned Rector Skill/profile, restore guard settings in
  finally, and reposition Rector on NavMesh between attack opportunities to model
  a second incoming attack. They do not redesign or persist Rector's original
  one-way charge. Initial fixture failures included movement below NavMesh and
  waiting real time without allowing enough gameplay frames; the initial report
  is retained as `BlockWindowsPlayProbe.Initial.txt`.
- Final instrumented Play Mode probes passed twice consecutively: first-window
  Continue keeps the same request and restores root motion without enemy knockback;
  second-window Interrupt produces the second success and one knockback. Commit
  and release occur once. Missing the first window preserves the damage already
  taken and still permits a successful second-window block without later HP loss.
  Report: `../BuildArtifacts/BlockWindowsPlayProbe.txt`; reproducible probe code:
  `../BuildArtifacts/BlockWindowsPlayProbe.cs.txt` (run only in the test scene).
- An earlier run under severe Editor stalls aborted an accepted approach on skill
  playback termination. The diagnostic reruns passed with 0.333 s frame deltas;
  this is not a guarantee that an approach survives external interruption or clip
  completion. No success is awarded on abort. Broader frame-rate soak testing and
  the full GameSetup -> Basement -> BossRush route remain unverified this round.
- Exited Play Mode and confirmed the original `GameSetup` scene was restored with
  18 roots and its pre-existing unsaved state. No scene save was performed.

## Defensive Parry ready sound (2026-09-19)

- Added optional `GuardSetting.readyCue`; `DefensiveParryReadyCue` plays it when
  the actionable on-screen flare appears and stamps caster/request/life to avoid
  repeated playback while the same selected attack remains active. Dim and
  offscreen signals do not announce readiness.
- Created `ParryOpen.asset` through the Editor API using
  `RB_Project_BlockOpen_SFX.mp3`, global 2D, Sfx category, non-looping. Confirmed
  the saved reference and preserved the current 0.22 s approach and impact cue.
- `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings** in
  `../BuildArtifacts/DefensiveBlockReadyAudioBuild.log`; scoped diff check passed.
- No runtime audio result is claimed: the regression scene switch was skipped
  because GameSetup was dirty. Brief Play Mode entry was stopped; returned to
  GameSetup in Edit Mode without saving or replacing the dirty scene.

## Defensive Parry timed approach prototype (2026-09-18)

- Before implementation, committed the existing immediate-contact Parry work as
  `5bc78176` (`Checkpoint immediate defensive block before timed approach`).
  Unrelated material, package, prefab and save changes were excluded.
- Added the timed approach implementation and `ValidateTimedApproach` in the test
  harness. The authored C# defaults are 0.5 s and a 1.6 m attacker stand-off. A zero
  duration selects the previous physical flow and its existing validation suite.
- `CheckAssemblyBuild.ps1` passed with **0 errors, 80 warnings** on the final source:
  `../BuildArtifacts/DefensiveBlockTimedApproachBuild.log`. `git diff --check` passed.
- Unity recovered from its earlier ILPP stall without restarting the Editor. The
  new assembly loaded, and GuardSetting/RectorCharge were explicitly saved through
  the Editor API with 0.5/1.6. No scene or third-party package was changed for this.
- Editor smoke/contact-order/grounding checks passed **24/24**.
- The initial Play Mode run reported 12 endpoint failures while all impacts,
  animation progression, single cost/release, HP and other 25 cases passed. A
  focused probe confirmed zero endpoint error inside the Impact callback: the
  test had sampled on the next coroutine tick, after knockback displacement.
  Corrected the test to sample in that callback and retained the initial report as
  `../BuildArtifacts/DefensiveBlockTimedApproachValidation.Initial.txt`.
- The corrected Play Mode suite passed **37/37**, recorded in
  `../BuildArtifacts/DefensiveBlockTimedApproachValidation.txt`. At 4/6/8 m, early
  and late inputs produced one impact after 0.494–0.543 real seconds for the 0.5 s
  setting and 1.022–1.079 seconds for 1 s. Animation advanced without root motion,
  endpoint checks passed, costs/releases occurred once, and both actors kept HP.
  Player fallback, no-Parry damage, late rejection, ten interruption/reset cases,
  a new obstacle, pause/world slow, unrelated damage and 15 FPS also passed.
- Inspected Game View at mid-approach and Impact: Aires is ahead of Player in
  Loop, then Impact/VFX and Rector knockback activate once with HP 1250/1250.
  Captures: `../Temp/DefensiveBlockValidation/TimedApproachMid.png` and
  `../Temp/DefensiveBlockValidation/TimedApproachImpact.png`.
- After the visual trial, verified reaction, reservation and camera all released;
  returned to Edit Mode in the original clean regression scene without saving it.
- Existing Opsive/Burst BC1055 errors remain in the Editor; this scene pauses automatic AI,
  so its results do not establish that the full GameSetup/Basement/BossRush route
  or unrestricted enemy AI is validated.

## Defensive Parry immediate-contact restoration (2026-09-18)

- Removed the rejected minimum-impact-delay experiment and restored synchronous
  contact → stop hitboxes/playback → knockback/Impact/HitLag/VFX. Begin can skip
  Loop on contact again. No attacker Contact animation or extra movement scope
  remains, and GuardSetting no longer exposes the experiment's delay field.
- Preserved grounded guard clips, landing support validation, camera/fades, Player
  fallback and the rule rejecting guard after Player has already been hit.
  Rector preparation remains disabled (`windupSeconds = 0`).
- Editor smoke/contact-order/grounding checks passed **24/24**.
- Rollback Play Mode regression passed Player fallback **11/11**, contact ordering
  **3/3**, and continuous motion/normal damage without Parry. The first 4 m Begin
  trial missed; a focused rerun passed all three Begin/arrival checks and early
  commands at 4/6/8 m (impact 0.283–0.293 real seconds, one success, no HP loss).
  Preserve the initial failure as evidence rather than treating it as a passing run.
  Reports: `../BuildArtifacts/DefensiveBlockRevertDelayValidation.txt` and
  `DefensiveBlockRevertDelayContactRecheck.txt`.
- Final `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings** in
  `../BuildArtifacts/DefensiveBlockRevertDelayBuild.log`. Returned to Edit Mode in
  the original clean regression scene; no scene save was needed.

## Defensive Parry minimum impact interval experiment — reverted (2026-09-18)

The user rejected the feel of this experiment. Runtime now resolves actual guard
contact immediately again. The minimum-delay setting, attacker Contact phase,
movement scope and experiment-only tests were removed. Rector windup stays zero.
The results below describe the reverted experiment, not current behavior.

- `GuardSetting.minimumImpactDelaySeconds = 0.5` measures accepted input to reaction
  in the defender's actor clock. Early real contact stops the matching hitboxes and
  skill motion, then reuses the charge clip as moving Parry Contact presentation.
  `RectorCharge.windupSeconds` remains zero. No new animation asset was introduced.
- Initial Play Mode checks passed **18/18**: 0.5/1 s settings at 4/6/8 m, stationary
  root with advancing clip pose, no premature reaction/HP loss, nine contact cleanup
  cases, owner-token preservation, pause/World Slow, unrelated damage, miss and
  15 fps. Measured reactions were 0.534–0.537 s and 1.014–1.028 s after acceptance.
  Evidence: `../BuildArtifacts/DefensiveBlockContactDelayValidation.txt`.
- Final focused checks passed **23/23**: 19 contact-delay checks (adding immediate
  reaction when contact arrives after the minimum), three Begin/arrival checks and
  continuous charge/normal damage without Parry. Begin checks extend only a cloned
  guard clip timing so reaction still occurs during Begin despite the minimum delay.
  Evidence: `DefensiveBlockContactDelayFinalValidation.txt` in the same folder.
- Player fallback and contact-order regression passed **14/14**, including 1.501 m
  Player recoil and rejection when Player was damaged before guard contact.
  Evidence: `DefensiveBlockContactDelayRegression.txt` in the same folder.
- Editor smoke/contact-order/grounding checks passed **24/24**.
  `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings**;
  `DefensiveBlockContactDelayFinalBuild.log` records the final source validation.
- Two Play Mode frames 0.15 s apart show different Rector charge poses against the
  same guard position, with no knockback or HP loss while Contact is pending:
  `Temp/DefensiveBlockValidation/ContactDelayA.png` and `ContactDelayB.png`.
  The preview used a temporary 1 s delay; it was restored to 0.5 s afterwards.
  Returned to Edit Mode in `RectorDefensiveParry.unity` without saving the scene.
- Tests use the regression scene's paused automatic AI. Existing Opsive Burst
  BC1055 errors remain; this is not a new GameSetup → Basement → BossRush validation.

## Defensive Parry charge timing investigation (2026-09-18)

- Follow-up: the user rejected holding the skill animation because it breaks
  continuity. Production `RectorCharge.windupSeconds` is now **0**, and the authoring
  tool no longer initializes new profiles to 0.4. The hold implementation remains
  optional; the 0.4 s results below are historical and do not describe current behavior.
  That revision restored continuous skill playback and the original contact timing;
  the subsequent minimum-impact experiment was also reverted as recorded above.
  Follow-up Play Mode checks **2/2 passed**: zero-windup movement/normal damage,
  and one successful Parry without Player/Ally HP loss. C# validation passed with
  **0 errors, 80 warnings**. Evidence: `DefensiveBlockContinuousValidation.txt`
  and `DefensiveBlockContinuousBuild.log` in `../BuildArtifacts`. Returned to Edit Mode.
- Early 8 m input intercepted step 0 at about 0.27 real seconds. The recorded
  hitbox swept into the guard at that point; it was not an artificial success timer.
  `Rector_Skill_1` root translation starts at the beginning of the clip, so the
  earlier hypothesis that step 0 was only a harmless preparation phase was incorrect.
- A temporary runtime copy of `RectorCharge` allowing only step 1 failed at both
  4 m and 8 m: zero successful blocks, Player HP loss 99.18, Ally HP loss 148.77.
  Step 0 still dealt damage before the newly restricted interception opportunity.
  The original skill profile and steps 0/1 were restored; the experimental copy
  was destroyed. No timing change was saved to production assets.
- Adding actual Rector windup would change the skill even without Parry; delaying
  only the impact presentation would instead require stopping the confirmed charge
  at contact. The user selected a 0.4 s preparation before Rector actually charges.
  `RectorCharge.windupSeconds` now controls this caster-owned preparation through
  the existing AnimDriver hold API; interception still uses both charge steps.
- Evidence: `../BuildArtifacts/BlockChargeTimingBefore.txt` and
  `BlockSecondStepTrial.txt` record the initial experiment.
- Final implementation: **12/12** windup Play Mode checks passed. Early and late
  commands at 4/6/8 m kept Rector stationary and payload unreleased during preparation,
  then intercepted once with no HP loss. Measured impact times were 0.59–0.71 s
  after skill start at the test frame rate. Without Parry, the delayed charge still
  dealt normal damage. Global pause, World Slow and actor exemption behaved correctly;
  reset/disable/death during preparation cleared the hold and defender reservation.
- Player fallback regression **11/11**, editor smoke/grounding checks **24/24**.
  `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings**. Reports:
  `DefensiveBlockWindupValidation.txt`, `DefensiveBlockWindupFallback.txt`,
  `DefensiveBlockWindupBuild.log` and the intermediate `BlockChargeWindupAfter.txt`.
  Initial first-cast probe failures during scene startup were not counted as passing;
  the durable suite waits for initial party presentation before beginning trials.
- Visually checked the ready flare while `IsPreparingCharge` and `IsReady` were true
  and Rector remained at its starting position: `Temp/DefensiveBlockValidation/RectorWindupCue.png`.
  Cleared preview pause and returned to Edit Mode in the original test scene without saving it.

## Defensive Parry airborne guard pose (2026-09-18)

- Reproduced in `RectorDefensiveParry`: actor root stayed at Y 0.083 while Begin
  raised both feet and Loop held the lower toe near Y 0.51. Sampling `Aires_Parry`
  confirmed its old 0.00-to-0.35 interval includes the jump, not a grounded guard.
- Added `beginStartNormalized` and authored only `AiresParryAnimation.asset` through
  the Editor API: Begin now samples 0.55-to-0.65, Loop holds 0.65. No source FBX,
  impact clip, GuardSetting values or scene were saved/changed.
- Also reproduced acceptance over a disabled physical floor with stale NavMesh.
  The Parry placement validator now requires nearby solid world support before
  acceptance and before committing the warp. Real-scene probes passed both missing
  floor rejection and cancellation/reservation cleanup when the floor disappeared
  during fade-out. Temporary floor collider changes were restored.
- Play Mode 4/6/8 m companion trials passed: lower toe stayed at or below Y 0.132
  during arrived Begin/Loop, one successful impact, no Player/Ally HP loss, cleanup.
- Player fallback regression passed **11/11** with the shared clip interval, including
  1.501 m recoil and wall/cleanup cases. Visually inspected the grounded Loop in
  `Temp/DefensiveBlockValidation/GroundedBlockLoop.png`. Returned the Editor to the
  original Play Mode test scene, unpaused with a fresh 8 m trial; no scene save.
- `DefensiveParryGroundingTests.Run()` passed its two regression tests (sampled
  clip interval and nearby-solid-floor requirements); existing smoke checks 22/22
  passed. `CheckAssemblyBuild.ps1`: **0 errors, 104 warnings**.
- Console still reports Burst BC1055 from Opsive Behavior Designer's
  `BeforeTraversalCore.Reevaluate`; no package files were changed. The paused-AI
  Parry harness passed, but this does not validate automatic AI traversal or the
  full production scene route.
- Evidence: `../BuildArtifacts/BlockFeetBefore.txt`, `BlockClipSamples.txt`,
  `BlockUnsupportedBefore.txt`, `BlockGroundAfter.txt`, `BlockGroundInvalidation.txt`
  `BlockGroundFallbackRegression.txt` and `DefensiveBlockGroundingBuild.log`.

## Player Defensive Parry fallback and telegraph (2026-09-17)

- Follow-up: removed the Space key label and its runtime overlay Canvas. Readiness
  now uses only the existing bright/dim flare; Parry input is unchanged. C# validation
  passed with **0 errors, 80 warnings** (`DefensiveBlockRemovePromptBuild.log`).
  Play Mode was not rerun for this presentation removal; the prompt screenshots below
  describe the earlier version.
- `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings**. Existing production/contact
  smoke checks passed **22/22** after generalizing the guard receiver.
- Final self-guard Play Mode checks: **11/11 passed**, including 4/6/8 m, zero HP
  loss, Rector knockback, measured Player recoil **1.501 m**, wall-limited recoil,
  unavailable-receiver telegraph, timeout/disable/down/death/control-loss cleanup,
  preservation of another owner's control token, and rejection after prior damage.
- The first recoil probe exposed zero movement despite successful interception.
  Self recoil now uses the locomotion CharacterController footprint and moves
  through `CharacterController.Move`, avoiding the animated capsule's floor overlap
  and the vertical motor overwriting raw Transform displacement. The final tests
  explicitly assert both distance on clear ground and collision stopping.
- Additional Roma/Feno and companion integration checks: **23/25 passed**. Both
  Player models played Impact with zero damage and one successful interception.
  Companion priority, Player fallback for reserved/unsupported companions, Begin
  impact, previous-hit rejection and shared cleanup passed. The same two previously
  recorded clock checks still failed (0.7 s exempt reaction deadline with 0.5 s
  HitLag, and standalone Player knockback travel); they were not changed in this task.
- Visually inspected ready and unavailable telegraphs: the ready prompt uses an
  opaque dark panel for contrast; unavailable attacks retain the dim flare without
  a Space prompt. Captured Roma/Feno self impact with the reused prototype clips.
  Those clips and the shared close camera remain prototypes, not new per-character
  animation authoring. No full Basement-to-Boss-Rush route was rerun.
- Authored only the Player prefab binding through Unity's prefab API, reusing
  GuardSetting. No settings asset or scene was saved; Play Mode roster overrides
  and preview pause/control tokens were restored.

Evidence in `../BuildArtifacts/`: `DefensiveBlockPlayerFallbackBuild.log`,
`DefensiveBlockPlayerFallbackPlayMode.txt`, `DefensiveBlockFallbackRegression.txt`,
`DefensiveBlockPlayerFallbackRecoilFinal.txt`, `BlockReadyPrompt.png`,
`BlockUnavailableTelegraph.png`, `RomaSelfGuard.png`, and `FenoSelfGuard.png`.

## Defensive Parry contact ordering (2026-09-17)

- `CheckAssemblyBuild.ps1`: **0 errors, 80 warnings**. Unity compilation and the
  existing 17 smoke checks passed; **5 contact-order smoke tests** passed after
  adding relative swept contact fractions, initial-overlap precedence and
  execution/request/caster-life/victim-life isolation.
- Final production-fixture Play Mode run: **48/51 passed**. All new contact-order
  cases passed: Player damaged before command, damage during departure, and Player
  moving ahead of an arrived guard. Commands cannot retroactively cancel damage
  or produce a later successful Parry. Range 4/6/8, Begin impact, 15 FPS, no-block
  damage, request isolation and the wall test also passed.
- The first implementation conservatively rejected every initial-overlap tie and
  failed 4 m/Begin-4 m. The final rule lets a ready guard ahead of Player catch a
  wide hitbox on activation; an earlier applied hit always vetoes it. Both cases
  passed in the final run.
- Three existing checks did not pass in the final aggregate run: camera return
  after ControlLoss during Impact, exempt reaction completion at 0.7 s, and Player
  knockback travelling over 0.9 m. Focused telemetry confirmed camera return in
  0.474 s with its reservation released. With the authored 0.5 s HitLag, exempt
  Rector knockback ended by 0.846 s and guard Exit by 0.956 s while World Slow stayed
  at 0.25; the fixed 0.7 s expectation is too short for these settings. The Player
  probe stopped by 0.106 s after only 0.079 m, with timeScale=1 and World Slow=0.1;
  its early stop remains unisolated and is not claimed as passing clock coverage.
- Ran the fixture through a runtime-only scene load from GameSetup, preserving
  its unsaved Edit Mode state. No scene or settings asset was saved. This is not a
  repeat of the full Basement-to-Boss-Rush acceptance route below.

Evidence in `../BuildArtifacts/`: `DefensiveBlockContactOrderBuild.log`,
`DefensiveBlockContactOrderPlayMode.txt` (first run),
`DefensiveBlockContactOrderPlayModeFinal.txt`, `DefensiveBlockContactClockProbe.txt`,
and `DefensiveBlockContactReactionProbe.txt`.

## StateHub control and reload regression tests

Run `StateHubControlTests` in the `StateHub.Tests` Edit Mode assembly after
changing StateHub shooting admission, reload interruption, or control tokens.
The fixture checks token acquisition/release before Awake, retained locks after
initialization, explicit fire interrupting a configured reload, rejection without
loaded ammo or interruption permission, other shooting restrictions, held-fire
resumption after autoload, and a reload whose StateHub snapshot has not caught up.
It uses isolated actors and controlled reload state; live reload animation, audio,
projectile delivery, and input timing still need a Play Mode check.

Validation on 2026-09-30: the canonical assembly check passed with 0 errors and
93 warnings. Unity compiled the gameplay and test assembly without C# errors.
The Test Runner job `563c165e92fb4d6bae5252b2e53c83b9` timed out before starting;
all 14 fixture cases then passed by direct Editor invocation with setup/teardown.
Those are assertion results, not a successful Test Runner or Play Mode run.

## Canonical Command

Validate default `Assembly-CSharp` sources through:

```powershell
powershell -ExecutionPolicy Bypass -File 'P:\Game_RB_Project\RB_Project\Assets\Scripts\CheckAssemblyBuild.ps1'
```

`BuildAssembly.ps1` in the Unity project root is an allowed wrapper that calls
the same script and forwards the optional `-ArtifactRoot` parameter. Run it
from that directory, for example:

```powershell
powershell -ExecutionPolicy Bypass -File .\BuildAssembly.ps1
```

The script checks default-assembly sources only. For changed Editor, asmdef,
or first-pass sources, also let Unity compile and inspect the Console. Report
compilation, automated tests, and runtime checks separately, including checks
that could not run and why. Compilation alone does not validate runtime behavior
or prefab references.

Do not run `dotnet build` directly against Unity `.csproj` files for gameplay
validation.

## Build Artifact Rule

Do not run any build command that contains either of these paths:

- `Assets\Scripts\_buildbin`
- `Assets\Scripts\_buildobj`

Build artifacts must stay outside `Assets` so Unity does not import generated
assemblies back into the project.

## What The Script Does

Preserve the following requirements when modifying the validation script.

`CheckAssemblyBuild.ps1` uses Unity-generated `Assembly-CSharp.csproj` for:

- references
- define symbols
- analyzers
- compiler settings
- project references

It then builds a temporary scanned project outside `Assets`. The scanned
project generates its `Compile` list from real source files under `Assets`.

The source scan is intentionally scoped:

- Include default-assembly `.cs` files under `Assets`.
- Exclude files under folders with `.asmdef`.
- Exclude `Editor` folders.
- Exclude Unity first-pass roots such as `Assets\Plugins`,
  `Assets\Standard Assets`, and `Assets\Pro Standard Assets`.
- Do not include `Packages/**/*.cs` directly.

Package and asmdef code should remain referenced through Unity-generated
project references or assemblies.

## When To Validate

Run the validation command after editing C# source when the change touches:

- gameplay behavior
- public or serialized APIs
- context reference resolution
- stat, passive, weapon, inventory, save, or AI flows
- shared interfaces or data contracts

Markdown-only documentation changes do not require C# validation.

## Helper proc and rig validation

Run **Tools > RB > Skills > Validate Active Skill Trees** after editing a Helper loadout. The pass
reports missing execution skills, missing stable slot/option ids, duplicate Helper proc ids, and
unresolvable proc variants. Run **Tools > RB > AI > Validate Helper Rig** after editing
`Assets/Prefab/Player/Ally_Helper.prefab`; it checks the context, skill progress, skill manager,
animation driver/brain, and their context bindings.

The EditMode smoke tests cover selected proc resolution, variant snapshot/upgrade-id replacement,
legacy character-progress migration (including mixed legacy/current entries without destructive
default overwrites), and idempotent reload. PlayMode coverage is still required for
animation wind-up switching, activation callbacks, party-health queueing, chain attack interruption,
room transitions, and cinematic holds.

## Player / Ally combat loadout validation

Run **Tools > RB > Validate Player Ally Skill Loadouts** after editing a Stryker
`CharacterStats` loadout. A migrated character must have exactly one configured
`Active` slot and one configured `Ultimate` slot. Passive slots are validated
separately and do not count as cast slots. The validator also reports legacy
slot semantics, duplicate stable IDs, missing skill assets, and Passive/cast
type mismatches.

`CharacterProgressMigrationTests` covers key remapping, paid-cost preservation,
idempotence, collision recovery, and the per-character clone marker.
`CombatLoadoutRunLockTests` covers snapshot stability and release between runs.
The project compilation check does not replace a PlayMode pass for Basement
selection, scene transition, respawn, Player/Ally role swap, party-command CP,
or HUD/input wiring.

## Failure Handling

If validation fails:

1. Fix source-code errors first.
2. Do not edit generated `.csproj` or `.sln` files unless the task explicitly
   requires it.
3. Do not move new classes into unrelated existing files just because Unity has
   not regenerated project files yet.
4. Keep new Unity classes in their intended `.cs` files.
5. If the generated `.csproj` is stale, refresh Unity/reimport/regenerate project
   files instead of changing file ownership.
## Basement Accessory screen (2026-10-09)

### Follow-up: item category colors

- **Solid-frame correction:** `iconFrameLighten=0.55` makes only `BG_Icon_Color`
  lighter than the dotted frame and arrow. Actual prefab checks covered five
  slots × three categories, correct solid-frame bindings, unchanged main accents,
  and white empty resets. `light-frame-build.log` reports 0 errors / 106 warnings;
  Unity compilation and PlayMode `OpenPickCancelEquipAndRestore` passed 1/1.
  No new production-scene screenshot was taken for this shade-only correction;
  `CategoryColors.png` below shows the previous equal-shade version.
- **Compilation:** default assembly check passed with 0 errors / 106 warnings;
  log: `../BuildArtifacts/BasementAccessory/category-colors-build.log`. Unity
  compilation completed successfully.
- **Automated:** existing `PrefabAndSceneBindingsAreComplete` passed 1/1.
  An additional Editor check instantiated the real prefab and verified all three
  category colors across all five slots (45 Image values), all 15 empty resets,
  and unchanged colors on every non-Color Image.
- **Runtime/visual:** GameSetup to Basement; bound temporary display-only item
  data for each category and verified all 15 runtime Image colors. Inspected
  `../BuildArtifacts/BasementAccessory/CategoryColors.png` with Overlay UI.
  Inventory/equipment assignments were not changed; original UI, save-file
  hashes and Editor play-start setting were restored afterward. The scene-load
  MCP request timed out, but loading completed and the runtime check succeeded.
- **Not repeated:** other aspect ratios and standalone player builds; this change
  only updates the existing Image colors and serialized references.

### Follow-up: other party members fade

- **Compilation:** `CheckAssemblyBuild.ps1` passed, 0 errors / 106 warnings;
  `../BuildArtifacts/BasementAccessory/ally-fade-build.log`. Unity runtime and
  Editor test fixture compilation passed.
- **Automated:** `BasementAccessoryPlayModeTests.OpenPickCancelEquipAndRestore`
  passed with additional checks for partial ally fade-out/in, unscaled timing,
  full-hide suppression, unchanged selected/shared materials, URP eye alpha,
  original material reference restoration and previously hidden renderers.
- **Production runtime:** GameSetup to Basement, all four selections showed
  intermediate fade-out and fade-in values. All live body/weapon materials used
  supported shaders; exact original material arrays were restored after every
  close. Save files were backed up/restored with matching hashes. Validation
  script: `../BuildArtifacts/BasementAccessoryAllyFadeQA.cs`.
- **Limits:** this run covers the current four-member party and its equipment,
  not every costume or future shader. No standalone player performance capture.

### Follow-up: smooth camera and synchronized reveal

- **Compilation:** `CheckAssemblyBuild.ps1` passed with 0 errors and 106 warnings;
  log: `../BuildArtifacts/BasementAccessory/blend-sync-build.log`. Unity compiled
  the runtime and updated Editor fixture successfully after correcting a test
  API reference. Production teardown exposed a destroyed-output-camera access;
  `EndAccessoryView` now guards it, and the final PlayMode run includes that
  destruction order and passes without new errors.
- **Automated tests:** EditMode 3/3 and PlayMode 1/1 passed. Expanded
  `OpenPickCancelEquipAndRestore` verifies hidden UI during early travel, fade
  overlapping the actual blend while timeScale is zero, constant physical
  projection mode through the midpoint, input locking, interrupted reveal,
  close/reopen, camera destruction before UI cleanup, and restoration of source
  lens/output mode/brain timing.
  This successful run supersedes the earlier stalled fade-only test attempt.
- **Production runtime:** GameSetup to Basement, all four PartySlots passed
  camera/fade overlap and close restoration checks. Samples in
  `../BuildArtifacts/BasementAccessory/blend-sync-runtime.csv` show alpha starting
  around 0.3 seconds and reaching one with the 0.8-second blend; gate-fitted FOV
  changes continuously through the midpoint. The first sample run includes a
  long sampling gap, so this is not a frame-time performance benchmark.
  Camera-only capture: `BlendSync-Final.png` in the same directory (the MCP camera
  capture excludes Overlay UI). Original save files were backed up and restored
  with matching hashes; Editor play-start settings were restored.
- **Not rechecked:** fresh motion captures at 16:10/21:9 and standalone player
  performance. The static composition checks below predate this timing change.

### Initial screen implementation

- **Compilation:** `Assets/Scripts/CheckAssemblyBuild.ps1` passed after the final
  runtime changes: 0 errors, 104 warnings (existing package/reference and source
  warnings). Unity compilation also completed without errors. Build output is
  outside Assets at `../BuildArtifacts/BasementAccessory/assembly-build.log`.
- **EditMode:** `BasementAccessoryTests` passed 3/3: all five slot assignments,
  replacement and explicit-empty persistence; unique-item and other-owner
  rejection; authored prefab/scene/button/camera/lens/blend bindings. Tests use
  an isolated save-slot number and restore any pre-existing test-slot files.
- **PlayMode:** `BasementAccessoryPlayModeTests.OpenPickCancelEquipAndRestore`
  passed 1/1. It exercises real UIEquipment item-click dispatch, selected-slot
  equip/unequip, picker cancellation, close/reopen, disable cleanup and exact
  restoration of previously enabled/disabled background canvases and selection.
- **Production runtime:** entered from GameSetup into Basement. Exercised Roma,
  Aires, Feno and Milano across all four PartySlots; all five icon hit regions
  resolved to the correct EventSystem target. Repeated opens were ignored;
  picker BACK preserved the main screen; final BACK restored controls and the
  output camera viewport. A real unused inventory accessory was selected in the
  picker, assigned to Milano, and survived `SaveManager.Load()`. Existing
  Equipment open/close still worked. Original save files were backed up and
  restored byte-for-byte after the run.
- **Visual checks:** inspected the five-card composition and picker in Game View
  at 1920×1080 and 1280×720. At 1280×800 the UI/camera share a 1280×720 rectangle
  starting at y=40; at 2560×1080 they share a 1920×1080 rectangle starting at x=320.
  Artwork scales uniformly, with black bars outside that rectangle. Verified
  Thai card text, bounded descriptions, empty cards and isolation of the selected
  member's renderers. Captures are outside Assets under
  `../BuildArtifacts/BasementAccessory/`.
- **Console:** no new runtime errors during the production acceptance route.
  An earlier MCP request timeout was a tooling error, not a game compilation error.
- **Not covered:** a standalone player build, hardware keyboard injection for
  Escape (the shared Back path was exercised), and exhaustive testing of every
  character costume/animation combination. No scene/character rendering changes
  beyond the Accessory presentation are asserted by these checks.

# Active Skill Tree validation

`SkillUpgradeTreeValidator` (`Assets/Scripts/Editor/ActiveSkill/SkillUpgradeTreeValidator.cs`)
checks `SkillUpgradeTreeDefinition` assets. Beyond blank/duplicate node ids, cost/level ranges,
unsupported `StatType` stat modifiers, prerequisite cycles, and node overlap, it also validates:

- `grantedUpgradeIds`: blank entries, duplicates within one node, and (when the tree has an
  owning `SkillDefinition`, resolved via an `AssetDatabase` scan for `upgradeTree`/
  `upgradeTreeOverride` references) ids that don't match anything the owning skill's payload
  declares through `CollectUpgradeIds`. The two directions carry different severities:
  a node granting an id nothing consumes is a **Warning** (the normal state while a tree is
  authored ahead of its payload), while an id the payload declares that no node grants is an
  **Error** (that feature is unreachable in game). A tree with no owning skill yet warns instead
  of erroring, since ids can't be cross-checked in that case.
- The same upgrade id granted by two different nodes is a Warning, because `HasUpgrade` is a set
  membership test and the second node costs a point without changing anything. It is suppressed
  when the two nodes are mutually exclusive — that is how a branch choice offers the same unlock
  down either path.
- `mutuallyExclusiveNodeIds`: blank entries, self-exclusion, missing node ids, a node that both
  requires and excludes the same node, and asymmetric pairs (node A excludes B but B does not
  exclude A back) — the last one is an Error because a one-way lock only misbehaves for players
  who unlock in a specific order.
- The "no gameplay effect" warning no longer fires for a node whose only effect is granting an
  upgrade id (it used to fire on every pure-behavior node once `grantedUpgradeIds` shipped).

Every issue carries a `NodeId` (`null` for tree-level issues). Issues that concern two nodes —
overlap, one-way exclusion, duplicate grants — are emitted once per node with node-specific
wording, so consumers never have to search the message text to work out who an issue belongs to.

Two entry points: `ActiveSkillTreeEditorWindow.ValidateTree()` (open tree, logs to console) and
the project-wide `Tools/RB/Skills/Validate Active Skill Trees` menu. The tree editor window
(`Tools > RB > Skills > Active Skill Tree Editor`) also shows validation issues inline: selecting
a node displays that node's issues as `HelpBox`es below its inspector fields, with a compact count
of remaining issues elsewhere in the tree. Each graph node additionally shows a status badge in its
title bar (`✓` clean, `!` warning, `✕` error) driven by the same `NodeId`. This inline pass is
cached and only recomputes when the tree or the selected node's data changes, so it does not re-run
every repaint.

`SkillUpgradeTreeValidator.cs` and `ActiveSkillTreeEditorWindow.cs` live under `Editor/`, so
`CheckAssemblyBuild.ps1` does not compile them. Verify changes to either file by opening Unity and
running the validate menu / editor window, not by trusting a green `CheckAssemblyBuild.ps1` run.

The tree editor's **Skill Steps** panel edits the owning skill's
`CompositeSkillPayloadDef.steps` directly (add/reorder/remove/`requiredUpgradeId` only; deep
payload fields still go through the skill Inspector). It is gated behind
`SkillUpgradeTreeValidator.FindOwningAssets` resolving to exactly one `SkillDefinition` owner
with an embedded composite root, and shares `SkillPayloadAssetUtility.CreateEmbeddedStepPayload` /
`RemoveEmbeddedStepPayload` with the skill's own inspector so a step never ends up unassigned or
orphaned. It tracks its own dirty/save state, separate from the tree asset's — closing the window
or switching trees prompts to save/discard skill step changes independently of tree changes. The
shared payload utility never calls global `AssetDatabase.SaveAssets()`; the invoking window owns
the save boundary, so editing skill steps does not persist unrelated dirty assets.

## Conditional status route regression checks

Conditional status applications live in `ConditionalStatusRoute` fields, and every editor consumer
resolves "who does this land on?" from `[SkillStatusRouteTarget]` via `SkillStatusRouteMetadata`.
`Tools/RB/Skills/Run Status Effect Authoring Smoke Tests` covers the regressions that matter here:

- Routes are discovered from the declaration alone — probe types the resolver has never heard of
  are found, including two routes with the same target on one owner (their route keys must stay
  distinct).
- A behavior-driven target is read from the owning instance, so a `HealAreaSkillPayloadDef` retargeted between
  `Self` and `Allies` moves its route with it.
- A route with no attribute, a target member that does not exist, or one of the wrong type is a
  **blocking** metadata error — never a silent fallback to `Self`.
- `Validate Active Skill Trees` reports those metadata failures as tree-level errors, and route
  resolution also blocks a field whose applications list is not present in its `SerializedObject`
  (for example, a private route field that forgot `[SerializeField]`).
- `UpgradeIdUsageScanner` labels the target from route metadata, so the tree's Gameplay Effects
  summary and the wizard's destination list cannot disagree.
- A recognized step's own bare gate (no sibling `spec`) can describe itself instead of falling back
  to `Enable <Step>`. `HealAreaSkillPayloadDef` is the first case: target mode, the `FinalSkillStats` channel
  behind Heal Power/Area Radius, and any unconditional status it applies. An unrecognized step type
  still falls back to `Enable <Step>` rather than guessing from its class name.
  `RequiredPathPreviewResolver` (`Assets/Scripts/Editor/ActiveSkill/RequiredPathPreviewResolver.cs`)
  backs the node inspector's **Required Path Preview**: it walks `requiredNodeIds` back to the tree
  root (cycle- and missing-id-safe), builds a `SkillUpgradeStatSnapshot` with the runtime formula,
  and calls `SkillInstance.GetFinalStats(null)` so the preview matches gameplay exactly for that one
  path — never labelled "Final", since an optional sibling node can still add more later. `Run
  Active Skill Core Smoke Tests` (see `Docs/SYSTEMS/SKILL_SYSTEM.md`) covers both the scanner
  summary and the resolver's chain aggregation, `mul: 0` zeroing, optional-node exclusion, and
  cycle/missing-prerequisite safety.

The one-off migration from the old per-type `conditionalApplications` schema ran through
`Tools/RB/Skills/Migrate Conditional Status Routes` (with a dry-run counterpart). It copied every
channel field-by-field — upgrade id, effect reference, stacks, modifier override and its list,
duration/tick damage/tick interval overrides and their enable flags — and both the tool and the
legacy fields were deleted once the entry counts matched. No `conditionalApplications` schema
remains in the project; a reappearance means an asset was restored from an old revision.

## Status effect scope validation

`StatusEffectScopeValidator` (`Assets/Scripts/Editor/ActiveSkill/StatusEffectScopeValidator.cs`)
is a separate pass from the tree validator, because the relationships it checks span the whole
project rather than one tree: a unique status leaking into a second skill is invisible from inside
either tree on its own. Run it from `Tools/RB/Skills/Validate Status Effect Scopes`.

- A `StatusEffectDef` with no `StatusScope.*` label is a **Warning** (legacy asset — still usable).
- A `StatusScope.Unique` status referenced by a skill that is not its `StatusOwner.<guid>` is an
  **Error**, as is a `StatusScope.Unique` status with no owner label at all.
- The same `effectId` on two `StatusEffectDef` assets is an **Error**.

Label integrity is checked for every `StatusEffectDef` asset, including statuses that are not
referenced yet, so an orphaned Unique-without-owner or unlabelled legacy asset cannot disappear
from the report merely because no skill uses it.

Usage is discovered by walking every `SkillDefinitionBase` asset *and its sub-assets* for object
references to `StatusEffectDef`, rather than by enumerating known payload fields — a new apply site
is picked up automatically instead of silently escaping the check.

The wizard's own validation (`ActiveSkillStatusEffectAuthoringService.Validate`) runs the same
scope rules plus: a missing owning skill on a shared tree, a blank gate id, a target with no route
in the skill, a destination whose step has been deleted, a duplicate
status + gate id + target + destination, a duplicate `effectId` on a status about to be created,
and a `Multiply` modifier at or below zero (warning). Scope-repair buttons only stage their action
in the request; `Apply` refuses to write while any error is present and performs no writes before
commit, which is what makes **Cancel** safe.

`Tools/RB/Skills/Run Status Effect Authoring Smoke Tests` exercises the flow end to end against
real assets in a temporary folder (`Assets/_StatusAuthoringSmokeTests`, deleted afterwards),
because the interesting cases — asset labels, embedded payload sub-assets, and writing to private
`conditionalApplications` lists — do not exist for in-memory `ScriptableObject`s.

All of these files live under `Editor/`, so `CheckAssemblyBuild.ps1` does not compile them. Verify
changes by running the two menu items above in Unity, not by trusting a green
`CheckAssemblyBuild.ps1` run.

`Tools/RB/Skills/Validate Embedded Payloads` validates a payload ownership graph, not a fixed
sub-asset count. A composite may own its embedded root plus one unique embedded payload per
`PayloadStep`. Null/nested/external/duplicate child references and embedded payloads that are not
reachable from the root are errors. Validation reports existing orphans without deleting them.
Replacing or removing a Composite root deletes its reachable embedded descendants children-first
with Undo support. The same validation pass reports a missing payload-required timeline marker
(for example `TauntApply` or hitbox start/end) as an authoring error; direct `SkillEffectStep`
implementations require no marker because they execute at the cast point.

`CompositeSkillPayloadEditorTests` covers valid multi-payload graphs, orphan/external/duplicate
ownership, recursive replacement/removal and Undo, scoped save behavior, Composite hitbox timeline
authoring, and missing required timeline events. Run it in EditMode after changing Composite
payload authoring or validation.

# Unified Authoring Validation

Node-centric ability authoring (`Assets/Scripts/Editor/ActiveSkill/AbilityAuthoring/`, see
`Docs/SYSTEMS/SKILL_SYSTEM.md` **Node-Centric Ability Authoring**) uses a 3-level severity model —
`PayloadAuthoringSeverity.Error`/`Warning`/`Info` — for descriptor and per-payload authoring issues,
distinct from `SkillUpgradeTreeValidator`'s existing 2-level `SkillUpgradeValidationSeverity`. Error
blocks Create and Save; Warning allows Save only after one explicit confirmation; Info is guidance
only. `NodeCentricPayloadValidator.Validate` bridges the two: an `Error` maps to `Error`, and both
`Warning` and `Info` map to `Warning` — the safe direction, since folding Info into Warning can only
ask for one extra confirmation, never hide something that should have blocked.

## What NodeCentricPayloadValidator checks

Everything here is *in addition to* `SkillUpgradeTreeValidator`'s existing tree/binding rules
(duplicate grants, an id nothing declares, a declared id no node grants — see **Active Skill Tree
validation** above), which already cover most of "every node-owned id resolves to exactly one step
usage." This file adds what that validator cannot see:

- **Registry health** — `PayloadDesignerDescriptorRegistry.GetDiagnostics()` (duplicate descriptors,
  a descriptor mapped to an invalid/abstract type or to `CompositeSkillPayloadDef`) surfaces as
  tree-level errors.
- **Per-payload authoring issues** — for every node-owned `PayloadStep` with a registered descriptor,
  `descriptor.CollectAuthoringIssues` runs and its result is attributed to the exact node that grants
  that step's id (resolved by scanning `grantedUpgradeIds`, not by whichever node happens to be
  selected in the editor).
- **Missing descriptor on a node-owned step** — a payload type with no registered descriptor cannot
  have been authored through the normal wizard; if one is found gated by a real id anyway (Advanced
  mode, or a hand-edited asset), it is a blocking Error.
- **Direct gameplay step** — any `SkillEffectStep` that is not a `PayloadStep` is a blocking Error.
  `PayloadStep` is the only supported orchestration type; a direct-gameplay step type fuses
  orchestration and behavior, which is no longer allowed (the retired `HealAreaStep` was the last
  one — see **Legacy migration** below).
- **Non-normalized granted id** — a Warning, not an Error, since a hand-edited or pre-generator id
  still works at runtime; `AbilityBindingIdGenerator.Normalize` defines the canonical form.
- **Always-active steps are never attributed to a node** — a blank-gated `PayloadStep` is not owned
  by any node (plan section 14.4); its own authoring issues are not surfaced by this validator today
  (no Advanced/skill-level "Always Active Skill Effects" panel exists yet). The Skill Inspector's own
  `SkillDefinition`/`CompositeSkillPayloadDef.CollectValidationIssues` still covers it separately.

## Save integration

`ActiveSkillTreeEditorWindow.ComputeUnifiedIssues` merges `SkillUpgradeTreeValidator.Validate` and
`NodeCentricPayloadValidator.Validate` into the one list used by `EnsureIssues` (node badges, inline
issue list), the **Validate** toolbar button, and — new — the **Save** toolbar button.
`ConfirmSaveAgainstValidationIssues` runs before every save: any Error shows a blocking "Cannot Save"
dialog listing them and aborts; any Warning (no Errors) shows one consolidated "Save With Warnings?"
confirmation; a clean tree saves without a prompt. Previously **Save** had no validation gate at all
— this closes that gap.

## Smoke tests

Each menu item is `Tools/RB/Skills/Run <Name> Smoke Tests`, follows the same real-temp-asset pattern
as the Status Effect Authoring smoke tests (own temp folder, deleted on completion, no
`AssetDatabase.SaveAssets()`), and lives under `Editor/`, so `CheckAssemblyBuild.ps1` does not
compile it — verify by running the menu item in Unity, not by trusting a green
`CheckAssemblyBuild.ps1` run:

- **Payload Descriptor** — registry discovery/diagnostics, safe defaults and summary/issue
  generation not throwing on a fresh incomplete draft, and a missing required reference always
  reporting at least one Error.
- **Node Ability Authoring Service** — single-to-composite conversion preserving the original
  payload object and its values, root-owned execution field transfer and child reset, Create's
  auto-convert path, stable-id binding and dedup, a validation-failing draft leaving no side
  effects, Edit committing in place, Duplicate producing a unique object/id, Remove's reference-
  safety guards, and Undo restoring an entire Create in one step.
- **Ability Wizard** — draft construction/safe-defaults for Create, draft population for Edit,
  cleanup on every exit path, and an end-to-end Commit, all driven through reflection since
  `OnGUI`/button clicks cannot be simulated headlessly.
- **Node Ability Cards** — card resolution against a real node/step/payload graph (found, skipped
  when orphaned, deduped), the Duplicate action, and resolution reflecting a removal done through
  the service. (Remove's own confirmation dialog cannot be driven headlessly; its underlying
  mutation is covered by the service test above.)
- **Unified Validation** — a clean ability reporting no issues, a missing required reference
  reported as an Error on the exact granting node, a non-normalized id as a Warning, an
  always-active step never attributed to a node, and the Save gate returning immediately on a
  clean tree (built against an isolated skill/tree, not a shared fixture another test in the same
  run may have deliberately made invalid — see the caution below).

**Caution:** any test that calls a method reachable from `ConfirmSaveAgainstValidationIssues` or
otherwise capable of popping a real `EditorUtility.DisplayDialog` must not run against a fixture a
different test in the same suite has left in an Error state, and must never be exercised through
automated tooling without a human able to dismiss the dialog — a stuck modal blocks the entire Unity
process, not just the test run.

## Legacy migration (completed, tooling removed)

The project's only direct-gameplay step, `HealAreaStep`, was migrated to `HealAreaSkillPayloadDef` +
`PayloadStep` in `Aires_Skill_3.asset` (the only asset that used it) through a one-time
Dry-Run/Apply migration tool, then the tool and the legacy type were both deleted — the same pattern
already used for the earlier Conditional Status Route migration (see **Conditional status route
regression checks** above). Before deletion, every one of these held:

- a project-wide Dry Run reported zero remaining `HealAreaStep` usages
- `Validate Embedded Payloads` and `Validate Active Skill Trees` both passed
- the Active Skill smoke tests passed
- the migrated skill validated cleanly (`SkillUpgradeTreeValidator`: 0 errors;
  `NodeCentricPayloadValidator`: 0 issues; `CompositeSkillPayloadDef.CollectValidationIssues`: 0
  issues) and reloaded from disk with no missing-type warning
- a project-wide text search for `class: HealAreaStep` across `Assets/Data` returned nothing

A `HealAreaStep` reference reappearing in any asset means it was restored from an old revision, not
that migration is still in progress — there is nothing left to migrate, and the type no longer
exists to deserialize into.

# Character animation validation

`CharacterAnimBrainSmokeTests`
(`Assets/Scripts/Editor/Animator/CharacterAnimBrainSmokeTests.cs`) is the
EditMode safety net for `CharacterAnimBrain` playback lifecycle and command
admission. Run it before and after any change to the Brain, its partial state
files, or `CharacterAnimDriver`.

It builds a real Animancer graph — the graph does initialise outside Play Mode —
but **the graph never advances time**. Every assertion is therefore driven by a
cast point of `0` (which the chain poll satisfies on the first tick) or by
invoking the state's own end-of-clip callback the way Animancer would. Coverage:

- skill / utility / chain-cutscene / chain-skill lifecycles and their signal order
- exactly one terminal per request, and none for a caller-requested cancel
- a completion handler starting the next chain in the same frame
- chain playback rejecting every external animation command
- root-motion policy flags for skill playback
- stage intro and hard status handing `applyRootMotion` back on exit
- animator/profile rebind interrupting active playback exactly once
- missing clip / missing profile failing safely with no events
- teardown not replaying terminal events
- the binding fast path: a steady-state tick not re-resolving the hierarchy,
  `InvalidateAnimationBinding()` forcing exactly one full resolve, and an
  Animator or `baseStats.animProfile` swap rebinding on its own
- session lifecycle: two teardown paths racing one request still emitting a
  single terminal, a request never seeing both `Completed` and `Interrupted`, and
  a completed chain being delivered every beat it skipped before its terminal
- root motion: one coherent published policy, the façade never disagreeing with
  it, the policy clearing when playback ends or the Brain is disabled, adapters
  receiving the current policy on registration, and a registered adapter taking
  `Animator.applyRootMotion` over from the Brain

`CharacterAnimationTransitionPolicyTests`
(`Assets/Scripts/Editor/Animator/CharacterAnimationTransitionPolicyTests.cs`)
guards animation priority. Its `ObservedTransitionMatrixMatchesTheAuthoredTable`
test drives a real Brain through every (current mode, requested mode) pair and
compares against a literal table that was captured from the implementation
**before** `CharacterAnimationTransitionPolicy` existed. That table is the
contract, not a restatement of the policy: if a cell changes, gameplay priority
changed. Update the table in the same commit as the policy so the new priority is
the reviewed artefact — never to make a red test go green.

Three cells are asymmetries rather than obvious rules, and are deliberate:

- `FullBodyReload -> Chain` is blocked while `FullBodyReload -> Skill` is allowed.
  A skill calls `StopReloadAction()` first, which clears the reload's exit lock;
  chain playback does not.
- `Skill -> Skill` is blocked but `Skill -> Utility` is allowed. Only skill
  admission consults `IsShootBlockingPlaybackActive`.
- Knockback blocks hard status poses too, not just soft ones.

These files live under `Editor/`, so `CheckAssemblyBuild.ps1` does not compile
them. A green build says nothing about these suites — run them in Unity.

`CheckAssemblyBuild.ps1` also cannot catch a name collision with a `UnityEditor`
type, because it never compiles the editor assembly. A new global-namespace type
shadows a same-named `UnityEditor` type for every editor script that has
`using UnityEditor;` — this is why the transition mode enum is called
`CharacterAnimationMode` and not `AnimationMode`. After adding a top-level type
with a generic name, reimport in Unity and check the Console, not just the build.

Play Mode still owns everything that needs real clip time: skill cast-point
events (they are Animancer events, not polled), the chain playback watchdog,
fade weights, root-motion delta, and prefab wiring. The prefab matrix to exercise
by hand is Player, Ally (NavMesh), an Enemy with a different hierarchy, and a
Summon/turret that uses `inspectorAnimProfile` instead of `baseStats.animProfile`.

## Animation hot-path baseline

`CharacterAnimBrain.Update` calls `TryInitialize()` every frame, which calls
`ResolveReferences()` and `ctx.ResolveReferences()`. Before changing that, record
a baseline so the change can be proved rather than assumed. This is a manual
Unity Profiler pass; no script captures it:

1. Open a MapRun stage and enter Play Mode with the Profiler recording (CPU
   Usage, Hierarchy view, Deep Profile off).
2. Capture at 1, 25, and 100 live actors.
3. Record, per frame: `CharacterAnimBrain.Update`, `TryInitialize`,
   `CharacteContext.ResolveReferences`, `GetComponentInChildren`, and GC Alloc.
4. Repeat the identical capture after the change and compare the same five
   numbers at the same three actor counts.

# Weapon affix validation

Run **Tools > Weapons > Affixes > Validate (Dry Run)** before builds. The build
preprocessor blocks missing behavior assets, duplicate ids, and invalid roll
ranges. `WeaponAffixFrameworkTests` verifies all 27 registered definitions,
endpoint rolls, structured tooltip data, Last Round eligibility, persistent-state
cloning, typed overkill metadata, and the recursion guard.

On 2026-08-03 the focused EditMode suite passed 6/6 and
`CheckAssemblyBuild.ps1` passed with 0 errors. The full EditMode run was blocked
by the pre-existing `PartySpawnUnityTests` scene-open error for
`Assets/Scenes/Map_Play_Pototype/State_1.unity`.

# Summon regression validation

`SummonContractSmokeTests` covers summon/owner attribution across sibling
hierarchies, normal-actor fallback, delayed despawn and presentation isolation,
inactive staging, no-map composite cast semantics, room-transition VFX ownership,
ground/clearance mask overlap, nested oriented-box placement, and horizontal
capsule clearance. Run it with the Unity Test Framework before checking the
Assembly-CSharp build. The focused
PlayMode pass should additionally cover melee kill, weapon projectile kill, DoT
kill after summon destruction, cap eviction with presentation delay, room commit,
rollback, mobile warp failure, and placement/NavMesh failure without consuming a
cap slot.

`CharacterPlacementBaselineTests` captures the pre-migration legacy Chain teleport
contract: the resolver stops at the first accepted candidate and preserves the
authored sweep order (`0`, `+15`, `-15` degrees). This is a baseline only; the
future central resolver may choose a different candidate after its scored result
is explicitly adopted. There is currently no direct EditMode integration coverage
for Chain Attack or Interruption controller placement, so those paths remain a
Phase 3 PlayMode test gap.

`CharacterPlacementResolverTests` covers the Phase 1 core contract without
activating gameplay adapters: wall penetration outranks actor penetration,
disabled planar root motion is evaluated as a static trajectory, the target is
ignored only inside the configured contact window, reservations contribute actor
overlap, required animation fails closed, the trajectory sweep catches a thin
world blocker between samples, a NavMesh start adjustment cannot move the
predicted target impact, Utility-tail/Attack composition keeps one continuous
impact timeline with accumulated yaw, authored order breaks equal scores,
null-safe anchor capture, runtime-policy defaults, and transient summon
reservation deduplication against a physical collider on a sibling of
`SummonedEntityRuntime`.
Run both placement suites in EditMode after the Unity instance holding the project
has been closed or after using the active Editor's Test Runner.

The focused summon regression pass also runs `SummonContractSmokeTests` after
the central summon-clearance delegation. It protects Box/Capsule/Sphere
footprint parity, unsupported-collider fallback, ground-collider exclusion,
nested/rotated footprints, horizontal capsules, least-overlap candidate search,
and the existing owner/runtime contracts. Chain and Interruption controller
scenarios that require live animation playback, utility-tail sequencing, or
PlayMode reservation timing remain integration coverage rather than EditMode
unit coverage.

# Projectile lifecycle validation

Two EditMode suites cover the pooled projectile, plus one Editor menu item.

**`ProjectileLifecycleSmokeTests`** — the runtime contract:

- an acquired projectile stays inactive and its `OnEnable` has not run yet, on reuse **and** on the
  very first `Instantiate`,
- at activation, `OnEnable` observes the final layer, context, direction, depth, split generation,
  and config,
- a despawned projectile goes inactive and is handed back out by the pool,
- reuse as a weapon bullet clears the previous life's AoE, crit, presentation assets, skill source,
  and collision-ignore root,
- world slow scales both travel speed and lifetime accrual (0 = frozen, 0.5 = half),
- a split child is `parent.depth + 1` and `parent.splitGeneration + 1`,
- `SplitOnHitModule` clamps `childCount` and `maxSplitGenerations`,
- a runaway split chain terminates at `Projectile.AbsoluteMaxSplitGeneration`,
- an inherited split budget cannot be widened by a permissive child config, keeps narrowing by
  `min` down the chain, treats `0` as "never split", and survives a spawn that authors no budget,
- `ProjectileSplitGraphAnalyzer` detects a cyclic `childConfig` graph and leaves acyclic ones alone.

**`ProjectileAuthoringValidationTests`** — the authoring contract:

- a second component driving the root Rigidbody is rejected, a presentation-only component is not,
- every gameplay projectile prefab has a single movement/lifetime owner,
- the prefab sweep actually finds prefabs and never reaches vendor folders,
- no shipped split configuration loops back on itself,
- no **new** broken projectile/bullet prefab reference. Known blockers are listed in
  `KnownBrokenProjectileReferences` as a full `path|property|guid` triple, so a second, unrelated
  break in an already-listed prefab is still reported. The test fails both on a new break and on a
  stale entry, so repairing one forces the list to be trimmed.

**Menu item** — **Tools > Validation > Projectile Authoring Report** runs all three authoring
checks and prints the result to the console.

**Known blocker** — `Assets/Prefab/GameEnemy/Enemy_Base.prefab` has `projectilePrefab` pointing at
guid `522002f7fd0905a44ad43b9329339bca`, which no longer exists in the project. Every other
character prefab points at `BulletPlayer_Test_ModulesVer.prefab`. The intended replacement was not
guessed; `WeaponSystem` overwrites the field from `currentWeapon.BulletPrefab` on equip, which is
why the break has not been visible in play.

**Not covered by these suites** — trigger collisions, hit/area VFX, real prefab physics, and
lifetime expiry under a running physics loop remain Play Mode checks. Editor scripts are also not
covered by `CheckAssemblyBuild.ps1`; compile them through a Unity script refresh.

# Map system validation

`CheckAssemblyBuild.ps1` does not compile `Assets/Scripts/Editor`, so map
tooling and map tests are validated by letting Unity compile and then running
the Edit Mode suites in the Test Runner.

Edit Mode suites under `Assets/Scripts/Editor/MapSystem`:

| Suite | Covers |
| --- | --- |
| `MapGeneratorTests` | generator output is a valid graph across seeds |
| `RoomRuntimeContentTests` | the runtime content hierarchy and its clearing rules |
| `MapRunTransitionTests` | the room-transition transaction: commit, rollback, first-entry failure, retry, revisit caching |
| `StageCompletionTests` | the Stage Exit refusal path and the single-commit guarantee |
| `EncounterContentTests` | wave prefab selection over pools with empty slots |
| `BasementBoardPageTests` | Basement board page ownership and the preservation of hand-authored pages |
| `RoomTransitionCleanupTests` | the transition sweep spares party-owned and cached-room content |
| `RoomLifecycleListenerTests` | `IRoomLifecycleListener` drives room-specific behaviour, and only where it applies |
| `MapContentValidationTests` | every run config in the project has no error-level content defect |
| `MapContentValidatorDetectionTests` | each content rule actually fires on broken content |
| `StageProfileTests` | tuning is read from profiles, and a config missing one is rejected |
| `StageProgressSchemaTests` | the save schema version and the Stage Id alias migration |
| `MapGeneratorSweepTests` | 256 seeds per run config, plus an explicit 10,000-seed soak |
| `MapGraphStructureValidatorDetectionTests` | each graph invariant actually fires on a broken graph |
| `StageIntroSmokeTests` | stage intro rig contract |

`MapRunTransitionTests` and `StageCompletionTests` drive `MapRunController`
through `MapRunTestFixture`, which builds an in-memory run config, room
definitions, and room templates, and replaces the party warp with
`MapRunController.PartyWarpOverride`. That seam exists only for tests and is
null during play.

Edit Mode has no `SaveManager` and no `SceneLoaderSystem` singleton, so
`StageCompletionTests` can only cover the refused half of stage completion.
Verify the accepted half in Play Mode: clear the Boss, take the portal once, and
confirm XP and Stage Progress each advance exactly once.

Before touching the Basement board, run **Tools > RB Project > Map > Validate
Basement Board (Dry Run)** and read the report. After applying, re-run
`Apply Test Stage Content` a second time: the scene must show no further diff.

## Map content validation

**Tools > RB Project > Map > Validate Map Content** runs `MapContentValidator`
over every `MapRunConfigSO` in the project. New configs are discovered by asset
type, so a stage added without content cannot slip through unvalidated.

Two severities, and the difference matters:

- **Error** — the run would break, soft-lock, or silently produce wrong content.
  `MapContentValidationTests` fails on any error.
- **Warning** — authoring is degraded but runtime has a working fallback.
  Reported, never fatal.

What it checks, per config:

| Area | Rule | Severity |
| --- | --- | --- |
| Stage identity | two configs share a `Stage Id` | Error |
| Stage identity | `Stage Id` is empty, so the config is not a Test Stage | Warning |
| Config | `MapRunConfigValidator` rejects the config | Error |
| Coverage | a generatable node type has no usable room definition | Error |
| Coverage | a Combat/Elite/Ambush/Trap/Boss type has no usable encounter | Error |
| Encounter | `Boss Encounter` disagrees with `Node Type` | Error |
| Encounter | no waves, or a wave with no usable enemy prefab | Error |
| Encounter | an empty enemy prefab slot inside an otherwise usable wave | Warning |
| Enemy prefab | no `EnemyContext`, no base stats, or no `HealthSystem` | Error |
| Room prefab | no `RoomController` — runtime adds one, but with no authored sockets | Error |
| Room prefab | no `NavMeshSurface`, or a surface with no baked `NavMeshData` | Error |
| Room prefab | a direction in `Exit Mask` has no `RoomExitInteractable` | Error |
| Room prefab | two exit sockets authored in the same direction | Error |
| Room prefab | an exit socket outside the `Exit Mask` | Warning |
| Room prefab | a Combat/Elite/Ambush/Trap/Boss room with no enemy spawn points | Error |
| Room prefab | a masked direction with no entrance spawn point | Warning |
| Room prefab | a Boss room with no Stage Exit spawn point | Warning |
| Room prefab | a Heal room a Test Stage can use, with no `TestStageRecoveryStations` | Error |
| Stage Exit | prefab missing `StageExitInteractable`, `InteractableLink`, a trigger collider, or the `Interactable` layer | Error |

Rooms in this project author their entrance spawn as a `SpawnPoint`-named child
under each exit socket rather than filling `Player Spawn Points By Direction`.
Both satisfy the entrance-spawn rule; the generic `Player Spawn Point` is only
reported when neither exists.

### Generator sweep

`MapGeneratorSweepTests` generates every run config across 256 seeds and runs
both `MapPathValidator` (the runtime gate) and `MapGraphStructureValidator` on
each graph. The structure validator covers what the runtime gate does not:
unique node ids, incoming/outgoing edge symmetry, critical-path endpoints and
adjacency, and the branch-count range.

`MinBranchCount` is a guarantee here, not a preference. `MapGenerator` only logs
a warning when it runs out of branch parents, so a shortfall is caught by the
sweep instead of shipping silently.

`SoakEveryRunConfigAcrossTenThousandSeeds` is marked `Explicit` so it stays out
of the normal run, but it is cheap — about 1.5 s for 50,000 graphs on the
current configs. Run it from the Test Runner after changing the generator, the
room definitions, or the branch limits.

## Stage catalog validation

`StageCatalogValidator` runs as part of **Tools > RB Project > Map > Validate Map Content**.

| Rule | Severity |
| --- | --- |
| a `StageDefinitionSO` with no run config | Error |
| its `Stage Id` disagrees with its run config's `Stage Id` | Error |
| a stage resolves to an empty `Stage Id` | Error |
| two stages share a `Stage Id` | Error |
| a `Legacy Stage Id` is another stage's current id | Error |
| a `Legacy Stage Id` is empty, duplicated, or repeats the current id | Warning |
| a catalog lists an empty slot, or the same stage twice | Error |
| a catalog lists no stages | Warning |

The legacy-id rule is the one worth understanding: a legacy id is adopted on load, so pointing it at
a stage that is still live would silently hand that stage's saved progress to another stage.

## Profiles are required

Every `MapRunConfigSO` must reference a `MapGenerationProfileSO` and a `MapContentPoolSO`, and a
Test Stage must also reference a `StageProgressionProfileSO`. `MapRunConfigValidator` reports a
missing one as an error, so `StartRun` refuses the run and
`MapContentValidationTests` fails the suite.

The one-off migration that moved inline tuning onto profiles has been applied and its tool removed;
the run configs no longer carry inline tuning fields at all. `Tools > RB Project > Map > Apply Test
Stage Content` authors the Test Stage profiles directly, reusing whatever profile a config already
references rather than creating a second one beside it.

## Dialogue authoring

`Tools/Dialogue/Validate Dialogue Authoring` scans every `DialogueSequenceSO`,
`CharacterDialogueAnimationProfileSO`, and `DialogueProfileDatabaseSO` in the project, plus the
`DialogueStage`, `DialogueDirector`, and every `DialogueTrigger` in the open scenes.

| Reported | Why it matters |
|---|---|
| two sequences share a `dialogueId` | they share play-once completion, so finishing one silently locks the other out |
| a play-once trigger whose sequence has no `dialogueId` | completion cannot be persisted, so it replays forever |
| a line spoken by someone outside the cast | that line emphasises nobody |
| two cast entries in the same slot, or more than three entries | the stage has exactly three slots |
| a cast member with no registered pose profile | the actor stands un-posed |
| a profile with no `idlePose` | every unmapped pose leaves the actor un-posed |
| a slot missing its actor anchor, portrait camera, or RawImage; other stage/UI wiring gaps; an active `CloneStaging` root | the slot cannot render, or stripped gameplay components would wake up on the clone |
| `DialoguePresentation` not enabled in Build Settings | the stage cannot load |
| a scene actor with no id or model root, two actors sharing an id, an actor the sequence never stages, or an `npc.` key with no supplying actor | the NPC silently never appears |
| a required (non-optional) cast entry on a party role | the conversation refuses to start whenever that party slot is empty |
| `DialogueLayers.AspFeatureRenderingLayerMask` no longer matching the URP renderer | portraits render flatter than the same character in gameplay |

Run it before committing dialogue content. `CheckAssemblyBuild.ps1` covers the runtime dialogue
scripts but, as always, **not** the editor tooling — the two `Tools/Dialogue/…` menu items have to be
run in Unity to verify.

## Special Shoot Point validation

The XGRH01 Training prefab and its real behavior tree are exercised by the
`AICombatP0RuntimeTests.TrainingBossCounter*` Play Mode cases. They check the
stomp marker, timeout and point-break outcomes, near/far targeting, release,
completion and retries after interruptions. The two `TrainingStompHits*` tests
check that stomp hit markers still fire during point cooldown or with a pending
counter. `TrainingCounterRequiresLineOfSight` places a wall between the actors.
The Edit Mode
`SpecialShootPointSmokeTests.TrainingStompAuthorsOneOpeningAtFirstImpact` checks
the saved training assets, designer picker and timeline lane.
`OpeningMarkerValidatesAndSurvivesTimelineSave` exercises missing, early and
duplicate markers, rejects an undersized anchor selection, and checks the saved
count and selected IDs after reopening and reordering model anchors. The Play Mode
tests `TrainingMarkerOpensAllThreeSelectedAnchors` and
`TrainingMarkerOpensTwoOfThreeSelectedAnchors` verify the actual spawned points
at the XGRH01 stomp marker. Timeline window fixtures pin
existing windows to their original target and restore the editor selection on
teardown. Only test-owned windows answer simulated draft prompts.

The 2026-11-24 Training check passed 84 focused Edit Mode cases and 16 Play Mode
cases. In the Basement-to-arena run, the first stomp impact damaged the player
and showed two points in the same frame. Telegraph lasted 0.60 s. The HUD read
3.6 s with about 90% fill. A normal slot 4 cast ended while the timeout status
was held. Slot 9 then fired and consumed the status at animation completion.
The broader Timeline editor suite still had 12 failing cases after rerunning
its 19 initially failing cases, including preview timing, hitbox/parry editing
and VFX anchor fixtures.

### Automated (Edit Mode)

Edit Mode fixtures under `Assets/Scripts/Editor/SpecialShootPoint/`

| Suite | Covers |
|---|---|
| `SpecialShootPointSmokeTests` | Shuffle-bag rotation (every enabled anchor consumed before any repeat, no duplicates in one round, clean failure when anchors are insufficient, ineligible anchors never drawn), profile count/HP/reward clamping, registry register/unregister and stale-entry pruning, anchor usability |
| `SpecialShootPointAuthoringTests` | Inspector and Bone Picker confirmation, cancellation, outdated edits, duplicate and foreign bones, Undo/Redo, world pose on rebind, preview radius against a SphereCollider, VFX picker compatibility, restoration of mixed collider gizmo settings, and saving a copy of GR_NM01. The VFX tests cover runtime marker material and scale, bone tracking, disabled hit colliders, all enabled markers in one preview scene, selected-only display and cleanup. |
| `SpecialPointReactionPrioritySmokeTests` | The animation priority table — `Death/Down > Cutscene > Chain > Special Point Mini Stun > every other reaction` — plus the independent yaw/vertical/environment-safe root-motion shape and proof the legacy two-argument `WithShape` did not move |
| `SpecialPointStaggerTransactionSmokeTests` | The deferred-ChainReady transaction: undeferred stagger unchanged, ChainReady held while a transaction is open, nested deferrals, reward below max → Mini Stun only, reward or regular stagger filling the meter → Mini Stun then ChainReady, pinned meter rejecting gain, cancellation, idempotent release |

These live in `Assembly-CSharp-Editor`, so PlayMode-assembly tests of the
gameplay types are not possible. Run them from the Unity Test Runner.

### Authoring validator

`Tools → RB → Validate Special Shoot Point Authoring` checks the selected
prefabs/scene objects for a missing profile or runtime point prefab, a point
prefab with no `SphereCollider`, fewer usable anchors than the configured default
count, duplicate anchor transforms, non-positive collider radii, and inconsistent
profile clamps.

### Play Mode matrix

Not reachable from Edit Mode; run these in Unity:

- The enemy keeps fighting during Telegraph and Active, and points follow animated
  bones.
- Root, generic Mini Stun, Freeze, Full Stun, skill, melee, reload, and dash are
  all replaced by a successful Special Point Mini Stun. An active Chain Attack is
  **not**.
- The Mini Stun cancels an enemy action that had not reached its release point,
  but already spawned projectiles stay alive.
- AI, Behavior Tree, and NavMesh stay suspended through the Mini Stun and the
  optional ChainReady handoff with no one-frame movement or animation blip.
- Full animation root motion and rotation are visible.
- The reaction cannot pass through a wall, and the end position is recovered to a
  nearby NavMesh point only when it needs to be.
- World Slow stretches Telegraph, Active, cooldown, and the missing-clip fallback
  consistently with gameplay and animation time.
- An in-frame occluded point receives no helper; an off-screen point receives a
  directional marker.
- Success, timeout, and cancellation each have distinct, correct
  presentation and cleanup.
- Repeated rounds reuse pooled objects with no leaked colliders, subscriptions, or
  stale HP.
- Representative layouts with the enemy context and modules on the actor root and
  nested below it both behave.
- Damage routing: direct player weapon and Active Skill hits are accepted; melee,
  AoE, status, ally, helper, and chain damage are rejected. One projectile
  produces one point hit and one enemy-health result per enemy. A head anchor
  takes the Headshot path. Death on the final-point shot produces no Special
  reaction and no ChainReady.

# Party Follow-Up validation

`PartyFollowUpCameraHoldTests` verifies post-release hold, zero-duration return,
repeated/stale release ownership, cancellation, pause and hold expiry. Skill
release timing and world slow remain independent of the camera hold.

`PartyFollowUpPlacementTests` exercises actual camera projection and physics sight
queries: a target blocking the rear pose, partial-occlusion fallback, offscreen
poses, ignoring the caster and sensor triggers, and selecting a visible ring
pose on a temporary NavMesh. It also covers a CharacterController above an
actual MeshCollider floor and rejects destinations embedded in a solid blocker.
Run it with `CharacterPlacementResolverTests` and `CharacterPlacementBaselineTests`
when changing the shared penetration check. Playtest large enemies, crowded actors and walls
with the real body collider layers; adjust `visibilityObstructionLayers` when
authoring custom layers. Inspect both the chosen warp pose and the following
animation, since the static placement visibility score does not predict each
animation frame.

`PartyFollowUpPresentationTests` covers slow ownership during overlapping combos,
priority and cleanup against timed dash/cutscene slows, pause freezing the
world clock and expiry, and curve recovery at the cast point. Run it with
`PartyFollowUpCoreSmokeTests` in Edit Mode. The camera framing/return and actual
animation release still need the Play Mode matrix in the system document.

Run **Tools > Validation > Validate Party Follow-Up Skills** after editing
`PartyFollowUpSkillDef`, `PartyFollowUpExecutionProfile`, or character loadouts. The
validator reports empty/duplicate combo IDs, missing execution assets,
unsupported MVP triggers, invalid offer durations, and reuse of battle, Helper,
or legacy Chain Attack skills.

`PartyFollowUpCoreSmokeTests` covers the serialized `PassiveEventType` number
contract, fact/chain/provenance propagation, supported trigger values, and the
dedicated null-snapshot combo runtime entry. The broader runtime matrix and
prefab wiring checklist live in
[`Docs/SYSTEMS/PARTY_FOLLOW_UP.md`](SYSTEMS/PARTY_FOLLOW_UP.md).

## Defensive Parry validation

Run `Tools > RB > Defensive Parry > Run Smoke Tests` for guard sweep, rear/miss,
transition ownership and hitbox request-isolation checks. In the isolated Rector
test scene, `DefensiveParryTestHarness.RunValidation()` exercises 4/6/8/10 m,
no-block baseline and 15 FPS through the same interruption command route. Results
are available in `ValidationReport`. The 28-case suite also checks a wall behind
Rector and disable/death/down/control-loss/reset across Begin/Loop/Impact/Exit.
Run it from the harness component's **Run Play Mode Validation** context menu.
Manually focus Game View and check C then Space, plus recoil framing and VFX.
Compile through `Assets/Scripts/CheckAssemblyBuild.ps1`, with artifacts outside Assets.
See [test instructions](SYSTEMS/DEFENSIVE_PARRY_TEST.md).

Verified 2026-09-16: five focused smoke tests and all 28 Play Mode cases passed.
The required C# build completed with 0 errors and 79 existing warnings. A focused
Game View Space-input trial also blocked once with both HP values unchanged;
Impact reset released ownership. Reports are in the workspace's
`BuildArtifacts/DefensiveBlockPlayMode.txt` and `DefensiveBlockBuild.log`.
The Editor still reports an unrelated AutodeskInteractive shadergraph import
issue during refresh; the final Play Mode suite emitted no new errors.
### Parry-ready cue checks

With auto-block off, focus Rector and press C: the gold flare should expand into
view while Parry is admissible. Check that `IsReady` becomes false immediately
out of range, behind a wall, while Aires is reserved, or after accepting Parry;
`IsVisible` may remain true only for the short shrinking/fading exit (default
0.12 s). The readiness query must leave Aires unreserved. Disable/reset removes
the cue immediately. Check entry interrupted by exit and reopening during exit
for smooth motion without a full-size flash.

Appear/disappear animation was sampled on the live Play Mode component: entry
at 0.045 s expands to 0.589 width / 0.207 height, hold reaches full size, and
exit at 0.06 s contracts to 0.513 width with 0.25 intensity and `IsReady=false`.
Reopening from the current width, immediate disable, and hiding at exit duration
passed. See `BuildArtifacts/BlockReadyAnimationChecks.txt`; the animation C#
build completed with 0 errors and 79 existing warnings.
The 2026-09-16 Play Mode checks passed ready/hidden/restored/accepted-command
cases; details are in `BuildArtifacts/BlockReadyCueChecks.txt` at workspace root.
After adding the cue, the final regression run passed all 28 cases and five smoke
tests; C# validation had 0 errors (79 existing warnings). The lifecycle probe now
allows five seconds for Editor stalls and reports `reached` separately from
`clean`, so a missed phase is distinguishable from a failed cleanup. The final
report and image are `BuildArtifacts/BlockReadyCueRegression.txt` and
`BuildArtifacts/ParryReadyCue.png` at workspace root.
### Defensive Parry warp fade checks

Verify departure stays at the original position until `Visibility.Disappeared`,
then arrival starts fully hidden at the reserved guard point and fades back in.
Cancellation in either half must restore visibility and release both actor and
placement reservations. Put an obstacle at the destination during departure:
the landing must fail safely without moving Aires. Keep the 4/6/8 m and 15 FPS
regressions to ensure presentation does not add an unintended guard startup.

Verified 2026-09-17: all 28 Play Mode cases passed with warp fades, plus five
smoke tests. Live visibility sampling confirmed half-faded departure at the old
position, a fully hidden snap, and half-faded arrival at the reserved point.
Cancel during either fade restored full visibility; inserting a wall during
departure canceled the landing without moving the actor. The final static probe
uses zero inflation and 0.005-unit contact tolerance, avoiding false floor
penetration while still rejecting the wall. Reports:
`BuildArtifacts/DefensiveBlockWarpFadeRegression.txt` and
`BuildArtifacts/DefensiveBlockWarpFadeChecks.txt`. C# build: 0 errors, 79 existing
warnings (`BuildArtifacts/DefensiveBlockWarpFadeBuild.log`).

### Defensive Parry camera checks

The smoke runner now includes three camera tests: exact pose/lens return with
entry/hold/exit blending, reset/disable and consecutive Blocks during return,
and no camera acquisition before warp arrival. Play Mode validation also checks
camera release after ordinary trials and the disable/death/down/control-loss/
reset phase matrix. Visually check the low over-shoulder angle during Impact,
then the smooth return to the pre-Parry view. Inspector tuning lives on
`Main Camera > DefensiveParryCameraShot` in the test scene.

Verified 2026-09-17: all eight smoke tests and all 28 Play Mode cases passed;
camera release passed in the ordinary trials and all 20 phase/interruption
combinations. The Impact view was inspected in Play Mode. Reports and preview:
`BuildArtifacts/DefensiveBlockCameraRegression.txt` and
`BuildArtifacts/DefensiveBlockCamera.png`. Required C# validation completed with
0 errors and 79 existing warnings (`BuildArtifacts/DefensiveBlockCameraBuild.log`).

Player framing correction, 2026-09-17: nine smoke tests passed, including the
Player anchor and fixed guard heading after movement. Live 4 m and 8 m Impact
views show Player behind Aires, with Aires between Player and Rector; both
charges blocked once with no HP loss. The 8 m shot restored its original pose
and FOV. See `BuildArtifacts/DefensiveBlockPlayerFraming.png`,
`DefensiveBlockPlayerFramingChecks.txt` and `DefensiveBlockPlayerFramingBuild.log`
(0 errors, 79 existing warnings). The full 28-case suite above predates this
framing-only correction.

### Begin-to-Impact interception

The Play Mode runner now has 31 cases. Two additional 4/8 m trials request Parry
at charge normalized time 0.06, reproducing damage during the old post-warp Begin
gap. They require contact during Begin after arrival, direct Impact, one Rector
knockback/block success, no Aires knockback or HP loss, and normal cleanup/camera
return. They also reject a different request ID and a repeated Impact command.
A third case checks that Begin before warp arrival cannot intercept. Existing
geometry smoke tests retain rear/miss/moving-away rejection.
These two trials use a disposable runtime profile with Begin held for 0.4 s,
so variable Editor frame timing cannot advance to Loop before the contact under
test. Ordinary trials still use the authored 0.12 s profile; the asset is unchanged.

Verified 2026-09-17: all 31 Play Mode cases and nine smoke tests passed. Both
forced-Begin contacts reached Impact without Aires knockback, HP loss or duplicate
success; pre-arrival interception was rejected. Build completed with 0 errors
and 79 existing warnings. Reports: `BuildArtifacts/DefensiveBlockBeginImpactRegression.txt`
and `BuildArtifacts/DefensiveBlockBeginImpactBuild.log`.

## Production Defensive Parry integration (2026-09-17)

The upgraded `RectorDefensiveParry.unity` runs production prefabs, original Rector
Skill 1, normal Ctrl Parry input, party spawn/binding, HUD and Cinemachine. The
older validation entries above describe historical prototype runs.

Run `Tools > RB > Defensive Parry > Run Production Smoke Tests` (17 checks), then
the harness's `Run Play Mode Validation`. The expanded suite includes original
range/contact/lifecycle checks plus party selection, reservation exclusion, unsupported
character definitions, collision/vulnerability, feature disable, actual recoil,
production camera entry/return, caster isolation, character replacement and AI restore.
The no-aim extension checks planar threat prediction, lateral/departing rejection,
contact-time priority and deterministic ties. Play Mode additionally disables targeting,
clears the committed target, checks command/cue agreement and requires one successful
impact without Player/Aires HP loss through the normal interruption command.
Reaction-clock regression cases additionally exercise World Slow plus HitLag,
pause during recoil/knockback, temporary actor exemptions and Player's World Slow
exemption. They use owned slow/pause handles and release them in `finally` blocks.
Lifecycle phase-isolation cases set departure fade to zero at runtime so Editor GC
stalls cannot turn a cleanup test into a late-input test; main trials and Begin-contact
checks retain authored fade timing. Temporary animation profiles are runtime clones.

Reports: `../BuildArtifacts/DefensiveBlockProductionBuild.log`,
`../BuildArtifacts/DefensiveBlockProductionPlayMode.txt` and save-file hashes in
`../BuildArtifacts/DefensiveBlockSaveHashesBefore.json`. Production-asset smoke checks
reject dependencies under `Assets/Tests/DefensiveParry`; old copied assets are retained
for compatibility but are not used by the upgraded scene.

At the time of this historical run, production logged missing Light/Heavy
assignments from `MeleeHitboxTrigger` and a missing AutodeskInteractive ShaderGraph.
The unified hitbox migration on 2026-09-19 subsequently removed the legacy
hitbox components; that specific missing-assignment log no longer applies.
A player build/full campaign regression is separate from C# and Editor Play Mode
validation of this integration.


Verified production regression results (2026-09-17): **41/41 Play Mode checks**,
**14/14 smoke checks**, and C# validation **0 errors / 79 existing warnings**.
Actual constrained recoil in the 8 m fixture was 1.154 m, stopping before Player.
Existing save files matched their pre-test hashes. The zero-thickness guard edge
was reproduced in `BlockProductionExitProbe.txt` before fixing the guard volume.

Development Player build attempt `build_3474b8afb3e6` finished **Failed**, with no
player output. Standalone compilation reported missing `VHierarchy` references in
`Castinrange.cs` and `Projectile.cs`, and missing `HandleOperationChanged` in
`StatusEffectModifier.cs`. The report also contains the existing AutodeskInteractive
ShaderGraph error and a tooling timeout recorded while BuildPipeline occupied the
main thread. Editor regression results above remain valid; standalone validation
has not passed. These unrelated source files were not changed for this integration.

After the build, the test scene was saved and closed and GameSetup made active.
Build processing changed instance IDs, so the temporary root-ID snapshot could not
restore activation. The 16 originally enabled roots were restored in the Editor
using the checkpoint scene's root states; EventSystem and CameraHolder stay disabled.
The existing AudioListener edit was preserved. GameSetup was saved after explicit
user approval, and temporary root activation overrides were removed. For future additive validation,
store stable GlobalObjectIds and active states before Play Mode or building, and
retain the snapshot until every expected root has been restored.

### Dash / Parry keyboard bindings (2026-09-17)

The production `Inputmaneger.inputactions` now binds Dash to `<Keyboard>/shift`
(left or right Shift) and Parry to `<Keyboard>/space`, retaining action/binding IDs
and prefab event wiring. The test HUD and authoring docs reflect these controls.
Play Mode callback checks on a clone of the imported asset passed 5/5: each Shift
triggered only Dash, Space only Parry, and neither Ctrl triggered either action.
The temporary virtual keyboard and focus settings were removed/restored afterward.
These are binding-event checks, not a new full combat regression run.
C# validation passed with 0 errors / 79 existing warnings. Reports:
`../BuildArtifacts/BlockDashBindingsValidation.txt` and `BlockDashBindingsBuild.log`.

### Defensive Parry camera settings SO (2026-09-17)

Camera tuning now lives on the bound defender profile, currently
`Assets/Data/DefensiveParry/GuardSetting.asset`. Production authoring follows the
character's existing reference so renaming the asset does not create a replacement.
C# validation passed with 0 errors / 79 existing warnings; smoke tests passed 17/17.
Three focused Play Mode cases passed with automatic AI paused and runtime profile
clones: a 45-degree FOV reached the rendered camera; disabling Camera still allowed
one successful block without a shot; changing FOV/position/return timing on the SO
after arrival did not alter the active snapshot or prevent return. All released
the guard reservation. Existing asset tuning and unsaved scene edits were retained.
The initial probe failed three assertions before a fresh controlled run; its report
is retained and was not counted as passing validation.
Evidence: `../BuildArtifacts/DefensiveBlockCameraSettingsBuild.log`,
`DefensiveBlockCameraSettingsPlayMode.txt`, and
`DefensiveBlockCameraSettingsPlayModeRepeat.txt` in the same directory.

### Defensive Parry reaction clocks (2026-09-17)

Parry recoil/timeout and the shared knockback motor's displacement/recovery now
use the actor clock (`WorldDeltaTime` when `UsesWorldSlow`, otherwise scaled delta).
C# validation passed with 0 errors / 79 existing warnings; smoke tests passed 17/17.
The four new Play Mode checks passed: World Slow + HitLag kept the non-exempt
actors in reaction together; pause held both positions/phases; temporarily exempt
actors completed normally; Player knockback remained exempt from World Slow.

The initial full run passed 46/48; the wall check and ControlLoss-during-Exit check
failed (Exit was not reached). Focused repeats passed 3/3 for each without changing
collision or cleanup code. Wall separation measured 0.020 m. The cause of these
intermittent first-run failures is not established. Evidence is retained in
`../BuildArtifacts/DefensiveBlockClockBuild.log`, `DefensiveBlockClockPlayMode.txt`
and `DefensiveBlockClockFocused.txt` in the same directory.

The final full repeat passed **48/48**, including all four clock checks, with both
world and global scales restored to 1. Report:
`../BuildArtifacts/DefensiveBlockClockPlayModeRepeat.txt`. This validates the
production regression scene; it does not replace the separate live Boss Rush check.

### Defensive Parry settings SO (2026-09-17)

`DefensiveParryActorProfile` now owns impact HitLag, guard center height and VFX
lifetime alongside the existing guard/placement/animation/recoil/fade settings.
Controller tuning copies remain serialized for compatibility but are hidden.
Verified the original Aires definition still references AiresGuard and that the
asset retains HitLag defaults 0.06 s / 0.1 scale after Editor API serialization.
C# validation passed with 0 errors / 79 existing warnings; smoke tests passed 17/17.
Three focused Play Mode impacts used runtime profile/definition clones: scale 0.3,
duration-zero disabled (scale 1), and a constant 0.5 blend curve (scale 0.65).
All passed with one block, no Player/Aires HP loss, reservation released and time
scale restored to 1. Persistent gameplay profiles were not changed by these probes.
Evidence: `../BuildArtifacts/DefensiveBlockSettingsBuild.log` and
`../BuildArtifacts/DefensiveBlockSettingsPlayMode.txt`.

### Defensive Parry without aiming (2026-09-17)

The command and cue now select the incoming opted-in attack independently of
Player targeting. C# validation passed with 0 errors / 79 existing warnings;
production smoke tests passed 17/17. The expanded Play Mode suite passed **44/44**
on the final run, including no committed target, cue/command agreement, lateral
rejection, unchanged 4/6/8 m success, 10 m rejection and no-block damage.

The first full run passed 42/44: Down-during-Impact did not reach Impact, and the
active-AI restore assertion failed. Both cases passed three focused repeats each,
then passed in the full rerun without changing lifecycle code. The intermittent
first-run failures are retained as evidence; their cause is not established.
Reports: `../BuildArtifacts/NoAimBlockBuild.log`, `NoAimBlockPlayMode.txt`,
`NoAimBlockFocused.txt`, and `NoAimBlockPlayModeRepeat.txt` in that same directory.
This run used the production regression scene; the full GameSetup/Basement/Boss Rush
route was not rerun and the live-impact limitation recorded below remains separate.

### Basement bootstrap recovery (2026-09-17)

The root-state recovery above re-enabled the standalone TimeSlowManager alongside
the one on System. Reproduced by entering Play Mode from GameSetup: Basement had
no SaveManager, SceneLoaderSystem or EventSystem and all four PartySlot previews
were empty. TimeSlowManager duplicate cleanup destroys its owning GameObject, so
when the shared System instance loses initialization order it removes all services
on that object. The standalone root is now inactive; the System-owned manager stays
active. Basement itself and its slot/UI scripts were not changed.

Verified the same GameSetup-to-Basement transition after the scene correction:
SaveManager and SceneLoaderSystem remain alive, exactly one active EventSystem uses
InputSystemUIInputModule, and all four slots have a selected definition and model
Animator. An EventSystem raycast at Inventory Buttom resolved that button and a
pointer-click event opened its previously closed panel. Exited Play Mode and saved
GameSetup. This correction changes scene activation and docs only; no C# build was
required.

### Live Boss Rush route: Defensive Parry (2026-09-17)

**Result: route/bootstrap passed; live Parry impact acceptance remains unverified.**
This is a separate run from the isolated 41-case test suite and must not be reported
as a successful production Parry impact test.

- Entered Play Mode from GameSetup, reached Basement with SaveManager/EventSystem
  alive and all four saved roster previews: Roma, Aires, Feno and Abbygail.
- Used UI pointer handlers for Mobiliz, NextPage twice, and BOSS RUSH 01. The actual
  StagePlacardButton loaded MapRun with Boss Rush 01 Map Run Config and production
  party actors. Walked with the Move input and pressed F at the door, reaching
  BossTest.DeadEnd.Up through the real room transition.
- Rector spawned from the production prefab with its DefensiveParryAttack. Its AI
  naturally cast Skills 1, 2 and 3; no skill, cooldown, HP or actor-position overrides
  were used. Skill 1 alone opened the defensive window.
- Test input used temporary paired virtual keyboard/mouse devices. Later probes
  steered the gameplay camera yaw/pitch for target tracking; this is instrumented
  Play Mode coverage, not a manual mouse-control usability test. InputSettings were
  cloned for background input and restored, and test devices removed afterward.
- The second probe pressed Ctrl three times while the ready cue reported both
  ready and visible. All three commands were accepted; two reached arrival and
  activated the Parry camera. All finished without impact: **0 successful blocks**.
  One cancelled before arrival. The exact cancellation cause was not captured;
  late/off-axis approaches occurred and need a focused live-session trace.
- Cleanup after these attempts returned the camera and released Aires's reservation.
  No Rector knockback/zero-damage success assertion can be made from this run.
- During a further movement probe, Player went beyond the arena floor and fell to
  Y=-4825.99 while still Alive with HP=1553.306. This prevents further valid guard
  testing and exposes missing arena-edge containment or fall recovery; the exact
  edge and collision cause have not yet been isolated. Feno also died during the run.

Evidence: `../BuildArtifacts/BossRushLiveBlock.txt`,
`../BuildArtifacts/BossRushLiveBlockLane.txt`, and
`../BuildArtifacts/BossRushLiveState.png`. All save-file hashes matched the pre-run
snapshot. Play Mode was stopped; GameSetup is active and clean. No gameplay code or
scene changes were made in this testing pass; no C# rebuild was needed.

## Melee / Skill Consolidation Checks

Run `MeleeSkillIntegrationTests` in Edit Mode alongside
`CharacterAnimationTransitionPolicyTests`, `SkillCastTransactionSmokeTests`, and
`SkillChargeAndBarrierSmokeTests`. Validate migrated assets with
`MeleeSkillMigrationTool.ValidateAll()` and rerun migration to verify idempotency.
Inspect representative concrete prefabs with root and nested modules. Verify
frame-zero hits, buffered advances, repeated last steps, cancellation, multiple
hit windows, resource isolation, live damage stats, and Melee combat metadata.
Use the existing `CheckAssemblyBuild.ps1` workflow for C# compilation; do not
build Unity-generated projects directly.

Validation on 2026-09-19:

- `CheckAssemblyBuild.ps1`: 0 errors, 80 warnings. Unity also compiled the
  Editor assembly without errors.
- 14 Melee integration assertions passed through
  `MeleeSkillIntegrationTests.RunSmokeChecks()`, including evaluated frame-zero
  animation markers, completion, death/down/disable cleanup, buffered chaining,
  reusable runtime hosts, and root/child damage-event routing.
- 25 existing Skill transaction tests and 6 animation policy tests passed via
  direct in-Editor fixture invocation with setup/cleanup. The latter includes
  the existing observed transition matrix.
- All 7 combo assets / 8 execution skills passed migration validation. Clip
  transitions, markers, durations, stagger, and VFX counts were compared with
  retained source data. A repeated migration reported all assets unchanged.
- GRS_02's missing clip was replaced with `Rector_HavyAttack` as authorized.
  Its original asset is backed up outside Assets.
- The regular Test Runner requested saving the dirty GameSetup scene. That
  run was cancelled; assertions were then run in the existing Editor without
  saving or replacing the scene. These results do not claim Play Mode physics,
  visual/audio acceptance, or profiling.

Evidence: `../BuildArtifacts/melee-skill-build.log`,
`../BuildArtifacts/melee-skill-smoke.txt`,
`../BuildArtifacts/melee-skill-transactions.txt`,
`../BuildArtifacts/melee-skill-animation-policy.txt`, and
`../BuildArtifacts/melee-skill-migration.txt`.

## Unified Hitbox Validation (2026-09-19)

Basic Melee and ordinary Skills now build `SkillHitboxLayoutData` through the
same runtime. The old contact sampler and `Use Caster Melee Hitboxes` switch
were removed. The legacy MonoBehaviour type only retains its serialized import
schema for the editor migration; no scene/prefab references remain.

- `CheckAssemblyBuild.ps1`: 0 errors / 80 warnings. Unity compiled runtime and
  Editor scripts successfully.
- 21 `MeleeSkillIntegrationTests` cases passed in the Editor, including immediate
  hit windows, bone-motion overlap sampling, hit deduplication, self/attack-shape
  filtering, cached layouts, actor masks, model replacement, destroyed/missing
  anchors, and bone-local Load/Save round trips with nonuniform scale.
- 57 existing Skill transaction/charge/barrier and animation policy checks passed;
  another 10 defensive-block/contact-order checks passed.
- All 8 execution skills validate. Initial migration removed 10 legacy components
  from 10 concrete/inherited prefabs and created 3 approved starter layouts.
  A repeated migration changed zero assets.
- Compared all 5 original capsule shapes against the pre-migration inventory:
  radius, height, direction, center, local pose, scale and bone anchors match.
  The original target masks match on all 10 affected prefabs.
- Model-local anchor paths resolve across 13 character-definition/combo bindings,
  including the shared Rector player/enemy model. A regression fixture covers
  the separate placeholder Animator on the actor root.

The tests invoke fixtures and lifecycle methods directly in the current Editor,
without saving/replacing the user's dirty scene or entering Play Mode. Physics
queries are exercised with explicitly synchronized test transforms. This is not
full Play Mode, visual timing, animation-balance or performance acceptance.
Tune Roma/Milano's starter boxes in the actual animations next.

Evidence (workspace `BuildArtifacts`): `unified-hitbox-build.log`,
`melee-skill-smoke.txt`, `unified-hitbox-regressions.txt`,
`unified-hitbox-block.txt`, `unified-hitbox-geometry.txt`, and
`unified-hitbox-model-anchors.txt`. Migration output is also written under the
Unity project's `BuildArtifacts/unified-hitbox-migration.txt`.


## Hitbox Timeline Authoring Validation (2026-09-19)

- `SkillHitboxAuthoringTests.RunSmokeChecks()` runs 14 Editor checks and writes
  `../BuildArtifacts/hitbox-authoring-tests.txt`. It uses temporary assets with
  unique names and removes only those assets in teardown. Stop other animation
  previews before running; do not invoke this fixture during Play Mode.
- Coverage: isolated drafts; group rename references and Undo/Redo; shared Composite
  window creation/removal; stable damage/knockback mapping after reordering;
  stateless forward/backward/loop scrub; malformed windows and geometry; missing
  anchors; external source conflicts; anchor/shape and window Undo/Redo; Revert;
  all three shapes with rotated/scaled local transforms saved and reimported;
  VFX marker preservation; unrelated dirty asset remains unsaved; real animation
  preview restores pose and leaves materials unchanged without attack runtimes.
- Real-layout validation instantiates Rector, GR04 and the generic enemy prefab
  using the Roma/Milano default combos, resolves both light/heavy layouts against
  the actual model hierarchy, and destroys the instances without saving a scene.
- Runtime validation: required `CheckAssemblyBuild.ps1` succeeded with **0 errors,
  80 existing warnings**. Editor scripts compiled successfully inside Unity.
  Runtime build report: `../BuildArtifacts/hitbox-authoring-build.txt`.
- Live Editor reload check passed: a disposable Rector preview retained its dirty
  group rename across script reload, while AnimationMode stopped. Discard/close
  then removed the test actor and left AnimationMode off. Report:
  `../BuildArtifacts/hitbox-domain-reload.txt`.
- Manual acceptance: open Hitbox mode on a scene instance, drag each shape handle
  and both interval edges; confirm Undo/Redo; switch a dirty source with each
  Save/Discard/Cancel choice; close a dirty window; reload scripts while a draft
  is dirty; change the live model; enter Play Mode and confirm no preview remains.
  Repeat on Rector and GR04, and inspect the Roma/Milano starter reach.
  These interaction checks complement the automated checks and are not a full
  combat Play Mode regression test.


## Hitbox Quick Setup Validation (2026-09-19)

`SkillHitboxSetupTests.RunSmokeChecks()` passes 6 Editor checks, with its report at
`../BuildArtifacts/hitbox-setup-tests.txt`. Checks cover selecting bones and sibling
modules, rejecting multi-character containers, reusing nested authoring components,
Undo/Redo of automatic component creation, resolving the real model Animator when
an authoring component is above the context, collecting all configured skill
variants and enemy slots without runtime loadout changes, and setup on Rector,
GR04 and the generic actor using the Roma/Milano combo data. Original prefab files
remain unchanged by the scene-instance checks.

The existing 14 Hitbox authoring checks also pass (20 automated checks total).
A separate live Editor check used a disposable copy of the Rector prefab: assigning
it to Setup opened Prefab Mode, resolved the character, prepared authoring inside
that stage and selected an attack. The original prefab stayed unchanged; the test
stage and copy were removed afterwards. See `../BuildArtifacts/hitbox-setup-prefab.txt`.

Unity Editor compilation passed. The required `CheckAssemblyBuild.ps1` passed
with 0 errors and 80 existing warnings (`../BuildArtifacts/hitbox-setup-build.txt`).
This change is Editor-only; no combat Play Mode regression run was performed.


Hierarchy menu / standalone model follow-up: corrected the GameObject menu
priority to 10 so Unity propagates Edit Hitboxes to the Hierarchy context menu.
The actual Rector selection in GameSetup has an Animator and model components,
without CharacteContext. Setup now supports that rig directly, discovers matching
Character Stats by prefab/Avatar references, and deduplicates their attack entries.
The setup fixture now passes 7 checks, including a standalone Rector prefab with
no gameplay context added. Editor compilation and the required runtime build both
passed (0 errors, 80 existing warnings); see
`../BuildArtifacts/hitbox-model-setup-build.txt`.

### Defensive Parry timeline timing (2026-09-19)

`DefensiveParryTimelineTests.RunSmokeChecks()` exercises draft Undo/Redo/Revert,
isolated asset-specific save and round trip, unchanged Skill data and non-timing
profile fields, external profile/binding conflicts, invalid ranges, inclusive
runtime endpoints, main-clip coordinate mapping with a cutscene offset, and the
Rector profile binding. The report is `../BuildArtifacts/block-timeline-tests.txt`.
Six checks passed; Unity Editor compilation and `CheckAssemblyBuild.ps1` passed
(0 errors, 80 existing warnings). This change is Editor-only; no new combat
Play Mode regression run was performed.

The combined regression run passed all 27 checks (6 Parry timing, 14 Hitbox
authoring, 7 setup). The open Rector timeline reported `Rector_Skill_1`,
`RectorCharge`, range `0-0.62`, Parry track visible, and no unsaved draft. Production
Rector profile and Skill files remained unchanged. Console inspection found no
Parry timeline errors; existing Odin `VFX Source` group errors in the untouched
`SetAnimationVfxData` Inspector and a URP shadergraph load error remain separate.

Manual authoring check: open Rector Skill 1 in Animation / VFX, drag both edges of
Parry Window, scrub forward/backward and loop, Undo/Redo, then Revert. Confirm that
the window turns green only inside the configured range and the profile remains
unchanged before Save Parry. Check Save/Discard/Cancel on source changes and window
close, and use a copied profile to test shared-profile saves without changing
production timing. Cutscene VFX and Basic Melee combo entries must not expose this
as their own defensive window. Preview uses only the existing animation/VFX session.

### Skill-owned Parry Profile sub-assets (2026-09-19, superseded by inline settings)

The current Parry authoring contract supersedes shared attack profiles: each enabled
Skill owns its `DefensiveBlockAttackProfile` sub-asset. Add Parry remains a draft
until Save, foreign profiles are copied, and the Inspector binding is read-only.
Defender profiles remain character-owned. Run
`DefensiveParryTimelineTests.RunSmokeChecks()` for 12 checks, including Add draft
Undo/Redo/Revert, creation only on Save, one sub-asset per Skill, independent Skill
duplication, legacy/foreign-profile copies, idempotent migration, conflict detection,
and preserving open unsaved timing drafts during ownership migration.

All 33 combined checks passed (12 Parry, 14 Hitbox authoring, 7 setup). Unity Editor
compilation and `CheckAssemblyBuild.ps1` passed: 0 errors, 80 existing warnings.
Reports: `../BuildArtifacts/block-timeline-tests.txt`,
`../BuildArtifacts/block-subasset-build.txt`, and
`../BuildArtifacts/block-subasset-migration.txt`.

Rector Skill 1 now binds its embedded `Parry Profile`. Migration preserved every
attack setting, left the external RectorCharge and defender GuardSetting files
unchanged, and retained the open timing draft without saving it. The stored window
remains 0–0.62. Unity also serialized the already-default Hitbox anchor fields in
the containing Skill file; no Hitbox placement values were changed. The production
configuration command uses the owned profile so it cannot reintroduce the legacy
external binding. No new combat Play Mode regression run was performed because
runtime execution was unchanged.

Parry context-menu follow-up: right-click authoring now exposes Parry commands in
the same menu as Hitbox/VFX. Unity Editor compilation passed. Menu inspection in
the live Rector window confirmed the existing-window Open/Close commands and
preserved its unsaved draft; a transient Skill without a profile exposes Add Parry
Window Here. No runtime build was repeated for this Editor-only menu wiring.

The upper Parry panel was subsequently removed. Save Parry, Revert Parry, legacy
Embed Profile on Save, and conflict/validation notices now live in the Parry
context menu. The timeline row marks pending changes with an asterisk. Unity
Editor compilation passed; this UI-only change does not alter runtime or asset data.

### Hitbox workspace and timeline dragging (2026-09-20)

Hitbox mode now uses a compact character/attack header, a payload/group/shape browser,
and a separate selected-shape inspector. Its browser and inspector scroll independently
while transport and timing stay at the bottom. Setup metadata is under Setup...;
VFX authoring controls and duplicate source summaries are no longer shown in Hitbox
mode. The Animation / VFX window source was compared byte-for-byte with the pre-change
baseline and is unchanged.

All 23 Hitbox checks passed (16 authoring, 7 setup). Added coverage verifies atomic
whole-window movement, unchanged duration, clipping at 0/1, stable damage/knockback
association across shared payloads, Undo/Redo, and timeline coordinate mapping.
Unity Editor compilation and CheckAssemblyBuild.ps1 passed (0 errors, 80 existing
warnings); the build report is `../BuildArtifacts/hitbox-ui-build.txt`.

Actual MouseDown/MouseDrag/MouseUp events were sent to a temporary editor window
at 850x670. Continuous scrubbing reached both intermediate and final times, body
drag moved both endpoints, edge drag resized the interval, and mouse capture was
released. The source Skill JSON remained unchanged; the test draft was discarded,
preview stopped, and the temporary window closed. Results are in
`../BuildArtifacts/hitbox-ui-input.txt`. The final wide workspace capture is
`../BuildArtifacts/hitbox-ui-redesign.png`. No scene or combat asset was saved by
the UI check, and no combat Play Mode behavior was changed.

### Hit management in the Hitbox timeline (2026-09-20)

Right-click an empty position to add a Hit; right-click its bar to duplicate,
delete or assign groups. The selected Hit exposes timing, damage and knockback;
More settings opens policy/curve/reaction fields in the right inspector.
Only a focused timeline accepts Delete/Backspace, and never during text editing.
Composite duplication clones each affected payload's own complete step by stable
marker ID and selects a non-overlapping free interval. No available gap or invalid
timing disables duplication. Shared timing changes still require valid groups in
every affected payload before Save.

All 27 checks passed (20 authoring, 7 setup), including per-payload duplicate data,
Undo/Redo, no-space rejection, incomplete timing rejection, add/group assignment as
one undo action, safe Delete focus, and save/reload of duplicated step settings.
Reports: `../BuildArtifacts/hitbox-authoring-tests.txt` and
`../BuildArtifacts/hitbox-setup-tests.txt`. Unity Editor compilation passed;
CheckAssemblyBuild.ps1 passed with 0 errors and 80 existing warnings
(`../BuildArtifacts/hit-management-build.txt`).

A temporary 1000x760 window received real MouseDown/MouseDrag/MouseUp and Delete
events: duplicate selection, duration-preserving drag, focused removal and scrubbing
passed. Source payload/clip JSON remained unchanged. The draft was discarded,
preview stopped and window closed. See `../BuildArtifacts/hit-management-ui-input.txt`
and `../BuildArtifacts/hit-management-ui.png`. The main Animation / VFX source file
still matches its pre-change SHA256. No production asset or scene was saved, and
runtime combat behavior was not changed.

### Dragging bones into Hitbox attachment (2026-09-20)

The Bone dropdown also accepts one Hierarchy GameObject or Transform. Drops must
resolve beneath the current Follow root to the exact supplied transform; foreign
actors, persistent prefab assets, multiple objects and ambiguous paths are rejected.
Assignment reuses the existing world-pose-preserving anchor change and draft Undo.
All 22 authoring checks passed, including two new bone-drop checks for hierarchy
resolution, rejection, unchanged source data, pose preservation and Undo/Redo/Revert.
Unity Editor compilation passed. CheckAssemblyBuild.ps1 passed with 0 errors and
80 existing warnings (`../BuildArtifacts/hitbox-bone-drop-build.txt`). Authoring
results are in `../BuildArtifacts/hitbox-authoring-tests.txt`.

### Visual Bone Picker (2026-09-20)

The Hitbox Bone control now opens a picker with a projected skeleton from the
existing model pose, searchable names/paths, optional unweighted transforms,
orbit/pan/zoom, named views and explicit confirmation. Browsing or cancelling
does not edit the draft. Confirming uses the same validated anchor assignment
as Hierarchy drops, including pose preservation and Undo. The picker owns no
preview GameObjects, colliders, materials or animation playback. Source/model
invalidation, assembly reload and entering Play Mode close it.

All 24 authoring checks passed, including skeleton ancestor/socket filtering,
foreign-bone exclusion, root-relative projection, confirmation versus cancellation
and stale-draft rejection. Unity Editor compilation passed. CheckAssemblyBuild.ps1
passed with 0 errors and 80 existing warnings (`../BuildArtifacts/hitbox-bone-picker-build.txt`).
A live GR04 picker received mouse input: selecting head.x from the diagram, wheel
zoom and right-button orbit passed, while the Hitbox draft JSON remained unchanged.
Results: `../BuildArtifacts/hitbox-bone-picker-input.txt`; screenshot:
`../BuildArtifacts/hitbox-bone-picker.png`. No production asset or scene was saved.

### Simplified Bone Picker layout (2026-09-20)

Fingers and their children are excluded from both the picker list and diagram.
Weapon attachment roots are separate side buttons; meshes nested beneath them
do not become extra weapon buttons. Weapon coordinates no longer affect framing.
The default body diagram uses balanced display proportions for common body-bone
names, with twist nodes positioned along the limbs. Model pose restores actual
body coordinates, and unrecognized rigs fall back to actual coordinates.
All selections retain their original Transform/path; no rig pose or asset changes.

All 25 authoring checks passed. The two layout/collection checks passed again after
the final twist-position and weapon-root refinement. Editor compilation and
CheckAssemblyBuild.ps1 passed (0 errors, 80 existing warnings;
`../BuildArtifacts/hitbox-bone-layout-build.txt`). The live GR04 diagram was visually
checked and its detached Weapon.L button selected the original transform without
changing the draft. Input report: `../BuildArtifacts/hitbox-bone-layout-input.txt`;
screenshot: `../BuildArtifacts/hitbox-bone-picker-clean.png`.

### Bone overlap selection guard (2026-09-20)

The picker retains every joint/segment candidate under the pointer. Ambiguous
clicks (including double-clicks) open a bone-name/path chooser rather than applying
the first Transform. The selected branch draws last and labels avoid overlapping.
Targeted checks passed for coincident joints/overlapping branches, deterministic
hit candidates, preserved diagram identities, confirmation/cancellation and stale
draft rejection (`../BuildArtifacts/hitbox-bone-overlap-tests.txt`). Unity Editor
compilation and CheckAssemblyBuild.ps1 passed (0 errors, 80 existing warnings;
`../BuildArtifacts/hitbox-bone-overlap-build.txt`).

### Separate twist geometry (2026-09-20)

Twist branches now use detached parallel display segments beside the limb, with
both ends offset by 30 screen points per lane. Additional twist branches receive
separate lanes. Rendered segments and pointer hit testing share the exact same
start/end data. This changes display geometry only, preserving original transforms
and attachment paths.

Three focused checks passed: separate main/twist/extra-twist hit targets at zoom
0.25, 1, 4 and 12; existing ambiguous-hit detection; and diagram/source preservation
(`../BuildArtifacts/hitbox-twist-lanes-tests.txt`). Unity Editor compilation and
CheckAssemblyBuild.ps1 passed (0 errors, 80 existing warnings;
`../BuildArtifacts/hitbox-twist-lanes-build.txt`). The GR04 picker was visually
inspected, then actual mouse clicks selected arm_twist.r and forearm_stretch.r
directly without an overlap chooser or draft change. See
`../BuildArtifacts/hitbox-twist-lanes-input.txt` and
`../BuildArtifacts/hitbox-twist-lanes.png`.

### Weapon anchors follow the picker view (2026-09-20)

Weapon buttons now project from diagram-space side anchors through the same
orbit, scale and pan as the body. They clip at the canvas boundary and do not
stick to window edges. Projected weapon buttons that overlap use the existing
name/path chooser. No attachment paths or transforms change during navigation.

Three focused checks passed for weapon pan/zoom/orbit, separate twist picking,
and draft confirmation/cancellation (`../BuildArtifacts/hitbox-weapon-anchor-tests.txt`).
Actual GR04 mouse clicks selected Weapon.L after panning at zoom 0.8 and 1.2,
with unchanged draft data (`../BuildArtifacts/hitbox-weapon-anchor-input.txt`).
Unity Editor compilation and CheckAssemblyBuild.ps1 passed with 0 errors and
80 existing warnings (`../BuildArtifacts/hitbox-weapon-anchor-build.txt`).
### Filtered timeline source picker (2026-09-20)

Source Asset uses a searchable picker instead of Unity's unrestricted
ScriptableObject selector. Animation/VFX lists Skill, Melee Combo, Animation
Profile and Cutscene; Hitbox lists Skill and Melee Combo. Skills referenced by a
combo step with an Entry ID are hidden from the picker in both modes; select the
combo and use Entry instead. Filtering uses asset references, not names or paths.
Standalone skills and skills without a selectable owning step remain visible.
The same type filter rejects unsupported drag-and-drop assignments.
Selection still passes through the existing source-change draft guard.

Unity Editor compilation passed. A live asset inventory check found 46 supported
Animation/VFX sources and 38 Hitbox sources, including Rector_Skill_1, and rejected
an unrelated CharacterStats asset (`../BuildArtifacts/source-picker-checks.txt`).
CheckAssemblyBuild.ps1 passed with 0 errors and 80 existing warnings
(`../BuildArtifacts/source-picker-build.txt`).

After hiding combo execution skills, the live inventory contains 38 Animation/VFX
and 30 Hitbox sources (8 referenced skills hidden). Both modes retain all combos
and the standalone Rector_Skill_1; every hidden step is reachable through Entry.
Combo JSON is unchanged by discovery (`../BuildArtifacts/source-picker-combo-checks.txt`).
Unity Editor compilation and CheckAssemblyBuild.ps1 passed with 0 errors and 80
existing runtime warnings (`../BuildArtifacts/source-picker-combo-build.txt`).

### Timeline row visibility (2026-09-20)

Animation/VFX keeps required source lanes and hides unused optional rows. VFX
considers both cues and markers, including a combined cutscene reference;
Parry follows its enabled draft/profile; unmapped and unknown events keep Other
Events visible. Animation and empty-space context menus can add hidden content.
Missing track lookup returns -1 instead of misrouting to the last visible row.

Focused checks pass for adding/removing VFX and unknown markers, an empty skill,
required Hitbox visibility, Parry draft Add/Revert, background menu availability,
and Rector Heavy's Animation/Hitbox/Chain Window/VFX rows with unchanged combo
data (`../BuildArtifacts/timeline-visible-rows-tests.txt`). Unity Editor compilation
and CheckAssemblyBuild.ps1 pass (0 errors, 80 existing runtime warnings;
`../BuildArtifacts/timeline-visible-rows-build.txt`).
An inventory check also confirms that every existing marker maps to a visible
row across 57 source entries, including 4 combined cutscene entries.

### Combo Skills migration (2026-09-20)

Seven legacy combos (eight execution steps) now have root SkillDefinition
assets under `Assets/Data/Combat/ComboSkills`. Four Animation Profiles (Rector,
GR04, Roma, Milano) use the new basic-attack Skill slots. Migration preserves all
execution references, step IDs, chain windows and buffer rules; rerunning it does
not rewrite destination combo data. See `../BuildArtifacts/skill-combo-migration-initial.txt`
and `../BuildArtifacts/skill-combo-migration-checks.txt`. GameSetup's authoring
source selection was updated in memory; the dirty scene was not saved.

Runtime checks: 24 passed, including Basic Melee's opt-in Parry binding to the
actual hitbox runtime, interruption/buffer cleanup, continuation into a new step,
stale Parry request rejection, stable IDs, nested-combo rejection, costs, damage,
input buffering and root/nested module layouts (`../BuildArtifacts/melee-skill-smoke.txt`).
Seven character setup checks passed (`../BuildArtifacts/skill-combo-setup-tests.txt`).
Three authoring checks passed: correct root versus leaf saves and conflict rejection,
Rector Heavy timeline lanes, and representative character hitbox anchors/layouts
(`../BuildArtifacts/skill-combo-authoring-tests.txt`).

Unity Editor compilation and CheckAssemblyBuild.ps1 passed with 0 errors and 80
existing runtime warnings (`../BuildArtifacts/skill-combo-build.txt`). The new
combo root is sequenced through Basic Attack slots; paid multi-step Active Skill
sequencing is not introduced by this migration.
The live Rector Heavy window resolves through SkillComboVfxTimelineSource and
exposes Parry/Add Parry Window Here in its background menu
(`../BuildArtifacts/skill-combo-ui-check.txt`). The final Timeline view was
captured and visually checked (`../BuildArtifacts/skill-combo-timeline.png`).

### Legacy melee cleanup (2026-09-20)

Removed seven retired MeleeComboSO assets and their meta files after validating
all root/step references, stable IDs, chain windows and buffer rules against the
seven replacement Combo Skills. Removed the old type, import-only hitbox schema,
legacy timeline adapter and four one-time migration tools. Integration fixtures
now construct Skills directly; the obsolete migration-only assertion was retired.

The backup at `../.codex-temp/melee-legacy-cleanup-20260920` contains the retired
assets/scripts and meta files, profile snapshots, modified test/schema sources,
and SHA-256 manifests. The seven Animation Profiles were reserialized individually
to remove legacy slots (four previously populated profiles and three with only
null legacy slots). No scene save or project-wide SaveAssets was invoked.
The reference scan found no retired asset/script GUID references in serialized
assets, scenes or prefabs. All 15 retained combo/step asset files are byte-identical
to the pre-cleanup snapshot, including embedded payloads.

Validation: 23 melee runtime checks, seven character setup checks and 31 Hitbox
authoring checks passed. The seven Combo Skills/eight execution steps also pass
payload, required timeline and VFX validation. Unity Editor compilation passed;
CheckAssemblyBuild.ps1 passed with 0 errors and 80 existing warnings after running
with SDK access outside the sandbox. Reports:
`../BuildArtifacts/melee-legacy-cleanup{,-validation,-preserved,-runtime-tests,-setup-tests,-authoring-tests,-build}.txt`.

Separate Editor observations: the Console still reports existing Odin group
configuration errors for SetAnimationVfxData's VFX Source group and a URP shader
load error; these are not C# compilation failures. A broad dependency hash scan
also observed Rector_MAt.mat's head-direction properties changing while the live
Editor was open. That unrelated material change was left intact; the byte-for-byte
preservation claim above is specifically for combat Skill assets.

### Timeline Save All Changes (2026-09-20)

Both Timeline tabs now share Save All Changes below their source/attack selector.
The coordinator preflights pending Hitbox, Parry and hierarchy VFX data before
writing the selected entry. The VFX snapshot is read without rebuilding hierarchy;
an unloaded entry preserves its stored cues. Dirty status includes VFX hierarchy
edits. Close/navigation confirmation uses the combined save, while Load / Sync
and Hitbox Revert remain scoped to their named sections. Timeline marker and
Chain Window edits retain their existing save-on-release behavior.

Five focused checks passed in `../BuildArtifacts/timeline-save-all-tests.txt`:
combined persistence and repeated-save stability, VFX dirty indication, unchanged
other combo Step/root files, invalid Parry/VFX and stale Hitbox rejection before
any writes, existing shape round-trip and conflict guards. Test assets are
temporary and removed afterward. No live character assets or scenes were saved
to exercise the button. Profile/Cutscene VFX sources now also save only their
owner asset instead of invoking project-wide SaveAssets.

Unity Editor compilation passed. CheckAssemblyBuild.ps1 passed with 0 errors and
80 existing warnings (`../BuildArtifacts/timeline-save-all-build.txt`).

The live Rector Heavy Timeline was captured and visually checked with the new
save bar and Saved indicator (../BuildArtifacts/timeline-save-all-ui.png).

### Inline Skill Parry settings and Contact mode (2026-09-20)

- Attack settings now serialize directly on `SkillDefinition.parrySettings` as
  `SkillDefensiveParrySettings`. The runtime `defensiveParry` accessor returns null
  when Can Be Blocked is disabled. Receiver configuration remains in
  `DefensiveParryActorProfile`; approach duration is now attack-owned.
- Migrated the two opted-in Skills, preserving every old attack field. Rector
  Heavy uses Contact; Rector Skill 1 uses Timed Approach with the saved 0.22 s
  duration. Removed both embedded profiles, the orphan `RectorCharge.asset`, the
  old attack-profile type and the sub-asset ownership helper. Backup and original
  JSON: `../.codex-temp/block-inline-20260920`.
- `CheckAssemblyBuild.ps1`: 0 errors, 80 existing warnings. Unity Editor script
  recompilation completed without errors.
- Timeline draft tests: 14 passed, covering Undo/Redo, Revert, enable/disable,
  mode/duration/stand-off, independent copied Skills, source conflicts, invalid
  windows and invalid Timed Approach values. Multi-window runtime tests: 4 passed.
- Melee integration: the 23 existing checks passed. The new close-range Contact
  test stages an accepted guard, dispatches HitStart through Animancer, intercepts
  the live hitbox once, preserves player HP and interrupts the melee combo. Timed
  Approach still requires movement planning. This is an Edit Mode runtime rig,
  not a claim that the complete interactive Play Mode scene was replayed.
- Production checks: 8 passed plus 9 existing geometry/animation/camera checks.
  The old production assertion assumed step 2 was always excluded; it now accepts
  the existing authored multi-window bindings and checks invalid step sentinels.
- Source comparison confirms unchanged non-Parry data on both Skills and unchanged
  receiver data except removal of the migrated duration. Unity also materialized
  the previously absent disabled/empty Combo defaults on Rector Skill 1.
- Reports: `../BuildArtifacts/block-inline-migration.txt`,
  `block-migration-preservation.txt`, `block-timeline-tests.txt`,
  `block-inline-validation.txt` and `block-inline-runtime-build.log`.
- Save All integration: both final Edit Mode checks passed, including saving the
  mode/duration/stand-off together with Hitbox and VFX, leaving other assets unsaved,
  and rejecting invalid/conflicting drafts before writes. See
  `../BuildArtifacts/block-inline-saveall-final.txt`. An intervening run entered
  Play Mode and rejected Editor-only scene dirty calls; these two checks were
  rerun after returning to Edit Mode. No scene was saved.

### Timeline Space transport and bidirectional scrubbing (2026-09-20)

Unity Editor compilation passed. Three regression checks passed for signed drag
motion and endpoint clamping, crossing backward/forward between the main clip
and cutscene, and cancellation on focus loss/source stop. Live EditorWindow input
checks passed for Space tap/repeat/Play/Pause, left/right mouse drag, Space-first
release without absolute-scrub fallthrough, and the text-entry shortcut guard.
The check restored the original playhead after testing. Report:
`../BuildArtifacts/timeline-space-controls.txt`.
Only Editor scripts changed; the runtime-only CheckAssemblyBuild scan was not
rerun because it excludes these files. Preview uses the existing deferred sample
path; no new runtime playback or asset-saving operation was introduced.

### Space scrub without a mouse click (2026-09-20)

The Timeline now requests MouseMove events. Hold Space and move the pointer left
or right; no mouse button is required. A 3-pixel threshold distinguishes pointer
jitter from intentional scrubbing. Repeated Space keydowns retain the initial
pointer/playhead origin; release remains paused after movement. Text-entry and
focus guards remain in place. The earlier click-drag instructions are superseded.
Unity Editor compilation and all three shortcut regression checks passed. Live
input checks sent no mouse clicks and passed backward/forward movement, repeat,
release, tap/jitter Play-Pause and text editing guards. Original playhead restored.
Report: `../BuildArtifacts/timeline-space-no-click.txt`. Editor-only change; the
runtime assembly scan does not include the modified scripts.

### Shared Enemy Base Parry component (2026-09-20)

Moved Rector's added `DefensiveParryAttack` to `Enemy_Base.prefab` with
`PrefabUtility.ApplyAddedComponent` and bound the Base Context reference. Verified
the Base and all four dependent enemy variants: exactly one enabled component,
Context bound, and inherited on each variant. Existing Skill settings and windows
were not changed. No scene was saved; interactive Parry behavior was not replayed.
No C# source changed, so the runtime assembly build was not needed.
Report: `../BuildArtifacts/enemy-base-block-validation.txt`.
Original prefabs and metadata: `../.codex-temp/enemy-base-block-20260920`.

### Selectable Parry test scene and Roma Player (2026-09-20)

- `RectorDefensiveParry.unity` now contains four Enemy choices (Rector, GR04 and
  the two regular enemy variants), with 5/3/3/3 execution Skills respectively.
  The scene roster overrides Player to Roma and retains Aires in the other slots.
- Unity loaded the new runtime/Editor scripts. Two focused Editor checks passed:
  switching Enemy selects its own Skill and rejects foreign/invalid selections;
  catalog generation includes melee steps and Skills, excludes combo containers,
  and preserves scene-authored custom choices.
- Reloaded the saved test scene and verified the Roma reference, catalog and
  nonempty Skill references. The active GameSetup scene and its dirty state were
  preserved. The upgrade changed only the requested test scene, not production
  Skill/prefab/party configuration assets.
- `CheckAssemblyBuild.ps1`: 0 errors, 80 existing warnings. The initial sandboxed
  build could not read the Windows SDK; rerunning the same script with access to
  the installed SDK passed. Report: `../BuildArtifacts/block-test-selector-build.log`.
- Selection/scene report: `../BuildArtifacts/block-test-selector-validation.txt`.
  Original test scene: `../.codex-temp/block-test-selector/RectorDefensiveParry.before.unity`.
- Interactive Play Mode combat and Game View visual verification were not run:
  GameSetup had unsaved edits. Open the test scene after preserving those edits,
  select Rector/GR04 and several Skills, cast, change selection mid-cast, and verify
  fresh actors/HP and release of old Parry/camera state. Test Parry-off Skills too.
  The old full Rector regression suite has fixed trial expectations and is not a
  general pass/fail suite for arbitrary selected Enemy/Skill pairs.

### Parry test panel cursor access (2026-09-20)

The scene-local harness now starts in mouse/menu mode. F1 toggles gameplay control;
Cast Skill returns to gameplay. The harness runs after the camera, releases the
cursor while its panel is open, and suspends only the Player action map so panel
clicks do not also fire, aim, move or turn the camera. It clears held input and
restores the previously active map on resume/reset/disable without enabling a map
that was already inactive. No production camera or Player input code changed.
`CheckAssemblyBuild.ps1` passed with 0 errors and 80 existing warnings; see
`../BuildArtifacts/block-test-cursor-build.log`. Full interactive Play Mode cursor
verification remains outstanding while the open GameSetup scene has unsaved edits.
Unity Editor loaded the change. The action-map suspension/restoration check and
both existing selection/catalog checks passed. The input fixture explicitly binds
its action map because Edit Mode does not run PlayerInput.OnEnable. Report:
`../BuildArtifacts/block-test-cursor-validation.txt`.

### Aires airborne Parry recoil (2026-09-20)

Reproduced in the live selectable fixture with Roma, Aires, GR04 Heavy Contact at
1.5 m. Before the fix, Aires' root jumped from 0.0833 m to 1.3083 m at Impact;
feet reached approximately 2.57 m. Temporarily disabling only the companion CC
kept its root at 0.0833 m while the airborne animation remained, isolating two causes.
The full Generic recoil source clip lifts both feet above one metre. Its import
settings were restored byte-for-byte after testing an inapplicable Feet-root option.

Companion recoil now uses the already-swept NavMesh position directly; self guard
retains CharacterController.Move. The animation profile supports an impact range
with compatible 0–1 defaults. Aires is authored to 0.55–0.68, preserving durations,
Parry windows, damage and HitLag. Existing production settings are preserved by
Configure; newly created Aires animation profiles receive the grounded range.

Three Editor checks passed: Begin feet, Impact supporting foot across 61 samples,
and nearby solid landing support. `CheckAssemblyBuild.ps1` passed with 0 errors and
80 existing warnings (`../BuildArtifacts/block-grounding-build.log`). Source traces:
`block-aires-height-before.csv` and `block-aires-no-cc.csv` under `../BuildArtifacts`.
Original profile/import metadata: `../.codex-temp/block-grounding`.

Live replay of Rector Skill 1 Timed Approach at 8 m passed: Parry impact occurred,
root height stayed at 0.0833 m and the highest supporting-foot position was approximately 0.23 m.
GR04 Contact replay at 1.5 m and 3 m did not reach Impact: it reported
`Missed: Player contacted before guard`. This is a remaining contact-order/eligibility
investigation, not a passing end-to-end Contact regression. The recoil movement
change occurs only after Impact, and the Begin/Loop pose was not changed.
Reports: `../BuildArtifacts/block-grounding-playmode.txt`,
`block-grounding-close-contact.txt`, and `block-aires-height-after.csv`.
The original Enemy/Skill/distance/auto-block selection is restored after replay and
the test scene is left playing with the mouse released. No scene was saved.

### Rector Heavy close Contact guard (2026-09-20)

Reproduced on the selectable Play Mode fixture: Rector Heavy at 1.5 m and 2 m
accepted the guard, but its root-motion lunge passed Aires before HitStart.
The frontal interception check rejected the attack and Player lost 9.43396 HP;
4 m succeeded. Traces: `../BuildArtifacts/block-close-before.txt` and
`block-close-before-detail.txt`.

Contact guards now cap their forward offset at the attacker's position on arrival
and hold that offset for the session. Both root-motion adapters ask the actor's
context-owned DefensiveParryAttack to constrain forward movement at a ready guard.
This applies only to the accepted Contact window and releases on resolution,
cancellation, or window closure. Pending departure, Timed Approach, already-passed
actors, retreat, and lateral misses are not clamped. Actual hitbox interception
and already-applied damage rejection still decide success; no asset timing changed.

Validation passed:

- `CheckAssemblyBuild.ps1`: 0 errors, 80 existing warnings; Unity Editor compiled.
- Seven contact-order/geometry checks and all 24 Melee Skill integration cases.
  The integration case checks ready/pending guard, Timed Approach bypass, and release.
- Live Rector Heavy at 1, 1.5, 2, and 4 m: one Parry success and zero Player HP loss.
- Live Heavy at 1.5 m without Parry: zero successes and 9.43396 HP loss.
- Live Rector Skill 1 Timed Approach at 8 m: one success and zero Player HP loss.

Console also reported two URP AutodeskInteractive shadergraph load errors during
asset refresh. They are outside the changed Parry code; the console is not clean.

Reports: `../BuildArtifacts/block-close-build.log`, `block-close-report.txt`,
`block-close-detail.txt`, `block-close-controls.txt`, and `melee-skill-smoke.txt`.
The original Enemy/Skill/distance/auto setting was restored with the mouse released.
No scene or gameplay asset was saved. GR04 Contact was not replayed in this fix;
the earlier GR04 limitation is not marked as resolved by the Rector results.

### Close-range Timed Approach (2026-09-21)

Rector Skill 1 at 1.5 m was rejected because the authored 1.6 m stand-off in front
of a guard placed at least 0.8 m ahead of Player required the attacker to move
backwards. The planner now retains the current attacker position for a close
frontal start. The existing motor still owns the full authored duration, animation,
hitbox suppression, cancellation and grounded endpoint validation. Facing away or
already being behind the guard remains invalid. No Skill or profile asset changed.

`CheckAssemblyBuild.ps1` passed with 0 errors and 80 existing warnings, and Unity
Editor compilation completed. Seven Contact geometry/order checks and all 24
Melee integration checks also passed. The persistent Timed Approach harness now
includes 1.5/2 m starts and the production 0.22 s duration, comparing displacement
at Impact before knockback; its full duration/distance matrix was not run here.

Focused production Play Mode replay passed at 1.5, 2, 4 and 8 m: one Impact,
zero Player/Ally HP loss, exact planned endpoint, and released guard reservation.
Close starts moved 0 m before Impact; 4/8 m starts moved approximately 1.56/3.88 m.
Game-clock acceptance-to-Impact times were 0.224–0.230 s for the authored 0.22 s
duration (completion on the next frame). The initial external observer measured
wall time between Editor callbacks and under-reported one trial at 0.199 s; the
replay uses frame game time to match the runtime clock instead.

Planning checks confirmed close acceptance plus rejection for missing ground,
facing away, and an attacker behind the guard. Reset before Impact produced no
success and released the reservation; without Parry the original attack still
damaged Player. Reports: `../BuildArtifacts/timed-close-build.log`,
`timed-close-playmode.txt`, `timed-close-initial-playmode.txt`, and `melee-skill-smoke.txt`.
The original fixture selection is restored after replay; no scene was saved.
Console still contains the URP AutodeskInteractive shadergraph load errors noted
above; these were not changed by this fix.

### Parry camera jump while walking backwards (2026-09-21)

Reproduced with Rector Skill 1 at 8 m using the real PlayerMovementCC move input.
The Parry shot's sphere cast treated Player as an obstacle when Player walked into
the ray from the snapshotted shot origin. At near-full shot weight, the maximum
observed camera displacement between frames was 2.769 m versus 0.026 m while still.
A temporary runtime mask experiment excluding Player reduced it to 0.029 m; the
mask was restored before implementing the fix.

The Parry camera now filters its own Player controller and descendant colliders
from all sphere-cast hits, then chooses the nearest remaining obstacle. It uses
a reusable buffer and an all-hits fallback if that buffer fills, so ignored Player
colliders cannot hide a wall. The shared follow/aim collision mask is unchanged.

Validation:
- `CheckAssemblyBuild.ps1`: 0 errors, 80 existing warnings; Unity Editor compiled.
- Three new Editor obstacle checks passed: root/nested Player exclusion, nearest
  solid wall behind Player on the same layer (including trigger filtering), and
  a wall behind more than 16 Player colliders. Existing shot-owner cleanup passed.
- Live stationary/backwards movement trials both blocked successfully. After the
  fix, maximum near-full-weight camera steps were 0.029/0.047 m respectively, with
  zero Player obstacle hits. The original runtime mask remained -1 throughout.

Reports: `../BuildArtifacts/block-camera-before.txt`, `block-camera-before.csv`,
`block-camera-exclude-player.txt`, `block-camera-after.txt`, `block-camera-after.csv`,
and `block-camera-build.log`. Run the focused checks via
**Tools > RB > Defensive Parry > Run Camera Obstacle Tests**.
The fixture selection was restored, move input cleared and mouse released. No
scene or gameplay asset was saved. The existing URP AutodeskInteractive shadergraph
load errors remain unrelated to this camera fix.

### Opt-in real-play Parry diagnostics (2026-09-21)

Follow-up fix for the MapRun capture: companion placement resolves the enabled
context CharacterController instead of Aires' animated `root.x/Position` collider.
`DefensiveParryGroundingTests.Run` passes all 4 checks, including animation-independent
footprint selection, a clear floor, wall rejection, missing-floor/trigger rejection,
and compatibility fallback. The landing-support reflection test now resolves its
two-argument overload explicitly after diagnostics added a second overload.
Play Mode checks with production Roma/Aires/Rector in the regression scene pass
Rector Skill 1 and Heavy at both 1.5 m and 5.4 m: Aires chosen, one confirmed impact,
zero Player HP loss, zero change in Ally root Y, and guard cleanup complete in all
4 trials. Results: `P:/Game_RB_Project/BuildArtifacts/block-stable-body-playmode.txt`.
Runtime build: 0 errors / 80 existing warnings; Editor compilation passed. The
dirty GameSetup scene is retained, and no prefab/profile/scene asset is saved.
The user's next MapRun session should confirm the reported location-specific case.

Placement trace follow-up: command/snapshot logs now report the actual static
guard candidate checks (NavMesh snap/footprint, landing-floor query, collider
identity and penetration, reservation scoring, and final world tolerance).
`CharacterPlacementResolverTests.PlacementTraceNamesObstructionWithoutChangingResult`
and `PlacementTraceIdentifiesMissingNavMeshWithoutChangingResult` passed in the
Editor, comparing traced and ordinary resolution. `CheckAssemblyBuild.ps1` passed
with 0 errors / 80 existing warnings; Unity Editor compilation also passed.
Real-game reproduction in MapRun is left to the user's next capture. No Parry
eligibility thresholds, profiles, prefabs, or scenes were changed for this trace.

`InterruptionCommandController.logDefensiveParry` defaults off. Enabled commands
capture the enemy cast/window and companion readiness before selection; guard and
attack lifecycle events correlate by attack instance and request ID. A capture-only
context-menu/panel action does not issue a command. The test harness owns the same
toggle across Player resets. Console records are also appended to a per-play-session
file under `Application.persistentDataPath/Diagnostics`; file failures leave Console
logging active. No gameplay eligibility rule, prefab default or combat setting changed.

`CheckAssemblyBuild.ps1` passed with 0 errors and 80 existing warnings; Unity Editor
compilation passed. The runtime smoke replay verified disabled capture creates no
session, closed-window rejection, a deliberately reserved companion snapshot, one
successful Timed Approach and cancellation before Impact. The resulting file
contained acceptance, arrival, approach, confirmed Impact, successful/unsuccessful
cleanup and execution reset records. One hundred readiness polls plus a disabled
write appended no bytes. Final presentation changes distinguish capture snapshots
from attempts and identify closed attack gates before describing timed planning.

Reports: `../BuildArtifacts/block-diagnostics-build.log` and
`../BuildArtifacts/block-diagnostics-smoke.txt` (includes the generated session path).
The user's dirty `GameSetup` scene was preserved. The test scene was loaded only
in Play Mode via `LoadSceneInPlayMode`, then Play Mode stopped to restore GameSetup;
no scene or gameplay asset was saved. The pre-existing URP shadergraph load errors
were not changed by this work.

## Close-range Weapon Aim and Hurtbox Sweeps (2026-09-21)

`Tools > RB > Third Person > Run Aim Regression Checks` runs 14 Edit Mode
checks from `ThirdPersonAimRegressionChecks`: camera and muzzle filtering of
movement capsules/unmapped actor colliders, exact arm convergence, world cover,
legacy actors without hit zones, and exact forward near targets. Both root and
nested `CharacterColliderRefs` layouts are covered. Temporary objects/scenes are
removed without saving the current scene.

For an actual projectile check, enter the Rector defensive-block test scene,
stand close to the enemy, aim at its arm, and pause Play Mode. Run
`Tools > RB > Third Person > Run Live Aim Shot Checks`. This spawns ten
zero-spread weapon projectiles through `WeaponProjectileSpawner`, drives their
real physics and impact code, and requires damage plus normal bullet despawn at
both the equipped weapon speed and 200 units/second. Use the normal non-piercing
weapon and a test enemy with more than 100 HP. The check restores enemy HP and
physics simulation mode; it does not spend weapon ammo. Physics steps and impact
callbacks run in Play Mode, not simulated Edit Mode.

The reported pose reproduced two failures before the fix: the camera selected
`CharacterPosition` instead of a damageable hit zone (zero damage), and a correctly
aimed 50-unit/second bullet skipped `HitZone_Arm.R` between 0.02-second physics
steps (0/5 impacts). After the fix all ten arm shots damaged and despawned.
Additional live checks passed for cover before the target (zero damage), cover
behind it (target damaged), piercing without duplicate damage in the same step,
and reuse of the same pooled projectile. `CheckAssemblyBuild.ps1` passed with
0 errors and 80 warnings; Unity Editor compilation passed. Reports are in
`../BuildArtifacts/aim-hit-zone-build.log` and
`../BuildArtifacts/aim-hit-zone-regression-report.md`.

## Independent skill placement timing (2026-09-24)

`SkillPlacementTimingTests` covers Legacy Chain/Interruption compatibility,
Custom timing independence from Cast Point, shared HitStart selection, independent
missing-marker fallback, invalid normalized times, and diagnostic pose evaluation
when a rendered frame crosses the placement beat after a rotated Utility lead-in.
Run this fixture in EditMode when the Editor test runner is responsive.

Validation for this change: `CheckAssemblyBuild.ps1` passed with 0 errors and
93 warnings; full output is `../BuildArtifacts/placement-timing-build.log`.
Unity Editor compilation succeeded and the Editor assembly contains the new test
fixture. The Pipeline async test runner stalled for `SkillPlacementTimingTests`;
its cancel command also timed out, so no test-pass result is claimed. No Play Mode
combat validation was performed. The task's pending test replay request was
removed after verifying its filter, to avoid replaying it on a later domain reload.

Before adopting explicit timing on production skills, verify a slash with Cast
Point before Placement Point, a placement point before Cast Point, a multi-hit
clip selecting its first HitStart, and an interrupted cast. Check that the
payload/damage window/Chain continuation timing stays unchanged while S changes.

### Placement Point timeline authoring (2026-09-24)

The main-skill Animation / VFX timeline now exposes Placement Point separately
from Cast Point, including set-at-playhead, marker drag, and row context actions.
The placement tests also cover lane binding independence, one-step Undo/Redo of
mode and time, fallback labels, and combined main/cutscene source isolation.
The existing optional-row test includes the new row.

Validation: Unity Editor compilation passed. Invoking the fixture methods
directly in the live Editor (including all parameterized cases), plus
`TimelineHidesEmptyOptionalRowsAndKeepsUnmatchedEvents`, passed **14 cases** with
**0 failures**. This bypassed the previously stalled async Test Runner; report:
`../BuildArtifacts/placement-timeline-tests.txt`. `CheckAssemblyBuild.ps1` passed
with **0 errors, 93 warnings**; log: `../BuildArtifacts/placement-timeline-build.log`.
The open Aires_Skill_1 timeline was confirmed to expose Cast Point, Placement
Point, and Hitbox lanes. No Play Mode combat validation was performed for this
editor change.

### Party Follow-Up root-motion placement (2026-09-24)

`PartyFollowUpPlacementTests` has 10 passing Edit Mode cases, invoked directly in
the live Editor. Coverage includes existing camera/static-warp behavior, moving
Placement Point while preserving A (including yaw), rejecting a wall between S
and A, missing trajectory data, and overlapping trajectory reservations until
release. Report: `../BuildArtifacts/party-combo-placement-tests.txt`.

`AiresAuthoredClipAlignsAtSavedPlacementPoint` is an explicit Play Mode smoke
check on the same fixture (call SetUp/TearDown around it). It samples the real
Aires prefab rig and `Aires_Skill_1` through the runtime sampler, then verifies
the resolved start plus sampled displacement reaches the requested A at the
saved normalized time 0.523154. It passed; report:
`../BuildArtifacts/aires-placement-playmode.txt`. This validates sampling and
placement geometry, not a full HUD-triggered combat execution. The Editor was
returned to Edit Mode without saving the open scene.

Unity Editor compilation passed. `CheckAssemblyBuild.ps1` passed with 0 errors
and 93 warnings; log: `../BuildArtifacts/party-combo-placement-build.log`.
Aires references its dedicated AlignPlacementPointToEventTarget profile; Feno
still references its existing PlaceNearEventTarget profile. During gameplay
playtesting, check the LateUpdate placement-drift diagnostic and confirm damage,
moving-target behavior, and cancellation after commit with the authored rig.

### Party Follow-Up jump height (2026-09-24)

Placement-aligned Party Follow-Ups now sample and play full XYZ root motion. The
legacy `TryGet` sampler stays planar; `TryGetWithVerticalMotion` caches separate
samples. `PreserveVerticalMotion` keeps the authored jump relative to a grounded
takeoff: contact alignment constrains XZ, airborne poses skip ground/NavMesh
support checks, and body/ceiling sweeps and reservations remain three-dimensional.
Takeoff and landing still require support. Playback passes the Y-suppression flag
as false, and the placement diagnostic includes vertical error.

Validation: 12 `PartyFollowUpPlacementTests` cases passed, including a jump higher
than the NavMesh sampling radius, a ceiling collision, and an unsupported landing.
Five focused shared-resolver regressions passed. The static-trajectory regression
initially collided with the open GameSetup scene's Plane at the test origin; it
passed when the existing origin colliders were temporarily disabled inside a
try/finally and immediately restored. Reports:
`../BuildArtifacts/party-combo-vertical-tests.txt` and
`../BuildArtifacts/party-combo-vertical-regression.txt`.

The explicit Aires Play Mode smoke check passed using the real rig/clip: peak
root Y was 3.128841m and Y at Placement Point 0.523154 was 0.4960847m. It also
verified that a subsequent planar sample keeps Y zero in a separate cache entry.
Report: `../BuildArtifacts/aires-vertical-playmode.txt`. This checks sampling and
placement geometry; full HUD-triggered combat playback still needs playtesting.
The Editor was returned to Edit Mode without saving the scene.

Unity Editor compilation and `CheckAssemblyBuild.ps1` passed (0 errors,
93 warnings); log: `../BuildArtifacts/party-combo-vertical-build.log`.

### Aires Combo rejected in Boss Rush

Reproduced through GameSetup -> Basement's Boss Rush 01 stage placard -> MapRun
boss room. A controlled break-entry combat event offered Aires, then the real
`PartyHudPresenter.TryUseFirstFollowUp()` path rejected it with `PlacementFailed`.
The boss's CharacterPosition capsule intersected the sampled trajectory after
the short Placement Point contact window (maximum penetration 0.5488744m).
Report: `../BuildArtifacts/aires-bossrush-penetrations.txt`.

Placement now honors the execution skill's character-collision bypass across
the whole root-motion trajectory, using the CC adapter mask or the standard
Player/Enemy/Ally mask for NavMesh actors. World obstruction, support and Combo
reservations remain checked. All 13 placement cases passed, including a body
crossing after contact, the identical path blocked by a world collider, and
an overlapping reservation. Report: `../BuildArtifacts/aires-bossrush-combo-tests.txt`.

Repeated the same stage/HUD path with the real loaded Aires and boss, positioning
the boss on valid central arena NavMesh and injecting only the break-entry event.
The game was running normally before invoking HUD input: Offered -> Starting ->
Executing -> Committed, root motion active with planar suppression false, observed
root rise 3.2429m, and execution released afterward. Report:
`../BuildArtifacts/aires-bossrush-hud-final.txt`. This validates the HUD execution
route, not physical keyboard input or earning break by dealing damage. Attempts
launched while the Editor was paused hit the unscaled start timeout on resume;
the final check waited for normal frame timing before input. The placement pose
diagnostic reported 0.1243m position drift and zero yaw drift at normalized 0.525.

Unity compilation and `CheckAssemblyBuild.ps1` passed (0 errors, 93 warnings).
Build log: `../BuildArtifacts/aires-bossrush-combo-build.log`. Exited Play Mode,
restored the original play-start scene setting, and left the editing scene unsaved.
## Shared character movement validation (2026-09-29)

The movement refactor is covered by these Unity Test Runner fixtures:

- `RootMotionCollisionTests`: 16 cases covering controller and body sweeps, nested
  bodies, walls, floor contact, corners, character exclusions, mask restoration,
  actual displacement and repeated motor resolution.
- `CharacterMovementIntegrationTests`: 17 cases covering walk/controller
  equivalence at walk and dash step sizes, knockback distance and mask retention,
  gravity/floor collision, missing-body authoring, and temporary instances of
  Player, Ally Helper, Ally Stryker and Enemy E GR 01 Variant prefabs. The cleanup
  adds checks for lookup/status reads without component creation, live replacement
  bodies, and preservation of an explicit actor root across context refreshes.
- `CharacterMovementOwnershipTests.NavigationAndAdapterLifecycleMatrix`: one
  Editor coroutine test that enters Play Mode in a temporary empty scene. It runs
  18 scenarios with fresh NavMesh data and actors: all six release orders for three
  owners, original stopped/axis settings, stop-only pauses, deferred autonomy,
  disabled/off-mesh restoration, initially disabled agents, pooling/stale tokens,
  adapter rebind, actual root-motion/knockback/airborne overlap, runtime component
  creation, and planar/full-Y/suppressed-Y adapter lifetime behaviour.
- `DefensiveParryTests.NestedKnockbackMotorMovesContextRoot`: existing regression,
  now with an authored collision body instead of relying on unchecked movement.

Run each fixture by name from the Editor Test Runner. The navigation matrix must
enter Play Mode; a NavMeshAgent does not join navigation simulation in Edit Mode.
Preserve unsaved scenes before starting and handle any Save dialog that blocks
the runner. Tests create temporary objects and do not save prefab changes.

All 35 reported tests passed, including the 18-scenario lifecycle matrix. The
required `Assets/Scripts/CheckAssemblyBuild.ps1` passed with 93 existing warnings
and 0 errors. This verifies collision/movement and navigation lifecycle behaviour;
it does not replace visual playtesting of every authored animation and map.

Legacy removal was validated with the same 35 tests and required build (93
warnings, 0 errors; `../BuildArtifacts/movement-legacy-build.log`). Collision
fixtures now call the two-argument `Move`; navigation fixtures bind their agent
once and call `PlaceOnNavMesh(position)`. The visual controller no longer binds
drivers to the vertical motor.

The nine prefabs containing `CharacterVerticalMotor` were saved through Unity to
remove its four unused driver/brain fields. Unrelated serialization changes were
restored from pre-migration backups; each prefab differs from that backup by only
the four removed entries. After reimport, Unity inspection found no stale fields
or overrides in the nine prefabs and five inheriting actor prefabs (four enemy
variants and `MinigunTerret_Summon`). The project asset text scan also found no
overrides for these field names or serialized calls to the removed binding API.
Movement integration tests were rerun against the migrated assets.

## StateHub owner and read-only API migration (2026-09-30)

Run the StateHub.Tests assembly in Edit Mode and StateHub.PlayMode.Tests in Play
Mode. The discoverable asmdef fixtures delegate to typed Editor fixtures because
gameplay remains in Assembly-CSharp. StateHubTestResults.Arm() optionally captures
Unity Test Runner callbacks across domain reload and writes official runner XML
to ../BuildArtifacts/StateHub-Runner.xml; this is not direct assertion execution.

Coverage includes the action policy and reasons, downed movement, Skill-only
locks with basic melee, tokens before Awake and independent source channels,
read-only views, query purity, explicit root/child references, idempotent life
commands, and faulting presentation subscribers. Runtime fixtures exercise
Auto/Semi/Burst reload interruption, immediate Semi fire, empty/config/stun/menu
restrictions, held-fire resumption, cancellation from a reload callback, actor
disable/enable, successful/failed FullBody dash interruption, UpperBody reload,
two UI screens plus a dialogue-style pause token, and destroyed target cleanup.

Compilation: CheckAssemblyBuild.ps1 passed with 0 errors and 93 warnings; log:
../BuildArtifacts/StateHub-Final-build.log. Unity also compiled Editor and test
assemblies. Hot Reload briefly reported the newly added notification type missing
before the full Unity asset refresh; full compilation resolved it.

Edit Mode: 18/18 passed (job e96c495439df4a69af4931499a543474).
Play Mode: 2/2 passed (job 66e19408611c45369774d52b9fb76b17), with official
runner XML exported to ../BuildArtifacts/StateHub-Runner.xml.

Static migration checks found no state-view TryChange/SetInitial/Tick callers or
external CurrentId assignments under Assets. Only StateMachine's private setter
is assigned inside StateMachine. Source/doc diff whitespace checks pass; Unity
prefab serialization retains its normal empty-field trailing spaces.

Debug migration changed 16 prefab assets. A second run reported Changed 0 assets,
Skipped 0. Serialized object/reference comparison found no original nonzero
references missing or changed; report:
../BuildArtifacts/StateHub-serialized-references.json. Legacy fields are retained.

In the RectorDefensiveParry scene, Player, Ally and Enemy owner snapshots, fresh
fire reload cancellation, stopped reload audio handles, and stun blocking were
checked using temporary runtime gun copies. Original gun assets retain their
shootInterruptsReload=false values. Player and Enemy basic melee started/stopped.
Helper hide/show retained HP, life and an external control token. No scene was
saved by these probes.

Authoring limitations: Aires_AnimProfile has no Light melee skill or fallback
combo, so that action is rejected by its owner. MinigunTerret_Summon has no death
clip; its animation callback logs an error. Notification isolation prevents that
error from aborting life commit. These profiles were not assigned new animations.
Visual transitions and perceived audio quality still need human playtesting.

Earlier MCP Test Runner attempts intermittently timed out during domain reload.
Those attempts are not counted as passes, and direct assertion calls are not
substituted for Play Mode acceptance.

Final live probes: Player Dash start/cancel and Player/Ally Down, crawl admission
and Revive passed. Ally 1 has no DashSetting and correctly rejects Dash in its
owner; that authored Dash path remains unverified. A properly initialized turret
summon reached Dead/Despawning with one Died, CharacterDead and DespawnRequested
event despite the missing death clip, then disappeared after its despawn delay.
Enemy Die called twice yielded one Died event, 1,000 XP and three pickup objects
with no increase on the second call. This scene lacks XP/drop managers, so the
probe supplied temporary managers and an unpersisted attacker LevelSystem.
Report: ../BuildArtifacts/StateHub-runtime-acceptance.json. Exited Play Mode.

## Ally Combo camera investigation (2026-10-01)

### Repair

Feno's `Test.Feno.FollowUpTauntExecution` was rejected before presentation because
its Taunt payload requires `TauntApply` and its Skill Clip had no events. Added
that marker at normalized 0.40, after the existing Cast Point 0.35. Other clip,
cast, camera and slow settings are unchanged. Unity also serialized current
field defaults while saving this asset. Added two asset regression cases to
`PartyFollowUpCoreSmokeTests` for the Feno and Aires execution definitions.

### Compilation

Unity compiled the Editor test change; `EditorUtility.scriptCompilationFailed`
was false. No default Assembly-CSharp source changed, so the assembly build
script was not required. Console still contains the pre-existing URP
`AutodeskInteractive.shadergraph` import errors; this repair does not address them.

### Automated tests

Unity Edit Mode: **26 passed, 0 failed**, covering `PartyFollowUpCoreSmokeTests`,
`PartyFollowUpCameraHoldTests` and `PartyFollowUpPresentationTests`, including both new
asset cases. Result: `BuildArtifacts/ComboCamera/TestResult.json` in the workspace
parent directory. No new Play Mode Test Runner fixture was added or run.

### Runtime checks and limits

- In the RectorDefensiveParry Play Mode harness, the real executor accepted and
  committed Feno's Combo after repair. `TauntApply` dispatched once on replay.
  FOV moved between 90 and 86; world scale moved between 0.11 and 1.
- Aires also accepted and committed through the real executor, with FOV 90 to 86
  and world scale 0.11 to 1. Its reported missing zoom was not reproduced here.
- A runtime instance of the production CameraHolder prefab accepted direct Combo
  focus. Both the camera FOV and its rendered projection matrix changed and
  returned, so its physical-camera setting did not prevent zoom.
- Both profiles currently reduce FOV by only four degrees and skip camera focus
  beyond a player-to-ally distance of twelve metres. These are existing settings,
  not a confirmed explanation for the user's Aires report; they were not changed.
- This was measured runtime behavior in a harness, not a visual confirmation in
  the user's combat scenario or a full HUD-triggered Combo test. Those checks
  remain open. A cold first Aires probe stalled and cancelled; the warmed probes
  committed successfully. Do not use the cold probe as proof of a production bug.
- Runtime party overrides and probe objects were discarded on leaving Play Mode.
  Restored the original clean `Assets/Scenes/GameSetup.unity` scene.

Probe results are under `BuildArtifacts/ComboCamera`: `ActualFenoAfter.json`,
`ActualFenoTimeline.json`, `ActualAiresAfter.json` and `ProductionCamera.json`.

## AI target sensor architecture (2026-10-03)

### Compilation

`CheckAssemblyBuild.ps1` passed after the final runtime source changes with
**0 errors and 93 warnings**. Log: `../BuildArtifacts/AISensor-Build.log`.
Unity compiled the new Editor and test assemblies. The Console still reports
the existing URP `AutodeskInteractive.shadergraph` asset-loading error; no C#
compilation errors were reported after the final import.

### Automated tests

- `AITargetSensor.Tests`: **26 passed, 0 failed** on the final runtime sources.
  Covers registry discovery without colliders and above 64 actors, context
  ownership, shared parents, invalidation, pooled lives, memory, threat,
  selection locks and thresholds, deterministic ties, real LOS under Taunt,
  source refresh/fallback, and snapshot/event reentrancy.
- `SkillDefinition.Tests`: **69 passed, 0 failed** after the final changes,
  including the existing Taunt timeline and skill/cast regression cases.
- `AITargetSensor.PlayMode.Tests`: final revision passed **3/3**, 0 failed,
  0 skipped through Unity Test Runner on 2026-10-03 at 01:50 UTC. These tests exercised
  Enemy/Ally/Summon perception, wall/grace behavior, the production firing guard,
  source hide/re-enable, pause/hit-lag/world slow/exemption, authored prefab
  references and scan allocations. The added Behavior Tree blackboard, Down
  and additive-room unload assertions also passed with the final scoring and
  ownership changes. Results and Console evidence:
  `../BuildArtifacts/AISensor-PlayMode-Final.json`.
- An earlier attempt (job `dd41243c4ec645468d395f1480c7e06e`) timed out after
  domain reload. Once the Editor responded, the final run used Unity Pipeline
  MCP and completed successfully; the timed-out attempt is not counted.

### Prefabs and runtime measurements

Unity MCP inspected all **10 sensor prefabs** for owning context, actor root
layer and aim references. Their obstacle mask is now
`Default | Ground | Ground Y | Terrain` (151553), with triggers ignored.
Seven prefab assets required writes; three inherit the migrated settings.
All **11 scenes** were inspected through preview scenes: the **7 sensor
instances** inherit the corrected mask and needed no scene overrides.
The menu `Tools/RB/AI/Validate Target Sensors` checks missing/ambiguous owners,
empty LOS masks and incompatible actor/target layers. The final execution
reported **0 issues**.

Final passing Play Mode run, after warm-up, ten scans per sensor:

| Sensors | Total scans | Total CPU time | Managed allocation |
| --- | --- | --- | --- |
| 10 | 100 | 0.452 ms | 0 bytes |
| 50 | 500 | 5.482 ms | 0 bytes |
| 100 | 1,000 | 19.198 ms | 0 bytes |

These are synchronous Editor measurements from the instrumented fixture, not
a production frame-time budget. The
authored-prefab fixture uses real Enemy, Ally and turret prefab references
with autonomous behaviors suspended. Full unrestricted combat, visual aiming
and helper/room transitions in the actual gameplay scene still require
manual playtesting. The fixture validates the production firing guard and
blackboard event path, rather than an unrestricted Behavior Tree combat loop.

Console limitations: the turret reports a missing `ThirdPersonAimBoneMap`
(visual upper-body aim disabled), and the prefab probe reports missing
`ZLZ_CharacterVFX` for rendered visibility. A missing-script warning also comes
from the vFolders asset scan. These authoring/presentation warnings and the
existing URP import error did not fail the sensor tests; they were not repaired
by this validation run. No source code changed in the final rerun, so the
previous assembly-build result remains applicable. Unity reports no compilation
failure and has exited Play Mode; `RectorDefensiveParry.unity` is clean.

## Roma Combat Surge upgrade tree (2026-10-06)

Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings.
Unity recompiled runtime and Editor sources with no compiler errors. The existing
URP `AutodeskInteractive.shadergraph` AssetDatabase import error remains in the
Console; it is not a C# compilation failure and was not changed by this work.

Automated Unity Test Runner results (filters overlap; do not sum as unique tests):

| Mode / filter | Passed |
| --- | --- |
| Edit / RomaPassiveTree | 6/6 |
| Edit / Passive | 139/139 |
| Edit / Upgrade | 15/15 |
| Play / Passive | 5/5 |
| Play / RomaPassiveTree, final UI check | 1/1 |
| Play / Reload | 6/6 |

`RomaPassiveTreeTestFixture` covers nine-node/12-point prerequisites, all branches,
progress JSON save/restore/refund, independent minor upgrades/reset on root and
nested actor layouts, reserve conservation and rounding, full/empty/partial and
infinite reserve, Dash deduplication, successful-transfer quota and weapon switch.
It checks unique/out-of-order AttackIds, excluded hit sources, hits 5/10/15,
extension cap/expiry boundary, Redline threshold/floor/live damage/cleanup, ordinary
refresh and upgrade-change cancellation with idle Momentum preservation.

Runtime/UI: `RomaPassiveTreePlayModeTests.ProductionRomaTreeAndCombinedUpgrades`
loads the production Player/Roma fixture and an isolated in-memory progression
model. It fires the real weapon, runs full-magazine and per-bullet reload routines
with reserve transfer during reload, checks combined upgrade stats, pause/slow
time and disable/reactivate cleanup. Hit and PerfectDodge combat events are
supplied by the fixture; this is not an unrestricted combat playthrough. Existing
Passive and Reload Play Mode fixtures provide base-passive and movement/reload
regression coverage. The user's progression save is not modified.

The actual ActiveSkillScreen prefab was rendered at 1920x1080 with nine connected
nodes in three columns. All nine descriptions pass TMP overflow checks, and the
selected major-node drawer was visually inspected. The test writes
`../BuildArtifacts/RomaPassiveTree/Tree.png`; raw test results are in `Results.json`
beside it, and the assembly log is `../BuildArtifacts/RomaPassiveTreeBuild.log`.
Repeated authoring installation retained the definition GUID, stable tree/node
IDs, nine distinct rules and five distinct variables without duplicate nodes or
lost upgrade rules. Unity managed-reference serialization IDs can change when
the helper regenerates its recipe; those are not progression IDs.

Manual live combat, final node artwork, other screen sizes, animation feel and
balance remain for playtesting. The agreed numeric values are initial tuning.
The Editor was returned to Edit Mode and its previous time-scale setting.

## Shared weapon aim and model muzzles (2026-10-07)

Compilation: `CheckAssemblyBuild.ps1` passed with 0 errors and 110 warnings.
Unity finished compiling the Editor bridges and test assemblies without script
compilation errors. The build log is
`../../BuildArtifacts/WeaponAimMigration/final-build.log`.

Automated coverage:

| Suite | Result |
| --- | --- |
| Edit: WeaponAim, AICombatP0, StateHub, UnifiedWeaponPassives | 62/62 |
| Edit: PlayerPrefabGrouping, AllyEnemyPrefabGrouping | 23/23 |
| Final Edit rerun: WeaponAim | 6/6 |
| Play: WeaponAim, AICombatP0, StateHub, UnifiedWeaponPassives, PlayerPrefabGrouping, AllyEnemyPrefabGrouping | 85 distinct tests pass after targeted rerun |

The last combined Play run passed 84/85. One zero-spread assertion used
`Vector3.Angle` below float acos resolution; it was changed to compare normalized
vectors within 0.0001. All four WeaponAim Play tests then passed. Earlier AI
navigation deadlines were affected by the user's 0.1x toolbar time scale; they
passed at 1x after synthetic weapon fixtures also rebound their muzzle after Start.
The user's 0.1x setting and original scene were restored after testing.

`WeaponAimTestFixture` covers near/high/low aim convergence, shared Player/AI
spread, stability/movement/bloom, invalid or pooled target rejection, and the
existing 14 owner/hurtbox/world-cover cases. Production prefab Play tests equip
five configured guns on Player, Ally, Enemy and integrated turret; inspect real
projectile position/direction, require no ammo loss for missing muzzle/aim, check
left-hand/both-hands selection, unequip, and disable/reactivate rebinding. Model
replacement/restoration is exercised on visual-model definitions; an Enemy
definition referencing a complete actor prefab is not passed as a visual form.
The integrated turret also rejects incomplete guns instead of borrowing its muzzle.

Authoring: the five referenced weapon prefabs and turret visual have explicit
model-root `WeaponMuzzleBinding` components. Fourteen actor/test prefabs resolve
their aim source and no longer contain the retired actor FirePoint. Native asset
saves removed retired sway/anchor fields while preserving current serialized
values; the turret's retired bone-name override was removed explicitly.
`Tools > RB > Weapons > Validate Weapon Muzzles` reports exactly the four agreed
incomplete GunConfigs, with no other binding issues. These entries remain in the
project, and Rifle_GR02 remains in its shop catalog.

Runtime evidence is automated prefab simulation with navigation/input disabled
in weapon-specific cases, plus the existing AI/navigation suites. Gun geometry
was inspected to place muzzle transforms. Full manual combat, final animation
feel, balance, and shots while an animated barrel penetrates cover remain for
playtesting; projectile collision still owns cover impact. Raw final test evidence
is `../../BuildArtifacts/WeaponAimMigration/test-results.json`.


## VFX lifetime, pooling and session completion (2026-10-07)

Gameplay impact paths for DefensiveParry and TargetedDelivery now use VfxSpawner,
with positive explicit lifetimes on the normal game clock. Grenade, pre-cast and
status fallback spawns no longer bypass it. Retained animation/status/projectile/
pre-cast/cooperative-block references use VfxLease generation checks. Existing
animation cues default to Auto lifetime and Immediate session completion.

The pool stages clones inactive, resets rental state and applies configuration
before activation. It owns native particle stop actions and Cartoon FX clear
behavior on clones. IPooledVfxLifecycle supports effect-owned custom state;
VfxRigSpawnPlayer caches/releases its override controller. FinishParticles loops
can outlive a disabled/destroyed owner, detach without losing world pose and return
on their selected clock. Scene unload/pool disable cleans active rentals and tails.
Returns during parent disable defer hierarchy changes until LateUpdate. Tail
estimation uses base simulation/trail speeds to avoid applying world slow twice.

### Compilation

- Required CheckAssemblyBuild.ps1: **0 errors, 110 warnings**. Final log:
  `P:/Game_RB_Project/BuildArtifacts/VfxLifecycleBuild.log`.
- Unity compiled runtime, Editor and test assemblies. Final native probe reports
  `isCompiling=false`, `scriptCompilationFailed=false` and Play Mode stopped.
- Console is not clean: passive serialization-depth warnings, URP
  AutodeskInteractive.shadergraph load messages and an MCP reconnect warning
  remain outside this change. Snapshot is in `BuildArtifacts/VfxLifecycle/Console.json`.

### Automated tests

- **Edit Mode: 200/200 passed, zero skipped**. Includes 11 new VfxLifecycleTests
  plus AnimationTransitionRegressionRunnerTests, CommanParryRunnerTests and
  SkillCastArchitectureTests. Final job: `48e9c8a156514619a163fdc6d8fb7fa2`.
- **Play Mode: 4/4 passed, zero skipped** in VfxLifecyclePlayMode.Tests. Final job:
  `117e3294d99a40efaab8289efc48d9e7`.
- New coverage includes exact/estimated/clip lifetime, authoring round-trip and
  validation, preview deadline/session end, inactive configuration before OnEnable,
  reset/reuse and stale leases, repeated stops, loop groups/replacement, session
  isolation, anchor scale and status multipliers, migrated block/targeted spawn
  paths, spawn disable, owner destruction, pool/parent disable, originating-scene
  unload, pause/world slow and base-speed tail calculation.
- Early failures exposed a real hierarchy mutation during owner OnDisable; detached
  graceful followers and deferred returns resolve it. Edit-only lifecycle assertions
  were moved to Play Mode. A fixture's abstract context was replaced with EnemyContext.
  Production render capture uses game-time waits for game-time lifetimes, avoiding
  wall-clock/frame-delta mismatch around the render stall. No assertions were skipped.
- JSON evidence: `P:/Game_RB_Project/BuildArtifacts/VfxLifecycle/EditMode.json`
  and `PlayMode.json`. Tests are bridged from a dedicated test assembly to the
  default Editor fixture, matching existing project test organization.

### Runtime and visual checks

Play Mode rendered and reused actual Hit 11 orange arrow (block impact), CFXR
Lightning Impact and backlight_health.Aires_drop (targeted impact) prefabs. All
returned to the pool at their authored test deadline and reused the same instance.
The production Cartoon FX source's clear behavior remained unchanged across ten
rent/return cycles. Image: `P:/Game_RB_Project/BuildArtifacts/VfxLifecycle/production-vfx.png`.

The original RectorDefensiveParry scene was restored with `isDirty=false`; no scene
or production prefab was saved by this change. Full combat input playtesting and
art approval of each existing skill are not claimed: runtime checks used isolated
production effects and automated lifecycle/gameplay-entry fixtures. Newly exposed
Inspector controls and cutscene-to-main preview handoff still need a manual authoring
UI pass; data round-trip, entry preview and Editor compilation are automated above.

Documentation updated: PREFABS_AND_AUTHORING.md and SYSTEMS/SKILL_SYSTEM.md describe
lifetime precedence, session-end policy, pooling callbacks/leases and migration.

## Stat modifier scopes and shared stack math (2026-10-08)

### Compilation

- Required `CheckAssemblyBuild.ps1`: **0 errors, 110 warnings**. Existing compiler/dependency warnings remain; log: `P:/Game_RB_Project/BuildArtifacts/StatScopes/assembly-build.log`.
- Unity recompiled runtime, Editor and test assemblies successfully. The final native probe reported `isCompiling=false` and `scriptCompilationFailed=false`.
- Console still contains the existing URP AutodeskInteractive.shadergraph load errors. The two `Faulting life presentation` / `Faulting state view listener` exceptions are intentional exception-isolation assertions in `StateHubArchitectureTests`, matched with `LogAssert.Expect`; they are not compilation errors.

### Automated tests

- **Edit Mode: 104/104 passed**, zero failures or skips, across `StatScopes.Tests`, `PassiveComposition.Tests`, `UnifiedWeaponPassives.Tests` and `StateHub.Tests`. This includes 16 new scope/stack tests. Evidence: `P:/Game_RB_Project/BuildArtifacts/StatScopes/edit-mode-final.json`.
- **Play Mode: 16 distinct relevant tests passed across two runs.** The initial run passed 9/10; Roma's production passive reload test exceeded its real-time deadline with the user's `Time.timeScale=0.1`. Rerunning Roma and Reload groups at time scale 1 passed **8/8**, including two overlapping cases and six additional reload cases. Time scale was restored to **0.1**. Evidence: `play-mode-initial.json` and `play-mode-reload.json` in the same directory. The initial timeout is retained in the report.
- `ActiveSkillStatusEffectAuthoringSmokeTests.RunFromCommandLine()` also passed, covering status authoring round-trip and override channels.
- Coverage includes attack **163.8** and skill base **39**, modifier order, weapon binding/cache invalidation, layered crit and weapon stats, floor/caps/ammo rounding, shared stack math, status expiry/refresh/independent groups, dynamic passive stack handling, runtime/preview parity and repeatable migration. Scope validation also checks inherited status modifiers without rejecting an intentional zero Multiply.

### Runtime and prefab checks

- The production Player fixture fired a projectile with damage 163.8 and checked skill base 39; switching to another instance of the same GunConfig produced 143, and expiry/unequip returned damage to 100. Bound reload bonuses did not leak to the other instance.
- The upgrade milestone reload status applied its +50% bonus (attack 156, skill base 20), then correctly cleared on expiry/switch. Item removal, weapon changes and disable/enable were exercised without duplicate bonuses.
- WeaponAim Play Mode tests exercised Player, Ally, Enemy and Turret switching/pooling. A separate Unity MCP audit verified context-bound StatsHub and weapon references on `Assets/Prefab/Player/Player.prefab`, `Assets/Prefab/Player/Ally_Stryker.prefab` and `Assets/Prefab/GameEnemy/Enemy_Base.prefab`. Root/nested peer layouts are covered by the scope fixtures.
- The final native probe reported GameSetup scene unchanged (`isDirty=false`), Play Mode stopped and project scope validation returning no errors. The subsequent MCP editor-state resource was stale; it is retained as supporting evidence, not treated as a fresh readiness assertion.

### Migration and remaining checks

- Editor serialization migrated **28 assets** (one upgrade curve and 27 affix assets). Weapon-specific graph copies preserve original shared recipes/fragments and stable identifiers. A second apply and preview each reported **0 changes**, and scope validation returned **0 errors**.
- Before/after values are recorded in [migration-applied.json](../../BuildArtifacts/StatScopes/migration-applied.json); migration never compensates balance values automatically. Triggered kill/reload buffs are excluded from idle samples.
- This validates isolated runtime fixtures and representative prefab references, not a full manually played match or balance review. Newly exposed Inspector controls still need a manual visual authoring pass. Existing unrelated shader errors remain unresolved.
- Documentation updated: `SYSTEMS/WEAPON_SYSTEM.md`, `SYSTEMS/PASSIVES.md`, `PREFABS_AND_AUTHORING.md` and this validation record.

## Unity 6.3 LTS upgrade validation (2026-10-08, in progress)

ProjectVersion is 6000.3.25f1; URP/Core/Shader Graph resolved to 17.3.0.
The pre-upgrade checkpoint is b1d834aa (tag before-unity-6.3), and migration
work is on upgrade/unity-6.3-lts.

- Removed the invalid SerializeField attribute from CoverSystem.IsInCover,
  a computed read-only property with no serializable backing field. No field,
  public property, or gameplay behavior was removed.
- Removed duplicate standalone main-light shadow keyword directives from both
  forward passes of Toon City's TC_CustomToon and TC_CustomToon_Fade. The combined
  main-light/cascade/screen shadow variant directive remains intact.
- Unity's log reports a successful script build including Assembly-CSharp-Editor
  after the C# fix. The Editor then stopped servicing main-thread MCP requests;
  final domain readiness and successful test discovery are not yet verified.
- Initial pre-fix EditMode run: 0/266 passed, with missing Editor fixture types.
  This is blocked test infrastructure, not evidence of 266 gameplay regressions.
- ASP SmoothNormalTools model imports still require investigation (missing mesh
  keys for Noemi, Feno, Body.001 and Milano). Renderer-feature missing-script
  messages must be rechecked after successful domain reload. FBX zero-framerate
  import messages also remain unverified.
- PlayMode, shader visual checks, and a standalone player build have not passed
  validation yet. Do not treat the upgrade as certified.
- The first external assembly check failed with a locked ASPDemo.dll output.
  A fresh check uses a separate artifact root: ../BuildArtifacts/Unity63Final;
  its log is ../BuildArtifacts/Unity63Final-build.log (paths relative to project).

## ASP retirement and Unity 6.3 validation (2026-10-08)

The user requested removal of the old ASP shader instead of repairing its importer.
The rendering migration and retained art locations are documented in
PREFABS_AND_AUTHORING.md, "Rendering after ASP removal".

Compilation: CheckAssemblyBuild.ps1 passed after removal with **0 errors,
104 warnings**; log: ../BuildArtifacts/NoASP-build.log. Unity's native probe
reports scriptCompilationFailed=false after domain reload. The earlier
pre-removal clean check passed with 0 errors and 147 warnings.

Native asset audit: all 16 touched prefabs have zero missing MonoBehaviours;
PC, Mobile and retained ProjectURP renderers contain no missing features.
ZLZ/AnimeToon/Character and both corrected Toon City shaders report no shader
errors. Evidence: ../BuildArtifacts/NoASP-validation.txt. A project-wide scan also
finds eight unrelated unresolved demo materials (seven DamageNumbersPro HDRP
samples and one MagicaCloth2 example); these were not migrated as ASP materials.

PrefabGrouping tests passed: **EditMode 23/23 and PlayMode 2/2**. Evidence:
../BuildArtifacts/NoASP-EditMode.json and NoASP-PlayMode.json. Play tests used
time scale 1; the original toolbar/time scale 0.1 was restored afterwards.
GameSetup Play Mode rendered all four lobby characters and the scene without
visible missing-shader pink; no new Console errors occurred during the final
capture. Image: ../BuildArtifacts/NoASP-GameSetup.png. This is a lobby visual
smoke check, not full combat/art parity coverage or a standalone player build.

## Basement GunMenu integration (2026-10-10)

Compilation: required CheckAssemblyBuild.ps1 passed with 0 errors and 107
warnings. Unity compiled runtime, Editor and test assemblies; final native
probe reports scriptCompilationFailed=false and isCompiling=false.

Automated validation: Basement EditMode filter passed 17/17 (GunMenu authoring,
Accessory, animation, board pages and skill loadout UI). PlayMode passed all six
distinct relevant cases across the final runs: GunMenu 2/2, animation 3/3 and
Accessory 1/1. The initial combined run passed 5/6: the Accessory test did not
observe a partial-alpha frame during its 0.8s camera blend. A focused retry at
Full HD reproduced that assertion; reducing the test Game View to 640x360 passed
without changing production code or test assertions. This indicates sensitivity
to Editor rendering/frame cadence; it is not a full-resolution performance pass.
Game View was restored to its original Full HD setting afterwards.

GunMenu coverage includes the UILoadLaval EQUIPMENT entry, null/invalid target,
map and Accessory mutual exclusion, repeated opens, interaction gating, unscaled
paused-time open/close, Back callback, interrupted opening, disable/re-enable,
lost selection and restoration of UI, camera lens/priority/viewport and drag
selection. Authoring checks validate the variant, all 12 artwork sprites, scene
bindings, Back event, disabled Information control, FBX physical lens and blend
rules. Accessory regression also covers picker cancel/equip/unequip and fading
other party characters.

Runtime visual smoke: entered GameSetup and its Basement flow with existing
party data. Invoked the actual serialized EQUIPMENT Button.onClick for Aires,
confirmed GunMenuCamera and interactive alpha=1, then invoked the prefab Back
button and verified restored character camera, status Canvas and selection.
Opened Roma through the same UILoadLaval route and checked screenshots at
2560x1080 and 1440x1080; Aires was captured at 1920x1080. Artwork and camera
share the fitted 16:9 area with black letterbox bars. Opened Accessory afterwards
and confirmed its existing camera and interactable state. Existing character
poses and weapon models are retained; weapon list/status remain dummy artwork.
Escape is wired to the same gated Back method but physical keyboard input was
not simulated. This is an Editor smoke check, not a standalone player build.

Evidence is in C:/Users/Hyperlore14/Documents/Codex/2026-10-09/assets-spain-ui-gunmenu:
work/gunmenu-integration contains compilation.log, editmode-results.json,
playmode-gunmenu-results.json, playmode-basement-initial.json,
playmode-accessory-retry.json and playmode-accessory-final.json. The outputs
folder contains Basement-GunMenu-Aires.png and the two Roma aspect-ratio captures.

Final state: Play Mode stopped, GameSetup clean, original Game View size restored.
Save JSON files were backed up before manual runtime verification and checked
against that backup afterwards. Console history retains pre-existing gameplay
errors and Pipeline timeout diagnostics from Editor transitions; no clean-Console
claim is made. Authoring documentation is updated in PREFABS_AND_AUTHORING.md.

## Live GunMenu weapon selection (2026-10-10)

Compilation: CheckAssemblyBuild.ps1 passed with 0 errors and 106 warnings after
final changes. Unity compiled runtime, Editor and test assemblies successfully.
The final additions to tooltip presentation refresh only TMP material bindings
following the tooltip's forced Canvas rebuild; they were checked visually.

Automated checks: Basement EditMode 17/17 passed. Basement PlayMode 7/7 passed,
including a new WeaponsEquipPersistAndRejectOtherOwner case; after UI polish the
three GunMenu PlayMode tests were rerun and passed 3/3. PlayMode used the 640x360
Game View to avoid the existing frame-sensitive Accessory fade assertion, then
restored Full HD. The new test uses save slot 907132 with backup/restore, checks
camera input gating, real equipment assignment, two separate instances of the
same gun, rejection of another owner's gun and missing IDs, duplicate-click
suppression, event counts, disk equipment persistence, details/Back behavior,
reopen without duplicated cards and an empty inventory. Existing camera,
Accessory and animation regression tests remain passing.

Runtime smoke in the production GameSetup -> Basement flow: the actual EQUIPMENT
Button.onClick loaded 21 weapon cards for Aires. Invoking a free card's Button
changed SMG_GR01 to RomaGun instance e901a9cdb42b4609a6aa9788b32b51a9; both the
BasementWeaponPresentation model and displayed weapon stats matched. Back restored
the status Canvas and displayed character damage 32. Reloading Basement preserved
that exact assigned instance and model. The grid raycast hit the card and viewport;
a scroll event moved normalized position from 1 to 0.70037. Information displayed
the existing tooltip, including affixes. Screenshots were reviewed at Full HD.
The earlier fitted camera/artboard aspect policy is retained; a standalone build,
physical keyboard input and a full combat playthrough were not performed.

Evidence: C:/Users/Hyperlore14/Documents/Codex/2026-10-09/assets-spain-ui-gunmenu/
work/gunmenu-weapons contains compilation.log, editmode-results.json,
playmode-results.json, playmode-final.json, runtime-change.json and
runtime-reload.json. The outputs folder contains Basement-GunMenu-Weapons.png
and Basement-GunMenu-WeaponDetails.png. Authoring documentation is updated in
PREFABS_AND_AUTHORING.md under Live weapons in Basement GunMenu.
Final tooltip verification used the production ToggleDetails path after a fresh
Play Mode start and again after closing/reopening: header stats, selection prompt
and affix tooltip remained visible. TMP base materials are rebound before showing
details and refreshed on the following frame after the forced layout pass.
Play Mode is stopped. All 23 backed-up save JSON files match their pre-test hashes;
only slot_0_equipment.json required restoration, and no slot 907132 files remain.
Unity reports no script compilation failure. GameSetup remains marked dirty by
the Editor after Play Mode; it was left open without discarding or saving that state.

GunMenu list reference refinement (2026-10-10): changed only the card and screen
prefabs through PrefabUtility. Reviewed Full HD screenshot with 21 real weapon
cards; Button.onClick equipped RomaGun and updated the held model/stats. ScrollRect
moved normalized position from 1 to 0.70037. No runtime C# changed, so assembly build
and automated suites were not rerun; Unity reported no compilation failure.
The initial smoke helper ran before party initialization and was rerun successfully
after Basement loaded. Play Mode stopped; all 23 save JSON files match the fresh
pre-test backup. Screenshot: outputs/Basement-GunMenu-List-Reference.png in the
Codex assets-spain-ui-gunmenu task directory. Documentation updated.

GunMenu bottom clipping correction (2026-10-10): prefab-only viewport/rail height
change through Unity API. Full HD top and bottom scroll screenshots confirmed no
cards protrude below the lower-left frame. Runtime contained 21 cards, scrolling
changed normalized position from 1 to 0.751553, and an outside-viewport raycast at
local (50,-690) did not hit a weapon card. No gameplay C# changed; automated suites
and assembly build were not rerun. Play Mode stopped. Evidence is in work/gunmenu-clip
and outputs/Basement-GunMenu-Clipped.png within the Codex task directory.

## GunMenu hover inspection and weapon drag (2026-10-10)

CheckAssemblyBuild.ps1 passed: 0 errors, 106 warnings. Unity compiled runtime and
Editor fixture changes. Scoped GunMenu EditMode authoring test passed 1/1, and
final scoped GunMenu PlayMode suite passed 3/3. Existing assignment test now covers
immediate hover highlight, 0.55-second delayed tooltip, exit cancellation, hovered
item ownership, hiding details on drag, outside-drop cancellation, rejecting an
occupied weapon, slot drop equipping/saving exactly once and an inert Information
action. Teardown exposed an inactive-object coroutine error; the header refresh
now checks activeInHierarchy before starting, and the regression suite passes.

Production Basement smoke used ExecuteEvents pointer/drag/drop handlers with the
real 21-card inventory. The equipped-slot hit area received raycasts, the drag
image did not block them, and dropping changed the assigned instance/model/stats.
Hovering a RomaGun card displayed its own Rare +6 affix details while another gun
remained equipped. Equipped-slot hover was also verified. Full HD screenshots
confirmed the white dashed border and tooltip; the dash mesh had 120 vertices and
was not culled. Missing CanvasRenderer on the first authored outline was corrected
and added to automated coverage. Information is non-interactable with no callbacks.

Evidence: work/gunmenu-pointer/build.log and playmode-results.json in the Codex
assets-spain-ui-gunmenu task directory; outputs/Basement-GunMenu-Hover.png and
Basement-GunMenu-HoverOutline.png. Play Mode stopped and Full HD restored. Runtime
verification used dispatched Unity pointer events, not physical mouse automation;
a standalone build and full combat playthrough were not run. Authoring docs updated.
All 23 pre-smoke save JSON files match their backup hashes after restoring only slot_0_equipment.json.

## GunMenu drag/owner visual parity (2026-10-10)

Compilation: CheckAssemblyBuild.ps1 passed with 0 errors and 107 warnings. Unity
reported no script compilation failure. Scoped GunMenu EditMode authoring test
passed 1/1; scoped PlayMode suite passed 3/3. The equipment fixture now checks
source alpha 0.35 while dragging, pointer offset (20,-20), opacity restoration on
outside drop, successful drop and close, plus unassigned/assigned owner badge
transitions. It verifies database portrait resolution for an owner outside the
party and the selected character's portrait after equipment changes.

Runtime: production GameSetup -> Basement flow loaded 21 weapon cards. Dispatched
pointer drag events showed alpha 0.35, exact Full HD pointer offset (20,-20), and
8 active owner badges; ending the drag returned all source alphas to 1. Full HD
screenshot reviewed: outputs/Basement-GunMenu-DragParity.png in the Codex task.
Build log and test result JSON are in work/gunmenu-parity. No manual equip was
performed in this smoke check; all 23 save JSON files match their pre-smoke hashes.
Play Mode stopped; the previous play-mode start-scene setting was restored and
RectorDefensiveParry remains the active clean edit scene. Authoring docs updated.
Physical mouse input and a standalone build were not exercised.

GunMenu list reordering validation (2026-10-10): CheckAssemblyBuild.ps1 passed
with 0 errors / 107 warnings. Unity compiled the Editor fixture; scoped GunMenu
EditMode passed 1/1 and PlayMode passed 3/3. WeaponsEquipPersistAndRejectOtherOwner
now covers owned/current weapon drag, card-to-card swaps over filtered inventory
gaps, self-drop, saved order, portrait rebinding, unchanged equipped instance and
rejected equip of another owner's weapon. Production GameSetup -> Basement ->
EQUIPMENT smoke dispatched begin-drag/drag/drop/end-drag events through actual
raycast targets: Dorothy's weapon swapped inventory indices 1 and 0, its portrait
followed, 8 owner badges remained, source faded/restored, order saved, and Aires's
FenoGun and ownership assignments stayed unchanged. Screenshot captured after
swap. This is EventSystem dispatch, not physical mouse automation. Play Mode was
stopped, original RectorDefensiveParry edit scene/start-scene setting retained,
and smoke-test save changes restored from a fresh pre-run backup.

## Basement Supply preview validation (2026-10-15)

Target scene: `Assets/Scenes/Test Supply.unity`, using its existing Neria and
Supply camera. No production Basement/shop scene or save schema is migrated.

- `CheckAssemblyBuild.ps1`: passed, 0 errors / 110 warnings from the existing
  project dependencies and sources. Unity also compiled the Editor fixture and
  the new test assemblies without source errors.
- EditMode filter `BasementSupplyTests`: passed 1/1. Checks serialized bindings,
  disabled/unwired BUY, no inventory/shop service in the prefab, seven-column
  grid, bottom scroll clearance, sprite imports, scaling and Build Settings.
- PlayMode filter `BasementSupplyPlayModeTests`: covers null/duplicate entries,
  selection, category changes, repeated BACK/open, hidden-item rejection,
  missing artwork, long-description scrolling, null database and empty states.
  Results are recorded under `BuildArtifacts/BasementSupply` outside Assets.
- `AgentScripts/BasementSupplyRuntimeAudit.cs`, entry `Aspect(width,height)`,
  runs in Play Mode through Unity MCP. It selects the actual Game View size,
  dispatches clicks to EventSystem raycast hits (cards, all three tabs, final
  row, BACK and OPEN SUPPLY), checks disabled BUY and unchanged save-file hashes,
  and captures the composited screen outside Assets. Required sizes: 1920x1080,
  1280x720, 1920x1200, 2560x1080. This is event dispatch, not physical mouse input.

The first Full HD smoke displayed 23 unique database items and the existing
character/camera correctly, with no new Console errors. Its visual scroll check
identified the clipped lower-left edge of the rotated viewport; 200px bottom
padding now lets the final row scroll above that edge. The original short-list
test expected normalized scroll = 1 even when the content was shorter than its
viewport; the assertion now checks the actual top-anchored content position.

Final validation: after the Save dialog was resolved, the corrected PlayMode
suite passed 2/2. EditMode passed 1/1. Results are saved in
`BuildArtifacts/BasementSupply/editmode-results.json` and `playmode-results.json`.
The final assembly check also passed with 0 errors / 110 warnings (`build.log`).

All four resolution audits passed selection, category changes, final-row access,
BACK/reopen, disabled BUY and unchanged save hashes (`runtime-audit.txt`). Visual
inspection identified character clipping on ultrawide displays; the preview-only
camera viewport now fits the centered 16:9 artboard. All four audits passed again
after this fix. Final screenshots are `Supply-1920x1080.png`, `Supply-1280x720.png`,
`Supply-1920x1200.png` and `Supply-2560x1080.png` in that evidence directory.
Game View was restored to Full HD and Play Mode stopped.

The final Console still contains Editor exceptions from SoloAnimationEditor,
AnimatorInspector and TransformInspector, plus a Pipeline MCP request timeout.
Their stacks do not point to Supply scripts; a completely error-free Console
cannot be claimed. No Supply runtime error was captured during the audits.
Physical mouse/keyboard input (including Escape) and a standalone build were
not exercised; click verification used real raycast hits and EventSystem dispatch.

BUY hover follow-up: `BasementSupplyBuyHover` hides the outline by default and
on disable, and shows it only during pointer hover. Assembly check passed with
0 errors / 110 warnings (`buy-hover-build.log`); Unity compilation passed and
the existing PlayMode suite passed 2/2 again. In Test Supply Play Mode,
`BasementSupplyBuyHoverSetup.Verify` passed actual BUY raycast targeting,
pointer enter/exit and close/reopen reset, with BUY still disabled and unwired.
This used EventSystem dispatch rather than physical mouse input. The same
Animancer/Unity Inspector exceptions remain; no Supply error was captured.

Category artwork follow-up: replaced the generated tab appearance with supplied
sprites and a persistent white selection frame. Unity compiled successfully;
PlayMode selection/filter/open-close and incomplete-data tests passed 2/2.
`BasementSupplyCategorySetup.Verify` passed actual exposed-tab raycasts for all
three categories, exclusive selection frames, expansion/retraction and reopening.
Screenshots `Category-0.png`, `Category-1.png`, `Category-2.png` were inspected.
The runtime aspect audit now clicks exposed strips because tab centers may be
covered by another tab. No physical mouse automation was performed.
Final category build: 0 errors / 110 warnings (`category-build.log`). The updated
aspect audit passed again at all four required sizes with unchanged save hashes;
Game View was restored to 1920x1080 and Play Mode stopped. Console still contains
the previously identified Animancer/Unity Inspector exceptions, with no Supply
runtime error during the final audit.

## Basement Supply room transition validation (2026-10-15)

Run the PlayMode filter `BasementSupply` for the existing two browser tests and
three new room-transition tests. The room fixture checks Shop entry, camera
switch/restore only at full black, unscaled fades at timeScale zero, ignored
repeated commands, BACK routing, exact enabled-state restoration, interrupted
opening/open/closing, map-mode rejection and missing-binding rejection. The
missing-binding test intentionally expects one configuration error log.

`AgentScripts/BasementSupplyRuntimeAudit.cs`, entry RoomAspect(width,height), runs
after GameSetup has loaded Basement. It dispatches real EventSystem raycast hits
to SHOP, categories, final item and BACK; checks camera/UI/party restoration,
input locking, disabled BUY, absent preview launcher, no extra AudioListener,
missing scripts and unchanged save-file hashes. Captures are named
`BuildArtifacts/BasementSupply/Basement-Room-WxH.png`; audit output is in
`room-runtime-audit.txt`. Shader compilation is awaited before capturing because
Unity briefly displayed cyan replacement shaders on first activation.

Runtime audits passed at 1920x1080, 1280x720, 1920x1200 and 2560x1080 after fixing
the existing Basement toolbar's constant-pixel scaling. All four captures were
visually inspected. A separate existing CharacterMenuRuntimeAudit run passed
status, Equipment, Gun, Skill and return flows after a Supply visit; its temporary
party selection and gold balance were restored by that audit.

Compilation: CheckAssemblyBuild.ps1 passed with 0 errors / 110 warnings
(`room-build.log`), and Unity compiled the Editor/test assemblies. EditMode
BasementSupplyTests passed 1/1. PlayMode results are in `room-playmode-results.json`.
The final PlayMode rerun passed 5/5, including EventSystem navigation suppression
and selection restoration. A final production Full HD visit also passed after
that change. BACK and RequestClose were exercised; sending an Editor Game View
key event did not inject a legacy Input Escape press, so physical Escape remains
unverified. Its Update path calls the same tested RequestClose method.
Physical mouse/keyboard input and a standalone build are not exercised by these
EventSystem audits. Existing Animancer/Unity Inspector exceptions are separate
from Supply validation; MCP timeouts also occurred while Test Runner was blocked,
then the completed results were recovered. Do not report the entire Console as
error-free. The explicit missing-binding test's expected log is not a regression.

### Supplied item selection frame (2026-10-15)

Replaced the Supply-only procedural dashed graphic with the original red frame
sprite. No runtime/default-assembly source changed; CheckAssemblyBuild and Test
Runner were not rerun for this artwork-only update. The MCP authoring script
compiled successfully with no diagnostics.

Play Mode `BasementSupplyRuntimeAudit.RoomAspect` passed again at 1920x1080,
1280x720, 1920x1200 and 2560x1080: category/card raycasts, final item, reopening,
BACK transition, unchanged saves and disabled BUY. An additional EventSystem
click selected the boots and confirmed exactly one active selection, with every
frame's raycastTarget disabled. The Screen and Room prefabs each contain 23
updated cached cards. Visual evidence: `BuildArtifacts/BasementSupply/Selection-Reference-1920x1080.png`
and the four `Basement-Room-WxH.png` captures. Existing Animancer SoloAnimationEditor,
AnimatorInspector and TransformInspector exceptions remain separate from this change.


### Animation Event VFX Timeline draft workspace (2026-10-23)

This supersedes the save-on-release/Load-Sync behavior recorded in the
2026-09-20 Timeline Save All entry above. All Timeline timing, point/range,
VFX, Hitbox and Parry edits now stay in drafts until Save All. See
ARCHITECTURE/ANIMATION_VFX.md for the current controls, save boundary and shortcuts.

Coverage added in AnimationTimelineAuthoringTests, exposed to the dedicated
SkillDefinition.Tests assembly through TimelineAuthoringRunnerTests:

- Source JSON stays unchanged during add/move/remove and VFX hierarchy edits;
  discard reloads all categories. Empty VFX events remain valid, while an
  unconfigured effect blocks save without partial writes.
- Stable event IDs, equal timestamps, multiple effects per event, insertion,
  crossing, delete and one-operation Undo/Redo preserve ownership. Serialized
  callbacks and End Event survive commit and asset reload.
- Transient draft copies retain the source Skill ID without triggering the
  persistent-asset duplicate-ID validator. The real-character Hitbox preview
  smoke test emitted no duplicate-ID errors after this fix.
- External source conflicts reject Save All and retain drafts. Related combo
  owner/execution assets commit together without saving unrelated dirty assets.
  Profile entries and Main/Cutscene remain isolated within the session.
- Frame snapping uses 24/30/60 fps, keeps valid time bounds, and ignores invalid
  clips/nonfinite input. Viewport zoom round-trips coordinates and keeps the
  cursor anchor. Frame ruler strides stay on distinct integral frames.
- The real IMGUI window is exercised through Layout/Repaint at 1920x848 and
  approximately 850x700 (display DPI rounding allowed), with keyboard stepping,
  the expanded marker hit area, click-versus-drag threshold, crossing and Undo.
  These are programmatic Editor events, not physical mouse/keyboard testing or
  a visual screenshot review.

An actual script compile/domain reload retained a dirty temporary session,
its selected event ID and 0.4 time, one VFX hierarchy entry, and its rebound
resolver. Original source JSON stayed unchanged. Temporary test windows and
assets were removed after verification.

Regression runs: SkillDefinition.Tests + VfxLifecycle.Tests passed 130/130;
Hitbox smoke checks passed 33/33, Parry 18/18 and source selection 3/3.
PlayMode VfxLifecyclePlayMode.Tests passed 5/5, including the new
TimelineDraftRuntimeTests: save a draft, reload its asset, bind the runtime
sequence, spawn both effects for the moved event and verify session cleanup.
The final focused Timeline suite passed 26/26 (19 seconds), including the
expanded real-window mouse/keyboard checks and all frame-ruler rate cases.

Compilation: Unity Editor compiled successfully. CheckAssemblyBuild.ps1 passed
with 0 errors and 110 warnings. Existing TransformInspector/AnimatorInspector
SerializedObjectNotCreatableException and Animancer SoloAnimationEditor
InvalidCastException appeared during reloads. HotReload also logged a temporary
playerdata.json sharing violation during PlayMode setup. These stacks are outside
the Timeline; the complete project Console is not claimed to be error-free.
No standalone player build or physical-input acceptance is claimed.

Timeline selection lock follow-up: the common mode toolbar now includes a
serialized `Lock` / `Locked` toggle. Selection regression cases cover keeping
the same dirty draft, selected event and source asset while another actor is
selected; automatic following when unlocked; and explicit `Use Selection`
while locked without turning the lock off.
Unity compilation passed and the focused Timeline suite passed 29/29, including
the real-window layout/input regression. This follow-up changes Editor code
only; no additional player build or runtime smoke run was needed. The previously
recorded Inspector/Animancer exceptions remain separate Console findings.
The final Console check also contained PrefabPalette missing-path errors from
PaletteOverlay.OnWillBeDestroyed; no Timeline stack was reported.

Event Details layout follow-up: replacing the GetRect/BeginArea combination with
a shared GUILayout layout tree prevents the scroll view from being sized from
Layout's placeholder rectangle. Panel resizing now captures and handles its
mouse drag before timeline scrubbing. The live-window regression checks the
time/prefab field bounds, resizes the panel, enters a time through the visible
field and undoes it, at 1920x848, 1920x983 and approximately 850x700.
Unity compilation and the focused live-window test passed (1/1, covering all
three sizes). In the existing Aires window, time and prefab controls were
confirmed inside the details panel. The original source JSON, VFX draft values
and selected VFX event were retained; the existing draft was rebound to Aires
after test teardown restored the scene component. No Timeline Console errors
were reported; existing PrefabPalette/Inspector errors remain. Verification used
programmatic IMGUI input and control bounds, without a screenshot capture or
physical-input review. No runtime code changed or additional runtime run occurred.

### Hit-first Hitbox workspace (2026-10-23)

Hitbox now uses a Hit/group/shape browser, a central timeline and a details panel.
Below 1200 pixels the three columns become a browser/timeline row with details below.
Splitters, scroll positions, foldouts, stable Hit ID and group/shape selection are
Editor-only window state. Clicking a Hit seeks its midpoint without retiming or
changing Hierarchy selection. Create Group and Make Group Unique are single-Undo
operations; Duplicate Hit retains shared groups. The overflow Revert Hitbox Changes
restores Hit timing and layout while retaining other timing and VFX drafts.

Real IMGUI field input exposed that HideAndDontSave includes NotEditable. Hitbox
sessions now use HideInHierarchy | DontSave and clear NotEditable on reload, so
serialized Shape, damage and knockback fields remain editable without writing the
source. The details pane expands to its available height; validation rows update
on Layout so a changing issue list cannot invalidate Repaint's control tree.

- Compilation: Unity Editor compilation passed, with no C# compile errors.
  Changes in this follow-up are confined to Editor code, the test assembly and
  documentation; no default Assembly-CSharp/runtime source changed.
- Automated: TimelineAuthoringRunnerTests passed **44/44**. Additional existing
  Hitbox checks passed **33/33**, Parry **18/18**, source selection **3/3**.
  Coverage includes shared groups and copied geometry, Create Group for all three
  shape types, Undo/Redo, scoped Revert, draft isolation, clean-session identity,
  Lock, source conflicts and existing event/viewport regressions.
- Live-window automation: actual IMGUI mouse/key/scroll events and rendered
  control bounds passed at 1920x983, 1280x720, 1200x720, 1198x720 and approximately
  850x700. Both Hit selection routes seek the midpoint; typed time snaps and
  undoes; splitters resize; Shape text edits remain in the draft; independent
  scroll panes work. Empty Shapes/Groups/Hits/payloads, forty Hits and long names
  render without GUILayout errors. Fixture windows dispose their drafts before
  closing, including interrupted test enumerators.
- User-state check: the original Aires source JSON, complete Timeline draft JSON
  and VFX authoring values were unchanged. Its stable selected Hit was retained,
  Lock remained enabled, and its status remained Unsaved: Timing · VFX. The
  original scene binding was restored after Test Runner restored the scene.
  The final teardown check found one original Timeline window and no temporary
  Timeline test asset folders remaining.

The Console still contains the existing TransformInspector/AnimatorInspector
SerializedObjectNotCreatableException and Animancer SoloAnimationEditor
InvalidCastException during reload. No Hitbox/Timeline error remained in the
passing run. This is programmatic live-window verification, not screenshot or
physical-mouse review; no additional PlayMode run or standalone player build is
claimed for this Editor-only change.
The final Console inspection also contained the existing PrefabPalette missing
Editor/Generated path errors from PaletteOverlay teardown.

### Hitbox screenshot regression follow-up (2026-10-23)

The earlier layout tests only required a 400-pixel timeline. They did not catch
two expanding divider controls consuming the remaining center width. Dividers
now have explicit 6-pixel dimensions, and the center group has an expandable
maximum width. The two-line Hit button clears miniButton's fixed drawing height;
reserving a taller GUILayout rect alone did not prevent clipped text. The attack
picker refreshes when its target/source/entry binding changes and retains valid
directly assigned sources absent from Character Stats.

- Compilation: full Unity script compilation passed. A transient Hot Reload
  InvalidProgramException disappeared after the full compile; no C# errors remain.
  Changes are limited to Editor code/tests/documentation.
- Automated: TimelineAuthoringRunnerTests **47/47 passed** (59.55 seconds).
  New cases cover directly assigned Skill/Combo entries without Character Stats,
  cache rebuilding after rebinding/source changes, and draft identity preservation.
- Live-window automation: the five-size IMGUI test now asserts that the timeline
  fills the space between the browser and details, both vertical dividers are
  exactly 6 pixels, the compact divider is 6 pixels tall, and the Hit row's style
  and 38-pixel rect fit both text lines. Selection, input, resizing and scrolling
  continue to pass. In the existing 1920x983 Aires window, the measured timeline
  is 1295 pixels wide and the selected Hit row is 38 pixels tall; the active
  source appears in the attack choices after scene rebinding.
- Preservation: original Source, Timeline draft, Hitbox session and VFX authoring
  JSON are unchanged. Lock and the selected Hit survive; preview was restored
  to its original end-of-clip position after the rebound Animator initialized.
  Teardown leaves one original window and zero temporary test asset folders.

Verification used programmatic IMGUI input and control/style geometry, not a new
screenshot capture. The existing PrefabPalette, Transform/Animator Inspector and
Animancer SoloAnimationEditor Console errors remain outside this change. No new
player build or PlayMode run was needed for these Editor-only fixes.

### Hierarchy selection and VFX slot ownership (2026-10-23)

Unlocked Timeline selection now resolves one existing authoring target consistently
in both tabs. Unlock checks the current selection immediately. Unsupported models
and ambiguous containers keep the current draft with an explanation and an explicit
setup action. Selecting a bound slot/effect resolves its recorded owner and event.
Slot creation records Editor-only owner/source/entry references and uses Undo-aware
parenting. Detached or misplaced slots block affected saves/rebuilds; repair keeps
all effects and their world poses in one Undo operation. Flat Combo entries and
standalone Cutscene entries retain their own identity. Legacy ownership adoption,
effect cue indices and parent checks include inactive Cutscene groups.

- Compilation: Unity compiled the final code; CheckAssemblyBuild.ps1 passed with
  **0 errors, 110 warnings**. Default-assembly authoring files were touched, so the
  required scanned-source build was run. Final log is in the task workspace at
  work/timeline/hierarchy-build.log. No standalone player build is claimed.
- EditMode: **71/71 passed** (60 Timeline cases + 11 VFX lifecycle cases), job
  57784344666f4b768008609b5046d916. Coverage includes invalid selection/draft retention,
  Lock/unlock, Hitbox following, ambiguous containers/external roots, selecting an
  effect, multi-effect repair/Undo, source switches, Combo entries, inactive groups,
  standalone Cutscene, creation Undo/Redo, and saved/reloaded prefab ownership.
  The existing live IMGUI input/bounds tests also passed at five window sizes.
  A transient-object serialization test uses JsonUtility instance references;
  prefab serialization/load verifies persisted owner references in an isolated
  hierarchy without saving or closing the user's scene.
- PlayMode: **5/5 passed**, job bb036caf07e54d9e9a3ad735cb74dff9, including saved-draft
  runtime binding/presentation and production VFX lifecycle/tail cleanup checks.
- Actual GameSetup inspection: after the user confirmed both root-level POISON
  slots were unused, only those two were removed through Undo. Six remaining slots
  have valid owner/source/entry bindings; none remains at the scene root and no
  ownership issues remain. Legacy Feno slots correctly bind to the inactive
  Cutscene group. Registering ownership did not change their transforms.
- Preservation: Roma, Aires and Feno source JSON and all eleven existing effect
  data records match the pre-change snapshot. The open Timeline draft also matches
  its pre-test snapshot. The user's unlocked preference and Image selection were
  restored after Test Runner; no temporary Timeline test asset folders remain.
  Selecting the real unconfigured Rector keeps Roma's draft and exposes Setup,
  without adding a component just from selection. Scene changes remain unsaved;
  no Save All or user-scene save was performed by this task.

Console inspection still contains pre-existing PrefabPalette and Inspector/Animancer
errors outside this change. Verification used real IMGUI events/control geometry,
live hierarchy inspection and isolated assets, not a new desktop screenshot.

### Old VFX slots after changing Skill (2026-10-23)

An accepted change to another source now replaces slots across the entire source
root, including legacy flat slots and inactive Main/Cutscene groups. Same-skill
mode switches retain the draft and effects; a scoped VFX revert still rebuilds only
its selected mode. Ownership checks precede cleanup. Source selection and hierarchy
replacement are one Undo operation. No serialized field or runtime format changed.

- Compilation: native Unity compile passed. Required CheckAssemblyBuild.ps1 passed
  with **0 errors, 110 warnings**; log: work/timeline/slot-switch-build.log in the
  task workspace. Existing script .meta files were retained; no player build claimed.
- EditMode: **83/83 passed**, job 6bd799f0bb1e4fec93c605d9598bf1fb
  (69 Timeline, 3 source-selection and 11 VFX lifecycle cases). Nine new cases cover
  flat-to-Cutscene, Cutscene-to-Cutscene into either mode, Cutscene-to-flat, inactive
  slots, unrelated children/owners, atomic Undo/Redo, dirty same-skill mode switches,
  event identity, scoped revert, a rejected source guard and failed Save All.
  The existing IMGUI layout/input and draft/Hitbox regressions also passed.
- PlayMode: **5/5 passed**, job 76dac7eb2bb7477390805cef1a873a8c, including saved-draft
  runtime binding/presentation and VFX lifecycle cleanup. The connector's direct
  run_tests requests lost their session before starting a job; the existing MCP
  RunTests handler was invoked inside the Editor, and the completed job was polled.
- Live GameSetup inspection: the original six slots and eleven effects remain,
  all six bindings valid, zero root-level slots. Roma/Aires/Feno source data,
  effect data and slot transforms match the pre-change snapshot. The existing Roma
  draft is unchanged. Image selection and the unlocked preference were restored.
  No user Source or scene was saved, and no temporary Timeline test folders remain.

Console still reports the pre-existing PrefabPalette and Transform/Animator
Inspector/Animancer errors. No new Timeline/slot error was found in the final check.

### VFX details scroll viewport height (2026-10-23)

The Event Details outer panel expanded correctly, but its inner scroll viewport
was constrained by a lone MinHeight(110). An explicit expanding maximum now lets
the viewport fill the panel in both side and bottom layouts. Regression assertions
measure the inner viewport and exercise the bottom Add control, rather than only
checking that fields fall inside the outer help box.

- Compilation: native Unity compile passed; only Editor code and the existing
  EditMode test assembly changed. No default-assembly build or PlayMode rerun was
  needed for this layout fix. Existing script metadata was retained.
- EditMode UI: **3/3 passed**, job 878c07f1286e4270bcd5e10d9cb69815, in 52.20 seconds:
  RealWindowLayoutAndKeyboard, HitboxWorkspaceLayoutAndInput, and the new
  VfxDetailsFillPanelAndScrollToLastEffect. VFX details are checked at 1920x983,
  1280x720, 1000x720, 998x720 and 850x700. Real scroll-wheel input reaches the last
  effect and a real click adds an effect to the draft at each size (up to six
  effects), without changing the Source or scrolling the Timeline.
  An initial job timed out before any test started; the completed job used the
  existing in-Editor MCP RunTests handler with a longer initialization timeout.
- Actual Aires window at 1920x983: panel height 795, inner viewport height 789,
  scroll offset zero, bottom Add button at y=634 fully visible. Verification used
  live IMGUI geometry/input, not a desktop screenshot.
- Preservation: the pre-existing Aires draft, selected Event and playhead are
  retained. Rector/Aires/Roma/Feno source JSON and effect data match the snapshot.
  Aires Hierarchy selection and the unlocked preference are restored; no temporary
  Timeline test folders remain. No user Source or scene was saved.

Final Console inspection contains the existing Transform/Animator Inspector and
Animancer SoloAnimationEditor exceptions; no new Timeline layout exception appeared.

### VFX Anchor preview refresh (2026-10-24)

Event Details now queues a forced VFX resample at the current playhead instead
of stopping preview when serialized effect/placement fields change. Main versus
Cutscene and playing versus paused state are preserved. Runtime code is unchanged.

- Native Unity Editor compilation passed. No default-assembly build was required.
- Existing Timeline regression/UI cases: 70 passed in job
  `607fc0caae2f456eb83c47e240d41eb6`. The four new cases initially exposed missing
  fixture setup (StartLoop key and the hidden window's Cutscene split).
- Corrected Anchor regression cases: 4/4 passed in job
  `d274059ee2834e60825a473f226f3f46` (6.15 seconds). They change SerializedProperties,
  sample actual preview objects, assert the new anchor parent in Main/Cutscene,
  and preserve playback state, both times, draft edits, source and Selection.
- Restored the actual Aires binding, Selection, unlocked preference and playhead
  after Test Runner. Source/effect data match the pre-test snapshot. Reloaded
  session event IDs were reconciled to the snapshot in both Timeline and Hitbox;
  serialized Timeline draft matches exactly. No user source or scene was saved.
- Existing Inspector/Animancer exceptions remain in Console. Preview behavior was
  checked through EditMode sampling, not a manual dropdown or PlayMode smoke run.

### VFX scrub/Play anchor parity (2026-10-24)

Preview initialization now samples each cue's exact event pose before binding,
then restores the current animation pose in finally. Existing preview overloads
remain available; runtime asset formats and playback code are unchanged.

- Native Unity compilation passed. Required default-assembly build check passed:
  0 errors, 110 existing warnings (anchor-parity-build.log outside Assets).
- EditMode: 89/89 passed, job `a859795af1a24b80ad2d67c6821b8532`, 85.54 seconds.
  Includes Timeline and VFX lifecycle regression, existing Anchor refresh tests,
  and four new parameterized cases exercising twelve anchor/mode combinations.
  New coverage compares actual preview position/rotation after continuous frames
  that skip event times against forward/backward scrubbing. It covers CasterRoot,
  CastOrigin, GenericBone, WorldSpace/FollowAnchor, Main/Cutscene, OneShot/StartLoop,
  multiple events and unsaved timing. It verifies exact event position for World
  Space and restoration of the actor's playhead pose without writing source/draft.
- PlayMode: 5/5 passed, job `d0d8ab3f28434fe291653cd665d181eb`, 15.12 seconds:
  VFX lifecycle/production effects and saved-draft runtime smoke coverage.
- Actual Aires preservation: both source assets and working copies match the
  pre-task snapshot; Timeline session JSON, both VFX entries and their placement
  transforms are unchanged. Restored original Selection, Lock and playhead.
  No user source/scene was saved. No temporary Timeline test folder remains.
- Console contains the existing Inspector/Animancer exceptions. Anchor parity is
  verified by live EditMode object sampling; no desktop visual comparison was made.
  World-space particle trail history is outside this placement/anchor fix.

### Aires Skill 1 Party Command preview versus runtime (2026-10-24)

The actual Aires clip exposed a separate motion-policy mismatch: Full Clip preview
raises the actor root by 2.968272 m at normalized time 0.4125 and 0.4797542 m at
0.5125. Helper/Party Command casts request planar root motion; RootMotionCCDriver
discards vertical displacement and applies yaw only. The old preview consequently
raised CastOrigin VFX even though helper runtime did not.

Skill Main now defaults to Party Command motion, with explicit Full Clip/In Place
alternatives in Source details / Preview diagnostics. Cutscene stays Full Clip.
Nested models keep their local attachment pose while the owning actor root moves.
Stopping restores the original actor/model transforms; bone animation is preserved.

- Native Unity compilation passed. Only Editor code/tests changed; no default
  assembly build was required for this follow-up.
- EditMode: 96/96 passed, job `7cd34f85ae524414ac67ac724f112c33`, 114.39 seconds.
  AiresPartyCommandPreviewMatchesRuntimeCuePose uses the actual Aires prefab,
  clip and saved VFX data on temporary copies, comparing preview transforms with
  instances spawned by AnimationVfxPresenter using the same planar actor pose.
  Six additional cases check Party Command/Full Clip/In Place, nested/standalone
  models, forward/backward seeking, retained bone motion and transform restoration.
  Existing scrub/Play anchor parity, draft, UI and VFX lifecycle tests also pass.
- PlayMode smoke: 5/5 passed, job `ca90af9a818747b98f79f28a4ea5a873`, 15.43 seconds.
- Restored actual Aires Selection, Lock and playhead (0.5838279). Both source assets,
  both working copies, Timeline/Hitbox/Parry sessions, VFX entries and authored
  placement transforms match the pre-task snapshot. No user source/scene was saved.
- Existing Inspector/Animancer exceptions remain. This checks the real runtime VFX
  presenter plus helper motion policy, not an end-to-end manually triggered Party
  Command encounter; collision/target placement and override anchors are game-state
  dependent and are not simulated by the Timeline.

### Aires root-relative VFX versus equipped Cast Origin (2026-10-24)

Live inspection in MapRun identified the remaining anchor mismatch. Aires was
`PartyRuntimeRoot/Ally 1/AllyVishe/Aires(Clone)`; its SkillUserSystem had
`useWeaponMuzzleForCastOrigin = true` and resolved CastOrigin to
`Weapon.R/SubmachineGun_02_Mounted/FirePoint` beneath the animated right hand.
The model-only GameSetup authoring target had no skill user and resolved the same
anchor enum to the character root. These are different positions and rotations;
flattening root motion alone cannot make them equivalent.

For the requested root-relative placement, the two Aires Main entries were changed
to CasterRoot in the existing draft, without moving their placement transforms or
saving the source asset. The event panel now explains Cast Origin's runtime/muzzle
semantics and the model-only fallback. Runtime anchor behavior is unchanged.

The AiresPartyCommandPreviewMatchesRuntimeCuePose regression now uses root-anchored
temporary copies of the production cues and a separate runtime FirePoint offset
by (0.5, 2, 1) with rotation (-42, 21, 13). Previously that fixture supplied the
root for both anchors, so it could not reveal the equipped-weapon distinction.
The comparison still invokes the real AnimationVfxPresenter with the production
prefabs and actual Aires animation. It does not save the user's pending draft or
claim a full encounter replay with that unsaved data.

- Native Unity compile passed; only Editor UI/test code changed, so a default
  assembly build was not required. Existing Inspector/Animancer exceptions remain.
- Timeline EditMode regression: 85/85 passed, job
  `43a349d3f9104c4d8f0999de3f02d02c`, 119.17 seconds. This includes the amended
  Aires runtime-presenter comparison, draft/session and real-window UI checks.
- Both original assets and working copies match the pre-change snapshot. The two
  VFX entries retain their placement transforms and other fields; only Anchor is
  intentionally CasterRoot. Timeline/Hitbox sessions are unchanged, and the clean
  Parry session released during reload was restored from its exact snapshot.
- The window is bound back to Aires and shows `Unsaved: VFX`. Source assets were
  not saved. PlayMode encounter replay with the changed data requires Save All;
  no additional PlayMode run was performed for this Editor/data-only correction.

### Preserve Aires Skill 1 jump height (2026-10-24)

Planar helper playback removed the clip's jump height in gameplay, and the earlier
Party Command preview setting reproduced that loss. SkillDefinition now offers
`PreserveVerticalRootMotion` (serialized `preserveVerticalRootMotion`, default false).
The active skill policy retains Y when enabled, without removing helper yaw or
changing character/world collision handling. Other skills keep their prior planar
behavior. Timeline Source details edits this setting on the working skill only;
Party Command preview reads that working value, and Save All commits it with the
other pending edits. Aires Skill 1 has this option enabled in the user's draft;
the source asset is deliberately not saved automatically.

Coverage includes both enabled/disabled policies with the actual Aires clip,
preview-to-runtime VFX pose parity against a separate FirePoint, and Undo/Redo/
Save of the new setting alongside an edited event and effect placement. The new
PlayMode test runs CharacterAnimBrain, Animancer, RootMotionCCDriver and
CharacterMovementMotor with a CharacterController on temporary objects. It asserts
a jump above 2 m, landing within 0.25 m of the starting height, both timeline VFX
spawning at their actor-root offsets, yaw retained, and policy released at completion.
The disabled case stays planar. Production skill/prefab assets are not modified.

- Default assembly build passed: 0 errors, 110 existing warnings (27.27 seconds).
- PlayMode: 2/2 passed, job `4d2c61a4ee794b7184a7176c041d93c0`, 3.99 seconds.
  This tests the actual animation/movement/presenter path with helper's planar
  request, not a manually replayed full Party Command encounter.
- Native Unity compile passed. EditMode batch `ba64b34cfbfc42c7854b5c537670650d`
  passed 96/98 initially. The new save test's temporary effect needed an explicit
  lifetime; after fixing that fixture it passed in `a8e5876ad3c34842a23801e96810780f`.
  The existing 850x700 input test passed unchanged on isolated rerun
  `2b219c5e003743768a3f777d489293e1`. All 98 distinct cases therefore passed,
  including both vertical-policy preview variants and VFX lifecycle regressions.
- Live Aires window sampling at normalized 0.4125 measured +2.968272 m of root
  height. Restored its original playhead, target binding, selection and Lock.
  The retained draft enables vertical motion, with both VFX still CasterRoot.
  Source assets were not saved; current/expected working copies, Timeline/Hitbox/
  Parry sessions, VFX entries and placement transforms match. The added default
  false field was reconciled against the captured source baseline without
  replacing user data. Final status: `Unsaved: Timing · VFX`, no source conflict.
- Console still contains Inspector/PrefabPalette errors and a transient destroyed
  authoring-target reference from Test Runner scene recreation; the original
  Aires target was rebound and checked after testing. No compiler errors remain.
- No files or metadata were created/moved/renamed. An optional whole-project
  metadata scan was stopped without a result; it was not needed for these edits.

### Timeline Anchor Point terminology and resolution (2026-10-24)

- Editor-only UI: descriptive Anchor Point names, actual preview Transform path,
  explicit root fallback reasons, and After Spawn choices mapped to the existing
  parentToAnchor bool. No runtime/serialized-value changes or asset migration.
- Native Unity compile succeeded; scriptCompilationFailed=false and Console query
  for compiler errors returned zero. Existing PrefabPalette, TransformInspector and
  Animancer SoloAnimationEditor errors remain unrelated to this UI change.
- EditMode job `de3dc802a76342c29daaac63f80c05b2`: 10/11 passed in 12.88s.
  The new bound-transform fixture attempted to instantiate abstract CharacteContext;
  corrected it to inactive PlayerContext. Isolated rerun
  `079043c7b1554a94a8e8d1ca2f29c456` passed 1/1 in 2.37s. All 11 distinct cases passed:
  six model-only anchor/fallback cases, bound transforms/full hierarchy paths,
  both Aires root-motion preview modes, draft Undo/Save, and the real IMGUI scroll test.
- The IMGUI test exercised 1920x983, 1280x720, 1000x720, 998x720 and 850x700,
  scrolling to and clicking the bottom controls across multiple effects.
  Live Aires diagnostics resolved both current entries to `GameObject/Aires`;
  a read-only CastOrigin probe reported the missing runtime cast-point fallback.
- After reload/tests, restored target, selection, Lock and playhead. Timeline,
  Hitbox and Parry snapshots, working copies, source assets, VFX entry JSON and
  placement transforms all match the captured pre-change state exactly.
  Status remains `Unsaved: Timing · VFX`, with no conflict. No Save All was issued.
- No runtime code changed; no default-assembly build or new PlayMode run required.

## Gameplay camera ownership regressions

Run the Edit Mode `DefensiveParryCameraRunnerTests` and `PartyFollowUpRunnerTests`
for the shot transition matrix, stale/repeated release, parry framing and follow-up
hold. Run `GameplayCameraDirectorRuntimeTests`, `GameplayCameraImpulseRuntimeTests`
and `CameraOcclusionFadeRuntimeTests` in Play Mode. The director fixture loads the
production CameraHolder and StageIntroRig prefabs, introduces a second tagged
camera, attempts to open an NPC shop during the intro, and exercises normal
cutscene end, skill cancellation, intro skip after the input hold completes, and additive
scene unload. Play Mode also covers pooled target generation, melee target lock during
a handoff and an output impulse during Hit Lag. Inspect the rendered output, input, HUD,
lens, culling mask and return pose when adding a new shot type.
