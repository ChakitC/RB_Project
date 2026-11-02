#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] SkillDefinition inspectorRequestedSkill;
    [SerializeField] string inspectorRequestedEntry;
    SetAnimationVfxData inspectorRequestedTarget;

    public static void OpenForSkill(SkillDefinition skill, string entryId = null)
    {
        if (skill == null) return;
        var window = GetWindow<SkillAnimationVfxEditorWindow>(WindowTitle);
        if (!window.ConfirmHitboxDraft()) return;
        window.StopPreview(true);
        window.inspectorRequestedSkill = skill;
        window.inspectorRequestedEntry = entryId;
        window.inspectorRequestedTarget = null;
        window.minSize = new Vector2(720f, 430f);
        if (window.authoringTarget != null && window.authoringTarget.TimelineSourceAsset == skill)
            window.TryBindInspectorRequest(window.authoringTarget);
        window.Show();
        window.Repaint();
    }

    // The same skill can be edited through a combo entry and its child Inspector.
    bool UsesInspectorSkill(SkillDefinition skill)
    {
        if (skill == null) return false;
        if (hitboxSession?.skill == skill || parrySession?.skill == skill) return true;
        if (authoringTarget == null) return false;
        if (authoringTarget.TimelineSourceAsset == skill) return true;
        return authoringTarget.TimelineSourceAsset is SkillDefinition combo &&
            combo.TryGetComboStep(authoringTarget.TimelineEntryId, out var step, out _) &&
            step.executionSkill == skill;
    }

    public static bool HasInspectorDraft(SkillDefinition skill)
    {
        bool pending = false;
        foreach (var window in Resources.FindObjectsOfTypeAll<SkillAnimationVfxEditorWindow>())
        {
            if (!window.UsesInspectorSkill(skill)) continue;
            window.RefreshCleanTimelineSource();
            pending |= window.HasPendingAuthoringChanges();
        }
        return pending;
    }

    public static bool PrepareInspectorEdit(SkillDefinition skill)
    {
        foreach (var window in Resources.FindObjectsOfTypeAll<SkillAnimationVfxEditorWindow>())
        {
            if (!window.UsesInspectorSkill(skill)) continue;
            window.RefreshCleanTimelineSource();
            if (!window.ConfirmHitboxDraft()) return false;
            window.StopPreview(true);
            window.ReleaseHitboxSession();
            window.ReleaseParrySession();
            window.ReleaseTimelineDraft();
            window.Repaint();
        }
        return true;
    }

    internal bool TryBindInspectorRequest(SetAnimationVfxData selected, Func<bool> confirmDraft = null)
    {
        if (inspectorRequestedSkill == null || selected == null || EditorUtility.IsPersistent(selected)) return false;
        var entries = AnimationVfxTimelineSourceFactory.GetEntries(inspectorRequestedSkill);
        string entry = inspectorRequestedEntry;
        if (string.IsNullOrEmpty(entry) && entries.Count == 1) entry = entries[0].Id;
        if (!entries.Any(e => e.Id == entry)) return false;
        if (!(confirmDraft ?? ConfirmHitboxDraft)()) return false;
        StopPreview(true);
        ReleaseHitboxSession();
        ReleaseTimelineDraft();
        hitboxMode = false;
        authoringTarget = selected;
        authoringTarget.SetTimelineSource(inspectorRequestedSkill, entry);
        ResetSelection();
        BuildTimelineEvents(GetSource());
        inspectorRequestedSkill = null;
        inspectorRequestedEntry = null;
        inspectorRequestedTarget = null;
        return true;
    }

    bool DrawInspectorRequest()
    {
        if (inspectorRequestedSkill == null) return false;
        EditorGUILayout.LabelField("Open Skill Timeline", EditorStyles.boldLabel);
        EditorGUILayout.ObjectField("Skill", inspectorRequestedSkill, typeof(SkillDefinition), false);
        var entries = AnimationVfxTimelineSourceFactory.GetEntries(inspectorRequestedSkill);
        if (entries.Count == 0)
            EditorGUILayout.HelpBox("This skill has no valid timeline entry. Assign combo step IDs and execution skills in its Inspector.", MessageType.Warning);
        else if (entries.Count == 1) inspectorRequestedEntry = entries[0].Id;
        else
        {
            int current = entries.FindIndex(e => e.Id == inspectorRequestedEntry);
            string[] labels = new[] { "Choose Entry" }.Concat(entries.Select(e => e.DisplayName)).ToArray();
            int next = EditorGUILayout.Popup("Entry", current + 1, labels);
            if (next > 0) inspectorRequestedEntry = entries[next - 1].Id;
        }
        EditorGUILayout.HelpBox("Choose the existing SetAnimationVfxData on the character to preview. No authoring component is created automatically.", MessageType.Info);
        inspectorRequestedTarget = (SetAnimationVfxData)EditorGUILayout.ObjectField(
            "Authoring Component", inspectorRequestedTarget, typeof(SetAnimationVfxData), true);
        if (inspectorRequestedTarget != null && EditorUtility.IsPersistent(inspectorRequestedTarget))
            EditorGUILayout.HelpBox("Open the prefab in Prefab Mode or use a scene instance for preview.", MessageType.Warning);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(inspectorRequestedTarget == null || EditorUtility.IsPersistent(inspectorRequestedTarget) ||
                !entries.Any(e => e.Id == inspectorRequestedEntry)))
                if (GUILayout.Button("Open Selected Entry")) TryBindInspectorRequest(inspectorRequestedTarget);
            if (GUILayout.Button("Cancel")) inspectorRequestedSkill = null;
        }
        return true;
    }
}
#endif
