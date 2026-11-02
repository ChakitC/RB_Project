#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

internal static class HitLagAuthoringGUI
{
    internal static void Draw(SerializedProperty step, Action preview)
    {
        var enabled = step.FindPropertyRelative("hitLagEnabled");
        EditorGUI.BeginChangeCheck();
        bool nextEnabled = EditorGUILayout.Toggle("Enable Hit Lag", enabled.boolValue);
        if (EditorGUI.EndChangeCheck()) SetEnabled(step, nextEnabled);
        Float(step.FindPropertyRelative("hitLagDuration"), "Duration (s)", 0, float.MaxValue);
        Float(step.FindPropertyRelative("hitLagTimeScale"), "Time Scale", .01f, 1);
        var mode = step.FindPropertyRelative("hitLagUseCurve");
        EditorGUI.BeginChangeCheck();
        int next = EditorGUILayout.Popup("Mode", mode.boolValue ? 1 : 0, new[] { "Constant", "Curve" });
        if (EditorGUI.EndChangeCheck()) mode.boolValue = next == 1;
        if (mode.boolValue) EditorGUILayout.PropertyField(step.FindPropertyRelative("hitLagCurve"), new GUIContent("Curve"));
        GUILayout.Label("On successful damage, once per Hit. Duration uses real seconds. Lower Time Scale = stronger slowdown. Curve: X = time 0–1; Y = slowdown blend (0 normal, 1 full). Empty = constant. Camera shake continues in real time.", EditorStyles.wordWrappedMiniLabel);
        if (GUILayout.Button("Preview Hit Lag"))
        {
            step.serializedObject.ApplyModifiedProperties();
            preview?.Invoke();
        }
    }

    internal static void SetEnabled(SerializedProperty step, bool enabled)
    {
        step.FindPropertyRelative("hitLagEnabled").boolValue = enabled;
        if (!enabled) return;
        var duration = step.FindPropertyRelative("hitLagDuration");
        var scale = step.FindPropertyRelative("hitLagTimeScale");
        if (!float.IsFinite(duration.floatValue) || duration.floatValue <= 0) duration.floatValue = .06f;
        if (!float.IsFinite(scale.floatValue) || scale.floatValue <= 0) scale.floatValue = .05f;
    }

    static void Float(SerializedProperty property, string label, float min, float max)
    {
        EditorGUI.BeginChangeCheck();
        float next = EditorGUILayout.DelayedFloatField(label, property.floatValue);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(next)) property.floatValue = Mathf.Clamp(next, min, max);
    }
}
#endif
