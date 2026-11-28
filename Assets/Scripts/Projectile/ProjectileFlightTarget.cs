using UnityEngine;

// A point-only aim stays fixed. A released actor handle never acquires a replacement.
public readonly struct ProjectileFlightTarget
{
    public readonly Vector3 point;
    public readonly bool supplied;
    readonly SkillTargetHandle actor;
    readonly Transform anchor;
    readonly bool followsAnchor;
    readonly Vector3 localPoint;

    public ProjectileFlightTarget(Vector3 point, SkillTargetHandle actor = null, Transform anchor = null)
    {
        this.point = point;
        supplied = true;
        this.actor = actor;
        this.anchor = anchor;
        followsAnchor = anchor != null;
        if (SkillTargetHandle.IsAssigned(actor) && actor.TryResolveLiveTarget(out var target, out _))
            localPoint = target.InverseTransformPoint(point);
        else localPoint = anchor ? anchor.InverseTransformPoint(point) : Vector3.zero;
    }

    public Vector3? LivePoint()
    {
        if (SkillTargetHandle.IsAssigned(actor))
            return actor.TryResolveAliveTarget(out var target, out _) ? target.TransformPoint(localPoint) : (Vector3?)null;
        if (followsAnchor) return anchor && anchor.gameObject.activeInHierarchy ? anchor.TransformPoint(localPoint) : (Vector3?)null;
        return point;
    }
}
