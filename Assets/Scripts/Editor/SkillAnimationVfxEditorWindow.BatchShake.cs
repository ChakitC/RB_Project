#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    sealed class BatchShakeValues
    {
        internal bool enabled;
        internal float strength, duration, frequency;
        internal CameraShakeStrengthMode mode;
        internal AnimationCurve curve;
    }

    readonly Dictionary<string, Rect> batchShakeControlRects = new();

    internal List<EventDetailsTarget> CollectSelectedShakeTargets(IAnimationVfxTimelineSource source) =>
        CollectEventTargets(source).Where(t => t.Hit || ((SkillVfxAuthoringEntry)t.Owner).RequiresPrefab).ToList();

    static BatchShakeValues ReadBatchShake(EventDetailsTarget target)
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
        return ApplyShakeField(CurrentShakeTargets(), field, value);
    }

    List<EventDetailsTarget> CurrentShakeTargets()
    {
        string previous = authoringTarget?.ActiveAuthoringEntryId;
        try { return CollectSelectedShakeTargets(SelectedSource()); }
        finally { if (authoringTarget) authoringTarget.SetActiveAuthoringEntry(previous); }
    }

    bool ApplyShakeField(List<EventDetailsTarget> targets, string field, object value)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (field != "Enable" && field != "Strength" && field != "Duration" && field != "Frequency" &&
            field != "StrengthMode" && field != "StrengthCurve") return false;
        if (value is float number && !float.IsFinite(number)) return false;
        if (targets.Count == 0) return false;
        bool changed = false;
        bool applied = EditSelection("Edit Selected Camera Shake " + field, () =>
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
        });
        return applied && changed;
    }

    void DrawBatchCameraShake(List<EventDetailsTarget> targets)
    {
        if (Event.current.type == EventType.Repaint) batchShakeControlRects.Clear();
        if (targets.Count > 0)
        {
            GUILayout.Label($"Camera Shake ({targets.Count})", EditorStyles.boldLabel);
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
                    if (EditorGUI.EndChangeCheck()) ApplyShakeField(targets, "Enable", enabled);
                    DrawBatchShakeFloat(targets, "Strength", first.strength, values.Any(v => !v.strength.Equals(first.strength)), "0 disables shake after confirmation.");
                    DrawBatchShakeFloat(targets, "Duration", first.duration, values.Any(v => !v.duration.Equals(first.duration)), "Seconds. 0 uses the default 0.2 seconds.");
                    DrawBatchShakeFloat(targets, "Frequency", first.frequency, values.Any(v => !v.frequency.Equals(first.frequency)), "Cycles per second (Hz). 0 uses the original pulse.");
                    EditorGUI.showMixedValue = values.Any(v => v.mode != first.mode);
                    EditorGUI.BeginChangeCheck();
                    var mode = (CameraShakeStrengthMode)EditorGUILayout.EnumPopup("Strength Mode", first.mode);
                    RememberBatchShakeField("StrengthMode");
                    if (EditorGUI.EndChangeCheck()) ApplyShakeField(targets, "StrengthMode", mode);
                    // Keep Curve editable even when modes differ or shake is off.
                    // Editing it never silently changes the mode or Enable state.
                    EditorGUI.showMixedValue = values.Any(v => !ShakeCurvesMatch(first.curve, v.curve));
                    EditorGUI.BeginChangeCheck();
                    var curve = EditorGUILayout.CurveField(new GUIContent("Curve", "Used in Curve mode. X = normalized time; Y = strength multiplier."), first.curve ?? new AnimationCurve());
                    RememberBatchShakeField("StrengthCurve");
                    if (EditorGUI.EndChangeCheck()) ApplyShakeField(targets, "StrengthCurve", curve);
                }
            }
            finally { EditorGUI.showMixedValue = previousMixed; }
            GUILayout.Label("Mixed values show —. Enter or leave a numeric field to apply. Curve mode uses a 1 → 0 fade when Curve is empty.", EditorStyles.wordWrappedMiniLabel);
        }

    }

    void DrawBatchShakeFloat(List<EventDetailsTarget> targets, string field, float value, bool mixed, string tooltip)
    {
        EditorGUI.showMixedValue = mixed;
        EditorGUI.BeginChangeCheck();
        string label = field == "Duration" ? "Duration (s)" : field == "Frequency" ? "Frequency (Hz)" : field;
        float next = EditorGUILayout.DelayedFloatField(new GUIContent(label, tooltip), value);
        RememberBatchShakeField(field);
        if (EditorGUI.EndChangeCheck()) ApplyShakeField(targets, field, next);
    }

    void RememberBatchShakeField(string field)
    {
        if (Event.current.type == EventType.Repaint) batchShakeControlRects[field] = LastControlWindowRect();
    }
}
#endif
