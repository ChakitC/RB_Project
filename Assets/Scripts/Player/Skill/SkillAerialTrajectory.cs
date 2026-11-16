using UnityEngine;

/// <summary>Maps the authored strike to Impact, retaining the authored recoil after it.</summary>
public static class SkillAerialTrajectory
{
    public static Vector3 Map(Vector3 sample, Vector3 impact, Vector3 end, float time,
        float impactTime, Vector3 start, Vector3 targetRoot, float endRootY, Quaternion facing)
    {
        Vector3 authoredForward = Vector3.ProjectOnPlane(impact, Vector3.up);
        Vector3 destination = Vector3.ProjectOnPlane(targetRoot - start, Vector3.up);
        float scale = authoredForward.magnitude > .001f ? destination.magnitude / authoredForward.magnitude : 1f;
        Quaternion rotation = destination.sqrMagnitude > .000001f && authoredForward.sqrMagnitude > .000001f
            ? Quaternion.FromToRotation(authoredForward.normalized, destination.normalized) : facing;
        // Scale only the approach. Anchor subsequent authored motion at impact so
        // follow-through and recoil keep their original distances for every aim range.
        Vector3 result = time <= impactTime
            ? start + rotation * Vector3.ProjectOnPlane(sample, Vector3.up) * scale
            : targetRoot + rotation * Vector3.ProjectOnPlane(sample - impact, Vector3.up);
        float impactCorrection = targetRoot.y - start.y - impact.y;
        float correction;
        if (time <= impactTime)
        {
            float progress = authoredForward.sqrMagnitude > .000001f
                ? Mathf.Clamp01(Vector3.Dot(Vector3.ProjectOnPlane(sample, Vector3.up), authoredForward) / authoredForward.sqrMagnitude)
                : Mathf.Clamp01(time / impactTime);
            correction = impactCorrection * Mathf.SmoothStep(0f, 1f, progress);
        }
        else
        {
            float progress = Mathf.Clamp01((time - impactTime) / (1f - impactTime));
            correction = Mathf.Lerp(impactCorrection, endRootY - start.y - end.y, Mathf.SmoothStep(0f, 1f, progress));
        }
        result.y = start.y + sample.y + correction;
        return result;
    }
}
