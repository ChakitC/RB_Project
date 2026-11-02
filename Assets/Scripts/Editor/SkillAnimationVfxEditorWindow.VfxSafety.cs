#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] string vfxSaveWarnings;

    string VfxAnchorRisk(IAnimationVfxTimelineSource source, AnimationVfxCue cue)
    {
        if (cue == null || cue.action == AnimationVfxAction.StopLoop) return null;
        GetAnchorPreviewInfo(authoringTarget, cue, out _, out var fallback);
        if (!string.IsNullOrEmpty(fallback)) return fallback;
        if (cue.anchor == AnimationVfxAnchor.CasterRoot && GetClip(source)?.hasRootCurves == true)
            return "This clip has root motion. Character Root does not follow the animated model bone. For body or weapon effects, choose a Bone/Socket and keep the event pose; retain Character Root only for effects intended to use the actor origin.";
        return null;
    }

    void DrawVfxAnchorActions(SkillVfxAuthoringEntry entry)
    {
        var slot = entry.GetComponentInParent<SkillVfxAuthoringSlot>(true);
        if (slot == null || timelineDraft == null) return;
        var source = timelineDraft.Source(slot.AuthoringEntry);
        var cue = entry.CreateAnimationData();
        string risk = VfxAnchorRisk(source, cue);
        if (!string.IsNullOrEmpty(risk)) EditorGUILayout.HelpBox(risk, MessageType.Warning);
        string motionBone = AnimationGenericRootMotionPreview.FindBonePath(authoringTarget.PreviewAnimator, GetClip(source));
        if (!string.IsNullOrEmpty(motionBone) && (cue.anchor != AnimationVfxAnchor.GenericBone || cue.customAnchorPath != motionBone))
            if (GUILayout.Button("Use Motion Bone (keep event pose)"))
            {
                cue.anchor = AnimationVfxAnchor.GenericBone; cue.customAnchorPath = motionBone;
                ChangeVfxAnchorAtEvent(entry, cue); GUIUtility.ExitGUI();
            }
        if (GUILayout.Button("Choose Bone / Socket…"))
        {
            OpenVfxBonePicker(entry);
            GUIUtility.ExitGUI();
        }
    }

    void OpenVfxBonePicker(SkillVfxAuthoringEntry entry)
    {
        var expectedTarget = authoringTarget;
        var expectedDraft = timelineDraft;
        var slot = entry.GetComponentInParent<SkillVfxAuthoringSlot>(true);
        if (slot == null || slot.AuthoringOwner != expectedTarget) return;
        string entryId = slot.AuthoringEntry;
        var source = GetSource();
        bool Valid() => this != null && expectedTarget != null && authoringTarget == expectedTarget &&
            timelineDraft == expectedDraft && entry != null && slot != null &&
            slot.AuthoringOwner == expectedTarget && slot.AuthoringEntry == entryId &&
            entry.GetComponentInParent<SkillVfxAuthoringSlot>(true) == slot && GetSource()?.EntryId == source?.EntryId;
        SkillHitboxBonePickerWindow.OpenForVfx(expectedTarget, entry.CreateAnimationData().customAnchorPath, Valid, path =>
        {
            if (!Valid()) return false;
            var requested = entry.CreateAnimationData();
            requested.anchor = AnimationVfxAnchor.GenericBone; requested.customAnchorPath = path;
            ChangeVfxAnchorAtEvent(entry, requested);
            return string.IsNullOrEmpty(timelineSaveError);
        });
    }

    void ChangeVfxAnchorAtEvent(SkillVfxAuthoringEntry entry, AnimationVfxCue requested)
    {
        if (entry == null || authoringTarget == null || timelineDraft == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var slot = entry.GetComponentInParent<SkillVfxAuthoringSlot>(true);
        if (slot == null || slot.AuthoringOwner != authoringTarget) return;
        var source = timelineDraft.Source(slot.AuthoringEntry);
        var clip = GetClip(source);
        var events = source?.Transition?.SerializedEvents;
        if (clip == null || events?.NormalizedTimes == null) return;
        var indices = Enumerable.Range(0, events.NormalizedTimes.Length - 1)
            .Where(i => i < (events.Names?.Length ?? 0) && events.Names[i]?.name == "Vfx").ToArray();
        if (slot.CueIndex < 0 || slot.CueIndex >= indices.Length) return;
        int eventIndex = indices[slot.CueIndex];
        float time = events.NormalizedTimes[eventIndex];
        string entryId = source.EntryId;
        var animator = entryId == "cutscene" ? authoringTarget.CutscenePreviewAnimator ?? GetPreviewAnimator() : GetPreviewAnimator();
        if (animator == null) return;
        // Evaluate both anchors in the same event pose, never at an arbitrary playhead.
        StopPreview(true);
        ConfigureMainPreview(source, animator, clip);
        previewSession.Sample(time);
        if (entryId == "cutscene" && !_cutsceneModeActive) _cutsceneNormalizedTime = time;
        else normalizedTime = time;
        GetAnchorPreviewInfo(authoringTarget, requested, out var anchor, out var fallback);
        if (anchor == null || !string.IsNullOrEmpty(fallback))
        { timelineSaveError = fallback ?? "The requested VFX anchor is unavailable."; Repaint(); return; }
        var scope = authoringTarget.GetTimelineVfxAuthoringRoot(entryId);
        if (scope == null || (anchor != scope && !anchor.IsChildOf(scope)))
        { timelineSaveError = "The selected anchor is outside this VFX authoring root. Open the owning character with that Bone/Socket available."; Repaint(); return; }
        if (anchor == slot.transform || anchor.IsChildOf(slot.transform) ||
            Mathf.Abs(anchor.lossyScale.x * anchor.lossyScale.y * anchor.lossyScale.z) < .000001f)
        { timelineSaveError = "Choose a character Bone/Socket outside this VFX slot with nonzero scale."; Repaint(); return; }
        var placement = entry.GetPlacementTransform();
        Vector3 position = placement.position, scale = placement.lossyScale;
        Quaternion rotation = placement.rotation;
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Change VFX Anchor (Keep Event Pose)");
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(entryId);
            // A shared slot cannot follow two different bones. Split this entry into
            // its own marker at the SAME time, preserving the remaining entries.
            if (slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length > 1)
            {
                int added = timelineDraft.Add(source, time, events.Names[eventIndex]);
                events = source.Transition.SerializedEvents;
                int destination = Enumerable.Range(0, added).Count(i => events.Names[i]?.name == "Vfx");
                authoringTarget.ShiftTimelineVfxSlots(destination, 1);
                if (!authoringTarget.EnsureTimelineVfxSlot(source, destination)) throw new InvalidOperationException("Could not create an independent VFX slot.");
                var next = authoringTarget.FindSlot(destination);
                Undo.SetTransformParent(entry.transform, next.transform, "Separate VFX Anchor");
                slot = next; eventIndex = added;
            }
            Undo.RecordObject(entry, "Change VFX Anchor");
            // Configure preserves all non-anchor settings, including After Spawn.
            entry.Configure(requested);
            Undo.SetTransformParent(slot.transform, anchor, "Change VFX Anchor");
            Undo.RecordObject(placement, "Preserve VFX Pose");
            placement.SetPositionAndRotation(position, rotation);
            var parentScale = placement.parent != null ? placement.parent.lossyScale : Vector3.one;
            placement.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
            source.Save();
            selectedEventId = timelineDraft.IdAt(source, eventIndex); selectedEventIndex = eventIndex;
            selectedEventCutscene = entryId == "cutscene" && !_cutsceneModeActive;
            timelineSaveError = null; vfxSaveWarnings = null;
            Undo.CollapseUndoOperations(undo);
        }
        catch (Exception ex)
        {
            Undo.RevertAllDownToGroup(undo); timelineSaveError = ex.Message;
        }
        finally
        {
            authoringTarget.SetActiveAuthoringEntry(previousEntry);
            BuildTimelineEvents(GetSource()); UpdateAuthoringDirtyState(); Repaint(); SceneView.RepaintAll();
        }
    }
}
#endif
