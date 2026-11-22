using System;
using UnityEngine;

/// <summary>Fixed pre-cast box. Distances are world metres, relative to the caster's body.</summary>
[Serializable]
public struct SkillActivationZone
{
    public bool enabled;
    public float direction;
    [Tooltip("Signed distance from the body edge along Direction. Use 180 degrees to measure from the rear edge.")]
    public float gap;
    public float sideOffset;
    [Min(0.01f)] public float width;
    [Min(0.01f)] public float depth;
    public float minHeight;
    public float maxHeight;

    public static SkillActivationZone Default => new SkillActivationZone
    {
        width = 2f, depth = 2f, minHeight = -0.25f, maxHeight = 2f
    };

    public bool IsValid => width > 0f && depth > 0f && maxHeight > minHeight &&
        float.IsFinite(gap) && float.IsFinite(width) && float.IsFinite(depth) &&
        float.IsFinite(direction) && float.IsFinite(sideOffset) &&
        float.IsFinite(minHeight) && float.IsFinite(maxHeight);

    public Vector3 Size => new Vector3(width, maxHeight - minHeight, depth);

    // A footprint's center offset is root-local. Its dimensions already include world scale.
    public bool TryGetBox(Transform root, Collider body, Pose rootPose, out Pose box, out Vector3 edge)
    {
        box = default;
        edge = default;
        if (!enabled || !IsValid || root == null || body == null ||
            !CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, root, out var footprint, out _))
            return false;

        Vector3 bodyCenter = rootPose.position + rootPose.rotation *
            (Quaternion.Inverse(root.rotation) * root.TransformVector(footprint.CenterOffset));
        Quaternion bodyRotation = rootPose.rotation * footprint.Rotation;
        Quaternion facing = Quaternion.Euler(0f, rootPose.rotation.eulerAngles.y + direction, 0f);
        Vector3 forward = facing * Vector3.forward;
        float radius = Extent(footprint, Quaternion.Inverse(bodyRotation) * forward);
        float belowCenter = Extent(footprint, Quaternion.Inverse(bodyRotation) * Vector3.up);
        edge = bodyCenter + forward * radius - Vector3.up * belowCenter;
        box = new Pose(edge + facing * new Vector3(sideOffset, (minHeight + maxHeight) * 0.5f,
            gap + depth * 0.5f), facing);
        return true;
    }

    static float Extent(CharacterPlacementFootprint body, Vector3 axis)
    {
        if (body.Shape == CharacterPlacementShape.Box)
            return Vector3.Dot(body.HalfExtents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
        float segment = Mathf.Max(0f, body.Height * 0.5f - body.Radius);
        return body.Radius + segment * Mathf.Abs(Vector3.Dot(body.Axis, axis));
    }

    public bool Contains(Transform root, Collider body, Vector3 targetPosition)
    {
        if (root == null || !TryGetBox(root, body, new Pose(root.position, root.rotation), out var box, out _))
            return false;
        Vector3 p = Quaternion.Inverse(box.rotation) * (targetPosition - box.position);
        Vector3 half = Size * 0.5f;
        // Include the faces after quaternion/world-space round trips.
        const float epsilon = 0.00001f;
        return Mathf.Abs(p.x) <= half.x + epsilon && Mathf.Abs(p.y) <= half.y + epsilon &&
            Mathf.Abs(p.z) <= half.z + epsilon;
    }
}
