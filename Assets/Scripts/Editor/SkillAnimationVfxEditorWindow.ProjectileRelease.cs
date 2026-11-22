#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    string selectedRelease;
    int releaseDragControl;

    SkillDefinition ReleaseSkill(IAnimationVfxTimelineSource source)
    {
        if (source?.SourceAsset is not SkillDefinition skill || source.EntryId != "main") return null;
        var working = timelineDraft?.Working(skill);
        return working != null && working.SupportsProjectileReleases ? working : null;
    }

    void AddRelease(IAnimationVfxTimelineSource source, float time)
    {
        var skill = ReleaseSkill(source);
        if (skill == null) return;
        timelineDraft.Record(source, "Add ProjectileRelease");
        var marker = new ProjectileReleaseMarker { id = Guid.NewGuid().ToString("N"), normalizedTime = SnapTime(source, time, .999f) };
        if (!skill.HasProjectileReleases && parrySession?.IsEnabled == true &&
            parrySession.mode == DefensiveParryMode.Projectile && parrySession.WindowCount == 1)
        {
            Undo.RegisterCompleteObjectUndo(parrySession, "Bind Existing Projectile Parry Window");
            parrySession.windows[0].projectileReleaseId = marker.id;
        }
        skill.projectileReleases.Add(marker);
        selectedRelease = marker.id;
        selectedLaneIndex = FindTrack(TrackKind.ProjectileRelease);
        selectedEventId = null;
        UpdateAuthoringDirtyState();
        Repaint();
    }

    void DrawReleaseTrack(Rect area, IAnimationVfxTimelineSource source)
    {
        int lane = FindTrack(TrackKind.ProjectileRelease);
        if (lane < 0) return;
        var skill = ReleaseSkill(source);
        if (skill == null) return;
        Rect row = GetTrackContentRect(area, lane);
        var e = Event.current;
        int control = GUIUtility.GetControlID(FocusType.Passive);
        foreach (var marker in skill.projectileReleases)
        {
            var rect = GetMarkerRect(row, marker.normalizedTime);
            DrawMarker(rect, Color.cyan, "Release");
            if (Application.isPlaying || e.type != EventType.MouseDown || e.button != 0 || !MarkerHit(rect, e.mousePosition)) continue;
            PausePreview();
            selectedRelease = marker.id;
            selectedLaneIndex = lane;
            selectedEventId = null;
            timelineDraft.Record(source, "Move ProjectileRelease");
            GUIUtility.hotControl = releaseDragControl = control;
            e.Use();
        }
        if (control != releaseDragControl || GUIUtility.hotControl != control) return;
        if (e.type == EventType.MouseDrag)
        {
            var marker = skill.projectileReleases.Find(m => m.id == selectedRelease);
            if (marker != null) marker.normalizedTime = SnapTime(source, MouseToNormalized(row, e.mousePosition.x), .999f);
            UpdateAuthoringDirtyState();
            e.Use();
        }
        if (e.type == EventType.MouseUp)
        { GUIUtility.hotControl = releaseDragControl = 0; e.Use(); }
    }

    void DrawReleaseDetails(IAnimationVfxTimelineSource source)
    {
        var skill = ReleaseSkill(source);
        if (skill == null) return;
        using var disabled = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
        if (GUILayout.Button("Add ProjectileRelease at Playhead")) AddRelease(source, normalizedTime);
        var marker = skill.projectileReleases.Find(m => m.id == selectedRelease);
        if (marker == null) return;
        float time = DrawTimeFields(marker.normalizedTime, GetClip(source));
        if (time != marker.normalizedTime)
        {
            timelineDraft.Record(source, "Move ProjectileRelease");
            marker.normalizedTime = SnapTime(source, time, .999f);
            UpdateAuthoringDirtyState();
        }
        DrawLaunchPositions(source, marker.normalizedTime, marker);
        if (parrySession != null)
        {
            int index = parrySession.windows.FindIndex(w => w.projectileReleaseId == marker.id);
            bool enabled = parrySession.IsEnabled && index >= 0;
            using (new EditorGUI.DisabledScope(parrySession.IsEnabled && parrySession.mode != DefensiveParryMode.Projectile))
            {
                if (EditorGUILayout.Toggle("Parry Window", enabled) != enabled)
                { parrySession.ToggleReleaseWindow(marker, !enabled); UpdateAuthoringDirtyState(); }
            }
            if (enabled && index < parrySession.WindowCount && parrySession.IsEnabled)
            {
                float from = EditorGUILayout.Slider("Open", parrySession.StartAt(index), 0f, 1f);
                float to = EditorGUILayout.Slider("Close", parrySession.EndAt(index), from, 1f);
                if (from != parrySession.StartAt(index) || to != parrySession.EndAt(index))
                { parrySession.SetRange(index, from, to); UpdateAuthoringDirtyState(); }
            }
        }
        if (GUILayout.Button("Delete ProjectileRelease")) DeleteRelease(source, marker);
    }

    void DeleteRelease(IAnimationVfxTimelineSource source, ProjectileReleaseMarker marker)
    {
        timelineDraft.Record(source, "Delete ProjectileRelease");
        parrySession?.ToggleReleaseWindow(marker, false);
        ReleaseSkill(source).projectileReleases.Remove(marker);
        selectedRelease = null;
        UpdateAuthoringDirtyState();
    }
}
#endif
