using System.Collections.Generic;
using UnityEngine;

public sealed class WeaponProjectileSpawner
{
    readonly Dictionary<GameObject, Projectile> projectilePrefabCache = new();

    public void Spawn(WeaponProjectileSpawnContext context) => TrySpawn(context);

    public bool TrySpawn(WeaponProjectileSpawnContext context) => TrySpawn(context, null, default);

    public bool TrySpawn(WeaponProjectileSpawnContext context, ShotPattern pattern, ProjectileFlightTarget target)
    {
        if (!TryResolveProjectilePrefab(context.ProjectilePrefab, out var prefabComp))
            return false;

        if (!context.FirePoint)
            return false;

        var pool = ProjectilePool.Instance;
        if (pool == null) return false;
        if (!WeaponAimResolver.IsFinite(context.Direction) || context.Direction.sqrMagnitude <= 0.0001f)
        {
            Debug.LogWarning("WeaponProjectileSpawner: shot rejected; explicit direction is missing.");
            return false;
        }
        Vector3 direction = context.Direction.normalized;
        Quaternion rotation = Quaternion.LookRotation(direction, context.FirePoint.up);
        var muzzle = new Pose(context.FirePoint.position, rotation);
        bool any = false;
        for (int i = 0; i < (pattern ? pattern.shots.Count : 1); i++)
            any |= SpawnOne(context, prefabComp, pool, pattern ? pattern.Resolve(i, muzzle) : muzzle, target);
        return any;
    }

    static bool SpawnOne(WeaponProjectileSpawnContext context, Projectile prefabComp, ProjectilePool pool,
        Pose pose, ProjectileFlightTarget target)
    {
        // Atomic spawn: the instance stays inactive until every runtime field below is written.
        var projectile = pool.AcquireInactive(prefabComp, pose.position, pose.rotation);
        if (projectile == null) return false;
        ProjectileLayerUtility.ApplyForContext(projectile.gameObject, context.OwnerContext);

        projectile.gunType = context.GunType;
        projectile.critRate = context.CritRate;
        projectile.critMult = context.CritMultiplier;

        CombatAttributionSnapshot attribution = CombatAttributionSnapshot.FromPhysicalActor(
            context.SourceActor != null ? context.SourceActor.gameObject : null);
        Transform sourceActor = context.SourceActor;
        CombatEventBus combatEventBus = context.CombatEventBus;
        StatusEffectController statusEffectController = context.StatusEffectController;
        if (attribution.HasCredit)
        {
            if (attribution.PhysicalActor != null)
                sourceActor = attribution.PhysicalActor.transform;
            combatEventBus = attribution.CreditedEventBus ?? combatEventBus;
            statusEffectController = attribution.CreditedStatusOwner ?? statusEffectController;
        }

        projectile.Init(context.Config, new ProjectileContext
        {
            sourceActor = sourceActor,
            collisionIgnoreRoot = context.CollisionIgnoreRoot,
            combatEventBus = combatEventBus,
            statusEffectController = statusEffectController,
            dir = pose.forward,
            flightTarget = target,
            stats = new ProjectileStats
            {
                damage = context.Damage,
                speed = context.Speed,
                staggerPower = context.StaggerPower
            },
            hitCue = context.HitCue,
            damageSourceId = context.DamageSourceId,
            attackId = context.AttackId,
            chainId = context.PassiveContext.ChainId,
            depth = context.PassiveContext.Depth,
            origin = context.CombatEventBus != null ? context.PassiveContext.Origin : PassiveEventOrigin.External,
            originPassiveId = context.PassiveContext.OriginPassiveId,
            originRuleId = context.PassiveContext.OriginRuleId,
            projectilePrefab = prefabComp,
            useHitZones = true,
            combatMetadata = context.CombatMetadata,
            attribution = attribution,
            preDamageRuntime = context.PreDamageRuntime,
            affixImpactPayload = context.ImpactPayload
        });

        pool.ActivateForSpawn(projectile);
        return true;
    }

    public bool TryResolveProjectilePrefab(GameObject prefab, out Projectile projectileComponent)
    {
        projectileComponent = null;

        if (!prefab)
            return false;

        if (projectilePrefabCache.TryGetValue(prefab, out projectileComponent))
            return projectileComponent != null;

        projectileComponent = prefab.GetComponent<Projectile>();
        projectilePrefabCache[prefab] = projectileComponent;

        if (projectileComponent == null)
            Debug.LogWarning("Projectile prefab is missing Projectile component.", prefab);

        return projectileComponent != null;
    }
}
