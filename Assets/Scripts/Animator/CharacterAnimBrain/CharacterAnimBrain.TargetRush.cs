public sealed partial class CharacterAnimBrain
{
    internal event System.Action<int> TargetRushHitPreblendCancelled;
    void NotifyRushHitPreblendCancelled()
    {
        int id = _skillChannel.RequestId;
        signals.Enqueue(() => SafeAnimationEvents.Invoke(TargetRushHitPreblendCancelled, id));
    }
    public bool TryGetSkillAnimationPhase(int requestId, out SkillAnimationPhase phase, out float normalizedTime)
    {
        phase = SkillAnimationPhase.Hit;
        normalizedTime = 0f;
        if (requestId <= 0 || _skillChannel.RequestId != requestId || !_skillChannel.IsActive ||
            locomotionSM.CurrentState != skill) return false;
        return skill.TryGetPhase(out phase, out normalizedTime);
    }

    internal bool IsTargetRushStartReady(int requestId) => requestId > 0 &&
        _skillChannel.RequestId == requestId && _skillChannel.IsActive &&
        _skillChannel.Request.TargetRushPrepared && locomotionSM.CurrentState == skill && skill.RushStartReady;

    internal bool TryAdvanceTargetRush(int requestId, SkillAnimationPhase next)
    {
        using var commandScope = signals.Begin();
        if (requestId <= 0 || _skillChannel.RequestId != requestId || !_skillChannel.IsActive ||
            !_skillChannel.Request.TargetRushPrepared || locomotionSM.CurrentState != skill) return false;
        return skill.AdvanceRush(next);
    }

    internal bool TryUpdateTargetRushHitPreblend(int requestId, float progress)
    {
        if (!TryGetSkillAnimationPhase(requestId, out var phase, out _) || phase != SkillAnimationPhase.Loop ||
            !_skillChannel.Request.TargetRushPrepared) return false;
        return skill.UpdateRushHitPreblend(progress);
    }

    internal void CancelTargetRushHitPreblend(int requestId)
    {
        if (TryGetSkillAnimationPhase(requestId, out var phase, out _) && phase != SkillAnimationPhase.Hit)
            skill.CancelRushHitPreblend();
    }

    internal bool CanBeginTargetRushHitImpact(int requestId, float impact) =>
        TryGetSkillAnimationPhase(requestId, out var phase, out _) && phase == SkillAnimationPhase.Loop &&
        _skillChannel.Request.TargetRushPrepared && skill.CanBeginRushHitImpact(impact);

    internal bool TryBeginTargetRushHitImpact(int requestId, float impact)
    {
        if (!CanBeginTargetRushHitImpact(requestId, impact) || !skill.BeginRushHitImpact(impact)) return false;
        ApplyActiveSkillRootMotionPolicy(); SetRootMotionActive(true);
        skillApproachRootMotion = _rootMotion;
        ClearRootMotionPolicy();
        return true;
    }
}
