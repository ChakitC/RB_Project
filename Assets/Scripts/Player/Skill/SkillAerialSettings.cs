using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;

[Serializable]
public sealed class SkillAerialSettings
{
    public bool enabled;
    public ClipTransition startClip;
    public ClipTransition loopClip;
    [Min(.1f)] public float loopDuration = 3f;
    [Min(0f)] public float movementMultiplier = 1f;
    [Min(.1f)] public float maxAimDistance = 12f;
    public LayerMask groundMask = 1;
    [Range(0f, 80f)] public float maxGroundSlope = 55f;
    [Min(.1f)] public float groundProbeHeight = 8f;
    [Range(.05f, .95f)] public float impactNormalized = .5f;
    [Tooltip("Root height above the aimed surface at Impact; tune against the actual weapon contact pose.")]
    [Min(0f)] public float impactRootHeight = .7f;
    public bool showAimMarker = true;
    [Min(.01f)] public float loopTurnSmoothTime = .16f;
    [Min(1f)] public float loopTurnMaxSpeed = 720f;
    [Tooltip("Finish the eased turn during the Cast preparation, before Impact. Uses the clip clock.")]
    [Range(.01f, .4f)] public float castTurnEndNormalized = .2f;

    public void CollectValidationIssues(SkillDefinition definition, List<string> issues)
    {
        if (!SkillTargetRushSettings.ValidClip(startClip) || !SkillTargetRushSettings.ValidClip(loopClip) ||
            !SkillTargetRushSettings.ValidClip(definition.skillClip))
            issues.Add("Aerial skill requires valid Start, Loop and Cast transitions.");
        else if (!loopClip.Clip.isLooping)
            issues.Add("Aerial Loop requires Loop Time in its animation import settings.");
        if (!Positive(loopTurnSmoothTime) || !Positive(loopTurnMaxSpeed) ||
            !Positive(castTurnEndNormalized) || castTurnEndNormalized >= impactNormalized)
            issues.Add("Aerial turn settings must be finite, positive, and finish before Impact.");
        if (!Positive(loopDuration) || !Positive(maxAimDistance) || !Positive(groundProbeHeight) ||
            !float.IsFinite(movementMultiplier) || movementMultiplier < 0f ||
            !float.IsFinite(impactRootHeight) || impactRootHeight < 0f ||
            !float.IsFinite(impactNormalized) || impactNormalized <= 0f || impactNormalized >= 1f ||
            !float.IsFinite(maxGroundSlope) || maxGroundSlope < 0f || maxGroundSlope > 80f || groundMask.value == 0)
            issues.Add("Aerial timing, movement, ground mask and impact settings must be finite and valid.");
        if (definition.UsesTargetRush || definition.IsCombo || definition.IsCutsceneSkill || definition.ParryablePreCast)
            issues.Add("Aerial skill is a single non-cutscene skill, separate from Target Rush and legacy pre-cast Parry.");
    }

    static bool Positive(float value) => float.IsFinite(value) && value > 0f;
}
