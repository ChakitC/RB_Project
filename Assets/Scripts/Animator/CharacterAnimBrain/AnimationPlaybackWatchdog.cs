using UnityEngine;

/// <summary>A bounded playback budget measured in the same clamped delta as animation.</summary>
internal sealed class AnimationPlaybackWatchdog
{
    float remaining = float.PositiveInfinity;
    int lastFrame = -1;

    internal void Start(float duration)
    {
        remaining = Mathf.Max(.01f, duration);
        lastFrame = Time.frameCount;
    }

    internal void Stop() => remaining = float.PositiveInfinity;

    internal bool HasExpired(float animationDeltaTime)
    {
        if (lastFrame == Time.frameCount) return false;
        lastFrame = Time.frameCount;
        if (animationDeltaTime <= 0f || GlobalTimeScaleManager.IsCurrentlyPaused) return false;

        // Update/BT ticks can precede the Animator's evaluation. Only expire a budget
        // exhausted on an earlier frame, after that evaluation could deliver its events.
        // Start also excludes elapsed time from before the request existed in its first frame.
        if (remaining <= 0f) return true;
        remaining -= animationDeltaTime;
        return false;
    }
}
