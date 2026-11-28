using UnityEngine;

[DefaultExecutionOrder(10200)]
public class Billboard : MonoBehaviour
{
    float clearance;
    Vector3 localAnchor, originalScale;

    public void SetCameraClearance(float meters)
    {
        clearance = meters;
        localAnchor = transform.localPosition;
        originalScale = transform.localScale;
    }

    void LateUpdate()
    {
        var camera = GameplayCameraDirector.OutputCamera;
        if (!camera) return;
        transform.rotation = camera.transform.rotation;
        if (clearance <= 0f || !transform.parent) return;

        var anchor = transform.parent.TransformPoint(localAnchor);
        var screen = camera.WorldToViewportPoint(anchor);
        float minDepth = camera.nearClipPlane + .01f;
        if ((camera.cullingMask & (1 << gameObject.layer)) == 0 || screen.z <= minDepth)
        {
            transform.localPosition = localAnchor;
            transform.localScale = originalScale;
            return;
        }

        // Keep the anchor's screen position and apparent size as the bar clears the mesh.
        float depth = Mathf.Max(minDepth, screen.z - clearance);
        transform.localScale = camera.orthographic ? originalScale : originalScale * (depth / screen.z);
        screen.z = depth;
        transform.position = camera.ViewportToWorldPoint(screen);
    }
}
