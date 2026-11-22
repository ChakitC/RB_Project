using System;
using Animancer;
using UnityEngine;
using PlaybackKind = CharacterAnimBrain.PlaybackKind;
using PlaybackPhase = CharacterAnimBrain.PlaybackPhase;

// One actor's Chain channel drives skill, warp and cinematic clips with the same beat clock.
internal sealed class ChainPlayback
{
    readonly AnimationPlayback playback;
    readonly PlaybackSessionCoordinator sessions;
    readonly AnimationTimelineBinding timeline;
    readonly AnimationPlaybackWatchdog watchdog = new();
    readonly Action<PlaybackKind, PlaybackPhase, int> emit;
    readonly UnityEngine.Object actor;
    CutsceneDef cutscene;

    PlaybackChannel Channel => sessions.Chain;
    AnimancerState State => playback.State;
    internal ClipTransition Clip { get; private set; }
    internal bool UsesRootMotion { get; private set; }
    internal bool CanExit { get; private set; } = true;

    internal ChainPlayback(AnimationPlayback playback, PlaybackSessionCoordinator sessions,
        AnimationTimelineBinding timeline, Action<PlaybackKind, PlaybackPhase, int> emit, UnityEngine.Object actor)
    {
        this.playback = playback;
        this.sessions = sessions;
        this.timeline = timeline;
        this.emit = emit;
        this.actor = actor;
    }

    internal void Arm(int requestId, PlaybackKind kind, ClipTransition clip, SkillDefinition definition,
        CutsceneDef cutscene, float castPoint, bool requestAdvance, float advancePoint,
        bool usesRootMotion, bool planar)
    {
        var request = Channel.Request;
        Channel.Kind = kind;
        Clip = clip;
        this.cutscene = cutscene;
        UsesRootMotion = usesRootMotion;
        CanExit = false;
        request.Definition = definition;
        request.Begin(requestId, castPoint);
        if (requestAdvance) request.RequestAdvanceMoment(advancePoint);
        request.UsesPlanarRootMotion = usesRootMotion && planar;
        request.IgnoresCharacterCollisionDuringRootMotion = usesRootMotion && kind == PlaybackKind.ChainSkill &&
            (definition == null || definition.IgnoreCharacterCollisionDuringRootMotion);
        request.TimelineEventNames.Clear();
        if (kind == PlaybackKind.ChainSkill)
        {
            definition?.CollectTimelineEventNames(request.TimelineEventNames);
            timeline.EnsureSkillVfxPresenter(definition);
        }
    }

    internal void AllowExit() => CanExit = true;

    internal void Start(float watchdogGrace, Action onEnd, Action<CombatTimelineEventName> onMarker, Action<int> onVfx)
    {
        var clip = Clip;
        emit(Channel.Kind, PlaybackPhase.Started, Channel.RequestId);
        playback.Play(new AnimationPlaybackOptions
        {
            Transition = clip,
            NormalizedStart = 0f,
            Channel = Channel,
            InvokeAuthoredEnd = true,
        }, events => BindTimeline(events, onMarker, onVfx), onEnd);
        watchdog.Start(WatchdogDuration(State) + watchdogGrace);
    }

    void BindTimeline(AnimancerEvent.Sequence events, Action<CombatTimelineEventName> onMarker, Action<int> onVfx)
    {
        if (Channel.Kind == PlaybackKind.ChainCutscene)
        {
            if (events == null || cutscene?.cutsceneVfxEvents == null || cutscene.cutsceneVfxEvents.Count == 0)
                return;

            int count = AnimationVfxEventBinder.Bind(events, timeline.Guard(Channel, onVfx),
                invokeStartEventsImmediately: true);
            if (count == 0)
            {
                string name = Clip?.Clip != null ? Clip.Clip.name : "<none>";
                Debug.LogWarning($"[CharacterAnimBrain] Chain cutscene clip '{name}' has VFX data but no 'Vfx' timeline event.", actor);
            }
            return;
        }

        if (Channel.Kind != PlaybackKind.ChainSkill) return;
        timeline.BindTimelineEventCallbacks(events, Channel.Request.TimelineEventNames, Clip,
            timeline.Guard(Channel, onMarker), warnMissing: true);
        timeline.BindVfxTimelineEventCallbacks(events, Channel.Request.Definition, Clip, timeline.Guard(Channel, onVfx));
    }

    // True only when the watchdog asks the locomotion FSM to leave this request.
    internal bool Tick(float deltaTime, out bool completed)
    {
        completed = false;
        var state = State;
        if (state == null) return false;

        var token = sessions.Capture(Channel);
        var request = Channel.Request;
        if (request.RequestId > 0)
        {
            if (state.NormalizedTime >= request.CastPointNormalized && request.TryReleaseCast())
            {
                emit(Channel.Kind, PlaybackPhase.CastMoment, token.RequestId);
                if (!sessions.IsCurrent(token)) return false;
            }
            if (state.NormalizedTime >= request.AdvancePointNormalized && request.TryReleaseAdvance())
                emit(Channel.Kind, PlaybackPhase.AdvanceMoment, token.RequestId);
        }
        if (!sessions.IsCurrent(token) || !watchdog.HasExpired(deltaTime)) return false;

        watchdog.Stop();
        completed = request.Released;
        Debug.LogWarning($"[CharacterAnimBrain] Chain playback watchdog forced {(completed ? "completion" : "interruption")} " +
            $"for request {request.RequestId} on '{actor.name}'.", actor);
        return sessions.IsCurrent(token);
    }

    static float WatchdogDuration(AnimancerState state)
    {
        if (state == null) return .01f;
        float speed = Mathf.Abs(state.Speed);
        if (speed < .0001f) speed = 1f;
        return Mathf.Max(.01f, state.Length / speed);
    }

    internal void StopClip()
    {
        watchdog.Stop();
        playback.Stop();
    }

    internal void Close(bool completed)
    {
        sessions.Close(Channel, Channel.Kind, completed, true, true, false, ClearRequest, emit);
    }

    internal void ClearRequest()
    {
        timeline.EndSkillVfxSession(Channel);
        Channel.Clear();
        Clip = null;
        cutscene = null;
        UsesRootMotion = false;
        CanExit = true;
    }

    internal bool TryGetNormalizedTime(out float time)
    {
        var state = State;
        time = state != null ? state.NormalizedTime : 0f;
        return state != null;
    }

    internal bool TryGetPlaybackTiming(out float remaining, out float duration)
    {
        remaining = duration = 0f;
        var state = State;
        if (state == null || !state.IsPlaying) return false;
        float speed = Mathf.Abs(state.Speed);
        if (speed < .0001f) return false;
        remaining = state.RemainingDuration;
        duration = state.Length / speed;
        return float.IsFinite(remaining) && float.IsFinite(duration);
    }
}
