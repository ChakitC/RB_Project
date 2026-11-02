#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    internal readonly struct BatchShakeTarget
    {
        internal readonly UnityEngine.Object Owner;
        internal readonly string Prefix;
        internal readonly bool Hit;
        internal BatchShakeTarget(UnityEngine.Object owner, string prefix, bool hit)
        { Owner = owner; Prefix = prefix; Hit = hit; }
    }

    sealed class BatchShakeValues
    {
        internal bool enabled;
        internal float strength, duration, frequency;
        internal CameraShakeStrengthMode mode;
        internal AnimationCurve curve;
    }

    readonly Dictionary<string, Rect> batchShakeControlRects = new();

    internal List<BatchShakeTarget> CollectSelectedShakeTargets(IAnimationVfxTimelineSource source)
    {
        var result = new List<BatchShakeTarget>();
        if (source == null || timelineDraft == null || authoringTarget == null ||
            !IsGroupMarkerSelected(source, selectedEventId)) return result;
        var events = source.Transition?.SerializedEvents;
        if (events?.Names == null) return result;
        var selected = new HashSet<string>(selectedMarkerIds.Where(id => timelineDraft.IndexOf(source, id) >= 0));
        if (hitboxSession != null && hitboxSession.skill == source.SourceAsset && source.EntryId != "cutscene" && !IsRushPrefix(source))
        {
            for (int p = 0; p < hitboxSession.payloads.Count; p++)
            {
                var payload = hitboxSession.payloads[p];
                if (payload.source == null || IsEventReadOnly(source, payload.source.HitboxStartEventName)) continue;
                var windows = hitboxSession.Windows(payload);
                for (int step = 0; step < payload.startIds.Count && step < payload.steps.Count; step++)
                {
                    string start = payload.startIds[step];
                    bool included = selected.Contains("hit:" + start) || windows.Any(w =>
                        w.Start.id == start && selected.Contains("hit:" + w.End.id));
                    if (included) result.Add(new BatchShakeTarget(hitboxSession, $"payloads.Array.data[{p}].steps.Array.data[{step}].", true));
                }
            }
        }
        string previous = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            int cue = 0;
            for (int i = 0; i < events.NormalizedTimes.Length - 1 && i < events.Names.Length; i++)
            {
                if (events.Names[i]?.name != "Vfx") continue;
                var slot = authoringTarget.FindSlot(cue++);
                if (slot == null || !selected.Contains(timelineDraft.IdAt(source, i)) || IsEventReadOnly(source, CombatTimelineEventName.Vfx)) continue;
                foreach (var entry in slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true))
                    if (entry.RequiresPrefab) result.Add(new BatchShakeTarget(entry, "", false));
            }
        }
        finally { authoringTarget.SetActiveAuthoringEntry(previous); }
        return result;
    }

    static BatchShakeValues ReadBatchShake(BatchShakeTarget target)
    {
        using var so = new SerializedObject(target.Owner);
        SerializedProperty Property(string name) => so.FindProperty(target.Prefix + "cameraShake" + name);
        return new BatchShakeValues
        {
            enabled = CameraShakeAuthoringGUI.IsEnabled(Property("Strength"), Property("Disabled")),
            strength = Property("Strength").floatValue, duration = Property("Duration").floatValue,
            frequency = Property("Frequency").floatValue,
            mode = (CameraShakeStrengthMode)Property("StrengthMode").enumValueIndex,
            curve = Property("StrengthCurve").animationCurveValue
        };
    }

    internal bool ApplySelectedShake(string field, object value)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (field != "Enable" && field != "Strength" && field != "Duration" && field != "Frequency" &&
            field != "StrengthMode" && field != "StrengthCurve") return false;
        if (value is float number && !float.IsFinite(number)) return false;
        string previousEntry = authoringTarget?.ActiveAuthoringEntryId;
        List<BatchShakeTarget> targets;
        try { targets = CollectSelectedShakeTargets(SelectedSource()); }
        finally { if (authoringTarget != null) authoringTarget.SetActiveAuthoringEntry(previousEntry); }
        if (targets.Count == 0) return false;
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Edit Selected Camera Shake " + field);
        bool changed = false;
        try
        {
            // Several Hit steps share the same owner. Apply them through one
            // SerializedObject so one pending write cannot overwrite another.
            foreach (var group in targets.GroupBy(t => t.Owner))
            {
                using var so = new SerializedObject(group.Key);
                so.Update();
                foreach (var target in group)
                {
                    SerializedProperty Property(string name) => so.FindProperty(target.Prefix + "cameraShake" + name);
                    if (field == "Enable")
                        CameraShakeAuthoringGUI.SetEnabled(Property("Strength"), Property("Disabled"), (bool)value);
                    else if (field == "StrengthMode") Property(field).enumValueIndex = (int)(CameraShakeStrengthMode)value;
                    else if (field == "StrengthCurve")
                    {
                        var curve = value as AnimationCurve;
                        Property(field).animationCurveValue = curve == null ? new AnimationCurve() :
                            new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
                    }
                    else Property(field).floatValue = Mathf.Max(0, (float)value);
                }
                changed |= so.ApplyModifiedProperties();
            }
        }
        finally { Undo.CollapseUndoOperations(undo); }
        if (changed) { InvalidateAuthoringStatus(); RefreshVfxPreviewAtPlayhead(); Repaint(); }
        return changed;
    }

    void DrawBatchCameraShake(IAnimationVfxTimelineSource source)
    {
        if (Event.current.type == EventType.Repaint) batchShakeControlRects.Clear();
        var targets = CollectSelectedShakeTargets(source);
        GUILayout.Label("EDIT SELECTED · CAMERA SHAKE", EditorStyles.boldLabel);
        int hits = targets.Count(t => t.Hit);
        GUILayout.Label($"{selectedMarkerIds.Count} events · {hits} Hits · {targets.Count - hits} VFX effects", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.HelpBox("Changes affect only the field you edit. All spawn effects in selected VFX events are included; Stop Loop and events without shake settings are skipped. Both ends of one Hit count once.", MessageType.Info);
        if (targets.Count == 0) EditorGUILayout.HelpBox("No editable Camera Shake settings in this selection.", MessageType.Info);
        else
        {
            var values = targets.Select(ReadBatchShake).ToList();
            var first = values[0];
            bool previousMixed = EditorGUI.showMixedValue;
            try
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    EditorGUI.showMixedValue = values.Any(v => v.enabled != first.enabled);
                    EditorGUI.BeginChangeCheck();
                    bool enabled = EditorGUILayout.Toggle(new GUIContent("Enable Camera Shake",
                        "Turning on initializes zero or invalid Strength to 1. Turning off preserves the other settings."), first.enabled);
                    RememberBatchShakeField("Enable");
                    if (EditorGUI.EndChangeCheck()) ApplySelectedShake("Enable", enabled);
                    DrawBatchShakeFloat("Strength", first.strength, values.Any(v => !v.strength.Equals(first.strength)), "0 disables shake after confirmation.");
                    DrawBatchShakeFloat("Duration", first.duration, values.Any(v => !v.duration.Equals(first.duration)), "Seconds. 0 uses the default 0.2 seconds.");
                    DrawBatchShakeFloat("Frequency", first.frequency, values.Any(v => !v.frequency.Equals(first.frequency)), "Cycles per second (Hz). 0 uses the original pulse.");
                    EditorGUI.showMixedValue = values.Any(v => v.mode != first.mode);
                    EditorGUI.BeginChangeCheck();
                    var mode = (CameraShakeStrengthMode)EditorGUILayout.EnumPopup("Strength Mode", first.mode);
                    RememberBatchShakeField("StrengthMode");
                    if (EditorGUI.EndChangeCheck()) ApplySelectedShake("StrengthMode", mode);
                    // Keep Curve editable even when modes differ or shake is off.
                    // Editing it never silently changes the mode or Enable state.
                    EditorGUI.showMixedValue = values.Any(v => !ShakeCurvesMatch(first.curve, v.curve));
                    EditorGUI.BeginChangeCheck();
                    var curve = EditorGUILayout.CurveField(new GUIContent("Curve", "Used in Curve mode. X = normalized time; Y = strength multiplier."), first.curve ?? new AnimationCurve());
                    RememberBatchShakeField("StrengthCurve");
                    if (EditorGUI.EndChangeCheck()) ApplySelectedShake("StrengthCurve", curve);
                }
            }
            finally { EditorGUI.showMixedValue = previousMixed; }
            GUILayout.Label("Mixed values show —. Enter or leave a numeric field to apply. Curve mode uses a 1 → 0 fade when Curve is empty.", EditorStyles.wordWrappedMiniLabel);
        }
        DrawBatchHitLag(targets);
        if (GUILayout.Button("Edit Active Event Only")) { ClearMarkerGroup(); Repaint(); }
    }

    void DrawBatchShakeFloat(string field, float value, bool mixed, string tooltip)
    {
        EditorGUI.showMixedValue = mixed;
        EditorGUI.BeginChangeCheck();
        string label = field == "Duration" ? "Duration (s)" : field == "Frequency" ? "Frequency (Hz)" : field;
        float next = EditorGUILayout.DelayedFloatField(new GUIContent(label, tooltip), value);
        RememberBatchShakeField(field);
        if (EditorGUI.EndChangeCheck()) ApplySelectedShake(field, next);
    }

    void RememberBatchShakeField(string field)
    {
        if (Event.current.type == EventType.Repaint) batchShakeControlRects[field] = LastControlWindowRect();
    }
}
#endif
