#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] GameObject runtimeBoneCharacter;

    IEnumerable<SkillHitboxAuthoringSession.PayloadDraft> RuntimeBonePayloads(SkillDefinition skill)
    {
        if (hitboxSession != null && hitboxSession.skill == skill) return hitboxSession.payloads;
        // Rush Start/Loop can be edited before a Hitbox session has been opened.
        return SkillHitboxAuthoringSession.FindPayloads(skill.payload).Select(payload =>
            new SkillHitboxAuthoringSession.PayloadDraft { source = payload, hitboxLayout = payload.HitboxLayout });
    }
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
        const float tolerance = 0.0001f;
        if ((saved.LocalPosition - draft.localPosition).sqrMagnitude > tolerance * tolerance ||
            (saved.LocalScale - draft.localScale).sqrMagnitude > tolerance * tolerance ||
            Mathf.Abs(Mathf.DeltaAngle(saved.LocalEulerAngles.x, draft.localEulerAngles.x)) > tolerance ||
            Mathf.Abs(Mathf.DeltaAngle(saved.LocalEulerAngles.y, draft.localEulerAngles.y)) > tolerance ||
            Mathf.Abs(Mathf.DeltaAngle(saved.LocalEulerAngles.z, draft.localEulerAngles.z)) > tolerance)
            return false;
        return saved.CueIndex == draft.cueIndex && saved.Action == draft.action && saved.Prefab == draft.prefab &&
            saved.Anchor == draft.anchor && saved.AnchorMode == draft.anchorMode &&
            (saved.CustomAnchorPath ?? "") == (draft.customAnchorPath ?? "") && saved.HumanoidBone == draft.humanoidBone &&
            (saved.LoopKey ?? "") == (draft.loopKey ?? "") && saved.LifetimeMode == draft.lifetimeMode &&
            saved.ExplicitLifetime.Equals(draft.explicitLifetime) && saved.SessionEndMode == draft.sessionEndMode &&
            saved.ExtraLife.Equals(draft.extraLife) && saved.AllowParticlesToFinish == draft.allowParticlesToFinish &&
            saved.AnimClip == draft.animClip && saved.CameraShakeStrength.Equals(draft.cameraShakeStrength) &&
            saved.CameraShakeDuration.Equals(draft.cameraShakeDuration) && saved.CameraShakeDisabled == draft.cameraShakeDisabled &&
            saved.CameraShakeFrequency.Equals(draft.cameraShakeFrequency) && saved.CameraShakeStrengthMode == draft.cameraShakeStrengthMode &&
            ShakeCurvesMatch(saved.CameraShakeStrengthCurve, draft.cameraShakeStrengthCurve);
    }

    static bool ShakeCurvesMatch(AnimationCurve a, AnimationCurve b)
    {
        if (a == null || a.length == 0) return b == null || b.length == 0;
        return b != null && a.preWrapMode == b.preWrapMode && a.postWrapMode == b.postWrapMode && a.keys.SequenceEqual(b.keys);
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
            using (new EditorGUI.DisabledScope(source == null || EditorApplication.isPlayingOrWillChangePlaymode || !ReadAuthoringStatus().pending))
            {
                if (GUILayout.Button("Save All", EditorStyles.toolbarButton, GUILayout.Width(80))) SaveAllWithDialog();
                if (GUILayout.Button("Revert All", EditorStyles.toolbarButton, GUILayout.Width(80)) &&
                    EditorUtility.DisplayDialog("Revert All Timeline Changes", "Discard all Timeline edits for this source, including its Activation Zone?", "Revert All", "Cancel")) DiscardChanges();
            }
            GUILayout.Label(PendingSections(), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            var skillAsset = authoringTarget.TimelineSourceAsset as SkillDefinition;
            using (new EditorGUI.DisabledScope(skillAsset == null))
                if (GUILayout.Button(new GUIContent("Select Skill SO", "Select the current skill asset in the Inspector and locate it in the Project window."),
                    EditorStyles.toolbarButton, GUILayout.Width(110)))
                {
                    Selection.activeObject = skillAsset;
                    EditorGUIUtility.PingObject(skillAsset);
                }
        }
        if (!string.IsNullOrEmpty(timelineSaveError) && timelineSaveError.Contains(AnimationTimelineDraftSession.SourceConflictMessage) &&
            !ReadAuthoringStatus().conflict)
            timelineSaveError = string.Join("\n", timelineSaveError.Split('\n').Where(line => !line.EndsWith(AnimationTimelineDraftSession.SourceConflictMessage)));
        if (!string.IsNullOrEmpty(timelineSaveError)) EditorGUILayout.HelpBox(timelineSaveError, MessageType.Error);
        else if (ReadAuthoringStatus().conflict)
            EditorGUILayout.HelpBox("Source changed outside this Timeline. Drafts are kept. Revert All to load the current source before saving.", MessageType.Warning);
        if (!string.IsNullOrEmpty(vfxSaveWarnings))
            EditorGUILayout.HelpBox(vfxSaveWarnings + "\nSelect the VFX marker to choose a Bone/Socket with Keep Event Pose. Warnings do not block Save.", MessageType.Warning);
        if (source?.SourceAsset is SkillDefinition skill && RuntimeBonePayloads(skill).Any(p => p.hitboxLayout.Groups.Any(SkillHitboxRuntimeAnchorValidation.NeedsCharacter)))
            runtimeBoneCharacter = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Runtime Character",
                "Leave empty to validate the active Timeline Character. Assign an actor with CharacteContext to validate runtime owners, including bound loadouts and Test-room characters."),
                runtimeBoneCharacter, typeof(GameObject), true);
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
        if (HasCharacterPreview && (PreviewCharacter == null || !authoringTarget.transform.IsChildOf(PreviewCharacter.transform) ||
            authoringTarget.TimelineSourceAsset is not SkillDefinition))
        { error = "Timeline Preview saves Skill data from its preview character only."; return false; }
        var issues = timelineDraft.Validate();
        if (ShootPointDraft(source) is { UseSelectedAnchors: true } points)
        {
            var anchors = PreviewShootPointAnchors(out var profile);
            if (points.SelectionIssue(anchors, profile) is string issue && !issues.Contains(issue)) issues.Add(issue);
        }
        bool saveHitbox = hitboxSession != null && hitboxSession.IsDirty;
        bool saveParry = parrySession != null && parrySession.IsDirty;
        if (saveHitbox)
        {
            if (hitboxSession.skill != source.SourceAsset) issues.Add("Hitbox draft belongs to another Skill / Step.");
            foreach (var issue in hitboxSession.ValidateSave((payload, group) =>
                SkillHitboxRuntimeAnchorValidation.NeedsCharacter(group) || AnchorExists(payload, group))) issues.Add("Hitbox: " + issue);
        }
        if (saveParry)
        {
            if (parrySession.skill != source.SourceAsset) issues.Add("Parry draft belongs to another Skill / Step.");
            if (!parrySession.ValidateSave(out var parryError)) issues.Add("Parry: " + parryError);
        }
        // Validate even when only Timing / VFX / Parry changed, using the active
        // Timeline Character unless runtime-owner validation is explicitly selected.
        if (source.SourceAsset is SkillDefinition runtimeSkill)
            SkillHitboxRuntimeAnchorValidation.CollectIssues(runtimeSkill, authoringTarget,
                runtimeBoneCharacter, RuntimeBonePayloads(runtimeSkill), issues);
        var drafts = new List<(IAnimationVfxTimelineSource source, List<AnimationVfxCue> cues)>();
        var vfxWarnings = new List<string>();
        foreach (var section in DraftSources())
        {
            if (!authoringTarget.TryGetTimelineVfxDraft(section, out var cues, out var vfxIssues))
                foreach (var issue in vfxIssues) issues.Add(section.DisplayName + "/VFX: " + issue);
            drafts.Add((section, cues));
            if (cues != null)
                foreach (var cue in cues)
                {
                    string risk = VfxAnchorRisk(section, cue);
                    if (!string.IsNullOrEmpty(risk)) vfxWarnings.Add(section.DisplayName + "/VFX " + (cue.cueIndex + 1) + ": " + risk);
                }
            section.CollectValidationIssues(issues);
        }
        vfxSaveWarnings = string.Join("\n", vfxWarnings.Distinct());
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

