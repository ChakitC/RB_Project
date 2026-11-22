#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] bool boxSelectionMode;
    bool boxSelecting;
    int boxSelectionControl;
    Vector2 boxSelectionStart;
    IAnimationVfxTimelineSource boxSelectionSource;
    readonly List<string> boxSelectionBase = new();
    readonly List<(IAnimationVfxTimelineSource source, string id, Rect rect, bool cutscene)> boxMarkers = new();
    internal Rect BoxSelectionToggleRect { get; private set; }
    internal Rect BoxSelectionRect { get; private set; }

    void DrawBoxSelectionToggle()
    {
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            bool next = GUILayout.Toggle(boxSelectionMode, new GUIContent("Select",
                "ON: drag a box over empty event lanes to select markers. Ctrl/Shift adds to selection. OFF: drag to scrub the playhead. The ruler always scrubs."),
                EditorStyles.toolbarButton, GUILayout.Width(58));
            if (next != boxSelectionMode) { CancelBoxSelection(); boxSelectionMode = next; }
        }
        if (Event.current.type == EventType.Repaint) BoxSelectionToggleRect = LastControlWindowRect();
    }

    void AddBoxMarker(IAnimationVfxTimelineSource source, string id, Rect rect, bool cutscene)
    {
        if (boxSelectionMode && id != null) boxMarkers.Add((source, id, rect, cutscene));
    }

    void CancelBoxSelection()
    {
        if (boxSelecting && GUIUtility.hotControl == boxSelectionControl) GUIUtility.hotControl = 0;
        boxSelecting = false;
        boxSelectionSource = null;
        boxSelectionBase.Clear();
        BoxSelectionRect = default;
    }

    void HandleBoxSelection(Rect content, IAnimationVfxTimelineSource source, TargetRushTimelineSequence all = null)
    {
        int control = GUIUtility.GetControlID("TimelineBoxSelection".GetHashCode(), FocusType.Passive);
        if (!boxSelectionMode || EditorApplication.isPlayingOrWillChangePlaymode) { CancelBoxSelection(); return; }
        var e = Event.current;
        // Ruler and animation strip remain available for scrubbing in either mode.
        var lanes = content; lanes.yMin += RulerHeight + TrackHeight;
        if (e.type == EventType.MouseDown && e.button == 0 && lanes.Contains(e.mousePosition) && GUIUtility.hotControl == 0)
        {
            IAnimationVfxTimelineSource scope = source;
            if (all != null) scope = all.At(allViewport.ToTime(content, e.mousePosition.x) * all.Duration)?.Source;
            else if (_cutsceneSkillFraction > 0 && viewport.ToTime(content, e.mousePosition.x) < _cutsceneSkillFraction)
                scope = timelineDraft.Source("cutscene");
            if (scope == null) return;
            PausePreview(); allScrubbing = false;
            GUI.FocusControl(null); EditorGUIUtility.editingTextField = false;
            boxSelectionBase.Clear();
            if ((e.control || e.command || e.shift) && SameMarkerScope(scope) && selectedMarkerIds.Contains(selectedEventId))
                boxSelectionBase.AddRange(selectedMarkerIds);
            boxSelecting = true; boxSelectionControl = control;
            boxSelectionSource = scope; boxSelectionStart = e.mousePosition;
            BoxSelectionRect = new Rect(boxSelectionStart, Vector2.zero);
            GUIUtility.hotControl = control;
            e.Use(); Repaint();
        }
        if (!boxSelecting) return;
        if (e.type == EventType.MouseDrag || e.rawType == EventType.MouseUp)
        {
            var point = new Vector2(Mathf.Clamp(e.mousePosition.x, lanes.xMin, lanes.xMax),
                Mathf.Clamp(e.mousePosition.y, lanes.yMin, lanes.yMax));
            BoxSelectionRect = Rect.MinMaxRect(Mathf.Min(boxSelectionStart.x, point.x), Mathf.Min(boxSelectionStart.y, point.y),
                Mathf.Max(boxSelectionStart.x, point.x), Mathf.Max(boxSelectionStart.y, point.y));
            ApplyBoxSelection();
            if (e.rawType == EventType.MouseUp) CancelBoxSelection();
            e.Use(); Repaint();
        }
        if (boxSelecting && e.type == EventType.Repaint)
        {
            var rect = BoxSelectionRect;
            var border = new Color(.25f, .7f, 1f, .95f);
            EditorGUI.DrawRect(rect, new Color(.2f, .55f, 1f, .18f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1), border);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1, rect.width, 1), border);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1, rect.height), border);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1, rect.y, 1, rect.height), border);
        }
    }

    void ApplyBoxSelection()
    {
        var scope = boxSelectionSource;
        markerSelectionOwner = scope.SourceAsset; markerSelectionEntry = scope.EntryId;
        selectedMarkerIds.Clear();
        selectedMarkerIds.AddRange(boxSelectionBase.Where(id => timelineDraft.IndexOf(scope, id) >= 0 || TryGetAudioIndex(scope, id, out _)));
        foreach (var marker in boxMarkers)
            if (marker.source.SourceAsset == scope.SourceAsset && marker.source.EntryId == scope.EntryId &&
                BoxSelectionRect.width > 3 && BoxSelectionRect.height > 3 && BoxSelectionRect.Overlaps(marker.rect) &&
                !selectedMarkerIds.Contains(marker.id)) selectedMarkerIds.Add(marker.id);
        if (!selectedMarkerIds.Contains(selectedEventId)) selectedEventId = selectedMarkerIds.LastOrDefault();
        selectedEventIndex = timelineDraft.IndexOf(scope, selectedEventId);
        selectedEventCutscene = scope.EntryId == "cutscene";
        selectedAudioCue = TryGetAudioIndex(scope, selectedEventId, out int index) ? index : -1;
        selectedLaneIndex = selectedAudioCue >= 0 ? FindTrack(TrackKind.Audio) : -1;
        if (ShowingAllEntries) { allSelectedEntry = scope.EntryId; allParrySelected = false; }
    }
}
#endif
