using UnityEngine;

public readonly struct WeaponAimSample
{
    public readonly Vector3 Point;
    public readonly Vector3 ReferenceDirection;
    public readonly Transform Target;

    public WeaponAimSample(Vector3 point, Vector3 referenceDirection, Transform target = null)
    {
        Point = point;
        Target = target;
        ReferenceDirection = referenceDirection.normalized;
    }

    public bool IsValid => WeaponAimResolver.IsFinite(Point) &&
                           WeaponAimResolver.IsFinite(ReferenceDirection) &&
                           ReferenceDirection.sqrMagnitude > 0.0001f;
}
