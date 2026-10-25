#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    static bool CuesDiffer(IAnimationVfxTimelineSource source, List<AnimationVfxCue> cues)
    {
        if (cues == null) return false;
        if (source.CueCount != cues.Count) return true;
        for (int i = 0; i < cues.Count; i++)
            if (!CuesMatch(source.GetCue(i), cues[i])) return true;
        return false;
    }

    internal static bool CuesMatch(IAnimationVfxCue saved, AnimationVfxCue draft)
    {
        if (saved == null || draft == null) return saved == null && draft == null;
        // Reparenting preview objects round-trips through world space. Ignore only
        // transform round-off; compare every other serialized setting exactly.
        var copy = JsonUtility.FromJson<AnimationVfxCue>(JsonUtility.ToJson(draft));
        const float tolerance = 0.0001f;
        if ((saved.LocalPosition - copy.localPosition).sqrMagnitude > tolerance * tolerance ||
            (saved.LocalScale - copy.localScale).sqrMagnitude > tolerance * tolerance ||
            Mathf.Abs(Mathf.DeltaAngle(saved.LocalEulerAngles.x, copy.localEulerAngles.x)) > tolerance ||
            Mathf.Abs(Mathf.DeltaAngle(saved.LocalEulerAngles.y, copy.localEulerAngles.y)) > tolerance ||
            Mathf.Abs(Mathf.DeltaAngle(saved.LocalEulerAngles.z, copy.localEulerAngles.z)) > tolerance)
            return false;
        copy.localPosition = saved.LocalPosition;
        copy.localScale = saved.LocalScale;
        copy.localEulerAngles = saved.LocalEulerAngles;
        return JsonUtility.ToJson(saved) == JsonUtility.ToJson(copy);
    }

    bool HasVfxChanges()
    {
        if (authoringTarget == null) return false;
        if (timelineDraft == null) return false;
        foreach (var source in DraftSources())
            if (!authoringTarget.TryGetTimelineVfxDraft(source, out var cues, out _) || CuesDiffer(source, cues) || timelineDraft.VfxTimingChanged(source)) return true;
        return false;
    }

    bool HasPendingAuthoringChanges() =>
        (hitboxSession != null && hitboxSession.IsDirty) ||
        (parrySession != null && parrySession.IsDirty) || (timelineDraft != null && (timelineDraft.IsDirty || timelineDraft.HasConflict)) || HasVfxChanges();

    void DrawSaveAllBar()
    {
        var source = GetSource();
        if (authoringTarget == null) return;
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            using (new EditorGUI.DisabledScope(source == null || EditorApplication.isPlayingOrWillChangePlaymode || !HasPendingAuthoringChanges()))
            {
                if (GUILayout.Button("Save All", EditorStyles.toolbarButton, GUILayout.Width(80))) SaveAllWithDialog();
                if (GUILayout.Button("Revert All", EditorStyles.toolbarButton, GUILayout.Width(80)) &&
                    EditorUtility.DisplayDialog("Revert All Timeline Changes", "Discard all Timing, VFX, Hitbox and Parry drafts for this source?", "Revert All", "Cancel")) DiscardChanges();
            }
            GUILayout.Label(PendingSections(), EditorStyles.miniLabel);
        }
        if (!string.IsNullOrEmpty(timelineSaveError)) EditorGUILayout.HelpBox(timelineSaveError, MessageType.Error);
        else if (timelineDraft != null && timelineDraft.HasConflict)
            EditorGUILayout.HelpBox("Source changed outside this Timeline. Drafts are kept. Revert All to load the current source before saving.", MessageType.Warning);
    }

    bool SaveAllWithDialog()
    {
        bool saved = TrySaveAllChanges(out timelineSaveError);
        Repaint(); return saved;
    }

    // Preflight every pending section before writing any asset. VFX is captured
    // first but applied after Hitbox so its read does not invalidate that draft.
    internal bool TrySaveAllChanges(out string error)
    {
        var source = GetSource();
        if (source == null || authoringTarget == null || EditorApplication.isPlayingOrWillChangePlaymode)
        { error = "Choose a source in Edit Mode before saving."; return false; }
        var issues = timelineDraft.Validate();
        bool saveHitbox = hitboxSession != null && hitboxSession.IsDirty;
        bool saveParry = parrySession != null && parrySession.IsDirty;
        if (saveHitbox)
        {
            if (hitboxSession.skill != source.SourceAsset) issues.Add("Hitbox draft belongs to another Skill / Step.");
            foreach (var issue in hitboxSession.ValidateSave(AnchorExists)) issues.Add("Hitbox: " + issue);
        }
        if (saveParry)
        {
            if (parrySession.skill != source.SourceAsset) issues.Add("Parry draft belongs to another Skill / Step.");
            if (!parrySession.ValidateSave(out var parryError)) issues.Add("Parry: " + parryError);
        }
        var drafts = new List<(IAnimationVfxTimelineSource source, List<AnimationVfxCue> cues)>();
        foreach (var section in DraftSources())
        {
            if (!authoringTarget.TryGetTimelineVfxDraft(section, out var cues, out var vfxIssues))
                foreach (var issue in vfxIssues) issues.Add(section.DisplayName + "/VFX: " + issue);
            drafts.Add((section, cues));
            section.CollectValidationIssues(issues);
        }
        if (issues.Count > 0) { error = string.Join("\n", issues); return false; }
        // Apply only to working copies. The complete sequence already contains the
        // hitbox session's owned markers plus every other timeline event/callback.
        foreach (var draft in drafts)
        {
            timelineDraft.MergeHitbox(hitboxSession, draft.source);
            if (CuesDiffer(draft.source, draft.cues)) draft.source.ReplaceCues(draft.cues);
        }
        if (saveHitbox)
            foreach (var payload in hitboxSession.payloads)
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(payload), timelineDraft.Working(payload.source));
        if (saveParry) parrySession.ApplyTo(timelineDraft.Working(parrySession.skill));
        if (!timelineDraft.Commit(out error)) return false;
        // Preserve the selected event while the hitbox session gets a fresh baseline.
        if (selectedEventId?.StartsWith("hit:") == true) selectedEventId = null;
        if (hitboxSession != null) hitboxSession.Reload();
        if (parrySession != null) parrySession.Reload();
        timelineSaveError = null; hitboxIssues.Clear();
        UpdateAuthoringDirtyState(); BuildTimelineEvents(GetSource()); Repaint(); SceneView.RepaintAll();
        return true;
    }
}
#endif

