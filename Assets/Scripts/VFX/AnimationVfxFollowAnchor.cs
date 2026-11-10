using UnityEngine;

[DisallowMultipleComponent]
public sealed class AnimationVfxFollowAnchor : MonoBehaviour
{
    static readonly System.Collections.Generic.HashSet<AnimationVfxFollowAnchor> active = new();
    Transform anchor;
    Vector3 localPosition;
    Quaternion localRotation = Quaternion.identity;
    bool inheritScale;
    Vector3 anchorScale;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetActive() => active.Clear();

    void OnEnable() { if (anchor != null) active.Add(this); }
    void OnDisable() => active.Remove(this);

    // A cue can enable a pooled follower during LateUpdate, after its own update slot.
    // Refresh explicitly after late actor displacement so even that first frame is aligned.
    internal static void RefreshAfterActorMovement(Transform actorRoot)
    {
        if (actorRoot == null) return;
        foreach (var follower in active)
            if (follower != null && follower.anchor != null && follower.anchor.IsChildOf(actorRoot))
                follower.ApplyNow();
    }

    public void Configure(Transform target, Vector3 position, Quaternion rotation, bool followScale = false)
    {
        anchor = target;
        localPosition = position;
        localRotation = rotation;
        inheritScale = followScale;
        anchorScale = target != null ? target.lossyScale : Vector3.one;
        enabled = anchor != null;
        if (isActiveAndEnabled) active.Add(this);
        ApplyNow();
    }

    public void ClearAnchor()
    {
        active.Remove(this);
        anchor = null;
        localPosition = Vector3.zero;
        localRotation = Quaternion.identity;
        inheritScale = false;
        enabled = false;
    }

    public void ApplyNow()
    {
        if (anchor == null)
        {
            enabled = false;
            return;
        }

        transform.SetPositionAndRotation(
            inheritScale ? anchor.TransformPoint(localPosition) : anchor.position + anchor.rotation * localPosition,
            anchor.rotation * localRotation);
        if (inheritScale)
        {
            Vector3 current = anchor.lossyScale;
            transform.localScale = Vector3.Scale(transform.localScale, new Vector3(
                ScaleRatio(current.x, anchorScale.x), ScaleRatio(current.y, anchorScale.y),
                ScaleRatio(current.z, anchorScale.z)));
            anchorScale = current;
        }
    }

    static float ScaleRatio(float current, float initial) => Mathf.Abs(initial) > .00001f ? current / initial : 1f;

    void LateUpdate()
    {
        ApplyNow();
    }
}
