public sealed partial class CharacterAnimBrain
{
    private sealed class Locomotion_Chain : LocomotionState
    {
        readonly CharacterAnimBrain owner;
        readonly ChainPlayback playback;
        bool previousRootMotion;
        bool completedNormally;

        internal Locomotion_Chain(CharacterAnimBrain owner, ChainPlayback playback)
        {
            this.owner = owner;
            this.playback = playback;
        }

        public override bool CanEnterState => playback.Clip != null && playback.Clip.IsValid &&
            !owner.IsDowned && owner.locomotionSM.CurrentState != owner.deadState;
        public override bool CanExitState => playback.CanExit;

        public override void OnEnterState()
        {
            completedNormally = false;
            if (playback.Clip == null || !playback.Clip.IsValid)
            {
                playback.AllowExit();
                playback.Close(false);
                owner.TrySetLocomotionState(owner.locomotion);
                return;
            }

            owner.ApplyActiveChainRootMotionPolicy();
            previousRootMotion = owner.EnterExclusiveLocomotion(playback.UsesRootMotion, preserveFireHoldIntent: true);
            playback.Start(owner.ChainPlaybackWatchdogGraceSeconds, Complete, owner.RaiseChainSkillTimelineEvent,
                owner.RaiseChainVfxTimelineEvent);
        }

        public override void Update()
        {
            if (!playback.Tick(owner.AnimationDeltaTime, out bool complete)) return;
            if (complete) Complete();
            else owner.CancelChainPlaybackRequest(owner.ActiveChainRequestId);
        }

        void Complete()
        {
            if (owner.locomotionSM.CurrentState != this) return;
            completedNormally = true;
            playback.AllowExit();
            owner.TrySetLocomotionState(owner.IsDowned ? owner.crawlState : owner.locomotion);
        }

        public override void OnExitState()
        {
            playback.StopClip();
            owner.ExitExclusiveLocomotion(previousRootMotion);
            owner.ClearActiveRootMotionPolicy();
            playback.Close(completedNormally);
        }
    }
}
