#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    SkillVfxAuthoringSlot[] detachedVfxSlots = System.Array.Empty<SkillVfxAuthoringSlot>();
    bool hierarchyStatusDirty = true;
    string hierarchyRepairError;
    GameObject pendingVfxPlacementSelection;
    bool hidVfxTransformTool;
    SkillVfxAuthoringEntry scenePivotEntry;

    void ReleaseWorldVfxPivot()
    {
        if (hidVfxTransformTool) Tools.hidden = false;
        hidVfxTransformTool = false;
        scenePivotEntry = null;
    }

    void PrepareWorldVfxPivot(SceneView view)
    {
        Transform selected = Selection.activeTransform;
        var tool = Tools.current;
        if (authoringTarget != null && !hitboxMode && !EditorApplication.isPlayingOrWillChangePlaymode &&
            selected != null && Selection.count == 1 && (!Tools.hidden || hidVfxTransformTool) &&
            (tool == Tool.Move || tool == Tool.Rotate || tool == Tool.Scale || tool == Tool.Transform))
        {
            var entry = selected.GetComponentInParent<SkillVfxAuthoringEntry>(true);
            if (entry != null && entry.TryGetWorldTimelinePivot(selected, out _) &&
                entry.GetComponentInParent<SkillVfxAuthoringSlot>(true)?.AuthoringOwner == authoringTarget)
            {
                scenePivotEntry = entry;
                Tools.hidden = hidVfxTransformTool = true;
                return;
            }
        }
        ReleaseWorldVfxPivot();
    }

    void DrawWorldVfxPivot(SceneView view)
    {
        var selected = Selection.activeTransform;
        if (scenePivotEntry == null || !scenePivotEntry.TryGetWorldTimelinePivot(selected, out var pivot)) return;
        var position = pivot.position;
        var scale = selected.localScale;
        var axes = Tools.pivotRotation == PivotRotation.Local ? pivot.rotation : Quaternion.identity;
        var rotation = axes;
        EditorGUI.BeginChangeCheck();
        switch (Tools.current)
        {
            case Tool.Move: position = Handles.PositionHandle(position, axes); break;
            case Tool.Rotate: rotation = Handles.RotationHandle(axes, position); break;
            case Tool.Scale: scale = Handles.ScaleHandle(scale, position, pivot.rotation); break;
            case Tool.Transform: Handles.TransformHandle(ref position, ref rotation, ref scale); break;
        }
        if (EditorGUI.EndChangeCheck())
        {
            scenePivotEntry.EditWorldTimelinePivot(selected, position,
                rotation * Quaternion.Inverse(axes) * pivot.rotation, scale);
            RefreshVfxPreviewAtPlayhead();
        }
    }

    void SelectTimelineVfxPivot(IAnimationVfxTimelineSource source, int eventIndex)
    {
        if (authoringTarget == null || source == null || EditorApplication.isPlayingOrWillChangePlaymode ||
            (IsGroupMarkerSelected(source, selectedEventId) && selectedMarkerIds.Count > 1)) return;
        var names = source.Transition?.SerializedEvents?.Names;
        if (names == null || eventIndex < 0 || eventIndex >= names.Length || names[eventIndex]?.name != "Vfx") return;
        int cueIndex = 0;
        for (int i = 0; i < eventIndex; i++) if (names[i]?.name == "Vfx") cueIndex++;
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            SelectVfxSlot(authoringTarget.FindSlot(cueIndex));
        }
        finally { authoringTarget.SetActiveAuthoringEntry(previousEntry); }
    }

    void SelectVfxSlot(SkillVfxAuthoringSlot slot)
    {
        if (slot == null) return;
        var entries = slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
        if (entries.Length == 1) SelectVfxPlacement(entries[0]);
        else SelectVfxPlacementObject(slot.gameObject);
    }

    void SelectVfxPlacementObject(GameObject target)
    {
        if (Selection.activeGameObject == target && Selection.objects.Length == 1) return;
        // Selection notifications can arrive after the setter returns. Consume only
        // this selection so Hierarchy -> Timeline following cannot switch phases
        // or scrub a second time while a marker drag is starting.
        pendingVfxPlacementSelection = target;
        Selection.activeGameObject = target;
    }

    void HierarchyChanged() { InvalidateAuthoringStatus(); ClearDestroyedAuthoringTarget(); hierarchyStatusDirty = true; Repaint(); }

    bool TryRebindMissingAuthoringTarget(SetAnimationVfxData target)
    {
        if (authoringTarget != null || target == null || EditorUtility.IsPersistent(target) ||
            EditorApplication.isPlayingOrWillChangePlaymode || timelineDraft == null ||
            timelineDraft.root != target.TimelineSourceAsset || timelineDraft.entry != target.TimelineEntryId)
            return false;
        var source = timelineDraft.Source();
        var selectedSource = AnimationVfxTimelineSourceFactory.Create(target.TimelineSourceAsset, target.TimelineEntryId);
        if (source == null || selectedSource?.SourceAsset != source.SourceAsset ||
            (hitboxSession != null && hitboxSession.skill != source.SourceAsset) ||
            (parrySession != null && parrySession.skill != source.SourceAsset)) return false;

        // A lost scene reference is not a source switch. Saving before rebinding
        // cannot work without a target, and releasing sessions would discard drafts.
        StopPreview(true);
        authoringTarget = target;
        EnsureTimelineDraft();
        BuildTimelineEvents(GetSource());
        hitboxValidationDirty = true;
        hierarchyStatusDirty = true;
        UpdateAuthoringDirtyState();
        Repaint();
        return true;
    }

    void SetSelectionLocked(bool locked)
    {
        if (selectionLocked == locked) return;
        selectionLocked = locked;
        if (!locked) TryUseCurrentSelection();
        Repaint();
    }

    void DrawHierarchySelectionStatus()
    {
        var selected = Selection.activeGameObject;
        var target = AnimationVfxHierarchySelection.Resolve(selected, out var reason);
        if (!selectionLocked && selected != null && (target == null || target != authoringTarget))
        {
            string editing = authoringTarget != null ? $" Still editing '{authoringTarget.name}'; its draft is kept." : "";
            EditorGUILayout.HelpBox((target == null ? reason : $"Selected '{target.name}' has not replaced the current draft. Use Selection to switch.") + editing, MessageType.Info);
            bool canSetup = target == null && selected.GetComponentInParent<SkillVfxAuthoringSlot>(true) == null &&
                (SkillHitboxCharacterSetup.ResolveCharacter(selected) != null || SkillHitboxCharacterSetup.ResolveModel(selected) != null);
            if (canSetup && GUILayout.Button("Set Up Selected Character"))
            {
                SetupHitboxCharacter(selected);
                GUIUtility.ExitGUI();
            }
        }
        if (Event.current.type == EventType.Layout && hierarchyStatusDirty)
        {
            detachedVfxSlots = Object.FindObjectsByType<SkillVfxAuthoringSlot>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(slot => slot.HasAuthoringBinding
                    ? slot.AuthoringOwner == null || !slot.AuthoringOwner.IsVfxSlotAttached(slot)
                    : slot.ResolveAuthoring() == null).ToArray();
            hierarchyStatusDirty = false;
        }
        foreach (var slot in detachedVfxSlots)
        {
            if (slot == null) continue;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                string owner = slot.AuthoringOwner != null ? slot.AuthoringOwner.name : "unknown owner";
                GUILayout.Label($"{slot.name}: detached VFX slot ({owner}).", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("Select Slot", GUILayout.Width(78))) { Selection.activeGameObject = slot.gameObject; GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(slot.AuthoringOwner == null || slot.AuthoringSource != slot.AuthoringOwner.TimelineSourceAsset))
                    if (GUILayout.Button("Repair Slot Ownership", GUILayout.Width(145)))
                    {
                        slot.AuthoringOwner.RepairVfxSlotParent(slot, out hierarchyRepairError);
                        HierarchyChanged(); GUIUtility.ExitGUI();
                    }
            }
        }
        if (!string.IsNullOrEmpty(hierarchyRepairError)) EditorGUILayout.HelpBox(hierarchyRepairError, MessageType.Warning);
    }

    void SelectHierarchySlot(GameObject selected)
    {
        if (hitboxMode || selected == null || authoringTarget == null) return;
        var slot = selected.GetComponentInParent<SkillVfxAuthoringSlot>(true);
        if (slot == null || !slot.HasAuthoringBinding || slot.AuthoringOwner != authoringTarget ||
            slot.AuthoringSource != authoringTarget.TimelineSourceAsset) return;
        if (slot.AuthoringEntry != authoringTarget.TimelineEntryId)
            SetSourceSelection(slot.AuthoringSource, slot.AuthoringEntry);
        if (authoringTarget.TimelineEntryId != slot.AuthoringEntry || !authoringTarget.IsVfxSlotAttached(slot)) return;
        var source = GetSource();
        if (source?.Transition?.SerializedEvents == null) return;
        BuildTimelineEvents(source);
        var item = timelineEvents.FirstOrDefault(e => e.EventName == CombatTimelineEventName.Vfx && e.VfxCueIndex == slot.CueIndex);
        if (!timelineEvents.Any(e => e.EventName == CombatTimelineEventName.Vfx && e.VfxCueIndex == slot.CueIndex)) return;
        selectedEventId = timelineDraft.IdAt(source, item.SerializedIndex);
        selectedEventIndex = item.SerializedIndex; selectedLaneIndex = -1;
        selectedEventCutscene = source.EntryId == "cutscene" && !_cutsceneModeActive;
        ScrubTo(item.NormalizedTime);
    }
}
#endif
