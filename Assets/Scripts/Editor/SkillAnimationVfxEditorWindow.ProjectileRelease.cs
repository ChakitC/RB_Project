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

    void DuplicateRelease(IAnimationVfxTimelineSource source, ProjectileReleaseMarker original)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var skill = ReleaseSkill(source);
        if (!skill || !skill.projectileReleases.Contains(original)) return;
        var clip = GetClip(source);
        float frames = AnimationTimelineViewport.HasFrames(clip) ? clip.length * clip.frameRate : 100f;
        float start = skill.skillClip.NormalizedStartTime;
        float end = skill.skillClip.Events?.NormalizedEndTime ?? float.NaN;
        int first = Mathf.CeilToInt((float.IsFinite(start) ? Mathf.Max(0f, start) : 0f) * frames);
        int last = Mathf.FloorToInt(.999f * frames);
        if (float.IsFinite(end)) last = Mathf.Min(last, Mathf.CeilToInt(end * frames) - 1);
        int from = Mathf.RoundToInt(original.normalizedTime * frames);
        foreach (int direction in new[] { 1, -1 })
        {
            for (int frame = from + direction; frame >= first && frame <= last; frame += direction)
            {
                if (skill.projectileReleases.Exists(m => m != null && Mathf.RoundToInt(m.normalizedTime * frames) == frame)) continue;
                timelineDraft.Record(source, "Duplicate ProjectileRelease");
                var copy = timelineDraft.DuplicateRelease((SkillDefinition)source.SourceAsset, original, frame / frames);
                parrySession?.DuplicateReleaseWindow(original, copy);
                selectedRelease = copy.id;
                selectedLaneIndex = FindTrack(TrackKind.ProjectileRelease);
                selectedEventId = null;
                selectedEventCutscene = false;
                ClearMarkerGroup();
                CleanupParryPositionPreview();
                ScrubTo(copy.normalizedTime);
                UpdateAuthoringDirtyState();
                Repaint();
                return;
            }
        }
        ShowNotification(new GUIContent("No free frame in the playable clip for another release."));
    }

    void AddReleaseContextItems(GenericMenu menu, IAnimationVfxTimelineSource source, Rect row, Vector2 mouse, float time)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var skill = ReleaseSkill(source);
        if (!skill) return;
        var releases = skill.projectileReleases;
        var hits = releases.FindAll(m => m != null && MarkerHit(GetMarkerRect(row, m.normalizedTime), mouse));
        foreach (var marker in hits)
        {
            string label = hits.Count == 1 ? "Duplicate ProjectileRelease" :
                $"Duplicate ProjectileRelease/Release {releases.IndexOf(marker) + 1} ({marker.normalizedTime:P1})";
            menu.AddItem(new GUIContent(label), false, () => DuplicateRelease(source, marker));
        }
        menu.AddItem(new GUIContent("Add ProjectileRelease Here"), false, () => AddRelease(source, time));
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
        if (GUILayout.Button("Duplicate ProjectileRelease"))
        {
            DuplicateRelease(source, marker);
            return;
        }
        EditorGUI.BeginChangeCheck();
        float distance = EditorGUILayout.DelayedFloatField(new GUIContent("Preview impact distance (m)",
            "0 = Auto. Places the preview plane about 0.6 seconds from the muzzle at launch speed. Enter metres to set a fixed distance."), projectileImpactDistance);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(distance))
        {
            projectileImpactDistance = Mathf.Max(0f, distance);
            RequestScrubSample(false);
        }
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
        timelineDraft.ForgetPendingRelease((SkillDefinition)source.SourceAsset, marker);
        ReleaseSkill(source).projectileReleases.Remove(marker);
        selectedRelease = null;
        CleanupParryPositionPreview();
        UpdateAuthoringDirtyState();
    }
}
#endif
