using UnityEngine;

public enum ImpactReactionKind
{
    None = 0,
    Root = 1,
    MiniStun = 2,
    Stun = 3,
}

public readonly struct KnockbackData
{
    public KnockbackData(
        Vector3 direction,
        float distance,
        float duration,
        Vector3 hitPoint,
        ImpactReactionKind reaction = ImpactReactionKind.None,
        bool interruptActions = true,
        AnimationCurve progressCurve = null,
        bool flattenToGround = true,
        float verticalImpulse = 0f,
        Vector3? attackOrigin = null)
    {
        if (flattenToGround)
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);

        Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
        Distance = Mathf.Max(0f, distance);
        Duration = Mathf.Max(0f, duration);
        HitPoint = hitPoint;
        AttackOrigin = attackOrigin.HasValue &&
            !float.IsNaN(attackOrigin.Value.sqrMagnitude) && !float.IsInfinity(attackOrigin.Value.sqrMagnitude)
            ? attackOrigin : null;
        Reaction = reaction;
        InterruptActions = interruptActions;
        ProgressCurve = progressCurve;
        FlattenToGround = flattenToGround;
        VerticalImpulse = Mathf.Max(0f, verticalImpulse);
    }

    public Vector3 Direction { get; }
    public float Distance { get; }
    public float Duration { get; }
    public Vector3 HitPoint { get; }
    /// <summary>Attack source position at impact, independent of the contact point and push direction.</summary>
    public Vector3? AttackOrigin { get; }
    public ImpactReactionKind Reaction { get; }
    public bool InterruptActions { get; }
    public AnimationCurve ProgressCurve { get; }
    public bool FlattenToGround { get; }

    /// <summary>
    /// Upward launch speed in m/s handed to CharacterVerticalMotor when the knockback starts.
    /// Zero (the default) leaves the knockback purely planar, exactly as before.
    /// </summary>
    public float VerticalImpulse { get; }

    public bool IsValid =>
        Direction.sqrMagnitude > 0.0001f &&
        Distance > 0.001f &&
        Duration > 0.001f;

    public float EvaluateProgress(float normalizedTime)
    {
        normalizedTime = Mathf.Clamp01(normalizedTime);

        if (ProgressCurve == null || ProgressCurve.length == 0)
            return normalizedTime;

        float startValue = ProgressCurve.Evaluate(0f);
        float endValue = ProgressCurve.Evaluate(1f);
        float range = endValue - startValue;
        if (Mathf.Abs(range) <= 0.0001f)
            return normalizedTime;

        float curveValue = ProgressCurve.Evaluate(normalizedTime);
        return Mathf.Clamp01((curveValue - startValue) / range);
    }

    public static KnockbackData FromOrigin(
        Vector3 origin,
        Vector3 targetPoint,
        float distance,
        float duration,
        ImpactReactionKind reaction = ImpactReactionKind.None,
        bool interruptActions = true,
        AnimationCurve progressCurve = null,
        bool flattenToGround = true,
        float verticalImpulse = 0f)
    {
        return new KnockbackData(
            targetPoint - origin,
            distance,
            duration,
            targetPoint,
            reaction,
            interruptActions,
            progressCurve,
            flattenToGround,
            verticalImpulse,
            attackOrigin: origin);
    }
}
