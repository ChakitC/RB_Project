using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;

[Serializable]
public sealed class SkillTargetRushSettings
{
    public const string StartEntry = "rush.start";
    public const string LoopEntry = "rush.loop";
    public bool enabled;
    public SkillTargetRushMode mode;
    public ClipTransition startClip;
    public ClipTransition loopClip;
    // Retained for serialized assets and existing callers; travelDuration now controls movement.
    [HideInInspector] public float speed = 12f;
    [Tooltip("Seconds from entering Loop to reaching the Hit stopping distance. Excludes Start/Hit and pauses with the actor's travel clock. Follow Target adjusts speed to the remaining time.")]
    [Min(.01f)] public float travelDuration = 1f;
    [Tooltip("Root-to-root planar distance at the start of Hit; body clearance can increase it.")]
    [Min(.01f)] public float stoppingDistance = 1.5f;
    [Min(.01f)] public float maxDistance = 15f;
    [Tooltip("Maximum travel time, excluding Start and Hit, using the actor's animation clock.")]
    [Min(.01f)] public float maxDuration = 2f;
    [Tooltip("Blend into Hit near the end of travel. Play Hit runs authored gameplay markers during the blend; Hit root motion starts after arrival.")]
    public bool hitPreBlend;
    [Tooltip("Actor-clock seconds before arrival to blend into Hit. Clamped to Travel Duration; no additional Hit fade on arrival.")]
    [Min(.001f)] public float hitBlendLeadTime = .1f;
    [Tooltip("Hold First Pose keeps Hit at time zero. Play Hit advances its pose and media during travel, then continues from that time on arrival.")]
    public SkillHitPreblendMode hitPreblendMode;
    [Min(0f)] public float maxHeightDifference = .75f;
    [HideInInspector] public AnimationVfxTrack startVfx = new();
    [HideInInspector] public AnimationVfxTrack loopVfx = new();
    [HideInInspector] public AnimationAudioTrack startAudio = new();
    [HideInInspector] public AnimationAudioTrack loopAudio = new();

    public void CollectValidationIssues(List<string> issues)
    {
        if (!ValidClip(startClip) || !ValidClip(loopClip))
            issues.Add("Target Rush needs non-legacy Start/Loop clips with positive length, speed and valid transition timing.");
        else if (!loopClip.Clip.isLooping)
            issues.Add("Target Rush Loop clip must have Loop Time enabled.");
        if (!Enum.IsDefined(typeof(SkillTargetRushMode), mode) || !Positive(travelDuration) || !Positive(stoppingDistance) ||
            !Positive(maxDistance) || !Positive(maxDuration) || !float.IsFinite(maxHeightDifference) || maxHeightDifference < 0f)
            issues.Add("Target Rush needs a valid mode and finite positive travel duration, stopping distance, distance and time limits; height tolerance cannot be negative.");
        if (travelDuration > maxDuration)
            issues.Add("Target Rush Travel Duration must not exceed Max Duration.");
        if (hitPreBlend && !Positive(hitBlendLeadTime))
            issues.Add("Target Rush Hit Blend Lead Time must be finite and greater than zero when Hit Pre Blend is enabled.");
        if (hitPreBlend && !Enum.IsDefined(typeof(SkillHitPreblendMode), hitPreblendMode))
            issues.Add("Target Rush needs a valid Hit Preblend Mode.");
        ValidatePhase(startClip, startVfx, startAudio, issues);
        ValidatePhase(loopClip, loopVfx, loopAudio, issues);
    }

    public void CollectHitPreblendIssues(SkillDefinition skill, List<string> issues)
    {
        if (!hitPreBlend || hitPreblendMode != SkillHitPreblendMode.PlayHit ||
            !Positive(hitBlendLeadTime) || !Positive(travelDuration) || !ValidClip(skill.skillClip)) return;
        float arrival = Mathf.Min(hitBlendLeadTime, travelDuration) * skill.skillClip.Speed / skill.skillClip.Clip.length;
        float end = skill.skillClip.Events.NormalizedEndTime;
        if (!float.IsFinite(end)) end = 1f;
        if (arrival >= Mathf.Min(1f, end)) issues.Add("Play Hit pre-blend must leave part of the Hit clip after arrival. Reduce Hit Blend Lead Time or Hit speed.");
    }

    public void CollectHitboxTimingIssues(SkillDefinition skill, List<string> issues)
    {
        if (skill == null || !ValidClip(skill.skillClip)) return;
        var starts = new HashSet<StringReference>();
        var visited = new HashSet<SkillPayloadDef>();
        void Visit(SkillPayloadDef payload)
        {
            if (payload == null || !visited.Add(payload)) return;
            if (payload is PrefabHitboxSkillPayloadDef hitbox)
                starts.Add(CombatTimelineEventNames.ToStringReference(hitbox.HitboxStartEventName));
            if (payload is CompositeSkillPayloadDef composite)
                foreach (var step in composite.Steps) if (step is PayloadStep child) Visit(child.Payload);
        }
        Visit(skill.payload);
        var events = skill.skillClip.Events;
        float point = skill.GetCastPointNormalized(), seconds = skill.skillClip.Clip.length;
        for (int i = 0; i < events.Count; i++)
            if (starts.Contains(events.GetName(i)) && events[i].normalizedTime < point)
                issues.Add($"HitStart at {events[i].normalizedTime * seconds:0.###}s must be at or after Cast Point ({point * seconds:0.###}s). Move HitStart later or Cast Point earlier so the hitbox is armed in time.");
    }

    static void ValidatePhase(ClipTransition clip, AnimationVfxTrack vfx, AnimationAudioTrack audio, List<string> issues)
    {
        var events = clip?.Events;
        if (events != null)
            for (int i = 0; i < events.Count; i++)
            {
                if (events.GetName(i) != CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx))
                    issues.Add("Target Rush Start/Loop accept Vfx markers and Audio tracks only; gameplay markers belong to Hit.");
                if (!float.IsFinite(events[i].normalizedTime) || events[i].normalizedTime < 0f || events[i].normalizedTime >= 1f)
                    issues.Add("Target Rush Start/Loop markers must be within the first normalized cycle [0, 1).");
            }
        AnimationVfxValidation.CollectIssues(vfx, events?.Count ?? 0, "Rush phase", issues);
        audio?.CollectValidationIssues(issues);
    }

    public static bool ValidClip(ClipTransition clip) => clip != null && clip.IsValid && clip.Clip != null &&
        !clip.Clip.legacy && Positive(clip.Clip.length) && Positive(clip.Speed) &&
        float.IsFinite(clip.FadeDuration) && clip.FadeDuration >= 0f &&
        (float.IsNaN(clip.Events.NormalizedEndTime) || Positive(clip.Events.NormalizedEndTime));
    static bool Positive(float value) => float.IsFinite(value) && value > 0f;
}
