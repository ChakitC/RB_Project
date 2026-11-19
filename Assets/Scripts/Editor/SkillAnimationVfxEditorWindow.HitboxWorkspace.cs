#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] SkillHitboxWorkspaceState hitboxWorkspace = new();
    int hitboxSplitterDrag;
    Vector2 hitboxSplitterStart;
    float hitboxSplitterValue;
    Rect hitboxWorkspaceRect, hitboxBrowserRect, hitboxDetailsRect;
    Rect hitboxLeftSplitterRect, hitboxRightSplitterRect, hitboxBottomSplitterRect;
    bool hitboxValidationDirty = true;

    void DrawHitboxWorkspace(IAnimationVfxTimelineSource source)
    {
        hitboxWorkspace.FitColumns(position.width);
        hitboxPanel.Workspace = hitboxWorkspace;
        hitboxPanel.PreviewTime = ScrubTo;
        hitboxPanel.CreateFirstHitbox = AddHitAtPlayhead;
        hitboxPanel.CurrentTime = () => SnapTime(GetSource(), normalizedTime);
        hitboxPanel.SnapTime = value => SnapTime(source, value);
        hitboxPanel.Viewport = viewport;
        hitboxPanel.PreviewEvents = source.Transition?.SerializedEvents;
        hitboxPanel.TimingGuide = hitboxTimingGuide;
        int control = GUIUtility.GetControlID("HitboxWorkspaceSplitter".GetHashCode(), FocusType.Passive);
        HandleHitboxSplitter(control);
        bool wide = position.width >= 1200;
        using (var workspace = new EditorGUILayout.VerticalScope(GUILayout.ExpandHeight(true)))
        {
            if (Event.current.type == EventType.Repaint) hitboxWorkspaceRect = workspace.rect;
            float top = Mathf.Max(180, hitboxWorkspaceRect.height * hitboxWorkspace.compactTopFraction);
            using (new EditorGUILayout.HorizontalScope(wide ? GUILayout.ExpandHeight(true) : GUILayout.Height(top)))
            {
                using (var browser = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(wide ? hitboxWorkspace.browserWidth : 200), GUILayout.ExpandHeight(true)))
                {
                    if (Event.current.type == EventType.Repaint) hitboxBrowserRect = browser.rect;
                    hitboxPanel.SetBrowserFocus(browser.rect);
                    hitboxPanel.DrawHitBrowser(hitboxSession);
                }
                SyncHitboxParrySelection();
                if (wide) DrawHitboxSplitter(control, 1, false);
                using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(400), GUILayout.MaxWidth(10000), GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
                {
                    DrawHitboxTransport(source);
                    hitboxWorkspace.timelineScroll = EditorGUILayout.BeginScrollView(hitboxWorkspace.timelineScroll);
                    float parryHeight = parrySession != null ? HitboxParryTrackHeight : 0;
                    BuildCameraShakeRows(source);
                    hitboxPanel.DrawHitCameraShake = DrawHitboxCameraShakeTrack;
                    float headerHeight = parryHeight;
                    var rect = GUILayoutUtility.GetRect(400, 10000, hitboxPanel.TimelineHeight(hitboxSession, headerHeight), 10000, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                    BeginSpaceScrub(new Rect(rect.x + 100, rect.y, Mathf.Max(1, rect.width - 112), rect.height));
                    HandleTimelineWheelZoom(new Rect(rect.x + 100, rect.y, Mathf.Max(1, rect.width - 112), rect.height), viewport);
                    hitboxPanel.DrawTimeline(hitboxSession, rect, normalizedTime, ScrubTo, headerHeight, row =>
                    {
                        if (parryHeight > 0) DrawHitboxParryTrack(new Rect(row.x, row.y, row.width, parryHeight), source);
                    });
                    if (hitboxPanel.IsDragging && isPlaying) PausePreview();
                    EditorGUILayout.EndScrollView();
                    viewport.start = GUILayout.HorizontalScrollbar(viewport.start, viewport.Span, 0, 1);
                }
                if (wide)
                {
                    DrawHitboxSplitter(control, 2, false);
                    DrawHitboxDetailsPane(true);
                }
            }
            if (!wide) { DrawHitboxSplitter(control, 3, true); DrawHitboxDetailsPane(false); }
        }
        hitboxPanel.CaptureWorkspace(hitboxSession);
    }
    void DrawHitboxDetailsPane(bool wide)
    {
        using (var details = new EditorGUILayout.VerticalScope(EditorStyles.helpBox,
            wide ? GUILayout.Width(hitboxWorkspace.detailsWidth) : GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
        {
            if (Event.current.type == EventType.Repaint) hitboxDetailsRect = details.rect;
            hitboxPanel.DrawWorkspaceDetails(hitboxSession, authoringTarget, wide ? hitboxWorkspace.detailsWidth : position.width, DrawHitboxParryDetails);
        }
    }
    void HandleHitboxSplitter(int control)
    {
        var e = Event.current;
        if (hitboxSplitterDrag == 0) return;
        if (e.type == EventType.MouseDrag)
        {
            if (hitboxSplitterDrag == 1) hitboxWorkspace.browserWidth = hitboxSplitterValue + e.mousePosition.x - hitboxSplitterStart.x;
            else if (hitboxSplitterDrag == 2) hitboxWorkspace.detailsWidth = hitboxSplitterValue - e.mousePosition.x + hitboxSplitterStart.x;
            else hitboxWorkspace.compactTopFraction = hitboxSplitterValue + (e.mousePosition.y - hitboxSplitterStart.y) / Mathf.Max(1, hitboxWorkspaceRect.height);
            hitboxWorkspace.FitColumns(position.width); e.Use(); Repaint();
        }
        if (e.rawType == EventType.MouseUp)
        { hitboxSplitterDrag = 0; if (GUIUtility.hotControl == control) GUIUtility.hotControl = 0; e.Use(); }
    }
    void DrawHitboxSplitter(int control, int index, bool horizontal)
    {
        // Min/max bounds alone still allow GUILayout to stretch an empty control.
        // Only the workspace panels should receive the extra space.
        Rect rect = horizontal
            ? GUILayoutUtility.GetRect(0, 10000, 6, 6, GUILayout.Height(6), GUILayout.ExpandWidth(true))
            : GUILayoutUtility.GetRect(6, 6, 0, 10000, GUILayout.Width(6), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint)
        {
            if (index == 1) hitboxLeftSplitterRect = rect;
            else if (index == 2) hitboxRightSplitterRect = rect;
            else hitboxBottomSplitterRect = rect;
        }
        EditorGUIUtility.AddCursorRect(rect, horizontal ? MouseCursor.ResizeVertical : MouseCursor.ResizeHorizontal);
        if (Event.current.type != EventType.MouseDown || Event.current.button != 0 || GUIUtility.hotControl != 0 || !rect.Contains(Event.current.mousePosition)) return;
        GUIUtility.hotControl = control; hitboxSplitterDrag = index; hitboxSplitterStart = Event.current.mousePosition;
        hitboxSplitterValue = index == 1 ? hitboxWorkspace.browserWidth : index == 2 ? hitboxWorkspace.detailsWidth : hitboxWorkspace.compactTopFraction;
        Event.current.Use();
    }
    void DrawHitboxTransport(IAnimationVfxTimelineSource source)
    {
        var clip = GetClip(source); var animator = GetPreviewAnimator();
        bool frames = AnimationTimelineViewport.HasFrames(clip);
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            using (new EditorGUI.DisabledScope(clip == null || animator == null || !animator.gameObject.activeInHierarchy))
            {
                if (GUILayout.Button(isPlaying ? "Pause" : "Play", EditorStyles.toolbarButton, GUILayout.Width(45))) { if (isPlaying) PausePreview(); else PlayPreview(animator, clip); }
                RememberTimelinePlayButton();
                if (GUILayout.Button("Stop", EditorStyles.toolbarButton, GUILayout.Width(40))) StopPreview(true);
            }
            using (new EditorGUI.DisabledScope(clip == null || clip.length <= 0))
                if (GUILayout.Button(new GUIContent("+ Hit", "Add a Hit at the playhead with a new group and Capsule shape, selected for editing. Hits on different rows can overlap."), EditorStyles.toolbarButton, GUILayout.Width(48)))
                { AddHitAtPlayhead(); GUIUtility.ExitGUI(); }
            if (Event.current.type == EventType.Repaint)
            {
                var rect = GUILayoutUtility.GetLastRect();
                HitboxAddButtonRect = new Rect(GUIUtility.GUIToScreenPoint(rect.position) - position.position, rect.size);
            }
            loopPlayback = GUILayout.Toggle(loopPlayback, "Loop", EditorStyles.toolbarButton, GUILayout.Width(42));
            DrawTimelineCameraToggle();
            GUILayout.Label("Speed", GUILayout.Width(38)); playbackSpeed = Mathf.Clamp(EditorGUILayout.FloatField(playbackSpeed, GUILayout.Width(42)), .1f, 2);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("⋯", EditorStyles.toolbarButton, GUILayout.Width(28))) ShowHitboxWorkspaceMenu(source);
        }
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            using (new EditorGUI.DisabledScope(!frames))
            {
                if (GUILayout.Button("◀", EditorStyles.toolbarButton, GUILayout.Width(25))) StepPreviewFrame(-1);
                if (GUILayout.Button("▶", EditorStyles.toolbarButton, GUILayout.Width(25))) StepPreviewFrame(1);
            }
            GUILayout.Label("Main", GUILayout.Width(34));
            using (new EditorGUI.DisabledScope(clip == null || clip.length <= 0))
            {
                EditorGUI.BeginChangeCheck(); float seconds = EditorGUILayout.DelayedFloatField(normalizedTime * (clip != null ? clip.length : 0), GUILayout.Width(65));
                if (EditorGUI.EndChangeCheck() && clip != null && clip.length > 0 && float.IsFinite(seconds)) ScrubTo(SnapTime(source, seconds / clip.length));
            }
            GUILayout.Label("s", GUILayout.Width(10));
            using (new EditorGUI.DisabledScope(!frames)) viewport.snap = GUILayout.Toggle(viewport.snap, new GUIContent("Snap", "Snap to Frame; hold Alt to bypass. Shift + drag a Hit edge adjusts 10x finer and bypasses snap."), EditorStyles.toolbarButton, GUILayout.Width(45));
            viewport.frames = GUILayout.Toggle(viewport.frames, "Frames", EditorStyles.toolbarButton, GUILayout.Width(54));
        }
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.Label(clip != null ? clip.length.ToString("0.###") + " s" : "No clip", GUILayout.Width(65));
            GUILayout.Label("Zoom", GUILayout.Width(35)); float zoom = GUILayout.HorizontalSlider(viewport.zoom, 1, 64);
            if (zoom != viewport.zoom) viewport.SetZoom(zoom, normalizedTime);
            if (GUILayout.Button("Fit", EditorStyles.toolbarButton, GUILayout.Width(30))) viewport.Fit();
        }
        if (!frames) EditorGUILayout.HelpBox("Frame controls need a clip with positive duration and frame rate.", MessageType.Info);
    }
    void ShowHitboxWorkspaceMenu(IAnimationVfxTimelineSource source)
    {
        var menu = new GenericMenu();
        menu.AddItem(new GUIContent("Other Events…"), false, () => ShowAddEventMenu(source));
        if (hitboxSession?.IsDirty == true) menu.AddItem(new GUIContent("Revert Hitbox Changes"), false, () =>
        {
            if (EditorUtility.DisplayDialog("Revert Hitbox Changes", "Discard Hitbox shapes, groups, settings and Hit timing? VFX and other timing drafts will be kept.", "Revert Hitbox", "Cancel")) RevertHitboxChanges();
        });
        else menu.AddDisabledItem(new GUIContent("Revert Hitbox Changes"));
        menu.AddItem(new GUIContent("Select Source"), false, () => Selection.activeObject = authoringTarget.TimelineSourceAsset);
        menu.ShowAsContext();
    }
    internal void RevertHitboxChanges()
    {
        if (hitboxSession == null) return;
        hitboxPanel.EndTimelineDrag();
        timelineDraft.RevertPendingHitbox(hitboxSession, GetSource());
        hitboxSession.Reload();
        timelineDraft.MergeHitbox(hitboxSession, GetSource());
        hitboxPanel.NormalizeWorkspace(hitboxSession); hitboxPanel.CaptureWorkspace(hitboxSession);
        hitboxValidationDirty = true; UpdateAuthoringDirtyState(); Repaint(); SceneView.RepaintAll();
    }

    internal Rect HitboxAddButtonRect { get; private set; }

    void AddHitAtPlayhead()
    {
        if (!TryAddHitAtPlayhead(out var error)) ShowNotification(new GUIContent(error), 6);
    }

    internal bool TryAddHitAtPlayhead(out string error)
    {
        error = null;
        var source = GetSource();
        var clip = GetClip(source);
        if (EditorApplication.isPlayingOrWillChangePlaymode || source?.SourceAsset is not SkillDefinition skill ||
            IsRushPrefix(source) || clip == null || clip.length <= 0)
        { error = "Choose a Skill / Step with an animation in Edit Mode."; return false; }
        if (hitboxSession == null)
        {
            hitboxSession = SkillHitboxAuthoringSession.Create(skill);
            hitboxSourceAsset = authoringTarget.TimelineSourceAsset; hitboxSourceEntry = authoringTarget.TimelineEntryId;
        }
        float time = SnapTime(source, normalizedTime);
        if (hitboxSession.payloads.Count == 0)
        {
            if (!timelineDraft.TryCreateFirstHitbox(hitboxSession, source, time, out error)) return false;
            hitboxPanel.PayloadIndex = hitboxPanel.GroupIndex = hitboxPanel.ShapeIndex = 0;
            var draft = hitboxSession.payloads[0];
            var hit = hitboxSession.Windows(draft).Find(w => Mathf.Approximately(w.Start.time, Mathf.Clamp(time, 0, .998f)));
            hitboxPanel.SelectHit(hitboxSession, hit.Start.id, false);
        }
        else
        {
            var draft = hitboxPanel.Selected(hitboxSession);
            float start = Mathf.Clamp(time, 0, .998f);
            if (!hitboxSession.CanAddWindow(draft, start, Mathf.Min(1, start + .1f), out error)) return false;
            hitboxPanel.AddHit(hitboxSession, draft, time);
        }
        hitboxPanel.Workspace.groupExpanded = hitboxPanel.Workspace.shapeExpanded = true;
        hitboxValidationDirty = true; UpdateAuthoringDirtyState(); Repaint(); SceneView.RepaintAll();
        return true;
    }
}
#endif
