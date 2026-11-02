using System;
using System.Collections.Generic;

[Serializable]
public sealed class AnimationAudioTrack
{
    public List<AnimationAudioCue> cues = new();

    public void CollectValidationIssues(List<string> issues)
    {
        if (cues == null) return;
        for (int i = 0; i < cues.Count; i++)
        {
            var cue = cues[i];
            if (cue == null || !float.IsFinite(cue.normalizedTime) || cue.normalizedTime < 0f || cue.normalizedTime >= 1f ||
                !Enum.IsDefined(typeof(AnimationAudioCue.Action), cue.action) ||
                (cue.action != AnimationAudioCue.Action.StopLoop && (cue.cue == null || !cue.cue.HasAnyClip)) ||
                (cue.action != AnimationAudioCue.Action.OneShot && string.IsNullOrWhiteSpace(cue.loopKey)) ||
                !float.IsFinite(cue.volume) || cue.volume <= 0f || !float.IsFinite(cue.pitch) || cue.pitch <= 0f)
                issues.Add($"Audio cue {i + 1} needs a valid time, AudioCue, positive volume/pitch and a key for loop actions.");
        }
    }
}
