# Camera System

## Overview

Gameplay uses an over-the-shoulder third-person camera built on Cinemachine 3.
The project keeps ownership of input, state, aiming, profiles, UI suppression,
and cinematic handoff.

| Component | Responsibility |
|-----------|----------------|
| `GameplayCameraController` | Free Look / Shoulder Aim state, yaw/pitch, FOV, cursor ownership, recoil, Cinemachine setup, and cutscene handoff |
| `CinemachineThirdPersonFollow` | Shoulder geometry, damping, camera distance, and obstacle push-in |
| `CinemachineThirdPersonAim` | Stable center-screen orientation |
| `ThirdPersonAimController` | Camera Aim Point and muzzle-obstruction validation |
| `PlayerTargetingController` | Post-Cinemachine nearest/reticle target commit for player commands |
| `ThirdPersonAimRigController` | Player/companion visual upper-body pitch toward the Aim Point |
| `ThirdPersonAimBoneMap` | Generic-rig Spine, Chest, and optional UpperChest bindings |
| `ThirdPersonCharacterProfile` | Per-character pivot, shoulder, distance, FOV, aim-rig, and fade calibration |
| `ThirdPersonOcclusionFader` | Local-player close-camera fade |
| `ThirdPersonReticleView` | Dynamic spread, Shoulder Aim contraction, hit marker, and muzzle-blocked marker |
| `PlayerTargetIndicatorView` | One screen-space arrow above the committed player target |

`GameplayCameraController` remains on `CameraHolder` so existing
`CutsceneSkillPresenter` references remain valid. Cinemachine runtime components
are created beneath that holder and the existing camera receives a
`CinemachineBrain`.

## Gameplay camera ownership

Gameplay code reads `GameplayCameraDirector.OutputCamera` for projection and aim.
This is the physical output on CameraHolder, including while a cinematic suspends TPS.
Standalone scenes can resolve the active tagged camera through the same property.
`OutputUpdated` publishes once per rendered output frame after Cinemachine, with a
pre-render fallback when an animation drives the output. Movement uses
`PlanarForward` for TPS heading. Fire, hit/VFX impulses, alignment, and settings
have dedicated Director methods and take no shot grant.

Use `TryBeginShot(owner, kind, out handle)` before taking input or starting a fade.
Retain the individual handle for that playback, including when the same actor starts
another request. Release it on completion, cancellation, and disable. Use
`HoldAndBlend` for authored combat holds, `BlendOut` for an ordinary return and
`Immediate` to discard the combat pose. Combat presenters use the typed begin
methods to validate the actor/profile and configure the rig in the same call.

The transition table in GameplayCameraDirector allows Parry to replace Parry and
Follow-up to replace either combat shot. Follow-up owns its hold and return blend.
NPC, Stage Intro, Skill/Chain cinematics and Dialogue may replace combat. The
first presentation owns the output until cleanup ends. Rejected requests are
dropped. Dialogue presents portraits on its own cameras. Only cinematic releases
start the configured CutsceneDirector cooldown. NPC uses the same exclusivity
during both fades and can open during that cooldown.

## Camera States

### Free Look

- Mouse delta orbits the camera.
- The camera never auto-recenters.
- WASD movement is camera-relative.
- The character faces movement direction.

During a momentum Slide, character yaw follows the camera's planar Aim direction
even without holding right mouse. Looking around turns the actor while slide
momentum keeps its travel direction; WASD still controls limited steering/braking.
Facing retains rotation smoothing and respects Rotate locks.

During a Light/Heavy melee combo, camera orbit remains free but cannot steer the
actor. Melee follows the target captured on its first press; buffered presses do
not retarget from the camera. With no target or after target loss, the attack keeps
its heading until the combo ends. See `MELEE_COMBO.md` for the facing lifecycle.

### Shoulder Aim

- Hold right mouse button.
- The v1 camera stays on the right shoulder.
- Character yaw follows the camera's planar forward.
- Camera distance and FOV blend to their aiming values.
- Camera impulse strength is reduced.

### Hip Fire

Hip fire is allowed. A fired shot starts a short combat-alignment window so the
character turns toward camera yaw while spread and reticle bloom communicate
the lower precision.

## Aim Point and Muzzle Trajectory

`ThirdPersonAimController` casts from the center of `GameplayCameraDirector.OutputCamera` and writes the
validated result to `PlayerContext.aimTarget`. Projectile skills use the full
3D direction from their cast origin to this point.

For actors with authored hit zones, camera aiming accepts only colliders mapped
by `CharacteContext.ColliderRefs` or registered live Special Shoot Points. It
ignores the movement/body collider and unmapped model colliders, matching normal
weapon-projectile hit eligibility. Otherwise the camera could converge on the
large `CharacterPosition` capsule in front of the visible limb while the bullet
ignores that capsule and misses the actual hurtbox. The muzzle obstruction probe
uses the same actor filter. Solid world cover and legacy actors without hit-zone
mappings retain their existing collision rules.

Weapon projectiles do not spawn with the camera ray direction directly. The
weapon resolves a direction from `WeaponSystem.FirePoint` to the Aim Point,
applies the current spread cone, and stores that explicit direction in
`WeaponShotContext` and `WeaponProjectileSpawnContext`. Nearby walls therefore
block a shot even when the camera can see around them.

For weapon shots, every Aim Point in front of the muzzle along the camera's
forward axis is used exactly, including targets less than one world unit away.
Do not impose a minimum convergence distance on these hits: extending the point
past a nearby arm or other small hurtbox makes the trajectory miss the reticle.
Only when the Aim Point is level with or behind the muzzle does the weapon
extend it along the camera ray to one world unit ahead, preventing backwards
shots. The shared muzzle-blocked probe uses the same aim point as the unspread shot.
Camera and AI sources share the convergence/spread algorithm through `WeaponAimSource`.
Spread and intervening physical cover can still cause a shot to miss the reticle.
The original `AimPoint` and `PlayerContext.aimTarget` remain the camera hit for
visual aiming and projectile skills. This does not move the projectile spawn
origin or prevent a muzzle from physically penetrating geometry.

Player and companion colliders are ignored by friendly projectiles. Wall
collision remains active through `ProjectileLayerUtility`.

## Post-camera Soft Target Contract

`PlayerTargetingController` subscribes to the Director output-updated event and commits exactly
once per frame for the Director output. Selection and `PlayerTargetIndicatorView` placement therefore
use the same final camera transform and projection. Input callbacks read the last committed target;
getters never perform a fresh scan during the button press. Nearest selection may
commit an off-screen target, in which case its arrow remains hidden until it enters view.

Without accepted Aim (`WeaponSystem.IsAiming == false`), selection uses the shortest
3D distance between player and enemy context positions within `maximumRange` (30 m
by default). It includes enemies outside/behind the camera and checks line of sight
from the player's scoring point. A closer eligible enemy replaces the current one
on the next post-camera update; equal distances retain the current target.

While right-mouse Aim is active, the target score is the pixel distance from screen
centre divided by screen height, so the authored circle remains circular on 16:9
and ultrawide displays. Camera LOS, acquire/release hysteresis and the unscaled
switch delay apply in this mode. Releasing Aim resumes nearest selection.
Action-specific LOS validation uses the same player/camera origin as selection.
When gameplay input is suppressed, the camera/owner is unavailable,
or the committed actor becomes invalid, the target and arrow normally clear.
An active melee combo retains the committed target from its first press, skipping
nearest/reticle selection until completion/interruption. Range, visibility, and a new
enemy under the reticle cannot replace it. The arrow remains on the locked enemy
when on-screen and hides when off-screen or input/camera is suppressed. Temporary
camera/input suppression does not discard that combo's target. If the original
target dies, disables, destroys, or becomes untargetable, the lock stays empty for
the rest of the combo; a targetless combo likewise cannot acquire midway. Normal
selection resumes on the next post-camera update after melee ends.
This is command-facing soft
lock only: `ThirdPersonAimController`, muzzle obstruction, spread, and projectile trajectory retain
their existing Aim Point contract.

## Upper-body Aim

`ThirdPersonAimRigController` applies visual pitch only. Character root rotation
continues to own yaw, so the procedural pose does not double the horizontal
turn performed by player movement or AI facing.

The player follows the validated Aim Point during Shoulder Aim and the brief
Hip Fire combat-alignment window. Companions follow their AI Aim Point while
their weapon is aiming or firing. Releasing combat alignment blends the last
valid pitch back to the animation pose instead of resolving a new direction
toward world origin.

Pitch is clamped by `maximumUpperBodyPitch` (default `55` degrees) and
distributed across only the resolved Spine, Chest, and UpperChest bones.
Profiles with weapon AimIK use the current weapon aim sample and the evaluated animation weights to aim the barrel after blending. Other profiles use the procedural torso pitch described above.
When the stationary ADS pose fades on release, its last aim direction follows the
actor through the turn back to travel. PlayerMovementCC caps that turn with
Aim Release Turn Speed (300 degrees/second by default) and reports the walk
direction in the actor's new facing frame. While turning, the locomotion mixer
uses the continuous angle between the directional clips.
The muzzle is authored on the weapon model and follows the animated hand/model
directly. The rig no longer creates a FirePoint pivot or changes muzzle transforms.
`WeaponAimResolver` computes trajectory independently from that muzzle to the
source's aim point. AI uses the same resolver with its own target, without a camera.
Rotation-locking states and exclusive full-body animation playback suppress the
procedural pose and blend it out. `maximumUpperBodyYaw` remains serialized for
compatibility but is not used by the pitch-only controller.

Humanoid Animators resolve the three bones through `HumanBodyBones`. Generic
visual prefabs must place `ThirdPersonAimBoneMap` on the Animator GameObject and
bind their rig transforms. A missing Generic map disables only the visual pose
and emits one warning; gameplay aiming and projectile direction are unchanged.
The bindings are resolved again whenever a character model is swapped.

## Collision and Occlusion

`CinemachineThirdPersonFollow.AvoidObstacles` pushes the camera inward for world
geometry. The follow camera and Defensive Parry shots ignore colliders on
`Ally`, `Enemy`, and `EnemyHitbox` when checking for obstacles. Free Look can
therefore orbit behind a nearby enemy while a wall still shortens the camera
distance. Aiming uses its own filter and can still hit the enemy.
The old world-geometry cutout component is disabled
at runtime; levels are not modified for the camera.

When pushed very close, the local character fades through
`ctx.Visibility.SetCameraOcclusion(owner, alpha)`. ZLZ visuals receive the
camera contribution on their own material instances as `_DitherOcclusionAlpha`;
gameplay teleport/appear/disappear continues using `_DitherAlpha`. The strongest
occlusion request wins, and releasing one owner preserves the others, including
the legacy `ZLZ_OcclusionFader` contribution. No ZLZ MaterialPropertyBlock is
written, preserving renderer lighting/probe data. Dither must be enabled;
`Receive Occlusion Fade` only controls the separate ZLZ manager, not this explicit
gameplay camera request. ASP materials retain the existing `_Dithering` fallback.

Every active character whose target identity is `Companion` fades
fully while its collider overlaps the capsule between the gameplay camera and
player pivot, whether or not the player is aiming. While aiming or during a
Defensive/Cooperative Parry camera shot, a
renderer-bounds fallback additionally catches companion meshes that enter the
same visual corridor or come close to the camera, even when oversized parts
such as hats extend beyond the actor collider.
`CameraHolder > GameplayCameraController > Companion Fade Radius` controls both
checks (`0.3` meters by default). All overlapping companions fade together,
including field allies and runtime helpers, without disabling their AI,
colliders, targeting, or other gameplay. The fade releases when they leave the
camera corridor or gameplay camera control hands off to a cutscene/NPC
presentation. A companion with `ctx.DefensiveParry.IsExecuting`, plus the
current camera's Cooperative participants, is excluded from companion occlusion.
Existing camera fade clears immediately on guard acceptance, rather than slowly
revealing an ally that was already hidden near Player. The exclusion lasts
through Impact/Exit recovery even when the camera owner has released or no shot
could start; normal occlusion resumes when guard execution finishes. Gameplay
warp fade remains separate. Actor discovery
uses the active context registry; inactive/removed actors and replaced visibility
bindings release the old request. Model replacement and weapon refresh carry the
current request to the new material instances; disabling/pooling clears camera
requests without clearing gameplay concealment.
Character and mounted-weapon materials using `ASP/Character` must enable
`Alpha Clipping` (`_ALPHATEST_ON`) so the camera-owned `_Dithering` value is
rendered on every visible part.
Close-camera, companion occlusion, and animation fades remain visual concerns;
disabling the camera fader releases only the camera-owned fade.

## Camera Recoil and Impulses

Gun data supplies hip/aim spread, movement penalty, bloom, recovery, and camera
kick. Stability reduces spread and recoil. `ShakeCamera` animation markers
still subscribe from the player, field allies, and helper, but now generate
short Cinemachine impulses. Shoulder Aim applies a lower impulse multiplier.

Per-Hit `Camera Shake Strength` uses the same impulse path after confirmed damage.
Per-Hit and per-VFX **Enable Camera Shake** checkboxes suppress their impulse and
timeline marker when unchecked, retaining authored strength/duration. The
`cameraShakeDisabled` flag defaults to false so older positive-strength data
stays enabled. Strength 0 remains off; first checking an unconfigured entry sets
strength to 1. VFX still spawns and successful Hits still deal damage when their
camera shake is disabled.
The runtime camera explicitly creates a channel-1 **Uniform / Bump** impulse
definition lasting **0.2 seconds** and a listener at the **Noise** pipeline stage.
Do not rely on the Cinemachine component's Inspector `Reset`: `AddComponent` in
PlayMode leaves its constructor defaults in Legacy mode with a null RawSignal,
which silently generates no impulse. Camera regression tests must exercise
`GameplayCameraController` rig creation and assert movement of the output camera,
without configuring an impulse source in the fixture.

`AddImpulse(strength, duration)` supports per-Hit and per-VFX duration in seconds.
Zero or invalid duration falls back to 0.2 seconds; nonpositive or nonfinite
strength produces no signal. Each call owns an independent impulse definition:
Cinemachine retains that definition in its signal, so mutating the shared source's
duration would also retime earlier overlapping shakes. The original one-argument
API keeps the default marker behavior. Shoulder Aim attenuation applies to both.

## UI and Cursor Ownership

Gameplay locks and hides the cursor. It unlocks and suppresses camera input
while inventory, passive tree, active-skill screen, pause menu, or cinematic
skill playback is active.

The pause menu creates a camera settings panel for horizontal sensitivity,
vertical sensitivity, invert Y, and FOV. Values use independent `PlayerPrefs`
keys, so old save data remains valid and missing values receive defaults.

World-space character UI uses the `WorldUI` layer and is rendered by the
`WorldUICamera` overlay in `CameraHolder`. `WorldUICameraSync` copies the main
camera transform and projection after Cinemachine updates so overhead health,
stagger, and ChainReady displays use the same framing in free look, Shoulder
Aim, and animated camera states.

## Cinematic Handoff

`Billboard` reads `GameplayCameraDirector.OutputCamera`. This prevents a bootstrap scene's other `MainCamera` from steering
Special Shoot Point markers and overhead bars. Billboards copy the camera's
full world rotation, including roll, after the camera synchronization step.

The presenter obtains a SkillCutscene grant and the Director suspends the TPS controller. The
controller disables its Cinemachine camera and brain, allowing the existing
camera-holder Animancer clip to drive the real camera. On re-enable, Cinemachine
invalidates its previous state and restores the preserved TPS yaw/pitch without
an isometric snap. World-space billboards and the camera-owned occlusion fader
run after camera synchronization and late character pose adjustments, so they
consume the final camera and renderer transforms after a cinematic handoff.

## NPC Presentation Handoff

`NpcPresentationController` owns the in-world NPC station/shop handoff. An
interaction fades to black over `0.25` seconds, enables a high-priority
Cinemachine camera authored by `NpcPresentationTarget`, lays out the station UI
on the right side of the Safe Area, then fades back over `0.30` seconds. The
current Abbygail framing reserves about 28% of the screen for the real map NPC
on the left and 72% for the existing Shop UI on the right.

The handoff does not change `Time.timeScale`, so the NPC's idle animation keeps
playing. It disables Player input, planar movement, knockback, and gravity;
hides the Player renderers, HUD, interaction prompt, and gameplay reticle; and
restores each previous state when the shop closes. Escape, gamepad East, and
the Shop close button all use the reverse fade. Pause input is consumed by the
presentation before `UIMunuBar` can open a stacked menu.

`GameplayCameraController.GameplayInputEnabled` treats an active NPC
presentation like the other camera handoffs. Do not independently raise a shop
camera's priority or disable the gameplay camera; route it through this owner so
cursor, input, HUD, and restoration remain paired.

## Character Authoring

Every `CharacterStats` asset contains a `Third Person/TPS Profile`. The default
profile is valid when no character-specific calibration is supplied. Tune:

- pivot and shoulder offsets
- free/aim distance
- free/aim FOV
- pitch limits and sensitivity multipliers
- spine/chest/upper-chest pitch weights
- collision radius and fade distances

`CharacteContext.ResolveReferences` creates `ThirdPersonAimRigController` for
player and companion identities at runtime, including dynamically spawned
helpers and swapped character models. Generic character visual prefabs must
also author `ThirdPersonAimBoneMap`; the third-person authoring validator checks
every character registered in `CharacterDatabase`.

## Defensive Parry shot settings

The defender's `DefensiveParryActorProfile` owns the **Camera** settings (Aires uses
`Assets/Data/DefensiveParry/GuardSetting.asset`): enabled, local position/rotation,
FOV and blend-in/hold/blend-out timings. The guard supplies this profile when it
arrives; Player self guard supplies the same profile immediately without a warp.
`GameplayCameraController` snapshots the values until return completes;
editing the asset affects subsequent shots. Camera disabled does not cancel Parry.
Cinemachine, obstacle avoidance, presentation priority and owner-checked cleanup
remain camera responsibilities. Timing remains unscaled for HitLag readability.

Gameplay camera rig creation and both impulse entry points configure
`CinemachineImpulseManager.IgnoreTimeScale = true` in addition to the Brain's
unscaled updates. Hit/VFX impulse durations and frequencies therefore use real
time even during global Hit Lag; an impulse already in flight keeps advancing,
and new impulses can begin during the slowdown. This clock applies to all
Cinemachine impulses managed by that singleton, including during global pause.

## Select Screen

`Assets/Scripts/SelectCharactor/CameraManager.cs` continues to switch its own
Cinemachine cameras for character/map selection. It is separate from gameplay
TPS state.
