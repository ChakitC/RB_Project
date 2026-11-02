#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

// Rush always uses StandardSkill execution. Melee arms its payload at zero,
// so do not infer a Cast Point restriction for non-Rush/shared melee assets.
public readonly struct SkillHitboxTimingGuide
{
    public readonly float ClipSeconds, CastPoint, Arrival;
    public readonly bool HasArrival;
    public float MinimumStart => CastPoint;
    public bool AllowsStart(float time) => float.IsFinite(time) && time >= MinimumStart;

    SkillHitboxTimingGuide(SkillDefinition skill)
    {
        ClipSeconds = skill.skillClip.Clip.length;
        CastPoint = skill.GetCastPointNormalized();
        var rush = skill.TargetRush;
        HasArrival = rush.hitPreBlend && rush.hitPreblendMode == SkillHitPreblendMode.PlayHit &&
            float.IsFinite(rush.hitBlendLeadTime) && rush.hitBlendLeadTime > 0f &&
            float.IsFinite(rush.travelDuration) && rush.travelDuration > 0f;
        Arrival = HasArrival ? Mathf.Min(rush.hitBlendLeadTime, rush.travelDuration) * skill.skillClip.Speed / ClipSeconds : 0f;
    }

    public static bool TryCreate(SkillDefinition skill, out SkillHitboxTimingGuide guide)
    {
        guide = default;
        if (skill == null || !skill.UsesTargetRush || !SkillTargetRushSettings.ValidClip(skill.skillClip)) return false;
        guide = new SkillHitboxTimingGuide(skill); return true;
    }

    public static void CollectIssues(SkillDefinition skill, List<string> issues)
    {
        if (skill == null || !skill.UsesTargetRush) return;
        skill.TargetRush.CollectHitPreblendIssues(skill, issues);
        skill.TargetRush.CollectHitboxTimingIssues(skill, issues);
    }
}
#endif
