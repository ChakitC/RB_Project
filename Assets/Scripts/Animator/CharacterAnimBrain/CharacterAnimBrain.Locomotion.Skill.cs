using System;
using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    private sealed class Locomotion_Skill : LocomotionState
    {
        private readonly CharacterAnimBrain owner;
        private AnimancerState _state;
        private TargetRushPlayback rushPlayback;
        private AerialSkillPlayback aerialPlayback;
        internal SkillAerialRuntime Aerial => aerialPlayback?.Runtime;
        private AnimationAudioSession skillAudio;
        private SkillAnimationPhase CurrentPhase => rushPlayback?.Phase ?? Aerial?.Phase ?? SkillAnimationPhase.Hit;
        private readonly AnimationPlayback playback;
        private bool _prevApplyRootMotion;
        private bool _completedNormally;
        private bool _inCutscenePhase;
        private readonly Action _onCutsceneEndCache;
        private readonly Action _onSkillEndCache;
        private readonly System.Action<int> _raiseCutsceneVfxCueCache;

        private SkillPlaybackTiming timing;
        private SkillPlaybackTiming Timing => timing ??= new SkillPlaybackTiming();
        internal AnimancerState EnemyStrugglePose => timing?.StrugglePose;

        public Locomotion_Skill(CharacterAnimBrain owner)
        {
            this.owner = owner;
            playback = owner.CreatePlayback();
            _onCutsceneEndCache = OnCutscenePhaseEnd;
            _onSkillEndCache = OnSkillEnd;
            _raiseCutsceneVfxCueCache = owner.RaiseCutsceneVfxCueInternal;
        }

        public override bool CanEnterState
        {
            get
            {
                if (!owner.HasActiveSkillClip) return false;
                if (owner.IsDowned) return false;
                if (owner.locomotionSM.CurrentState == owner.deadState) return false;
                return true;
            }
        }

        public override void OnEnterState()
        {
            _completedNormally = false;
            _inCutscenePhase = false;
            playback.Stop();
            _state = null;

            var skillClip = owner.SkillClip;
            if (skillClip == null || !skillClip.IsValid)
            {
                owner.TrySetLocomotionState(owner.locomotion);
                return;
            }

            owner.ApplyActiveSkillRootMotionPolicy();
            _prevApplyRootMotion = owner.EnterExclusiveLocomotion(
                usesRootMotion: !owner._skillChannel.Request.TargetRushPrepared,
                preserveFireHoldIntent: !owner.IsBasicMeleeExecution);
            owner.EmitPlaybackSignal(owner.ActiveSkillPlaybackKind, PlaybackPhase.Started, owner._skillChannel.Request.RequestId);

            var skillDef = owner._skillChannel.Request.Definition;
            var audioOrigin = owner.ctx != null ? owner.ctx.transform : owner.transform;
            if (owner._skillChannel.Request.TargetRushPrepared && !skillDef.UsesAerial)
            {
                rushPlayback = new TargetRushPlayback(playback, owner.sessions, owner.Timeline,
                    owner.presentation, audioOrigin, ConfigureMainEvents);
                _state = rushPlayback.PlayPrefix(SkillAnimationPhase.Start);
                return;
            }

            skillAudio = new AnimationAudioSession(audioOrigin);
            if (skillDef != null && skillDef.UsesAerial)
            {
                aerialPlayback = new AerialSkillPlayback(playback, owner._skillChannel, owner.ctx,
                    owner.animancer.Animator, () => owner.SetRootMotionActive(false), OnAerialLoopPlaying);
                _state = aerialPlayback.PlayStart();
                return;
            }
            if (skillDef != null && skillDef.IsCutsceneSkill)
            {
                var def = skillDef.CutsceneDef;
                if (def?.characterCutsceneClip != null && def.characterCutsceneClip.IsValid)
                {
                    StartCutscenePhase(def);
                    return;
                }
            }

            StartMainSkillPhase();
        }

        private void StartCutscenePhase(CutsceneDef def)
        {
            _inCutscenePhase = true;
            var token = owner.sessions.Capture(owner._skillChannel);
            owner.RaiseSkillTimelineEvent(CombatTimelineEventName.CutsceneSkillStart);
            if (!owner.sessions.IsCurrent(token)) return;

            _state = playback.Play(new AnimationPlaybackOptions
            {
                Transition = def.characterCutsceneClip, NormalizedStart = 0f,
                Channel = owner._skillChannel, InvokeAuthoredEnd = true,
            }, events => ConfigureCutsceneEvents(events, def), _onCutsceneEndCache);
        }

        private void ConfigureCutsceneEvents(AnimancerEvent.Sequence events, CutsceneDef def)
        {
            if (def.cutsceneVfxEvents == null || def.cutsceneVfxEvents.Count == 0) return;
            if (AnimationVfxEventBinder.Bind(events, _raiseCutsceneVfxCueCache) == 0)
                Debug.LogWarning(
                    $"[CharacterAnimBrain] Cutscene clip '{def.characterCutsceneClip.Clip?.name}' has VFX data but no 'Vfx' timeline event.",
                    owner);
        }

        private void OnCutscenePhaseEnd()
        {
            if (owner.locomotionSM.CurrentState != this) return;

            _inCutscenePhase = false;
            playback.Stop();
            _state = null;

            var token = owner.sessions.Capture(owner._skillChannel);
            owner.RaiseSkillTimelineEvent(CombatTimelineEventName.CutsceneSkillEnd);
            if (owner.sessions.IsCurrent(token)) StartMainSkillPhase();
        }

        private void StartMainSkillPhase(bool skipFade = false, float normalizedStart = 0f, bool continueHitMedia = false,
            AnimancerState preparedState = null)
        {
            var skillClip = owner.SkillClip;
            if (skillClip == null || !skillClip.IsValid)
            {
                _completedNormally = true;
                owner.TrySetLocomotionState(owner.IsDowned ? owner.crawlState : owner.locomotion);
                return;
            }

            var options = new AnimationPlaybackOptions
            {
                Transition = skillClip, NormalizedStart = normalizedStart,
                Channel = owner._skillChannel, InvokeAuthoredEnd = true,
                FadeDuration = skipFade ? 0f : (float?)null,
                PreparedState = preparedState,
                Speed = preparedState != null ? skillClip.Speed : (float?)null,
            };
            if (owner.IsBasicMeleeExecution)
            {
                float duration = owner._skillChannel.Request.Definition.baseCastTime;
                if (duration > 0.01f) options.Duration = duration;
                else options.Speed = 1f;
            }
            if (rushPlayback != null) rushPlayback.BeginHitMedia(continueHitMedia);
            else skillAudio?.BeginPhase(owner._skillChannel.Request.Definition?.SkillAudio);
            _state = playback.Play(options, events =>
            {
                ConfigureMainEvents(events);
                if (rushPlayback != null) rushPlayback.BindPhaseMedia(events);
                else skillAudio?.Bind(events);
            }, _onSkillEndCache);
        }

        private void ConfigureMainEvents(AnimancerEvent.Sequence events)
        {
            if (owner.HasPendingSkillReleaseRequest)
                events.Add(owner.ActiveSkillCastPointNormalized, owner.NotifySkillCastMoment);
            owner.BindActiveSkillTimelineEvents(events);
            rushPlayback?.GuardHitEvents(events, owner.NotifySkillCastMoment);
            if (!owner.IsBasicMeleeExecution) return;

            int requestId = owner._skillChannel.Request.RequestId;
            Vector2 window = owner._skillChannel.Request.MeleeChainWindow;
            float start = Mathf.Clamp01(Mathf.Min(window.x, window.y));
            float end = Mathf.Clamp01(Mathf.Max(window.x, window.y));
            if (end > 0.0001f)
            {
                events.Add(start, () => owner.RaiseMeleeChainWindow(requestId, true));
                events.Add(end, () => owner.RaiseMeleeChainWindow(requestId, false));
            }
        }

        public override void OnExitState()
        {
            aerialPlayback?.Dispose();
            aerialPlayback = null;
            rushPlayback?.EndRequestMedia(!_completedNormally);
            skillAudio?.End(!_completedNormally);
            skillAudio = null;
            timing?.EndPlayback(_state, owner.presentation);
            timing = null;
            playback.Stop();
            rushPlayback?.EndPreblend(false);
            rushPlayback = null;
            _state = null;

            _inCutscenePhase = false;
            owner.ExitExclusiveLocomotion(_prevApplyRootMotion);
            owner.ClearActiveRootMotionPolicy();
            owner.NotifySkillStateExited(_completedNormally);
        }

        internal bool TryGetPhase(out SkillAnimationPhase phase, out float normalizedTime)
        {
            phase = CurrentPhase;
            normalizedTime = _state != null ? _state.NormalizedTime : 0f;
            return _state != null;
        }

        internal bool RushStartReady => rushPlayback?.StartReady == true;

        internal bool AdvanceRush(SkillAnimationPhase next)
        {
            if (rushPlayback == null || !rushPlayback.CanAdvance(next)) return false;
            if (next == SkillAnimationPhase.Loop) _state = rushPlayback.PlayPrefix(next);
            else
            {
                owner.ApplyActiveSkillRootMotionPolicy();
                owner.SetRootMotionActive(true);
                rushPlayback.EnterHit(false, StartMainSkillPhase);
            }
            return _state != null;
        }

        internal bool UpdateRushHitPreblend(float progress) =>
            rushPlayback != null && rushPlayback.UpdatePreblend(progress, timing?.ApproachActive == true);

        internal void CancelRushHitPreblend() => rushPlayback?.CancelPreblend(owner.NotifyRushHitPreblendCancelled);

        internal bool CanBeginRushHitImpact(float impact) =>
            timing?.ApproachActive != true && timing?.HoldActive != true && rushPlayback != null && rushPlayback.CanBeginHitImpact(impact);

        internal bool BeginRushHitImpact(float impact)
        {
            if (!CanBeginRushHitImpact(impact)) return false;
            rushPlayback.EnterHit(true, StartMainSkillPhase);
            if (!TryBeginImpactApproach(impact)) return false;
            rushPlayback.BeginImpactBlend();
            return true;
        }

        internal bool TryGetNormalizedTime(out float normalizedTime)
        {
            if (EnemyStrugglePose != null)
            {
                // Fading the original state out may stop/reset its cached clip. Request
                // time remains the accepted impact time, never the looping presentation.
                normalizedTime = timing.StruggleAttackTime;
                return true;
            }
            if (_inCutscenePhase || CurrentPhase != SkillAnimationPhase.Hit)
            {
                normalizedTime = 0f;
                return _state != null;
            }

            if (_state != null)
            {
                normalizedTime = _state.NormalizedTime;
                return true;
            }

            normalizedTime = 0f;
            return false;
        }

        internal bool TryBeginApproach(float endNormalized, float duration)
        {
            if (_inCutscenePhase || !Timing.CanBeginApproach(_state, endNormalized)) return false;
            var activeTiming = timing;
            CancelRushHitPreblend();
            if (activeTiming != timing) return false;
            activeTiming.BeginApproach(_state, endNormalized, duration);
            return true;
        }

        internal bool TryEndApproach()
        {
            if (timing == null || !timing.TryEndApproach(_state)) return false;
            rushPlayback?.FinishImpactBlend();
            return true;
        }

        internal bool CanBeginImpactApproach(float impactNormalized) =>
            !_inCutscenePhase && Timing.CanBeginImpact(_state, impactNormalized, rushPlayback?.Phase == SkillAnimationPhase.Loop);

        internal bool TryBeginImpactApproach(float impactNormalized)
        {
            if (timing?.HoldActive == true || !CanBeginImpactApproach(impactNormalized)) return false;
            var activeTiming = timing;
            CancelRushHitPreblend();
            if (activeTiming != timing) return false;
            activeTiming.BeginImpact(_state, impactNormalized);
            return true;
        }

        internal bool TryAdvanceImpactApproach(float progress, out bool ready)
        {
            ready = false;
            if (timing == null || !timing.CanAdvanceImpact(_state, progress)) return false;
            progress = Mathf.Clamp01(progress);
            rushPlayback?.UpdateImpactBlend(progress);
            ready = timing.AdvanceImpact(_state, progress);
            return true;
        }

        internal bool TryHoldApproach() => timing?.TryHoldApproach(_state) == true;

        internal bool TryBeginEnemyStruggle(AnimationClip clip, float fadeSeconds) =>
            timing?.TryBeginStruggle(_state, clip, fadeSeconds, owner.presentation) == true;

        internal bool TryGetPlaybackTiming(out float remainingDuration, out float totalDuration)
        {
            remainingDuration = 0f;
            totalDuration = 0f;

            // A cutscene skill continues into its main skill clip, so the cutscene phase alone is
            // not a valid point from which to schedule the actor's final fade-out.
            if (_inCutscenePhase || CurrentPhase != SkillAnimationPhase.Hit || _state == null || !_state.IsPlaying)
                return false;

            float speed = Mathf.Abs(_state.Speed);
            if (speed < 0.0001f)
                return false;

            remainingDuration = _state.RemainingDuration;
            totalDuration = _state.Length / speed;
            return float.IsFinite(remainingDuration) && float.IsFinite(totalDuration);
        }

        private void OnSkillEnd()
        {
            if (owner.locomotionSM.CurrentState != this) return;

            _completedNormally = true;

            if (owner.IsDowned)
                owner.TrySetLocomotionState(owner.crawlState);
            else
                owner.TrySetLocomotionState(owner.locomotion);
        }

        private void OnAerialLoopPlaying(AnimancerState loop)
        {
            _state = loop;
            owner.ApplyFireHoldContext();
        }

        private void UpdateAerial()
        {
            if (aerialPlayback == null) return;
            bool canContinue = owner.ctx != null && owner.ctx.stateHub != null &&
                owner.ctx.stateHub.CanContinue(CharacterAction.Skill);
            switch (aerialPlayback.Tick(owner.AnimationDeltaTime, GlobalTimeScaleManager.IsCurrentlyPaused, canContinue))
            {
                case AerialSkillPlayback.NextAction.Cast:
                    owner.SuspendFireHoldIntent();
                    owner.ClearActionLayerForExclusiveLocomotion();
                    owner.ApplyActiveSkillRootMotionPolicy();
                    owner.SetRootMotionActive(true);
                    StartMainSkillPhase();
                    break;
                case AerialSkillPlayback.NextAction.Interrupt:
                    owner.TrySetLocomotionState(owner.IsDowned ? owner.crawlState : owner.locomotion);
                    break;
                case AerialSkillPlayback.NextAction.Expire:
                    owner.TrySetLocomotionState(owner.locomotion);
                    break;
            }
        }

        public override void Update()
        {
            UpdateAerial();
            if (EnemyStrugglePose != null) timing.AdvanceStruggle(owner.AnimationDeltaTime);
            timing?.ApplyHold(_state);
        }

        internal bool TryBeginPreCastHold(int requestId, float speedMultiplier, float safetyMargin, out SkillPreCastHoldHandle handle)
        {
            handle = default;
            if (owner._skillChannel.Request.TargetRushPrepared || _inCutscenePhase || _state == null) return false;
            if (requestId != owner._skillChannel.Request.RequestId) return false;

            handle = Timing.BeginHold(_state, requestId, owner.ActiveSkillCastPointNormalized, speedMultiplier, safetyMargin);
            return true;
        }

        internal void ReleasePreCastHold(SkillPreCastHoldHandle handle) => timing?.ReleaseHold(_state, handle);
    }
}
