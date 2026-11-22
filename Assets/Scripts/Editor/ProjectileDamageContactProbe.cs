using UnityEngine;

/// <summary>Records the collider from the projectile's actual damage callback in Play Mode checks.</summary>
public sealed class ProjectileDamageContactProbe : ProjectileModule
{
    public Collider HitCollider { get; private set; }
    public Vector3 HitPoint { get; private set; }

    public override void OnDamageApplied(Projectile projectile, ProjectileContext context,
        IProjectileModuleState state, in ProjectileHitInfo hit, IDamageable target)
    {
        HitCollider = hit.collider;
        HitPoint = hit.point;
    }
}
