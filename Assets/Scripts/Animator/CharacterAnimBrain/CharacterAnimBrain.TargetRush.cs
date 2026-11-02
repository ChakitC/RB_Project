using System.Collections.Generic;
using Animancer;
using UnityEngine;
using UnityEngine.Playables;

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

    private sealed partial class Locomotion_Skill
    {
        SkillAnimationPhase _rushPhase;
        bool _rushStartReady;
        AnimancerState _rushHitPose;
        bool _rushPreblendSuppressed;
        bool _rushHitPoseIsMain, _rushHitImpactBlend;
        float _rushHitImpactBlendStart;
        SkillHitPreblendMode _rushPreblendMode;
        float _rushHitLeadSeconds, _rushHitSpeed, _rushHitMediaTime;
        AnimationAudioSession _rushHitAudio;
        AnimationVfxSessionToken _rushHitVfx;
        readonly HashSet<int> _rushPlayedVfx = new();
        readonly HashSet<int> _rushGameplayFired = new();
        AnimancerEvent.Sequence _rushGameplayEvents;
        float _rushGameplayTime;
        readonly List<(AnimancerState state, float weight)> _rushBlendSources = new();
        AnimationAudioSession _audio;
        AnimationVfxSessionToken _phaseVfx;
        readonly List<AnimationVfxSessionToken> _requestVfx = new();
        readonly HashSet<int> _playedVfx = new();
        internal bool RushStartReady => _rushPhase == SkillAnimationPhase.Start && _rushStartReady;

        internal bool TryGetPhase(out SkillAnimationPhase phase, out float normalizedTime)
        {
            phase = _rushPhase;
            normalizedTime = _state != null ? _state.NormalizedTime : 0f;
            return _state != null;
        }

        void PlayRushPrefix(SkillAnimationPhase phase)
        {
            var settings = owner._skillChannel.Request.Definition.TargetRush;
            _rushPhase = phase;
            bool start = phase == SkillAnimationPhase.Start;
            BeginPhaseMedia(start ? settings.startVfx : settings.loopVfx, start ? settings.startAudio : settings.loopAudio);
            _state = playback.Play(new AnimationPlaybackOptions
            {
                Transition = start ? settings.startClip : settings.loopClip, NormalizedStart = 0f,
                Channel = owner._skillChannel, HoldLastFrame = start,
            }, BindPhaseMedia, start ? () => _rushStartReady = true : null);
        }

        internal bool AdvanceRush(SkillAnimationPhase next)
        {
            if ((_rushPhase == SkillAnimationPhase.Start && !_rushStartReady) ||
                _rushPhase == SkillAnimationPhase.Hit || next == SkillAnimationPhase.Start ||
                next == _rushPhase) return false;
            if (next == SkillAnimationPhase.Loop) PlayRushPrefix(next);
            else
            {
                owner.ApplyActiveSkillRootMotionPolicy();
                owner.SetRootMotionActive(true);
                bool preblended = _rushHitPose != null;
                float hitTime = preblended ? _rushHitPose.NormalizedTime : 0f;
                bool playingHit = preblended && _rushPreblendMode == SkillHitPreblendMode.PlayHit;
                EndRushHitPreblend(false);
                StartMainSkillPhase(skipFade: preblended, normalizedStart: hitTime, continueHitMedia: playingHit);
            }
            return _state != null;
        }

        internal bool UpdateRushHitPreblend(float progress)
        {
            if (_rushPreblendSuppressed) return true;
            if (_rushPhase != SkillAnimationPhase.Loop || _state == null || _approachActive ||
                !float.IsFinite(progress) || progress <= 0f || owner.SkillClip == null || !owner.SkillClip.IsValid) return false;
            EnsureRushHitPose();
            progress = Mathf.Clamp01(progress);
            foreach (var source in _rushBlendSources)
                if (source.state.Playable.IsValid()) source.state.Weight = source.weight * (1f - progress);
            _rushHitPose.Weight = progress;
            if (_rushPreblendMode == SkillHitPreblendMode.PlayHit)
            {
                _rushHitPose.Time = progress * _rushHitLeadSeconds * _rushHitSpeed;
                SampleRushHitMedia(_rushHitPose.NormalizedTime);
                if (_rushHitPose != null) SampleRushHitGameplay(_rushHitPose.NormalizedTime);
            }
            return true;
        }

        void EnsureRushHitPose()
        {
            if (_rushHitPose != null) return;
            var layer = _state.Layer;
            for (int i = 0; i < layer.ChildCount; i++)
            {
                var state = layer.GetChild(i);
                if (state.Weight <= 0f && state != _state) continue;
                float weight = state.Weight;
                state.Weight = weight; // Own these weights; stop their automatic fades.
                _rushBlendSources.Add((state, weight));
            }
            _rushHitPose = owner.presentation.CreateLocomotionPose(owner.SkillClip);
            if (_rushPreblendMode == SkillHitPreblendMode.PlayHit) BeginRushHitMedia();
        }

        internal bool CanBeginRushHitImpact(float impact)
        {
            float start = _rushHitPose != null ? _rushHitPose.NormalizedTime : 0f;
            float end = owner.SkillClip.Events.NormalizedEndTime;
            if (!float.IsFinite(end)) end = 1f;
            return !_approachActive && !_holdActive && _state != null && float.IsFinite(impact) &&
                impact > start + .001f && impact < Mathf.Min(1f, end);
        }

        internal bool BeginRushHitImpact(float impact)
        {
            if (!CanBeginRushHitImpact(impact)) return false;
            EnsureRushHitPose();
            float start = _rushHitPose.NormalizedTime;
            _rushHitImpactBlendStart = _rushHitPose.Weight;
            _rushHitPoseIsMain = true;
            StartMainSkillPhase(true, start, _rushHitAudio != null, _rushHitPose);
            if (!TryBeginImpactApproach(impact)) return false;
            _rushHitImpactBlend = true;
            ApplyRushHitImpactBlend(0f);
            return true;
        }

        void ApplyRushHitImpactBlend(float progress)
        {
            float weight = Mathf.Lerp(_rushHitImpactBlendStart, 1f, progress);
            foreach (var source in _rushBlendSources)
                if (source.state.Playable.IsValid()) source.state.Weight = source.weight * (1f - weight);
            if (_rushHitPose != null) _rushHitPose.Weight = weight;
        }

        internal void CancelRushHitPreblend()
        {
            if (_rushHitPose != null && !_rushHitPoseIsMain) owner.NotifyRushHitPreblendCancelled();
            _rushPreblendSuppressed = true;
            EndRushHitPreblend(true);
        }

        internal void EndRushHitPreblend(bool restoreLoop)
        {
            if (_rushHitPoseIsMain && restoreLoop) return;
            if (_rushHitPose == null) return;
            if (restoreLoop)
            {
                _rushHitAudio?.End(true); _rushHitAudio = null;
                owner.Timeline.EndAnimationVfxSession(_rushHitVfx, true); _rushHitVfx = default;
                _rushPlayedVfx.Clear();
                foreach (var source in _rushBlendSources)
                    if (source.state.Playable.IsValid()) source.state.Weight = 0f;
                if (_state != null && _state.Playable.IsValid()) { _state.Weight = 1f; _state.IsPlaying = true; }
            }
            if (_rushHitPoseIsMain) owner.presentation.RetireTemporaryState(_rushHitPose);
            else owner.presentation.DestroyLocomotionPose(_rushHitPose);
            _rushHitPose = null;
            _rushHitPoseIsMain = _rushHitImpactBlend = false;
            _rushBlendSources.Clear();
        }

        void BeginRushHitMedia()
        {
            var definition = owner._skillChannel.Request.Definition;
            _rushHitMediaTime = -Mathf.Epsilon;
            _rushPlayedVfx.Clear();
            _rushHitAudio = new AnimationAudioSession(owner.ctx != null ? owner.ctx.transform : owner.transform);
            _rushHitAudio.BeginPhase(definition.SkillAudio);
            var cues = new SkillVfxCueSource(definition.SkillVfxEvents);
            if (cues.CueCount > 0)
            {
                _rushHitVfx = owner.Timeline.BeginAnimationVfxSession(cues, trackOneShots: true);
                _requestVfx.Add(_rushHitVfx);
            }
        }

        void SampleRushHitMedia(float current)
        {
            var events = owner.SkillClip.Events;
            int cue = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (events.GetName(i) != CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx)) continue;
                if (events[i].normalizedTime > _rushHitMediaTime && events[i].normalizedTime <= current && _rushPlayedVfx.Add(cue))
                    owner.Timeline.HandleAnimationVfxCue(_rushHitVfx, cue);
                cue++;
            }
            _rushHitAudio?.Sample(_rushHitMediaTime, current);
            _rushHitMediaTime = current;
        }

        void SampleRushHitGameplay(float current)
        {
            if (_rushGameplayEvents == null)
            {
                _rushGameplayEvents = new AnimancerEvent.Sequence(owner.SkillClip.Events);
                ConfigureMainEvents(_rushGameplayEvents);
            }
            var events = _rushGameplayEvents;
            var token = owner.sessions.Capture(owner._skillChannel);
            float previous = _rushGameplayTime;
            _rushGameplayTime = current;
            for (int i = 0; i < events.Count; i++)
            {
                if (!owner.sessions.IsCurrent(token) || _rushPreblendSuppressed || _rushPhase != SkillAnimationPhase.Loop) return;
                if (events[i].normalizedTime > previous && events[i].normalizedTime <= current)
                    SafeAnimationEvents.Invoke(events[i].callback);
            }
        }

        void AdoptRushHitMedia()
        {
            owner.Timeline.EndAnimationVfxPhase(_phaseVfx);
            _phaseVfx = _rushHitVfx; _rushHitVfx = default;
            _playedVfx.Clear(); _playedVfx.UnionWith(_rushPlayedVfx); _rushPlayedVfx.Clear();
            // Keep prefix one-shots owned until request exit, but end their loops now.
            _audio?.EndPhase();
        }

        void BeginPhaseMedia(IAnimationVfxCueSource vfx, AnimationAudioTrack audio)
        {
            owner.Timeline.EndAnimationVfxPhase(_phaseVfx);
            _phaseVfx = default;
            _playedVfx.Clear();
            if (vfx != null && vfx.CueCount > 0)
            {
                _phaseVfx = owner.Timeline.BeginAnimationVfxSession(vfx, trackOneShots: true);
                _requestVfx.Add(_phaseVfx);
            }
            _audio?.BeginPhase(audio);
        }

        void BindPhaseMedia(AnimancerEvent.Sequence events)
        {
            var token = _phaseVfx;
            if (token.IsValid) AnimationVfxEventBinder.Bind(events, index =>
            {
                if (_playedVfx.Add(index)) owner.Timeline.HandleAnimationVfxCue(token, index);
            });
            (_rushHitAudio ?? _audio)?.Bind(events);
        }

        void EndRequestMedia(bool interrupted)
        {
            _audio?.End(interrupted);
            _audio = null;
            _rushHitAudio?.End(interrupted); _rushHitAudio = null;
            _rushHitVfx = default; _rushPlayedVfx.Clear();
            foreach (var token in _requestVfx) owner.Timeline.EndAnimationVfxSession(token, interrupted);
            _requestVfx.Clear();
            _phaseVfx = default;
            _playedVfx.Clear();
        }
    }
}
