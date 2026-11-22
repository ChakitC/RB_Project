using UnityEngine;

public sealed partial class DefensiveParryAttack
{
    SkillTargetHandle parryTarget = SkillTargetHandle.None;
    InterruptionCommandController offerReceiver;
    CharacterAnimBrain offerBrain;
    System.Action<CharacterAnimBrain.PlaybackSignal> offerPlaybackHandler;
    bool offerEnded;

    internal bool HasParryOfferFor(PlayerContext player, int id, int generation) =>
        !offerEnded && !resolved && OwnsCurrentSkill && id == requestId && generation == life &&
        ctx.TargetIdentity == AITargetIdentity.Enemy && ctx.HealthSystem != null && ctx.HealthSystem.IsAlive &&
        (ctx.stateHub == null || ctx.stateHub.LifeSM.CurrentId == LifeStateId.Alive) &&
        player != null && player.isActiveAndEnabled && player.HealthSystem != null && player.HealthSystem.IsAlive &&
        (player.stateHub == null || player.stateHub.LifeSM.CurrentId == LifeStateId.Alive) && parryTarget != null &&
        parryTarget.TryResolveLiveContext(out var target) && target == player;

    void RefreshParryOffer()
    {
        PlayerContext player = null;
        if (parryTarget != null && parryTarget.TryResolveLiveContext(out var target) &&
            target.TargetIdentity == AITargetIdentity.Player) player = target as PlayerContext;
        var next = HasParryOfferFor(player, requestId, life) ? player.interruptionCommand : null;
        if (next != null && !next.isActiveAndEnabled) next = null;
        if (offerReceiver != next)
        {
            WithdrawParryOffer();
            offerReceiver = next;
        }
        // Idempotent, including after the receiver was disabled and cleared its inbox.
        if (offerReceiver != null) offerReceiver.RegisterParryOffer(this, requestId, life);
    }

    void WithdrawParryOffer()
    {
        var receiver = offerReceiver;
        offerReceiver = null;
        if (receiver != null) receiver.UnregisterParryOffer(this, requestId, life);
    }

    void EndParryOffer()
    {
        if (projectileVolleys != null)
            foreach (var volley in projectileVolleys) volley?.EndCasting();
        offerEnded = true;
        WithdrawParryOffer();
    }

    void OnOfferCastCancelled(ActiveSkillCastInfo cast, SkillCastCancelReason reason)
    {
        if (cast.RequestId == requestId && ReferenceEquals(cast.PrimaryTarget, parryTarget)) EndParryOffer();
    }

    void OnOfferPlayback(CharacterAnimBrain.PlaybackSignal signal, int id, int generation, SkillTargetHandle target)
    {
        if (id == requestId && generation == life && ReferenceEquals(target, parryTarget) &&
            signal.RequestId == id && ctx != null && ctx.LifeGeneration == generation &&
            (signal.Kind == CharacterAnimBrain.PlaybackKind.Skill || signal.Kind == CharacterAnimBrain.PlaybackKind.Melee) &&
            (signal.Phase == CharacterAnimBrain.PlaybackPhase.Completed || signal.Phase == CharacterAnimBrain.PlaybackPhase.Interrupted))
            EndParryOffer();
    }

    internal InterruptionCommandResult EvaluateParryReadiness(PlayerContext player,
        out DefensiveParryController guard, out int window, out float impactSeconds, out string reason)
    {
        guard = null;
        window = WindowIndex;
        impactSeconds = float.PositiveInfinity;
        var result = EvaluateParryCommand(player, out reason);
        if (result != InterruptionCommandResult.Success) return result;
        if (!player.interruptionCommand.TrySelectDefensiveParryDefender(this, out guard))
        {
            reason = "No available defender or safe approach";
            return InterruptionCommandResult.NoAvailableAlly;
        }
        if (ProjectileVolley != null)
            impactSeconds = ProjectileVolley.EstimateArrivalSeconds(player.transform.position);
        else if (profile.mode == DefensiveParryMode.Contact && !UsesCustomPosition)
            TryPredictContactThreat(player, out impactSeconds);
        else
        {
            float scale = ctx.UsesWorldSlow ? TimeSlowManager.Instance.WorldTimeScale : 1f;
            if (!TryGetApproachDuration(out float duration))
            {
                reason = "Rush travel time is no longer available";
                return InterruptionCommandResult.SkillRejected;
            }
            impactSeconds = scale > 0f ? duration / scale : float.PositiveInfinity;
        }
        reason = "Ready";
        return InterruptionCommandResult.Success;
    }
}
