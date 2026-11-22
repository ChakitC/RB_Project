using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    Locomotion_Parry parryState;
    public ParryAnimationSettings ParryAnimation => TryGetAnimProfile(out var profile) ? profile.parry : null;
    public ParryAnimationPhase ParryPhase => IsParryPlaybackActive ? parryState.Phase : ParryAnimationPhase.None;
    public bool IsParryPlaybackActive => parryState?.RequestId > 0;
    public float ParryImpactProgress => ParryPhase == ParryAnimationPhase.Impact ? parryState.ImpactProgress : 0f;
    // Duration of the accepted playback, including the recoil motor's minimum Impact time.
    internal float ParryRecoveryDuration => IsParryPlaybackActive
        ? parryState.RecoveryDuration : 0f;

    internal bool TryBeginParry(int requestId) => TryBeginParryPlayback(requestId, ParryAnimation);
    internal bool CanPrepareMeleeParry => IsMeleePlaybackActive && !IsDowned && ParryAnimation != null &&
        ParryAnimation.IsConfigured && TryInitialize();

    bool TryBeginParryPlayback(int requestId, ParryAnimationSettings profile)
    {
        if (requestId <= 0 || profile == null || profile.beginClip == null || profile.impactClip == null ||
            !TryInitialize() || !CanStartAnimation(CharacterAnimationMode.Parry, CharacterAnimationTransitionReason.NormalCommand))
            return false;
        parryState ??= new Locomotion_Parry(this);
        parryState.Prepare(requestId, profile);
        StopReloadAction();
        if (TrySetLocomotionState(parryState)) return true;
        parryState.ClearRequest();
        return false;
    }

    internal bool TryParryImpact(int requestId, float minimumDuration)
    {
        if (requestId != parryState?.RequestId ||
            (ParryPhase != ParryAnimationPhase.Begin && ParryPhase != ParryAnimationPhase.Loop)) return false;
        parryState.Impact(minimumDuration);
        return true;
    }

    internal void EndParry(int requestId, bool immediate)
    {
        if (requestId <= 0 || requestId != parryState?.RequestId) return;
        if (immediate) TrySetLocomotionState(IsDowned ? crawlState : locomotion);
        else parryState.Exit();
    }

    internal void BeginCooperativeStruggle(int requestId)
    {
        if (requestId == parryState?.RequestId && (ParryPhase == ParryAnimationPhase.Begin || ParryPhase == ParryAnimationPhase.Loop))
            parryState.Struggle();
    }

    private sealed class Locomotion_Parry : LocomotionState
    {
        readonly CharacterAnimBrain owner;
        ParryAnimationSettings profile;
        internal int RequestId { get; private set; }
        AnimancerState clip;
        float elapsed;
        float impactDuration;
        bool previousRootMotion;
        bool completed;
        bool struggling;
        public ParryAnimationPhase Phase { get; private set; }
        public float ImpactProgress => Mathf.Clamp01(elapsed / Mathf.Max(.01f, impactDuration));
        public float RecoveryDuration => impactDuration + Mathf.Max(0f, profile.exitSeconds);
        public Locomotion_Parry(CharacterAnimBrain owner) { this.owner = owner; }
        internal void Prepare(int requestId, ParryAnimationSettings settings)
        {
            profile = settings.Copy();
            RequestId = requestId;
        }

        internal void ClearRequest()
        {
            RequestId = 0;
            profile = null;
        }

        public override void OnEnterState()
        {
            completed = false;
            struggling = false;
            previousRootMotion = owner.EnterExclusiveLocomotion(false, false);
            owner.ClearRootMotionPolicy();
            Phase = ParryAnimationPhase.Begin;
            elapsed = 0f;
            clip = owner.presentation.PlayLocomotionTransition(profile.beginClip, profile.fadeSeconds);
            clip.NormalizedTime = profile.beginStartNormalized;
            clip.Speed = 0f;
            clip.SharedEvents = null;
            owner.EmitPlaybackSignal(PlaybackKind.Parry, PlaybackPhase.Started, RequestId);
        }
        public override void Update()
        {
            elapsed += owner.AnimationDeltaTime;
            if (Phase == ParryAnimationPhase.Begin)
            {
                clip.NormalizedTime = Mathf.Lerp(profile.beginStartNormalized, profile.guardPoseNormalized,
                    Mathf.Clamp01(elapsed / profile.beginSeconds));
                if (elapsed >= profile.beginSeconds)
                {
                    Phase = ParryAnimationPhase.Loop;
                    elapsed = 0f;
                    if (profile.loopClip != null) PlayLoop(profile.loopClip);
                }
            }
            else if (Phase == ParryAnimationPhase.Loop)
            {
                var loop = struggling ? profile.cooperativeStruggleClip : profile.loopClip;
                if (loop != null)
                    clip.NormalizedTime = Mathf.Repeat(elapsed / Mathf.Max(.01f, loop.length), 1f);
            }
            else if (Phase == ParryAnimationPhase.Impact)
            {
                clip.NormalizedTime = Mathf.Lerp(profile.impactStartNormalized,
                    profile.impactEndNormalized, Mathf.Clamp01(elapsed / impactDuration));
                if (elapsed >= impactDuration) Exit();
            }
            else if (Phase == ParryAnimationPhase.Exit)
            {
                if (profile.exitClip != null)
                    clip.NormalizedTime = Mathf.Clamp01(elapsed / Mathf.Max(.01f, profile.exitSeconds));
                if (elapsed >= profile.exitSeconds)
                {
                    completed = true;
                    owner.TrySetLocomotionState(owner.IsDowned ? owner.crawlState : owner.locomotion);
                }
            }
        }
        public void Struggle()
        {
            if (profile.cooperativeStruggleClip == null) return;
            Phase = ParryAnimationPhase.Loop; elapsed = 0f; struggling = true;
            PlayLoop(profile.cooperativeStruggleClip);
        }
        void PlayLoop(AnimationClip animation)
        {
            clip = owner.presentation.PlayLocomotionTransition(animation, profile.fadeSeconds);
            clip.NormalizedTime = 0f; clip.Speed = 0f; clip.SharedEvents = null;
        }
        public void Impact(float minimumDuration)
        {
            Phase = ParryAnimationPhase.Impact;
            elapsed = 0f;
            impactDuration = Mathf.Max(0.01f, profile.impactSeconds, minimumDuration);
            clip = owner.presentation.PlayLocomotionTransition(profile.impactClip, profile.fadeSeconds);
            clip.NormalizedTime = profile.impactStartNormalized;
            clip.Speed = 0f;
            clip.SharedEvents = null;
        }
        public void Exit()
        {
            if (Phase == ParryAnimationPhase.Exit) return;
            Phase = ParryAnimationPhase.Exit;
            elapsed = 0f;
            if (profile.exitClip != null) PlayLoop(profile.exitClip);
        }
        public override void OnExitState()
        {
            // Keep the sampled guard/recoil pose while the next state fades in.
            if (clip != null && UnityEngine.Playables.PlayableExtensions.IsValid(clip.Playable)) { clip.Speed = 0f; clip.SharedEvents = null; }
            owner.ExitExclusiveLocomotion(previousRootMotion);
            owner.ClearRootMotionPolicy();
            int request = RequestId;
            ClearRequest();
            Phase = ParryAnimationPhase.None;
            if (request > 0) owner.EmitPlaybackSignal(PlaybackKind.Parry,
                completed ? PlaybackPhase.Completed : PlaybackPhase.Interrupted, request);
        }
    }
}
