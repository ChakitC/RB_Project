using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    Action_CommanParry commanParryState;

    public bool TryPlayCommanParry()
    {
        if (!TryInitialize() || !TryGetAnimProfile(out var profile) ||
            profile.commanParry == null || !profile.commanParry.IsValid ||
            !CharacterAnimationTransitionPolicy.AllowsAction(CurrentAnimationMode, PairOffsetUpperAction.None, true)) return false;

        commanParryState ??= new Action_CommanParry(this);
        return actionSM.TryResetState(commanParryState);
    }

    void StopCommanParry()
    {
        if (_initialized && animancer != null && animancer.Animator != null &&
            actionSM.CurrentState == commanParryState)
            actionSM.ForceSetState(empty);
        else
            commanParryState?.Dispose();
    }

    // The defender owns Parry gameplay; this state owns the Player's temporary control lock.
    private sealed class Action_CommanParry : SingleClipActionState
    {

        public Action_CommanParry(CharacterAnimBrain owner) : base(owner) { }

        protected override void EnterPlayback()
        {
            owner.sessions.AcquireCommandControl(owner.ctx != null ? owner.ctx.stateHub : null);
            playback.Play(new AnimationPlaybackOptions
            {
                Transition = owner.AnimProfile.commanParry,
                TargetLayer = AnimationPlaybackOptions.Layer.FullBodyAction,
                NormalizedStart = 0f,
            }, onEnd: endCallback);
            if (state == null) OnPlaybackEnd();
        }

        protected override void OnPlaybackEnd()
        {
            if (owner.actionSM.CurrentState != this) return;
            owner.actionSM.TrySetState(owner.empty);
            owner.TryResumeHoldAction();
        }

        protected override void ExitPlayback()
        {
            ReleaseControlLock();
            owner.presentation.FadeActionLayer(owner.fullBodyActionLayer);
        }

        public void ReleaseControlLock()
        {
            owner.sessions.ReleaseCommandControl();
        }

        public void Dispose()
        {
            playback.Stop();
            ReleaseControlLock();
        }
    }
}
