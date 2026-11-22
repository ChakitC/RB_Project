using System;
using UnityEngine;

[Serializable]
public sealed class DefensiveParryWindow
{
    [Tooltip("Target Rush phase. Existing skills and windows use Hit.")]
    public SkillAnimationPhase phase = SkillAnimationPhase.Hit;
    [HideInInspector] public string projectileReleaseId;
    public int PhaseOrder => phase == SkillAnimationPhase.Start ? 0 : phase == SkillAnimationPhase.Loop ? 1 : 2;
    [Range(0f, 1f)] public float startNormalized;
    [Range(0f, 1f)] public float endNormalized = 0.62f;
    [Tooltip("Optional animation impact frame for Timed Approach / Cooperative. Off preserves the original approach playback.")]
    public bool useImpactMarker;
    [Sirenix.OdinInspector.ShowIf(nameof(useImpactMarker))]
    [Tooltip("Rush Timed Approach supports Start to Loop and Loop to Hit. Same Phase preserves existing timing.")]
    public DefensiveParryImpactPhase impactPhase;
    public SkillAnimationPhase ImpactPhase => impactPhase == DefensiveParryImpactPhase.SamePhase ? phase :
        impactPhase == DefensiveParryImpactPhase.Start ? SkillAnimationPhase.Start :
        impactPhase == DefensiveParryImpactPhase.Loop ? SkillAnimationPhase.Loop : SkillAnimationPhase.Hit;
    public bool DefersImpactToLoop => useImpactMarker && phase == SkillAnimationPhase.Start && ImpactPhase == SkillAnimationPhase.Loop;
    public bool DefersImpactToHit => useImpactMarker && phase == SkillAnimationPhase.Loop && ImpactPhase == SkillAnimationPhase.Hit;
    public bool HasCrossPhaseImpact => DefersImpactToLoop || DefersImpactToHit;
    [Sirenix.OdinInspector.ShowIf(nameof(useImpactMarker))]
    [Tooltip("Impact Phase's clip time. Same-phase Impact must follow Close. Start-to-Loop uses the first Loop cycle.")]
    [Range(0f, 1f)] public float impactNormalized = 0.7f;
    public int[] hitboxSteps = { 0 };
    [Tooltip("Continue cancels only this window's hitboxes; enemy playback continues without knockback. Interrupt ends the skill and knocks the enemy back.")]
    public DefensiveParryOutcome onSuccess;
    [Tooltip("Timed Approach only. Inherit uses the Skill timing; Custom uses this window's full approach duration.")]
    public DefensiveParryTimingMode timingMode;
    [Sirenix.OdinInspector.ShowIf(nameof(UsesCustomTiming))]
    [Tooltip("Actor-clock seconds once the approach starts. Start-to-Loop waits for Start to finish first. Prior Rush travel is not subtracted.")]
    [Min(.01f)] public float approachDuration = .25f;
    [Tooltip("Maximum planar distance between caster and targeted Player roots when accepting Parry. Zero means unlimited.")]
    [Min(0f)] public float maxCommandDistance;
    public ParryPositionSettings customPosition = new ParryPositionSettings();
    public bool CommandDistanceIsValid => float.IsFinite(maxCommandDistance) && maxCommandDistance >= 0f;
    public bool UsesCustomTiming => timingMode == DefensiveParryTimingMode.Custom;
    public bool TimingIsValid => Enum.IsDefined(typeof(DefensiveParryTimingMode), timingMode) &&
        (!UsesCustomTiming || (float.IsFinite(approachDuration) && approachDuration > 0f));

    public bool Contains(float time) => time >= startNormalized && time <= endNormalized;
    public bool AllowsStep(int step) => step >= 0 && hitboxSteps != null && Array.IndexOf(hitboxSteps, step) >= 0;
    public bool IsValid => IsValidForHitbox(true);
    public bool IsValidForHitbox(bool requireHitbox) => !float.IsNaN(startNormalized) && !float.IsNaN(endNormalized) &&
        startNormalized >= 0f && endNormalized <= 1f && startNormalized <= endNormalized &&
        Enum.IsDefined(typeof(DefensiveParryImpactPhase), impactPhase) &&
        (!useImpactMarker || ((ImpactPhase == phase || HasCrossPhaseImpact) &&
            impactNormalized >= 0f && impactNormalized < 1f && (HasCrossPhaseImpact ? impactNormalized > .001f : impactNormalized >= endNormalized))) &&
        Enum.IsDefined(typeof(SkillAnimationPhase), phase) &&
        hitboxSteps != null && (!requireHitbox || phase != SkillAnimationPhase.Hit || hitboxSteps.Length > 0) && Array.TrueForAll(hitboxSteps, step => step >= 0) &&
        Enum.IsDefined(typeof(DefensiveParryOutcome), onSuccess) && TimingIsValid && CommandDistanceIsValid &&
        (customPosition == null || customPosition.IsValid);
    public DefensiveParryWindow Copy() => new DefensiveParryWindow
    {
        projectileReleaseId = projectileReleaseId, phase = phase, startNormalized = startNormalized, endNormalized = endNormalized,
        useImpactMarker = useImpactMarker, impactPhase = impactPhase, impactNormalized = impactNormalized,
        hitboxSteps = hitboxSteps != null ? (int[])hitboxSteps.Clone() : null, onSuccess = onSuccess,
        timingMode = timingMode, approachDuration = approachDuration, maxCommandDistance = maxCommandDistance,
        customPosition = customPosition?.Copy() ?? new ParryPositionSettings()
    };
}
