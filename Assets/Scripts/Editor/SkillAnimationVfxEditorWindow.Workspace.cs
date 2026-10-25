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

    float SnapTime(IAnimationVfxTimelineSource source, float time, float maximum = 1) =>
        AnimationTimelineViewport.Snap(time, GetClip(source), viewport.snap && !(Event.current?.alt ?? false), maximum);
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
            GUILayout.FlexibleSpace(); GUILayout.Label("Zoom", GUILayout.Width(35));
            float zoom = GUILayout.HorizontalSlider(viewport.zoom, 1, 64, GUILayout.Width(90));
            if (!Mathf.Approximately(zoom, viewport.zoom)) viewport.SetZoom(zoom, CombinedPreviewTime());
            if (GUILayout.Button("Fit", EditorStyles.toolbarButton, GUILayout.Width(30))) viewport.Fit();
        }
        if (!AnimationTimelineViewport.HasFrames(PlayheadClip()))
            EditorGUILayout.HelpBox("Frame controls require an animation with positive duration and frame rate.", MessageType.Info);
    }
    void DrawTimelineWorkspace(IAnimationVfxTimelineSource source, AnimationClip clip)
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
        Rect timeline = GUILayoutUtility.GetRect(300, 10000, 110, 10000, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        DrawTimelineViewport(timeline, source, clip);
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
            DrawEventDetails();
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
        if (selectedLaneIndex >= 0 && selectedLaneIndex < tracks.Count)
        {
            DrawLaneDetails(source, tracks[selectedLaneIndex]); return;
        }
        int index = timelineDraft.IndexOf(source, selectedEventId);
        GUILayout.Label("EVENT DETAILS", EditorStyles.boldLabel);
        if (index < 0) { EditorGUILayout.HelpBox("Select an event marker, or use + Add Event at the playhead.", MessageType.Info); return; }
        var events = source.Transition.SerializedEvents;
        string name = events.Names != null && index < events.Names.Length ? events.Names[index]?.name : "Event";
        Enum.TryParse(name, true, out CombatTimelineEventName kind);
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
        if (kind != CombatTimelineEventName.Vfx) return;
        int cue = 0;
        for (int i = 0; i < index; i++) if (events.Names != null && i < events.Names.Length && events.Names[i]?.name == "Vfx") cue++;
        string previousEntry = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            var slot = authoringTarget.FindSlot(cue);
            using (new EditorGUI.DisabledScope(slot == null))
                if (GUILayout.Button("Select in Hierarchy")) Selection.activeGameObject = slot.gameObject;
            using (new EditorGUI.DisabledScope(readOnly))
            {
                GUILayout.Space(5); GUILayout.Label("VFX EFFECTS", EditorStyles.boldLabel);
                var entries = slot != null ? slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true) : Array.Empty<SkillVfxAuthoringEntry>();
                foreach (var entry in entries) DrawVfxEntry(entry);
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
        GUILayout.Label(track.Label, EditorStyles.boldLabel);
        if (track.Lane == null) return;
        if (track.Lane.ReadOnly) EditorGUILayout.HelpBox("This track is read only.", MessageType.Info);
        using (new EditorGUI.DisabledScope(track.Lane.ReadOnly || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (track.Kind == TrackKind.Point)
            {
                float before = track.Lane.GetPointValue(source), after = DrawTimeFields(before, GetClip(source));
                if (after != before) { timelineDraft.Record(source, "Edit Timeline Point"); track.Lane.SetPointValue(source, SnapTime(source, after, .999f)); }
            }
            else if (track.Kind == TrackKind.Range)
            {
                var value = source.RangeValue;
                GUILayout.Label("Open"); float start = DrawTimeFields(value.x, GetClip(source));
                GUILayout.Label("Close"); float end = DrawTimeFields(value.y, GetClip(source));
                if (start != value.x || end != value.y) { timelineDraft.Record(source, "Edit Timeline Range"); source.SetRangeValue(ClampOrdered(new Vector2(SnapTime(source, start), SnapTime(source, end)))); }
            }
        }
    }
    void DrawVfxEntry(SkillVfxAuthoringEntry entry)
    {
        if (entry == null) return;
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(entry.name, EditorStyles.boldLabel);
                if (GUILayout.Button("Remove", GUILayout.Width(62))) { Undo.DestroyObjectImmediate(entry.gameObject); return; }
            }
            using var so = new SerializedObject(entry);
            so.Update();
            EditorGUI.BeginChangeCheck();
            var prefab = (GameObject)EditorGUILayout.ObjectField("Prefab", entry.Prefab, typeof(GameObject), false);
            if (Event.current.type == EventType.Repaint) eventPrefabFieldRect = LastControlWindowRect();
            if (EditorGUI.EndChangeCheck())
            {
                var placement = entry.GetPlacementTransform();
                var pos = placement.position; var rot = placement.rotation; var scale = placement.localScale;
                var data = entry.CreateAnimationData(); data.prefab = prefab;
                Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
                Undo.RecordObject(entry, "Change VFX Prefab");
                entry.StopVisualPreview();
                if (placement != entry.transform) Undo.DestroyObjectImmediate(placement.gameObject);
                entry.Configure(data); entry.CreateAuthoredPrefabInstance("Change VFX Prefab");
                placement = entry.GetPlacementTransform(); Undo.RecordObject(placement, "Change VFX Prefab");
                placement.SetPositionAndRotation(pos, rot); placement.localScale = scale;
                Undo.CollapseUndoOperations(group); so.Update();
            }
            EditorGUILayout.PropertyField(so.FindProperty("action"));
            var action = (AnimationVfxAction)so.FindProperty("action").enumValueIndex;
            if (action != AnimationVfxAction.StopLoop)
            {
                var anchorProperty = so.FindProperty("anchor");
                EditorGUI.BeginChangeCheck();
                anchorProperty.intValue = EditorGUILayout.IntPopup(new GUIContent("Anchor Point"), anchorProperty.intValue, anchorPointLabels, anchorPointValues);
                var anchor = (AnimationVfxAnchor)anchorProperty.intValue;
                if (EditorGUI.EndChangeCheck() && anchor == AnimationVfxAnchor.GenericBone) so.FindProperty("parentToAnchor").boolValue = true;
                if (anchorProperty.intValue >= 0 && anchorProperty.intValue < anchorPointLabels.Length)
                    GUILayout.Label(anchorPointLabels[anchorProperty.intValue].tooltip, EditorStyles.wordWrappedMiniLabel);
                if (anchor == AnimationVfxAnchor.GenericBone || anchor == AnimationVfxAnchor.CustomChildPath)
                    EditorGUILayout.PropertyField(so.FindProperty("customAnchorPath"), new GUIContent(anchor == AnimationVfxAnchor.GenericBone ? "Path from Animator" : "Path from Character"));
                if (anchor == AnimationVfxAnchor.HumanoidBone) EditorGUILayout.PropertyField(so.FindProperty("humanoidBone"));
                var cue = entry.CreateAnimationData();
                cue.anchor = anchor;
                cue.customAnchorPath = so.FindProperty("customAnchorPath").stringValue;
                cue.humanoidBone = (HumanBodyBones)so.FindProperty("humanoidBone").intValue;
                GetAnchorPreviewInfo(authoringTarget, cue, out var resolved, out var fallback);
                GUILayout.Label("Resolved To (Preview)", EditorStyles.miniBoldLabel);
                string path = AnchorHierarchyPath(resolved);
                GUILayout.Label(new GUIContent(path, path), EditorStyles.wordWrappedMiniLabel);
                if (!string.IsNullOrEmpty(fallback)) EditorGUILayout.HelpBox(fallback, MessageType.Warning);
                var follow = so.FindProperty("parentToAnchor");
                follow.boolValue = EditorGUILayout.Popup(new GUIContent("After Spawn"), follow.boolValue ? 1 : 0, afterSpawnLabels) == 1;
                EditorGUILayout.PropertyField(so.FindProperty("animClip"));
            }
            if (action != AnimationVfxAction.OneShot) EditorGUILayout.PropertyField(so.FindProperty("loopKey"));
            if (action == AnimationVfxAction.OneShot)
            {
                EditorGUILayout.PropertyField(so.FindProperty("lifetimeMode"));
                if ((VfxLifetimeMode)so.FindProperty("lifetimeMode").enumValueIndex == VfxLifetimeMode.Explicit) EditorGUILayout.PropertyField(so.FindProperty("explicitLifetime"));
                else EditorGUILayout.PropertyField(so.FindProperty("extraLife"));
            }
            else if (action == AnimationVfxAction.StartLoop) EditorGUILayout.PropertyField(so.FindProperty("sessionEndMode"));
            else { EditorGUILayout.PropertyField(so.FindProperty("allowParticlesToFinish")); EditorGUILayout.PropertyField(so.FindProperty("extraLife")); }
            bool changed = so.ApplyModifiedProperties();
            if (action != AnimationVfxAction.StopLoop)
            {
                var placement = entry.GetPlacementTransform();
                using var transform = new SerializedObject(placement);
                EditorGUILayout.PropertyField(transform.FindProperty("m_LocalPosition"), new GUIContent("Local Position"));
                EditorGUI.BeginChangeCheck(); var euler = EditorGUILayout.Vector3Field("Local Rotation", placement.localEulerAngles);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(placement, "Rotate VFX"); placement.localEulerAngles = euler; changed = true; }
                EditorGUILayout.PropertyField(transform.FindProperty("m_LocalScale"), new GUIContent("Local Scale"));
                changed |= transform.ApplyModifiedProperties();
            }
            if (changed) RefreshVfxPreviewAtPlayhead();
        }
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
        var animator = root != null ? root.GetComponentInChildren<Animator>(true) : null;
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
    void ShowAddEventMenu(IAnimationVfxTimelineSource source)
    {
        var menu = new GenericMenu();
        AddTimelineBackgroundContextItems(menu, source, normalizedTime, _playheadInCutscene, _cutsceneNormalizedTime);
        menu.ShowAsContext();
    }
}
#endif
