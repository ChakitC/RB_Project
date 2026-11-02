#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;

// Presentation-only concatenation. Entry identities and normalized marker times stay unchanged.
internal sealed class TargetRushTimelineSequence
{
    internal sealed class Segment
    {
        public string Id, Label;
        public IAnimationVfxTimelineSource Source;
        public float Offset, Duration, Start, End, Speed;
        public int Cycles;
        public AnimationClip Clip => Source.Transition.Clip;
        public float Finish => Offset + Duration;
        public float MarkerTime(float normalized) => Offset + (normalized - Start) * Clip.length / Speed;
        public float MediaTime(float seconds) => Start + Mathf.Clamp(seconds - Offset, 0, Duration) * Speed / Clip.length;
        public float PoseTime(float seconds)
        {
            float time = MediaTime(seconds);
            if (Cycles > 1 && seconds < Finish) return Start + Mathf.Repeat(time - Start, End - Start);
            return Mathf.Min(End, time);
        }
    }

    public readonly List<Segment> Segments = new();
    public float Duration { get; private set; }
    public bool IsValid => Segments.Count == 3 && Duration > 0f;

    public static TargetRushTimelineSequence Create(Func<string, IAnimationVfxTimelineSource> resolve, int loopCycles)
    {
        var sequence = new TargetRushTimelineSequence();
        string[] ids = { SkillTargetRushSettings.StartEntry, SkillTargetRushSettings.LoopEntry, "main" };
        string[] labels = { "Start", "Loop", "Hit" };
        for (int i = 0; i < ids.Length; i++)
        {
            var source = resolve(ids[i]);
            var transition = source?.Transition;
            if (!SkillTargetRushSettings.ValidClip(transition)) return sequence;
            float start = float.IsFinite(transition.NormalizedStartTime) ? Mathf.Clamp01(transition.NormalizedStartTime) : 0;
            float end = i == 1 || !float.IsFinite(transition.Events.NormalizedEndTime) ? 1 : Mathf.Clamp01(transition.Events.NormalizedEndTime);
            if (end <= start) return sequence;
            int cycles = i == 1 ? Mathf.Clamp(loopCycles, 1, 8) : 1;
            var segment = new Segment
            {
                Id = ids[i], Label = labels[i], Source = source, Offset = sequence.Duration,
                Start = start, End = end, Speed = transition.Speed, Cycles = cycles,
                Duration = (end - start) * transition.Clip.length / transition.Speed * cycles
            };
            sequence.Segments.Add(segment);
            sequence.Duration += segment.Duration;
        }
        return sequence;
    }

    public Segment At(float seconds)
    {
        if (!IsValid) return null;
        for (int i = 0; i < Segments.Count - 1; i++)
            if (seconds < Segments[i].Finish) return Segments[i];
        return Segments[Segments.Count - 1];
    }
}
#endif
