using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;
using UnityEngine.Playables;

// One accepted Rush owns its prefix, preblended Hit pose, media and consumed Hit markers.
// Locomotion_Skill owns the main clip slot and the terminal signal for the request.
internal sealed class TargetRushPlayback
{
    readonly AnimationPlayback playback;
    readonly PlaybackSessionCoordinator sessions;
    readonly AnimationTimelineBinding timeline;
    readonly CharacterAnimationPresentation presentation;
    readonly Action<AnimancerEvent.Sequence> configureMainEvents;
    readonly Transform audioOrigin;
    readonly SkillDefinition definition;
    readonly float hitLeadSeconds;
    readonly float hitSpeed;
    readonly SkillHitPreblendMode preblendMode;
    readonly AnimationAudioSession phaseAudio;
    readonly List<AnimationVfxSessionToken> requestVfx = new();
    readonly HashSet<int> playedPhaseVfx = new();
    readonly HashSet<int> playedHitVfx = new();
    readonly HashSet<int> firedGameplayEvents = new();
    readonly List<(AnimancerState state, float weight)> blendSources = new();

    AnimancerState hitPose;
    AnimancerEvent.Sequence gameplayEvents;
    AnimationAudioSession hitAudio;
    AnimationVfxSessionToken hitVfx;
    AnimationVfxSessionToken phaseVfx;
    float hitMediaTime;
    float gameplayTime = -Mathf.Epsilon;
    float impactBlendStart;
    bool startReady;
    bool preblendSuppressed;
    bool hitPoseIsMain;
    bool impactBlend;

    PlaybackChannel Channel => sessions.Skill;
    ClipTransition HitClip => definition.skillClip;
    AnimancerState CurrentState => playback.State;
    internal SkillAnimationPhase Phase { get; private set; }
    internal bool StartReady => Phase == SkillAnimationPhase.Start && startReady;

    internal TargetRushPlayback(AnimationPlayback playback, PlaybackSessionCoordinator sessions,
        AnimationTimelineBinding timeline, CharacterAnimationPresentation presentation,
        Transform audioOrigin, Action<AnimancerEvent.Sequence> configureMainEvents)
    {
        this.playback = playback;
        this.sessions = sessions;
        this.timeline = timeline;
        this.presentation = presentation;
        this.audioOrigin = audioOrigin;
        this.configureMainEvents = configureMainEvents;
        definition = Channel.Request.Definition;
        var settings = definition.TargetRush;
        hitLeadSeconds = Mathf.Min(settings.hitBlendLeadTime, settings.travelDuration);
        hitSpeed = HitClip.Speed;
        preblendMode = settings.hitPreblendMode;
        phaseAudio = new AnimationAudioSession(audioOrigin);
    }

    internal AnimancerState PlayPrefix(SkillAnimationPhase phase)
    {
        var settings = definition.TargetRush;
        Phase = phase;
        bool start = phase == SkillAnimationPhase.Start;
        BeginPhaseMedia(start ? settings.startVfx : settings.loopVfx, start ? settings.startAudio : settings.loopAudio);
        return playback.Play(new AnimationPlaybackOptions
        {
            Transition = start ? settings.startClip : settings.loopClip, NormalizedStart = 0f,
            Channel = Channel, HoldLastFrame = start,
        }, BindPhaseMedia, start ? () => startReady = true : null);
    }

    internal bool CanAdvance(SkillAnimationPhase next)
    {
        return (Phase != SkillAnimationPhase.Start || startReady) && Phase != SkillAnimationPhase.Hit &&
            next != SkillAnimationPhase.Start && next != Phase;
    }

    // Both arrival and a Parry impact hand the same sampled Hit clock to the normal skill clip.
    internal void EnterHit(bool usePreparedPose, PlayHitClip playHit)
    {
        if (usePreparedPose)
        {
            EnsureHitPose();
            impactBlendStart = hitPose.Weight;
            hitPoseIsMain = true;
        }

        bool preblended = hitPose != null;
        float start = preblended ? hitPose.NormalizedTime : 0f;
        bool continueMedia = preblended && hitAudio != null;
        AnimancerState preparedState = usePreparedPose ? hitPose : null;
        if (!usePreparedPose) EndPreblend(false);
        Phase = SkillAnimationPhase.Hit;
        playHit(preblended, start, continueMedia, preparedState);
    }

    internal delegate void PlayHitClip(bool skipFade, float normalizedStart, bool continueHitMedia,
        AnimancerState preparedState);

    internal bool UpdatePreblend(float progress, bool approachActive)
    {
        if (preblendSuppressed) return true;
        if (Phase != SkillAnimationPhase.Loop || CurrentState == null || approachActive ||
            !float.IsFinite(progress) || progress <= 0f || HitClip == null || !HitClip.IsValid) return false;
        EnsureHitPose();
        progress = Mathf.Clamp01(progress);
        foreach (var source in blendSources)
            if (source.state.Playable.IsValid()) source.state.Weight = source.weight * (1f - progress);
        hitPose.Weight = progress;
        if (preblendMode == SkillHitPreblendMode.PlayHit)
        {
            hitPose.Time = progress * hitLeadSeconds * hitSpeed;
            SampleHitMedia(hitPose.NormalizedTime);
            if (hitPose != null) SampleHitGameplay(hitPose.NormalizedTime);
        }
        return true;
    }

    void EnsureHitPose()
    {
        if (hitPose != null) return;
        var layer = CurrentState.Layer;
        for (int i = 0; i < layer.ChildCount; i++)
        {
            var state = layer.GetChild(i);
            if (state.Weight <= 0f && state != CurrentState) continue;
            float weight = state.Weight;
            state.Weight = weight; // Own these weights; stop their automatic fades.
            blendSources.Add((state, weight));
        }
        hitPose = presentation.CreateLocomotionPose(HitClip);
        if (preblendMode == SkillHitPreblendMode.PlayHit) BeginHitMediaSampling();
    }

    internal bool CanBeginHitImpact(float impact)
    {
        float start = hitPose != null ? hitPose.NormalizedTime : 0f;
        float end = HitClip.Events.NormalizedEndTime;
        if (!float.IsFinite(end)) end = 1f;
        return CurrentState != null && float.IsFinite(impact) &&
            impact > start + .001f && impact < Mathf.Min(1f, end);
    }

    internal void BeginImpactBlend()
    {
        impactBlend = true;
        UpdateImpactBlend(0f);
    }

    internal void FinishImpactBlend()
    {
        UpdateImpactBlend(1f);
        impactBlend = false;
    }

    internal void UpdateImpactBlend(float progress)
    {
        if (!impactBlend) return;
        float weight = Mathf.Lerp(impactBlendStart, 1f, progress);
        foreach (var source in blendSources)
            if (source.state.Playable.IsValid()) source.state.Weight = source.weight * (1f - weight);
        if (hitPose != null) hitPose.Weight = weight;
    }

    internal void CancelPreblend(Action notifyCancelled)
    {
        if (hitPose != null && !hitPoseIsMain) notifyCancelled();
        preblendSuppressed = true;
        EndPreblend(true);
    }

    internal void EndPreblend(bool restoreLoop)
    {
        if (hitPoseIsMain && restoreLoop) return;
        if (hitPose == null) return;
        if (restoreLoop)
        {
            hitAudio?.End(true); hitAudio = null;
            timeline.EndAnimationVfxSession(hitVfx, true); hitVfx = default;
            playedHitVfx.Clear();
            foreach (var source in blendSources)
                if (source.state.Playable.IsValid()) source.state.Weight = 0f;
            if (CurrentState != null && CurrentState.Playable.IsValid()) { CurrentState.Weight = 1f; CurrentState.IsPlaying = true; }
        }
        if (hitPoseIsMain) presentation.RetireTemporaryState(hitPose);
        else presentation.DestroyLocomotionPose(hitPose);
        hitPose = null;
        hitPoseIsMain = impactBlend = false;
        blendSources.Clear();
    }

    void BeginHitMediaSampling()
    {
        hitMediaTime = -Mathf.Epsilon;
        playedHitVfx.Clear();
        hitAudio = new AnimationAudioSession(audioOrigin);
        hitAudio.BeginPhase(definition.SkillAudio);
        var cues = new SkillVfxCueSource(definition.SkillVfxEvents);
        if (cues.CueCount > 0)
        {
            hitVfx = timeline.BeginAnimationVfxSession(cues, trackOneShots: true);
            requestVfx.Add(hitVfx);
        }
    }

    void SampleHitMedia(float current)
    {
        var events = HitClip.Events;
        int cue = 0;
        for (int i = 0; i < events.Count; i++)
        {
            if (events.GetName(i) != CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx)) continue;
            if (events[i].normalizedTime > hitMediaTime && events[i].normalizedTime <= current && playedHitVfx.Add(cue))
                timeline.HandleAnimationVfxCue(hitVfx, cue);
            cue++;
        }
        hitAudio?.Sample(hitMediaTime, current);
        hitMediaTime = current;
    }

    internal void GuardHitEvents(AnimancerEvent.Sequence events, Action notifyCast)
    {
        // A HitStart at the cast point must see the payload's new listener even
        // when the authored marker sorts before the added cast-point callback.
        var request = sessions.Capture(Channel);
        for (int i = 0; i < events.Count; i++)
        {
            if (Mathf.Abs(events[i].normalizedTime - Channel.Request.CastPointNormalized) > .000001f) continue;
            var callback = events[i].callback;
            events.SetCallback(i, () =>
            {
                notifyCast();
                if (Channel.IsActive && sessions.IsCurrent(request)) callback?.Invoke();
            });
        }
        // The same Hit timeline is sampled during Play Hit and later by
        // Animancer. Preserve event identity across arrival and Parry.
        for (int i = 0; i < events.Count; i++)
        {
            int index = i;
            var callback = events[i].callback;
            events.SetCallback(i, timeline.Guard(Channel, () =>
            {
                if (firedGameplayEvents.Add(index)) callback?.Invoke();
            }));
        }
    }

    void SampleHitGameplay(float current)
    {
        if (gameplayEvents == null)
        {
            gameplayEvents = new AnimancerEvent.Sequence(HitClip.Events);
            configureMainEvents(gameplayEvents);
        }
        var events = gameplayEvents;
        var token = sessions.Capture(Channel);
        float previous = gameplayTime;
        gameplayTime = current;
        for (int i = 0; i < events.Count; i++)
        {
            if (!sessions.IsCurrent(token) || preblendSuppressed || Phase != SkillAnimationPhase.Loop) return;
            if (events[i].normalizedTime > previous && events[i].normalizedTime <= current)
                SafeAnimationEvents.Invoke(events[i].callback);
        }
    }

    internal void BeginHitMedia(bool continueMedia)
    {
        if (continueMedia) AdoptHitMedia();
        else BeginPhaseMedia(new SkillVfxCueSource(definition.SkillVfxEvents), definition.SkillAudio);
    }

    void AdoptHitMedia()
    {
        timeline.EndAnimationVfxPhase(phaseVfx);
        phaseVfx = hitVfx; hitVfx = default;
        playedPhaseVfx.Clear(); playedPhaseVfx.UnionWith(playedHitVfx); playedHitVfx.Clear();
        // Keep prefix one-shots owned until request exit, but end their loops now.
        phaseAudio?.EndPhase();
    }

    void BeginPhaseMedia(IAnimationVfxCueSource vfx, AnimationAudioTrack audio)
    {
        timeline.EndAnimationVfxPhase(phaseVfx);
        phaseVfx = default;
        playedPhaseVfx.Clear();
        if (vfx != null && vfx.CueCount > 0)
        {
            phaseVfx = timeline.BeginAnimationVfxSession(vfx, trackOneShots: true);
            requestVfx.Add(phaseVfx);
        }
        phaseAudio?.BeginPhase(audio);
    }

    internal void BindPhaseMedia(AnimancerEvent.Sequence events)
    {
        var token = phaseVfx;
        if (token.IsValid) AnimationVfxEventBinder.Bind(events, index =>
        {
            if (playedPhaseVfx.Add(index)) timeline.HandleAnimationVfxCue(token, index);
        });
        (hitAudio ?? phaseAudio)?.Bind(events);
    }

    internal void EndRequestMedia(bool interrupted)
    {
        gameplayEvents = null;
        EndPreblend(true);
        phaseAudio?.End(interrupted);
        hitAudio?.End(interrupted); hitAudio = null;
        hitVfx = default; playedHitVfx.Clear();
        foreach (var token in requestVfx) timeline.EndAnimationVfxSession(token, interrupted);
        requestVfx.Clear();
        phaseVfx = default;
        playedPhaseVfx.Clear();
    }
}
