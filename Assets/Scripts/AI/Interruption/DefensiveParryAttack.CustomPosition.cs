using UnityEngine;

public sealed partial class DefensiveParryAttack
{
    ParryPositionMovement customMovement;
    DefensiveParryController customPlayerGuard;
    internal ParryPositionSettings CustomPosition => profile != null && profile.HasMultipleWindowData && WindowIndex >= 0
        ? profile.windows[WindowIndex].customPosition : null;
    internal bool UsesCustomPosition => CustomPosition?.enabled == true;
    internal bool TryPlanCustomPosition(PlayerContext player, DefensiveParryController selected, out ParryPositionPlan plan) =>
        ParryPositionPlan.TryCreate(player, selected, this, CustomPosition, out plan);

    InterruptionCommandResult RequestCustomPosition(PlayerContext player, DefensiveParryController selected)
    {
        if (!CanPlanApproachPlayback() || !TryPlanCustomPosition(player, selected, out var plan))
            return Result(InterruptionCommandResult.TeleportFailed, "Custom Parry position or path unavailable");
        if (defender != null && defender.CanYieldRecoveryFor(player, this)) defender.Cancel();
        CancelCustomGuards();
        protectedPlayer = player; defender = selected; acceptedWindow = WindowIndex; acceptedWindowEnd = CurrentWindowEnd;
        ally = selected.ActorContext as AllyContext;
        customPlayerGuard = plan.PlayerGuard;
        bool began = (plan.PlayerGuard == null || plan.PlayerGuard.TryBeginCustomSlide(null, player, this, plan.PlayerRequest)) &&
            (plan.PartnerGuard == null || plan.PartnerGuard.TryBeginCustomSlide(null, player, this, plan.PartnerRequest));
        bool playback = false;
        if (began && DefersImpactToLoop(acceptedWindow))
        {
            deferredApproachDuration = plan.Seconds;
            awaitingRushLoop = ctx.SkillManager != null && ctx.SkillManager.TryAwaitTargetRushParryLoop(requestId, OnDeferredLoopReady);
            playback = awaitingRushLoop;
        }
        else if (began) playback = BeginApproachPlayback(plan.Seconds);
        if (!playback)
        {
            CancelCustomGuards(); selected.CancelFor(this, requestId);
            ally = null; defender = null; acceptedWindow = -1; protectedPlayer = null;
            return Result(InterruptionCommandResult.SkillRejected, "Custom Parry preparation failed");
        }
        if (ContinueAfterParry) SuppressAcceptedWindow();
        else { suppressExecution = true; execution?.StopExecution(requestId); execution = null; }
        approach = new DefensiveParryApproachMotor(ctx, plan.CasterFootprint, ctx.transform.position, plan.Seconds, worldLayers);
        customMovement = new ParryPositionMovement(plan);
        if (!customMovement.TryBegin())
        { AbortApproach("Protected Player position could not be reserved"); return Result(InterruptionCommandResult.TeleportFailed, "Protected Player position unavailable"); }
        approachStartFrame = Time.frameCount;
        ctx.AnimBrain.PlaybackEvent -= OnApproachPlayback; ctx.AnimBrain.PlaybackEvent += OnApproachPlayback;
        player.interruptionCommand?.AcceptParryCommand();
        if (!plan.WarpsSubstitute) selected.BeginCustomShot();
        return Result(InterruptionCommandResult.Success, plan.WarpsSubstitute
            ? "Custom Parry: Ally warping to guard position" : "Custom Parry: sliding to authored position");
    }

    void TickCustomPosition()
    {
        if (Time.frameCount == approachStartFrame || GlobalTimeScaleManager.IsCurrentlyPaused) return;
        if (customMovement.IsWaitingForWarp) return;
        if (awaitingRushLoop)
        {
            if (!ctx.AnimDriver.TryGetSkillAnimationPhase(requestId, out var phase, out _))
            { AbortApproach("Custom Parry playback ended before Loop"); return; }
            if (phase == SkillAnimationPhase.Start) return;
            if (phase != SkillAnimationPhase.Loop || !deferredPlaybackReady)
            { AbortApproach("Custom Parry Loop impact unavailable"); return; }
            awaitingRushLoop = false; deferredPlaybackReady = false;
        }
        float dt = ctx.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
        if (!customMovement.Advance(dt))
        { AbortApproach("Custom Parry: " + customMovement.FailureReason); return; }
        if (!approach.Advance(dt))
        { AbortApproach("Custom Parry attacker: " + approach.FailureReason); return; }
        if (!AdvanceApproachPlayback(customMovement.Progress, out bool ready))
        { AbortApproach("Custom Parry impact playback interrupted"); return; }
        if (customMovement.Progress < 1f || !ready) return;
        if (!defender.IsReadyFor(this, requestId) || (customPlayerGuard != null && !customPlayerGuard.IsReadyFor(this, requestId)))
        { AbortApproach("Custom Parry guard unavailable at impact"); return; }
        var primary = defender;
        var secondary = customPlayerGuard != defender ? customPlayerGuard : null;
        ReleaseApproach();
        // Both guards own normal recovery after arrival, including their protection tokens.
        secondary?.ConfirmImpact(this, requestId, false);
        CompleteParry(primary);
    }

    void CancelCustomGuards()
    {
        var guard = customPlayerGuard; customPlayerGuard = null;
        guard?.CancelFor(this, requestId);
    }
}
