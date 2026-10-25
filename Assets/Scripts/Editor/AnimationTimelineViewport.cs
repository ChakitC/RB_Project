#if UNITY_EDITOR
using System;
using UnityEngine;

[Serializable]
public sealed class AnimationTimelineViewport
{
    public float start;
    public float zoom = 1;
    public bool snap = true;
    public bool frames;
    public float Span => 1f / Mathf.Clamp(zoom, 1, 64);
    public float ToPixel(Rect rect, float time) => rect.x + (time - start) / Span * rect.width;
    public float ToTime(Rect rect, float x) => Mathf.Clamp01(start + (x - rect.x) / Mathf.Max(1, rect.width) * Span);
    public Rect Content(Rect rect) => new Rect(rect.x - start * rect.width / Span, rect.y, rect.width / Span, rect.height);
    public void SetZoom(float value, float anchor)
    {
        float fraction = (anchor - start) / Span;
        zoom = Mathf.Clamp(value, 1, 64);
        start = Mathf.Clamp(anchor - fraction * Span, 0, 1 - Span);
    }
    public void Fit() { start = 0; zoom = 1; }
    public static float TickStep(float visibleSeconds, float pixels, float frameRate = 0)
    {
        float scale = frameRate > 0 ? frameRate : 1;
        float target = Mathf.Max(frameRate > 0 ? 1 : .000001f, visibleSeconds * scale * 70 / Mathf.Max(70, pixels));
        float power = Mathf.Pow(10, Mathf.Floor(Mathf.Log10(target)));
        float units = target / power;
        return (units <= 1 ? 1 : units <= 2 ? 2 : units <= 5 ? 5 : 10) * power / scale;
    }
    public static bool HasFrames(AnimationClip clip) => clip != null && clip.length > 0 && clip.frameRate > 0 && float.IsFinite(clip.frameRate);
    public static float Snap(float normalized, AnimationClip clip, bool enabled, float maximum = 1)
    {
        if (!float.IsFinite(normalized)) return 0;
        if (!enabled || !HasFrames(clip)) return Mathf.Clamp(normalized, 0, maximum);
        float count = clip.length * clip.frameRate;
        return Mathf.Clamp(Mathf.Round(normalized * count), 0, Mathf.Floor(maximum * count + .00001f)) / count;
    }
}
#endif
