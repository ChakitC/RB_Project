#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] AnimationTimelineDraftSession timelineDraft;
    [SerializeField] string selectedEventId;
    [SerializeField] bool selectedEventCutscene;
    [SerializeField] int selectedLaneIndex = -1;
    string timelineSaveError;

    void SetPreserveVerticalRootMotion(IAnimationVfxTimelineSource source, bool preserve)
    {
        if (timelineDraft == null || source?.SourceAsset is not SkillDefinition skill) return;
        var working = timelineDraft.Working(skill);
        if (working == null || working.PreserveVerticalRootMotion == preserve) return;
        timelineDraft.Record(source, "Change Skill Vertical Root Motion");
        using var serialized = new SerializedObject(working);
        serialized.FindProperty("preserveVerticalRootMotion").boolValue = preserve;
        serialized.ApplyModifiedProperties();
        RequestScrubSample(_playheadInCutscene);
        UpdateAuthoringDirtyState();
    }

    void EnsureTimelineDraft()
    {
        if (authoringTarget == null || authoringTarget.TimelineSourceAsset == null) return;
        RefreshCleanTimelineSource();
        if (timelineDraft != null && (timelineDraft.root != authoringTarget.TimelineSourceAsset || timelineDraft.entry != authoringTarget.TimelineEntryId))
            ReleaseTimelineDraft();
        if (timelineDraft == null)
        {
            authoringTarget.BindExistingVfxSlotOwners();
            timelineDraft = AnimationTimelineDraftSession.Create(authoringTarget.TimelineSourceAsset, authoringTarget.TimelineEntryId);
            if (authoringTarget.TimelineSourceAsset is SkillDefinition skill && skill.IsCutsceneSkill)
                _cutsceneModeActive = authoringTarget.TimelineEntryId == "cutscene";
        }
        authoringTarget.TimelineDraftResolver = ResolveAuthoringDraft;
        authoringTarget.TimelineSourceChangeGuard = GuardTimelineSourceChange;
        authoringTarget.TimelineSaveRequested = () => SaveAllWithDialog();
        authoringTarget.TimelineRevertRequested = RevertCurrentVfx;
    }
    bool GuardTimelineSourceChange(ScriptableObject next, string entry)
    {
        if (TrySwitchTimelineMode(next, entry)) return false; // Already applied without rebuilding the draft hierarchy.
        if (timelineDraft == null || (timelineDraft.root == next && timelineDraft.entry == entry)) return true;
        // Odin callbacks arrive after assigning the selector; restore the old binding
        // while resolving its draft, before any hierarchy rebuild can discard effects.
        authoringTarget.RestoreTimelineSelectionWithoutRebuild(timelineDraft.root, timelineDraft.entry);
        if (!ConfirmHitboxDraft()) return false;
        StopPreview(true); ReleaseHitboxSession(); ReleaseTimelineDraft(); return true;
    }
    bool TrySwitchTimelineMode(ScriptableObject asset, string entry)
    {
        if (timelineDraft != null && asset == timelineDraft.root && asset is SkillDefinition rush && rush.UsesTargetRush &&
            AnimationVfxTimelineSourceFactory.GetEntries(asset).Exists(e => e.Id == entry))
        {
            StopPreview(true);
            timelineDraft.entry = entry;
            if (hitboxSourceAsset == asset) hitboxSourceEntry = entry;
            if (parrySourceAsset == asset) parrySourceEntry = entry;
            authoringTarget.RestoreTimelineSelectionWithoutRebuild(asset, entry);
            selectedEventId = null; selectedLaneIndex = -1; selectedAudioCue = -1;
            loopPlayback = entry == SkillTargetRushSettings.LoopEntry;
            Repaint(); return true;
        }
        if (timelineDraft == null || asset != timelineDraft.root || asset is not SkillDefinition skill || !skill.IsCutsceneSkill ||
            (entry != "main" && entry != "cutscene") || (timelineDraft.entry != "main" && timelineDraft.entry != "cutscene")) return false;
        StopPreview(true);
        timelineDraft.entry = entry; _cutsceneModeActive = entry == "cutscene";
        if (hitboxSourceAsset == asset) hitboxSourceEntry = entry;
        if (parrySourceAsset == asset) parrySourceEntry = entry;
        authoringTarget.RestoreTimelineSelectionWithoutRebuild(asset, entry);
        selectedEventId = null; selectedLaneIndex = -1; selectedEventCutscene = false;
        Repaint(); return true;
    }

    IAnimationVfxTimelineSource ResolveAuthoringDraft(ScriptableObject asset, string entry)
    {
        if (timelineDraft != null && timelineDraft.root == asset && asset is SkillDefinition rush && rush.UsesTargetRush)
            return timelineDraft.Source(entry);
        if (timelineDraft == null || timelineDraft.root != asset || timelineDraft.entry != entry) return null;
        var source = timelineDraft.Source();
        if (source is IAnimationVfxTimelineMultiMode mode)
            mode.SetMode(authoringTarget.ActiveAuthoringEntryId == "cutscene");
        return source;
    }
    void ReleaseTimelineDraft()
    {
        ClearProjectileVfx();
        if (launchPreviewTimeline != null) CleanupParryPositionPreview();
        InvalidateAuthoringStatus();
        if (authoringTarget != null)
        {
            authoringTarget.TimelineDraftResolver = null;
            authoringTarget.TimelineSourceChangeGuard = null;
            authoringTarget.TimelineSaveRequested = null;
            authoringTarget.TimelineRevertRequested = null;
        }
        if (timelineDraft != null) DestroyImmediate(timelineDraft);
        timelineDraft = null;
    }
    void EnsureTimelineHitboxSession(IAnimationVfxTimelineSource source)
    {
        if (IsRushPrefix(source)) return;
        if (source?.SourceAsset is not SkillDefinition skill || hitboxSession != null ||
            SkillHitboxAuthoringSession.FindPayloads(skill.payload).Count == 0) return;
        hitboxSession = SkillHitboxAuthoringSession.Create(skill);
        hitboxSourceAsset = authoringTarget.TimelineSourceAsset;
        hitboxSourceEntry = authoringTarget.TimelineEntryId;
    }
    IEnumerable<IAnimationVfxTimelineSource> DraftSources()
    {
        if (timelineDraft == null) yield break;
        if (timelineDraft.Working(timelineDraft.root) is SkillDefinition rush && rush.UsesTargetRush)
        {
            foreach (var entry in AnimationVfxTimelineSourceFactory.GetEntries(rush)) yield return timelineDraft.Source(entry.Id);
            yield break;
        }
        var main = timelineDraft.Source();
        if (main == null) yield break;
        yield return main;
        if (main is IAnimationVfxTimelineMultiMode)
        {
            var secondary = timelineDraft.Source();
            ((IAnimationVfxTimelineMultiMode)secondary).SetMode(true);
            yield return secondary;
        }
    }
    string PendingSections() => ReadAuthoringStatus().label;
    void RevertCurrentVfx()
    {
        var source = SelectedSource();
        if (source == null) return;
        if (!EditorUtility.DisplayDialog("Revert VFX Changes", "Discard VFX markers and effects for " + source.DisplayName + "? Timing on other tracks, Hitbox and Parry drafts are kept.", "Revert VFX", "Cancel")) return;
        StopPreview(true);
        timelineDraft.RevertVfx(source);
        authoringTarget.LoadTimelineVfxData(source);
        selectedEventId = null; selectedEventIndex = -1;
        UpdateAuthoringDirtyState(); Repaint();
    }
    IAnimationVfxTimelineSource SelectedSource()
    {
        if (ShowingAllEntries) return AllSelectedSegment()?.Source;
        var source = GetSource();
        if (selectedEventCutscene && source is IAnimationVfxTimelineMultiMode mode) mode.SetMode(true);
        return source;
    }
    void HandleTimelineEditKeys()
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown || focusedWindow != this || EditorGUIUtility.editingTextField ||
            EditorApplication.isPlayingOrWillChangePlaymode || GUIUtility.hotControl != 0) return;
        if (ShowingAllEntries)
        {
            if (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow)
            { StepAllPreview(e.keyCode == KeyCode.LeftArrow ? -1 : 1); e.Use(); }
            if (e.keyCode != KeyCode.Delete) return;
        }
        if (e.keyCode == KeyCode.Delete && !hitboxMode && !string.IsNullOrEmpty(selectedEventId))
        {
            var source = SelectedSource();
            selectedEventIndex = timelineDraft.IndexOf(source, selectedEventId);
            BuildTimelineEvents(source);
            if (selectedEventIndex >= 0 && !IsEventReadOnly(source, FindTimelineEvent(selectedEventIndex).EventName))
            {
                string previous = authoringTarget.ActiveAuthoringEntryId;
                try { authoringTarget.SetActiveAuthoringEntry(source.EntryId); RemoveSelectedEvent(source); }
                finally { authoringTarget.SetActiveAuthoringEntry(previous); }
            }
            e.Use(); Repaint();
        }
        else if (!e.alt && !e.control && !e.shift && (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow))
        { StepPreviewFrame(e.keyCode == KeyCode.LeftArrow ? -1 : 1); e.Use(); }
    }
    static bool IsEventReadOnly(IAnimationVfxTimelineSource source, CombatTimelineEventName name) =>
        source == null || source.Lanes.Any(l => l.ReadOnly && l.EventNames.Contains(name));
}
#endif
