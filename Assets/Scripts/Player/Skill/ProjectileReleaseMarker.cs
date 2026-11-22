using System;
using UnityEngine;

[Serializable]
public sealed class ProjectileReleaseMarker
{
    public string id;
    [Range(0f, .999f)] public float normalizedTime;
    public bool overrideLaunchOffset;
    public Vector3 launchOffset;
    public ProjectileConfig projectileConfig;

    internal float? SpeedOverride => projectileConfig != null ? projectileConfig.baseSpeed : (float?)null;
}
