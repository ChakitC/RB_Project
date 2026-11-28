# Weapon System

`WeaponSystem` is the public runtime facade for weapon equip, fire, reload,
ammo, projectile spawning, weapon visuals, and runtime weapon effects.

Keep `WeaponSystem` as the facade until callers are intentionally migrated.
Public mirror fields still exist for inspector/debug compatibility, but new
code should read weapon state through explicit facade properties and methods.

Combat Surge's `ReloadSpeed` modifier is sampled when a reload is accepted.
WeaponSystem divides every magazine/per-bullet phase and `GetReloadAnimDuration`
by this snapshot (1.3 for +30% speed). That reload keeps its speed if the buff
expires; a later reload samples again. Existing `ReloadTime` modifiers still apply.
See [Passives](PASSIVES.md) for Roma's charge, activation and expiry rules.

`TransferReserveToMagazine(int amount)` returns the actual number transferred,
limited by free magazine space and available reserve. It respects infinite
reserve, synchronizes the equipped instance and ammo UI, and neither starts a
reload animation nor emits Reload. An existing full-magazine or per-bullet reload
continues using the updated ammo state. Roma's Slip Reload uses this API with
ceil(25% current capacity); its per-Dash and per-Surge limits belong to the passive.
Existing free `RestoreMagazine` APIs retain their original behavior. Fast Hands
raises the Surge reload-speed snapshot from 1.3 to 1.4.

## Inventory icon art

Weapon inventory sprites use `Assets/Spain/Weapon_Icon/Cutout/` (2026-10-25).
The six square PNGs contain transparent weapon artwork extracted from the vintage
ScreenPrint set. Original renders and ScreenPrint composites are retained.
The shared `Resources/UI/ItemIconView.prefab` places the corresponding Common,
Rare, Epic or Legendary `BgWepon` sprite underneath; weapon subtypes do not add
another color scheme. Import as Single/FullRect Sprite with alpha transparency,
mipmaps disabled, Clamp wrap and Bilinear filtering.
Existing GunConfig icon references for SMG_RB01, SMG_RB02, SMG_GR01, HMG_RB01
and SR_RB_01 point to the matching new sprites. Enemy SMG and HMG turret variants
continue sharing their corresponding weapon icon.
PT_RB01 is imported but has no matching GunConfig or existing serialized icon
consumer. Configurations without both a model and icon were left unchanged.
Generation prompts and source provenance: `Docs/Art/WeaponIconPrompts.txt`.
Cutout/colorway prompts and preview captures: `BuildArtifacts/ItemIcons/`.

## Legendary rarity compatibility

`WeaponRarity` and `ItemRarity` retain Common=0, Rare=1, Epic=2 and append
Legendary=3. Legendary weapon instances retain their identity through save/load,
clone and shop previews. They initially share Epic's one main/two sub affixes,
shop price premium and dismantle reward. An explicit Legendary entry in
`WeaponUpgradeCurve.rarityLevelCaps` wins; otherwise the Epic cap applies.
Optional Legendary drop pools/pickup shells fall back to Epic when unset.
Existing shop/drop random probabilities are unchanged; Legendary is available
for explicit authoring or grants. See [Inventory and items](INVENTORY_AND_ITEMS.md)
for the shared UI and accessory definition rarity rules.

## Main Files

- `Assets\Scripts\Player\WeaponSystem.cs`
- `Assets\Scripts\Player\StatsHub.cs`
- `Assets\Scripts\Weapons\WeaponInstanceData.cs`
- `Assets\Scripts\Weapons\WeaponAffixRuntimeController.cs`
- `Assets\Scripts\Weapons\WeaponUpgradeRuntimeController.cs`
- `Assets\Scripts\Player\WeaponStatSnapshotBuilder.cs`
- `Assets\Scripts\Player\WeaponAmmoState.cs`
- `Assets\Scripts\Player\WeaponReloadController.cs`
- `Assets\Scripts\Player\WeaponFireController.cs`
- `Assets\Scripts\Player\WeaponRuntimeEffectDispatcher.cs`
- `Assets\Scripts\Player\PlayerInventory.cs`
- `Assets\Scripts\CharacterEquipment.cs`

## Public Facade Surface

External callers currently use `WeaponSystem` for:

- equip/state: `Equip`, `CurrentWeapon`, `CurrentWeaponInstance`,
  `NotifyWeaponInstanceChanged`
- fire/reload: `SetFiring`, `TryShoot`, `TryReload`, `CancelReload`,
  `GetReloadAnimDuration`, `IsReloading`, `IsFiringHeld`,
  `CurrentFiringMode`, `IsFiringActivity`
- ammo: `CurrentAmmo`, `MagazineSize`, `CurrentReserveAmmo`,
  `ReserveAmmoSize`, `IsMagazineEmpty`, `CanRestoreMagazine`,
  `RestoreMagazine`, `CanRestoreReserveAmmo`, `RestoreReserveAmmo`,
  `GrantFreeAmmo`
- aim/visual: `OnAim`, `IsAiming`, `FirePoint`, `BindFirePoint`,
  public `ctx`
- runtime effects: `SpawnAffixProjectile`

Public mirror fields such as `damage`, `fireRate`, `magazine`,
`maxMagazine`, `reserveAmmo`, `reloadTime`, `critRate`, `critMultiplier`,
`stability`, `bulletSpeed`, and `staggerPower` must remain valid while the
compatibility window is still open. External callers should not add new direct
reads or writes to these fields.

Current migrated callers:

- `StateHub` reads `IsMagazineEmpty` and `IsFiringActivity`.
- `CharacterAnimDriver` reads `CurrentFiringMode` to play shot pulse animation
  only for semi-auto shots.
- `CharacterAnimatorController_2` reads `IsFiringActivity`.
- `PlayerMovementCC` reads `IsAiming` and `IsFiringActivity`.
- `CharacterVisualController` reads `FirePoint` and writes through
  `BindFirePoint`.

## Equip Flow

At player startup, `PlayerInventory.Start` fills the equipped magazine and finite
reserve after loading the saved loadout (or equipping the default weapon). It uses
the weapon facade's restore APIs, so current stat limits, instance state and ammo
notifications stay synchronized. This runs once per player initialization; ordinary
weapon switching and disable/re-enable do not refill ammo. Infinite reserve is unchanged.
Restoring an instance on equip clamps its magazine to the derived capacity, including
capacity upgrades, rather than the base gun capacity.

Validation: `StartingAmmoTests.StartupFillsAmmoAndEquipPreservesIt` covers the
no-save-manager startup path in both Start orders, finite/infinite reserve,
instance synchronization, repeat equip and derived magazine limits. It passed
in Edit Mode; the existing Reload Play Mode filter passed 6/6 at time scale 1.
The original time scale 0.1 was restored. Assembly validation passed with 0 errors
and 110 warnings. A real saved-loadout startup and HUD playthrough remain unverified.

`CharacterEquipment` and `PlayerInventory` can both lead into weapon equip.
`CharacterEquipment.Equip` updates character equipment state, mirrors the
current weapon into `ctx.currentWeapon`, and calls `WeaponSystem.Equip`.

`WeaponSystem.Equip`:

1. syncs the previous weapon instance state
2. stops active firing/reload activity
3. assigns `currentWeapon` and `currentWeaponInstance`
4. marks derived stats dirty
5. mirrors weapon into `ctx.currentWeapon`
6. copies weapon config values into public mirror fields
7. resolves projectile prefab and fire behavior
8. notifies runtime effect handlers
9. marks `StatsHub` dirty
10. refreshes derived stats
11. initializes ammo state from the weapon instance
12. syncs ammo mirrors and instance state
13. updates ammo UI
14. refreshes weapon visuals
15. plays equip cue when the weapon changed

### Weapon Visuals And Character Visibility

Step 14 goes through `CharacterVisualController.BuildModelFromWeaponDef`, which mounts the weapon
prefab into the hand bones and then calls `ctx.Visibility.RefreshVisualRenderers()` once, after both
hands are settled.

That call is not optional. A mounted weapon is a new renderer under the character model, and
`ZLZ_CharacterVFX` caches its renderer list — without the refresh the weapon is not part of the
character's dither, so it stays fully solid while its owner fades out, teleports, or is hidden for an
interruption. The refresh also re-applies the current alpha immediately, because rebuilding the
renderer list resets the dither to visible; that is what stops a weapon swap from popping on screen
while the character is hidden.

Consequences for weapon authoring:

- A weapon material must use a shader that exposes `_DitherAlpha` (`ZLZ/AnimeToon/Character`).
  A weapon on `Toon/TC_CustomToonOutline` cannot fade with its owner.
- The mounted weapon gets its own material instance per character, so two characters holding the
  same weapon fade independently and the shared `.mat` asset is never written at runtime.
- Because the weapon lives under `ModelRoot`, a dialogue clone of the character carries the weapon
  it is actually holding, with its own material instances.

## Derived Stats

Weapon stats come from `WeaponStatSnapshotBuilder` and `StatsHub`.

`StatsHub` calculates base character stats, weapon stats, level scaling, status
modifiers, passive modifiers, affix modifiers, and upgrade modifiers through
`IStatModifierProvider`.

### Modifier scope and calculation order

`CharacterStatFormula` applies `(base + sum Flat) * (1 + sum AddPercent / 100) * product Multiply`
in two layers. `WeaponOnly` modifies the weapon contribution first; character
level-scaled stats are added next, then `Global` modifiers apply once. Damage,
CritRate and CritMultiplier use this split; CritMultiplier adds the character
bonus above 1. Skill base damage uses character damage and Global modifiers only.
Weapon-only upgrades and affixes therefore do not increase skill base damage.

WeaponOnly supports Damage, CritRate, CritMultiplier, FireInterval, ReloadTime,
ReloadSpeed, Stability, BulletSpeed, MaxMagazine and MaxReserveAmmo. Other stats
remain Global; unsupported scope/stat pairs are authoring errors and are ignored
by the weapon layer. Existing generic modifiers default to Global (enum value 0).
Direct shot/pre-damage patches retain their existing combat phase.

Weapon-origin modifiers carry the granting weapon instance ID. Matching by
GunConfig alone is insufficient: two inventory instances can share one config.
Unbound WeaponOnly modifiers from accessories/character passives affect the
equipped weapon. StatsHub signatures include scope, modifier binding and current
weapon instance; unequip/swap refreshes the cache. Foreign-weapon getter queries
exclude modifiers bound to the equipped instance. Inventory previews use their
own instance ID and do not mutate inventory.

Clamp and round after both layers. The 20% minimum for Damage, MoveSpeed, MaxHP
and MaxStamina uses the original pre-modifier base, not the upgraded weapon
contribution. Stamina regeneration conversion remains a post-formula operation.
For character damage 20, gun damage 80, weapon +20%, Global flat +10 and Global
+30%, attack damage is `(80*1.2 + 20 + 10)*1.3 = 163.8`; skill base damage is 39.

`StatModifierRules.StackValue` aggregates upgrade steps as well as passive/status
stacks: Flat/AddPercent multiply by count; Multiply uses `max(0, 1+(value-1)*count)`.
Zero factors are valid and must not be skipped as empty bonuses. Independent
modifier groups still multiply. Milestone reload buffs explicitly enable modifier
and duration overrides and retain their granting weapon instance binding.

`Tools > RB > Stats > Preview Scope Migration` reports legacy weapon data;
`Apply Scope Migration` upgrades each definition/curve once using a schema marker.
Changed affix passive graphs are copied into weapon-owned subassets, preserving
the original graph for other consumers and preserving passive/rule/step IDs.
Original subassets are retained. Numeric rolls, upgrade levels and save files are
not rewritten. New recipe generation authors supported weapon stats as WeaponOnly.

The 2026-10-08 migration updated 28 assets (one curve, 27 affix definitions);
a repeat changed zero assets. Evidence and before/after synthetic stat samples:
`../../../BuildArtifacts/StatScopes/migration-applied.json`. For character Damage 20
and gun Damage 80, the default curve at level 10 changes attack Damage from 102
to 101.6 and skill base from 20.4 to 20. The maximum Damage affix roll changes
104 to 103.2 and skill base 20.8 to 20. These are controlled examples, not a
rebalance of the authored numeric values. Conditional combat affixes are idle in
the report's preview samples; their lifecycle is covered by runtime tests.

`MaxReserveAmmo` is resolved after `MaxMagazine`, because weapons without an
explicit reserve limit derive their capacity from magazine size. The final
reserve capacity is included in `WeaponStatSnapshot`. Increasing the limit does
not add ammo; decreasing it clamps the current reserve count. Infinite-reserve
weapons bypass reserve-capacity modifiers.

`StatsHub` keeps a modifier snapshot and input signature. When base stats, level,
current weapon, provider state, or modifier output changes during a cache
refresh or fallback probe, `StatsHub` refreshes its cached values and increments
`StatsHub.Revision`. Reading `StatsHub.Revision` is side-effect free.

`WeaponSystem` subscribes to `StatsHub.StatsDirty` as the normal path and also
observes `StatsHub.Revision`. It uses throttled fallback probes to catch silent
input changes without scanning providers every frame. Weapon derived stats
refresh only when needed:

- before shooting
- before reloading
- during equip
- when a weapon instance changes
- when a caller needs derived ammo/stat limits
- when a throttled fallback probe detects a silent input change

Do not force `WeaponSystem` to recalculate all derived stats or run unthrottled
signature probes every frame.

### Test Stage Weapon Baseline

The five complete player/drop weapons use this baseline. Critical identity
comes from the character, so every weapon has 0 added critical chance and a
neutral `1x` critical multiplier.

| Weapon | Damage | Interval | Magazine / Reserve | Reload | Stability | Stagger | Bullet Speed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Roma SMG `SMG_RB01` | 12 | 0.10s | 30 / 240 | 1.6s | 45 | 8 | 50 |
| Aires rifle `SMG_RB02` | 14 | 0.10s | 36 / 288 | 1.4s | 65 | 10 | 55 |
| Feno HMG `HMG.RB.01` | 19 | 0.15s | 100 / 200 | 3.0s | 35 | 18 | 45 |
| Milano sniper `SR_RB_01` | 180 | 0.70s | 5 / 40 | 0.35 + 0.45/round + 0.25s | 80 | 35 | 100 |
| General rifle `SMG_GR01` | 18 | 0.12s | 30 / 240 | 1.8s | 55 | 10 | 50 |

All five have base buy/sell prices of 300/90. Direct weapon headshots use the
shared 1.5x head hit-zone multiplier. `Enemy_SMG_GR01` is not in item, shop, or
drop databases and must remain separate from the player rifle.

### Test Stage Upgrade Curve

Rarity caps remain Common +10, Rare +20, and Epic +30. Each upgrade level adds
0.2% Damage, reduces Fire Interval by 0.1%, reduces all reload durations by
0.2%, and adds 0.5 Stability. Levels +10, +20, and +30 each add 5% magazine
capacity. Reload modifiers apply to full-magazine reload and to sniper start,
per-round insert, and end delays.

Milestones are:

- +10: 3% chance for one ammo-free extra projectile.
- +20: every 20th shot fires one ammo-free extra projectile.
- +30: completing a reload reduces Fire Interval by 8% for 2 seconds.

The gold cost to reach target level `L` is `20 + 5 * (L - 1)`. Scrap cost is 1
for +1 through +10, 2 for +11 through +20, and 3 for +21 through +30. Cumulative
costs are +5 150/5, +10 425/10, +15 825/20, +20 1,350/30, +25 2,000/45, and
+30 2,775/60 (gold/scrap).

### Test Stage Weapon Affix Pool

Weapon affixes use stable, namespaced ids. The test-stage pool intentionally
supports firearm weapon types only: Sniper, Shotgun, Pistol, Rifle, Smg, and
Hmg. Melee and Spirit require their own affix pools.

Sub-affixes are permanent stat modifiers while the weapon is equipped:

| Id | Display Name | Modifier | Roll | Weight | Weapon Types |
| --- | --- | --- | ---: | ---: | --- |
| `weapon.sub.damage.v1` | Sharpened Rounds | Damage, AddPercent | +2% to +4% | 1.0 | All firearms |
| `weapon.sub.crit_rate.v1` | Calibrated Sights | CritRate, Flat | +1 to +3 | 1.0 | All firearms |
| `weapon.sub.fire_interval.v1` | Fleet Trigger | FireInterval, AddPercent | -6% to -3% | 1.0 | All firearms |
| `weapon.sub.reload_time.v1` | Rapid Loader | ReloadTime, AddPercent | -9% to -5% | 1.0 | All firearms |
| `weapon.sub.bullet_speed.v1` | Velocity Bore | BulletSpeed, AddPercent | +10% to +18% | 0.85 | All firearms |
| `weapon.sub.max_magazine.v1` | Extended Magazine | MaxMagazine, AddPercent | +8% to +12% | 0.85 | Rifle, Smg, Hmg |
| `weapon.sub.crit_multiplier.v1` | Precision Bore | CritMultiplier, Flat | +0.08 to +0.15 | 1.0 | All firearms |
| `weapon.sub.stability.v1` | Balanced Frame | Stability, Flat | +6 to +10 | 0.85 | All firearms |
| `weapon.sub.max_reserve_ammo.v1` | Ammo Harness | MaxReserveAmmo, AddPercent | +15% to +25% | 0.65 | All firearms |

Main-affixes add conditional weapon behavior:

| Id | Display Name | Behavior | Weight | Weapon Types |
| --- | --- | --- | ---: | --- |
| `weapon.main.reload_stability.v1` | Steady Reload | Reload grants +10 to +20 Stability for 3 seconds | 1.0 | Pistol, Rifle, Smg, Hmg |
| `weapon.main.reload_damage.v1` | Combat Loading | Reload grants +8% to +12% Damage for 3 seconds | 1.0 | All firearms |
| `weapon.main.reload_crit_rate.v1` | Deadeye Chamber | Reload grants +6 to +10 CritRate for 3 seconds | 1.0 | Sniper, Shotgun, Pistol, Rifle |
| `weapon.main.echo_chamber.v1` | Echo Chamber | Every 10th shot fires an ammo-free projectile at 70% damage | 1.0 | Rifle, Smg, Hmg |
| `weapon.main.breach_chamber.v1` | Breach Chamber | Every 4th shot fires an ammo-free projectile at 45% damage and 90% speed with 1.75x stagger and a 0.75-unit, 0.12-second MiniStun knockback | 1.0 | Sniper, Shotgun, Pistol |

Echo Chamber and Breach Chamber use a deterministic `procChance` of 1. Echo
falls back to the equipped weapon's projectile config and prefab. Breach uses
`WeaponAffix.BreachProjectile`, falls back to the equipped weapon's projectile
prefab, and does not add explosion modules or separate VFX.

Different affix ids may intentionally modify the same stat. A reload main-affix
can therefore combine with a permanent sub-affix for the same stat. Exact affix
ids remain unique on a weapon instance.

Known asset-only limitations:

- Timed reload buffs can remain active for their remaining duration after the
  actor swaps weapons.
- The affix shot counter persists on the weapon instance across reloads and
  weapon swaps.
- MaxMagazine and MaxReserveAmmo affixes increase capacity without granting
  the additional ammo immediately.
- The namespaced affix ids replace the earlier test ids. Existing test saves
  using `Damge.1`, `Crit.1`, or `Stabiity.1` must be reset; there is no runtime
  migration for those ids.

### Stability Percentage

`Stability` is authored and exposed as a percentage from `0` to `100`:

- `0%` keeps the full authored projectile spread.
- `50%` halves the combined base spread, movement penalty and bloom.
- `100%` removes projectile spread.

The spread multiplier is `1 - (Stability / 100)`, shared by Player and AI.
The old FirePoint rotation sway and return-speed settings are removed.
Camera recoil remains separate from projectile spread.

Final Stability is clamped to `0-100%` after all modifiers. A `Flat` Stability
modifier adds percentage points, so `30 Stability + 10 Flat = 40%`. Author
these values as whole percentages, not `0-1` normalized values.

### Damage Range Falloff

Projectile damage is finalized through `DamageCalculator`, which applies range
falloff before critical and armor modifiers. Current falloff profiles are:

| Weapon Type | Free Range | Damage Drop After Free Range |
| --- | ---: | ---: |
| Sniper | 120 units | none |
| Shotgun | 12 units | 2% base damage per unit |
| Pistol | 25 units | 0.5% base damage per unit |
| Rifle | 40 units | 0.3% base damage per unit |
| SMG | 3 units | 8% base damage per unit |
| HMG | 30 units | 0.4% base damage per unit |
| Melee | infinite | none |

## Stat Modifier Contract

Any component that contributes runtime modifiers should implement
`IStatModifierProvider` and raise `StatModifiersChanged` when its modifier
output changes. `StatsHub` subscribes to provider events and uses signature
checks as a safety net when a provider forgets to notify. In editor or
development builds, silent signature changes can log a warning so the provider
event can be fixed.

This applies when changes affect weapon-relevant stats such as:

- `Damage`
- `CritRate`
- `CritMultiplier`
- `FireInterval`
- `ReloadTime`
- `Stability`
- `BulletSpeed`
- `MaxMagazine`

This applies to status effects, passive modifiers, weapon affixes, weapon
upgrades, and any custom dynamic modifier provider.

## Projectile Pooling

Projectiles are managed through `ProjectilePool` (singleton, `DontDestroyOnLoad`), which reuses instances instead of calling `Instantiate`/`Destroy` on every shot.

**Atomic spawn lifecycle** — spawning is a two-step transaction. A projectile is never active
while its runtime state is incomplete:

```
AcquireInactive  ->  reset from prefab  ->  write context/stats/layer  ->  ActivateForSpawn
   (inactive)                                                                (SetActive true)
```

- `ProjectilePool.AcquireInactive(prefab, pos, rot)` pops an idle instance (or creates one) and
  calls `Projectile.BeginSpawn`, which restores every authoring field from the source prefab,
  places the Rigidbody, and leaves the object **switched off**.
- The caller applies its layer, its `ProjectileContext`, and its stats.
- `ProjectilePool.ActivateForSpawn(instance)` calls `Projectile.CompleteSpawn`, which activates the
  object and only then runs the work that needs an active GameObject: the collision-ignore pass
  (`Physics.IgnoreCollision` requires both colliders active), the looping trail VFX, and the spawn
  flash.

There is no callback or delegate in this API, so a spawn allocates nothing.

Fresh instances are created underneath a permanently deactivated `ProjectileInactiveRoot` child of
the pool. An object parented to an inactive transform is not active in the hierarchy, so Unity does
not run `Awake`/`OnEnable` on it. That is what makes the guarantee hold on the very first
`Instantiate` and not only on reuse. `Projectile` therefore caches its Rigidbody and Collider
through an idempotent path rather than relying on `Awake` having run.

**Spawn paths** — all three routes go through the pool:

- Normal fire: `WeaponProjectileSpawner.Spawn`
- Skill projectiles: `ProjectileSkillPayloadDef.ExecuteWithResult`
- Child/split projectiles: `Projectile.SpawnChild`

**State reset on reuse** — `BeginSpawn` restores `config`, the VFX prefabs and `vfxScale`,
`gunType`, `critRate`/`critMult`, the whole area-damage block, the despawn rules, and the skill
source from the prefab the instance came from, and `Init` clears the collision-ignore root. Without
this an instance that last flew as an area-damage skill shot would keep its AoE radius, crit
numbers, and presentation overrides when the pool handed it back out as a plain weapon bullet.

**Despawn** — `Projectile.Despawn` routes to `ProjectilePool.Return`, which reparents to the pool transform and calls `SetActive(false)`. If the projectile has no pool reference (spawned before pool existed), it falls back to `Destroy`.

**Cap**: 128 idle instances per prefab by default. Configured via the `ProjectilePool` component's `maxPerPool` serialized field. Instances above the cap are destroyed instead of pooled.

**Layer reset on reuse** — `PrepareForSpawn` calls `ProjectileLayerUtility.InheritLayer` to reset the hierarchy to the prefab's authored layer before the caller applies `ApplyForContext` or `ApplyForSkillUser`. This prevents stale layers when an instance is reused for a different bullet faction.

**Ball/trail VFX** — routed through `VfxSpawner.SpawnLoopingVfx` / `StopLoopingVfx`, sharing the existing `VfxPool`. VFX is detached from the projectile before it is returned to the pool, so trails do not teleport or linger on reused instances.

**Spawn flash VFX** — assign `spawnFlashPrefab` on `Projectile` to play a one-shot muzzle flash at the spawn position. `CompleteSpawn` plays it *after* initialization, covering all spawn paths (normal fire, skill, child/split). Leave the field null if the projectile has no flash effect.

**One movement/lifetime owner** — on a gameplay projectile prefab, `Projectile` is the only
component allowed to write the root Rigidbody, time a lifetime, toggle the root GameObject, or
return the instance to the pool. Vendor movers such as Hovl Studio's `HS_ProjectileMover` must not
sit on a gameplay projectile root: it writes `rb.linearVelocity` every `FixedUpdate`, clears the
`FreezeRotation` constraint in `OnEnable`, and runs its own five-second disable timer that bypasses
the pool entirely. Particle and light resetting belongs to `ProjectilePresentationResetter`, which
touches presentation only. See
[Prefabs And Authoring — Projectile Movement And Lifetime Ownership](../PREFABS_AND_AUTHORING.md#projectile-movement-and-lifetime-ownership).

**Debug VFX kill-switch** — untick `Spawn Vfx` on the `VfxSpawner` Inspector to suppress all VFX and damage numbers without affecting gameplay (projectiles, hitboxes, and damage calculations still run normally). Useful for isolating perf/pooling issues caused by VFX prefabs.

**Prewarm** — call `ProjectilePool.Instance.Prewarm(prefab, count)` to fill the pool before a scene starts. Not wired to any automatic trigger (phase 2).

### Split Depth And Generations

A split child tracks two separate counters, because they answer two different questions.

| Field | Meaning | Who reads it |
| --- | --- | --- |
| `ProjectileContext.depth` (`Projectile.ChainDepth`) | Position in the combat / passive event chain | `DamageContext`, passive event contexts, `UpgradeGatedStatusOnHitModule`'s "direct hits only" gate |
| `ProjectileContext.splitGeneration` (`Projectile.SplitGeneration`) | How many split hops from the shot that was fired | The split spawn budget, nothing else |
| `ProjectileContext.splitBudget` (`Projectile.SplitBudget`) | Effective generation budget inherited down the chain | `Projectile.CanSpawnSplitChild` |

`Projectile.SpawnChild` sets `child.depth = parent.depth + 1` and
`child.splitGeneration = parent.splitGeneration + 1`. Depth is **not** used as the spawn budget:
capping splits by depth would distort passive chains and event attribution.

**Budget** — `SplitOnHitModule.maxSplitGenerations` (default `1`) decides how many hops an
authored split chain may take. `1` means a shot splits once and its children never split again.
`SplitOnHitModule.childCount` is clamped to `1..32`.

**Budget inheritance** — the budget is carried in `ProjectileContext.splitBudget` and narrowed at
every hop by `min(inherited, authored)`. A module can only ever *tighten* the limit, never widen it,
so a permissive `childConfig` deeper in the chain cannot grant itself more generations than its
ancestor allowed:

```
parent config: maxSplitGenerations = 1   ->  children spawn, budget = 1
child config:  maxSplitGenerations = 8   ->  min(1, 8) = 1, generation 1 has spent it: no grandchildren
```

`0` means "never split" and is honoured literally; a budget of `0` in the context means "nothing
inherited yet", which is why `Projectile.SpawnChild` takes the authored budget explicitly. The
five-argument `SpawnChild` overload is the "caller has no budget of its own" path and passes the
inherited value through unchanged.

**Safety ceiling** — `Projectile.AbsoluteMaxSplitGeneration` (8) is enforced inside `SpawnChild`
regardless of authoring, so a `childConfig` graph that loops back on itself terminates instead of
spawning generations without end. `ProjectileSplitGraphAnalyzer` reports such loops as an authoring
issue; the ceiling is the net, not the design.

## Authored primary shot patterns and motion

Assign a Shot Pattern and optional Primary Projectile Config to the gun. Assign
Projectile Motion on that config; leaving the gun config slot empty uses the
WeaponSystem's ProjectileConfig. A primary trigger pull resolves one aim sample,
uses its aim direction and muzzle up to orient all pattern entries, and commits
one ammo/shot transaction. Each entry has its own muzzle-relative origin and direction.
Passive, affix and split emissions do not expand the primary gun pattern.
Unassigned patterns preserve single-shot weapon behaviour. A motion preset shares
its phase evaluator with the Designer; the projectile sweeps the individual travel
chords before advancing its Rigidbody. Use the projectile authoring report to
identify a competing planar/lob movement module before enabling authored motion.

## Projectile Barriers

A `BarrierRuntime` (see [Barrier Payload](SKILL_SYSTEM.md#barrier-payload)) can
swallow hostile projectiles before they reach whatever is behind it.

**Physics setup** — barriers live on the `Barrier` layer (index 20). The
collision matrix allows `Barrier` to collide **only** with `PlayerBullet` and
`EnemyBullet`. A barrier prefab that is not on this layer will never be hit; the
Barrier payload's designer descriptor reports this as an authoring error.

**Blocking rules** — `ProjectileBarrierGate` is the single decision point. All
three projectile paths call it, and it runs **before** wall handling, area
damage, damage application, and module callbacks:

- `Projectile` (modern pooled path)
- `Bullet` (legacy weapon path)
- `SkillProjectile` (legacy skill path)

A shot is blocked only when all of these hold:

1. The projectile implements `IBarrierBlockableProjectile`.
2. Its source actor is hostile to the barrier's owner. Friendly fire passes
   through; an unknown or unresolvable faction also passes through, with a
   development-build warning.
3. It is travelling **inward from outside**. A projectile whose spawn position
   was inside the barrier — including the protected turret's own fire — always
   leaves freely, as does anything already moving outward.

**Damage charged to the barrier** is the shot's damage after range falloff,
crit, and damage multipliers, but **before** the target's armor and hit-zone
scaling.

**A blocked shot is consumed silently.** It despawns without running `OnHit`,
status application, explosions, split/chain spawns, or gameplay hit VFX. The
shot that breaks a barrier is absorbed in full — there is no damage overflow
onto whatever was behind it.

**Fast projectiles** — `Projectile` sweeps for barriers *before* its wall sweep,
so a projectile fast enough to tunnel past the trigger in one physics step still
gets caught by the barrier rather than only by the geometry behind it.

Hitscan and beam weapons are out of scope; they do not currently consult the
gate.

## Upgrade-Gated Status On Hit

`UpgradeGatedStatusOnHitModule` is a `ProjectileModule` that applies a
`StatusApplicationSpec` on hit, but only when the **firing summon** carries a
given `requiredUpgradeId` (via `SummonedEntityRuntime.HasUpgrade`).

It is deliberately narrow:

- It runs on the direct-damage hook alone. Area bursts are excluded via
  `Projectile.AreaExploded`, chained/split descendants via `ctx.depth > 0`, and
  damage-over-time never reaches a projectile hook at all. The debuff therefore
  tracks aimed shots that landed, not blast radius.
- The status is credited to the summon's **owner**, not the summon, so
  attribution and owner-side scaling stay with the character who deployed it.
- A blank `requiredUpgradeId` applies unconditionally. A projectile with no
  `SummonedEntityRuntime` on its source actor never applies it.

`Feno_MinigunTerret_ArmorShred` (`Assets/Data/StatusEffects/`) is the Part B
status: Armor `-15%`, 3s, max 1 stack, `RefreshDuration`,
`separatePerSource = false`.

> The module is **not yet assigned to any projectile**. The Minigun Terret has no
> Behavior Tree or firing behavior in this milestone, so Part B ships as data and
> a runtime contract with no in-game shooting effect until the turret can fire.

## Shoot Flow

Player mouse input fires on left-click while holding right mouse (Aim) or sliding.
Outside Slide, left-click alone feeds the Light basic-melee combo; E remains Heavy melee.
Holding Aim and left mouse during melee starts aimed fire automatically when the
whole combo ends. Releasing left mouse before completion cancels that pending fire.
Un-aimed slide fire stops when Slide ends; holding Aim allows firing to continue.
Releasing Aim also clears held-fire intent, so a held left button cannot continue
hip firing after Aim ends. See [Melee Combo](MELEE_COMBO.md#player-controls).

`TryShoot()`:

1. refreshes derived stats if dirty
2. rejects when the actor cannot shoot, weapon is missing, reload is active, or
   the fire interval has not elapsed
3. handles empty magazine behavior and autoload reload
4. checks projectile prefab and fire point
5. sets next fire time
6. consumes ammo unless free ammo is active
7. syncs weapon instance state and ammo UI
8. creates weapon source id, attack id, and passive shot context
9. spawns the projectile
10. plays fire cue
11. reports shot state to `StateHub`
12. publishes `ShotFired` through `CombatEventBus`
13. notifies status effects and weapon runtime effect handlers
14. starts autoload reload when applicable

`CharacterAnimDriver` listens to `StateHub.ShotFired`, but forwards shot pulse
animation to `CharacterAnimBrain` only when `WeaponSystem.CurrentFiringMode` is
`Semi`. Auto and burst weapons should use held-fire animation behavior instead
of restarting `ShootPulse` every projectile.

## Reload Flow

`TryReload()`:

1. refreshes derived stats if dirty
2. rejects when actor state blocks reload
3. rejects when already reloading or magazine is full
4. plays empty cue and rejects when reserve ammo is unavailable; rejects unsupported reload modes
5. applies accepted policy cancellations, stopping firing while preserving held-fire intent
6. stops any previous reload routine
7. starts per-bullet or full-magazine reload based on weapon config
8. plays reload cue

`CancelReload()` is responsible for stopping the reload state, animation/audio
side effects, burst routine, and weapon instance sync.

Reload and Aim now obey shared life, menu/pause, stun and Shoot-lock admission,
including direct calls and auto-reload. Rejected reload does not stop firing or Sprint.
TryStartFiring checks cadence and projectile launch references before canceling reload.
Already accepted reload survives opening a menu, while stun cancels it. Closing the
menu does not resume fire or aim automatically. Control-token composition is unchanged.

A new `StateHub.RequestOnFire()` may cancel a reload when
`WeaponSystem.CanInterruptReloadWithFire` is true: the weapon allows
`shootInterruptsReload` and at least one round is loaded. All other shooting
restrictions still apply. StateHub synchronizes the weapon state immediately
after cancellation so a semi-auto shot can start on that same request.
Automatic held-fire resumption waits for the reload to finish; holding the
trigger through an autoload does not cancel it after the first inserted round.

Reload movement policy comes from the actor's `CharacterAnimProfileSO`.
`UpperBody` reload allows movement and remains active while Dash plays on the
locomotion layer. `FullBody` reload blocks normal movement; Dash is still
allowed, but `CancelReload()` runs only after the Dash attempt succeeds. Failed
Dash attempts leave the reload routine, animation, and Timeline VFX session
active.

## Ammo And Weapon Instances

`WeaponInstanceData` stores persistent weapon state:

- `instanceId`
- `baseWeaponId`
- rarity
- affixes
- shot counter
- current magazine and reserve ammo
- reserve ammo initialization state
- upgrade state and milestone ids

`WeaponSystem` mirrors runtime ammo into the active instance. If a system changes
weapon instance data externally, call `NotifyWeaponInstanceChanged()`.

## Runtime Effects

Runtime weapon effects should plug into the existing runtime effect handler flow
instead of bypassing `WeaponSystem`.

Existing runtime effect providers include:

- `WeaponAffixRuntimeController`
- `WeaponUpgradeRuntimeController`

They can contribute stat modifiers and react to equip/shot events.

## Extension Rules

- Keep new weapon behavior behind `WeaponSystem` or the existing weapon helper
  classes.
- Keep ammo state free of UI, audio, animation, and coroutine side effects.
- Keep UI, audio, animation, and coroutine behavior owned by `WeaponSystem`.
- Do not add new external reads or writes of `WeaponSystem` public mirror
  fields. Use facade properties such as `CurrentAmmo`, `IsMagazineEmpty`,
  `IsAiming`, `IsFiringActivity`, `Damage`, and `FirePoint`.
- Use `BindFirePoint` with a model-owned `WeaponMuzzleBinding`. The current muzzle is runtime-only; actor prefabs do not serialize a fire point.
- Preserve public mirror fields until prefab/inspector compatibility is
  intentionally retired.
- Raise `IStatModifierProvider.StatModifiersChanged` whenever a provider's stat
  output changes.
- Do not edit generated project files to make a new script compile.
# Affix runtime pipeline

Shots capture ammo-before/after, consumption, last-round state, weapon instance
and ordinary damage before spawn. WeaponAffixDefinition.passiveDefinition feeds
PassiveGrant into the shared PassiveController/PassiveRuntime engine. The legacy
WeaponAffixRuntimeController component remains an equipment/API adapter; it does
not subscribe to combat, tick, or construct behavior runtimes.

BeforeShot reserves charges and patches a mutable build. Successful primary spawn
commits those reservations and invokes ShotCommitted, where Echo/Breach progress
and extra projectiles run. Failed spawn refunds charges and Momentum and does not
increment progress. This intentionally fixes the old pre-spawn consumption;
the weapon's existing ammo/fire-cadence policy on a failed spawn is unchanged.

Transient reload buffs/stacks/marks/charges disappear with their grant. Only
declared persistent variables use versioned records on WeaponInstanceData keyed
by RolledAffixData.grantId. A flying shot retains prepared damage/impact payloads;
target-dependent BeforeDamage hooks require the same equipped weapon and actor
lifetime. Extra projectiles preserve provenance and use captured ordinary damage.

Roll ranges, tooltip metadata and minimum-magazine eligibility now live on the
definition. WeaponStatPreview projects unconditional stats from its composed
recipe using the same parameter expressions, without creating state or writing saves.
RestoreMagazineFromPassive returns the actual free restoration; the original
RestoreMagazineFromAffix bool API forwards to it. Passive area effects enumerate
CharacterContextRegistry and use ctx.HealthSystem/TargetIdentity, including nested
health modules; physics is not used solely to discover actors.

## Runtime state publication

RuntimeState is an immutable snapshot of the equipped weapon, reload, held fire,
firing activity, ammunition, reload-interrupt permission and firing mode.
RuntimeStateChanged is deduplicated and emitted after the outer command commits,
before it returns. Coroutine steps publish at yield/completion boundaries.
Nested commands coalesce their notifications; subscriber changes are published
after the current notification completes. This prevents a reload subscriber from
cancelling before its coroutine handle has been assigned.

Equip, fire, burst, reload start/completion/cancellation, ammo restoration and
disable publish through this boundary. StateHub admission reads WeaponSystem
properties directly; WeaponSM is a read-only presentation projection. Ammo and
reload mechanics remain owned by WeaponSystem. Held-fire resumption waits for
reload completion; only a fresh RequestOnFire can interrupt a configured reload.

## Passive next-attack snapshot

Normal TryShoot reserves installed next-attack passive variables after launch
validation, gives the reservation the shot's AttackId, then builds shot damage.
The captured multiplier applies after affix shot preparation and before projectile
critical/defense. WeaponProjectileSpawner.TrySpawn reports whether release occurred;
only successful release commits the reservation. An uncommitted reservation refunds
on disposal. The original void Spawn API remains a wrapper.

Prepared damage travels with the projectile and survives passive removal. Extra
affix shots use ordinary preparation without a passive reservation/multiplier.
RestoreMagazineActual returns the actual ammo restored before notifications;
RestoreMagazine retains its bool contract. See PASSIVES.md for composition.

## Shared weapon aim and model muzzles (2026-10-07)

Player, Ally, Enemy and Summon weapon shots use `CharacteContext.WeaponAim` and
`WeaponAimResolver`. `ThirdPersonAimController` supplies the camera hit/ray;
`AIAimTargetDriver` supplies the current override or live sensor aim point and
an actor-to-target reference direction. AI reads its target at shot time, without
waiting for LateUpdate. A missing target is not a forward-fire instruction.
AI range, facing and LOS admission still belongs to the existing behavior tasks.

All actors apply the same hip/aim spread, stability, bloom and recovery formula.
Player movement penalty uses input magnitude; AI uses planar agent velocity divided
by agent speed. Stationary actors have no movement penalty. Camera recoil remains
player feedback. The former FirePoint rotation sway and GunConfig sway settings are
removed. Passive shots that inherit a primary direction do not resample spread.

Put `WeaponMuzzleBinding` on the weapon model root and bind a child Transform at
the barrel tip (+Z outward). `CharacterVisualController` installs the right-hand
muzzle when using both hands, or the left muzzle for left-only characters.
An integrated model such as the turret has the same binding on its visual root.
Equip, unequip, model replacement and disable clear the current reference; model
binding and pool re-enable install the current muzzle. No actor-name search,
bone-name reparenting, actor-origin fallback or forward-direction fallback remains
in weapon firing. Invalid launch/aim input is rejected before ammo/cooldown/passive
reservation. `WeaponProjectileSpawner` requires an explicit nonzero finite direction.

The shared muzzle probe uses owner/team/hurtbox rules through TargetIdentity.
Cover is still handled by projectile physics; the probe does not cancel the shot
or prevent an animated muzzle from penetrating a wall.

`Tools > RB > Weapons > Validate Weapon Muzzles` reports missing models/bindings,
invalid context aim sources and obsolete actor anchors. Four incomplete GunConfig
assets remain intentionally unfilled: Mons_GR01_Weapone, Rifle_GR02, ShotGun_001,
and Weapone_N_GRS_01. Rifle_GR02 remains in its shop catalog. No replacement model
or combat stats were invented for these entries.
