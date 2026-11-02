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
            int index = timelineDraft.IndexOf(source, id);
            if (index < 0) { selectedMarkerIds.Remove(id); continue; }
            var name = events.Names != null && index < events.Names.Length ? events.Names[index]?.name : null;
            if (System.Enum.TryParse(name, out CombatTimelineEventName kind) && IsEventReadOnly(source, kind)) continue;
            groupDragTimes.Add(new KeyValuePair<string, float>(id, events.NormalizedTimes[index]));
        }
    }

    bool MoveMarkerGroup(IAnimationVfxTimelineSource source, float anchorTime)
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
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            // All Hit endpoints move before pairing is rebuilt. Intermediate
            // start/end crossings must not discard a Hit's authored settings.
            if (hitboxSession != null)
            {
                var hitTimes = groupDragTimes.Where(p => p.Key.StartsWith("hit:") && timelineDraft.IndexOf(source, p.Key) >= 0)
                    .ToDictionary(p => p.Key.Substring(4), p => p.Value + delta);
                if (hitTimes.Count > 0)
                {
                    hitboxSession.MoveMarkers(hitTimes);
                    timelineDraft.MergeHitbox(hitboxSession, source);
                }
            }
            BuildTimelineEvents(source);
            var ordered = delta >= 0 ? groupDragTimes.OrderByDescending(p => p.Value) : groupDragTimes.OrderBy(p => p.Value);
            foreach (var sample in ordered)
            {
                if (sample.Key.StartsWith("hit:")) continue;
                int index = timelineDraft.IndexOf(source, sample.Key);
                if (index >= 0) CommitEventTimeCore(source, index, sample.Value + delta, false);
            }
            selectedEventId = anchor;
            selectedEventIndex = timelineDraft.IndexOf(source, anchor);
            draggedNormalizedTime = anchorSample.Value + delta;
        }
        finally { authoringTarget.SetActiveAuthoringEntry(previousEntry); }
        return true;
    }
}
#endif
