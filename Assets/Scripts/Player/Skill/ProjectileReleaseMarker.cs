using System;
using UnityEngine;

[Serializable]
public sealed class ProjectileReleaseMarker
{
    public enum Facing { SkillAim, CharacterForwardOnGround }
    public string id;
    [Range(0f, .999f)] public float normalizedTime;
    public bool overrideLaunchOffset;
    public Vector3 launchOffset;
    public ProjectileConfig projectileConfig;
    public ShotPattern shotPattern;
    public Facing launchFacing;
    public bool useSkillSpeed;

    internal float? SpeedOverride => projectileConfig != null && !useSkillSpeed ? projectileConfig.baseSpeed : (float?)null;
}
