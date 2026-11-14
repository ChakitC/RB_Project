using Animancer;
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

    private sealed partial class Locomotion_Skill
    {
        internal SkillAerialRuntime Aerial { get; private set; }

        void BeginAerial(SkillDefinition definition)
        {
            Aerial = new SkillAerialRuntime(owner.ctx, definition, owner.animancer.Animator);
            _rushPhase = SkillAnimationPhase.Start;
            _state = playback.Play(new AnimationPlaybackOptions
            {
                Transition = definition.Aerial.startClip, NormalizedStart = 0f,
                Channel = owner._skillChannel, HoldLastFrame = true,
            }, null, BeginAerialLoop);
        }

        void BeginAerialLoop()
        {
            if (owner.locomotionSM.CurrentState != this || Aerial == null || Aerial.Phase != SkillAnimationPhase.Start) return;
            Aerial.BeginLoop();
            _rushPhase = SkillAnimationPhase.Loop;
            owner.SetRootMotionActive(false);
            _state = playback.Play(new AnimationPlaybackOptions
            {
                Transition = owner._skillChannel.Request.Definition.Aerial.loopClip,
                NormalizedStart = 0f, Channel = owner._skillChannel,
            });
            owner.ApplyFireHoldContext();
        }

        void UpdateAerial()
        {
            if (Aerial == null) return;
            if (owner.ctx == null || owner.ctx.stateHub == null || !owner.ctx.stateHub.CanContinue(CharacterAction.Skill) || Aerial.IsBlocked)
            {
                owner.TrySetLocomotionState(owner.IsDowned ? owner.crawlState : owner.locomotion);
                return;
            }
            if (owner.AnimationDeltaTime <= 0f || GlobalTimeScaleManager.IsCurrentlyPaused) return;
            Aerial.Tick(owner.AnimationDeltaTime);
            if (Aerial.Phase != SkillAnimationPhase.Loop || (!Aerial.CastQueued && !Aerial.Expired)) return;
            if (!Aerial.TryBeginCast())
            {
                if (Aerial.Expired) owner.TrySetLocomotionState(owner.locomotion);
                return;
            }
            owner.SuspendFireHoldIntent();
            owner.ClearActionLayerForExclusiveLocomotion();
            owner.ApplyActiveSkillRootMotionPolicy();
            owner.SetRootMotionActive(true);
            StartMainSkillPhase();
        }

        void EndAerial()
        {
            Aerial?.Dispose();
            Aerial = null;
        }
    }
}
