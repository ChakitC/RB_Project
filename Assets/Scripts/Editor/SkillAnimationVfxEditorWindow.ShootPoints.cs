using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    static readonly string[] ShootPointModes = { "All Anchors", "Selected Anchors" };
    OpenSpecialShootPointsSkillPayloadDef previewShootPoints;
    string previewShootPointEvent;

    OpenSpecialShootPointsSkillPayloadDef ShootPointDraft(IAnimationVfxTimelineSource source)
    {
        if (timelineDraft == null || source?.SourceAsset is not SkillDefinition skill ||
            !skill.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef payload)) return null;
        return timelineDraft.EditablePayload(payload);
    }

    IReadOnlyList<SpecialShootPointAnchor> PreviewShootPointAnchors(out SpecialShootPointProfileSO profile)
    {
        var ctx = authoringTarget != null ? CharacterContextModuleLookup.ResolveContext(authoringTarget.gameObject) as EnemyContext : null;
        var controller = ctx != null ? ctx.SpecialShootPoints : null;
        profile = controller != null ? controller.Profile : null;
        var animator = GetPreviewAnimator();
        var set = animator != null ? animator.GetComponentInParent<SpecialShootPointAnchorSet>() : null;
        if (set == null && animator != null) set = animator.GetComponentInChildren<SpecialShootPointAnchorSet>(true);
        if (set == null && authoringTarget != null) set = authoringTarget.GetComponent<SpecialShootPointAnchorSet>();
        return set != null ? set.Anchors : controller != null ? controller.EditorAnchors : null;
    }

    void DrawShootPointDetails(IAnimationVfxTimelineSource source)
    {
        var points = ShootPointDraft(source);
        if (points == null)
        {
            EditorGUILayout.HelpBox("Add Open Special Shoot Points to the skill's Composite.", MessageType.Warning);
            return;
        }
        previewShootPointEvent = selectedEventId;
        previewShootPoints = points;
        var anchors = PreviewShootPointAnchors(out var profile);
        using var data = new SerializedObject(points);
        var count = data.FindProperty("pointCount");
        var mode = data.FindProperty("useSelectedAnchors");
        var ids = data.FindProperty("selectedAnchorIds");
        bool inherit = EditorGUILayout.Toggle("Use Profile Count", count.intValue == 0);
        if (inherit) count.intValue = 0;
        else if (count.intValue == 0) count.intValue = profile != null ? Mathf.Max(1, profile.defaultPointCount) : 1;
        if (!inherit) count.intValue = Mathf.Max(1, EditorGUILayout.DelayedIntField("Point Count", count.intValue));
        else EditorGUILayout.LabelField("Point Count", profile != null ? profile.defaultPointCount.ToString() : "From enemy profile");
        mode.boolValue = EditorGUILayout.Popup("Spawn Points", mode.boolValue ? 1 : 0, ShootPointModes) == 1;
        if (mode.boolValue)
        {
            if (anchors == null || anchors.Count == 0)
                EditorGUILayout.HelpBox("Preview a character with authored Special Shoot Point anchors to choose points.", MessageType.Info);
            if (anchors != null)
                foreach (var anchor in anchors)
                {
                    if (anchor == null || string.IsNullOrEmpty(anchor.Id)) continue;
                    var label = anchor.anchor != null ? anchor.anchor.name : anchor.Id;
                    if (!anchor.IsUsable) label += " (disabled)";
                    DrawAnchorChoice(ids, anchor.Id, label, anchor.IsUsable);
                }
            for (int i = ids.arraySize - 1; i >= 0; i--)
            {
                string id = ids.GetArrayElementAtIndex(i).stringValue;
                if (anchors == null || !anchors.Any(a => a?.Id == id))
                    DrawAnchorChoice(ids, id, id + (anchors == null ? "" : " (missing)"), false);
            }
        }
        if (data.ApplyModifiedProperties())
        {
            UpdateAuthoringDirtyState();
            SceneView.RepaintAll();
        }
        if (points.SelectionIssue(anchors, profile) is string issue)
            EditorGUILayout.HelpBox(issue, MessageType.Error);
        else if (points.UseSelectedAnchors)
        {
            int pool = points.SelectedAnchorIds.Count;
            int n = inherit ? (profile != null ? profile.defaultPointCount : 0) : points.PointCount;
            if (n > 0) EditorGUILayout.LabelField(n == pool ? $"Open all {n} selected points" : $"Random {n} of {pool} selected points");
        }
        else if (profile != null && anchors != null)
        {
            int available = anchors.Count(anchor => anchor != null && anchor.IsUsable);
            int effective = profile.ResolvePointCount(points.PointCount, available);
            EditorGUILayout.LabelField($"Open {effective} of {available} available points");
        }
    }

    static void DrawAnchorChoice(SerializedProperty ids, string id, string label, bool available)
    {
        int index = 0;
        while (index < ids.arraySize && ids.GetArrayElementAtIndex(index).stringValue != id) index++;
        bool selected = index < ids.arraySize;
        using var disabled = new EditorGUI.DisabledScope(!available && !selected);
        if (EditorGUILayout.ToggleLeft(new GUIContent(label, id), selected) == selected) return;
        if (selected) ids.DeleteArrayElementAtIndex(index);
        else
        {
            ids.arraySize++;
            ids.GetArrayElementAtIndex(index).stringValue = id;
        }
    }

    void DrawShootPointPreview(SceneView view)
    {
        if (previewShootPoints == null || previewShootPointEvent != selectedEventId || selectedLaneIndex >= 0 ||
            selectedMarkerIds.Count > 1 || hitboxMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            authoringTarget == null || Event.current.type != EventType.Repaint || view.camera == null) return;
        var anchors = PreviewShootPointAnchors(out _);
        if (anchors == null) return;
        using var color = new Handles.DrawingScope(new Color(1f, .55f, .08f));
        foreach (var anchor in anchors)
        {
            if (anchor == null || !anchor.IsUsable ||
                (previewShootPoints.UseSelectedAnchors && !previewShootPoints.SelectedAnchorIds.Contains(anchor.Id))) continue;
            var center = anchor.anchor.TransformPoint(anchor.localPosition);
            Handles.DrawWireDisc(center, view.camera.transform.forward, SpecialShootPointAnchorSetEditor.WorldRadius(anchor));
        }
    }
}
