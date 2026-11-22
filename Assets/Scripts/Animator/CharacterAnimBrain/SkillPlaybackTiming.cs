using Animancer;
using UnityEngine;
using UnityEngine.Playables;

/// <summary>Clip timing for one skill request while a hold or a parry approach controls it.</summary>
internal sealed class SkillPlaybackTiming
{
    private static int nextHoldId = 1;
    private int holdId;
    private float holdCeiling;
    private float holdSpeedMultiplier;
    private float speedBeforeHold;
    private float speedBeforeApproach;
    private bool impactActive;
    private float impactStart;
    private float impactTarget;
    private float impactProgress;
    private int impactArrivalFrame;
    private float struggleElapsed;

    internal bool HoldActive { get; private set; }
    internal bool ApproachActive { get; private set; }
    internal AnimancerState StrugglePose { get; private set; }
    internal float StruggleAttackTime { get; private set; }

    internal SkillPreCastHoldHandle BeginHold(AnimancerState state, int requestId, float castPoint,
        float speedMultiplier, float safetyMargin)
    {
        // A new hold captures the speed at acquisition and supersedes the previous handle.
        HoldActive = true;
        holdId = nextHoldId++;
        holdCeiling = Mathf.Max(castPoint - Mathf.Max(.005f, safetyMargin), state.NormalizedTime);
        holdSpeedMultiplier = Mathf.Clamp01(speedMultiplier);
        speedBeforeHold = state.Speed;
        ApplyHold(state);
        return new SkillPreCastHoldHandle(requestId, holdId);
    }

    internal void ApplyHold(AnimancerState state)
    {
        if (!HoldActive || state == null) return;
        if (state.NormalizedTime >= holdCeiling)
        {
            state.NormalizedTime = holdCeiling;
            state.Speed = 0f;
        }
        else
        {
            state.Speed = speedBeforeHold * holdSpeedMultiplier;
        }
    }

    internal void ReleaseHold(AnimancerState state, SkillPreCastHoldHandle handle)
    {
        if (!HoldActive || handle.HoldId != holdId) return;
        if (state != null) state.Speed = speedBeforeHold;
        HoldActive = false;
        holdId = 0;
    }

    internal bool CanBeginApproach(AnimancerState state, float endNormalized)
    {
        if (HoldActive || ApproachActive || state == null || state.Length <= 0f ||
            endNormalized <= state.NormalizedTime + .01f)
            return false;
        return true;
    }

    internal void BeginApproach(AnimancerState state, float endNormalized, float duration)
    {
        speedBeforeApproach = state.Speed;
        float start = state.NormalizedTime;
        // Slow only when the clip would otherwise pass the end of the charge window.
        float end = Mathf.Min(endNormalized, start + duration * speedBeforeApproach / state.Length);
        state.Speed = (end - start) * state.Length / duration;
        ApproachActive = true;
    }

    internal bool CanBeginImpact(AnimancerState state, float impact, bool rushLoop)
    {
        if (ApproachActive || state == null || state.Length <= 0f || !float.IsFinite(impact))
            return false;
        float end = rushLoop ? Mathf.Floor(state.NormalizedTime) + 1f : state.NormalizedEndTime;
        return impact > state.NormalizedTime + .001f && impact < end;
    }

    internal void BeginImpact(AnimancerState state, float impact)
    {
        speedBeforeApproach = state.Speed;
        impactStart = state.NormalizedTime;
        impactTarget = impact;
        impactProgress = 0f;
        impactArrivalFrame = -1;
        ApproachActive = true;
        impactActive = true;
        state.Speed = 0f;
    }

    internal bool CanAdvanceImpact(AnimancerState state, float progress) =>
        impactActive && ApproachActive && state != null && float.IsFinite(progress);

    internal bool AdvanceImpact(AnimancerState state, float progress)
    {
        if (progress > impactProgress)
        {
            impactProgress = progress;
            // The motor supplies the clock. MoveTime lets the graph deliver crossed markers.
            state.MoveTime(Mathf.Lerp(impactStart, impactTarget, progress), true);
            if (progress >= 1f) impactArrivalFrame = Time.frameCount;
        }
        // Leave an evaluation frame after arrival, including for commands from LateUpdate.
        return impactArrivalFrame >= 0 && Time.frameCount > impactArrivalFrame + 1;
    }

    internal bool TryHoldApproach(AnimancerState state)
    {
        if (!ApproachActive || state == null) return false;
        state.Speed = 0f;
        return true;
    }

    internal bool TryEndApproach(AnimancerState state)
    {
        if (!ApproachActive || state == null || StrugglePose != null) return false;
        state.Speed = speedBeforeApproach;
        ApproachActive = false;
        impactActive = false;
        return true;
    }

    internal bool TryBeginStruggle(AnimancerState attack, AnimationClip clip, float fadeSeconds,
        CharacterAnimationPresentation presentation)
    {
        if (!ApproachActive || attack == null || attack.Speed != 0f) return false;
        if (StrugglePose != null) return StrugglePose.Clip == clip;
        if (clip == null) return true;
        if (clip.legacy || clip.length <= 0f || !float.IsFinite(fadeSeconds) || fadeSeconds < 0f) return false;

        // Freeze the attack's reported time while a separate event-free pose loops on the actor clock.
        StruggleAttackTime = attack.NormalizedTime;
        StrugglePose = presentation.PlayLocomotionTransition(new ClipState(clip), fadeSeconds);
        StrugglePose.SharedEvents = null;
        StrugglePose.Speed = 0f;
        StrugglePose.NormalizedTime = 0f;
        struggleElapsed = 0f;
        return true;
    }

    internal void AdvanceStruggle(float deltaTime)
    {
        struggleElapsed = Mathf.Repeat(struggleElapsed + deltaTime, StrugglePose.Length);
        StrugglePose.NormalizedTime = struggleElapsed / StrugglePose.Length;
    }

    internal void EndPlayback(AnimancerState state, CharacterAnimationPresentation presentation)
    {
        var pose = StrugglePose;
        StrugglePose = null;
        presentation.RetireTemporaryState(pose);
        HoldActive = false;
        holdId = 0;
        if (ApproachActive && state != null && state.Playable.IsValid())
            state.Speed = speedBeforeApproach;
        ApproachActive = false;
        impactActive = false;
    }
}
