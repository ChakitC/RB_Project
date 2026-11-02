using System.Collections.Generic;
using Animancer;
using UnityEngine;

/// <summary>Request-owned audio handles. Phase changes stop loops; cancellation also stops one-shots.</summary>
public sealed class AnimationAudioSession
{
    readonly Transform caster;
    readonly AudioService service;
    readonly List<AudioHandle> oneShots = new();
    readonly Dictionary<string, AudioHandle> loops = new();
    readonly HashSet<int> played = new();
    AnimationAudioTrack track;

    public AnimationAudioSession(Transform caster, AudioService service = null)
    { this.caster = caster; this.service = service; }

    public void BeginPhase(AnimationAudioTrack next)
    {
        EndPhase();
        track = next;
        played.Clear();
    }

    public void Bind(AnimancerEvent.Sequence events)
    {
        if (track?.cues == null) return;
        for (int i = 0; i < track.cues.Count; i++)
        {
            int index = i;
            var cue = track.cues[i];
            if (cue != null) events.Add(cue.normalizedTime, () => Play(index));
        }
    }

    public void Sample(float previous, float current)
    {
        if (track?.cues == null) return;
        // Editor preview uses the same cue ordering as runtime, including coincident stop/start.
        var order = new List<int>();
        for (int i = 0; i < track.cues.Count; i++)
            if (track.cues[i] != null && track.cues[i].normalizedTime > previous && track.cues[i].normalizedTime <= current)
                order.Add(i);
        order.Sort((a, b) => { int c = track.cues[a].normalizedTime.CompareTo(track.cues[b].normalizedTime); return c != 0 ? c : a.CompareTo(b); });
        foreach (int index in order) Play(index);
    }

    void Play(int index)
    {
        if (caster == null || track?.cues == null || index >= track.cues.Count || !played.Add(index)) return;
        var cue = track.cues[index];
        string key = cue.loopKey?.Trim();
        if (cue.action != AnimationAudioCue.Action.OneShot && !string.IsNullOrEmpty(key) && loops.Remove(key, out var old)) old.Stop();
        if (cue.action == AnimationAudioCue.Action.StopLoop || cue.cue == null) return;
        var request = AudioPlaybackRequest.Create(cue.cue);
        request.worldPosition = caster.position;
        request.hasWorldPosition = true;
        request.followTarget = cue.followCaster ? caster : null;
        request.forceFollowTarget = cue.followCaster;
        request.volumeMultiplier = cue.volume;
        request.pitchMultiplier = cue.pitch;
        request.overrideLoop = true;
        request.loop = cue.action == AnimationAudioCue.Action.StartLoop;
        var handle = (service != null ? service : AudioService.Instance).Play(request);
        if (request.loop && !string.IsNullOrEmpty(key)) loops[key] = handle;
        else oneShots.Add(handle);
    }

    public void EndPhase()
    {
        foreach (var handle in loops.Values) handle.Stop();
        loops.Clear();
        track = null;
    }

    public void End(bool interrupted)
    {
        EndPhase();
        if (interrupted) foreach (var handle in oneShots) handle.Stop();
        oneShots.Clear();
        played.Clear();
    }
}
