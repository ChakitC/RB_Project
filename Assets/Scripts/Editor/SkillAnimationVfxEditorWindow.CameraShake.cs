#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    // Shake endpoints share the upper strip of their owning Hit/VFX lane, like Parry Impact.
    readonly List<CameraShakeRow> cameraShakeRows = new();
    readonly Dictionary<string, Rect> cameraShakeHandleRects = new();
    string cameraShakeDragKey;
    int cameraShakeDragControl, cameraShakeUndoGroup;
    float cameraShakeDragDuration, cameraShakeMouseX;
    bool cameraShakeDidDrag;
    string selectedCameraShakeKey;

    readonly struct CameraShakeRow
    {
        public readonly UnityEngine.Object Owner;
        public readonly string Path, Label, EventId, Entry;
        public readonly float Start;
        public readonly AnimationClip Clip;
        public readonly bool Hit, Cutscene, HitLag;
        public string Key => Owner.GetInstanceID() + ":" + Path;
        public CameraShakeRow(UnityEngine.Object owner, string path, string label, float start,
            IAnimationVfxTimelineSource source, string eventId, bool hit, bool cutscene, bool hitLag = false)
        {
            Owner = owner; Path = path; Label = label; Start = start; Clip = GetClip(source);
            EventId = eventId; Entry = source.EntryId; Hit = hit; Cutscene = cutscene;
            HitLag = hitLag;
        }
    }

    void BuildCameraShakeRows(IAnimationVfxTimelineSource source)
    {
        cameraShakeRows.Clear();
        AddCameraShakeRows(source, false);
        if (!hitboxMode && !ShowingAllEntries && _cutsceneSkillFraction > 0)
            AddCameraShakeRows(timelineDraft?.Source("cutscene"), true);
        if (cameraShakeDragControl != 0 && !cameraShakeRows.Exists(r => r.Key == cameraShakeDragKey)) EndCameraShakeDrag();
    }

    void AddCameraShakeRows(IAnimationVfxTimelineSource source, bool cutscene)
    {
        if (source == null || GetClip(source) == null) return;
        if (!cutscene && hitboxSession != null && hitboxSession.skill == source.SourceAsset && source.EntryId == hitboxSourceEntry)
        {
            for (int p = 0; p < hitboxSession.payloads.Count; p++)
            {
                var payload = hitboxSession.payloads[p];
                if (hitboxMode && payload != hitboxPanel.Selected(hitboxSession)) continue;
                for (int step = 0; step < payload.startIds.Count && step < payload.steps.Count; step++)
                {
                    string hitId = payload.startIds[step];
                    var marker = hitboxSession.markers.Find(m => m.id == hitId);
                    if (marker == null) continue;
                    if (payload.steps[step].HitLagEnabled)
                        cameraShakeRows.Add(new CameraShakeRow(hitboxSession,
                            $"payloads.Array.data[{p}].steps.Array.data[{step}].hitLagDuration", $"Hit {step + 1}",
                            marker.time, source, "hit:" + hitId, true, false, true));
                    if (!payload.steps[step].CameraShakeEnabled) continue;
                    cameraShakeRows.Add(new CameraShakeRow(hitboxSession,
                        $"payloads.Array.data[{p}].steps.Array.data[{step}].cameraShakeDuration",
                        $"Hit {step + 1}" + (hitboxSession.payloads.Count > 1 ? $".{p + 1}" : ""),
                        marker.time, source, "hit:" + hitId, true, false));
                }
            }
        }
        if (!hitboxMode && authoringTarget != null && timelineDraft != null)
        {
            var events = source.Transition?.SerializedEvents;
            if (events?.Names == null) return;
            string previous = authoringTarget.ActiveAuthoringEntryId;
            try
            {
                int cue = 0;
                authoringTarget.SetActiveAuthoringEntry(source.EntryId);
                for (int index = 0; index < events.Names.Length && index < events.NormalizedTimes.Length - 1; index++)
                {
                    if (events.Names[index]?.name != "Vfx") continue;
                    var slot = authoringTarget.FindSlot(cue++);
                    if (slot != null)
                    {
                        var entries = slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
                        for (int i = 0; i < entries.Length; i++)
                        {
                            if (!entries[i].RequiresPrefab || !entries[i].CameraShakeEnabled) continue;
                            cameraShakeRows.Add(new CameraShakeRow(entries[i], "cameraShakeDuration",
                                $"VFX {cue}" + (entries.Length > 1 ? $".{i + 1}" : ""), events.NormalizedTimes[index],
                                source, timelineDraft.IdAt(source, index), false, cutscene));
                        }
                    }
                }
            }
            finally { authoringTarget.SetActiveAuthoringEntry(previous); }
        }
    }

    bool HasCameraShakeAbove(CombatTimelineEventName kind) => cameraShakeRows.Exists(r => r.Hit
        ? kind == CombatTimelineEventName.HitStart || kind == CombatTimelineEventName.HitEnd : kind == CombatTimelineEventName.Vfx);

    Rect CameraShakeEventMarker(Rect marker, CombatTimelineEventName kind)
    {
        if (HasCameraShakeAbove(kind)) marker.yMin += 11;
        return marker;
    }

    void DrawCameraShakeTracks(Rect area)
    {
        for (int i = 0; i < cameraShakeRows.Count; i++)
        {
            var binding = cameraShakeRows[i];
            int track = GetTrackIndex(binding.Hit ? CombatTimelineEventName.HitStart : CombatTimelineEventName.Vfx);
            if (track < 0) continue;
            var row = GetTrackContentRect(area, track);
            float fraction = binding.Cutscene ? _cutsceneSkillFraction : 1f - _cutsceneSkillFraction;
            float offset = binding.Cutscene ? 0 : _cutsceneSkillFraction;
            float startX = row.x + row.width * (offset + binding.Start * fraction);
            DrawCameraShakeDuration(binding, row, startX, row.width * fraction / binding.Clip.length,
                area.x + LabelWidth, area.xMax);
        }
    }

    void DrawHitboxCameraShakeTrack(Rect area, string hitId)
    {
        for (int i = 0; i < cameraShakeRows.Count; i++)
        {
            var binding = cameraShakeRows[i];
            if (!binding.Hit || binding.EventId != "hit:" + hitId) continue;
            var row = new Rect(area.x + 100, area.y, Mathf.Max(1, area.width - 112), area.height);
            var content = viewport.Content(row);
            DrawCameraShakeDuration(binding, row, content.x + content.width * binding.Start,
                content.width / binding.Clip.length, row.xMin, row.xMax);
        }
    }

    void DrawCameraShakeDuration(CameraShakeRow binding, Rect row, float startX, float pixelsPerSecond, float left, float right)
    {
        if (binding.Owner == null || pixelsPerSecond <= 0 || right - left < 12) return;
        using var so = new SerializedObject(binding.Owner);
        var duration = so.FindProperty(binding.Path);
        if (duration == null) return;
        if (binding.HitLag)
        {
            if (startX < left || startX > right - 10) return;
            var marker = new Rect(startX, row.y + 2, Mathf.Min(100, right - startX), 12);
            EditorGUI.DrawRect(new Rect(marker.x, marker.y + 2, 7, 7), new Color(1, .78f, .15f));
            GUI.Label(new Rect(marker.x + 9, marker.y - 2, marker.width - 9, 16),
                new GUIContent($"Lag {duration.floatValue:0.###}s", "Hit Lag on successful damage. Duration is real time, not animation time. Edit it in Hit Lag details."), EditorStyles.miniLabel);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && marker.Contains(Event.current.mousePosition))
            { SelectCameraShake(binding); Event.current.Use(); Repaint(); }
            return;
        }
        var strength = so.FindProperty(binding.Path.Replace("cameraShakeDuration", "cameraShakeStrength"));
        float seconds = float.IsFinite(duration.floatValue) && duration.floatValue > 0 ? duration.floatValue : .2f;
        bool enabled = strength != null && float.IsFinite(strength.floatValue) && strength.floatValue > 0;
        float endX = startX + seconds * pixelsPerSecond;
        bool clipped = endX > right - 5;
        // Keep an overflowing endpoint reachable. Relative dragging preserves its full duration,
        // even when the shake extends beyond the clip or the zoomed viewport.
        float handleX = Mathf.Clamp(endX, left + 5, right - 5);
        var handle = new Rect(handleX - 5, row.y + 3, 10, 10);
        var color = enabled ? new Color(1f, .35f, .65f) : new Color(.5f, .43f, .47f);
        if (selectedCameraShakeKey == binding.Key)
            EditorGUI.DrawRect(new Rect(handle.x - 1, handle.y - 1, 12, 12), Color.white);
        EditorGUI.DrawRect(handle, color);
        string caption = $"{binding.Label} Shake {seconds:0.###}s{(clipped ? " →" : "")}{(enabled ? "" : " · Off")}";
        string tooltip = binding.Label + "\nDrag the pink end handle to change shake duration. The start follows the event.\n" +
            "Hit: begins on successful damage. VFX: begins on spawn.\nAlt: bypass frame snap. Strength 0: off.\n" +
            (clipped ? "The full duration extends beyond this view; dragging adjusts it relative to its current value." : "");
        float captionWidth = Mathf.Min(185, EditorStyles.miniLabel.CalcSize(new GUIContent(caption)).x + 3);
        float captionX = handleX + 8 + captionWidth < right ? handleX + 8 : Mathf.Max(left + 4, handleX - captionWidth - 8);
        GUI.Label(new Rect(captionX, row.y - 1, captionWidth, 16), new GUIContent(caption, tooltip), EditorStyles.miniLabel);
        GUI.Label(handle, new GUIContent("", tooltip));
        if (Event.current.type == EventType.Repaint)
            cameraShakeHandleRects[binding.Key] = new Rect(GUIUtility.GUIToScreenPoint(handle.position) - windowGuiOrigin, handle.size);

        var e = Event.current;
        int control = GUIUtility.GetControlID(binding.Key.GetHashCode(), FocusType.Passive);
        if (!GUI.enabled || EditorApplication.isPlayingOrWillChangePlaymode) { EndCameraShakeDrag(); return; }
        EditorGUIUtility.AddCursorRect(handle, MouseCursor.ResizeHorizontal);
        if ((e.type == EventType.MouseDown && e.button == 0 || e.type == EventType.ContextClick) && handle.Contains(e.mousePosition))
        {
            var point = GUIUtility.GUIToScreenPoint(e.mousePosition) - windowGuiOrigin;
            var overlaps = cameraShakeRows.Where(r => cameraShakeHandleRects.TryGetValue(r.Key, out var rect) && rect.Contains(point)).ToArray();
            if (overlaps.Length > 1 && (e.type == EventType.ContextClick || !overlaps.Any(r => r.Key == selectedCameraShakeKey)))
            {
                var menu = new GenericMenu();
                foreach (var candidate in overlaps)
                {
                    var captured = candidate;
                    menu.AddItem(new GUIContent(captured.Entry + " / " + captured.Label + " / " + captured.Owner.name), false,
                        () => { SelectCameraShake(captured); Repaint(); });
                }
                menu.ShowAsContext(); e.Use(); return;
            }
            if (e.type == EventType.ContextClick) { SelectCameraShake(binding); e.Use(); Repaint(); return; }
            if (overlaps.Length > 1 && selectedCameraShakeKey != binding.Key) return;
            EndCameraShakeDrag(); PausePreview();
            SelectCameraShake(binding);
            cameraShakeDragKey = binding.Key; cameraShakeDragControl = control;
            cameraShakeDragDuration = seconds; cameraShakeMouseX = e.mousePosition.x; cameraShakeDidDrag = false;
            GUIUtility.hotControl = control; GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false;
            Undo.IncrementCurrentGroup(); cameraShakeUndoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Resize Camera Shake"); e.Use();
        }
        if (cameraShakeDragKey != binding.Key || cameraShakeDragControl == 0 || GUIUtility.hotControl != cameraShakeDragControl) return;
        if (e.type == EventType.MouseDrag)
        {
            cameraShakeDidDrag |= Mathf.Abs(e.mousePosition.x - cameraShakeMouseX) > 2f;
            if (cameraShakeDidDrag)
            {
                float next = cameraShakeDragDuration + (e.mousePosition.x - cameraShakeMouseX) / pixelsPerSecond;
                bool snap = viewport.snap && !e.alt && AnimationTimelineViewport.HasFrames(binding.Clip);
                next = snap ? Mathf.Max(1, Mathf.Round(next * binding.Clip.frameRate)) / binding.Clip.frameRate : Mathf.Max(.001f, next);
                if (float.IsFinite(next) && next != duration.floatValue)
                {
                    duration.floatValue = next;
                    so.ApplyModifiedProperties(); GUI.changed = true; UpdateAuthoringDirtyState(); Repaint();
                }
            }
            e.Use();
        }
        if (e.rawType == EventType.MouseUp) { EndCameraShakeDrag(); e.Use(); }
    }

    void SelectCameraShake(CameraShakeRow binding)
    {
        selectedCameraShakeKey = binding.Key;
        selectedEventId = binding.EventId; selectedEventCutscene = binding.Cutscene; selectedLaneIndex = -1;
        if (ShowingAllEntries) { allSelectedEntry = binding.Entry; allParrySelected = false; selectedAudioCue = -1; }
        if (hitboxMode && binding.Hit) hitboxPanel.SelectHit(hitboxSession, binding.EventId.Substring(4), false);
    }

    void EndCameraShakeDrag()
    {
        if (cameraShakeDragControl == 0) return;
        if (GUIUtility.hotControl == cameraShakeDragControl) GUIUtility.hotControl = 0;
        Undo.CollapseUndoOperations(cameraShakeUndoGroup);
        cameraShakeDragControl = 0; cameraShakeDragKey = null;
    }
}
#endif
