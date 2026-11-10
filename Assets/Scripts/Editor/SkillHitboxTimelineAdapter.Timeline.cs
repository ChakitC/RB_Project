#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    const float TimelineLabelWidth = 100f;
    const float TimelineRowHeight = 32f;
    string selectedWindow;
    string draggingStart, draggingEnd;
    int dragMode, dragControl, dragUndo;
    float dragOrigin, dragStartTime, dragEndTime;
    float dragEdgeTime, dragLastMouseX;
    bool showMarkers, showHitDetails;
    bool dragThresholdPassed;
    Vector2 dragMouseDown;

    public AnimationTimelineViewport Viewport { get; set; }
    public Func<float, float> SnapTime { get; set; }
    public Animancer.AnimancerEvent.Sequence.Serializable PreviewEvents { get; set; }
    public SkillHitboxTimingGuide? TimingGuide { get; set; }
    public Action<Rect, string> DrawHitCameraShake { get; set; }
    float HitTimelineRowHeight => TimelineRowHeight + (DrawHitCameraShake != null ? 14 : 0);
    float ViewTime(Rect area, float x)
    {
        var rect = new Rect(area.x + TimelineLabelWidth, area.y, Mathf.Max(1, area.width - TimelineLabelWidth - 12), area.height);
        return Viewport != null ? Viewport.ToTime(rect, x) : TimelineTime(area, x);
    }

    public bool IsDragging => dragControl != 0;
    internal Rect TimelineScreenRect { get; private set; }
    public float TimelineHeight(SkillHitboxAuthoringSession session, float headerHeight = 0) =>
        Mathf.Max(110, 40 + headerHeight + (Selected(session) is { } draft ? session.Windows(draft).Count : 0) * HitTimelineRowHeight);

    public void EndTimelineDrag()
    {
        if (dragControl == 0) return;
        if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
        if (dragMode != 0) Undo.CollapseUndoOperations(dragUndo);
        dragControl = 0; draggingStart = draggingEnd = null;
    }

    public static float TimelineTime(Rect area, float x) =>
        Mathf.Clamp01((x - area.x - TimelineLabelWidth) / Mathf.Max(1f, area.width - TimelineLabelWidth - 12));

    public void DrawTimeline(SkillHitboxAuthoringSession session, Rect area, float time, Action<float> scrub,
        float headerHeight = 0, Action<Rect> drawHeader = null)
    {
        var draft = Selected(session); if (draft == null || draft.source == null) return;
        PreviewTime ??= scrub;
        if (Event.current.type == EventType.Repaint)
            TimelineScreenRect = new Rect(GUIUtility.GUIToScreenPoint(area.position), area.size);
        EditorGUI.DrawRect(area, new Color(.105f, .115f, .13f));
        float left = area.x + TimelineLabelWidth, width = Mathf.Max(1, area.width - TimelineLabelWidth - 12);
        float seconds = Mathf.Max(.001f, session.skill.skillClip?.Clip != null ? session.skill.skillClip.Clip.length : 1f);
        float visibleLeft = left, visibleWidth = width;
        if (Viewport != null) { var v = Viewport.Content(new Rect(left, area.y, width, area.height)); left = v.x; width = v.width; }
        var clip = session.skill.skillClip?.Clip;
        bool frames = Viewport?.frames == true && AnimationTimelineViewport.HasFrames(clip);
        float tickStep = AnimationTimelineViewport.TickStep(seconds * (Viewport?.Span ?? 1), visibleWidth, frames ? clip.frameRate : 0);
        float tickStart = Mathf.Ceil((Viewport?.start ?? 0) * seconds / tickStep) * tickStep;
        float tickEnd = ((Viewport?.start ?? 0) + (Viewport?.Span ?? 1)) * seconds;
        for (float tick = tickStart; tick <= tickEnd + .000001f; tick += tickStep)
        {
            float normalized = tick / seconds;
            float x = left + width * normalized;
            EditorGUI.DrawRect(new Rect(x, area.y + 25, 1, area.height - 25), new Color(.22f, .24f, .27f));
            GUI.Label(new Rect(Mathf.Min(x + 3, area.xMax - 58), area.y + 3, 58, 20), frames ? Mathf.RoundToInt(tick * clip.frameRate) + "f" : $"{tick:0.###}s", EditorStyles.miniLabel);
        }
        if (TimingGuide.HasValue)
        {
            var guide = TimingGuide.Value;
            float blockedEnd = Mathf.Clamp(left + width * guide.MinimumStart, visibleLeft, area.xMax - 12);
            EditorGUI.DrawRect(new Rect(visibleLeft, area.y + 25, blockedEnd - visibleLeft, area.height - 25), new Color(.55f, .1f, .12f, .35f));
            void Boundary(float value, Color color, string label)
            {
                float x = left + width * value;
                if (x < visibleLeft || x > area.xMax - 12) return;
                EditorGUI.DrawRect(new Rect(x, area.y + 25, 2, area.height - 25), color);
                GUI.Label(new Rect(x - 4, area.y + 25, 8, area.height - 25), new GUIContent("", label));
            }
            if (guide.HasArrival) Boundary(guide.Arrival, new Color(1f, .85f, .2f), "Arrival: Hitbox markers before this line run during the blend.");
            Boundary(guide.CastPoint, new Color(1f, .55f, .15f), "Cast Point: HitStart can be on or after this line.");
        }
        var events = PreviewEvents ?? session.skill.skillClip?.SerializedEvents;
        for (int i = 0; events?.NormalizedTimes != null && i < events.NormalizedTimes.Length - 1; i++)
            if (events.Names != null && i < events.Names.Length && events.Names[i] != null && events.Names[i].name == "Vfx")
            {
                float x = left + width * events.NormalizedTimes[i];
                if (x >= visibleLeft && x <= area.xMax - 12)
                    EditorGUI.DrawRect(new Rect(x, area.y + 23, 3, 8), new Color(.75f, .4f, 1));
            }
        drawHeader?.Invoke(new Rect(area.x, area.y + 32, area.width, headerHeight));
        var windows = session.Windows(draft);
        var current = Event.current;
        if (!GUI.enabled) EndTimelineDrag();
        int control = GUIUtility.GetControlID("HitboxTimelineDrag".GetHashCode(), FocusType.Keyboard);
        if (current.type == EventType.MouseDown && area.Contains(current.mousePosition))
        { GUI.FocusControl(null); GUIUtility.keyboardControl = control; EditorGUIUtility.editingTextField = false; }
        else if (current.rawType == EventType.MouseDown && GUIUtility.keyboardControl == control)
            GUIUtility.keyboardControl = 0;
        if (HandleHitDelete(session, current, GUI.enabled && GUIUtility.keyboardControl == control, EditorGUIUtility.editingTextField)) return;
        for (int i = 0; i < windows.Count; i++)
        {
            var window = windows[i]; float y = area.y + 36 + headerHeight + i * HitTimelineRowHeight;
            if (DrawHitCameraShake != null)
            {
                DrawHitCameraShake(new Rect(area.x, y, area.width, 14), window.Start.id);
                y += 14;
            }
            bool chosen = selectedWindow == window.Start.id;
            var label = new Rect(area.x + 4, y, TimelineLabelWidth - 8, 26);
            if (GUI.Button(label, $"Hit {i + 1}", chosen ? EditorStyles.miniButton : EditorStyles.label))
            { SelectWindow(session, window.Start.id); GUIUtility.keyboardControl = control; }
            float start = left + width * window.Start.time, end = left + width * window.End.time;
            var body = new Rect(Mathf.Max(visibleLeft, start), y + 3, Mathf.Max(0, Mathf.Min(area.xMax - 12, end) - Mathf.Max(visibleLeft, start)), 22);
            bool active = time >= window.Start.time && time < window.End.time;
            bool unsafeTiming = TimingGuide.HasValue && !TimingGuide.Value.AllowsStart(window.Start.time);
            EditorGUI.DrawRect(body, unsafeTiming ? new Color(.65f, .17f, .18f) : active ? new Color(.13f, .58f, .35f) : chosen ? new Color(.24f, .48f, .67f) : new Color(.23f, .32f, .4f));
            var step = StepFor(draft, window.Start.id);
            bool missing = step == null || step.GroupKeys.Count == 0 || step.GroupKeys.Any(k =>
                !draft.hitboxLayout.Groups.Any(g => g != null && string.Equals(g.GroupKey, k, StringComparison.OrdinalIgnoreCase)));
            string caption = $"Hit {i + 1} · " + (unsafeTiming ? "! Too early · " : active ? "ACTIVE · " : "") + (missing ? "! Choose groups" : string.Join(", ", step.GroupKeys));
            GUI.Label(new Rect(body.x + 8, y + 5, Mathf.Max(0, body.width - 16), 18),
                new GUIContent(caption, caption + $"\n{window.Start.time * seconds:0.###}–{window.End.time * seconds:0.###}s\nYellow outline: selected for editing. Green fill: active at the playhead.\nShift + drag an edge: 10x finer adjustment, temporarily bypassing frame snap."), EditorStyles.miniLabel);
            if (missing) EditorGUI.DrawRect(new Rect(body.x, y + 24, body.width, 2), new Color(1f, .55f, .2f));
            var open = new Rect(start - 5, y, 10, 28);
            var close = new Rect(end - 5, y, 10, 28);
            if (start >= visibleLeft && start <= area.xMax - 12) EditorGUI.DrawRect(open, new Color(.25f, .8f, .9f));
            if (end >= visibleLeft && end <= area.xMax - 12) EditorGUI.DrawRect(close, new Color(1, .65f, .3f));
            if (chosen && body.width > 0)
            {
                var outline = SkillHitboxSceneHandles.SelectionColor;
                float edge = Mathf.Min(2, body.width);
                EditorGUI.DrawRect(new Rect(body.x, body.y, body.width, 2), outline);
                EditorGUI.DrawRect(new Rect(body.x, body.yMax - 2, body.width, 2), outline);
                EditorGUI.DrawRect(new Rect(body.x, body.y, edge, body.height), outline);
                EditorGUI.DrawRect(new Rect(body.xMax - edge, body.y, edge, body.height), outline);
            }
            open = new Rect(Mathf.Max(visibleLeft, start - 10), y, Mathf.Max(0, Mathf.Min(area.xMax - 12, start + 10) - Mathf.Max(visibleLeft, start - 10)), 28);
            close = new Rect(Mathf.Max(visibleLeft, end - 10), y, Mathf.Max(0, Mathf.Min(area.xMax - 12, end + 10) - Mathf.Max(visibleLeft, end - 10)), 28);
            EditorGUIUtility.AddCursorRect(body, MouseCursor.MoveArrow);
            EditorGUIUtility.AddCursorRect(open, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(close, MouseCursor.ResizeHorizontal);
            if (GUI.enabled && current.type == EventType.ContextClick &&
                (label.Contains(current.mousePosition) || open.Contains(current.mousePosition) || close.Contains(current.mousePosition) || body.Contains(current.mousePosition)))
            {
                SelectWindow(session, window.Start.id); GUIUtility.keyboardControl = control;
                CreateHitMenu(session, draft, window.Start.id).ShowAsContext(); current.Use();
            }
            if (GUI.enabled && current.type == EventType.MouseDown && current.button == 0 &&
                (open.Contains(current.mousePosition) || close.Contains(current.mousePosition) || body.Contains(current.mousePosition)))
            {
                SelectHit(session, window.Start.id, false); draggingStart = window.Start.id; draggingEnd = window.End.id;
                dragMode = close.Contains(current.mousePosition) ? 2 : open.Contains(current.mousePosition) ? 1 : 3;
                dragStartTime = window.Start.time; dragEndTime = window.End.time;
                dragEdgeTime = dragMode == 1 ? dragStartTime : dragEndTime;
                dragLastMouseX = current.mousePosition.x;
                dragOrigin = ViewTime(area, current.mousePosition.x);
                dragMouseDown = current.mousePosition; dragThresholdPassed = false;
                // Click seeks on release; a drag previews the edited endpoint instead.
                dragControl = control; GUIUtility.hotControl = control;
                Undo.IncrementCurrentGroup(); dragUndo = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Drag Hitbox Window"); Repaint?.Invoke(); current.Use();
            }
        }
        if (GUI.enabled && current.type == EventType.ContextClick && area.Contains(current.mousePosition))
        {
            float at = ViewTime(area, current.mousePosition.x);
            if (SnapTime != null) at = SnapTime(at);
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Add Hit Here"), false, () => AddHit(session, draft, at));
            AddPasteHitItem(menu, session, draft, at, "Paste Hit Here");
            menu.ShowAsContext(); current.Use();
        }
        if (GUI.enabled && current.type == EventType.MouseDown && current.button == 0 && area.Contains(current.mousePosition))
        {
            dragMode = 0; dragControl = control; GUIUtility.hotControl = control;
            scrub(ViewTime(area, current.mousePosition.x)); current.Use();
        }
        if (dragControl != 0 && GUIUtility.hotControl == dragControl)
        {
            if (current.type == EventType.MouseDrag)
            {
                float next = ViewTime(area, current.mousePosition.x);
                bool resizing = dragMode == 1 || dragMode == 2;
                dragThresholdPassed |= resizing ? Mathf.Abs(current.mousePosition.x - dragMouseDown.x) > 1f
                    : (current.mousePosition - dragMouseDown).sqrMagnitude > 16;
                if (dragMode != 0 && !dragThresholdPassed) { current.Use(); return; }
                if (resizing)
                {
                    // Follow mouse displacement, not its absolute position: the
                    // grab area extends beyond the edge. Keep sub-frame motion
                    // between events and let Shift change sensitivity without jumps.
                    float delta = (current.mousePosition.x - dragLastMouseX) * (Viewport?.Span ?? 1f) /
                        Mathf.Max(1f, area.width - TimelineLabelWidth - 12);
                    dragLastMouseX = current.mousePosition.x;
                    dragEdgeTime += delta * (current.shift ? .1f : 1f);
                    dragEdgeTime = dragMode == 1 ? Mathf.Clamp(dragEdgeTime, 0, dragEndTime - .0001f)
                        : Mathf.Clamp(dragEdgeTime, dragStartTime + .0001f, 1);
                    next = dragEdgeTime;
                }
                if (dragMode != 0 && SnapTime != null && !(resizing && current.shift)) next = SnapTime(next);
                if (dragMode == 1)
                { next = Mathf.Min(next, dragEndTime - .0001f); session.MoveMarker(draggingStart, next); }
                else if (dragMode == 2)
                { next = Mathf.Max(next, dragStartTime + .0001f); session.MoveMarker(draggingEnd, next); }
                else if (dragMode == 3)
                {
                    float target = dragStartTime + ViewTime(area, current.mousePosition.x) - dragOrigin;
                    session.MoveWindow(draggingStart, draggingEnd, SnapTime != null ? SnapTime(target) : target, dragEndTime - dragStartTime);
                }
                if (dragMode != 0) { selectedWindow = draggingStart; GUI.changed = true; }
                scrub(next); Repaint?.Invoke(); current.Use();
            }
            if (current.type == EventType.MouseUp)
            {
                if (dragMode != 0 && !dragThresholdPassed) SelectWindow(session, draggingStart);
                EndTimelineDrag(); CaptureWorkspace(session); current.Use();
            }
        }
        float playhead = left + Mathf.Clamp01(time) * width;
        if (playhead >= visibleLeft && playhead <= area.xMax - 12) EditorGUI.DrawRect(new Rect(playhead, area.y, 2, area.height), new Color(1f, .4f, .3f));
        if (windows.Count == 0) GUI.Label(new Rect(visibleLeft + 8, area.y + 42 + headerHeight, visibleWidth - 16, 30), "Right-click to add a Hit, or use + Hit at Playhead.", EditorStyles.miniLabel);
    }

    public void DrawWindows(SkillHitboxAuthoringSession session, float time)
    {
        var draft = Selected(session); if (draft == null || draft.source == null) return;
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.Label("HIT TIMING", EditorStyles.boldLabel, GUILayout.Width(95));
            GUILayout.Label("Right-click: manage hits   |   Drag edges / bar: resize / move", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            showMarkers = GUILayout.Toggle(showMarkers, "Repair markers", EditorStyles.toolbarButton, GUILayout.Width(100));
            if (GUILayout.Button("+ Hit at Playhead", EditorStyles.toolbarButton, GUILayout.Width(120)))
            {
                AddHit(session, draft, SnapTime != null ? SnapTime(time) : time);
                GUIUtility.ExitGUI();
            }
        }
        var windows = session.Windows(draft);
        if (windows.Count == 0) return;
        int selected = windows.FindIndex(w => w.Start.id == selectedWindow);
        if (selected < 0) { selected = 0; selectedWindow = windows[0].Start.id; }
        var window = windows[selected];
        float seconds = Mathf.Max(.001f, session.skill.skillClip?.Clip != null ? session.skill.skillClip.Clip.length : 1f);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label($"Hit {selected + 1}", EditorStyles.boldLabel, GUILayout.Width(50));
            GUILayout.Label("Start (s)", GUILayout.Width(50));
            float start = EditorGUILayout.DelayedFloatField(window.Start.time * seconds, GUILayout.Width(70)) / seconds;
            GUILayout.Label("End (s)", GUILayout.Width(45));
            float end = EditorGUILayout.DelayedFloatField(window.End.time * seconds, GUILayout.Width(70)) / seconds;
            if (start != window.Start.time && Mathf.Abs(start - window.Start.time) > .000001f) { session.MoveMarker(window.Start.id, SnapTime != null ? SnapTime(start) : start); GUIUtility.ExitGUI(); }
            if (end != window.End.time && Mathf.Abs(end - window.End.time) > .000001f) { session.MoveMarker(window.End.id, SnapTime != null ? SnapTime(end) : end); GUIUtility.ExitGUI(); }
            GUILayout.Label($"{(window.End.time - window.Start.time) * seconds:0.###}s", EditorStyles.miniLabel, GUILayout.Width(55));
            int stepIndex = draft.startIds.IndexOf(window.Start.id);
            string keys = stepIndex >= 0 && stepIndex < draft.steps.Count ? string.Join(", ", draft.steps[stepIndex].GroupKeys) : "";
            if (GUILayout.Button(new GUIContent(string.IsNullOrEmpty(keys) ? "Groups: choose..." : "Groups: " + keys, "Assign groups for this payload and hit."), EditorStyles.popup, GUILayout.MinWidth(120)))
                ShowWindowGroups(session, draft, window.Start.id);
            using (new EditorGUI.DisabledScope(!session.TryDuplicatePlacement(window, out _)))
                if (GUILayout.Button("Duplicate", GUILayout.Width(70))) { DuplicateHit(session, draft, window.Start.id); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("Delete Hit", GUILayout.Width(75))) { DeleteHit(session, draft, window.Start.id); GUIUtility.ExitGUI(); }
        }
        DrawHitSummary(session, draft, window.Start.id);
        GUILayout.Label("Shared timing affects: " + session.AffectedBy(window), EditorStyles.miniLabel);
    }

    void ShowWindowGroups(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        var menu = new GenericMenu();
        AddWindowGroupItems(menu, "", session, draft, id);
        menu.ShowAsContext();
    }

    static void ToggleWindowGroup(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id, string key)
    {
        if (session == null || !session.payloads.Contains(draft)) return;
        int index = draft.startIds.IndexOf(id); if (index < 0 || index >= draft.steps.Count) return;
        session.Record("Assign Hitbox Window Group");
        var so = new SerializedObject(session);
        var keys = so.FindProperty("payloads").GetArrayElementAtIndex(session.payloads.IndexOf(draft)).FindPropertyRelative("steps")
            .GetArrayElementAtIndex(index).FindPropertyRelative("groupKeys");
        int found = -1;
        for (int i = 0; i < keys.arraySize; i++) if (keys.GetArrayElementAtIndex(i).stringValue == key) found = i;
        if (found >= 0) keys.DeleteArrayElementAtIndex(found);
        else { keys.arraySize++; keys.GetArrayElementAtIndex(keys.arraySize - 1).stringValue = key; }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    void DrawRepairMarkers(SkillHitboxAuthoringSession session)
    {
        if (!showMarkers) return;
        var draft = Selected(session); if (draft == null || draft.source == null) return;
        GUILayout.Space(10); GUILayout.Label("REPAIR SHARED MARKERS", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Edits also affect payloads sharing these event names.", MessageType.Info);
        foreach (var marker in session.markers.Where(m => m.name == draft.source.HitboxStartEventName || m.name == draft.source.HitboxEndEventName).OrderBy(m => m.time).ToArray())
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(marker.name.ToString(), GUILayout.Width(90));
                float value = EditorGUILayout.DelayedFloatField(marker.time);
                if (value != marker.time) { session.MoveMarker(marker.id, value); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Delete", GUILayout.Width(55))) { session.RemoveMarker(marker.id); GUIUtility.ExitGUI(); }
            }
    }
}
#endif
