#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    SkillHitboxTimingGuide? hitboxTimingGuide;
    readonly List<string> hitboxTimingIssues = new();
    Rect hitboxTimingNoticeRect;

    void RefreshHitboxTimingGuide(IAnimationVfxTimelineSource source)
    {
        hitboxTimingGuide = null; hitboxTimingIssues.Clear();
        if (source?.SourceAsset is not SkillDefinition skill || timelineDraft == null) return;
        var working = timelineDraft.Working(skill);
        if (!SkillHitboxTimingGuide.TryCreate(working, out var guide)) return;
        hitboxTimingGuide = guide;
        SkillHitboxTimingGuide.CollectIssues(working, hitboxTimingIssues);
    }

    void DrawHitboxTimingGuide(IAnimationVfxTimelineSource source)
    {
        // Keep the layout tree stable during mouse events and Undo/Redo. GetSource
        // already merged the current Hitbox markers into the working transition.
        if (Event.current.type == EventType.Layout) RefreshHitboxTimingGuide(source);
        if (!hitboxTimingGuide.HasValue) return;
        var guide = hitboxTimingGuide.Value;
        var working = timelineDraft.Working((SkillDefinition)source.SourceAsset);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            string arrival = guide.HasArrival ? $"Arrival {guide.Arrival * guide.ClipSeconds:0.###}s  ·  " : "";
            GUILayout.Label($"Hit timing  ·  {arrival}Cast Point {guide.CastPoint * guide.ClipSeconds:0.###}s  ·  HitStart from {guide.MinimumStart * guide.ClipSeconds:0.###}s",
                EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("Hitbox runs automatically during Play Hit blend. Yellow = arrival, not a limit. Red = before Cast Point. Ruler uses Hit clip time.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Cast Point (s)", "When the hitbox payload is armed, in Hit clip seconds. Must be at or before HitStart."), GUILayout.Width(85));
                EditorGUI.BeginChangeCheck();
                float cast = EditorGUILayout.DelayedFloatField(working.GetCastPointNormalized() * guide.ClipSeconds, GUILayout.Width(75));
                bool changedCast = EditorGUI.EndChangeCheck();
                float lead = working.TargetRush.hitBlendLeadTime;
                bool changedLead = false;
                if (guide.HasArrival)
                {
                    GUILayout.Label(new GUIContent("Blend Lead (s)", "Actor-clock seconds of Hit playback before arrival, clamped to Travel Duration. Hitbox markers in this interval run automatically."), GUILayout.Width(90));
                    EditorGUI.BeginChangeCheck();
                    lead = EditorGUILayout.DelayedFloatField(lead, GUILayout.Width(75));
                    changedLead = EditorGUI.EndChangeCheck();
                }
                GUILayout.Label("Draft · Save All to apply", EditorStyles.miniLabel);
                if (changedCast || changedLead) SetHitboxTiming(source, cast, lead);
            }
            if (hitboxTimingIssues.Count > 0)
            {
                string extra = hitboxTimingIssues.Count > 1 ? $" (+{hitboxTimingIssues.Count - 1} timing issues)" : "";
                EditorGUILayout.HelpBox("Cannot save: " + hitboxTimingIssues[0] + extra +
                    "\nMove the hit window later, or adjust Cast Point / Blend Lead above.", MessageType.Error);
                if (Event.current.type == EventType.Repaint) hitboxTimingNoticeRect = GUILayoutUtility.GetLastRect();
            }
            else hitboxTimingNoticeRect = default;
        }
    }

    void SetHitboxTiming(IAnimationVfxTimelineSource source, float castSeconds, float leadSeconds)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || source?.SourceAsset is not SkillDefinition skill || timelineDraft == null ||
            !float.IsFinite(castSeconds) || !float.IsFinite(leadSeconds)) return;
        var working = timelineDraft.Working(skill);
        if (!SkillHitboxTimingGuide.TryCreate(working, out var guide)) return;
        PausePreview();
        timelineDraft.Record(source, "Edit Hitbox Cast / Blend Timing");
        working.castPointNormalized = Mathf.Clamp(castSeconds / guide.ClipSeconds, 0f, .999f);
        working.TargetRush.hitBlendLeadTime = Mathf.Max(.001f, leadSeconds);
        timelineSaveError = null; hitboxValidationDirty = true;
        UpdateAuthoringDirtyState(); Repaint();
    }
}
#endif
