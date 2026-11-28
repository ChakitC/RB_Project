#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Animancer;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow : EditorWindow
{
    const string WindowTitle = "Animation Event VFX Timeline";
    const string MenuPath = "Tools/RB/Animation VFX/Animation Event VFX Timeline";
    const string LegacyMenuPath = "Tools/RB Tools/Skill Animation VFX Timeline";
    const string EventAssetFolder = "Assets/Data/CombatTimelineEvents";
    const float LabelWidth = 120f;
    const float RulerHeight = 28f;
    const float TrackHeight = 38f;
    const float MarkerWidth = 10f;
    const double PreviewUpdateInterval = 1d / 75d;

    readonly AnimationPreviewSession previewSession = new AnimationPreviewSession();
    readonly List<TimelineEvent> timelineEvents = new List<TimelineEvent>();
    readonly List<float> vfxMarkerTimes = new List<float>();
    readonly List<Track> tracks = new List<Track>();
    // Window-local hit geometry is also used by the live IMGUI regression checks.
    readonly Dictionary<string, Rect> eventMarkerRects = new();
    Vector2 windowGuiOrigin;

    [SerializeField] SetAnimationVfxData authoringTarget;
    [SerializeField] bool selectionLocked;
    enum PreviewMotion { PartyCommand, FullClip, InPlace }
    [SerializeField] PreviewMotion skillPreviewMotion = PreviewMotion.PartyCommand;
    bool isPlaying;
    bool loopPlayback;
    float playbackSpeed = 1f;
    float normalizedTime;
    double lastEditorTime;
    double nextPreviewUpdateTime;
    bool editorUpdateSubscribed;
    bool _scrubSamplePending;
    bool _scrubSampleIsCutscene;
    int draggingEventIndex = -1;
    int selectedEventIndex = -1;
    int draggingPointTrack = -1;
    int draggingRangeTrack = -1;
    int draggingRangeIndex;
    [SerializeField] int selectedRangeIndex;
    bool draggingRangeEnd;
    float draggedNormalizedTime;

    bool _cutsceneModeActive;
    float _cutsceneSkillFraction;
    bool _playheadInCutscene;
    float _cutsceneNormalizedTime;
    int _draggingCutsceneEventIndex = -1;
    readonly List<TimelineEvent> _cutsceneTimelineEvents = new List<TimelineEvent>();

    [MenuItem(MenuPath)]
    static void OpenWindow()
    {
        Open();
    }

    [MenuItem(LegacyMenuPath)]
    static void OpenLegacyWindow()
    {
        Open();
    }

    static void Open()
    {
        SkillAnimationVfxEditorWindow window = GetWindow<SkillAnimationVfxEditorWindow>(WindowTitle);
        window.minSize = new Vector2(720f, 430f);
        window.TryUseCurrentSelection();
        window.Show();
    }

    void OnEnable()
    {
        SceneView.beforeSceneGui += PrepareWorldVfxPivot;
        SceneView.duringSceneGui += DrawWorldVfxPivot;
        SceneView.duringSceneGui -= DrawActivationZoneScene;
        SceneView.duringSceneGui += DrawActivationZoneScene;
        SceneView.duringSceneGui -= DrawShootPointPreview;
        SceneView.duringSceneGui += DrawShootPointPreview;
        SceneView.duringSceneGui -= DrawParryPositionScene;
        SceneView.duringSceneGui += DrawParryPositionScene;
        wantsMouseMove = true;
        EnsureTimelineDraft();
        InitializeHitboxAuthoring();
        EditorApplication.update -= OnEditorUpdate;
        editorUpdateSubscribed = false;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        Selection.selectionChanged -= OnSelectionChanged;
        Selection.selectionChanged += OnSelectionChanged;
        EditorApplication.hierarchyChanged -= HierarchyChanged;
        EditorApplication.hierarchyChanged += HierarchyChanged;
        Undo.undoRedoPerformed -= HierarchyChanged;
        Undo.undoRedoPerformed += HierarchyChanged;
        Undo.postprocessModifications -= OnVfxPlacementModified;
        Undo.postprocessModifications += OnVfxPlacementModified;
        Undo.undoRedoPerformed -= OnVfxPlacementUndoRedo;
        Undo.undoRedoPerformed += OnVfxPlacementUndoRedo;
        ObjectChangeEvents.changesPublished -= OnLiveVfxObjectsChanged;
        ObjectChangeEvents.changesPublished += OnLiveVfxObjectsChanged;
        EditorApplication.projectChanged -= ResetScrubVfxReuse;
        EditorApplication.projectChanged += ResetScrubVfxReuse;
        hierarchyStatusDirty = true;
        SkillVfxAuthoringEntry.PreviewActivityChanged -= OnPreviewActivityChanged;
        SkillVfxAuthoringEntry.PreviewActivityChanged += OnPreviewActivityChanged;
        SkillVfxAuthoringEntry.CleanupOrphanedVisualPreviews();
        UpdateAuthoringDirtyState();
        if (!hasUnsavedChanges) TryUseCurrentSelection();
        UpdateEditorUpdateSubscription();
    }

    void OnDisable()
    {
        SceneView.beforeSceneGui -= PrepareWorldVfxPivot;
        SceneView.duringSceneGui -= DrawWorldVfxPivot;
        ReleaseWorldVfxPivot();
        SceneView.duringSceneGui -= DrawActivationZoneScene;
        SceneView.duringSceneGui -= DrawShootPointPreview;
        SceneView.duringSceneGui -= DrawParryPositionScene;
        CleanupParryPositionPreview();
        EndTimelinePan();
        CancelBoxSelection();
        EndCameraShakeDrag();
        EndAllMarkerDrag();
        if (markerUndoGroup >= 0) { Undo.CollapseUndoOperations(markerUndoGroup); markerUndoGroup = -1; }
        StopHitboxAuthoring();
        EndParryDrag();
        if (parrySession != null && !parrySession.IsDirty) ReleaseParrySession();
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        Selection.selectionChanged -= OnSelectionChanged;
        EditorApplication.hierarchyChanged -= HierarchyChanged;
        Undo.undoRedoPerformed -= HierarchyChanged;
        Undo.postprocessModifications -= OnVfxPlacementModified;
        Undo.undoRedoPerformed -= OnVfxPlacementUndoRedo;
        ObjectChangeEvents.changesPublished -= OnLiveVfxObjectsChanged;
        EditorApplication.projectChanged -= ResetScrubVfxReuse;
        SkillVfxAuthoringEntry.PreviewActivityChanged -= OnPreviewActivityChanged;
        StopPreview(true);
        StopEditorUpdates();
    }

    void OnGUI()
    {
        bool readOnlyEvent = Event.current.type == EventType.Layout || Event.current.type == EventType.Repaint ||
            Event.current.type == EventType.MouseMove;
        if (!readOnlyEvent) InvalidateAuthoringStatus();
        readingTimelineView = readingTimelineGui = readOnlyEvent;
        guiSource = null;
        try { DrawWindowGUI(); }
        finally
        {
            readingTimelineView = readingTimelineGui = false;
            guiSource = null;
            if (!readOnlyEvent || GUI.changed) InvalidateAuthoringStatus();
            RefreshAuthoringDirtyIndicator();
        }
    }

    void DrawWindowGUI()
    {
        if (timelinePanControl != 0 && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        { EndTimelinePan(); Event.current.Use(); }
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape &&
            !EditorGUIUtility.editingTextField && (boxSelecting || selectedMarkerIds.Count > 0))
        {
            ClearMarkerGroup(); selectedEventId = null;
            if (markerUndoGroup >= 0) { Undo.CollapseUndoOperations(markerUndoGroup); markerUndoGroup = -1; }
            draggingEventIndex = _draggingCutsceneEventIndex = -1;
            EndAllMarkerDrag(); Event.current.Use();
        }
        if (Event.current.type == EventType.Repaint) { cameraShakeHandleRects.Clear(); cameraShakeVfxToggleRects.Clear(); vfxDetailsFoldoutRects.Clear(); }
        if (cameraShakeDragControl != 0 && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        { EndCameraShakeDrag(); Event.current.Use(); }
        if (Event.current.type == EventType.Repaint) windowGuiOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
        if (DrawInspectorRequest()) return;
        HandleHitboxToolKey(this);
        HandlePreviewShortcuts();
        HandleTimelineEditKeys();
        ClearDestroyedAuthoringTarget();
        GuardExternalHitboxSourceChange();
        GuardExternalParrySourceChange();
        DrawHitboxModeSelector();
        DrawCharacterPreviewBar();
        DrawHierarchySelectionStatus();
        if (hitboxMode) DrawHitboxSetup();
        else DrawAuthoringTarget();
        DrawSaveAllBar();
        DrawActivationZonePanel();
        if (hitboxMode)
        {
            DrawHitboxMode();
            return;
        }

        if (ShowingAllEntries)
        {
            DrawAllEntries();
            return;
        }

        IAnimationVfxTimelineSource source = GetSource();
        AnimationClip clip = GetClip(source);
        Animator animator = GetPreviewAnimator();

        EnsureParrySession(source);
        BuildTracks(source);
        DrawMultiModeToggle(source);

        DrawSourceSummary(source, clip, animator);
        DrawTransport(source, clip, animator);
        DrawRushTimingSummary(source);


        DrawTimelineWorkspace(source, clip);
    }

    void DrawAuthoringTarget()
    {
        EditorGUI.BeginChangeCheck();
        SetAnimationVfxData nextTarget = (SetAnimationVfxData)EditorGUILayout.ObjectField(
            "Authoring Component", authoringTarget, typeof(SetAnimationVfxData), true);
        if (EditorGUI.EndChangeCheck())
            SetAuthoringTarget(nextTarget);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Use Selection", GUILayout.Width(110f)))
                TryUseCurrentSelection(true);
            using (new EditorGUI.DisabledScope(authoringTarget == null))
            {
                if (GUILayout.Button("Select Target", GUILayout.Width(100f)))
                    Selection.activeObject = authoringTarget;
                if (GUILayout.Button("Refresh VFX", GUILayout.Width(100f)))
                    authoringTarget.RefreshAllVisuals();
                if (GUILayout.Button("Stop VFX", GUILayout.Width(85f)))
                    authoringTarget.StopAllVfx();
            }
        }

        if (authoringTarget == null)
            return;

        DrawSourceAssetPicker(false);

        List<AnimationVfxTimelineEntry> sourceEntries =
            AnimationVfxTimelineSourceFactory.GetEntries(authoringTarget.TimelineSourceAsset);
        if (sourceEntries.Count > 0)
        {
            bool hasAll = authoringTarget.TimelineSourceAsset is SkillDefinition rush && rush.UsesTargetRush;
            int offset = hasAll ? 1 : 0;
            int selected = FindEntryIndex(sourceEntries, authoringTarget.TimelineEntryId);
            int shown = hasAll && allEntriesView ? 0 : Mathf.Max(0, selected) + offset;
            string[] labels = new string[sourceEntries.Count + offset];
            if (hasAll) labels[0] = "All — Start → Loop → Hit";
            for (int i = 0; i < sourceEntries.Count; i++)
                labels[i + offset] = sourceEntries[i].DisplayName;
            int next = EditorGUILayout.Popup("Entry", shown, labels);
            if (next != shown)
            {
                SetAllEntriesView(hasAll && next == 0);
                if (!allEntriesView && next >= offset && next < labels.Length)
                    SetSourceSelection(authoringTarget.TimelineSourceAsset, sourceEntries[next - offset].Id);
            }
        }
        else if (authoringTarget.TimelineSourceAsset != null)
        {
            EditorGUILayout.HelpBox(
                "Unsupported source or Melee steps have no stable IDs. Run Tools > RB > Animation VFX > Assign Missing Melee Step IDs.",
                MessageType.Warning);
        }

    }

    static bool MarkerHit(Rect marker, Vector2 point) => new Rect(marker.center.x - 10, marker.y, 20, marker.height).Contains(point);

    static bool DrawTintedButton(string label, Color color)
    {
        Color previousColor = GUI.backgroundColor;
        GUI.backgroundColor = color;
        bool pressed = GUILayout.Button(label);
        GUI.backgroundColor = previousColor;
        return pressed;
    }

    void DrawSourceSummary(IAnimationVfxTimelineSource source, AnimationClip clip, Animator animator)
    {
        bool skillMotion = source?.SourceAsset is SkillDefinition &&
            !(source is IAnimationVfxTimelineMultiMode mode && mode.IsSecondaryMode);
        string motionLabel = skillMotion ? " · " + ObjectNames.NicifyVariableName(skillPreviewMotion.ToString()) : "";
        showSourceDetails = EditorGUILayout.Foldout(showSourceDetails, "Source details / Preview diagnostics" + motionLabel, true);
        if (!showSourceDetails) return;
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (skillMotion)
            {
                EditorGUI.BeginChangeCheck();
                skillPreviewMotion = (PreviewMotion)EditorGUILayout.EnumPopup("Skill Preview Motion", skillPreviewMotion);
                if (EditorGUI.EndChangeCheck()) RequestScrubSample(_playheadInCutscene);
                var skill = source.SourceAsset as SkillDefinition;
                var working = timelineDraft?.Working(skill) ?? skill;
                EditorGUI.BeginChangeCheck();
                bool preserveHeight = EditorGUILayout.Toggle(new GUIContent("Preserve Vertical Root Motion", "Keep this skill's jump height in Party Command preview and gameplay. Saved with Save All."), working.PreserveVerticalRootMotion);
                if (EditorGUI.EndChangeCheck()) SetPreserveVerticalRootMotion(source, preserveHeight);
                EditorGUILayout.HelpBox("Party Command follows the skill's vertical root motion setting and applies yaw. Full Clip: all authored root motion. In Place: keep the actor root fixed. Cutscene uses Full Clip.", MessageType.Info);
                if (clip != null && clip.hasRootCurves && animator != null && !animator.isHuman)
                {
                    string motionBone = AnimationGenericRootMotionPreview.FindBonePath(animator, clip);
                    EditorGUILayout.HelpBox(motionBone != null
                        ? "Generic root motion is extracted from " + motionBone + ". Absolute FBX offsets are removed from the model pose."
                        : "No unique imported Generic motion bone was found. Preview uses raw clip sampling; compare model placement before authoring root-relative VFX.",
                        motionBone != null ? MessageType.Info : MessageType.Warning);
                }
            }
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Source", source?.SourceAsset, typeof(ScriptableObject), false);
                EditorGUILayout.TextField("Entry", source?.DisplayName ?? "None");
                EditorGUILayout.ObjectField("Animation Clip", clip, typeof(AnimationClip), false);
                EditorGUILayout.ObjectField("Scene Animator", animator, typeof(Animator), true);
            }

            if (authoringTarget == null)
                EditorGUILayout.HelpBox("Assign a SetAnimationVfxData component.", MessageType.Info);
            else if (source == null)
                EditorGUILayout.HelpBox("Select a Skill, Combo Skill, Animation Profile, or Cutscene entry.", MessageType.Warning);
            else if (clip == null)
                EditorGUILayout.HelpBox("The selected entry has no valid ClipTransition.", MessageType.Warning);

            EditorGUILayout.LabelField(
                "Manual Preview",
                $"Active: {SkillVfxAuthoringEntry.ActivePreviewCount} / " +
                $"Particles: {SkillVfxAuthoringEntry.ActivePreviewParticleSystemCount} / " +
                $"CFXR: {SkillVfxAuthoringEntry.ActivePreviewCartoonFxCallbackCount} / " +
                $"Update: {SkillVfxAuthoringEntry.ActivePreviewUpdateFps:0.0} FPS");
        }
    }

    void DrawTransport(IAnimationVfxTimelineSource source, AnimationClip clip, Animator animator)
    {
        bool canPreview = !Application.isPlaying && clip != null && animator != null && animator.gameObject.activeInHierarchy;
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            using (new EditorGUI.DisabledScope(!canPreview))
            {
                if (GUILayout.Button(new GUIContent(isPlaying ? "Pause" : "Play", "Tap Space: Play/Pause. Hold Space and move the mouse left/right to scrub. No click needed."), EditorStyles.toolbarButton, GUILayout.Width(58f)))
                {
                    if (isPlaying) PausePreview(); else PlayPreview(animator, clip);
                }
                RememberTimelinePlayButton();
                if (GUILayout.Button("Stop", EditorStyles.toolbarButton, GUILayout.Width(48f)))
                    StopPreview(true);
            }
            using (new EditorGUI.DisabledScope(source == null || clip == null || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("+ Add Event", EditorStyles.toolbarButton, GUILayout.Width(95))) ShowAddEventMenu(source);
            loopPlayback = GUILayout.Toggle(loopPlayback, "Loop", EditorStyles.toolbarButton, GUILayout.Width(48f));
            DrawTimelineCameraToggle();
            GUILayout.Label("Speed", GUILayout.Width(40f));
            playbackSpeed = GUILayout.HorizontalSlider(playbackSpeed, 0.1f, 2f, GUILayout.Width(100f));
            GUILayout.Label(playbackSpeed.ToString("0.00") + "x", GUILayout.Width(42f));
            GUILayout.FlexibleSpace();
            float length = clip != null ? clip.length : 0f;
            GUILayout.Label($"{normalizedTime * length:0.000}s / {length:0.000}s   {normalizedTime * 100f:0.0}%", GUILayout.Width(210f));
            using (new EditorGUI.DisabledScope(source?.SourceAsset == null))
            {
                if (GUILayout.Button("Ping Source", EditorStyles.toolbarButton, GUILayout.Width(80f)))
                    EditorGUIUtility.PingObject(source.SourceAsset);
            }
        }
        DrawTimingTools(source);
    }

    void BuildTracks(IAnimationVfxTimelineSource source)
    {
        using var profile = TracksMarker.Auto();
        tracks.Clear();
        _cutsceneSkillFraction = 0f;
        if (source is IAnimationVfxTimelineMultiMode m && m.ReferenceTransition is { IsValid: true } refT)
        {
            AnimationClip skillClip = GetClip(source);
            float refLen  = refT.Clip.length;
            float mainLen = skillClip != null ? skillClip.length : 0f;
            float total   = refLen + mainLen;
            _cutsceneSkillFraction = total > 0f ? refLen / total : 0f;
        }
        BuildTimelineEvents(source);
        tracks.Add(new Track("Animation", TrackKind.Animation, null));
        if (source != null)
        {
            for (int i = 0; i < source.Lanes.Count; i++)
            {
                var lane = source.Lanes[i];
                tracks.Add(new Track(lane.Label, ToTrackKind(lane.Kind), lane));
            }
        }
        if (ReleaseSkill(source) != null) tracks.Add(new Track("ProjectileRelease", TrackKind.ProjectileRelease, null));
        bool hasVfx = source != null && source.CueCount > 0;
        if (source is IAnimationVfxTimelineMultiMode multi && _cutsceneSkillFraction > 0f)
            hasVfx |= multi.ReferenceCueSource != null && multi.ReferenceCueSource.CueCount > 0;
        hasVfx |= timelineEvents.Exists(e => e.EventName == CombatTimelineEventName.Vfx) ||
            _cutsceneTimelineEvents.Exists(e => e.EventName == CombatTimelineEventName.Vfx);
        tracks.Add(new Track("VFX", TrackKind.Vfx, null));
        if ((source as IAnimationAudioTimelineSource)?.AudioTrack != null)
            tracks.Add(new Track("AudioCue", TrackKind.Audio, null));
        if (ShowParryTrack(source)) tracks.Add(new Track(parrySession.IsDirty ? "Parry Window *" : "Parry Window", TrackKind.Parry, null));
        if (timelineEvents.Exists(e => GetTrackIndex(e.EventName) < 0) ||
            _cutsceneTimelineEvents.Exists(e => GetTrackIndex(e.EventName) < 0))
            tracks.Add(new Track("Other Events", TrackKind.Other, null));
        BuildCameraShakeRows(source);
    }

    void DrawTimeline(Rect area, IAnimationVfxTimelineSource source, AnimationClip clip)
    {
        EditorGUI.DrawRect(area, new Color(.13f, .13f, .13f));
        for (int i = 0; i < tracks.Count; i++)
        {
            var row = GetTrackRect(area, i); DrawTrackBackground(row, tracks[i].Label, i);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
                new Rect(row.x, row.y, LabelWidth, row.height).Contains(Event.current.mousePosition))
            { selectedLaneIndex = i; selectedEventId = null; Event.current.Use(); }
        }
        Rect visible = new Rect(area.x + LabelWidth, area.y, Mathf.Max(1, area.width - LabelWidth), area.height);
        HandleTimelineWheelZoom(visible, viewport);
        GUI.BeginGroup(visible);
        try
        {
            var content = new Rect(0, 0, visible.width, visible.height);
            var inner = new Rect(-LabelWidth, 0, visible.width + LabelWidth, visible.height);
            DrawRuler(new Rect(0, 0, visible.width, RulerHeight), clip);
            if (source == null || clip == null) return;
            BeginSpaceScrub(viewport.Content(content));
            AnimationClip reference = source is IAnimationVfxTimelineMultiMode multi ? multi.ReferenceTransition?.Clip : null;
            DrawAnimationTrack(GetTrackContentRect(inner, FindTrack(TrackKind.Animation)), clip, _cutsceneSkillFraction, reference);
            DrawCameraShakeTracks(inner);
            DrawAdapterLanes(inner, source); DrawEventMarkers(inner, source); DrawParryRange(inner, source);
            DrawReleaseTrack(inner, source);
            DrawAudioTrack(inner, source);
            if (!timelineEvents.Any(v => v.EventName == CombatTimelineEventName.Vfx) && _cutsceneTimelineEvents.Count == 0)
            {
                var row = GetTrackRect(inner, FindTrack(TrackKind.Vfx));
                if (GUI.Button(new Rect(8, row.y + 7, 200, 24), "+ Add VFX at Playhead")) AddEventAtPlayhead(source, CombatTimelineEventName.Vfx);
            }
            DrawSingleRushTravelOverlay(content, source);
            DrawPlayhead(content); HandleTimelineContextMenu(content, source);
            HandleBoxSelection(content, source);
            HandleTimelineScrub(content, clip);
        }
        finally { GUI.EndGroup(); }
    }

    void DrawAdapterLanes(Rect area, IAnimationVfxTimelineSource source)
    {
        Event current = Event.current;
        for (int i = 0; i < tracks.Count; i++)
        {
            Track track = tracks[i];
            Rect row = GetTrackContentRect(area, i);
            if (track.Kind == TrackKind.Point)
            {
                float time = draggingPointTrack == i ? draggedNormalizedTime : track.Lane.GetPointValue(source);
                Rect marker = GetMarkerRect(row, time);
                DrawMarker(marker, new Color(1f, 0.72f, 0.18f), track.Lane.GetPointLabel(), 220f);
                if (!Application.isPlaying && !track.Lane.ReadOnly && current.type == EventType.MouseDown && current.button == 0 && MarkerHit(marker, current.mousePosition))
                {
                    selectedLaneIndex = i; selectedEventId = null; markerMouseDown = current.mousePosition; markerDidDrag = false;
                    draggingPointTrack = i;
                    draggedNormalizedTime = time;
                    isPlaying = false;
                    current.Use();
                }
            }
            else if (track.Kind == TrackKind.Range)
            {
                DrawRangeLane(row, source, track.Lane, i);
            }
        }

        if ((draggingPointTrack >= 0 || draggingRangeTrack >= 0) && current.type == EventType.MouseDrag)
        {
            int trackIndex = draggingPointTrack >= 0 ? draggingPointTrack : draggingRangeTrack;
            markerDidDrag |= (current.mousePosition - markerMouseDown).sqrMagnitude > 16;
            var dragRow = GetTrackContentRect(area, trackIndex);
            draggedNormalizedTime = draggingRangeTrack >= 0 && draggingPlayerParryBody
                ? Mathf.Clamp(SnapTime(source, playerParryDragRange.x + (current.mousePosition.x - markerMouseDown.x) /
                    Mathf.Max(1, GetMarkerRect(dragRow, 1).center.x - GetMarkerRect(dragRow, 0).center.x)),
                    0, 1 - (playerParryDragRange.y - playerParryDragRange.x))
                : SnapTime(source, MouseToNormalized(dragRow, current.mousePosition.x), draggingPointTrack >= 0 ? .999f : 1f);
            ScrubTo(draggedNormalizedTime);
            current.Use();
        }
        else if ((draggingPointTrack >= 0 || draggingRangeTrack >= 0) && current.rawType == EventType.MouseUp)
        {
            if (!markerDidDrag) { draggingPointTrack = draggingRangeTrack = -1; current.Use(); return; }
            timelineDraft.Record(source, "Move Timeline Point / Range");
            if (draggingPointTrack >= 0)
                tracks[draggingPointTrack].Lane.SetPointValue(source, draggedNormalizedTime);
            else
            {
                var lane = tracks[draggingRangeTrack].Lane;
                Vector2 range = lane.GetRangeValue(source, draggingRangeIndex);
                if (draggingPlayerParryBody) range = new Vector2(draggedNormalizedTime, draggedNormalizedTime + playerParryDragRange.y - playerParryDragRange.x);
                else if (draggingRangeEnd) range.y = draggedNormalizedTime; else range.x = draggedNormalizedTime;
                lane.SetRangeValue(source, draggingRangeIndex, ClampOrdered(range));
            }
            source.Save();
            draggingPointTrack = -1;
            draggingRangeTrack = -1;
            current.Use();
        }
    }

    void DrawEventMarkers(Rect area, IAnimationVfxTimelineSource source)
    {
        boxMarkers.Clear();
        var current = Event.current;
        if (current.type == EventType.Repaint) eventMarkerRects.Clear();
        var hits = new List<(TimelineEvent item, bool cutscene, Rect marker, string id)>();
        void DrawEvents(List<TimelineEvent> items, bool cutscene)
        {
            var idSource = cutscene ? timelineDraft.Source("cutscene") : source;
            DrawHitEventRanges(area, items, cutscene, idSource);
            foreach (var item in items)
            {
                int trackIndex = GetTrackIndex(item.EventName); if (trackIndex < 0) continue;
                var row = GetTrackContentRect(area, trackIndex);
                bool dragging = cutscene ? _draggingCutsceneEventIndex == item.SerializedIndex : draggingEventIndex == item.SerializedIndex;
                float time = dragging && markerDidDrag ? draggedNormalizedTime : item.NormalizedTime;
                var marker = cutscene ? GetCutsceneMarkerRect(row, time) : GetMarkerRect(row, time);
                marker = CameraShakeEventMarker(marker, item.EventName);
                string id = timelineDraft.IdAt(idSource, item.SerializedIndex);
                if (!IsEventReadOnly(idSource, item.EventName)) AddBoxMarker(idSource, id, marker, cutscene);
                if (current.type == EventType.Repaint && id != null)
                    eventMarkerRects[id] = new Rect(GUIUtility.GUIToScreenPoint(marker.position) - windowGuiOrigin, marker.size);
                bool selected = selectedEventCutscene == cutscene && (selectedEventId == id || IsGroupMarkerSelected(idSource, id));
                if (selected) EditorGUI.DrawRect(new Rect(marker.x - 2, marker.y - 2, marker.width + 4, marker.height + 4), Color.white);
                var color = GetEventColor(item.EventName); if (IsEventReadOnly(idSource, item.EventName)) color.a *= .5f;
                float next = items.Where(v => v.NormalizedTime > item.NormalizedTime && GetTrackIndex(v.EventName) == trackIndex)
                    .Select(v => (cutscene ? GetCutsceneMarkerRect(row, v.NormalizedTime) : GetMarkerRect(row, v.NormalizedTime)).x).DefaultIfEmpty(row.xMax).Min();
                DrawMarker(marker, color, item.DisplayName, Mathf.Max(0, Mathf.Min(100, next - marker.xMax - 5)));
                int count = items.Count(v => GetTrackIndex(v.EventName) == trackIndex && Mathf.Abs(v.NormalizedTime - item.NormalizedTime) < .000001f);
                if (count > 1) GUI.Label(new Rect(marker.x - 3, marker.y - 1, 24, 15), count.ToString(), EditorStyles.whiteMiniLabel);
                var hit = new Rect(marker.center.x - 10, marker.y, 20, marker.height);
                GUI.Label(hit, new GUIContent("", item.DisplayName + "\n" + time.ToString("0.0000") + "\nCtrl/Shift-click: toggle selection. Drag selected events together."), GUIStyle.none);
                if (hit.Contains(current.mousePosition)) hits.Add((item, cutscene, marker, id));
            }
        }
        DrawEvents(timelineEvents, false); DrawEvents(_cutsceneTimelineEvents, true);
        void Select(TimelineEvent item, bool cutscene, string id, bool beginDrag)
        {
            var selectedSource = cutscene ? timelineDraft.Source("cutscene") : source;
            bool toggle = beginDrag && (current.control || current.command || current.shift);
            if (!IsEventReadOnly(selectedSource, item.EventName))
            {
                if (!SelectMarkerForGroup(selectedSource, id, toggle)) { Repaint(); return; }
            }
            else ClearMarkerGroup();
            selectedEventId = id; selectedEventCutscene = cutscene; selectedEventIndex = item.SerializedIndex; selectedLaneIndex = -1; selectedAudioCue = -1;
            markerMouseDown = current.mousePosition; markerDidDrag = false;
            if (beginDrag && !IsEventReadOnly(selectedSource, item.EventName) && !Application.isPlaying)
            {
                if (cutscene) _draggingCutsceneEventIndex = item.SerializedIndex; else draggingEventIndex = item.SerializedIndex;
                draggedNormalizedTime = item.NormalizedTime;
                CaptureMarkerGroup(selectedSource);
            }
            if (cutscene) ScrubToCutscene(item.NormalizedTime); else ScrubTo(item.NormalizedTime);
            SelectTimelineVfxPivot(selectedSource, item.SerializedIndex);
            Repaint();
        }
        if (current.type == EventType.MouseDown && current.button == 0 && hits.Count > 0)
        {
            GUI.FocusControl(null); EditorGUIUtility.editingTextField = false;
            if (hits.Count == 1) { var hit = hits[0]; Select(hit.item, hit.cutscene, hit.id, true); }
            else
            {
                var menu = new GenericMenu();
                foreach (var hit in hits) { var capture = hit; menu.AddItem(new GUIContent(capture.item.DisplayName + " [" + (capture.item.SerializedIndex + 1) + "]"), selectedEventId == capture.id, () => Select(capture.item, capture.cutscene, capture.id, false)); }
                menu.ShowAsContext();
            }
            current.Use();
        }
        if (current.type == EventType.ContextClick && hits.Count > 0)
        {
            var menu = new GenericMenu();
            foreach (var hit in hits)
            {
                var capture = hit; var targetSource = hit.cutscene ? timelineDraft.Source("cutscene") : source;
                menu.AddItem(new GUIContent("Select/" + hit.item.DisplayName + " [" + (hit.item.SerializedIndex + 1) + "]"), false, () => Select(capture.item, capture.cutscene, capture.id, false));
                if (hit.item.EventName == CombatTimelineEventName.Vfx && !Application.isPlaying && !IsEventReadOnly(targetSource, hit.item.EventName))
                {
                    var expectedDraft = timelineDraft;
                    string entryId = targetSource.EntryId;
                    menu.AddItem(new GUIContent(hits.Count == 1 ? "Duplicate VFX" : "Duplicate VFX/" + hit.item.DisplayName + " [" + (hit.item.SerializedIndex + 1) + "]"), false,
                        () => DuplicateVfxEvent(expectedDraft, entryId, capture.id));
                }
                if (!IsEventReadOnly(targetSource, hit.item.EventName) && !Application.isPlaying)
                    menu.AddItem(new GUIContent("Remove/" + hit.item.DisplayName + " [" + (hit.item.SerializedIndex + 1) + "]"), false, () =>
                    {
                        if (capture.cutscene) RemoveCutsceneEvent(GetSource(), timelineDraft.IndexOf(timelineDraft.Source("cutscene"), capture.id));
                        else { var active = GetSource(); BuildTimelineEvents(active); selectedEventIndex = timelineDraft.IndexOf(active, capture.id); RemoveSelectedEvent(active); }
                    });
            }
            menu.ShowAsContext(); current.Use();
        }
        bool isCutscene = _draggingCutsceneEventIndex >= 0;
        int draggingIndex = isCutscene ? _draggingCutsceneEventIndex : draggingEventIndex;
        if (draggingIndex >= 0 && current.type == EventType.MouseDrag)
        {
            markerDidDrag |= (current.mousePosition - markerMouseDown).sqrMagnitude > 16;
            if (markerDidDrag)
            {
                var item = isCutscene ? FindCutsceneTimelineEvent(draggingIndex) : FindTimelineEvent(draggingIndex);
                var row = GetTrackContentRect(area, GetTrackIndex(item.EventName));
                float time = isCutscene ? Mathf.InverseLerp(row.xMin, row.xMax, current.mousePosition.x) / Mathf.Max(.0001f, _cutsceneSkillFraction) : MouseToNormalized(row, current.mousePosition.x);
                draggedNormalizedTime = SnapTime(isCutscene ? timelineDraft.Source("cutscene") : source, time, .999f);
                if (markerUndoGroup < 0) { Undo.IncrementCurrentGroup(); markerUndoGroup = Undo.GetCurrentGroup(); }
                var moveSource = isCutscene ? timelineDraft.Source("cutscene") : source;
                if (!MoveMarkerGroup(moveSource, draggedNormalizedTime))
                {
                    if (isCutscene) CommitCutsceneEventTime(source, draggingIndex, draggedNormalizedTime);
                    else CommitEventTime(source, draggingIndex, draggedNormalizedTime);
                }
                if (isCutscene) _draggingCutsceneEventIndex = selectedEventIndex; else draggingEventIndex = selectedEventIndex;
                if (isCutscene) ScrubToCutscene(draggedNormalizedTime); else ScrubTo(draggedNormalizedTime);
            }
            current.Use();
        }
        if (draggingIndex >= 0 && current.rawType == EventType.MouseUp)
        {
            if (markerUndoGroup >= 0) { Undo.CollapseUndoOperations(markerUndoGroup); markerUndoGroup = -1; }
            groupDragTimes.Clear();
            draggingEventIndex = _draggingCutsceneEventIndex = -1; markerDidDrag = false; current.Use();
        }
    }

    void DrawRuler(Rect area, AnimationClip clip)
    {
        EditorGUI.DrawRect(area, new Color(.17f, .17f, .17f));
        float length = clip != null ? clip.length : 0;
        float total = _cutsceneSkillFraction > 0 ? length / Mathf.Max(.001f, 1 - _cutsceneSkillFraction) : length;
        if (total <= 0) return;
        float step = AnimationTimelineViewport.TickStep(total * viewport.Span, area.width);
        float start = Mathf.Ceil(viewport.start * total / step) * step;
        var reference = GetCutsceneClip(GetSource());
        if (viewport.frames)
        {
            void DrawFrames(AnimationClip active, float offset, string prefix)
            {
                if (!AnimationTimelineViewport.HasFrames(active)) return;
                float stride = AnimationTimelineViewport.TickStep(total * viewport.Span, area.width, active.frameRate);
                float begin = Mathf.Ceil(Mathf.Max(0, viewport.start * total - offset) / stride) * stride;
                float end = Mathf.Min(active.length, (viewport.start + viewport.Span) * total - offset);
                for (float local = begin; local <= end + .000001f; local += stride)
                {
                    float x = viewport.ToPixel(area, (offset + local) / total);
                    EditorGUI.DrawRect(new Rect(x, area.yMax - 8, 1, 8), new Color(.55f, .55f, .55f));
                    GUI.Label(new Rect(x + 2, area.y + 2, 68, 18), prefix + Mathf.RoundToInt(local * active.frameRate) + "f", EditorStyles.miniLabel);
                }
            }
            if (_cutsceneSkillFraction > 0) DrawFrames(reference, 0, "C ");
            DrawFrames(clip, total * _cutsceneSkillFraction, _cutsceneSkillFraction > 0 ? "M " : "");
        }
        else
        for (float t = start; t <= (viewport.start + viewport.Span) * total + .00001f; t += step)
        {
            float x = viewport.ToPixel(area, t / total);
            EditorGUI.DrawRect(new Rect(x, area.yMax - 8, 1, 8), new Color(.55f, .55f, .55f));
            bool cutscene = _cutsceneSkillFraction > 0 && t < total * _cutsceneSkillFraction;
            var currentClip = cutscene ? reference : clip;
            float local = cutscene ? t : t - total * _cutsceneSkillFraction;
            string label = viewport.frames && AnimationTimelineViewport.HasFrames(currentClip)
                ? (cutscene ? "C " : _cutsceneSkillFraction > 0 ? "M " : "") + Mathf.RoundToInt(local * currentClip.frameRate) + "f"
                : t.ToString("0.###") + "s";
            GUI.Label(new Rect(x + 2, area.y + 2, 68, 18), label, EditorStyles.miniLabel);
        }
        if (_cutsceneSkillFraction > 0) EditorGUI.DrawRect(new Rect(viewport.ToPixel(area, _cutsceneSkillFraction), area.y, 2, area.height), new Color(.3f, .9f, .6f));
    }

    static void DrawTrackBackground(Rect row, string label, int index)
    {
        EditorGUI.DrawRect(row, index % 2 == 0 ? new Color(0.19f, 0.19f, 0.19f) : new Color(0.16f, 0.16f, 0.16f));
        EditorGUI.DrawRect(new Rect(row.x, row.yMax - 1f, row.width, 1f), new Color(0.08f, 0.08f, 0.08f));
        GUI.Label(new Rect(row.x + 6f, row.y + 9f, LabelWidth - 10f, 20f), label, EditorStyles.miniBoldLabel);
    }

    static void DrawAnimationTrack(Rect row, AnimationClip clip, float cutsceneFraction = 0f, AnimationClip refClip = null)
    {
        float totalW = row.width - 4f;
        if (cutsceneFraction > 0f && refClip != null)
        {
            float cw = totalW * cutsceneFraction;
            Rect cr = new Rect(row.x + 2f, row.y + 7f, cw, row.height - 14f);
            EditorGUI.DrawRect(cr, new Color(0.18f, 0.48f, 0.38f));
            GUI.Label(new Rect(cr.x + 4f, cr.y + 2f, Mathf.Max(0f, cr.width - 8f), 18f),
                $"{refClip.name}  ({refClip.length:0.00}s)", EditorStyles.whiteMiniLabel);
            float sw = totalW * (1f - cutsceneFraction);
            Rect sr = new Rect(row.x + 2f + cw, row.y + 7f, sw, row.height - 14f);
            EditorGUI.DrawRect(sr, new Color(0.18f, 0.38f, 0.58f));
            GUI.Label(new Rect(sr.x + 4f, sr.y + 2f, Mathf.Max(0f, sr.width - 8f), 18f), clip.name, EditorStyles.whiteMiniLabel);
        }
        else
        {
            Rect rect = new Rect(row.x + 2f, row.y + 7f, totalW, row.height - 14f);
            EditorGUI.DrawRect(rect, new Color(0.18f, 0.38f, 0.58f));
            GUI.Label(new Rect(rect.x + 6f, rect.y + 2f, rect.width - 12f, 18f), clip.name, EditorStyles.whiteMiniLabel);
        }
    }

    void HandleTimelineScrub(Rect contentArea, AnimationClip clip)
    {
        Event current = Event.current;
        if (draggingEventIndex >= 0 || _draggingCutsceneEventIndex >= 0 || draggingPointTrack >= 0 || draggingRangeTrack >= 0 || current.button != 0)
            return;
        bool scrub = current.type == EventType.MouseDown || current.type == EventType.MouseDrag;
        if (!scrub || !contentArea.Contains(current.mousePosition))
            return;
        isPlaying = false;
        float rawNorm = viewport.ToTime(contentArea, current.mousePosition.x);
        if (_cutsceneSkillFraction > 0f && rawNorm < _cutsceneSkillFraction)
        {
            ScrubToCutscene(rawNorm / _cutsceneSkillFraction);
        }
        else
        {
            _playheadInCutscene = false;
            ScrubTo(MouseToNormalized(viewport.Content(contentArea), current.mousePosition.x));
        }
        current.Use();
    }

    void HandleTimelineContextMenu(Rect contentArea, IAnimationVfxTimelineSource source)
    {
        Event current = Event.current;
        if (current.type != EventType.ContextClick || !contentArea.Contains(current.mousePosition))
            return;
        int trackIndex = Mathf.FloorToInt((current.mousePosition.y - contentArea.y - RulerHeight) / TrackHeight);
        // Animation and empty timeline space remain entry points for hidden rows.
        bool background = trackIndex < 0 || trackIndex >= tracks.Count;
        float rawNorm = viewport.ToTime(contentArea, current.mousePosition.x);
        bool clickInCutscene = _cutsceneSkillFraction > 0f && rawNorm < _cutsceneSkillFraction;
        float capturedCutsceneTime = clickInCutscene ? Mathf.Clamp01(rawNorm / _cutsceneSkillFraction) : 0f;
        float time = clickInCutscene ? 0f : MouseToNormalized(viewport.Content(contentArea), current.mousePosition.x);
        if (!background && tracks[trackIndex].Kind == TrackKind.Parry && !clickInCutscene && parrySession != null)
        {
            Rect row = viewport.Content(GetTrackRect(contentArea, trackIndex));
            for (int i = 0; i < parrySession.WindowCount; i++)
            {
                if (GetMarkerRect(row, parrySession.StartAt(i)).Contains(current.mousePosition))
                { time = parrySession.StartAt(i); break; }
                if (GetMarkerRect(row, parrySession.EndAt(i)).Contains(current.mousePosition))
                { time = parrySession.EndAt(i); break; }
            }
        }
        var menu = new GenericMenu();
        if (background || tracks[trackIndex].Kind == TrackKind.Animation)
            AddTimelineBackgroundContextItems(menu, source, time, clickInCutscene, capturedCutsceneTime);
        else if (tracks[trackIndex].Kind == TrackKind.ProjectileRelease)
            AddReleaseContextItems(menu, source, viewport.Content(GetTrackRect(contentArea, trackIndex)), current.mousePosition, time);
        else AddTimelineRowContextItems(menu, source, trackIndex, time, clickInCutscene, capturedCutsceneTime);
        if (menu.GetItemCount() > 0) menu.ShowAsContext();
        current.Use();
    }

    void AddTimelineBackgroundContextItems(GenericMenu menu, IAnimationVfxTimelineSource source,
        float time, bool clickInCutscene, float capturedCutsceneTime)
    {
        if (source == null) return;
        if (Application.isPlaying)
        {
            menu.AddDisabledItem(new GUIContent("Exit Play Mode to edit"));
            return;
        }
        foreach (CombatTimelineEventName eventName in Enum.GetValues(typeof(CombatTimelineEventName)))
        {
            if (eventName is CombatTimelineEventName.None or CombatTimelineEventName.ProjectileRelease) continue;
            AddTimelineEventContextItem(menu, source, eventName, time, clickInCutscene, capturedCutsceneTime);
        }
        if (IsParryMainSource(source) && !clickInCutscene)
            AddParryContextItems(menu, source, time, false);
    }

    void AddTimelineRowContextItems(GenericMenu menu, IAnimationVfxTimelineSource source, int trackIndex,
        float time, bool clickInCutscene, float capturedCutsceneTime)
    {
        Track track = tracks[trackIndex];
        time = SnapTime(source, time, track.Kind == TrackKind.Point ? .999f : 1f);
        if (track.Kind == TrackKind.Parry)
        {
            AddParryContextItems(menu, source, time, clickInCutscene);
            return;
        }
        if (track.Kind == TrackKind.Animation) return;
        if (track.Lane?.ReadOnly == true || Application.isPlaying)
        {
            menu.AddDisabledItem(new GUIContent(Application.isPlaying ? "Exit Play Mode to edit" : track.Label + " (read only)"));
            return;
        }
        if (track.Kind == TrackKind.Point || track.Kind == TrackKind.Range)
        {
            if (clickInCutscene) { menu.AddDisabledItem(new GUIContent("Main animation only")); return; }
            if (track.Kind == TrackKind.Point)
                menu.AddItem(new GUIContent("Set " + track.Label + " Here"), false, () =>
                { track.Lane.SetPointValue(source, time); source.Save(); Repaint(); });
            else
            {
                AddRangeContextItems(menu, source, track.Lane, trackIndex, time);
                if (track.Lane.CanAddRange)
                    menu.AddItem(new GUIContent("Add Window Here"), false, () => ChangeRangeCollection(source, track.Lane, true, time));
            }
            return;
        }
        foreach (CombatTimelineEventName eventName in Enum.GetValues(typeof(CombatTimelineEventName)))
        {
            if (eventName is CombatTimelineEventName.None or CombatTimelineEventName.ProjectileRelease || GetTrackIndex(eventName) != trackIndex)
                continue;
            AddTimelineEventContextItem(menu, source, eventName, time, clickInCutscene, capturedCutsceneTime);
        }
    }

    void AddTimelineEventContextItem(GenericMenu menu, IAnimationVfxTimelineSource source,
        CombatTimelineEventName eventName, float time, bool clickInCutscene, float capturedCutsceneTime)
    {
        var effective = clickInCutscene ? timelineDraft.Source("cutscene") : source;
        bool generic = eventName == CombatTimelineEventName.Vfx || eventName == CombatTimelineEventName.HitLag;
        if (!generic && !effective.Lanes.Any(l => l.EventNames.Contains(eventName))) return;
        string path = GetEventMenuPath(eventName);
        if (IsEventReadOnly(effective, eventName)) { menu.AddDisabledItem(new GUIContent(path + " (read only)")); return; }
        if (ResolveOrCreateEventNameAsset(eventName) == null) { menu.AddDisabledItem(new GUIContent(path + " (missing event asset)")); return; }
        if (!AllowsDuplicateEvent(effective, eventName) && effective.Transition?.SerializedEvents?.Names?.Any(n => n != null && n.name == eventName.ToString()) == true)
        { menu.AddDisabledItem(new GUIContent(path + " (already exists)")); return; }
        void AddHere(bool dashFlare)
        {
            _playheadInCutscene = clickInCutscene;
            if (clickInCutscene) _cutsceneNormalizedTime = capturedCutsceneTime;
            normalizedTime = clickInCutscene ? 0 : time;
            if (dashFlare) AddDashFlareAtPlayhead(GetSource());
            else AddEventAtPlayhead(GetSource(), eventName);
            if (!clickInCutscene) ScrubTo(time);
            Repaint();
        }
        menu.AddItem(new GUIContent(path), false, () => AddHere(false));
        if (eventName == CombatTimelineEventName.Vfx)
            menu.AddItem(new GUIContent("VFX/DashFlare"), false, () => AddHere(true));
    }

    void AddDashFlareAtPlayhead(IAnimationVfxTimelineSource source)
    {
        const string guid = "4d1c0f17a967ee742931e4549bf2ec73";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
        if (prefab == null) { ShowNotification(new GUIContent("DashFlare prefab is missing.")); return; }
        InsertTimelineEvent(source, CombatTimelineEventName.Vfx, false, new AnimationVfxCue
        {
            prefab = prefab, anchor = AnimationVfxAnchor.CasterRoot, localPosition = Vector3.up * 2.6f
        });
    }

    void AddEventAtPlayhead(IAnimationVfxTimelineSource source, CombatTimelineEventName eventName, bool useActiveEntry = false)
        => InsertTimelineEvent(source, eventName, useActiveEntry, null);

    void InsertTimelineEvent(IAnimationVfxTimelineSource source, CombatTimelineEventName eventName, bool useActiveEntry, AnimationVfxCue initialEffect)
    {
        if (Application.isPlaying || source == null || eventName == CombatTimelineEventName.None)
            return;
        if (IsRushPrefix(source) && eventName != CombatTimelineEventName.Vfx)
            return;

        if (!useActiveEntry && _playheadInCutscene
            && source is IAnimationVfxTimelineMultiMode multiMode
            && !multiMode.IsSecondaryMode
            && multiMode.ReferenceTransition is { IsValid: true })
        {
            float savedTime = normalizedTime;
            string savedEntry = authoringTarget?.ActiveAuthoringEntryId;
            try
            {
                authoringTarget?.SetActiveAuthoringEntry("cutscene");
                multiMode.SetMode(true);
                normalizedTime = _cutsceneNormalizedTime;
                InsertTimelineEvent(source, eventName, true, initialEffect);
            }
            finally
            {
                multiMode.SetMode(false);
                normalizedTime = savedTime;
                authoringTarget?.SetActiveAuthoringEntry(savedEntry ?? CurrentAuthoringEntryId());
            }
            return;
        }

        bool isVfxEvent = eventName == CombatTimelineEventName.Vfx;
        if (initialEffect != null && (authoringTarget == null || IsEventReadOnly(source, eventName))) return;
        if (isVfxEvent && (source.MarkerCount > 0 || initialEffect != null) &&
            authoringTarget != null && !authoringTarget.PrepareTimelineAuthoring(source))
        {
            return;
        }
        BuildTimelineEvents(source);
        if (!AllowsDuplicateEvent(source, eventName))
        {
            for (int i = 0; i < timelineEvents.Count; i++)
            {
                if (timelineEvents[i].EventName == eventName)
                {
                    EditorUtility.DisplayDialog("Duplicate Timeline Event", $"'{eventName}' already exists. Move the existing marker instead.", "OK");
                    return;
                }
            }
        }
        StringAsset nameAsset = ResolveOrCreateEventNameAsset(eventName);
        ClipTransition transition = source.Transition;
        if (nameAsset == null || transition == null)
        { timelineSaveError = "Missing event name asset or animation: " + eventName; return; }
        Undo.IncrementCurrentGroup(); int addGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Add Animation Timeline Event");
        timelineDraft.Record(source, "Add Animation Timeline Event");
        AnimancerEvent.Sequence.Serializable events = transition.SerializedEvents ?? new AnimancerEvent.Sequence.Serializable();
        if (hitboxSession != null && hitboxSession.Owns(eventName) && source.EntryId != "cutscene")
        {
            hitboxSession.AddMarker(eventName, SnapTime(source, normalizedTime, .999f));
            timelineDraft.MergeHitbox(hitboxSession, source);
            var marker = hitboxSession.markers[hitboxSession.markers.Count - 1];
            selectedEventId = "hit:" + marker.id; selectedLaneIndex = -1;
            selectedEventIndex = timelineDraft.IndexOf(source, selectedEventId);
            Undo.CollapseUndoOperations(addGroup); BuildTimelineEvents(source); return;
        }
        float addTime = SnapTime(source, normalizedTime, .999f);
        int newCue = timelineEvents.Count(v => v.EventName == CombatTimelineEventName.Vfx && v.NormalizedTime <= addTime);
        if (isVfxEvent && authoringTarget != null) authoringTarget.ShiftTimelineVfxSlots(newCue, 1);
        selectedEventIndex = timelineDraft.Add(source, addTime, nameAsset);
        events = transition.SerializedEvents;
        selectedEventId = timelineDraft.IdAt(source, selectedEventIndex);
        selectedLaneIndex = -1;
        selectedEventCutscene = source.EntryId == "cutscene" && !_cutsceneModeActive;
        events.Events = null;
        transition.SerializedEvents = events;
        source.Save();
        BuildTimelineEvents(source);
        if (isVfxEvent && authoringTarget != null)
        {
            TimelineEvent added = FindTimelineEvent(selectedEventIndex);
            if (initialEffect != null)
            {
                if (!authoringTarget.CopyTimelineVfxSlotEntries(source, added.VfxCueIndex, new[] { initialEffect }))
                {
                    Undo.RevertAllDownToGroup(addGroup);
                    selectedEventId = null;
                    selectedEventIndex = -1;
                    BuildTimelineEvents(source);
                    ShowNotification(new GUIContent("Could not create the DashFlare cue."));
                    return;
                }
            }
            else if (added.VfxCueIndex >= 0)
                authoringTarget.EnsureTimelineVfxSlot(source, added.VfxCueIndex);
        }
        InvalidateAuthoringStatus();
        BuildTimelineEvents(source);
        Undo.CollapseUndoOperations(addGroup);
    }

    void DuplicateVfxEvent(AnimationTimelineDraftSession expectedDraft, string entryId, string eventId)
    {
        if (Application.isPlaying || authoringTarget == null || timelineDraft == null || timelineDraft != expectedDraft) return;
        var source = timelineDraft.Source(entryId);
        int index = timelineDraft.IndexOf(source, eventId);
        var events = source?.Transition?.SerializedEvents;
        if (index < 0 || events?.Names == null || index >= events.Names.Length ||
            events.Names[index]?.name != CombatTimelineEventName.Vfx.ToString()) return;
        if (!authoringTarget.PrepareTimelineAuthoring(source) ||
            !authoringTarget.TryGetTimelineVfxDraft(source, out var cues, out var issues))
        { timelineSaveError = "Could not read the VFX draft for duplication."; Repaint(); return; }
        int cueIndex = Enumerable.Range(0, index).Count(i => events.Names[i]?.name == CombatTimelineEventName.Vfx.ToString());
        var copies = (cues ?? new List<AnimationVfxCue>()).Where(cue => cue.cueIndex == cueIndex).ToArray();
        var clip = source.Transition.Clip;
        float frame = clip != null && clip.length > 0 && clip.frameRate > 0 ? 1f / (clip.length * clip.frameRate) : .01f;
        float time = Mathf.Min(.999f, events.NormalizedTimes[index] + frame);
        var nameAsset = events.Names[index];
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        StopPreview(true);
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Duplicate VFX");
        try
        {
            authoringTarget.SetActiveAuthoringEntry(entryId);
            int added = timelineDraft.Add(source, time, nameAsset);
            events = source.Transition.SerializedEvents;
            int destination = Enumerable.Range(0, added).Count(i => events.Names[i]?.name == CombatTimelineEventName.Vfx.ToString());
            authoringTarget.ShiftTimelineVfxSlots(destination, 1);
            if (!authoringTarget.CopyTimelineVfxSlotEntries(source, destination, copies))
            {
                Undo.RevertAllDownToGroup(undo);
                timelineSaveError = "Could not duplicate the VFX slot. The draft was restored.";
                return;
            }
            source.Save();
            selectedEventId = timelineDraft.IdAt(source, added);
            selectedEventIndex = added; selectedLaneIndex = -1;
            selectedEventCutscene = entryId == "cutscene" && !_cutsceneModeActive;
            timelineSaveError = null;
            Undo.CollapseUndoOperations(undo);
        }
        catch (Exception exception)
        {
            Undo.RevertAllDownToGroup(undo);
            timelineSaveError = "Could not duplicate VFX: " + exception.Message;
        }
        finally
        {
            authoringTarget.SetActiveAuthoringEntry(previousEntry);
            BuildTimelineEvents(GetSource()); UpdateAuthoringDirtyState(); Repaint(); SceneView.RepaintAll();
        }
    }

    void RemoveSelectedEvent(IAnimationVfxTimelineSource source)
    {
        if (source == null || selectedEventIndex < 0) return;
        var selected = FindTimelineEvent(selectedEventIndex);
        string id = timelineDraft.IdAt(source, selectedEventIndex);
        if (id != null && id.StartsWith("hit:") && hitboxSession != null)
            hitboxSession.RemoveMarker(id.Substring(4));
        else
        {
            Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
            if (selected.EventName == CombatTimelineEventName.Vfx && authoringTarget != null)
                authoringTarget.RemoveTimelineVfxCue(selected.VfxCueIndex);
            timelineDraft.Remove(source, selectedEventIndex);
            Undo.CollapseUndoOperations(group);
        }
        selectedEventIndex = -1; selectedEventId = null;
        timelineDraft.MergeHitbox(hitboxSession, source); BuildTimelineEvents(source);
    }

    void CommitEventTime(IAnimationVfxTimelineSource source, int serializedIndex, float newTime)
        => CommitEventTimeCore(source, serializedIndex, newTime, true);

    void CommitEventTimeCore(IAnimationVfxTimelineSource source, int serializedIndex, float newTime, bool snap)
    {
        if (source?.Transition == null) return;
        string id = timelineDraft.IdAt(source, serializedIndex);
        if (id == null) return;
        newTime = snap ? SnapTime(source, newTime, .999f) : Mathf.Clamp(newTime, 0, .999f);
        if (ShowingAllEntries) newTime = ClampAllMarkerTime(source, newTime);
        if (Mathf.Approximately(source.Transition.SerializedEvents.NormalizedTimes[serializedIndex], newTime)) return;
        if (id.StartsWith("hit:") && hitboxSession != null)
        {
            hitboxSession.MoveMarker(id.Substring(4), newTime);
            timelineDraft.MergeHitbox(hitboxSession, source);
        }
        else
        {
            Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
            var moved = FindTimelineEvent(serializedIndex);
            int next = timelineDraft.Move(source, serializedIndex, newTime);
            BuildTimelineEvents(source);
            var reordered = FindTimelineEvent(next);
            if (moved.EventName == CombatTimelineEventName.Vfx && moved.VfxCueIndex != reordered.VfxCueIndex)
                authoringTarget?.MoveTimelineVfxCue(moved.VfxCueIndex, reordered.VfxCueIndex);
            Undo.CollapseUndoOperations(group);
        }
        selectedEventId = id; selectedEventIndex = timelineDraft.IndexOf(source, id);
        BuildTimelineEvents(source);
    }

    void CommitCutsceneEventTime(IAnimationVfxTimelineSource source, int serializedIndex, float newTime)
    {
        if (source is not IAnimationVfxTimelineMultiMode multiMode || multiMode.ReferenceTransition == null)
            return;
        string savedEntry = authoringTarget?.ActiveAuthoringEntryId;
        try
        {
            authoringTarget?.SetActiveAuthoringEntry("cutscene");
            multiMode.SetMode(true);
            BuildTimelineEvents(source);
            CommitEventTime(source, serializedIndex, newTime);
        }
        finally
        {
            multiMode.SetMode(false);
            authoringTarget?.SetActiveAuthoringEntry(savedEntry ?? CurrentAuthoringEntryId());
        }
    }

    void RemoveCutsceneEvent(IAnimationVfxTimelineSource source, int serializedIndex)
    {
        if (source is not IAnimationVfxTimelineMultiMode multi) return;
        string previous = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            multi.SetMode(true); authoringTarget.SetActiveAuthoringEntry("cutscene");
            BuildTimelineEvents(source); selectedEventIndex = serializedIndex; RemoveSelectedEvent(source);
        }
        finally { multi.SetMode(false); authoringTarget.SetActiveAuthoringEntry(previous); BuildTimelineEvents(GetSource()); }
    }

    void BuildTimelineEvents(IAnimationVfxTimelineSource source)
    {
        timelineEvents.Clear();
        _cutsceneTimelineEvents.Clear();
        ClipTransition transition = source?.Transition;
        AnimancerEvent.Sequence.Serializable events = transition?.SerializedEvents;
        float[] times = events?.NormalizedTimes;
        if (times != null && times.Length > 1)
        {
            StringAsset[] names = events.Names;
            AnimancerEvent.Sequence runtimeEvents = transition.Events;
            int vfxCueIndex = 0;
            for (int i = 0; i < times.Length - 1; i++)
            {
                if (!float.IsFinite(times[i]))
                    continue;
                string displayName = names != null && i < names.Length && names[i] != null
                    ? names[i].name
                    : runtimeEvents.GetName(i)?.String;
                if (string.IsNullOrWhiteSpace(displayName))
                    displayName = "Event " + (i + 1);
                Enum.TryParse(displayName, true, out CombatTimelineEventName eventName);
                int cueIndex = eventName == CombatTimelineEventName.Vfx ? vfxCueIndex++ : -1;
                if (cueIndex >= 0)
                    displayName = BuildVfxMarkerLabel(source, source.EntryId, cueIndex);
                timelineEvents.Add(new TimelineEvent(i, Mathf.Clamp01(times[i]), displayName, eventName, cueIndex));
            }
        }

        if (_cutsceneSkillFraction > 0f && source is IAnimationVfxTimelineMultiMode mm && !mm.IsSecondaryMode)
        {
            ClipTransition refT = mm.ReferenceTransition;
            if (refT != null && refT.IsValid)
                BuildCutsceneTimelineEventsFrom(refT, mm.ReferenceCueSource);
        }
    }

    void BuildCutsceneTimelineEventsFrom(ClipTransition transition, IAnimationVfxCueSource cueSource)
    {
        AnimancerEvent.Sequence.Serializable events = transition?.SerializedEvents;
        float[] times = events?.NormalizedTimes;
        if (times == null || times.Length <= 1)
            return;
        StringAsset[] names = events.Names;
        AnimancerEvent.Sequence runtimeEvents = transition.Events;
        int vfxCueIndex = 0;
        for (int i = 0; i < times.Length - 1; i++)
        {
            if (!float.IsFinite(times[i]))
                continue;
            string displayName = names != null && i < names.Length && names[i] != null
                ? names[i].name
                : runtimeEvents.GetName(i)?.String;
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = "Event " + (i + 1);
            Enum.TryParse(displayName, true, out CombatTimelineEventName eventName);
            int cueIndex = eventName == CombatTimelineEventName.Vfx ? vfxCueIndex++ : -1;
            if (cueIndex >= 0)
                displayName = BuildVfxMarkerLabel(cueSource, "cutscene", cueIndex);
            _cutsceneTimelineEvents.Add(new TimelineEvent(i, Mathf.Clamp01(times[i]), displayName, eventName, cueIndex));
        }
    }

    readonly Dictionary<string, Dictionary<int, string>> draftVfxLabels = new();
    SetAnimationVfxData labelTarget;
    ScriptableObject labelSource;
    double nextLabelRefresh;

    string BuildVfxMarkerLabel(IAnimationVfxCueSource source, string entryId, int cueIndex)
    {
        if (authoringTarget != null)
        {
            double now = EditorApplication.timeSinceStartup;
            if (labelTarget != authoringTarget || labelSource != authoringTarget.TimelineSourceAsset || now >= nextLabelRefresh)
            {
                draftVfxLabels.Clear();
                labelTarget = authoringTarget;
                labelSource = authoringTarget.TimelineSourceAsset;
                nextLabelRefresh = now + StatusRefreshInterval;
            }
            if (!draftVfxLabels.TryGetValue(entryId, out var labels))
            {
                labels = ReadSlotLabels(entryId);
                draftVfxLabels.Add(entryId, labels);
            }
            if (labels.TryGetValue(cueIndex, out var draftLabel)) return draftLabel;
        }
        int count = 0;
        string first = null;
        for (int i = 0; source != null && i < source.CueCount; i++)
        {
            IAnimationVfxCue cue = source.GetCue(i);
            if (cue == null || cue.CueIndex != cueIndex)
                continue;
            count++;
            first ??= EffectLabel(cue.Prefab, cue.Action, cue.LoopKey);
        }
        return FormatVfxLabel(cueIndex, first, count);
    }

    Dictionary<int, string> ReadSlotLabels(string entryId)
    {
        var labels = new Dictionary<int, string>();
        var root = authoringTarget.GetTimelineVfxAuthoringRoot(entryId);
        if (root == null) return labels;
        foreach (var slot in root.GetComponentsInChildren<SkillVfxAuthoringSlot>(true))
        {
            if (!slot.MatchesAuthoring(authoringTarget, entryId)) continue;
            var effects = slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
            var first = effects.Length > 0 ? effects[0] : null;
            string name = first != null ? EffectLabel(first.Prefab, first.AnimationAction, first.LoopKey) : null;
            labels[slot.CueIndex] = FormatVfxLabel(slot.CueIndex, name, effects.Length);
        }
        return labels;
    }

    static string EffectLabel(GameObject prefab, AnimationVfxAction action, string loopKey) =>
        prefab != null ? prefab.name : action == AnimationVfxAction.StopLoop ? $"Stop {loopKey}" : action.ToString();

    static string FormatVfxLabel(int cueIndex, string first, int count)
    {
        if (count == 0) return $"Vfx {cueIndex + 1} (Empty)";
        return count == 1 ? first : $"{first} +{count - 1}";
    }

    void PlayPreview(Animator animator, AnimationClip clip)
    {
        if (ShowingAllEntries) { PlayAllPreview(); return; }
        IAnimationVfxTimelineSource source = GetSource();
        BeginAudioPreview(source, animator);
        AnimationClip cutsceneClip = GetCutsceneClip(source);
        Animator cutsceneAnimator = cutsceneClip != null ? authoringTarget?.CutscenePreviewAnimator : null;
        if (cutsceneClip != null && cutsceneAnimator != null && (_playheadInCutscene || normalizedTime == 0f))
        {
            if (!_playheadInCutscene)
            {
                _playheadInCutscene = true;
                _cutsceneNormalizedTime = 0f;
            }
            AnimationClip cameraClip = GetCutsceneCameraClip(source);
            Animator cameraAnimator = authoringTarget?.CutsceneCameraAnimator;
            previewSession.Configure(cutsceneAnimator, cutsceneClip);
            if (cameraClip != null && cameraAnimator != null)
                previewSession.ConfigureSecondary(cameraAnimator, cameraClip);
            else
                previewSession.ClearSecondary();
            previewSession.Sample(_cutsceneNormalizedTime);
            SampleCutsceneTimelineVfx(cutsceneClip, true);
        }
        else
        {
            _playheadInCutscene = false;
            ConfigureMainPreview(source, animator, clip);
            previewSession.Sample(normalizedTime);
            SampleTimelineVfx(clip, true);
        }
        isPlaying = true;
        _scrubSamplePending = false;
        BeginTimelineCameraPreview();
        lastEditorTime = EditorApplication.timeSinceStartup;
        nextPreviewUpdateTime = 0d;
        UpdateEditorUpdateSubscription();
    }

    void PausePreview()
    {
        PauseAudioPreview();
        isPlaying = false;
        SyncTimelineCameraPreview();
        UpdateEditorUpdateSubscription();
    }

    void StopPreview(bool rewind)
    {
        ClearProjectileVfx();
        releaseTailSeconds = 0f;
        EndTimelinePan();
        CancelBoxSelection();
        StopTimelineCameraPreview();
        EndCameraShakeDrag();
        EndAllMarkerDrag();
        StopAudioPreview();
        CancelSpaceGesture();
        isPlaying = false;
        _scrubSamplePending = false;
        if (authoringTarget != null) authoringTarget.StopAllVfx();
        hitboxDragVfxPending = false;
        nextHitboxDragVfxTime = 0d;
        scrubVfxNeedsFinal = false;
        ResetScrubVfxReuse();
        previewSession.Stop();
        if (rewind)
        {
            allSeconds = 0f;
            normalizedTime = 0f;
            _cutsceneNormalizedTime = 0f;
            _playheadInCutscene = !hitboxMode && _cutsceneSkillFraction > 0f;
        }
        else
        {
            _playheadInCutscene = false;
        }
        allSampleEntry = null; allScrubbing = false;
        RepaintViews();
        UpdateEditorUpdateSubscription();
    }

    // Scrub requests arrive one-per-MouseDrag while the user drags the playhead. Sampling the
    // animation on every one of those events spams AnimationMode/TempJob allocations faster than
    // the editor player loop can reclaim them, which trips Unity's "Internal: deleting an allocation
    // that is older than its permitted lifetime of 4 frames" warning. Instead we only record the
    // requested playhead time here and coalesce the actual sample into a single pass per editor
    // tick (OnEditorUpdate), which also ticks the player loop so those temp allocations get freed.
    void ScrubTo(float nextTime)
    {
        releaseTailSeconds = 0f;
        StopTimelineCameraPreview();
        StopAudioPreview();
        isPlaying = false;
        normalizedTime = Mathf.Clamp01(nextTime);
        RequestScrubSample(false);
    }

    void ScrubToCutscene(float cutsceneNorm)
    {
        StopTimelineCameraPreview();
        StopAudioPreview();
        isPlaying = false;
        _cutsceneNormalizedTime = Mathf.Clamp01(cutsceneNorm);
        _playheadInCutscene = true;
        RequestScrubSample(true);
    }

    void RequestScrubSample(bool cutscene, bool liveEdit = false)
    {
        // A seek queued in the same tick still needs its canonical full sample.
        liveVfxRefreshPending = liveEdit && (!_scrubSamplePending || liveVfxRefreshPending);
        _scrubSamplePending = true;
        _scrubSampleIsCutscene = cutscene;
        UpdateEditorUpdateSubscription();
        RepaintViews();
    }

    // Runs at most once per editor tick (throttled by PreviewUpdateInterval) regardless of how many
    // scrub requests were queued since the last tick, so a fast drag collapses to a single sample.
    void PerformPendingScrubSample()
    {
        _scrubSamplePending = false;
        samplingLiveVfx = liveVfxRefreshPending;
        liveVfxRefreshPending = false;
        try
        {
            if (ShowingAllEntries)
                SampleAllPreview(AllSequence(), allSeconds, true);
            else if (_scrubSampleIsCutscene)
                SampleCutsceneAtPlayhead();
            else
                SampleMainAtPlayhead();
        }
        finally { samplingLiveVfx = false; }
    }

    void SampleMainAtPlayhead()
    {
        IAnimationVfxTimelineSource source = GetSource();
        AnimationClip clip = GetClip(source);
        Animator animator = GetPreviewAnimator();
        if (clip != null && animator != null && !Application.isPlaying)
        {
            ConfigureMainPreview(source, animator, clip);
            previewSession.Sample(normalizedTime);
            // Keep poses and hitbox anchors responsive while expensive particle
            // restarts catch up at a lower rate. Always sample the latest time.
            bool draggingHitbox = hitboxMode && hitboxPanel.IsDragging;
            if (draggingHitbox && EditorApplication.timeSinceStartup < nextHitboxDragVfxTime)
                hitboxDragVfxPending = true;
            else
            {
                SampleMainScrubVfx(clip);
                hitboxDragVfxPending = false;
                nextHitboxDragVfxTime = draggingHitbox ? EditorApplication.timeSinceStartup + HitboxDragVfxInterval : 0d;
            }
        }
        else
        {
            hitboxDragVfxPending = false;
            ClearProjectileVfx();
            authoringTarget?.StopTimelineVfxPreview();
        }
    }

    void SampleCutsceneAtPlayhead()
    {
        IAnimationVfxTimelineSource source = GetSource();
        AnimationClip cutsceneClip = GetCutsceneClip(source);
        Animator cutsceneAnimator = authoringTarget?.CutscenePreviewAnimator;
        if (cutsceneClip != null && cutsceneAnimator != null && !Application.isPlaying)
        {
            AnimationClip cameraClip = GetCutsceneCameraClip(source);
            Animator cameraAnimator = authoringTarget?.CutsceneCameraAnimator;
            previewSession.Configure(cutsceneAnimator, cutsceneClip);
            if (cameraClip != null && cameraAnimator != null)
                previewSession.ConfigureSecondary(cameraAnimator, cameraClip);
            else
                previewSession.ClearSecondary();
            previewSession.Sample(_cutsceneNormalizedTime);
            SampleCutsceneTimelineVfx(cutsceneClip, true);
        }
        else
            authoringTarget?.StopTimelineVfxPreview();
    }

    void SampleTimelineVfx(AnimationClip clip, bool forceRestart)
    {
        if (authoringTarget == null || clip == null)
            return;

        BuildTimelineEvents(GetSource());
        vfxMarkerTimes.Clear();
        for (int i = 0; i < timelineEvents.Count; i++)
        {
            TimelineEvent timelineEvent = timelineEvents[i];
            if (timelineEvent.EventName == CombatTimelineEventName.Vfx)
                vfxMarkerTimes.Add(timelineEvent.NormalizedTime * clip.length);
        }

        if (forceRestart) rushPreviewLoops = 0;
        float mediaTime = normalizedTime + (isPlaying && GetSource()?.EntryId == SkillTargetRushSettings.LoopEntry ? rushPreviewLoops : 0);
        SampleVfxWithEventPose(clip, mediaTime, forceRestart);
        SampleProjectileVfx(GetSource(), clip, forceRestart);
    }

    // Samples the cutscene clip's VFX cues against its own authoring container while the playhead
    // is inside the cutscene section (split timeline, Main toggle). _cutsceneTimelineEvents is
    // populated by BuildTimelineEvents whenever the source is a multi-mode in its primary (Main) mode.
    void SampleCutsceneTimelineVfx(AnimationClip cutsceneClip, bool forceRestart)
    {
        ClearProjectileVfx();
        if (authoringTarget == null || cutsceneClip == null)
            return;

        BuildTimelineEvents(GetSource());
        vfxMarkerTimes.Clear();
        for (int i = 0; i < _cutsceneTimelineEvents.Count; i++)
        {
            TimelineEvent ev = _cutsceneTimelineEvents[i];
            if (ev.EventName == CombatTimelineEventName.Vfx)
                vfxMarkerTimes.Add(ev.NormalizedTime * cutsceneClip.length);
        }

        authoringTarget.SetActiveAuthoringEntry("cutscene");
        SampleVfxWithEventPose(cutsceneClip, _cutsceneNormalizedTime, forceRestart);
    }

    float vfxPoseClipLength;
    int rushPreviewLoops;
    System.Action<float> sampleVfxAnimationPose;

    void SampleVfxWithEventPose(AnimationClip clip, float time, bool forceRestart)
    {
        vfxPoseClipLength = clip.length;
        sampleVfxAnimationPose ??= SampleVfxAnimationPose;
        authoringTarget.SampleTimelineVfx(time * clip.length, vfxMarkerTimes,
            forceRestart && !samplingLiveVfx, vfxPoseClipLength > 0f ? sampleVfxAnimationPose : null);
    }

    void SampleVfxAnimationPose(float seconds)
    {
        previewSession.Sample(seconds / vfxPoseClipLength);
    }

    void OnEditorUpdate()
    {
        using var profile = PreviewMarker.Auto();
        using var read = new TimelineReadScope(this);
        TickTimelinePreview();
    }

    void TickTimelinePreview()
    {
        if (authoringTarget == null) { StopPreview(false); return; }
        if (HitboxSourceChanged || (hitboxMode && !ReferenceEquals(hitboxPreviewAnimator, null) && hitboxPreviewAnimator != GetPreviewAnimator()))
        { StopPreview(true); hitboxPreviewAnimator = GetPreviewAnimator(); return; }
        double now = EditorApplication.timeSinceStartup;
        bool flushVfx = (hitboxDragVfxPending || scrubVfxNeedsFinal) && (!hitboxMode || !hitboxPanel.IsDragging);
        if (flushVfx || (hitboxDragVfxPending && now >= nextHitboxDragVfxTime))
        {
            _scrubSamplePending = true;
            // Releasing the mouse flushes the final VFX pose on the next update,
            // even when there are no active particles keeping updates subscribed.
            if (flushVfx) nextPreviewUpdateTime = 0d;
        }
        if (now < nextPreviewUpdateTime)
            return;
        nextPreviewUpdateTime = now + PreviewUpdateInterval;
        bool repaint = false;
        if (_scrubSamplePending)
        {
            PerformPendingScrubSample();
            repaint = true;
        }
        if (isPlaying)
        {
            float delta = Mathf.Max(0f, (float)(now - lastEditorTime)) * playbackSpeed;
            lastEditorTime = now;
            if (timelineFeedbackSchedule != null && timelineFeedbackSchedule.HitLagCount > 0)
                delta = timelineFeedbackSchedule.Advance(TimelineFeedbackSeconds(), delta);
            if (ShowingAllEntries)
                AdvanceAllPreview(delta);
            else if (_playheadInCutscene)
            {
                IAnimationVfxTimelineSource source = GetSource();
                AnimationClip cutsceneClip = GetCutsceneClip(source);
                Animator cutsceneAnimator = authoringTarget?.CutscenePreviewAnimator;
                if (cutsceneClip == null || cutsceneAnimator == null)
                {
                    StopPreview(false);
                    return;
                }
                float next = _cutsceneNormalizedTime + delta / Mathf.Max(0.0001f, cutsceneClip.length);
                if (next >= 1f)
                {
                    _cutsceneNormalizedTime = 1f;
                    SampleCutsceneTimelineVfx(cutsceneClip, false);
                    authoringTarget?.CompleteTimelineVfxPreviewSession();
                    _playheadInCutscene = false;
                    normalizedTime = 0f;
                    AnimationClip skillClip = GetClip(source);
                    Animator skillAnimator = GetPreviewAnimator();
                    if (skillClip != null && skillAnimator != null)
                    {
                        ConfigureMainPreview(source, skillAnimator, skillClip);
                        previewSession.Sample(normalizedTime);
                        SampleTimelineVfx(skillClip, true);
                    }
                    else
                    {
                        isPlaying = false;
                    }
                }
                else
                {
                    _cutsceneNormalizedTime = next;
                    AnimationClip cameraClip = GetCutsceneCameraClip(source);
                    Animator cameraAnimator = authoringTarget?.CutsceneCameraAnimator;
                    previewSession.Configure(cutsceneAnimator, cutsceneClip);
                    if (cameraClip != null && cameraAnimator != null)
                        previewSession.ConfigureSecondary(cameraAnimator, cameraClip);
                    else
                        previewSession.ClearSecondary();
                    previewSession.Sample(_cutsceneNormalizedTime);
                    SampleCutsceneTimelineVfx(cutsceneClip, false);
                }
            }
            else
            {
                IAnimationVfxTimelineSource mainSource = GetSource();
                AnimationClip clip = GetClip(mainSource);
                Animator animator = GetPreviewAnimator();
                if (clip == null || animator == null)
                {
                    StopPreview(false);
                    return;
                }
                float next = normalizedTime + delta / Mathf.Max(0.0001f, clip.length);
                previewAudio?.Sample(normalizedTime - .000001f, Mathf.Min(1f, next));
                previewAudioService?.TickEditorPreview();
                if (next >= 1f)
                {
                    float tail = ReleaseTailDuration();
                    float elapsedTail = releaseTailSeconds + Mathf.Max(0, (next - 1f) * clip.length);
                    if (projectileVfxInFlight || normalizedTime < 1f)
                    {
                        float previousTime = normalizedTime;
                        normalizedTime = 1f;
                        releaseTailSeconds = elapsedTail;
                        SampleProjectileVfx(mainSource, clip, false);
                        normalizedTime = previousTime;
                        if (projectileVfxInFlight) tail = Mathf.Max(tail, elapsedTail + .001f);
                    }
                    if (tail > 0 && (elapsedTail < tail || !loopPlayback))
                    {
                        if (normalizedTime < 1f)
                        {
                            ConfigureMainPreview(mainSource, animator, clip);
                            previewSession.Sample(1f);
                            normalizedTime = 1f;
                            SampleTimelineVfx(clip, false);
                            authoringTarget?.CompleteTimelineVfxPreviewSession();
                            StopAudioPreview();
                        }
                        releaseTailSeconds = Mathf.Min(elapsedTail, tail);
                        isPlaying = elapsedTail < tail;
                    }
                    else if (loopPlayback)
                    {
                        releaseTailSeconds = 0f;
                        IAnimationVfxTimelineSource loopSource = mainSource;
                        AnimationClip cutsceneClip = GetCutsceneClip(loopSource);
                        Animator cutsceneAnimator = authoringTarget?.CutscenePreviewAnimator;
                        if (cutsceneClip != null && cutsceneAnimator != null)
                        {
                            _playheadInCutscene = true;
                            _cutsceneNormalizedTime = 0f;
                            AnimationClip cameraClip = GetCutsceneCameraClip(loopSource);
                            Animator cameraAnimator = authoringTarget?.CutsceneCameraAnimator;
                            previewSession.Configure(cutsceneAnimator, cutsceneClip);
                            if (cameraClip != null && cameraAnimator != null)
                                previewSession.ConfigureSecondary(cameraAnimator, cameraClip);
                            else
                                previewSession.ClearSecondary();
                            previewSession.Sample(0f);
                            SampleCutsceneTimelineVfx(cutsceneClip, true);
                        }
                        else
                        {
                            normalizedTime = Mathf.Repeat(next, 1f);
                            ConfigureMainPreview(loopSource, animator, clip);
                            previewSession.Sample(normalizedTime);
                            bool rushLoop = loopSource?.EntryId == SkillTargetRushSettings.LoopEntry;
                            if (rushLoop) rushPreviewLoops += Mathf.FloorToInt(next);
                            SampleTimelineVfx(clip, !rushLoop);
                        }
                    }
                    else
                    {
                        normalizedTime = 1f;
                        isPlaying = false;
                        StopAudioPreview();
                        ConfigureMainPreview(mainSource, animator, clip);
                        previewSession.Sample(normalizedTime);
                        SampleTimelineVfx(clip, false);
                        authoringTarget?.CompleteTimelineVfxPreviewSession();
                    }
                }
                else
                {
                    normalizedTime = next;
                    ConfigureMainPreview(mainSource, animator, clip);
                    previewSession.Sample(normalizedTime);
                    SampleTimelineVfx(clip, false);
                }
            }
            if (isPlaying) SyncTimelineCameraPreview(); else StopTimelineCameraPreview();
            repaint = true;
        }
        if (SkillVfxAuthoringEntry.UpdateActivePreviews(now))
            repaint = true;
        if (repaint)
        {
            EditorApplication.QueuePlayerLoopUpdate();
            RepaintPreviewViews(now);
        }
        UpdateEditorUpdateSubscription();
    }

    void SelectAndPreviewEntry(TimelineEvent timelineEvent)
    {
        var source = GetSource();
        selectedEventId = timelineDraft?.IdAt(source, timelineEvent.SerializedIndex);
        selectedEventCutscene = false; selectedLaneIndex = -1;
        ScrubTo(timelineEvent.NormalizedTime);
    }

    void SetSourceSelection(ScriptableObject asset, string entryId)
    {
        if (HasCharacterPreview && asset != null && asset is not SkillDefinition) return;
        if (authoringTarget != null && authoringTarget.TimelineSourceAsset == asset && authoringTarget.TimelineEntryId == entryId) return;
        if (TrySwitchTimelineMode(asset, entryId)) return;
        if (!ConfirmHitboxDraft()) return;
        ReleaseHitboxSession();
        ReleaseTimelineDraft();
        StopPreview(true);
        authoringTarget.SetTimelineSource(asset, entryId);
        ResetSelection();
        Repaint();
    }

    void SetAuthoringTarget(SetAnimationVfxData target)
    {
        if (target != null && UnityEditor.SceneManagement.StageUtility.GetStage(target.gameObject) is TimelineCharacterPreviewStage preview && preview.owner != this) return;
        if (authoringTarget == target)
            return;
        if (TryRebindMissingAuthoringTarget(target)) return;
        if (!ConfirmHitboxDraft()) return;
        if (IsOutsideCharacterPreview(target != null ? target.gameObject : null)) CloseCharacterPreview();
        ReleaseHitboxSession();
        ReleaseTimelineDraft();
        StopPreview(true);
        authoringTarget = target;
        ResetSelection();
        BuildTimelineEvents(GetSource());
        Repaint();
    }

    void ResetSelection()
    {
        ClearMarkerGroup();
        EndCameraShakeDrag();
        vfxSaveWarnings = null;
        EndAllMarkerDrag(); allSelectedEntry = null; selectedAudioCue = -1;
        allEntriesView = false;
        selectedEventId = null; selectedLaneIndex = -1; selectedEventCutscene = false;
        draggingEventIndex = -1;
        selectedEventIndex = -1;
        draggingPointTrack = -1;
        draggingRangeTrack = -1;
        _draggingCutsceneEventIndex = -1;
        _cutsceneModeActive = false;
        _playheadInCutscene = false;
        authoringTarget?.SetActiveAuthoringEntry(CurrentAuthoringEntryId());
    }

    void DrawMultiModeToggle(IAnimationVfxTimelineSource source)
    {
        if (source is not IAnimationVfxTimelineMultiMode multi)
            return;
        EditorGUILayout.BeginHorizontal();
        bool wantMain = GUILayout.Toggle(!_cutsceneModeActive, "Main", EditorStyles.miniButtonLeft);
        bool wantSecondary = GUILayout.Toggle(_cutsceneModeActive, multi.SecondaryModeLabel, EditorStyles.miniButtonRight);
        EditorGUILayout.EndHorizontal();
        if (wantMain && _cutsceneModeActive)
        {
            _cutsceneModeActive = false;
            authoringTarget?.SetActiveAuthoringEntry(CurrentAuthoringEntryId());
            Repaint();
        }
        else if (wantSecondary && !_cutsceneModeActive)
        {
            _cutsceneModeActive = true;
            authoringTarget?.SetActiveAuthoringEntry(CurrentAuthoringEntryId());
            Repaint();
        }
    }

    IAnimationVfxTimelineSource GetSource()
    {
        using var profile = SourceMarker.Auto();
        if (authoringTarget == null || authoringTarget.TimelineSourceAsset == null) return null;
        if (readingTimelineGui && guiSource != null && guiSourceTarget == authoringTarget && guiSourceDraft == timelineDraft &&
            guiSourceRoot == authoringTarget.TimelineSourceAsset && guiSourceEntry == authoringTarget.TimelineEntryId &&
            guiSourceAllEntry == allSampleEntry && guiSourceHitboxMode == hitboxMode && guiSourceCutsceneMode == _cutsceneModeActive)
            return guiSource;
        EnsureTimelineDraft();
        var source = timelineDraft.Source(ShowingAllEntries ? allSampleEntry : null);
        if (source is IAnimationVfxTimelineMultiMode multi) multi.SetMode(!hitboxMode && _cutsceneModeActive);
        authoringTarget.SetActiveAuthoringEntry(hitboxMode && !IsRushPrefix(source) ? "main" : CurrentAuthoringEntryId());
        EnsureTimelineHitboxSession(source);
        timelineDraft.MergeHitbox(hitboxSession, source);
        // Multi-mode adapters have mutable mode state: callers must keep their
        // own instances. Other adapters can be shared within one read-only GUI pass.
        if (readingTimelineGui && source is not IAnimationVfxTimelineMultiMode)
        {
            guiSource = source; guiSourceTarget = authoringTarget; guiSourceDraft = timelineDraft;
            guiSourceRoot = authoringTarget.TimelineSourceAsset; guiSourceEntry = authoringTarget.TimelineEntryId;
            guiSourceAllEntry = allSampleEntry; guiSourceHitboxMode = hitboxMode; guiSourceCutsceneMode = _cutsceneModeActive;
        }
        return source;
    }

    string CurrentAuthoringEntryId()
    {
        if (ShowingAllEntries && allSampleEntry != null) return allSampleEntry;
        if (authoringTarget?.TimelineSourceAsset is SkillDefinition rush && rush.UsesTargetRush)
            return authoringTarget.TimelineEntryId;
        return _cutsceneModeActive ? "cutscene" : "main";
    }

    void TryUseCurrentSelection(bool clearWhenMissing = false)
    {
        // Automatic selection following respects Lock, including after a domain reload.
        // Use Selection is an explicit target change and keeps the usual draft confirmation.
        if (followingCharacterSelection || closingCharacterPreview || hitboxSetupInProgress ||
            (selectionLocked && !clearWhenMissing)) return;
        followingCharacterSelection = true;
        try
        {
            GameObject selected = Selection.activeGameObject;
            var target = AnimationVfxHierarchySelection.Resolve(selected, out _);
            if (selected != null && (target == null || EditorUtility.IsPersistent(target)) &&
                (clearWhenMissing || IsOutsideCharacterPreview(selected)) &&
                selected.GetComponentInParent<SkillVfxAuthoringSlot>(true) == null &&
                (SkillHitboxCharacterSetup.ResolveCharacter(selected) != null || SkillHitboxCharacterSetup.ResolveModel(selected) != null))
                SetupHitboxCharacter(selected);
            else if (target != null)
            {
                SetAuthoringTarget(target);
                if (target == authoringTarget) SelectHierarchySlot(selected);
            }
            // An unsupported/ambiguous selection never clears the current draft.
            Repaint();
        }
        finally { followingCharacterSelection = false; }
    }

    void ClearDestroyedAuthoringTarget()
    {
        if (ReferenceEquals(authoringTarget, null) || authoringTarget != null)
            return;
        authoringTarget = null;
        StopPreview(true);
        ResetSelection();
        timelineEvents.Clear();
    }

    void OnSelectionChanged()
    {
        bool fromTimeline = pendingVfxPlacementSelection != null &&
            Selection.activeGameObject == pendingVfxPlacementSelection && Selection.objects.Length == 1;
        pendingVfxPlacementSelection = null;
        if (!fromTimeline) TryUseCurrentSelection();
    }
    void OnPreviewActivityChanged() { UpdateEditorUpdateSubscription(); Repaint(); }
    void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.EnteredPlayMode)
        {
            CleanupParryPositionPreview();
            StopPreview(true);
        }
    }

    void UpdateEditorUpdateSubscription()
    {
        bool needs = isPlaying || _scrubSamplePending || hitboxDragVfxPending || scrubVfxNeedsFinal || SkillVfxAuthoringEntry.HasActivePreviews;
        if (needs == editorUpdateSubscribed)
            return;
        if (needs)
        {
            nextPreviewUpdateTime = 0d;
            EditorApplication.update += OnEditorUpdate;
        }
        else EditorApplication.update -= OnEditorUpdate;
        editorUpdateSubscribed = needs;
    }

    void StopEditorUpdates()
    {
        EditorApplication.update -= OnEditorUpdate;
        editorUpdateSubscribed = false;
        nextPreviewUpdateTime = 0d;
    }

    int GetTrackIndex(CombatTimelineEventName eventName)
    {
        if (eventName == CombatTimelineEventName.Vfx)
            return FindTrack(TrackKind.Vfx);
        for (int i = 0; i < tracks.Count; i++)
        {
            AnimationVfxTimelineLane lane = tracks[i].Lane;
            if (lane == null || lane.Kind != AnimationVfxTimelineLaneKind.Events)
                continue;
            for (int j = 0; j < lane.EventNames.Count; j++)
            {
                if (lane.EventNames[j] == eventName)
                    return i;
            }
        }
        return FindTrack(TrackKind.Other);
    }

    int FindTrack(TrackKind kind)
    {
        for (int i = 0; i < tracks.Count; i++)
        {
            if (tracks[i].Kind == kind)
                return i;
        }
        return -1;
    }

    static bool AllowsDuplicateEvent(IAnimationVfxTimelineSource source, CombatTimelineEventName eventName)
    {
        if (eventName == CombatTimelineEventName.Vfx)
            return true;
        for (int i = 0; i < source.Lanes.Count; i++)
        {
            AnimationVfxTimelineLane lane = source.Lanes[i];
            if (!lane.AllowDuplicateEvents)
                continue;
            for (int j = 0; j < lane.EventNames.Count; j++)
            {
                if (lane.EventNames[j] == eventName)
                    return true;
            }
        }
        return false;
    }

    static int FindEntryIndex(List<AnimationVfxTimelineEntry> entries, string id)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Id, id, StringComparison.Ordinal))
                return i;
        }
        return 0;
    }

    TimelineEvent FindTimelineEvent(int serializedIndex)
    {
        for (int i = 0; i < timelineEvents.Count; i++)
        {
            if (timelineEvents[i].SerializedIndex == serializedIndex)
                return timelineEvents[i];
        }
        return default;
    }

    TimelineEvent FindCutsceneTimelineEvent(int serializedIndex)
    {
        for (int i = 0; i < _cutsceneTimelineEvents.Count; i++)
        {
            if (_cutsceneTimelineEvents[i].SerializedIndex == serializedIndex)
                return _cutsceneTimelineEvents[i];
        }
        return default;
    }

    static AnimationClip GetClip(IAnimationVfxTimelineSource source)
    {
        ClipTransition transition = source?.Transition;
        return transition != null && transition.IsValid ? transition.Clip : null;
    }
    AnimationClip GetCutsceneClip(IAnimationVfxTimelineSource source)
    {
        if (hitboxMode) return null;
        if (source is not IAnimationVfxTimelineMultiMode mm) return null;
        ClipTransition refT = mm.ReferenceTransition;
        return refT != null && refT.IsValid ? refT.Clip : null;
    }
    static AnimationClip GetCutsceneCameraClip(IAnimationVfxTimelineSource source)
    {
        return source?.SourceAsset switch
        {
            SkillDefinition skill => skill.CutsceneDef?.cameraCutsceneClip,
            CutsceneDefSO cutscene => cutscene.cutscene?.cameraCutsceneClip,
            _ => null,
        };
    }

    void ConfigureMainPreview(
        IAnimationVfxTimelineSource source,
        Animator animator,
        AnimationClip clip)
    {
        bool skillMotion = source?.SourceAsset is SkillDefinition &&
            !(source is IAnimationVfxTimelineMultiMode mode && mode.IsSecondaryMode);
        var context = animator != null ? animator.GetComponentInParent<CharacteContext>() : null;
        var skill = source?.SourceAsset as SkillDefinition;
        var working = skill != null ? timelineDraft?.Working(skill) ?? skill : null;
        previewSession.ConfigureForSkillMotion(animator, clip,
            skillMotion && context != null ? context.transform : animator != null ? animator.transform : null,
            IsRushPrefix(source) ? PreviewMotion.InPlace : skillMotion ? skillPreviewMotion : PreviewMotion.FullClip,
            skillMotion && working != null && working.PreserveVerticalRootMotion);
        if (source?.SourceAsset is CutsceneDefSO)
        {
            AnimationClip cameraClip = GetCutsceneCameraClip(source);
            Animator cameraAnimator = authoringTarget?.CutsceneCameraAnimator;
            if (cameraClip != null && cameraAnimator != null)
            {
                previewSession.ConfigureSecondary(cameraAnimator, cameraClip);
                return;
            }
        }

        previewSession.ClearSecondary();
    }

    static StringAsset ResolveOrCreateEventNameAsset(CombatTimelineEventName eventName)
    {
        return StringAsset.Find(CombatTimelineEventNames.ToStringReference(eventName), out _);
    }

    static void EnsureAssetFolder(string folderPath)
    {
        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    static string GetEventMenuPath(CombatTimelineEventName eventName)
    {
        if (eventName == CombatTimelineEventName.Vfx) return "VFX/Vfx";
        if (eventName == CombatTimelineEventName.HitLag) return "Feedback/" + eventName;
        if (eventName == CombatTimelineEventName.HitStart || eventName == CombatTimelineEventName.HitEnd) return "Hitbox/" + eventName;
        if (eventName == CombatTimelineEventName.PreCastOpen || eventName == CombatTimelineEventName.PreCastClose) return "Pre-Cast/" + eventName;
        return "Other/" + eventName;
    }

    static TrackKind ToTrackKind(AnimationVfxTimelineLaneKind kind)
    {
        return kind == AnimationVfxTimelineLaneKind.Point ? TrackKind.Point :
            kind == AnimationVfxTimelineLaneKind.Range ? TrackKind.Range : TrackKind.Events;
    }

    static Vector2 ClampOrdered(Vector2 value)
    {
        float start = Mathf.Clamp01(value.x);
        float end = Mathf.Clamp01(value.y);
        if (end < start) (start, end) = (end, start);
        return new Vector2(start, end);
    }

    void DrawPlayhead(Rect contentArea)
    {
        float combined = _playheadInCutscene
            ? _cutsceneNormalizedTime * _cutsceneSkillFraction
            : _cutsceneSkillFraction + normalizedTime * (1f - _cutsceneSkillFraction);
        float x = viewport.ToPixel(contentArea, combined);
        EditorGUI.DrawRect(new Rect(x - 1f, contentArea.y, 2f, contentArea.height), new Color(1f, 0.25f, 0.2f));
    }

    void RepaintViews() { Repaint(); SceneView.RepaintAll(); }
    static Rect GetTrackRect(Rect area, int index) => new Rect(area.x, area.y + RulerHeight + TrackHeight * index, area.width, TrackHeight);
    Rect GetTrackContentRect(Rect area, int index)
    {
        Rect row = GetTrackRect(area, index);
        return viewport.Content(new Rect(row.x + LabelWidth, row.y, Mathf.Max(1f, row.width - LabelWidth), row.height));
    }
    Rect GetMarkerRect(Rect row, float normalized)
    {
        float adjusted = _cutsceneSkillFraction + Mathf.Clamp01(normalized) * (1f - _cutsceneSkillFraction);
        float x = Mathf.Lerp(row.xMin, row.xMax, adjusted);
        return new Rect(x - MarkerWidth * 0.5f, row.y + 3f, MarkerWidth, row.height - 6f);
    }
    Rect GetCutsceneMarkerRect(Rect row, float cutsceneNormalized)
    {
        float combined = Mathf.Clamp01(cutsceneNormalized) * _cutsceneSkillFraction;
        float x = Mathf.Lerp(row.xMin, row.xMax, combined);
        return new Rect(x - MarkerWidth * 0.5f, row.y + 3f, MarkerWidth, row.height - 6f);
    }
    static void DrawMarker(Rect marker, Color color, string label, float labelWidth = 100f)
    {
        EditorGUI.DrawRect(marker, color);
        string text = label;
        if (labelWidth > 0 && EditorStyles.miniLabel.CalcSize(new GUIContent(text)).x > labelWidth)
        {
            while (text.Length > 0 && EditorStyles.miniLabel.CalcSize(new GUIContent(text + "…")).x > labelWidth) text = text.Substring(0, text.Length - 1);
            text += "…";
        }
        GUI.Label(new Rect(marker.xMax + 3f, marker.y + 7f, labelWidth, 18f), new GUIContent(text, label), EditorStyles.miniLabel);
    }
    float MouseToNormalized(Rect row, float mouseX)
    {
        float raw = Mathf.InverseLerp(row.xMin, row.xMax, mouseX);
        if (_cutsceneSkillFraction <= 0f) return raw;
        return Mathf.Clamp01((raw - _cutsceneSkillFraction) / Mathf.Max(0.001f, 1f - _cutsceneSkillFraction));
    }
    static Color GetEventColor(CombatTimelineEventName name)
    {
        if (name == CombatTimelineEventName.HitStart) return new Color(0.3f, 0.9f, 0.35f);
        if (name == CombatTimelineEventName.HitEnd) return new Color(0.95f, 0.35f, 0.3f);
        if (name == CombatTimelineEventName.Vfx) return new Color(0.65f, 0.35f, 1f);
        if (name == CombatTimelineEventName.HitLag) return new Color(0.95f, 0.85f, 0.25f);
        if (name == CombatTimelineEventName.DeliveryRelease) return new Color(0.4f, 0.95f, 0.8f);
        return new Color(0.35f, 0.75f, 0.95f);
    }

    enum TrackKind { Animation, Point, Events, Range, Vfx, Other, Parry, Audio, ProjectileRelease }

    readonly struct Track
    {
        public readonly string Label;
        public readonly TrackKind Kind;
        public readonly AnimationVfxTimelineLane Lane;
        public Track(string label, TrackKind kind, AnimationVfxTimelineLane lane)
        {
            Label = label;
            Kind = kind;
            Lane = lane;
        }
    }

    readonly struct TimelineEvent
    {
        public readonly int SerializedIndex;
        public readonly float NormalizedTime;
        public readonly string DisplayName;
        public readonly CombatTimelineEventName EventName;
        public readonly int VfxCueIndex;
        public TimelineEvent(int serializedIndex, float time, string displayName, CombatTimelineEventName eventName, int cueIndex)
        {
            SerializedIndex = serializedIndex;
            NormalizedTime = time;
            DisplayName = displayName;
            EventName = eventName;
            VfxCueIndex = cueIndex;
        }
    }

    sealed class AnimationPreviewSession
    {
        Animator animator;
        AnimationClip clip;
        Animator secondaryAnimator;
        AnimationClip secondaryClip;
        bool ownsAnimationMode;

        // Re-origin state: keeps the character at its placed scene position while still
        // showing root-motion displacement relative to where the animation was authored.
        bool rootOffsetReady;
        Vector3 placedPos;       // character world position when preview started
        Quaternion placedRot;    // character world rotation when preview started
        Vector3 clipOriginPos;   // clip's root position at t=0 (authored origin)
        Quaternion clipOriginRot;// clip's root rotation at t=0
        Transform motionRoot;
        PreviewMotion motion;
        bool preserveVerticalRootMotion;
        Vector3 modelLocalPos;
        Quaternion modelLocalRot;
        Quaternion placedModelRot;
        AnimationGenericRootMotionPreview genericRootMotion;

        public Pose PreCastPose(Transform root) => rootOffsetReady && root == motionRoot
            ? new Pose(placedPos, placedRot) : new Pose(root.position, root.rotation);

        public void Configure(Animator nextAnimator, AnimationClip nextClip)
            => ConfigureForMotion(nextAnimator, nextClip,
                nextAnimator != null ? nextAnimator.transform : null, PreviewMotion.FullClip);

        public void ConfigureForMotion(Animator nextAnimator, AnimationClip nextClip, Transform nextRoot, PreviewMotion nextMotion)
            => ConfigureForSkillMotion(nextAnimator, nextClip, nextRoot, nextMotion, false);

        public void ConfigureForSkillMotion(Animator nextAnimator, AnimationClip nextClip, Transform nextRoot, PreviewMotion nextMotion, bool preserveHeight)
        {
            if (animator == nextAnimator && clip == nextClip && motionRoot == nextRoot)
            { motion = nextMotion; preserveVerticalRootMotion = preserveHeight; return; }
            Stop();
            animator = nextAnimator;
            clip = nextClip;
            motionRoot = nextRoot;
            motion = nextMotion;
            preserveVerticalRootMotion = preserveHeight;
        }
        public void ConfigureSecondary(Animator nextAnimator, AnimationClip nextClip)
        {
            secondaryAnimator = nextAnimator;
            secondaryClip = nextClip;
        }
        public void ClearSecondary()
        {
            secondaryAnimator = null;
            secondaryClip = null;
        }
        public void Sample(float time)
        {
            if (animator == null || clip == null || !animator.gameObject.activeInHierarchy) return;
            if (!AnimationMode.InAnimationMode())
            {
                AnimationMode.StartAnimationMode();
                ownsAnimationMode = true;
            }
            float t = Mathf.Clamp01(time);
            bool hasSecondary = secondaryAnimator != null && secondaryClip != null
                && secondaryAnimator.gameObject.activeInHierarchy;

            // On the first sample after entering animation mode, record the character's
            // placed position and the clip's authored root pose at t=0. Every subsequent
            // frame we apply only the *displacement* from that authored origin on top of
            // the placed position. This means:
            //   - in-place animations → character stays at its scene position
            //   - root-motion animations → character moves by the same delta as the clip
            // NOTE: do NOT re-root the secondary (camera) animator — camera clips are
            // authored to sweep freely through the scene and must animate unrestrained.
            if (!rootOffsetReady)
            {
                genericRootMotion = AnimationGenericRootMotionPreview.Create(animator, clip);
                placedPos = motionRoot.position;
                placedRot = motionRoot.rotation;
                placedModelRot = animator.transform.rotation;
                modelLocalPos = animator.transform.localPosition;
                modelLocalRot = animator.transform.localRotation;
                Vector3 modelPos = animator.transform.position;
                AnimationMode.BeginSampling();
                try { AnimationMode.SampleAnimationClip(animator.gameObject, clip, 0f); }
                finally { AnimationMode.EndSampling(); }
                clipOriginPos = animator.transform.position;
                clipOriginRot = animator.transform.rotation;
                animator.transform.SetPositionAndRotation(modelPos, placedModelRot);
                rootOffsetReady = true;
            }

            // Animation is evaluated on the model; helper runtime moves its actor
            // root. Reset that frame before sampling so seeks do not accumulate motion.
            if (motionRoot != animator.transform)
            {
                motionRoot.SetPositionAndRotation(placedPos, placedRot);
                animator.transform.SetLocalPositionAndRotation(modelLocalPos, modelLocalRot);
            }

            AnimationMode.BeginSampling();
            try
            {
                AnimationMode.SampleAnimationClip(animator.gameObject, clip, t * clip.length);
                if (hasSecondary)
                    AnimationMode.SampleAnimationClip(secondaryAnimator.gameObject, secondaryClip, t * secondaryClip.length);
            }
            finally { AnimationMode.EndSampling(); }

            // Express authored motion in the clip origin's frame, then rotate it into
            // the placed actor's frame. World-space addition sends rotated actors backwards.
            Vector3 displacement = placedModelRot * (Quaternion.Inverse(clipOriginRot) *
                (animator.transform.position - clipOriginPos));
            Quaternion rotDelta = Quaternion.Inverse(clipOriginRot) * animator.transform.rotation;
            Quaternion worldRotationDelta = placedModelRot * rotDelta * Quaternion.Inverse(placedModelRot);
            if (genericRootMotion != null)
            {
                genericRootMotion.Extract(t * clip.length, out var genericDisplacement, out var genericRotation);
                displacement = placedModelRot * genericDisplacement;
                worldRotationDelta = placedModelRot * genericRotation * Quaternion.Inverse(placedModelRot);
            }
            if (motion == PreviewMotion.PartyCommand)
            {
                // Match the skill's runtime policy, including authored jump height.
                if (!preserveVerticalRootMotion) displacement.y = 0f;
                worldRotationDelta = Quaternion.AngleAxis(Mathf.DeltaAngle(0f, worldRotationDelta.eulerAngles.y), Vector3.up);
            }
            else if (motion == PreviewMotion.InPlace)
            {
                displacement = Vector3.zero;
                worldRotationDelta = Quaternion.identity;
            }
            if (motionRoot != animator.transform)
                animator.transform.SetLocalPositionAndRotation(modelLocalPos, modelLocalRot);
            motionRoot.SetPositionAndRotation(placedPos + displacement, worldRotationDelta * placedRot);
        }
        public void Stop()
        {
            if (rootOffsetReady && motionRoot != null && animator != null && motionRoot != animator.transform)
            {
                motionRoot.SetPositionAndRotation(placedPos, placedRot);
                animator.transform.SetLocalPositionAndRotation(modelLocalPos, modelLocalRot);
            }
            if (ownsAnimationMode && AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            ownsAnimationMode = false;
            rootOffsetReady = false;
            animator = null;
            clip = null;
            secondaryAnimator = null;
            secondaryClip = null;
            motionRoot = null;
            genericRootMotion = null;
        }
    }
}
#endif
