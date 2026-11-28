#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] AnimationTimelineViewport viewport = new();
    [SerializeField] float eventPanelWidth = 320;
    [SerializeField] bool showSourceDetails;
    Vector2 eventPanelScroll;
    Vector2 timelineScroll;
    bool resizingPanel;
    float panelResizeStartX;
    float panelResizeStartWidth;
    Rect eventPanelRect;
    Rect eventPanelViewportRect;
    Rect eventPanelSplitterRect;
    Rect eventTimeFieldRect;
    Rect eventPrefabFieldRect;
    Rect eventAddEmptyEffectRect;
    readonly System.Collections.Generic.Dictionary<int, Rect> cameraShakeVfxToggleRects = new();
    GameObject prefabToAdd;
    static readonly int[] anchorPointValues = { 0, 1, 2, 3, 4, 5 };
    static readonly GUIContent[] anchorPointLabels =
    {
        new("Character Root", "Character position and facing, including jump height."),
        new("Skill Cast Point", "Runtime skill cast point; this can be the equipped weapon FirePoint."),
        new("Aim Reference", "Runtime aiming reference; not necessarily an enemy position."),
        new("Character Child Path", "Transform path relative to the character root."),
        new("Humanoid Bone", "Standard bone from a valid Humanoid Avatar, such as Right Hand."),
        new("Animator Bone Path", "Bone or Transform path relative to the Animator. Position offsets ignore bone scale.")
    };
    static readonly GUIContent[] afterSpawnLabels =
    {
        new("Stay at Spawn Position", "Keep the event's spawn position and rotation when the character moves."),
        new("Follow Anchor Point", "Move and rotate with the anchor after spawning.")
    };
    Vector2 markerMouseDown;
    bool markerDidDrag;
    int markerUndoGroup = -1;
    bool draggingPlayerParryBody;
    Vector2 playerParryDragRange;
    internal Rect PlayerParryRangeBodyRect { get; private set; }
    int timelinePanControl;
    Vector2 timelinePanMouse;
    float timelinePanStart, timelinePanSpan, timelinePanWidth, timelinePanScroll;

    float SnapTime(IAnimationVfxTimelineSource source, float time, float maximum = 1) =>
        AnimationTimelineViewport.Snap(time, GetClip(source), viewport.snap && !(Event.current?.alt ?? false), maximum);

    void HandleTimelineWheelZoom(Rect area, AnimationTimelineViewport view, float maximumZoom = 64)
    {
        HandleTimelinePan(area, view);
        var e = Event.current;
        if (e.type != EventType.ScrollWheel || e.delta.y == 0 || !area.Contains(e.mousePosition)) return;
        float anchor = view.ToTime(area, e.mousePosition.x);
        view.SetZoom(Mathf.Clamp(view.zoom * Mathf.Pow(1.15f, -e.delta.y), 1, maximumZoom), anchor);
        e.Use(); Repaint();
    }

    void HandleTimelinePan(Rect area, AnimationTimelineViewport view)
    {
        int control = GUIUtility.GetControlID("TimelineViewportPan".GetHashCode(), FocusType.Passive);
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 2 && area.Contains(e.mousePosition) && GUIUtility.hotControl == 0)
        {
            timelinePanControl = control; GUIUtility.hotControl = control;
            timelinePanMouse = GUIUtility.GUIToScreenPoint(e.mousePosition);
            timelinePanStart = view.start; timelinePanSpan = view.Span; timelinePanWidth = Mathf.Max(1, area.width);
            timelinePanScroll = hitboxMode ? hitboxWorkspace.timelineScroll.y : timelineScroll.y;
            e.Use(); Repaint();
        }
        if (timelinePanControl == 0) return;
        if (GUIUtility.hotControl != timelinePanControl) { EndTimelinePan(); return; }
        EditorGUIUtility.AddCursorRect(area, MouseCursor.Pan);
        if (e.type == EventType.MouseDrag)
        {
            Vector2 delta = GUIUtility.GUIToScreenPoint(e.mousePosition) - timelinePanMouse;
            view.start = Mathf.Clamp(timelinePanStart - delta.x / timelinePanWidth * timelinePanSpan, 0, 1 - view.Span);
            if (view != allViewport)
            {
                float scroll = Mathf.Max(0, timelinePanScroll - delta.y);
                if (hitboxMode) hitboxWorkspace.timelineScroll.y = scroll;
                else timelineScroll.y = scroll;
            }
            e.Use(); Repaint();
        }
        else if (e.rawType == EventType.MouseUp && e.button == 2)
        { EndTimelinePan(); e.Use(); Repaint(); }
        else if (e.type == EventType.ScrollWheel || e.type == EventType.MouseDown || e.type == EventType.MouseUp)
            e.Use(); // Other gestures cannot seek/edit while the middle button owns capture.
    }

    void EndTimelinePan()
    {
        if (timelinePanControl != 0 && GUIUtility.hotControl == timelinePanControl) GUIUtility.hotControl = 0;
        timelinePanControl = 0;
    }
    AnimationClip PlayheadClip()
    {
        var source = GetSource();
        return _playheadInCutscene ? GetCutsceneClip(source) : GetClip(source);
    }
    void StepPreviewFrame(int direction)
    {
        var clip = PlayheadClip(); if (!AnimationTimelineViewport.HasFrames(clip)) return;
        PausePreview();
        float t = _playheadInCutscene ? _cutsceneNormalizedTime : normalizedTime;
        float next = Mathf.Clamp01((Mathf.Round(t * clip.length * clip.frameRate) + direction) / (clip.length * clip.frameRate));
        if (_playheadInCutscene) ScrubToCutscene(next); else ScrubTo(next);
    }
    void DrawTimingTools(IAnimationVfxTimelineSource source)
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            var clip = PlayheadClip(); bool frames = AnimationTimelineViewport.HasFrames(clip);
            using (new EditorGUI.DisabledScope(!frames || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button(new GUIContent("◀", "Previous frame (Left Arrow)"), EditorStyles.toolbarButton, GUILayout.Width(27))) StepPreviewFrame(-1);
                if (GUILayout.Button(new GUIContent("▶", "Next frame (Right Arrow)"), EditorStyles.toolbarButton, GUILayout.Width(27))) StepPreviewFrame(1);
                GUILayout.Label(_playheadInCutscene || source?.EntryId == "cutscene" ? "Cutscene" : "Main", GUILayout.Width(58));
                float seconds = (_playheadInCutscene ? _cutsceneNormalizedTime : normalizedTime) * (clip != null ? clip.length : 0);
                EditorGUI.BeginChangeCheck();
                float next = EditorGUILayout.DelayedFloatField(seconds, GUILayout.Width(65)); GUILayout.Label("s", GUILayout.Width(12));
                if (EditorGUI.EndChangeCheck() && frames)
                {
                    next = AnimationTimelineViewport.Snap(next / clip.length, clip, viewport.snap);
                    if (_playheadInCutscene) ScrubToCutscene(next); else ScrubTo(next);
                }
                viewport.snap = GUILayout.Toggle(viewport.snap, new GUIContent("Snap to Frame", "Hold Alt to temporarily bypass frame snapping."), EditorStyles.toolbarButton, GUILayout.Width(100));
            }
            viewport.frames = GUILayout.Toggle(viewport.frames, "Frames", EditorStyles.toolbarButton, GUILayout.Width(55));
            DrawBoxSelectionToggle();
            GUILayout.FlexibleSpace(); GUILayout.Label("Zoom", GUILayout.Width(35));
            float zoom = GUILayout.HorizontalSlider(viewport.zoom, 1, 64, GUILayout.Width(90));
            if (!Mathf.Approximately(zoom, viewport.zoom)) viewport.SetZoom(zoom, CombinedPreviewTime());
            if (GUILayout.Button("Fit", EditorStyles.toolbarButton, GUILayout.Width(30))) viewport.Fit();
        }
        if (!AnimationTimelineViewport.HasFrames(PlayheadClip()))
            EditorGUILayout.HelpBox("Frame controls require an animation with positive duration and frame rate.", MessageType.Info);
    }
    void DrawTimelineWorkspace(IAnimationVfxTimelineSource source, AnimationClip clip)
        => DrawWorkspace(rect => DrawTimelineViewport(rect, source, clip), DrawEventDetails);

    void DrawWorkspace(Action<Rect> drawTimeline, Action drawDetails, float minimumTimelineHeight = 110)
    {
        bool side = position.width >= 1000;
        int resizeControl = GUIUtility.GetControlID("TimelineEventPanelResize".GetHashCode(), FocusType.Passive);
        // Handle the captured drag before the timeline can interpret it as scrubbing.
        if (resizingPanel && Event.current.type == EventType.MouseDrag)
        {
            eventPanelWidth = panelResizeStartWidth + panelResizeStartX - Event.current.mousePosition.x;
            Event.current.Use(); Repaint();
        }
        if (resizingPanel && Event.current.rawType == EventType.MouseUp)
        {
            resizingPanel = false;
            if (GUIUtility.hotControl == resizeControl) GUIUtility.hotControl = 0;
            Event.current.Use();
        }
        eventPanelWidth = Mathf.Clamp(eventPanelWidth, 260, Mathf.Max(260, position.width * .5f));
        // GetRect returns a placeholder during Layout. An absolute BeginArea based
        // on it gives the nested scroll view a zero-sized layout, even on Repaint.
        // Keep the details in the same layout tree as the timeline instead.
        if (side) EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
        else EditorGUILayout.BeginVertical(GUILayout.ExpandHeight(true));
        Rect timeline = GUILayoutUtility.GetRect(300, 10000, minimumTimelineHeight, 10000, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        drawTimeline(timeline);
        if (side)
        {
            Rect splitter = GUILayoutUtility.GetRect(6, 6, 0, 10000, GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Repaint) eventPanelSplitterRect = splitter;
            EditorGUIUtility.AddCursorRect(splitter, MouseCursor.ResizeHorizontal);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && GUIUtility.hotControl == 0 && splitter.Contains(Event.current.mousePosition))
            {
                GUIUtility.hotControl = resizeControl;
                resizingPanel = true; panelResizeStartX = Event.current.mousePosition.x;
                panelResizeStartWidth = eventPanelWidth; Event.current.Use();
            }
        }
        using (var panel = new EditorGUILayout.VerticalScope(EditorStyles.helpBox,
            side ? GUILayout.Width(eventPanelWidth) : GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
        {
            if (Event.current.type == EventType.Repaint) eventPanelRect = panel.rect;
            // A minimum alone also clamps IMGUI's initial maximum to 110. Give
            // the viewport room to fill the panel, not just its outer help box.
            eventPanelScroll = EditorGUILayout.BeginScrollView(eventPanelScroll,
                GUILayout.MinHeight(110), GUILayout.MaxHeight(10000), GUILayout.ExpandHeight(true));
            drawDetails();
            EditorGUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint) eventPanelViewportRect = LastControlWindowRect();
        }
        if (side) EditorGUILayout.EndHorizontal();
        else EditorGUILayout.EndVertical();
    }
    void DrawTimelineViewport(Rect timeline, IAnimationVfxTimelineSource source, AnimationClip clip)
    {
        float height = Mathf.Max(timeline.height - 16, RulerHeight + TrackHeight * Mathf.Max(3, tracks.Count));
        var scrollArea = new Rect(timeline.x, timeline.y, timeline.width, Mathf.Max(50, timeline.height - 16));
        timelineScroll = GUI.BeginScrollView(scrollArea, timelineScroll, new Rect(0, 0, timeline.width - 17, height));
        DrawTimeline(new Rect(0, 0, timeline.width - 17, height), source, clip);
        GUI.EndScrollView();
        viewport.start = GUI.HorizontalScrollbar(new Rect(timeline.x + LabelWidth, timeline.yMax - 15, Mathf.Max(20, timeline.width - LabelWidth - 18), 15), viewport.start, viewport.Span, 0, 1);
    }
    Rect LastControlWindowRect()
    {
        var rect = GUILayoutUtility.GetLastRect();
        return new Rect(GUIUtility.GUIToScreenPoint(rect.position) - windowGuiOrigin, rect.size);
    }
    void DrawEventDetails()
    {
        var source = SelectedSource();
        if (source == null) { GUILayout.Label("Choose a Source Asset to begin."); return; }
        if (IsGroupMarkerSelected(source, selectedEventId) && selectedMarkerIds.Count > 1)
        {
            DrawSelectionDetails(source);
            return;
        }
        if (TryGetAudioIndex(source, selectedEventId, out int audioIndex))
        {
            selectedAudioCue = audioIndex;
            DrawAudioDetails(source);
            return;
        }
        if (selectedEventId != null && selectedEventId.StartsWith("audio:", StringComparison.Ordinal))
        {
            selectedAudioCue = -1; selectedEventId = null; ClearMarkerGroup();
        }
        if (selectedLaneIndex >= 0 && selectedLaneIndex < tracks.Count)
        {
            if (tracks[selectedLaneIndex].Kind == TrackKind.ProjectileRelease) DrawReleaseDetails(source);
            else DrawLaneDetails(source, tracks[selectedLaneIndex]);
            return;
        }
        int index = timelineDraft.IndexOf(source, selectedEventId);
        GUILayout.Label("EVENT DETAILS", EditorStyles.boldLabel);
        if (index < 0) { EditorGUILayout.HelpBox("Select an event marker, or use + Add Event at the playhead. Ctrl/Shift-click selects multiple events to drag together.", MessageType.Info); return; }
        var events = source.Transition.SerializedEvents;
        string name = events.Names != null && index < events.Names.Length ? events.Names[index]?.name : "Event";
        Enum.TryParse(name, true, out CombatTimelineEventName kind);
        int cue = 0;
        if (kind == CombatTimelineEventName.Vfx)
        {
            for (int i = 0; i < index; i++) if (events.Names[i]?.name == "Vfx") cue++;
            name = BuildVfxMarkerLabel(source, source.EntryId, cue);
        }
        GUILayout.Label(name ?? "Event", EditorStyles.boldLabel);
        GUILayout.Label(source.EntryId == "cutscene" ? "Cutscene" : source.DisplayName, EditorStyles.wordWrappedMiniLabel);
        bool readOnly = IsEventReadOnly(source, kind) || EditorApplication.isPlayingOrWillChangePlaymode;
        using (new EditorGUI.DisabledScope(readOnly))
        {
            float time = DrawTimeFields(events.NormalizedTimes[index], GetClip(source));
            if (!Mathf.Approximately(time, events.NormalizedTimes[index]))
            {
                string previous = authoringTarget.ActiveAuthoringEntryId;
                try { authoringTarget.SetActiveAuthoringEntry(source.EntryId); BuildTimelineEvents(source); CommitEventTime(source, index, time); }
                finally { authoringTarget.SetActiveAuthoringEntry(previous); }
                Repaint(); return;
            }
        }
        if (readOnly) EditorGUILayout.HelpBox("This track is read only, or Unity is in Play Mode.", MessageType.Info);
        if (kind == CombatTimelineEventName.OpenSpecialShootPoints)
        {
            using (new EditorGUI.DisabledScope(readOnly)) DrawShootPointDetails(source);
            return;
        }
        if (kind == CombatTimelineEventName.HitStart && selectedEventId?.StartsWith("hit:", StringComparison.Ordinal) == true &&
            hitboxSession != null && hitboxSession.skill == source.SourceAsset)
        {
            using (new EditorGUI.DisabledScope(readOnly))
                hitboxPanel.DrawImpactVfxForStart(hitboxSession, selectedEventId.Substring(4), authoringTarget);
        }
        if (selectedEventId?.StartsWith("hit:", StringComparison.Ordinal) == true)
        {
            var hits = CollectEventTargets(source, true).Where(t => t.Hit).ToList();
            if (hits.Count > 0)
            {
                using var disabled = new EditorGUI.DisabledScope(readOnly);
                selectedHitExpanded = EditorGUILayout.Foldout(selectedHitExpanded, $"Hit settings ({hits.Count})", true);
                if (selectedHitExpanded) DrawHitStepFields(hits);
            }
        }
        if (kind != CombatTimelineEventName.Vfx) return;
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            var slot = authoringTarget.FindSlot(cue);
            var entries = slot != null ? slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true) : Array.Empty<SkillVfxAuthoringEntry>();
            using (new EditorGUI.DisabledScope(slot == null))
                if (GUILayout.Button(entries.Length == 1 ? "Select VFX Pivot" : "Select Slot (whole group)"))
                    SelectVfxSlot(slot);
            using (new EditorGUI.DisabledScope(readOnly))
            {
                GUILayout.Space(5); GUILayout.Label("VFX EFFECTS", EditorStyles.boldLabel);
                if (entries.Length > 1)
                    editWholeSlot = EditorGUILayout.ToggleLeft($"Edit all {entries.Length} effects together", editWholeSlot);
                if (entries.Length > 1 && editWholeSlot)
                {
                    DrawBatchCameraShake(entries.Where(e => e.RequiresPrefab).Select(e => new EventDetailsTarget(e, "", false)).ToList());
                    DrawSelectedVfx(source, entries);
                }
                else foreach (var entry in entries) DrawVfxEntry(entry);
                if (entries.Length == 0) EditorGUILayout.HelpBox("This event has no effects yet. An empty VFX event is allowed.", MessageType.Info);
                prefabToAdd = (GameObject)EditorGUILayout.ObjectField("Prefab to add", prefabToAdd, typeof(GameObject), false);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(prefabToAdd == null))
                        if (GUILayout.Button("+ Add Prefab"))
                        {
                            authoringTarget.EnsureTimelineVfxSlot(source, cue);
                            authoringTarget.AddPrefabsToSlot(authoringTarget.FindSlot(cue), new[] { prefabToAdd }); prefabToAdd = null;
                        }
                    if (GUILayout.Button("+ Empty Effect"))
                    {
                        authoringTarget.EnsureTimelineVfxSlot(source, cue);
                        authoringTarget.AddEmptyEntryToSlot(authoringTarget.FindSlot(cue));
                    }
                    if (Event.current.type == EventType.Repaint) eventAddEmptyEffectRect = LastControlWindowRect();
                }
                bool changed = timelineDraft.VfxTimingChanged(source) ||
                    !authoringTarget.TryGetTimelineVfxDraft(source, out var draft, out _) || CuesDiffer(source, draft);
                using (new EditorGUI.DisabledScope(!changed))
                    if (GUILayout.Button("Revert VFX Changes")) RevertCurrentVfx();
            }
        }
        finally { authoringTarget.SetActiveAuthoringEntry(previousEntry); }
    }
    float DrawTimeFields(float time, AnimationClip clip)
    {
        float length = clip != null ? clip.length : 0;
        using (new EditorGUI.DisabledScope(length <= 0))
        {
            EditorGUI.BeginChangeCheck();
            float seconds = EditorGUILayout.DelayedFloatField("Time (seconds)", time * length);
            if (Event.current.type == EventType.Repaint) eventTimeFieldRect = LastControlWindowRect();
            if (EditorGUI.EndChangeCheck() && length > 0) time = seconds / length;
        }
        using (new EditorGUI.DisabledScope(!AnimationTimelineViewport.HasFrames(clip)))
        {
            EditorGUI.BeginChangeCheck();
            int frame = EditorGUILayout.DelayedIntField("Frame", clip != null ? Mathf.RoundToInt(time * length * clip.frameRate) : 0);
            if (EditorGUI.EndChangeCheck() && AnimationTimelineViewport.HasFrames(clip)) time = frame / (length * clip.frameRate);
        }
        return time;
    }
    void DrawLaneDetails(IAnimationVfxTimelineSource source, Track track)
    {
        if (track.Kind == TrackKind.Parry)
        { DrawParryWindowDetails(source); return; }
        if (track.Kind == TrackKind.Audio) { DrawAudioDetails(source); return; }
        GUILayout.Label(track.Label, EditorStyles.boldLabel);
        if (track.Lane == null) return;
        if (track.Lane.ReadOnly) EditorGUILayout.HelpBox("This track is read only.", MessageType.Info);
        using (new EditorGUI.DisabledScope(track.Lane.ReadOnly || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (track.Kind == TrackKind.Point)
            {
                float before = track.Lane.GetPointValue(source), after = DrawTimeFields(before, GetClip(source));
                if (after != before) { timelineDraft.Record(source, "Edit Timeline Point"); track.Lane.SetPointValue(source, SnapTime(source, after, .999f)); }
                if (track.Label == "Cast Point" && ReleaseSkill(source)?.HasProjectileReleases != true)
                    DrawLaunchPositions(source, track.Lane.GetPointValue(source));
            }
            else if (track.Kind == TrackKind.Range)
            {
                if (track.Label == SkillComboVfxTimelineSource.ApproachLabel &&
                    AnimationTimelineDraftSession.GetComboSource(source) is { } approach)
                {
                    DrawMeleeApproachDetails(source, track.Lane, approach);
                    return;
                }
                if (track.Label == "Player Parry Window" && source is IPlayerParryTimelineSource combo)
                {
                    EditorGUI.BeginChangeCheck();
                    bool enabled = EditorGUILayout.Toggle("Enable Player Parry", combo.PlayerParryEnabled);
                    if (EditorGUI.EndChangeCheck())
                    {
                        timelineDraft.Record(source, "Toggle Player Parry Window");
                        combo.SetPlayerParryEnabled(enabled); UpdateAuthoringDirtyState();
                    }
                    EditorGUILayout.HelpBox("Allows a fresh Parry command during melee. The enemy must have a valid Parry offer and a ready defender. Acceptance ends melee and clears the queued combo, then uses the enemy's existing Approach, Impact and On Success settings. Rejected commands preserve melee; damage alone never triggers Parry. Your next attack starts at step 1. Open is inclusive; Close is exclusive.", MessageType.Info);
                    if (!enabled) return;
                }
                selectedRangeIndex = Mathf.Clamp(selectedRangeIndex, 0, track.Lane.RangeCount - 1);
                if (track.Lane.RangeCount > 1)
                    selectedRangeIndex = EditorGUILayout.Popup("Window", selectedRangeIndex,
                        Enumerable.Range(1, track.Lane.RangeCount).Select(n => "Window " + n).ToArray());
                var value = track.Lane.GetRangeValue(source, selectedRangeIndex);
                if (track.Label.StartsWith("Dash Window", StringComparison.Ordinal))
                    EditorGUILayout.HelpBox("An accepted Dash cancels this Action and the buffered combo. Equal Open/Close times disable only this range.", MessageType.Info);
                if (track.Label.StartsWith("I-frame Window", StringComparison.Ordinal))
                    EditorGUILayout.HelpBox("Invincible during this range of the current Action. Equal Open/Close times disable it. Other sources of invincibility remain independent.", MessageType.Info);
                GUILayout.Label("Open"); float start = DrawTimeFields(value.x, GetClip(source));
                GUILayout.Label("Close"); float end = DrawTimeFields(value.y, GetClip(source));
                if (start != value.x || end != value.y) { timelineDraft.Record(source, "Edit Timeline Range"); track.Lane.SetRangeValue(source, selectedRangeIndex, ClampOrdered(new Vector2(SnapTime(source, start), SnapTime(source, end)))); }
                if (track.Lane.CanAddRange || track.Lane.CanRemoveRange)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (track.Lane.CanAddRange && GUILayout.Button("+ Add Window"))
                        { ChangeRangeCollection(source, track.Lane, true, normalizedTime); GUIUtility.ExitGUI(); }
                        if (track.Lane.CanRemoveRange && GUILayout.Button("Delete Window"))
                        { ChangeRangeCollection(source, track.Lane, false, 0, selectedRangeIndex); GUIUtility.ExitGUI(); }
                    }
            }
        }
    }

    Rect meleeApproachFirstFieldRect;

    void DrawMeleeApproachDetails(IAnimationVfxTimelineSource source, AnimationVfxTimelineLane lane, SkillComboVfxTimelineSource combo)
    {
        var window = lane.GetRangeValue(source);
        var clip = GetClip(source);
        bool hasFrames = AnimationTimelineViewport.HasFrames(clip);
        float frames = hasFrames ? clip.length * clip.frameRate : 0f;
        int start = Mathf.RoundToInt(window.x * frames);
        int end = Mathf.RoundToInt(window.y * frames);
        EditorGUI.BeginChangeCheck();
        float maxDistance = EditorGUILayout.DelayedFloatField("Max Slide Distance (m)", combo.ApproachMaxDistance);
        if (Event.current.type == EventType.Repaint) meleeApproachFirstFieldRect = LastControlWindowRect();
        float stopDistance = EditorGUILayout.DelayedFloatField(new GUIContent("Stop Distance (m)",
            "Limits inward Root Motion throughout this Action and extra slide during its frame window. Measured from the player root to the target body's near edge; already-closer actors are not pushed back."), combo.ApproachStopDistance);
        using (new EditorGUI.DisabledScope(!hasFrames))
        {
            int newStart = EditorGUILayout.DelayedIntField("Start Frame", start);
            int newEnd = EditorGUILayout.DelayedIntField("End Frame", end);
            if (hasFrames && newStart != start)
            {
                window.x = Mathf.Clamp01(newStart / frames);
                window.y = Mathf.Max(window.x, window.y);
            }
            if (hasFrames && newEnd != end)
            {
                window.y = Mathf.Clamp01(newEnd / frames);
                window.x = Mathf.Min(window.x, window.y);
            }
        }
        if (!EditorGUI.EndChangeCheck()) return;
        timelineDraft.Record(source, "Edit Melee Approach");
        combo.SetApproach(window, maxDistance, stopDistance);
        UpdateAuthoringDirtyState();
    }

    void ChangeRangeCollection(IAnimationVfxTimelineSource source, AnimationVfxTimelineLane lane, bool add, float time, int rangeIndex = 0)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || source == null || timelineDraft == null) return;
        timelineDraft.Record(source, add ? "Add Timeline Window" : "Delete Timeline Window");
        if (add)
        {
            float start = Mathf.Clamp(SnapTime(source, time), 0f, .95f);
            lane.AddRange(new Vector2(start, Mathf.Min(1f, start + .1f)));
        }
        else lane.RemoveRange(rangeIndex);
        source.Save();
        selectedLaneIndex = tracks.FindIndex(t => t.Kind == TrackKind.Range && t.Label == lane.Label);
        selectedRangeIndex = add ? lane.RangeCount - 1 : Mathf.Clamp(rangeIndex, 0, lane.RangeCount - 1);
        draggingRangeTrack = -1;
        UpdateAuthoringDirtyState(); Repaint();
    }

    void SelectRange(int trackIndex, int rangeIndex)
    {
        selectedLaneIndex = trackIndex; selectedRangeIndex = rangeIndex;
        selectedEventId = null;
        Repaint();
    }

    void DrawHitEventRanges(Rect area, System.Collections.Generic.List<TimelineEvent> items,
        bool cutscene, IAnimationVfxTimelineSource source)
    {
        if (Event.current.type != EventType.Repaint) return;
        int track = GetTrackIndex(CombatTimelineEventName.HitStart);
        if (track < 0 || GetTrackIndex(CombatTimelineEventName.HitEnd) != track) return;
        var row = GetTrackContentRect(area, track);
        var payload = !cutscene && hitboxSession != null && hitboxSession.skill == source?.SourceAsset
            ? hitboxSession.payloads.FirstOrDefault(p => p.source != null &&
                p.source.HitboxStartEventName == CombatTimelineEventName.HitStart &&
                p.source.HitboxEndEventName == CombatTimelineEventName.HitEnd) : null;
        var ordered = items.OrderBy(e => e.NormalizedTime);
        if (payload?.endEventSteps?.Count > 0)
        {
            var starts = ordered.Where(e => e.EventName == CombatTimelineEventName.HitStart).ToArray();
            int endIndex = 0;
            foreach (var end in ordered.Where(e => e.EventName == CombatTimelineEventName.HitEnd))
            {
                if (endIndex >= payload.endEventSteps.Count) break;
                int index = payload.endEventSteps[endIndex++];
                if (index >= 0 && index < starts.Length) DrawRange(starts[index], end);
            }
            return;
        }
        TimelineEvent? open = null;
        foreach (var item in ordered)
        {
            if (item.EventName == CombatTimelineEventName.HitStart)
            {
                open ??= item;
                continue;
            }
            if (item.EventName != CombatTimelineEventName.HitEnd || !open.HasValue) continue;
            DrawRange(open.Value, item);
            open = null;
        }
        void DrawRange(TimelineEvent start, TimelineEvent item)
        {
            int dragged = cutscene ? _draggingCutsceneEventIndex : draggingEventIndex;
            float startTime = markerDidDrag && dragged == start.SerializedIndex ? draggedNormalizedTime : start.NormalizedTime;
            float endTime = markerDidDrag && dragged == item.SerializedIndex ? draggedNormalizedTime : item.NormalizedTime;
            if (endTime <= startTime) return;
            var first = cutscene ? GetCutsceneMarkerRect(row, startTime) : GetMarkerRect(row, startTime);
            var last = cutscene ? GetCutsceneMarkerRect(row, endTime) : GetMarkerRect(row, endTime);
            var color = GetEventColor(CombatTimelineEventName.HitStart);
            color.a = IsEventReadOnly(source, CombatTimelineEventName.HitStart) ? .175f : .35f;
            // Background only: existing endpoint colors, labels and hit areas
            // remain on top, and clicks between markers still scrub normally.
            bool shakeAbove = HasCameraShakeAbove(CombatTimelineEventName.HitStart);
            EditorGUI.DrawRect(new Rect(first.center.x, row.y + (shakeAbove ? 18f : 10f),
                last.center.x - first.center.x, row.height - (shakeAbove ? 24f : 20f)), color);
        }
    }

    void DrawRangeLane(Rect row, IAnimationVfxTimelineSource source, AnimationVfxTimelineLane lane, int trackIndex)
    {
        if (lane.Label == "Player Parry Window" && source is IPlayerParryTimelineSource combo && !combo.PlayerParryEnabled)
        {
            if (GUI.Button(new Rect(row.x + 4, row.y + 7, 180, 22), "Enable Player Parry…", EditorStyles.miniButton))
                SelectRange(trackIndex, 0);
            return;
        }
        var current = Event.current;
        var hits = new System.Collections.Generic.List<(int index, bool end, bool handle)>();
        int count = lane.RangeCount;
        foreach (int index in Enumerable.Range(0, count).OrderBy(n => selectedLaneIndex == trackIndex && selectedRangeIndex == n ? 1 : 0))
        {
            Vector2 range = lane.GetRangeValue(source, index);
            bool selected = selectedLaneIndex == trackIndex && selectedRangeIndex == index;
            if (draggingRangeTrack == trackIndex && draggingRangeIndex == index)
            {
                if (draggingPlayerParryBody) range = new Vector2(draggedNormalizedTime, draggedNormalizedTime + playerParryDragRange.y - playerParryDragRange.x);
                else if (draggingRangeEnd) range.y = draggedNormalizedTime; else range.x = draggedNormalizedTime;
                range = ClampOrdered(range);
            }
            Rect start = GetMarkerRect(row, range.x), end = GetMarkerRect(row, range.y);
            var body = new Rect(start.center.x, row.y + 10f, Mathf.Max(2f, end.center.x - start.center.x), row.height - 20f);
            if (lane.Label == "Player Parry Window" && index == 0 && Event.current.type == EventType.Repaint)
                PlayerParryRangeBodyRect = new Rect(GUIUtility.GUIToScreenPoint(body.position) - position.position, body.size);
            bool parryNow = lane.Label == "Player Parry Window" && !_playheadInCutscene && normalizedTime >= range.x && normalizedTime < range.y;
            EditorGUI.DrawRect(body, parryNow ? new Color(.25f, .9f, .4f, .8f) : selected ? new Color(.3f, .9f, .9f, .8f) : new Color(.2f, .75f, .85f, .35f));
            if (count > 1 && body.width > 18f)
                GUI.Label(body, (index + 1).ToString(), EditorStyles.centeredGreyMiniLabel);
            DrawMarker(start, new Color(.2f, .85f, .75f), count == 1 || selected ? "Open" : "");
            DrawMarker(end, new Color(.95f, .55f, .2f), count == 1 || selected ? "Close" : "");
            if (current.type != EventType.MouseDown || current.button != 0 || !row.Contains(current.mousePosition)) continue;
            bool openHit = MarkerHit(start, current.mousePosition), closeHit = MarkerHit(end, current.mousePosition);
            if (openHit) hits.Add((index, false, true));
            if (closeHit) hits.Add((index, true, true));
            if (!openHit && !closeHit && body.Contains(current.mousePosition)) hits.Add((index, false, false));
        }
        if (Application.isPlaying || lane.ReadOnly || hits.Count == 0) return;
        var handles = hits.Where(h => h.handle).ToArray();
        if (handles.Length > 0)
        {
            // An explicitly selected window wins coincident handles; the details
            // selector and overlap menu keep every other window accessible.
            var selectedHandles = handles.Where(h => selectedLaneIndex == trackIndex && selectedRangeIndex == h.index).ToArray();
            if (selectedHandles.Length > 0) handles = new[] { selectedHandles.Last() };
            if (handles.Length == 1)
            {
                var hit = handles[0];
                SelectRange(trackIndex, hit.index);
                markerMouseDown = current.mousePosition; markerDidDrag = false;
                draggingRangeTrack = trackIndex; draggingRangeIndex = hit.index; draggingRangeEnd = hit.end;
                draggingPlayerParryBody = false;
                var range = lane.GetRangeValue(source, hit.index);
                draggedNormalizedTime = hit.end ? range.y : range.x;
                isPlaying = false; current.Use(); return;
            }
        }
        int[] candidates = hits.Select(h => h.index).Distinct().ToArray();
        if (candidates.Length == 1)
        {
            SelectRange(trackIndex, candidates[0]);
            if (lane.Label == "Player Parry Window" && !lane.ReadOnly && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                draggingPlayerParryBody = true; markerMouseDown = current.mousePosition; markerDidDrag = false;
                playerParryDragRange = lane.GetRangeValue(source, candidates[0]);
                draggedNormalizedTime = playerParryDragRange.x;
                draggingRangeTrack = trackIndex; draggingRangeIndex = candidates[0]; PausePreview();
            }
        }
        else
        {
            var menu = new GenericMenu();
            foreach (int index in candidates)
            {
                int captured = index;
                menu.AddItem(new GUIContent("Window " + (index + 1)), selectedLaneIndex == trackIndex && selectedRangeIndex == index,
                    () => SelectRange(trackIndex, captured));
            }
            menu.ShowAsContext();
        }
        current.Use();
    }

    void AddRangeContextItems(GenericMenu menu, IAnimationVfxTimelineSource source, AnimationVfxTimelineLane lane, int trackIndex, float time)
    {
        for (int i = 0; i < lane.RangeCount; i++)
        {
            int index = i;
            string prefix = lane.RangeCount > 1 ? "Window " + (i + 1) + "/" : "";
            menu.AddItem(new GUIContent(prefix + "Select Window"), selectedLaneIndex == trackIndex && selectedRangeIndex == index,
                () => SelectRange(trackIndex, index));
            menu.AddItem(new GUIContent(prefix + "Set Open Here"), false, () =>
            {
                timelineDraft.Record(source, "Set Timeline Range Open");
                var range = lane.GetRangeValue(source, index);
                lane.SetRangeValue(source, index, new Vector2(Mathf.Min(time, range.y), range.y));
                source.Save(); SelectRange(trackIndex, index);
            });
            menu.AddItem(new GUIContent(prefix + "Set Close Here"), false, () =>
            {
                timelineDraft.Record(source, "Set Timeline Range Close");
                var range = lane.GetRangeValue(source, index);
                lane.SetRangeValue(source, index, new Vector2(range.x, Mathf.Max(time, range.x)));
                source.Save(); SelectRange(trackIndex, index);
            });
            if (lane.CanRemoveRange)
                menu.AddItem(new GUIContent(prefix + "Delete Window"), false, () => ChangeRangeCollection(source, lane, false, 0, index));
        }
    }
    void SelectVfxPlacement(SkillVfxAuthoringEntry entry)
    {
        SelectVfxPlacementObject(entry.GetPlacementTransform().gameObject);
        Tools.pivotMode = PivotMode.Pivot;
        SceneView.RepaintAll();
    }

    internal static string AnchorHierarchyPath(Transform transform)
    {
        if (transform == null) return "None";
        string path = transform.name;
        while (transform.parent != null) { transform = transform.parent; path = transform.name + "/" + path; }
        return path;
    }
    internal static void GetAnchorPreviewInfo(SetAnimationVfxData owner, AnimationVfxCue cue,
        out Transform resolved, out string fallback)
    {
        resolved = owner != null ? owner.ResolveEntryPreviewAnchor(cue) : null;
        fallback = null;
        if (resolved == null) { fallback = "No preview anchor is available. Choose a character and authoring source."; return; }
        var root = owner.ResolveEntryPreviewAnchor(new AnimationVfxCue { anchor = AnimationVfxAnchor.CasterRoot });
        var context = root != null ? root.GetComponent<CharacteContext>() : null;
        var user = context != null ? context.EnegySystem : null;
        var animator = SkillVfxAnchorResolver.CreateContext(root).Animator;
        string reason = null;
        switch (cue.anchor)
        {
            case AnimationVfxAnchor.CastOrigin:
                if (user == null || user.CastOrigin == null)
                    reason = "No Skill Cast Point is bound in this preview. Gameplay may use a weapon FirePoint instead.";
                break;
            case AnimationVfxAnchor.AimTransform:
                if (user == null || user.AimTransform == null)
                    reason = "No Aim Reference is bound in this preview. Gameplay may supply a different aiming reference.";
                break;
            case AnimationVfxAnchor.CustomChildPath:
                if (string.IsNullOrWhiteSpace(cue.customAnchorPath) || root == null || root.Find(cue.customAnchorPath.Trim()) == null)
                    reason = "The Character Child Path is empty or could not be found below the character root.";
                break;
            case AnimationVfxAnchor.GenericBone:
                if (animator == null || string.IsNullOrWhiteSpace(cue.customAnchorPath) || animator.transform.Find(cue.customAnchorPath.Trim()) == null)
                    reason = "The Animator Bone Path is empty or could not be found below the Animator.";
                break;
            case AnimationVfxAnchor.HumanoidBone:
                if (animator == null || !animator.isHuman || animator.GetBoneTransform(cue.humanoidBone) == null)
                    reason = "The selected Humanoid bone is unavailable. A valid Humanoid Avatar is required.";
                break;
        }
        if (reason != null) fallback = "Preview fallback: Character Root\n" + reason;
    }
    void RefreshVfxPreviewAtPlayhead()
    {
        // Re-sample on the next editor tick, outside IMGUI. Force-restarting the
        // VFX sample rebuilds anchor bindings without stopping animation,
        // changing the active section, or discarding the authored draft.
        RequestScrubSample(_playheadInCutscene);
    }

    bool CanRefreshVfxPlacementPreview => authoringTarget != null && !hitboxMode &&
        !EditorApplication.isPlayingOrWillChangePlaymode && AnimationMode.InAnimationMode();

    UndoPropertyModification[] OnVfxPlacementModified(UndoPropertyModification[] modifications)
    {
        liveVfxEntriesCollected = false;
        liveVfxNotifiedObjects.Clear();
        foreach (var modification in modifications)
        {
            var value = modification.currentValue;
            if (value?.target != null) QueueLiveVfxChange(value.target, value.target.GetInstanceID());
            if (value?.target is Component component &&
                component.GetComponentInParent<SkillVfxAuthoringSlot>(true)?.AuthoringOwner == authoringTarget)
                ResetScrubVfxReuse();
            if (value?.target is ScriptableObject || value?.target == authoringTarget ||
                value?.target is SkillVfxAuthoringEntry || value?.target is SkillVfxAuthoringSlot)
            { InvalidateAuthoringStatus(); Repaint(); }
            if (value?.target is not Transform changed || string.IsNullOrEmpty(value.propertyPath)) continue;
            if (!value.propertyPath.StartsWith("m_LocalPosition", StringComparison.Ordinal) &&
                !value.propertyPath.StartsWith("m_LocalRotation", StringComparison.Ordinal) &&
                !value.propertyPath.StartsWith("m_LocalScale", StringComparison.Ordinal)) continue;
            // Only authored effects/slots: animated bones and detached playback
            // objects must never trigger another resample on every preview tick.
            var slot = changed.GetComponentInParent<SkillVfxAuthoringSlot>(true);
            if (slot == null || slot.AuthoringOwner != authoringTarget) continue;
            InvalidateAuthoringStatus(); Repaint();
        }
        return modifications;
    }

    void OnVfxPlacementUndoRedo()
    {
        ResetScrubVfxReuse();
        InvalidateAuthoringStatus();
        // ObjectChangeEvents reports the actual restored objects, so unrelated
        // Undo operations do not restart every particle system in the timeline.
    }

    void ShowAddEventMenu(IAnimationVfxTimelineSource source)
    {
        var menu = new GenericMenu();
        AddTimelineBackgroundContextItems(menu, source, normalizedTime, _playheadInCutscene, _cutsceneNormalizedTime);
        menu.ShowAsContext();
    }
}
#endif
