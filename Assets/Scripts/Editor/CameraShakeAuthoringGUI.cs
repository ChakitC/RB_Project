#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

internal static class CameraShakeAuthoringGUI
{
    internal static bool IsEnabled(SerializedProperty strength, SerializedProperty disabled) =>
        !disabled.boolValue && float.IsFinite(strength.floatValue) && strength.floatValue > 0f;

    internal static void SetEnabled(SerializedProperty strength, SerializedProperty disabled, bool enabled)
    {
        disabled.boolValue = !enabled;
        if (enabled && (!float.IsFinite(strength.floatValue) || strength.floatValue <= 0f)) strength.floatValue = 1f;
    }

    internal static bool DrawToggle(Rect rect, SerializedProperty strength, SerializedProperty disabled)
    {
        bool enabled = IsEnabled(strength, disabled);
        EditorGUI.BeginChangeCheck();
        bool next = EditorGUI.ToggleLeft(rect, new GUIContent("Enable Camera Shake",
            "Show the timeline marker and enable camera shake. Turning off keeps the strength and duration."), enabled);
        if (EditorGUI.EndChangeCheck()) SetEnabled(strength, disabled, next);
        return next;
    }

    internal static Rect DrawLayout(SerializedProperty strength, SerializedProperty duration, SerializedProperty disabled,
        SerializedProperty frequency, SerializedProperty mode, SerializedProperty curve,
        string strengthLabel = "Strength", string durationLabel = "Duration (s)", SetAnimationVfxData previewTarget = null)
    {
        var rect = EditorGUILayout.GetControlRect();
        if (DrawToggle(rect, strength, disabled))
        {
            EditorGUILayout.DelayedFloatField(strength, new GUIContent(strengthLabel,
                "Larger values make the shake stronger. Press Enter or leave the field to apply. Confirming 0 disables shake."));
            EditorGUILayout.PropertyField(duration, new GUIContent(durationLabel, "0 uses the default 0.2 seconds."));
            EditorGUILayout.PropertyField(frequency, new GUIContent("Frequency (Hz)", "Shake cycles per second. 0 keeps the original single pulse."));
            DrawStrengthMode(EditorGUILayout.GetControlRect(), mode, curve);
            if (mode.enumValueIndex == (int)CameraShakeStrengthMode.Curve)
            {
                EditorGUILayout.PropertyField(curve, new GUIContent("Strength Curve"));
                GUILayout.Label("X: time 0–1. Y: strength multiplier. Empty curve = fade from 1 to 0.", EditorStyles.wordWrappedMiniLabel);
            }
            GUILayout.Label("Drag the shake marker to resize. Duration 0 = 0.2 seconds.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button(new GUIContent("Preview Shake", "Preview these draft settings through a temporary over-shoulder camera following this character.")))
                    CameraShakePreviewWindow.Open(strength, previewTarget);
        }
        return rect;
    }

    internal static void DrawStrengthMode(Rect rect, SerializedProperty mode, SerializedProperty curve)
    {
        EditorGUI.BeginChangeCheck();
        EditorGUI.PropertyField(rect, mode, new GUIContent("Strength Mode"));
        if (EditorGUI.EndChangeCheck() && mode.enumValueIndex == (int)CameraShakeStrengthMode.Curve &&
            (curve.animationCurveValue == null || curve.animationCurveValue.length == 0))
            curve.animationCurveValue = AnimationCurve.Linear(0f, 1f, 1f, 0f);
    }
}
#endif
