#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] List<string> selectedMarkerIds = new();
    [SerializeField] ScriptableObject markerSelectionOwner;
    [SerializeField] string markerSelectionEntry;
    readonly List<KeyValuePair<string, float>> groupDragTimes = new();

    bool SameMarkerScope(IAnimationVfxTimelineSource source) => source != null &&
        markerSelectionOwner == source.SourceAsset && markerSelectionEntry == source.EntryId;

    bool IsGroupMarkerSelected(IAnimationVfxTimelineSource source, string id) =>
        SameMarkerScope(source) && selectedMarkerIds.Contains(selectedEventId) && selectedMarkerIds.Contains(id);

    // A plain click on a selected member keeps the group ready to drag.
    // Ctrl/Command/Shift-click toggles membership; another phase starts a new group.
    bool SelectMarkerForGroup(IAnimationVfxTimelineSource source, string id, bool toggle)
    {
        if (!SameMarkerScope(source) || !selectedMarkerIds.Contains(selectedEventId)) selectedMarkerIds.Clear();
        markerSelectionOwner = source.SourceAsset;
        markerSelectionEntry = source.EntryId;
        if (toggle && selectedMarkerIds.Remove(id))
        {
            selectedEventId = selectedMarkerIds.LastOrDefault();
            selectedEventIndex = timelineDraft.IndexOf(source, selectedEventId);
            selectedAudioCue = TryGetAudioIndex(source, selectedEventId, out var index) ? index : -1;
            selectedLaneIndex = selectedAudioCue >= 0 ? FindTrack(TrackKind.Audio) : -1;
            groupDragTimes.Clear();
            return false;
        }
        if (!toggle && !selectedMarkerIds.Contains(id)) selectedMarkerIds.Clear();
        if (!selectedMarkerIds.Contains(id)) selectedMarkerIds.Add(id);
        return true;
    }

    void ClearMarkerGroup()
    {
        CancelBoxSelection();
        selectedMarkerIds.Clear();
        groupDragTimes.Clear();
        markerSelectionOwner = null;
        markerSelectionEntry = null;
    }

    void CaptureMarkerGroup(IAnimationVfxTimelineSource source)
    {
        groupDragTimes.Clear();
        if (!SameMarkerScope(source) || !selectedMarkerIds.Contains(selectedEventId)) return;
        var events = source.Transition.SerializedEvents;
        foreach (string id in selectedMarkerIds.ToArray())
        {
            if (TryGetAudioIndex(source, id, out int cue))
            {
                var audio = ((IAnimationAudioTimelineSource)source).AudioTrack.cues[cue];
                if (audio != null) groupDragTimes.Add(new KeyValuePair<string, float>(id, audio.normalizedTime));
                continue;
            }
            int index = timelineDraft.IndexOf(source, id);
            if (index < 0) { selectedMarkerIds.Remove(id); continue; }
            var name = events.Names != null && index < events.Names.Length ? events.Names[index]?.name : null;
            if (System.Enum.TryParse(name, out CombatTimelineEventName kind) && IsEventReadOnly(source, kind)) continue;
            groupDragTimes.Add(new KeyValuePair<string, float>(id, events.NormalizedTimes[index]));
        }
    }

    void AlignMarkersToPlayhead(IAnimationVfxTimelineSource source)
    {
        float time = ShowingAllEntries ? AllSelectedSegment().MediaTime(allSeconds) :
            selectedEventCutscene && !_cutsceneModeActive ? _cutsceneNormalizedTime : normalizedTime;
        CaptureMarkerGroup(source);
        try
        {
            EditSelection("Align Selected Markers", () => SetGroupTimes(source, time, true));
        }
        finally { groupDragTimes.Clear(); }
    }

    bool MoveMarkerGroup(IAnimationVfxTimelineSource source, float anchorTime) => SetGroupTimes(source, anchorTime, false);

    bool SetGroupTimes(IAnimationVfxTimelineSource source, float anchorTime, bool align)
    {
        if (!SameMarkerScope(source) || groupDragTimes.Count < 2 || EditorApplication.isPlayingOrWillChangePlaymode) return false;
        string anchor = selectedEventId;
        var anchorSample = groupDragTimes.FirstOrDefault(p => p.Key == anchor);
        if (anchorSample.Key == null) return false;
        float lower = 0f, upper = .999f;
        if (ShowingAllEntries)
        {
            var segment = AllSelectedSegment();
            if (segment == null || segment.Id != source.EntryId) return false;
            lower = Mathf.Min(segment.Start, upper); upper = Mathf.Min(segment.End, upper);
        }
        float delta = Mathf.Clamp(SnapTime(source, anchorTime, .999f) - anchorSample.Value,
            lower - groupDragTimes.Min(p => p.Value), upper - groupDragTimes.Max(p => p.Value));
        float alignedTime = Mathf.Clamp(SnapTime(source, anchorTime, .999f), lower, upper);
        float Next(float initial) => align ? alignedTime : initial + delta;
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            // All Hit endpoints move before pairing is rebuilt. Intermediate
            // start/end crossings must not discard a Hit's authored settings.
            if (hitboxSession != null)
            {
                var hitTimes = groupDragTimes.Where(p => p.Key.StartsWith("hit:") && timelineDraft.IndexOf(source, p.Key) >= 0)
                    .ToDictionary(p => p.Key.Substring(4), p => Next(p.Value));
                if (hitTimes.Count > 0)
                {
                    if (align)
                    {
                        float At(SkillHitboxAuthoringSession.Marker m) => hitTimes.TryGetValue(m.id, out float next) ? next : m.time;
                        if (hitboxSession.payloads.SelectMany(p => hitboxSession.Windows(p)).Any(w => At(w.End) <= At(w.Start)))
                            throw new System.InvalidOperationException("Aligning these markers would close a Hit before or at its start.");
                    }
                    hitboxSession.MoveMarkers(hitTimes);
                    timelineDraft.MergeHitbox(hitboxSession, source);
                }
            }
            if (groupDragTimes.Any(p => p.Key.StartsWith("audio:")))
                timelineDraft.Record(source, "Move Audio Cues");
            BuildTimelineEvents(source);
            var ordered = delta >= 0 ? groupDragTimes.OrderByDescending(p => p.Value) : groupDragTimes.OrderBy(p => p.Value);
            foreach (var sample in ordered)
            {
                if (TryGetAudioIndex(source, sample.Key, out int cue))
                {
                    ((IAnimationAudioTimelineSource)source).AudioTrack.cues[cue].normalizedTime = Next(sample.Value);
                    continue;
                }
                if (sample.Key.StartsWith("hit:")) continue;
                int index = timelineDraft.IndexOf(source, sample.Key);
                if (index >= 0) CommitEventTimeCore(source, index, Next(sample.Value), false);
            }
            selectedEventId = anchor;
            selectedEventIndex = timelineDraft.IndexOf(source, anchor);
            draggedNormalizedTime = Next(anchorSample.Value);
        }
        finally { authoringTarget.SetActiveAuthoringEntry(previousEntry); }
        return true;
    }
}
#endif
