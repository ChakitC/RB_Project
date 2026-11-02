#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    void PreviewSelectedHitLag(string path)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || hitboxSession == null || GetPreviewAnimator() == null) return;
        var indices = System.Text.RegularExpressions.Regex.Matches(path, @"data\[(\d+)\]");
        if (indices.Count != 2) return;
        var payload = hitboxSession.payloads[int.Parse(indices[0].Groups[1].Value)];
        string id = payload.startIds[int.Parse(indices[1].Groups[1].Value)];
        var marker = hitboxSession.markers.Find(m => m.id == id);
        if (marker == null) return;
        StopPreview(false);
        normalizedTime = Mathf.Max(0, marker.time - .05f);
        _playheadInCutscene = false;
        selectedEventId = "hit:" + id;
        if (ShowingAllEntries)
        {
            var segment = AllSequence().Segments.FirstOrDefault(s => s.Source.SourceAsset == hitboxSession.skill && s.Id == "main");
            if (segment == null) return;
            allSeconds = Mathf.Max(segment.Offset, segment.MarkerTime(marker.time) - .05f);
        }
        PlayPreview(GetPreviewAnimator(), GetClip(GetSource()));
    }

    internal bool ApplySelectedHitLag(string field, object value)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode ||
            (field != "Enabled" && field != "Duration" && field != "TimeScale" && field != "UseCurve" && field != "Curve") ||
            value is float n && !float.IsFinite(n)) return false;
        string previous = authoringTarget?.ActiveAuthoringEntryId;
        System.Collections.Generic.List<BatchShakeTarget> targets;
        try { targets = CollectSelectedShakeTargets(SelectedSource()).Where(t => t.Hit).ToList(); }
        finally { if (authoringTarget) authoringTarget.SetActiveAuthoringEntry(previous); }
        if (targets.Count == 0) return false;
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Edit Selected Hit Lag " + field);
        bool changed = false;
        try
        {
            foreach (var group in targets.GroupBy(t => t.Owner))
            {
                using var so = new SerializedObject(group.Key);
                foreach (var target in group)
                {
                    var property = so.FindProperty(target.Prefix + "hitLag" + field);
                    if (field == "Enabled") HitLagAuthoringGUI.SetEnabled(so.FindProperty(target.Prefix.TrimEnd('.')), (bool)value);
                    else if (field == "UseCurve") property.boolValue = (bool)value;
                    else if (field == "Curve")
                    {
                        var curve = value as AnimationCurve;
                        property.animationCurveValue = curve == null ? new AnimationCurve() : new AnimationCurve(curve.keys)
                        { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
                    }
                    else property.floatValue = field == "TimeScale" ? Mathf.Clamp((float)value, .01f, 1) : Mathf.Max(0, (float)value);
                }
                changed |= so.ApplyModifiedProperties();
            }
        }
        finally { Undo.CollapseUndoOperations(undo); }
        if (changed) { InvalidateAuthoringStatus(); Repaint(); }
        return changed;
    }

    [SerializeField] bool batchHitLagExpanded = true;
    void DrawBatchHitLag(System.Collections.Generic.List<BatchShakeTarget> targets)
    {
        var hits = targets.Where(t => t.Hit).ToList();
        if (hits.Count == 0) return;
        batchHitLagExpanded = EditorGUILayout.Foldout(batchHitLagExpanded, "Hit Lag · Selected Hits", true);
        if (!batchHitLagExpanded) return;
        bool mixed = EditorGUI.showMixedValue;
        try
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            foreach (string field in new[] { "Enabled", "Duration", "TimeScale", "UseCurve", "Curve" })
            {
                var owners = hits.Select(t => new SerializedObject(t.Owner)).ToArray();
                try
                {
                    var properties = owners.Select((so, i) => so.FindProperty(hits[i].Prefix + "hitLag" + field)).ToArray();
                    var first = properties[0];
                    EditorGUI.BeginChangeCheck(); object next;
                    if (field == "Enabled" || field == "UseCurve")
                    {
                        EditorGUI.showMixedValue = properties.Any(p => p.boolValue != first.boolValue);
                        next = field == "Enabled" ? EditorGUILayout.Toggle("Enable Hit Lag", first.boolValue) :
                            EditorGUILayout.Popup("Mode", first.boolValue ? 1 : 0, new[] { "Constant", "Curve" }) == 1;
                    }
                    else if (field == "Curve")
                    {
                        EditorGUI.showMixedValue = properties.Any(p => !ShakeCurvesMatch(p.animationCurveValue, first.animationCurveValue));
                        next = EditorGUILayout.CurveField("Curve", first.animationCurveValue);
                    }
                    else
                    {
                        EditorGUI.showMixedValue = properties.Any(p => p.floatValue != first.floatValue);
                        next = EditorGUILayout.DelayedFloatField(field == "Duration" ? "Duration (s)" : "Time Scale", first.floatValue);
                    }
                    if (EditorGUI.EndChangeCheck()) ApplySelectedHitLag(field, next);
                }
                finally { foreach (var so in owners) so.Dispose(); }
            }
        }
        finally { EditorGUI.showMixedValue = mixed; }
        GUILayout.Label("Only selected Hits change. Duration uses real seconds; camera shake continues.", EditorStyles.wordWrappedMiniLabel);
    }
}
#endif
