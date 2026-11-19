using UnityEngine;

[System.Serializable]
public sealed class ParryPositionSettings
{
    public bool enabled;
    public Vector3 localPosition = new Vector3(0, 0, 2);
    public float localYaw = 180f;
    public float slideSeconds = .22f;
    public bool IsValid => !enabled || (float.IsFinite(localPosition.x) && float.IsFinite(localPosition.y) &&
        float.IsFinite(localPosition.z) && float.IsFinite(localYaw) && float.IsFinite(slideSeconds) && slideSeconds > 0f);
    public ParryPositionSettings Copy() => (ParryPositionSettings)MemberwiseClone();
    public void Resolve(Transform caster, out Vector3 center, out Quaternion facing)
    {
        var basis = Quaternion.Euler(0, caster.eulerAngles.y, 0);
        center = caster.position + basis * localPosition;
        facing = basis * Quaternion.Euler(0, localYaw, 0);
    }
}
