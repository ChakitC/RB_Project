using System;
using UnityEngine;

[Serializable]
public sealed class AnimationAudioCue
{
    public enum Action { OneShot, StartLoop, StopLoop }
    [Range(0f, .999f)] public float normalizedTime;
    public Action action;
    public AudioCue cue;
    public string loopKey;
    public bool followCaster = true;
    [Min(.01f)] public float volume = 1f;
    [Min(.01f)] public float pitch = 1f;
}
