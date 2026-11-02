# Combat Event Bus

## Typed combat metadata

Weapon affixes now consume this bus through PassiveController's shared event
index, filtered by their frozen WeaponInstanceId and generated-affix provenance.
WeaponAffixRuntimeController has no separate combat subscription. BeforeShot,
ShotCommitted and BeforeDamage are recipe phases rather than new bus event enum
values. Inline phase execution defers child passive work until the current phase
finishes; other bus subscribers remain synchronous. Extra projectiles and area
damage publish actual Hit/Kill facts with Passive origin and WeaponAffix metadata.

`PassiveEventContext.Metadata` carries optional structured combat facts while
`Value` keeps its existing meaning. Weapon events can identify the weapon
instance and ammo transition; resolved Hit/Kill events can carry requested,
resolved, and applied damage, health, overkill, critical, hit-zone, stagger, and
ChainReady facts. Child contexts do not inherit metadata automatically. Affix
provenance lets runtime handlers reject recursive procs.

`CombatEventBus` is the local event bus used by combat and passive systems on a
character actor. It publishes `PassiveEventContext` values and lets
`PassiveController` evaluate triggered and custom passives without direct
coupling to weapon, projectile, melee, dash, or health systems.

## Main Types

- `CombatEventBus`: owns event publication for one character actor.
- `PassiveEventContext`: immutable event payload.
- `PassiveEventType`: event category such as `ShotFired`, `Hit`, `Kill`,
  `TakeDamage`, `Reload`, `DashStarted`, `DashEnded`, or
  `MovementDistanceReached`.
- `PassiveEventOrigin`: source origin such as `External`, `Passive`,
  `StatusEffect`, or `System`.
- `PassiveController`: subscribes to the bus and evaluates passive rules.

## Event Context Fields

`PassiveEventContext` carries:

- `Type`: event category.
- `Actor`: owning actor object.
- `Source`: object that produced the event.
- `Target`: optional target object.
- `EventSourceId`: stable event-route identifier used by passive rules and optional event
  sources.
- `AttackId`: id used to group one attack or shot.
- `Value`: event-specific numeric value.
- `Time`: event time.
- `ChainId`: id shared by related parent and child events.
- `Depth`: child-event depth guard.
- `Origin`: external, passive, status effect, or system.
- `OriginPassiveId` and `OriginRuleId`: passive provenance for child events.

## Core Event Flow

Core gameplay events should be published directly by the system that owns the
behavior:

- Weapon firing publishes `ShotFired`.
- Projectile, melee, and skill hit logic publish hit and kill events after
  damage is actually applied.
- Health and damage logic publish damage-related events.
- Reload logic publishes reload events.
- Dash logic publishes dash and perfect dodge events.

These events should not be routed through optional `PassiveEventSource`
components. Optional sources are only for monitoring or polling style events.

## Damage Application

Basic Melee uses `SkillHitboxSequenceRuntime` to publish applied Hit/Kill facts,
with `CombatSourceKind.Melee`, live character/weapon critical stats, and a fresh
attack/chain identity at each HitStart. `MeleeController` only sequences the
combo; it no longer applies damage or publishes duplicate hit facts. A regular
active skill with `SkillTag.Melee` still publishes `CombatSourceKind.Skill`.

`IDamageable.TakeDamage` returns a `DamageResult`. Hit publishers must use that
result instead of the precomputed final damage when deciding whether to show
damage numbers or publish `Hit` and `Kill`.

`Hit` means `DamageResult.AppliedDamage > 0`; collider contact alone is not a
combat hit. Invincible or otherwise prevented damage should publish
damage-prevented events from the health system, but should not trigger owner
`Hit` or `Kill` passives.

## Passive Flow

1. A gameplay system creates a context with `CombatEventBus.CreateExternalContext`.
2. The system calls `CombatEventBus.Publish`.
3. `PassiveController.HandlePassiveEvent` receives the event.
4. Triggered passive rules compare event type, origin filter, event source id, target
   requirement, attack id requirement, cooldown, counters, and chain execution.
5. Matching rules execute actions.
6. Actions may grant runtime modifiers, apply status effects, or emit child
   passive events.
7. Child events use `CreateChildContext` and increment `Depth`.

`PassiveController` has a depth limit to avoid recursive passive loops.

## Scoped Runtime Identities

The combat pipeline uses separate names for identities with different ownership:

- `PassiveEventContext.EventSourceId` routes and filters combat events.
- `DamageContext.DamageSourceId` identifies the weapon, skill, or effect that
  produced damage. Damage publishers map it to `EventSourceId` when creating
  `Hit`, `Kill`, `TakeDamage`, or `DamagePrevented` events.
- `RuntimeStatModifier.ModifierKey` groups modifier replace, refresh, and stack
  behavior and participates in the `StatsHub` cache signature.
- `StatusEffectInstance.AppliedById` records what applied the status effect.
  Status tick damage and status stat modifiers use the status definition's own
  `status:{effectId}` identity instead.

Use `EventSourceId` when a passive rule needs to distinguish event sources, such
as weapon events, optional event sources, or emitted passive events.

Use `AttackId` when multiple events belong to the same shot or attack and a rule
needs once-per-attack behavior.

Use only the scoped identity property that matches the owning system.

## Fact Identity And Party Follow-Up Provenance

Every new event created through `CombatEventBus` receives a nonzero `FactId`.
Child events receive a new fact identity while retaining their chain identity
and increasing `Depth`. `PartyCombatEventRouter` is the compatibility boundary
for older publishers: it assigns missing fact and root-chain IDs once before a
fact enters Party Follow-Up evaluation.

Party Follow-Up child facts additionally carry `FollowUpExecutionProvenance`:
`SessionId`, `FollowUpWindowId`, `ExecutionId`, `FollowUpSkillId`, and the finite chain
deadline. These values identify an accepted execution rather than merely a
source skill. The opportunity controller validates them before allowing a fact
to extend a combo window, which prevents stale-session, uncommitted, expired,
or overly deep chains from producing offers.

`StatusApplied`, `StatusStackChanged`, and `FollowUpSkillCommitted` are appended
`PassiveEventType` values. Existing enum numbers are explicit and stable for
serialized assets.

## Publishing Guidelines

When adding a new event publisher:

1. Resolve `CombatEventBus` through `ctx.CombatEventBus` when possible.
2. Create a `PassiveEventContext`.
3. Set a stable `EventSourceId` if rules must match the source.
4. Set `Target` when the event is target-specific.
5. Set `AttackId` for shot/attack chains.
6. Publish through `CombatEventBus.Publish`.
7. Do not call passive rule code directly from the publisher.

## Adding Event Types

When adding a new event:

1. Add a value to `PassiveEventType`.
2. Publish it from the system that owns the behavior.
3. Update passive authoring docs and any editor tooling that lists event types.
4. If the event requires monitoring/polling, add an optional event source instead
   of ticking every passive directly.

## Summon Attribution

`CombatAttributionSnapshot` separates the physical hit actor from the credited
actor, event bus, and status owner. Projectile, melee, hitbox, and status-tick
paths preserve the summon as the physical source while publishing credited
combat events through the caster's resolved bus. `CombatEventBus` supports an
optional credited actor when creating external or child contexts; existing
normal-actor call sites retain their current behavior. Weapon projectile
contexts carry the snapshot through child/split projectiles, and enemy kill
credit resolves as `CreditedActor ?? Attacker` so XP and Kill events remain
owned by the caster after the summon is destroyed.

## Composed passive consumers (2026-10-04)

PassiveController now feeds indexed recipe rules through PassiveDispatch. Only
passive work is queued FIFO; bus delivery to other subscribers remains synchronous.
Default recipe origin is External. Passive/StatusEffect input must be opted into.
The queue retains FactId, ChainId, provenance and metadata, bounds depth at 8 and
work at 1,024 steps, and rejects repeated facts/rule-target claims within a chain.

ResourceSpent, ResourceChanged and PassiveSignal are appended enum values.
Resource triggers are adapted directly from StaminaSystem only when an installed
recipe needs them. Resource effects inside a passive preserve their parent chain.
PassiveSignal is the only synthetic signal effect; it cannot masquerade as Hit,
Kill or StatusApplied.

PerfectDodge metadata includes DashExecutionId, shared across incoming threats
avoided during one Dash. Incoming AttackId still identifies the avoided attack.
The two identities must not be substituted for each other.

PerfectDodge eligibility follows the DashSystem-owned health invincibility token
for its entire lifetime, including any remaining i-frames after dash movement
finishes. There is no separate early-dodge timing window. Both DamagePrevented
hits and the existing threat scan use this eligibility; other invincibility
sources do not qualify after the dash token expires. Cancel/disable releases the
token immediately. Repeated AttackIds remain deduplicated for that dash, and
feedback/free-ammo rewards still trigger only once per dash.

StatusEffectController publishes successful StatusApplied facts regardless of
FollowUpFeatureGate. Follow-Up consumers check their own switch. Do not add a
second publisher for the same fact. Next-attack passive multipliers are captured
in normal weapon/melee preparation, not resolved by Hit listeners.
