#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// Absolute preview time makes overlap, pause, skipped frames and replay deterministic.
internal sealed class TimelineCameraShakeSchedule
{
    readonly List<(float start, ISignalSource6D signal)> shakes = new();
    internal int Count => shakes.Count;
    readonly List<(float start, float duration, float scale, AnimationCurve curve)> lags = new();
    readonly Dictionary<int, float> shakeStarts = new(), lagStarts = new();
    float animationSeconds = float.NaN, realSeconds;
    internal int HitLagCount => lags.Count;

    internal void AddHitLag(float start, PrefabHitboxSkillPayloadDef.HitboxStep step)
    {
        if (step == null || !step.HitLagEnabled) return;
        var curve = step.HitLagCurve;
        lags.Add((start, step.HitLagDuration, step.HitLagTimeScale, curve == null ? null :
            new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode }));
    }

    // Animation advances at the hit-lag scale; impulse age always advances by the
    // full preview delta. No Editor Time.timeScale or runtime singleton is touched.
    internal float Advance(float from, float delta)
    {
        if (!float.IsFinite(animationSeconds) || Mathf.Abs(from - animationSeconds) > .002f)
        {
            animationSeconds = realSeconds = from;
            shakeStarts.Clear(); lagStarts.Clear();
            for (int i = 0; i < shakes.Count; i++)
                if (shakes[i].start < from) shakeStarts[i] = shakes[i].start;
            for (int i = 0; i < lags.Count; i++)
                if (lags[i].start < from) lagStarts[i] = float.NegativeInfinity;
        }
        float remaining = Mathf.Max(0, delta);
        while (remaining > .000001f)
        {
            for (int i = 0; i < shakes.Count; i++)
                if (!shakeStarts.ContainsKey(i) && shakes[i].start <= animationSeconds + .000001f) shakeStarts[i] = realSeconds;
            for (int i = 0; i < lags.Count; i++)
                if (!lagStarts.ContainsKey(i) && lags[i].start <= animationSeconds + .000001f) lagStarts[i] = realSeconds;
            float scale = 1;
            foreach (var active in lagStarts)
            {
                var lag = lags[active.Key]; float elapsed = realSeconds - active.Value;
                if (elapsed >= lag.duration) continue;
                float blend = lag.curve == null ? 1 : Mathf.Clamp01(lag.curve.Evaluate(elapsed / lag.duration));
                scale = Mathf.Min(scale, Mathf.Lerp(1, lag.scale, blend));
            }
            float dt = Mathf.Min(remaining, 1f / 240f);
            for (int i = 0; i < lags.Count; i++)
                if (!lagStarts.ContainsKey(i)) dt = Mathf.Min(dt, (lags[i].start - animationSeconds) / scale);
            for (int i = 0; i < shakes.Count; i++)
                if (!shakeStarts.ContainsKey(i)) dt = Mathf.Min(dt, (shakes[i].start - animationSeconds) / scale);
            dt = Mathf.Max(.000001f, dt);
            animationSeconds += dt * scale; realSeconds += dt; remaining -= dt;
        }
        return animationSeconds - from;
    }

    internal Vector3 SamplePlayback()
    {
        var result = Vector3.zero;
        foreach (var active in shakeStarts)
        {
            var signal = shakes[active.Key].signal;
            float elapsed = realSeconds - active.Value;
            if (elapsed < 0 || elapsed >= signal.SignalDuration) continue;
            signal.GetSignal(elapsed, out var position, out _); result += position;
        }
        return result;
    }

    internal void Add(float start, float strength, float duration, float frequency,
        CameraShakeStrengthMode mode, AnimationCurve curve)
    {
        if (!float.IsFinite(start) || start < 0 || !float.IsFinite(strength) || strength <= 0) return;
        shakes.Add((start, CameraShakePreviewWindow.CreateSignal(strength, duration, frequency, mode, curve)));
    }

    internal Vector3 Sample(float seconds)
    {
        var offset = Vector3.zero;
        foreach (var shake in shakes)
        {
            float elapsed = seconds - shake.start;
            if (elapsed < 0 || elapsed >= shake.signal.SignalDuration) continue;
            shake.signal.GetSignal(elapsed, out var position, out _);
            offset += position;
        }
        return offset;
    }
}
#endif
