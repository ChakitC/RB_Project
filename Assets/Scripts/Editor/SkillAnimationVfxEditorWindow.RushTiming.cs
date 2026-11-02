#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    bool TryGetRushTiming(IAnimationVfxTimelineSource source, out TargetRushTimelineTiming timing)
    {
        timing = default;
        if (source?.EntryId != SkillTargetRushSettings.LoopEntry) return false;
        return TargetRushTimelineTiming.TryCreate(source.SourceAsset as SkillDefinition, source.Transition, out timing);
    }

    List<string> RushTimingWarnings(IAnimationVfxTimelineSource source)
    {
        var warnings = new List<string>();
        if (!TryGetRushTiming(source, out var timing)) return warnings;
        if (parrySession != null && parrySession.IsEnabled)
            for (int i = 0; i < parrySession.WindowCount; i++)
                if (parrySession.windows[i].phase == SkillAnimationPhase.Loop)
                {
                    string warning = timing.WindowWarning(parrySession.StartAt(i), parrySession.EndAt(i));
                    if (warning != null) warnings.Add($"Window {i + 1}: {warning}");
                }
        int vfx = 0, audio = 0;
        var events = source.Transition.Events;
        for (int i = 0; i < events.Count; i++)
            if (events.GetName(i) == CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx) &&
                !timing.Reaches(events[i].normalizedTime)) vfx++;
        var cues = (source as IAnimationAudioTimelineSource)?.AudioTrack?.cues;
        if (cues != null)
            foreach (var cue in cues) if (cue != null && !timing.Reaches(cue.normalizedTime)) audio++;
        if (vfx + audio > 0)
            warnings.Add($"After Expected Hit: {vfx} VFX and {audio} AudioCue marker(s) will not run during normal travel. Parry can alter playback; phase loops still stop on exit.");
        return warnings;
    }

    void DrawRushTimingSummary(IAnimationVfxTimelineSource source)
    {
        if (!TryGetRushTiming(source, out var timing)) return;
        EditorGUILayout.HelpBox($"Normal travel: {timing.TravelSeconds:0.###}s → Expected Hit · Loop cycle: {timing.CycleSeconds:0.###}s · " +
            $"arrival at {timing.ArrivalNormalized * 100f:0.##}% of Loop. Grey = outside normal travel. " +
            "This is a full-clip preview, not a movement simulation. Near targets can skip Loop; accepted Parry can change the phase timing.", MessageType.Info);
        var warnings = RushTimingWarnings(source);
        if (ShowingAllEntries && float.IsFinite(source.Transition.NormalizedStartTime) && source.Transition.NormalizedStartTime > 0f)
            warnings.Add("Gameplay starts Loop at zero, but this full-clip preview has a nonzero Loop start. The All travel overlay is hidden; set Loop start to zero to align the ruler with gameplay.");
        if (warnings.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", warnings), MessageType.Warning);
    }

    // Overlay only: retains the full clip, event identities, dragging, and preview-cycle settings.
    void DrawRushTravelOverlay(Rect visible, IAnimationVfxTimelineSource source,
        Func<float, float> x, float offset, float shownDuration)
    {
        if (!TryGetRushTiming(source, out var timing)) return;
        float boundary = x(offset + timing.TravelSeconds);
        float right = Mathf.Min(visible.xMax, x(offset + shownDuration));
        float left = Mathf.Max(visible.xMin, boundary);
        if (right > left)
            EditorGUI.DrawRect(new Rect(left, RulerHeight, right - left, visible.height - RulerHeight), new Color(.08f, .08f, .08f, .55f));
        if (boundary < visible.xMin || boundary > right || timing.TravelSeconds > shownDuration) return;
        var color = new Color(1f, .8f, .25f);
        EditorGUI.DrawRect(new Rect(boundary, RulerHeight, 2, visible.height - RulerHeight), color);
        float width = Mathf.Min(230, visible.width);
        var label = new Rect(Mathf.Clamp(boundary + 4, visible.xMin, visible.xMax - width), RulerHeight + 3, width, 19);
        EditorGUI.DrawRect(label, new Color(.18f, .16f, .08f));
        GUI.Label(label, new GUIContent($"Expected Hit · Loop +{timing.TravelSeconds:0.###}s",
            "Normal travel ends here. This is not the Hit clip's position in the full-clip preview. Pause/world slow use the actor clock; Parry or a nearby target can change the sequence."), EditorStyles.whiteMiniLabel);
    }

    void DrawAllRushTravelOverlay(Rect visible, TargetRushTimelineSequence sequence, Func<float, float> x)
    {
        var segment = sequence.Segments.Find(s => s.Id == SkillTargetRushSettings.LoopEntry);
        if (segment == null || segment.Start > 0f) return;
        DrawRushTravelOverlay(visible, segment.Source, x, segment.Offset, segment.Duration);
    }

    void DrawSingleRushTravelOverlay(Rect visible, IAnimationVfxTimelineSource source)
    {
        if (!TryGetRushTiming(source, out var timing)) return;
        DrawRushTravelOverlay(visible, source, seconds => viewport.ToPixel(visible, seconds / timing.CycleSeconds), 0f, timing.CycleSeconds);
    }

    void DrawRushParryTiming(IAnimationVfxTimelineSource source, int index)
    {
        if (!TryGetRushTiming(source, out var timing)) return;
        var warning = timing.WindowWarning(parrySession.StartAt(index), parrySession.EndAt(index));
        if (warning != null) EditorGUILayout.HelpBox(warning, MessageType.Warning);
        bool canCover = parrySession.CanCoverRushTravel(index, timing.CoverEnd, out string reason);
        using (new EditorGUI.DisabledScope(!canCover))
            if (GUILayout.Button(new GUIContent("Cover Rush Travel", reason ??
                $"Set Open to 0 and Close to {timing.CoverEnd * 100f:0.##}% of Loop. Changes the draft only; Save All to apply.")))
                CoverRushTravel(source, index);
        if (!canCover) GUILayout.Label(reason, EditorStyles.wordWrappedMiniLabel);
    }

    bool CoverRushTravel(IAnimationVfxTimelineSource source, int index)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !TryGetRushTiming(source, out var timing) ||
            !parrySession.CanCoverRushTravel(index, timing.CoverEnd, out _)) return false;
        PausePreview(); EndParryDrag(); EndAllMarkerDrag();
        parrySession.SetRange(index, 0f, timing.CoverEnd);
        UpdateAuthoringDirtyState(); Repaint(); return true;
    }
}
#endif
