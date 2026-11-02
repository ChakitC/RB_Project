#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] bool previewCameraWithTimeline = true;
    CameraShakePreviewWindow timelineCameraPreview;
    float cameraMainLength, cameraCutsceneLength;
    bool cameraRushLoop;
    internal Rect TimelinePlayButtonRect { get; private set; }

    void RememberTimelinePlayButton()
    {
        if (Event.current.type != EventType.Repaint) return;
        var rect = GUILayoutUtility.GetLastRect();
        TimelinePlayButtonRect = new Rect(GUIUtility.GUIToScreenPoint(rect.position) - position.position, rect.size);
    }

    void DrawTimelineCameraToggle()
    {
        bool enabled = GUILayout.Toggle(previewCameraWithTimeline,
            new GUIContent("Camera", "Show the shoulder camera and preview Hit/VFX shakes when playing the Timeline."),
            EditorStyles.toolbarButton, GUILayout.Width(60));
        if (enabled == previewCameraWithTimeline) return;
        previewCameraWithTimeline = enabled;
        if (!enabled)
        {
            if (timelineCameraPreview) timelineCameraPreview.EndTimeline(this);
        }
        else if (isPlaying) BeginTimelineCameraPreview();
    }

    void BeginTimelineCameraPreview()
    {
        timelineFeedbackSchedule ??= BuildTimelineCameraSchedule();
        if (!previewCameraWithTimeline || !authoringTarget || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var previousFocus = focusedWindow;
        var schedule = timelineFeedbackSchedule;
        if (!timelineCameraPreview) timelineCameraPreview = GetWindow<CameraShakePreviewWindow>(false, "Camera Shake Preview", false);
        timelineCameraPreview.BeginTimeline(this, authoringTarget, schedule);
        timelineCameraPreview.Show();
        if (previousFocus) previousFocus.Focus(); // Keep Space / transport input on the Timeline.
        SyncTimelineCameraPreview();
    }

    void StopTimelineCameraPreview()
    {
        timelineFeedbackSchedule = null;
        if (timelineCameraPreview) timelineCameraPreview.EndTimeline(this);
    }

    void SyncTimelineCameraPreview()
    {
        if (!timelineCameraPreview) return;
        float seconds = TimelineFeedbackSeconds();
        if (!ShowingAllEntries && !_playheadInCutscene && cameraRushLoop && (timelineFeedbackSchedule?.HitLagCount ?? 0) == 0)
            seconds += rushPreviewLoops * cameraMainLength;
        timelineCameraPreview.SampleTimeline(this, seconds, isPlaying);
    }

    TimelineCameraShakeSchedule timelineFeedbackSchedule;
    float TimelineFeedbackSeconds() => ShowingAllEntries ? allSeconds : _playheadInCutscene
            ? _cutsceneNormalizedTime * cameraCutsceneLength
            : cameraCutsceneLength + normalizedTime * cameraMainLength;

    internal TimelineCameraShakeSchedule BuildTimelineCameraSchedule()
    {
        var schedule = new TimelineCameraShakeSchedule();
        var source = GetSource();
        cameraMainLength = GetClip(source)?.length ?? 0;
        cameraCutsceneLength = GetCutsceneClip(source) != null && authoringTarget?.CutscenePreviewAnimator != null
            ? GetCutsceneClip(source).length : 0;
        cameraRushLoop = source?.EntryId == SkillTargetRushSettings.LoopEntry;
        if (ShowingAllEntries)
        {
            foreach (var segment in AllSequence().Segments)
                AddTimelineCameraSource(schedule, segment.Source, segment.MarkerTime, segment.Start, segment.End);
        }
        else
        {
            if (cameraCutsceneLength > 0)
            {
                var cutscene = timelineDraft?.Source();
                if (cutscene is IAnimationVfxTimelineMultiMode modes)
                {
                    modes.SetMode(true);
                    AddTimelineCameraSource(schedule, cutscene, n => n * cameraCutsceneLength, 0, 1);
                }
            }
            AddTimelineCameraSource(schedule, source, n => cameraCutsceneLength + n * cameraMainLength, 0, 1);
        }
        return schedule;
    }

    void AddTimelineCameraSource(TimelineCameraShakeSchedule schedule, IAnimationVfxTimelineSource source,
        Func<float, float> seconds, float start, float end)
    {
        var events = source?.Transition?.SerializedEvents;
        if (events?.Names == null || events.NormalizedTimes == null) return;
        bool InRange(float n) => float.IsFinite(n) && n >= start && n <= end;
        var vfxTimes = new List<float>();
        for (int i = 0; i < events.Names.Length && i < events.NormalizedTimes.Length - 1; i++)
            if (events.Names[i]?.name == "Vfx") vfxTimes.Add(events.NormalizedTimes[i]);
        if (authoringTarget.TryGetTimelineVfxDraft(source, out var draftCues, out _))
        {
            IEnumerable<IAnimationVfxCue> cues = draftCues != null ? draftCues :
                Enumerable.Range(0, source.CueCount).Select(source.GetCue);
            foreach (var cue in cues)
            {
                if (cue == null || !cue.Prefab || cue.Action == AnimationVfxAction.StopLoop || cue.CameraShakeDisabled ||
                    cue.CueIndex < 0 || cue.CueIndex >= vfxTimes.Count || !InRange(vfxTimes[cue.CueIndex])) continue;
                schedule.Add(seconds(vfxTimes[cue.CueIndex]), cue.CameraShakeStrength, cue.CameraShakeDuration,
                    cue.CameraShakeFrequency, cue.CameraShakeStrengthMode, cue.CameraShakeStrengthCurve);
            }
        }
        if (source.SourceAsset is not SkillDefinition skill || IsRushPrefix(source) || source.EntryId == "cutscene") return;
        // The active Hitbox draft owns unsaved Hit timing/settings, independent of selected/visible payload.
        if (hitboxSession != null && hitboxSession.skill == skill)
        {
            foreach (var payload in hitboxSession.payloads)
                for (int i = 0; i < payload.steps.Count && i < payload.startIds.Count; i++)
                {
                    var marker = hitboxSession.markers.Find(m => m.id == payload.startIds[i]);
                    if (marker != null && InRange(marker.time)) AddHit(payload.steps[i], marker.time);
                }
        }
        else
        {
            foreach (var payload in SkillHitboxAuthoringSession.FindPayloads(skill.payload))
            {
                var times = Enumerable.Range(0, Mathf.Min(events.Names.Length, events.NormalizedTimes.Length - 1))
                    .Where(i => events.Names[i]?.name == payload.HitboxStartEventName.ToString())
                    .Select(i => events.NormalizedTimes[i]).OrderBy(n => n).ToArray();
                for (int i = 0; i < times.Length && i < payload.Steps.Count; i++)
                    if (InRange(times[i])) AddHit(payload.Steps[i], times[i]);
            }
        }
        void AddHit(PrefabHitboxSkillPayloadDef.HitboxStep step, float normalized)
        {
            schedule.AddHitLag(seconds(normalized), step);
            if (step == null || !step.CameraShakeEnabled) return;
            schedule.Add(seconds(normalized), step.CameraShakeStrength, step.CameraShakeDuration,
                step.CameraShakeFrequency, step.CameraShakeStrengthMode, step.CameraShakeStrengthCurve);
        }
    }
}
#endif
