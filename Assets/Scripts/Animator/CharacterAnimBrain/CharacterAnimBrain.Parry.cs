using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    Locomotion_Parry parryState;
    int parryRequestId;
    ParryAnimationSettings parryProfile;
    public ParryAnimationSettings ParryAnimation => TryGetAnimProfile(out var profile) ? profile.parry : null;
    public ParryAnimationPhase ParryPhase => parryRequestId > 0 && parryState != null ? parryState.Phase : ParryAnimationPhase.None;
    public bool IsParryPlaybackActive => parryRequestId > 0;
    public float ParryImpactProgress => ParryPhase == ParryAnimationPhase.Impact ? parryState.ImpactProgress : 0f;
    // Duration of the accepted playback, including the recoil motor's minimum Impact time.
    internal float ParryRecoveryDuration => IsParryPlaybackActive && parryState != null
        ? parryState.RecoveryDuration : 0f;

    internal bool TryBeginParry(int requestId, ParryAnimationProfile profile)
        => TryBeginParryPlayback(requestId, ParryAnimationSettings.FromLegacy(profile));

    internal bool TryBeginParry(int requestId) => TryBeginParryPlayback(requestId, ParryAnimation);

    bool TryBeginParryPlayback(int requestId, ParryAnimationSettings profile)
    {
        if (requestId <= 0 || profile == null || profile.beginClip == null || profile.impactClip == null ||
            !TryInitialize() || !CanStartAnimation(CharacterAnimationMode.Parry, CharacterAnimationTransitionReason.NormalCommand))
            return false;
        parryState ??= new Locomotion_Parry(this);
        parryRequestId = requestId;
        parryProfile = profile.Copy();
        StopReloadAction();
        if (TrySetLocomotionState(parryState)) return true;
        parryRequestId = 0;
        return false;
    }

    internal bool TryParryImpact(int requestId, float minimumDuration)
    {
        if (requestId != parryRequestId ||
            (ParryPhase != ParryAnimationPhase.Begin && ParryPhase != ParryAnimationPhase.Loop)) return false;
        parryState.Impact(minimumDuration);
        return true;
    }

    internal void EndParry(int requestId, bool immediate)
    {
        if (requestId <= 0 || requestId != parryRequestId) return;
        if (immediate) TrySetLocomotionState(IsDowned ? crawlState : locomotion);
        else parryState.Exit();
    }

    internal void BeginCooperativeStruggle(int requestId)
    {
        if (requestId == parryRequestId && (ParryPhase == ParryAnimationPhase.Begin || ParryPhase == ParryAnimationPhase.Loop))
            parryState.Struggle();
    }

    private sealed class Locomotion_Parry : LocomotionState
    {
        readonly CharacterAnimBrain owner;
        AnimancerState clip;
        float elapsed;
        float impactDuration;
        bool previousRootMotion;
        bool completed;
        bool struggling;
        public ParryAnimationPhase Phase { get; private set; }
        public float ImpactProgress => Mathf.Clamp01(elapsed / Mathf.Max(.01f, impactDuration));
        public float RecoveryDuration => impactDuration + Mathf.Max(0f, owner.parryProfile.exitSeconds);
        public Locomotion_Parry(CharacterAnimBrain owner) { this.owner = owner; }
        public override void OnEnterState()
        {
            completed = false;
            struggling = false;
            previousRootMotion = owner.EnterExclusiveLocomotion(false, false);
            owner.ClearRootMotionPolicy();
            Phase = ParryAnimationPhase.Begin;
            elapsed = 0f;
            clip = owner.presentation.PlayLocomotionTransition(owner.parryProfile.beginClip, owner.parryProfile.fadeSeconds);
            clip.NormalizedTime = owner.parryProfile.beginStartNormalized;
            clip.Speed = 0f;
            clip.SharedEvents = null;
            owner.EmitPlaybackSignal(PlaybackKind.Parry, PlaybackPhase.Started, owner.parryRequestId);
        }
        public override void Update()
        {
            elapsed += owner.AnimationDeltaTime;
            var profile = owner.parryProfile;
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
            if (owner.parryProfile.cooperativeStruggleClip == null) return;
            Phase = ParryAnimationPhase.Loop; elapsed = 0f; struggling = true;
            PlayLoop(owner.parryProfile.cooperativeStruggleClip);
        }
        void PlayLoop(AnimationClip animation)
        {
            clip = owner.presentation.PlayLocomotionTransition(animation, owner.parryProfile.fadeSeconds);
            clip.NormalizedTime = 0f; clip.Speed = 0f; clip.SharedEvents = null;
        }
        public void Impact(float minimumDuration)
        {
            Phase = ParryAnimationPhase.Impact;
            elapsed = 0f;
            impactDuration = Mathf.Max(0.01f, owner.parryProfile.impactSeconds, minimumDuration);
            clip = owner.presentation.PlayLocomotionTransition(owner.parryProfile.impactClip, owner.parryProfile.fadeSeconds);
            clip.NormalizedTime = owner.parryProfile.impactStartNormalized;
            clip.Speed = 0f;
            clip.SharedEvents = null;
        }
        public void Exit()
        {
            if (Phase == ParryAnimationPhase.Exit) return;
            Phase = ParryAnimationPhase.Exit;
            elapsed = 0f;
            if (owner.parryProfile.exitClip != null) PlayLoop(owner.parryProfile.exitClip);
        }
        public override void OnExitState()
        {
            // Keep the sampled guard/recoil pose while the next state fades in.
            if (clip != null && UnityEngine.Playables.PlayableExtensions.IsValid(clip.Playable)) { clip.Speed = 0f; clip.SharedEvents = null; }
            owner.ExitExclusiveLocomotion(previousRootMotion);
            owner.ClearRootMotionPolicy();
            int request = owner.parryRequestId;
            owner.parryRequestId = 0;
            Phase = ParryAnimationPhase.None;
            if (request > 0) owner.EmitPlaybackSignal(PlaybackKind.Parry,
                completed ? PlaybackPhase.Completed : PlaybackPhase.Interrupted, request);
        }
    }
}
