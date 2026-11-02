#if UNITY_EDITOR
using UnityEditor;

public sealed partial class SkillAnimationVfxEditorWindow
{
    // A source change is not a local edit. Refresh clean working copies without
    // rebuilding scene VFX or recording Undo, so Inspector typing and Redo stay usable.
    bool RefreshCleanTimelineSource()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || authoringTarget == null ||
            timelineDraft == null || timelineDraft.root == null ||
            !(readingTimelineView ? ReadAuthoringStatus().conflict : timelineDraft.HasConflict) ||
            timelineDraft.IsDirty || hitboxSession?.IsDirty == true || parrySession?.IsDirty == true ||
            timelineDraft.root != authoringTarget.TimelineSourceAsset)
            return false;

        var refreshed = AnimationTimelineDraftSession.Create(timelineDraft.root, timelineDraft.entry);
        try
        {
            foreach (var source in DraftSources())
            {
                if (source == null || !authoringTarget.TryGetTimelineVfxDraft(source, out var cues, out _) ||
                    CuesDiffer(source, cues)) return false;
                var current = refreshed.Source(source.EntryId);
                if (current == null || current.EntryId != source.EntryId || current.SourceAsset != source.SourceAsset)
                    return false;
                // Loaded VFX must still describe the new source. Replacing/reordering
                // their data needs explicit resolution, rather than overwriting scene edits.
                if (cues != null && (current.MarkerCount != source.MarkerCount || CuesDiffer(current, cues)))
                    return false;
            }

            StopPreview(false);
            var previous = timelineDraft;
            timelineDraft = refreshed;
            refreshed = null;
            DestroyImmediate(previous);
            if (hitboxSession != null)
            {
                hitboxSession.Reload();
                hitboxPanel.RestoreWorkspace(hitboxSession);
                hitboxValidationDirty = true;
            }
            if (parrySession != null) parrySession.Reload();
            selectedEventId = null; selectedEventIndex = -1;
            selectedAudioCue = -1; selectedLaneIndex = -1;
            timelineSaveError = null;
            hitboxIssues.Clear();
            UpdateAuthoringDirtyState();
            Repaint();
            return true;
        }
        finally { if (refreshed != null) DestroyImmediate(refreshed); }
    }
}
#endif
