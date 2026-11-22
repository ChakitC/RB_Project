using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    public bool IsAerialSkillActive => _initialized && locomotionSM.CurrentState == skill && skill.Aerial != null;
    public bool IsAerialSkillStart => IsAerialSkillActive && skill.Aerial.Phase == SkillAnimationPhase.Start;
    public bool IsAerialSkillLoop => IsAerialSkillActive && skill.Aerial.Phase == SkillAnimationPhase.Loop;
    public float AerialMovementMultiplier => IsAerialSkillLoop ? skill.Aerial.MovementMultiplier : 1f;

    internal bool TryRequestAerialCast(SkillDefinition definition)
    {
        if (!IsAerialSkillActive || _skillChannel.Request.Definition != definition ||
            skill.Aerial.Phase == SkillAnimationPhase.Hit || GlobalTimeScaleManager.IsCurrentlyPaused ||
            ctx == null || ctx.stateHub == null || ctx.stateHub.GetActionFacts().UI != UIStateId.Normal ||
            !ctx.stateHub.CanContinue(CharacterAction.Skill)) return false;
        skill.Aerial.QueueCast();
        return true;
    }

    internal Vector3 ConstrainAerialRootMotion(Vector3 delta)
    {
        if (!IsAerialSkillActive || !skill.TryGetPhase(out _, out float normalizedTime)) return delta;
        return skill.Aerial.ConstrainRootMotion(delta, normalizedTime);
    }

    internal void ReportAerialRootMotion(Vector3 requested, Vector3 actual)
    {
        if (IsAerialSkillActive) skill.Aerial.ReportMovement(requested, actual);
    }

    internal bool TryGetAerialFacing(out SkillFacingSnapshot snapshot)
    {
        snapshot = default;
        if (!IsAerialSkillActive || skill.Aerial.Phase != SkillAnimationPhase.Hit) return false;
        snapshot = SkillFacingSnapshot.ForDirection(skill.Aerial.CastForward);
        return true;
    }
}
