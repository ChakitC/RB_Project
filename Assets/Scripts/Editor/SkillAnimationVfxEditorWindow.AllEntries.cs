#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] bool allEntriesView;
    [SerializeField] int allLoopCycles = 2;
    float allSeconds;
    string allSampleEntry;
    bool allScrubbing;
    Rect allTimelineRect;
    readonly AnimationTimelineViewport allViewport = new();
    bool ShowingAllEntries => allEntriesView && !hitboxMode &&
        authoringTarget != null && authoringTarget.TimelineSourceAsset is SkillDefinition skill && skill.UsesTargetRush;

    TargetRushTimelineSequence AllSequence()
    {
        EnsureTimelineDraft();
        return TargetRushTimelineSequence.Create(id =>
        {
            var source = timelineDraft?.Source(id);
            EnsureTimelineHitboxSession(source);
            timelineDraft?.MergeHitbox(hitboxSession, source);
            return source;
        }, allLoopCycles);
    }

    void SetAllEntriesView(bool enabled)
    {
        if (allEntriesView == enabled) return;
        StopPreview(true);
        allEntriesView = enabled;
        allSelectedEntry = null;
        allParrySelected = false;
        selectedEventId = null; selectedLaneIndex = -1; selectedAudioCue = -1;
        allViewport.Fit();
        Repaint();
    }

    void DrawAllEntries()
    {
        var sequence = AllSequence();
        EnsureParrySession(timelineDraft?.Source("main"));
        if (!sequence.IsValid)
        {
            EditorGUILayout.HelpBox("All needs valid Start, Loop and Hit clips with positive duration and speed. Choose an individual Entry to configure them.", MessageType.Warning);
            if (isPlaying) StopPreview(true);
            return;
        }
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || GetPreviewAnimator() == null))
            {
                if (GUILayout.Button(isPlaying ? "Pause" : "Play", EditorStyles.toolbarButton, GUILayout.Width(50)))
                { if (isPlaying) PausePreview(); else PlayAllPreview(); }
                RememberTimelinePlayButton();
                if (GUILayout.Button("Stop", EditorStyles.toolbarButton, GUILayout.Width(45))) StopPreview(true);
            }
            loopPlayback = GUILayout.Toggle(loopPlayback, "Repeat All", EditorStyles.toolbarButton, GUILayout.Width(80));
            DrawTimelineCameraToggle();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("+ Parry at Playhead", EditorStyles.toolbarButton, GUILayout.Width(125))) AddAllParryAtPlayhead();
                var segment = sequence.At(allSeconds);
                using (new EditorGUI.DisabledScope(segment == null || segment.MediaTime(allSeconds) > segment.End))
                {
                    if (GUILayout.Button(new GUIContent("+ DashFlare", "Add a dodge warning in the current phase. Loop VFX play on the first cycle."), EditorStyles.toolbarButton, GUILayout.Width(80)))
                    {
                        OpenAllEntry(segment, ClampAllMarkerTime(segment.Source, segment.MediaTime(allSeconds)));
                        var source = GetSource();
                        if (source?.EntryId == segment.Id) AddDashFlareAtPlayhead(source);
                        GUIUtility.ExitGUI();
                    }
                }
            }
            GUILayout.Label("Loop cycles", GUILayout.Width(70));
            EditorGUI.BeginChangeCheck();
            int cycles = EditorGUILayout.IntSlider(allLoopCycles, 1, 8, GUILayout.Width(165));
            if (EditorGUI.EndChangeCheck()) { StopPreview(true); allLoopCycles = cycles; }
            GUILayout.Label("Speed", GUILayout.Width(40));
            playbackSpeed = GUILayout.HorizontalSlider(playbackSpeed, .1f, 2f, GUILayout.Width(80));
            GUILayout.Label($"{playbackSpeed:0.00}x", GUILayout.Width(42));
            GUILayout.FlexibleSpace();
            GUILayout.Label($"{allSeconds:0.000}s / {sequence.Duration:0.000}s", GUILayout.Width(150));
        }
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.Label("All: Start → Loop → Hit", GUILayout.Width(175));
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("◀", EditorStyles.toolbarButton, GUILayout.Width(28))) StepAllPreview(-1);
                if (GUILayout.Button("▶", EditorStyles.toolbarButton, GUILayout.Width(28))) StepAllPreview(1);
                EditorGUI.BeginChangeCheck();
                float seconds = EditorGUILayout.DelayedFloatField(allSeconds, GUILayout.Width(65));
                if (EditorGUI.EndChangeCheck()) ScrubAll(seconds);
            }
            GUILayout.Label("s"); GUILayout.FlexibleSpace();
            viewport.snap = GUILayout.Toggle(viewport.snap, new GUIContent("Snap to Frame", "Hold Alt to bypass snapping."), EditorStyles.toolbarButton, GUILayout.Width(100));
            DrawBoxSelectionToggle();
            GUILayout.Label("Zoom", GUILayout.Width(35));
            float zoom = GUILayout.HorizontalSlider(allViewport.zoom, 1, 32, GUILayout.Width(90));
            if (zoom != allViewport.zoom) allViewport.SetZoom(zoom, allSeconds / sequence.Duration);
            if (GUILayout.Button("Fit", EditorStyles.toolbarButton, GUILayout.Width(35))) allViewport.Fit();
        }
        EditorGUILayout.HelpBox("Ctrl/Shift-click VFX or Hitbox events in the same phase to select several, then drag them together. Escape clears the selection. AudioCue/Parry markers move individually. Each marker stays in its phase. Loop media cues run once; Parry windows repeat each cycle.", MessageType.Info);
        DrawRushTimingSummary(sequence.Segments[1].Source);
        DrawWorkspace(area => DrawAllTimeline(area, sequence), DrawAllEventDetails, 355);
    }

    void DrawAllTimeline(Rect area, TargetRushTimelineSequence sequence)
    {
        boxMarkers.Clear();
        string[] labels = { "Animation", "VFX", "AudioCue", "Cast Point", "Placement Point", "Hitbox", "Other Events", "Parry" };
        cameraShakeRows.Clear();
        foreach (var segment in sequence.Segments) AddCameraShakeRows(segment.Source, false);
        if (cameraShakeDragControl != 0 && !cameraShakeRows.Exists(r => r.Key == cameraShakeDragKey)) EndCameraShakeDrag();
        float height = RulerHeight + labels.Length * TrackHeight;
        GUI.Box(area, GUIContent.none);
        Rect timeline = new(area.x + LabelWidth, area.y, Mathf.Max(1, area.width - LabelWidth), Mathf.Min(area.height - 18, height));
        if (Event.current.type == EventType.Repaint) allTimelineRect = timeline;
        HandleTimelineWheelZoom(timeline, allViewport, 32);
        BeginSpaceScrub(timeline);
        for (int i = 0; i < labels.Length; i++)
            GUI.Label(new Rect(area.x + 5, area.y + RulerHeight + i * TrackHeight + 10, LabelWidth - 10, 20), labels[i], EditorStyles.miniBoldLabel);
        GUI.BeginGroup(timeline);
        allMarkerControl = GUIUtility.GetControlID("AllTimelineMarker".GetHashCode(), FocusType.Passive);
        var visible = new Rect(0, 0, timeline.width, timeline.height);
        float X(float seconds) => allViewport.ToPixel(visible, seconds / sequence.Duration);
        foreach (var binding in cameraShakeRows)
        {
            var segment = sequence.Segments.Find(s => s.Id == binding.Entry);
            if (segment == null) continue;
            var row = new Rect(0, RulerHeight + (binding.Hit ? 5 : 1) * TrackHeight, visible.width, TrackHeight);
            DrawCameraShakeDuration(binding, row, X(segment.MarkerTime(binding.Start)),
                visible.width / (sequence.Duration * allViewport.Span), 0, visible.width);
        }
        float step = AnimationTimelineViewport.TickStep(sequence.Duration * allViewport.Span, visible.width);
        for (float time = Mathf.Ceil(allViewport.start * sequence.Duration / step) * step; time <= sequence.Duration; time += step)
        {
            float x = X(time); if (x > visible.width) break;
            EditorGUI.DrawRect(new Rect(x, 20, 1, visible.height - 20), new Color(1, 1, 1, .08f));
            GUI.Label(new Rect(x + 3, 0, 75, 20), $"{time:0.##}s", EditorStyles.miniLabel);
        }
        foreach (var segment in sequence.Segments)
        {
            float left = X(segment.Offset), right = X(segment.Finish);
            Color color = segment.Id == "main" ? new Color(.64f, .31f, .19f) : segment.Cycles > 1 ? new Color(.22f, .46f, .36f) : new Color(.19f, .38f, .57f);
            Rect block = new(left + 1, RulerHeight + 5, right - left - 2, TrackHeight - 10);
            EditorGUI.DrawRect(block, color);
            GUI.Label(block, $"{segment.Label}{(segment.Cycles > 1 ? " ×" + segment.Cycles : "")} · {segment.Clip.name}", EditorStyles.whiteMiniLabel);
            for (int cycle = 1; cycle < segment.Cycles; cycle++)
                EditorGUI.DrawRect(new Rect(X(segment.Offset + segment.Duration * cycle / segment.Cycles), RulerHeight + 5, 1, TrackHeight - 10), new Color(1, 1, 1, .3f));
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && Event.current.clickCount == 2 && block.Contains(Event.current.mousePosition))
            { OpenAllEntry(segment, segment.Start); Event.current.Use(); }

            var events = segment.Source.Transition.SerializedEvents;
            DrawAllParryMarkers(segment, X);
            int vfxCueIndex = 0;
            int count = Mathf.Max(0, (events?.NormalizedTimes?.Length ?? 1) - 1);
            for (int i = 0; i < count; i++)
            {
                string name = events.Names != null && i < events.Names.Length ? events.Names[i]?.name : "Event";
                Enum.TryParse(name, true, out CombatTimelineEventName kind);
                if (kind == CombatTimelineEventName.Vfx)
                    name = BuildVfxMarkerLabel(segment.Source, segment.Id, vfxCueIndex++);
                int row = kind == CombatTimelineEventName.Vfx ? 1 : kind == CombatTimelineEventName.HitStart || kind == CombatTimelineEventName.HitEnd ? 5 : 6;
                bool editable = (row == 1 || row == 5) && !IsEventReadOnly(segment.Source, kind);
                DrawAllMarker(segment, events.NormalizedTimes[i], row, name ?? "Event", new Color(1, .7f, .25f), X, editable ? i : -1);
            }
            var audio = (segment.Source as IAnimationAudioTimelineSource)?.AudioTrack;
            if (audio?.cues != null)
                for (int i = 0; i < audio.cues.Count; i++)
                {
                    var cue = audio.cues[i];
                    if (cue != null) DrawAllMarker(segment, cue.normalizedTime, 2, cue.cue != null ? cue.cue.name : cue.action.ToString(), new Color(.5f, .85f, 1), X, i, true);
                }
            if (segment.Id == "main")
            {
                DrawAllMarker(segment, segment.Source.PointValue, 3, "Cast", new Color(.65f, 1, .45f), X);
                foreach (var lane in segment.Source.Lanes)
                    if (lane.Kind == AnimationVfxTimelineLaneKind.Point && lane.Label == "Placement Point")
                        DrawAllMarker(segment, lane.GetPointValue(segment.Source), 4, "Placement", new Color(.85f, .65f, 1), X);
            }
        }
        DrawAllRushTravelOverlay(visible, sequence, X);
        EditorGUI.DrawRect(new Rect(X(allSeconds), 0, 2, visible.height), new Color(1, .25f, .15f));
        var e = Event.current;
        if (allDragging && e.type == EventType.MouseDrag)
        {
            if (Vector2.Distance(e.mousePosition, allMarkerMouseDown) >= 4)
                MoveAllMarker(allViewport.ToTime(visible, e.mousePosition.x - allMarkerGrabOffset) * sequence.Duration);
            e.Use();
        }
        if (allDragging && e.rawType == EventType.MouseUp)
        { EndAllMarkerDrag(); e.Use(); }
        HandleBoxSelection(visible, null, sequence);
        if (!EditorApplication.isPlayingOrWillChangePlaymode && e.button == 0)
        {
            if (e.type == EventType.MouseDown && visible.Contains(e.mousePosition)) allScrubbing = true;
            if (allScrubbing && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            { ScrubAll(allViewport.ToTime(visible, e.mousePosition.x) * sequence.Duration); e.Use(); }
            if (e.rawType == EventType.MouseUp) allScrubbing = false;
        }
        GUI.EndGroup();
        allViewport.start = GUI.HorizontalScrollbar(new Rect(timeline.x, area.yMax - 16, timeline.width, 16), allViewport.start, allViewport.Span, 0, 1);
    }

    void DrawAllMarker(TargetRushTimelineSequence.Segment segment, float time, int row, string label, Color color, Func<float, float> x, int index = -1, bool audio = false)
    {
        if (!float.IsFinite(time) || time < segment.Start || time > segment.End) return;
        Rect marker = new(x(segment.MarkerTime(time)) - 4, RulerHeight + row * TrackHeight + 6, 8, TrackHeight - 12);
        if ((row == 1 && cameraShakeRows.Exists(r => !r.Hit)) || (row == 5 && cameraShakeRows.Exists(r => r.Hit))) marker.yMin += 11;
        var id = index < 0 ? null : audio ? timelineDraft.AudioId(segment.Source, index) : timelineDraft.IdAt(segment.Source, index);
        if (id != null) AddBoxMarker(segment.Source, id, marker, false);
        bool selected = id != null && allSelectedEntry == segment.Id && (selectedEventId == id || IsGroupMarkerSelected(segment.Source, id));
        if (selected) EditorGUI.DrawRect(new Rect(marker.x - 2, marker.y - 2, marker.width + 4, marker.height + 4), Color.white);
        EditorGUI.DrawRect(marker, color);
        GUI.Label(new Rect(marker.xMax + 3, marker.y, 130, 22), new GUIContent(label, segment.Label + " / " + label), EditorStyles.miniLabel);
        if (index >= 0) EditorGUIUtility.AddCursorRect(marker, MouseCursor.SlideArrow);
        if (index >= 0 && Event.current.type == EventType.MouseDown && Event.current.button == 0 && MarkerHit(marker, Event.current.mousePosition))
        {
            SelectAllMarker(segment.Id, index, audio);
            if (!EditorApplication.isPlayingOrWillChangePlaymode && selectedEventId == id)
            {
                BeginAllMarkerDrag(); GUIUtility.hotControl = allMarkerControl;
                allMarkerMouseDown = Event.current.mousePosition;
                allMarkerGrabOffset = Event.current.mousePosition.x - x(segment.MarkerTime(time));
            }
            GUIUtility.keyboardControl = 0; Event.current.Use();
        }
        else if (index < 0 && Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
            Event.current.clickCount == 2 && MarkerHit(marker, Event.current.mousePosition))
        { OpenAllEntry(segment, time); Event.current.Use(); }
    }

    void OpenAllEntry(TargetRushTimelineSequence.Segment segment, float time)
    {
        SetAllEntriesView(false);
        SetSourceSelection(authoringTarget.TimelineSourceAsset, segment.Id);
        ScrubTo(time);
    }

    void ScrubAll(float seconds)
    {
        StopTimelineCameraPreview();
        StopAudioPreview();
        PausePreview();
        allSeconds = Mathf.Clamp(seconds, 0, AllSequence().Duration);
        RequestScrubSample(false);
    }

    void StepAllPreview(int direction)
    {
        var segment = AllSequence().At(allSeconds);
        if (segment == null) return;
        ScrubAll(allSeconds + direction / Mathf.Max(1, segment.Clip.frameRate) / segment.Speed);
    }

    void PlayAllPreview()
    {
        var sequence = AllSequence();
        if (!sequence.IsValid || GetPreviewAnimator() == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (allSeconds >= sequence.Duration) allSeconds = 0;
        if (!TryResumeAudioPreview((sequence.At(allSeconds).Source as IAnimationAudioTimelineSource)?.AudioTrack))
        {
            StopAudioPreview(); allSampleEntry = null;
            audioPreviewScene = EditorSceneManager.NewPreviewScene();
            var host = new GameObject("Combined Timeline Audio") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(host, audioPreviewScene);
            previewAudioService = host.AddComponent<AudioService>();
            previewAudio = new AnimationAudioSession(GetPreviewAnimator().transform, previewAudioService);
        }
        isPlaying = true; _scrubSamplePending = false;
        SampleAllPreview(sequence, allSeconds, true);
        BeginTimelineCameraPreview();
        lastEditorTime = EditorApplication.timeSinceStartup; nextPreviewUpdateTime = 0;
        UpdateEditorUpdateSubscription();
    }

    void SampleAllPreview(TargetRushTimelineSequence sequence, float seconds, bool restart)
    {
        var segment = sequence.At(seconds);
        var animator = GetPreviewAnimator();
        if (segment == null || animator == null) return;
        bool changed = allSampleEntry != segment.Id;
        if (changed)
        {
            authoringTarget.CompleteTimelineVfxPreviewSession();
            allSampleEntry = segment.Id;
            BeginPreviewAudioPhase((segment.Source as IAnimationAudioTimelineSource)?.AudioTrack);
        }
        authoringTarget.SetActiveAuthoringEntry(segment.Id);
        normalizedTime = segment.PoseTime(seconds);
        ConfigureMainPreview(segment.Source, animator, segment.Clip);
        previewSession.Sample(normalizedTime);
        BuildTimelineEvents(segment.Source);
        vfxMarkerTimes.Clear();
        foreach (var item in timelineEvents)
            if (item.EventName == CombatTimelineEventName.Vfx) vfxMarkerTimes.Add(item.NormalizedTime * segment.Clip.length);
        SampleVfxWithEventPose(segment.Clip, segment.MediaTime(seconds), restart || changed);
        // VFX pose evaluation may sample an event in an earlier Loop cycle.
        previewSession.Sample(normalizedTime);
        if (isPlaying)
        {
            previewAudio?.Sample(-.000001f, Mathf.Min(segment.End, segment.MediaTime(seconds)));
            previewAudioService?.TickEditorPreview();
        }
    }

    void AdvanceAllPreview(float delta)
    {
        var sequence = AllSequence();
        if (!sequence.IsValid || GetPreviewAnimator() == null) { StopPreview(true); return; }
        float next = Mathf.Min(sequence.Duration, allSeconds + delta);
        // Sample outgoing phases before entering the next, including a frame that crosses two boundaries.
        foreach (var segment in sequence.Segments)
            if (allSeconds < segment.Finish && next >= segment.Finish)
                SampleAllPreview(sequence, Mathf.Max(segment.Offset, segment.Finish - .000001f), false);
        allSeconds = next;
        SampleAllPreview(sequence, allSeconds, false);
        if (next < sequence.Duration) return;
        authoringTarget.CompleteTimelineVfxPreviewSession();
        if (loopPlayback) { allSeconds = 0; allSampleEntry = null; SampleAllPreview(sequence, 0, true); }
        else { isPlaying = false; StopAudioPreview(); }
    }
}
#endif
