using UnityEngine;

/// <summary>Shared facing step for AI tasks and controlled skill trials.</summary>
public static class AITargetFacing
{
    public static bool CanRotate(CharacteContext context) => context != null &&
        context.isActiveAndEnabled && context.stateHub != null && context.stateHub.CanRotate();

    public static bool TryRotate(CharacteContext context, Transform root, Vector3 targetPosition,
        float degreesPerSecond, bool ignoreYAxis, out float remainingAngle, float tolerance = 0f)
    {
        remainingAngle = 0f;
        if (!CanRotate(context) || root == null || !float.IsFinite(degreesPerSecond) ||
            degreesPerSecond < 0f) return false;
        Vector3 direction = targetPosition - root.position;
        if (ignoreYAxis) direction.y = 0f;
        if (!float.IsFinite(direction.x) || !float.IsFinite(direction.y) || !float.IsFinite(direction.z)) return false;
        if (direction.sqrMagnitude <= .0001f) return true;
        Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
        remainingAngle = Quaternion.Angle(root.rotation, desired);
        if (remainingAngle <= Mathf.Clamp(tolerance, 0f, 180f)) return true;
        float delta = context.UsesWorldSlow && TimeSlowManager.Instance != null
            ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
        if (delta > 0f)
            root.rotation = Quaternion.RotateTowards(root.rotation, desired, degreesPerSecond * delta);
        remainingAngle = Quaternion.Angle(root.rotation, desired);
        return true;
    }
}
