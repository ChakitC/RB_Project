using UnityEngine;

[DefaultExecutionOrder(10200)]
public class Billboard : MonoBehaviour
{
    private Transform mainCameraTransform;

    void Start()
    {
        ResolveMainCamera();
    }

    void LateUpdate()
    {
        ResolveMainCamera();
        if (mainCameraTransform == null) return;

        transform.rotation = mainCameraTransform.rotation;
    }

    void ResolveMainCamera()
    {
        Camera mainCamera = GameplayCameraDirector.OutputCamera;
        mainCameraTransform = mainCamera != null ? mainCamera.transform : null;
    }
}
