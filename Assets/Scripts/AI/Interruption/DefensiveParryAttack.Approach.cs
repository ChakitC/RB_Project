using UnityEngine;

public sealed partial class DefensiveParryAttack
{
    DefensiveParryApproachMotor approach;
    Vector3 approachGuardPosition;
    Quaternion approachGuardRotation;
    bool suppressExecution;
    int approachStartFrame;
    bool approachUsesImpact;
    bool awaitingRushLoop;
    float deferredApproachDuration;
    bool deferredPlaybackReady;
    public bool IsTimedApproach => approach != null || awaitingRushLoop;
    public float ApproachProgress => approach != null ? approach.Progress : 0f;
    public Vector3 ApproachDestination => approach != null ? approach.Destination : transform.position;

    public bool CanApproachGuard(PlayerContext issuer, DefensiveParryController guard)
    {
        if (guard == null || guard.Settings == null) return false;
        if (profile == null || !profile.IsConfigured) return false;
        if (UsesCustomPosition) return CanPlanApproachPlayback() && TryPlanCustomPosition(issuer, guard, out _);
        if (profile.mode == DefensiveParryMode.Contact || projectileVolleys != null) return true;
        return TryPlanApproach(issuer, guard, out _, out _, out _, out _);
    }

    bool TryPlanApproach(PlayerContext issuer, DefensiveParryController guard, out Vector3 guardPosition,
        out Quaternion guardRotation, out Vector3 destination, out CharacterPlacementFootprint footprint)
    {
        guardPosition = destination = default; guardRotation = Quaternion.identity; footprint = default;
        return profile != null && ctx != null && ctx.AnimBrain != null &&
            WindowOpen && CanPlanApproachPlayback() &&
            guard.TryPreviewGuardPose(issuer, this, out guardPosition, out guardRotation) &&
            DefensiveParryApproachMotor.TryPlan(ctx, guardPosition, guardRotation, profile.approachStandOff,
                worldLayers, out destination, out footprint);
    }

    bool CanPlanApproachPlayback()
    {
        if (!TryGetParryTime(out _, out float time) || !TryGetApproachDuration(out _)) return false;
        if (DefersImpactToHit(WindowIndex))
            return ctx.SkillManager != null && ctx.AnimDriver != null &&
                ctx.AnimDriver.CanBeginTargetRushHitImpact(requestId, profile.windows[WindowIndex].impactNormalized);
        if (DefersImpactToLoop(WindowIndex))
            return ctx.SkillManager != null && ctx.AnimDriver != null &&
                ctx.AnimDriver.TryGetSkillAnimationPhase(requestId, out var phase, out _) && phase == SkillAnimationPhase.Start;
        if (!profile.TryGetImpact(WindowIndex, out float impact)) return time + .02f < CurrentWindowEnd;
        // Windup is released immediately before playback takes ownership.
        return time + .001f < impact && ctx.AnimDriver != null &&
            ctx.AnimDriver.CanBeginSkillImpactApproach(requestId, ApproachTimelineTime(impact));
    }

    bool DefersImpactToLoop(int window) => skill != null && skill.UsesTargetRush &&
        profile.mode == DefensiveParryMode.TimedApproach && profile.HasMultipleWindowData &&
        window >= 0 && window < profile.windows.Length && profile.windows[window].DefersImpactToLoop;

    bool DefersImpactToHit(int window) => skill != null && skill.UsesTargetRush &&
        profile.mode == DefensiveParryMode.TimedApproach && profile.HasMultipleWindowData &&
        window >= 0 && window < profile.windows.Length && profile.windows[window].DefersImpactToHit;

    bool BeginApproachPlayback(float duration)
    {
        ReleaseWindup();
        if (ctx.AnimDriver == null) return false;
        approachUsesImpact = profile.TryGetImpact(acceptedWindow, out float impact);
        if (DefersImpactToHit(acceptedWindow))
            return ctx.SkillManager != null && ctx.SkillManager.TryBeginTargetRushParryHit(requestId, impact);
        bool started = approachUsesImpact ? ctx.AnimDriver.TryBeginSkillImpactApproach(requestId, ApproachTimelineTime(impact)) :
            ctx.AnimDriver.TryBeginSkillApproach(requestId, ApproachTimelineTime(acceptedWindowEnd - .005f), duration);
        if (started && skill != null && skill.UsesTargetRush)
            ctx.SkillManager?.SetTargetRushParrySuspended(requestId, true);
        return started;
    }

    internal bool AdvanceApproachPlayback(float progress, out bool ready)
    {
        ready = true;
        return !approachUsesImpact || ctx.AnimDriver.TryAdvanceSkillImpactApproach(requestId, progress, out ready);
    }

    bool StartApproach(float duration, Vector3 guardPosition, Quaternion guardRotation,
        Vector3 destination, CharacterPlacementFootprint footprint)
    {
        if (DefersImpactToLoop(acceptedWindow))
        {
            if (ctx.SkillManager == null || !ctx.SkillManager.TryAwaitTargetRushParryLoop(requestId, OnDeferredLoopReady)) return false;
            awaitingRushLoop = true;
            deferredApproachDuration = duration;
            approachGuardPosition = guardPosition; approachGuardRotation = guardRotation;
            ctx.AnimBrain.PlaybackEvent += OnApproachPlayback;
            LastResult = "Parry accepted: waiting for Loop impact";
            return true;
        }
        return StartApproachMotor(duration, guardPosition, guardRotation, destination, footprint);
    }

    void OnDeferredLoopReady()
    {
        if (!awaitingRushLoop) return;
        deferredPlaybackReady = BeginApproachPlayback(deferredApproachDuration);
        if (!deferredPlaybackReady) AbortApproach("Loop impact playback unavailable");
    }

    bool StartApproachMotor(float duration, Vector3 guardPosition, Quaternion guardRotation,
        Vector3 destination, CharacterPlacementFootprint footprint)
    {
        if (!deferredPlaybackReady && !BeginApproachPlayback(duration)) return false;
        deferredPlaybackReady = false;
        if (ContinueAfterParry) SuppressAcceptedWindow();
        else
        {
            suppressExecution = true;
            execution?.StopExecution(requestId);
            execution = null;
        }
        // Root motion has relinquished the agent before this scope captures its original state.
        approach = new DefensiveParryApproachMotor(ctx, footprint, destination, duration, worldLayers);
        approachGuardPosition = guardPosition; approachGuardRotation = guardRotation;
        approachStartFrame = Time.frameCount;
        ctx.AnimBrain.PlaybackEvent -= OnApproachPlayback;
        ctx.AnimBrain.PlaybackEvent += OnApproachPlayback;
        LastResult = "Timed approach: moving to guard";
        TraceParry($"Timed approach started: destination={destination} duration={duration:F3}");
        return true;
    }

    void TickApproach()
    {
        if (ctx == null || !ctx.isActiveAndEnabled || ctx.LifeGeneration != life || !OwnsCurrentSkill ||
            ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive ||
            (ctx.stateHub != null && ctx.stateHub.LifeSM.CurrentId != LifeStateId.Alive) ||
            (ctx.KnockbackMotor != null && ctx.KnockbackMotor.IsActive) ||
            GameplayCameraDirector.PresentationActive ||
            defender == null || !defender.IsExecuting)
        { AbortApproach("Timed approach interrupted"); return; }
        if (customMovement != null) { TickCustomPosition(); return; }
        if (defender.HasArrived && (Vector3.Distance(defender.ActorContext.transform.position, approachGuardPosition) > .15f ||
            Quaternion.Angle(defender.ActorContext.transform.rotation, approachGuardRotation) > 10f))
        { AbortApproach("Guard moved away from the reserved impact point"); return; }
        if (GlobalTimeScaleManager.IsCurrentlyPaused) return;
        if (awaitingRushLoop)
        {
            if (!ctx.AnimDriver.TryGetSkillAnimationPhase(requestId, out var phase, out _))
            { AbortApproach("Rush playback ended before Loop impact"); return; }
            if (phase == SkillAnimationPhase.Start) return;
            if (phase != SkillAnimationPhase.Loop ||
                !DefensiveParryApproachMotor.TryPlan(ctx, approachGuardPosition, approachGuardRotation,
                    profile.approachStandOff, worldLayers, out var destination, out var footprint) ||
                !StartApproachMotor(deferredApproachDuration, approachGuardPosition, approachGuardRotation, destination, footprint))
            { AbortApproach("No safe Loop impact approach"); return; }
            awaitingRushLoop = false;
            return;
        }
        if (Time.frameCount == approachStartFrame) return;
        float dt = ctx.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
        if (approachUsesImpact && dt <= 0f) return;
        if (!approach.Advance(dt)) { AbortApproach("Timed approach path became obstructed"); return; }
        if (!AdvanceApproachPlayback(approach.Progress, out bool impactReady))
        { AbortApproach("Impact playback interrupted"); return; }
        if (!impactReady) return;
        if (approach.Progress < 1f) return;
        if (!defender.IsReadyFor(this, requestId)) { AbortApproach("Guard was not ready at timed impact"); return; }
        var guard = defender;
        ReleaseApproach();
        CompleteParry(guard);
    }

    void OnApproachPlayback(CharacterAnimBrain.PlaybackSignal signal)
    {
        if (IsTimedApproach && (signal.Kind == CharacterAnimBrain.PlaybackKind.Skill || signal.Kind == CharacterAnimBrain.PlaybackKind.Melee) && signal.RequestId == requestId &&
            (signal.Phase == CharacterAnimBrain.PlaybackPhase.Interrupted || signal.Phase == CharacterAnimBrain.PlaybackPhase.Completed))
            AbortApproach("Skill playback interrupted during approach");
    }

    void ReleaseApproach()
    {
        if (ctx != null && ctx.AnimBrain != null) ctx.AnimBrain.PlaybackEvent -= OnApproachPlayback;
        var motor = approach; approach = null;
        awaitingRushLoop = false;
        deferredApproachDuration = 0f;
        deferredPlaybackReady = false;
        motor?.Release();
        customMovement?.Dispose(); customMovement = null;
    }

    void StopOwnedSkill()
    {
        if (ctx == null || ctx.LifeGeneration != life) return;
        // Before release, settle only this pending request through its existing cost policy.
        if (ctx.SkillManager != null && ctx.SkillManager.TryGetActiveCast(out var cast) && cast.RequestId == requestId)
            ctx.SkillManager.TryCancelActiveCast(SkillCastCancelReason.Parried);
        ctx.AnimDriver?.CancelSkillCastRequest(requestId);
    }

    void AbortApproach(string reason)
    {
        TraceParry("Cancelled: " + reason);
        CancelApproachPlayback();
        defender?.CancelFor(this, requestId);
        LastResult = reason;
    }

    void CancelApproachPlayback()
    {
        ReleaseApproach();
        CancelCustomGuards();
        if (ContinueAfterParry) { ctx.AnimDriver?.TryEndSkillApproach(requestId); ResumeRushAfterParry(); }
        else { StopOwnedSkill(); resolved = true; }
    }
}
