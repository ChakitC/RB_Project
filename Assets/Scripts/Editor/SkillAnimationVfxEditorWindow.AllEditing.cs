#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    // Editing ownership is independent of the phase currently being previewed.
    [SerializeField] string allSelectedEntry;
    bool allDragging;
    int allMarkerControl;
    int allMarkerUndo = -1;
    Vector2 allMarkerMouseDown;
    float allMarkerGrabOffset;

    TargetRushTimelineSequence.Segment AllSelectedSegment() => string.IsNullOrEmpty(allSelectedEntry)
        ? null : AllSequence().Segments.FirstOrDefault(s => s.Id == allSelectedEntry);

    float ClampAllMarkerTime(IAnimationVfxTimelineSource source, float time)
    {
        var segment = AllSequence().Segments.FirstOrDefault(s => s.Id == source.EntryId);
        if (segment == null) return time;
        float end = Mathf.Min(.999f, segment.End);
        return Mathf.Clamp(time, Mathf.Min(segment.Start, end), end);
    }

    void SelectAllMarker(string entry, int index, bool audio)
    {
        EndAllMarkerDrag();
        PausePreview();
        allSelectedEntry = entry;
        allParrySelected = false;
        var segment = AllSelectedSegment();
        if (segment == null) return;
        if (audio) ClearMarkerGroup();
        else if (!SelectMarkerForGroup(segment.Source, timelineDraft.IdAt(segment.Source, index),
            Event.current != null && (Event.current.control || Event.current.command || Event.current.shift)))
        { Repaint(); return; }
        selectedEventCutscene = false;
        selectedEventId = audio ? null : timelineDraft.IdAt(segment.Source, index);
        selectedAudioCue = audio ? index : -1;
        BuildTracks(segment.Source);
        selectedLaneIndex = audio ? FindTrack(TrackKind.Audio) : -1;
        float time = audio ? ((IAnimationAudioTimelineSource)segment.Source).AudioTrack.cues[index].normalizedTime
            : segment.Source.Transition.SerializedEvents.NormalizedTimes[index];
        ScrubAll(segment.MarkerTime(time));
        if (!audio) SelectTimelineVfxPivot(segment.Source, index);
        Repaint();
    }

    void BeginAllMarkerDrag()
    {
        if (AllSelectedSegment() == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        CaptureMarkerGroup(AllSelectedSegment().Source);
        allDragging = true; allScrubbing = false;
        Undo.IncrementCurrentGroup(); allMarkerUndo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Move All Timeline Marker");
    }

    void MoveAllMarker(float seconds)
    {
        if (!allDragging || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var segment = AllSelectedSegment();
        if (segment == null) { EndAllMarkerDrag(); return; }
        var source = segment.Source;
        if (allParrySelected && allParryHandle == 2) { MoveAllParryImpact(seconds); return; }
        float time = ClampAllMarkerTime(source, SnapTime(source, segment.MediaTime(seconds - (allParrySelected ? allParryCycleOffset : 0f)), .999f));
        if (allParrySelected) { MoveAllParryMarker(segment, time); return; }
        if (selectedAudioCue >= 0)
        {
            var cues = ((IAnimationAudioTimelineSource)source).AudioTrack.cues;
            if (selectedAudioCue >= cues.Count || cues[selectedAudioCue] == null) return;
            if (!Mathf.Approximately(cues[selectedAudioCue].normalizedTime, time))
            {
                timelineDraft.Record(source, "Move AudioCue");
                cues[selectedAudioCue].normalizedTime = time;
            }
        }
        else
        {
            if (MoveMarkerGroup(source, time))
            {
                ScrubAll(segment.MarkerTime(draggedNormalizedTime));
                return;
            }
            int index = timelineDraft.IndexOf(source, selectedEventId);
            if (index < 0) return;
            string previous = authoringTarget.ActiveAuthoringEntryId;
            try
            {
                authoringTarget.SetActiveAuthoringEntry(source.EntryId);
                BuildTimelineEvents(source);
                CommitEventTime(source, index, time);
                index = timelineDraft.IndexOf(source, selectedEventId);
                time = source.Transition.SerializedEvents.NormalizedTimes[index];
            }
            finally { authoringTarget.SetActiveAuthoringEntry(previous); }
        }
        ScrubAll(segment.MarkerTime(time));
    }

    void EndAllMarkerDrag()
    {
        if (allMarkerUndo >= 0) Undo.CollapseUndoOperations(allMarkerUndo);
        if (allDragging && GUIUtility.hotControl == allMarkerControl) GUIUtility.hotControl = 0;
        allDragging = false; allMarkerUndo = -1;
        groupDragTimes.Clear();
    }

    void DrawAllEventDetails()
    {
        var segment = AllSelectedSegment();
        if (segment == null)
        {
            GUILayout.Label("EVENT DETAILS", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Select a VFX, AudioCue or Hitbox marker in All to edit it here.", MessageType.Info);
            return;
        }
        GUILayout.Label(segment.Label + " · " + segment.Clip.name, EditorStyles.boldLabel);
        GUILayout.Label("Timing fields are local to this phase.", EditorStyles.wordWrappedMiniLabel);
        if (allParrySelected) { DrawParryWindowDetails(segment.Source); return; }
        BuildTracks(segment.Source);
        selectedLaneIndex = selectedAudioCue >= 0 ? FindTrack(TrackKind.Audio) : -1;
        EditorGUI.BeginChangeCheck();
        DrawEventDetails();
        if (EditorGUI.EndChangeCheck()) { PausePreview(); RequestScrubSample(false); }
    }
}
#endif
