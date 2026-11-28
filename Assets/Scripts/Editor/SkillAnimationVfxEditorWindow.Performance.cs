#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    static readonly ProfilerMarker StatusMarker = new("RB.Timeline.AuthoringStatus");
    static readonly ProfilerMarker SourceMarker = new("RB.Timeline.Source");
    static readonly ProfilerMarker TracksMarker = new("RB.Timeline.Tracks");
    static readonly ProfilerMarker PreviewMarker = new("RB.Timeline.Preview");
    const double StatusRefreshInterval = .1d;
    const double WindowPreviewRepaintInterval = 1d / 30d;
    const double HitboxDragVfxInterval = 1d / 15d;
    double nextHitboxDragVfxTime;
    bool hitboxDragVfxPending;

    // Display-only cache. Save, source-switch confirmation and Inspector edit
    // guards still read the actual drafts. The deadline also catches scripted
    // changes that do not publish an Undo or hierarchy notification.
    struct AuthoringStatus
    {
        public bool pending, conflict;
        public string label;
    }
    AuthoringStatus authoringStatus;
    bool authoringStatusValid;
    double nextStatusRefresh, nextWindowPreviewRepaint;
    SetAnimationVfxData statusTarget;
    AnimationTimelineDraftSession statusDraft;
    SkillHitboxAuthoringSession statusHitbox;
    DefensiveParryTimelineSession statusParry;
    bool readingTimelineView, readingTimelineGui;
    IAnimationVfxTimelineSource guiSource;
    SetAnimationVfxData guiSourceTarget;
    AnimationTimelineDraftSession guiSourceDraft;
    ScriptableObject guiSourceRoot;
    string guiSourceEntry, guiSourceAllEntry;
    bool guiSourceHitboxMode, guiSourceCutsceneMode;

    readonly struct TimelineReadScope : IDisposable
    {
        readonly SkillAnimationVfxEditorWindow window;
        readonly bool view, gui;
        public TimelineReadScope(SkillAnimationVfxEditorWindow window, bool enabled = true)
        {
            this.window = window; view = window.readingTimelineView; gui = window.readingTimelineGui;
            window.readingTimelineView = window.readingTimelineGui = enabled;
            window.guiSource = null;
        }
        public void Dispose()
        {
            window.readingTimelineView = view; window.readingTimelineGui = gui;
            window.guiSource = null;
        }
    }

    List<AnimationVfxCue> scrubVfxCues;
    float[] scrubVfxTimes;
    AnimationClip scrubVfxClip;
    ScriptableObject scrubVfxSource;
    string scrubVfxEntry;
    SetAnimationVfxData scrubVfxTarget;
    float scrubVfxTime;
    int scrubVfxClipDirty;
    PreviewMotion scrubVfxMotion;
    bool scrubVfxVertical;
    bool scrubVfxNeedsFinal;

    // Invalidating inputs must not cancel the final canonical sample after a drag.
    void ResetScrubVfxReuse() { scrubVfxCues = null; scrubVfxTimes = null; }

    void SampleMainScrubVfx(AnimationClip clip)
    {
        var source = GetSource();
        BuildTimelineEvents(source);
        var times = timelineEvents.Where(e => e.EventName == CombatTimelineEventName.Vfx)
            .Select(e => e.NormalizedTime).ToArray();
        bool valid = authoringTarget.TryGetTimelineVfxDraft(source, out var cues, out _) && cues != null;
        var skill = source?.SourceAsset as SkillDefinition;
        bool vertical = skill != null && (timelineDraft?.Working(skill) ?? skill).PreserveVerticalRootMotion;
        int clipDirty = EditorUtility.GetDirtyCount(clip);
        bool reuse = hitboxMode && hitboxPanel.IsDragging && valid && scrubVfxCues != null &&
            authoringTarget == scrubVfxTarget && source.SourceAsset == scrubVfxSource && source.EntryId == scrubVfxEntry &&
            clip == scrubVfxClip && clipDirty == scrubVfxClipDirty && skillPreviewMotion == scrubVfxMotion &&
            vertical == scrubVfxVertical && normalizedTime >= scrubVfxTime &&
            scrubVfxTimes != null && times.SequenceEqual(scrubVfxTimes) && cues.Count == scrubVfxCues.Count;
        for (int i = 0; reuse && i < cues.Count; i++) reuse = CuesMatch(scrubVfxCues[i], cues[i]);
        // Advance only while continuously dragging forward with unchanged inputs.
        // Release, reverse seeks and changed data get the canonical full sample.
        SampleTimelineVfx(clip, !reuse);
        scrubVfxNeedsFinal = reuse;
        scrubVfxCues = valid ? cues : null; scrubVfxTimes = times;
        scrubVfxTarget = authoringTarget; scrubVfxSource = source?.SourceAsset; scrubVfxEntry = source?.EntryId;
        scrubVfxClip = clip; scrubVfxClipDirty = clipDirty; scrubVfxTime = normalizedTime;
        scrubVfxMotion = skillPreviewMotion; scrubVfxVertical = vertical;
    }

    void InvalidateAuthoringStatus()
    {
        draftVfxLabels.Clear();
        authoringStatusValid = false;
        guiSource = null;
    }

    AuthoringStatus ReadAuthoringStatus()
    {
        double now = EditorApplication.timeSinceStartup;
        if (authoringStatusValid && now < nextStatusRefresh && statusTarget == authoringTarget &&
            statusDraft == timelineDraft && statusHitbox == hitboxSession && statusParry == parrySession)
            return authoringStatus;

        using (StatusMarker.Auto())
        {
            var sections = new List<string>();
            bool conflict = timelineDraft != null && timelineDraft.HasConflict;
            if (conflict) sections.Add("Source conflict");
            if (timelineDraft != null && timelineDraft.IsDirty) sections.Add("Timing");
            if (timelineDraft != null && timelineDraft.root is SkillDefinition zoneOwner &&
                timelineDraft.Working(zoneOwner) is SkillDefinition zoneDraft &&
                !zoneDraft.ActivationZone.Equals(zoneOwner.ActivationZone)) sections.Add("Activation Zone");
            if (HasVfxChanges()) sections.Add("VFX");
            if (hitboxSession != null && hitboxSession.IsDirty) sections.Add("Hitbox");
            if (parrySession != null && parrySession.IsDirty) sections.Add("Parry");
            authoringStatus = new AuthoringStatus
            {
                pending = sections.Count != 0, conflict = conflict,
                label = sections.Count == 0 ? "Saved" : "Unsaved: " + string.Join(" · ", sections)
            };
        }
        statusTarget = authoringTarget; statusDraft = timelineDraft;
        statusHitbox = hitboxSession; statusParry = parrySession;
        nextStatusRefresh = now + StatusRefreshInterval;
        authoringStatusValid = true;
        return authoringStatus;
    }

    void RefreshAuthoringDirtyIndicator() => hasUnsavedChanges = ReadAuthoringStatus().pending;

    void RepaintPreviewViews(double now)
    {
        // Animation, event crossings and particles keep their existing clock.
        // Only the IMGUI transport/labels are limited to 30 redraws per second.
        SceneView.RepaintAll();
        if (now < nextWindowPreviewRepaint &&
            (isPlaying || _scrubSamplePending || SkillVfxAuthoringEntry.HasActivePreviews)) return;
        nextWindowPreviewRepaint = now + WindowPreviewRepaintInterval;
        if (releaseDesigner) releaseDesigner.Repaint();
        Repaint();
    }
}
#endif
