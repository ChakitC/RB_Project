#if UNITY_EDITOR
using UnityEngine;

public sealed partial class CameraShakePreviewWindow
{
    SkillAnimationVfxEditorWindow timelineOwner;
    TimelineCameraShakeSchedule timelineSchedule;
    float timelineSeconds;
    bool timelinePlaying;
    internal bool IsTimelinePreview => timelineOwner != null;

    internal void BeginTimeline(SkillAnimationVfxEditorWindow owner, SetAnimationVfxData target, TimelineCameraShakeSchedule schedule)
    {
        Stop();
        settingsOwner = null; // Timeline playback has no single selected shake to replay independently.
        bool changedTarget = shoulderAuthoring != target;
        BindShoulderTarget(target);
        if ((!previewCamera || changedTarget) && !UseShoulderView(true)) return;
        timelineOwner = owner; timelineSchedule = schedule; timelineSeconds = 0; timelinePlaying = true;
        message = null;
    }

    internal void SampleTimeline(SkillAnimationVfxEditorWindow owner, float seconds, bool playing)
    {
        if (!owner || timelineOwner != owner) return;
        timelineSeconds = seconds; timelinePlaying = playing;
        ApplyTimelinePose(); Repaint();
    }

    internal void EndTimeline(SkillAnimationVfxEditorWindow owner)
    {
        if (timelineOwner == owner) Stop();
    }

    void ApplyTimelinePose()
    {
        ApplyBasePose();
        if (previewCamera && timelineSchedule != null)
            previewCamera.transform.position = basePosition + baseRotation * (timelineSchedule.HitLagCount > 0
                ? timelineSchedule.SamplePlayback() : timelineSchedule.Sample(timelineSeconds));
    }

    void ClearTimelinePreview()
    {
        timelineOwner = null; timelineSchedule = null; timelinePlaying = false;
    }
}
#endif
