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
        var slot = entry != null ? entry.GetComponentInParent<SkillVfxAuthoringSlot>(true) : null;
        if (slot == null || timelineDraft == null) return;
        ChangeSelectedAnchors(timelineDraft.Source(slot.AuthoringEntry), new[] { entry }, cue =>
        {
            cue.anchor = requested.anchor;
            cue.humanoidBone = requested.humanoidBone;
            cue.customAnchorPath = requested.customAnchorPath;
        });
    }

    bool ChangeSelectedAnchors(IAnimationVfxTimelineSource source, SkillVfxAuthoringEntry[] entries, Action<AnimationVfxCue> change)
    {
        if (source == null || timelineDraft == null || !authoringTarget || entries.Length == 0 ||
            EditorApplication.isPlayingOrWillChangePlaymode || IsEventReadOnly(source, CombatTimelineEventName.Vfx)) return false;
        string entryId = source.EntryId;
        var animator = entryId == "cutscene" ? authoringTarget.CutscenePreviewAnimator ?? GetPreviewAnimator() : GetPreviewAnimator();
        var clip = GetClip(source);
        var events = source.Transition?.SerializedEvents;
        if (!animator || !clip || events?.Names == null)
        { timelineSaveError = "Keep Event Pose requires a preview Animator, clip and VFX marker."; return false; }

        var indices = Enumerable.Range(0, events.NormalizedTimes.Length - 1)
            .Where(i => i < events.Names.Length && events.Names[i]?.name == "Vfx").ToArray();
        var plans = new List<(SkillVfxAuthoringSlot slot, SkillVfxAuthoringEntry entry, AnimationVfxCue cue,
            Transform anchor, float time, string id, Vector3 position, Quaternion rotation, Vector3 scale)>();
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        bool cutscene = _playheadInCutscene;
        var addedIds = new List<string>();
        try
        {
            StopPreview(false);
            authoringTarget.SetActiveAuthoringEntry(entryId);
            ConfigureMainPreview(source, animator, clip);
            var scope = authoringTarget.GetTimelineVfxAuthoringRoot(entryId);
            foreach (var group in entries.GroupBy(e => e.GetComponentInParent<SkillVfxAuthoringSlot>(true)))
            {
                var slot = group.Key;
                if (!slot || slot.AuthoringOwner != authoringTarget || slot.AuthoringEntry != entryId ||
                    slot.CueIndex < 0 || slot.CueIndex >= indices.Length)
                    throw new InvalidOperationException("The selected VFX marker no longer belongs to this entry.");
                int index = indices[slot.CueIndex];
                float time = events.NormalizedTimes[index];
                string id = timelineDraft.IdAt(source, index);
                previewSession.Sample(time);
                foreach (var entry in group)
                {
                    var cue = entry.CreateAnimationData();
                    change(cue);
                    GetAnchorPreviewInfo(authoringTarget, cue, out var anchor, out var fallback);
                    if (!anchor || !string.IsNullOrEmpty(fallback) || !scope ||
                        (anchor != scope && !anchor.IsChildOf(scope)) || anchor == slot.transform ||
                        anchor.IsChildOf(slot.transform) || Mathf.Abs(anchor.localToWorldMatrix.determinant) < .000001f)
                        throw new InvalidOperationException($"VFX {slot.CueIndex + 1} ({entry.name}): {fallback ?? "Choose an available character bone with nonzero scale."}");
                    var t = entry.GetPlacementTransform();
                    plans.Add((slot, entry, cue, anchor, time, id, t.position, t.rotation, t.lossyScale));
                }
            }

            bool done = EditSelection("Change VFX Anchor (Keep Event Pose)", () =>
            {
                foreach (var group in plans.GroupBy(p => (p.slot, p.anchor)))
                {
                    var first = group.First();
                    var slot = first.slot;
                    previewSession.Sample(first.time);
                    // Only split when unedited siblings need to retain their attachment.
                    if (slot.transform.parent != first.anchor && group.Count() != slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length)
                    {
                        int oldIndex = timelineDraft.IndexOf(source, first.id);
                        int added = timelineDraft.Add(source, first.time, source.Transition.SerializedEvents.Names[oldIndex]);
                        var names = source.Transition.SerializedEvents.Names;
                        int destination = Enumerable.Range(0, added).Count(i => names[i]?.name == "Vfx");
                        authoringTarget.ShiftTimelineVfxSlots(destination, 1);
                        if (!authoringTarget.EnsureTimelineVfxSlot(source, destination))
                            throw new InvalidOperationException("Could not create an independent VFX marker.");
                        slot = authoringTarget.FindSlot(destination);
                        addedIds.Add(timelineDraft.IdAt(source, added));
                        foreach (var p in group) Undo.SetTransformParent(p.entry.transform, slot.transform, "Separate VFX Anchor");
                    }
                    if (slot.transform.parent != first.anchor) Undo.SetTransformParent(slot.transform, first.anchor, "Change VFX Anchor");
                    foreach (var p in group)
                    {
                        Undo.RecordObject(p.entry, "Change VFX Anchor");
                        p.cue.cueIndex = slot.CueIndex;
                        p.entry.Configure(p.cue);
                        var t = p.entry.GetPlacementTransform();
                        Undo.RecordObject(t, "Preserve VFX Pose");
                        t.SetPositionAndRotation(p.position, p.rotation);
                        t.localScale = Vector3.one;
                        var basis = t.lossyScale;
                        if (Mathf.Abs(basis.x * basis.y * basis.z) < .000001f)
                            throw new InvalidOperationException($"VFX {slot.CueIndex + 1}: placement parent has zero scale.");
                        t.localScale = new Vector3(p.scale.x / basis.x, p.scale.y / basis.y, p.scale.z / basis.z);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                    }
                }
                if (addedIds.Count > 0)
                {
                    Undo.RecordObject(this, "Select VFX Markers");
                    if (selectedMarkerIds.Count > 1) selectedMarkerIds.AddRange(addedIds);
                    else
                    {
                        selectedEventId = addedIds[0];
                        if (SameMarkerScope(source)) { selectedMarkerIds.Clear(); selectedMarkerIds.Add(selectedEventId); }
                    }
                    selectedEventIndex = timelineDraft.IndexOf(source, selectedEventId);
                }
                source.Save();
            });
            if (!done) return false;
            timelineSaveError = null; vfxSaveWarnings = null;
            return true;
        }
        catch (Exception ex) { timelineSaveError = ex.Message; return false; }
        finally
        {
            authoringTarget.SetActiveAuthoringEntry(previousEntry);
            _playheadInCutscene = cutscene;
            try { BuildTimelineEvents(GetSource()); UpdateAuthoringDirtyState(); }
            finally { authoringTarget.SetActiveAuthoringEntry(previousEntry); }
            RequestScrubSample(cutscene); SceneView.RepaintAll();
        }
    }
}
#endif
