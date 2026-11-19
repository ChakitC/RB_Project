using UnityEngine;

[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class WorldUICameraSync : MonoBehaviour
{
    [SerializeField] private Camera sourceCamera;

    Camera worldUICamera;

    void Awake()
    {
        worldUICamera = GetComponent<Camera>();
        SyncCamera();
    }

    void LateUpdate()
    {
        SyncCamera();
    }

    void SyncCamera()
    {
        Camera source = GameplayCameraDirector.HasRig ? GameplayCameraDirector.OutputCamera : sourceCamera;
        source = source != null ? source : GameplayCameraDirector.OutputCamera;
        if (source == null || worldUICamera == null || source == worldUICamera)
            return;

        transform.SetPositionAndRotation(
            source.transform.position,
            source.transform.rotation);

        worldUICamera.nearClipPlane = source.nearClipPlane;
        worldUICamera.farClipPlane = source.farClipPlane;
        worldUICamera.orthographic = source.orthographic;
        worldUICamera.projectionMatrix = source.projectionMatrix;
    }
}
