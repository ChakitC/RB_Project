#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    internal const float HitboxParryTrackHeight = 64f;
    [SerializeField] bool hitboxParryExpanded = true;
    string hitboxParryHitId;
    readonly Dictionary<string, Rect> hitboxParryRects = new();

    int SelectedHitboxParryStep => hitboxPanel.Selected(hitboxSession)?.startIds.IndexOf(hitboxWorkspace.hitId) ?? -1;
    static string ParryHitLabel(DefensiveParryWindow window) => window.hitboxSteps?.Length > 0
        ? "Hit " + string.Join(", ", window.hitboxSteps.Select(step => (step + 1).ToString())) : "No Hits";

    void SyncHitboxParrySelection()
    {
        if (parrySession == null || hitboxParryHitId == hitboxWorkspace.hitId) return;
        hitboxParryHitId = hitboxWorkspace.hitId;
        int step = SelectedHitboxParryStep;
        int index = parrySession.windows.FindIndex(w => w.hitboxSteps?.Contains(step) == true);
        if (index >= 0) parrySession.selectedWindow = index;
    }

    void SelectHitboxParry(int index)
    {
        parrySession.selectedWindow = index;
        hitboxParryExpanded = true;
        var draft = hitboxPanel.Selected(hitboxSession);
        var bindings = parrySession.windows[index].hitboxSteps ?? Array.Empty<int>();
        if (draft != null && !bindings.Contains(SelectedHitboxParryStep))
        {
            int step = bindings.Where(s => s >= 0 && s < draft.startIds.Count).DefaultIfEmpty(-1).First();
            if (step >= 0) hitboxPanel.SelectHit(hitboxSession, draft.startIds[step], false);
        }
        hitboxParryHitId = hitboxWorkspace.hitId;
        GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false;
        PausePreview(); Repaint();
    }

    void RememberHitboxParry(string key, Rect rect)
    {
        if (Event.current.type == EventType.Repaint)
            hitboxParryRects[key] = new Rect(GUIUtility.GUIToScreenPoint(rect.position), rect.size);
    }

    void DrawHitboxParryTrack(Rect area, IAnimationVfxTimelineSource source)
    {
        if (parrySession == null) return;
        var e = Event.current;
        if (e.type == EventType.Repaint) hitboxParryRects.Clear();
        var row = new Rect(area.x + 100, area.y, Mathf.Max(1, area.width - 112), area.height);
        EditorGUI.DrawRect(new Rect(area.x, area.yMax - 1, area.width, 1), new Color(.3f, .28f, .2f));
        GUI.Label(new Rect(area.x + 4, area.y + 22, 92, 20), parrySession.IsDirty ? "Parry *" : "Parry", EditorStyles.boldLabel);
        RememberHitboxParry("track", row);
        if (!GUI.enabled) EndParryDrag();
        if (!parrySession.IsEnabled)
        {
            GUI.Label(new Rect(row.x + 8, row.y + 22, row.width - 16, 20), "No Parry — add one from the Hit details.", EditorStyles.miniLabel);
            return;
        }
        int selectedStep = SelectedHitboxParryStep;
        float length = GetClip(source)?.length ?? 0;
        for (int i = 0; i < parrySession.WindowCount; i++)
        {
            var window = parrySession.windows[i];
            bool rangeHere = parrySession.MatchesPhase(i);
            bool impactHere = window.useImpactMarker && window.ImpactPhase == ParryPhase(source);
            if (!rangeHere && !impactHere) continue;
            bool related = window.hitboxSteps?.Contains(selectedStep) == true;
            bool chosen = parrySession.selectedWindow == i;
            Color gold = related ? new Color(1f, .76f, .23f) : new Color(.45f, .37f, .2f);
            float from = viewport.ToPixel(row, parrySession.StartAt(i)), to = viewport.ToPixel(row, parrySession.EndAt(i));
            var open = new Rect(from - 4, row.y + 24, 8, 25);
            var close = new Rect(to - 4, row.y + 24, 8, 25);
            var impact = new Rect(viewport.ToPixel(row, float.IsFinite(window.impactNormalized) ? window.impactNormalized : parrySession.EndAt(i)) - 5, row.y + 2, 10, 12);
            var body = Rect.MinMaxRect(Mathf.Clamp(from, row.x, row.xMax), row.y + 25, Mathf.Clamp(Mathf.Max(from, to), row.x, row.xMax), row.y + 48);
            bool Visible(Rect r) => r.center.x >= row.x && r.center.x <= row.xMax;
            bool Hit(Rect r) => Visible(r) && new Rect(r.x - 4, r.y, r.width + 8, r.height).Contains(e.mousePosition) && row.Contains(e.mousePosition);
            string title = $"P{i + 1} → {ParryHitLabel(window)}";
            if (rangeHere)
            {
                EditorGUI.DrawRect(body, related ? new Color(.52f, .37f, .1f) : new Color(.25f, .23f, .16f));
                if (chosen) EditorGUI.DrawRect(new Rect(body.x, body.y, body.width, 2), gold);
                if (Visible(open)) { EditorGUI.DrawRect(open, gold); EditorGUIUtility.AddCursorRect(open, MouseCursor.ResizeHorizontal); }
                if (Visible(close)) { EditorGUI.DrawRect(close, gold); EditorGUIUtility.AddCursorRect(close, MouseCursor.ResizeHorizontal); }
                GUI.Label(new Rect(body.x + 7, body.y + 2, Mathf.Max(0, body.width - 14), 18),
                    new GUIContent(title, $"{title}\nOpen {parrySession.StartAt(i) * length:0.###}s · Close {parrySession.EndAt(i) * length:0.###}s\n" +
                    (window.useImpactMarker ? "Impact uses the separate pink marker." : "Impact marker is off.")), EditorStyles.miniLabel);
                RememberHitboxParry($"open:{i}", open); RememberHitboxParry($"close:{i}", close); RememberHitboxParry($"body:{i}", body);
            }
            if (impactHere && Visible(impact))
            {
                var error = parrySession.ImpactValidationError(i);
                EditorGUI.DrawRect(impact, error != null ? Color.red : related ? new Color(1, .4f, .68f) : new Color(.5f, .3f, .4f));
                GUI.Label(new Rect(Mathf.Min(impact.xMax + 3, row.xMax - 92), row.y - 1, 92, 18),
                    new GUIContent($"P{i + 1} Impact", error ?? $"{window.ImpactPhase}: {window.impactNormalized * length:0.###}s"), EditorStyles.miniLabel);
                EditorGUIUtility.AddCursorRect(impact, MouseCursor.ResizeHorizontal);
                RememberHitboxParry($"impact:{i}", impact);
            }
            int control = GUIUtility.GetControlID("HitboxParry".GetHashCode(), FocusType.Passive);
            bool overImpact = impactHere && Hit(impact), overOpen = rangeHere && Hit(open), overClose = rangeHere && Hit(close);
            if (GUI.enabled && e.type == EventType.MouseDown && e.button == 0 && (overImpact || overOpen || overClose || (rangeHere && body.Contains(e.mousePosition))))
            {
                SelectHitboxParry(i);
                if (overImpact || overOpen || overClose)
                {
                    parryDragImpact = overImpact;
                    parryDragEnd = overClose && (!overOpen || e.mousePosition.x >= open.center.x);
                    parryMouseDown = e.mousePosition; parryDidDrag = false;
                    parryDragControl = control; GUIUtility.hotControl = control;
                    Undo.IncrementCurrentGroup(); parryUndoGroup = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Drag Parry Window");
                }
                else ScrubTo(viewport.ToTime(row, e.mousePosition.x));
                e.Use();
            }
            if (i == parrySession.selectedWindow && parryDragControl != 0 && GUIUtility.hotControl == parryDragControl)
            {
                if (e.type == EventType.MouseDrag)
                {
                    parryDidDrag |= (e.mousePosition - parryMouseDown).sqrMagnitude > 16;
                    if (parryDidDrag)
                    {
                        float value = SnapTime(source, viewport.ToTime(row, e.mousePosition.x));
                        SetHitboxParryTime(i, parryDragImpact ? 2 : parryDragEnd ? 1 : 0, value);
                        ScrubTo(parryDragImpact ? window.impactNormalized : parryDragEnd ? parrySession.EndAt(i) : parrySession.StartAt(i));
                    }
                    e.Use();
                }
                if (e.rawType == EventType.MouseUp) { EndParryDrag(); e.Use(); }
            }
        }
        // Consume the Parry lane's context click before the Hitbox adapter offers Add Hit.
        if (GUI.enabled && e.type == EventType.ContextClick && area.Contains(e.mousePosition))
        {
            var menu = new GenericMenu(); AddParryContextItems(menu, source, viewport.ToTime(row, e.mousePosition.x), false);
            menu.ShowAsContext(); e.Use();
        }
    }

    void SetHitboxParryTime(int index, int handle, float value)
    {
        if (!float.IsFinite(value)) return;
        var window = parrySession.windows[index];
        if (handle == 2)
            parrySession.SetImpact(index, true, Mathf.Clamp(value, parrySession.ImpactMinimum(index), parrySession.ImpactLimit(index)));
        else
        {
            value = Mathf.Clamp01(value);
            float from = parrySession.StartAt(index), to = parrySession.EndAt(index);
            if (handle == 0) from = Mathf.Min(value, to);
            else to = Mathf.Max(from, window.useImpactMarker && window.ImpactPhase == window.phase ? Mathf.Min(value, window.impactNormalized) : value);
            parrySession.SetRange(index, from, to);
        }
        PausePreview(); UpdateAuthoringDirtyState(); Repaint();
    }

    void DrawHitboxParryTime(string label, int index, int handle, SkillAnimationPhase phase, float value)
    {
        var source = timelineDraft?.Source(ParryEntry(phase)) ?? GetSource();
        var clip = GetClip(source);
        float length = clip != null ? clip.length : 0;
        using (new EditorGUI.DisabledScope(length <= 0))
        {
            EditorGUI.BeginChangeCheck();
            float seconds = EditorGUILayout.DelayedFloatField(label + " (s)", value * length);
            RememberHitboxParry(label + ":seconds", GUILayoutUtility.GetLastRect());
            if (EditorGUI.EndChangeCheck() && length > 0) SetHitboxParryTime(index, handle, SnapTime(source, seconds / length));
        }
        using (new EditorGUI.DisabledScope(!AnimationTimelineViewport.HasFrames(clip)))
        {
            EditorGUI.BeginChangeCheck();
            int frame = EditorGUILayout.DelayedIntField(label + " frame", clip != null ? Mathf.RoundToInt(value * length * clip.frameRate) : 0);
            RememberHitboxParry(label + ":frame", GUILayoutUtility.GetLastRect());
            if (EditorGUI.EndChangeCheck() && AnimationTimelineViewport.HasFrames(clip)) SetHitboxParryTime(index, handle, frame / (length * clip.frameRate));
        }
    }

    void DrawHitboxParryDetails()
    {
        if (parrySession == null) return;
        hitboxParryExpanded = EditorGUILayout.Foldout(hitboxParryExpanded, "PARRY", true, EditorStyles.foldoutHeader);
        if (!hitboxParryExpanded) return;
        int step = SelectedHitboxParryStep;
        int bound = parrySession.windows.FindIndex(w => w.hitboxSteps?.Contains(step) == true);
        if (!parrySession.IsEnabled)
        {
            EditorGUILayout.HelpBox("Parry is disabled for this Skill.", MessageType.Info);
            if (GUILayout.Button("Enable Parry")) { parrySession.AddParry(); UpdateAuthoringDirtyState(); GUIUtility.ExitGUI(); }
            return;
        }
        if (step >= 0 && bound < 0)
        {
            GUILayout.Label($"Hit {step + 1} has no Parry window.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(!TryHitboxParryPlacement(out _, out _)))
                if (GUILayout.Button("+ Parry for this Hit")) { AddHitboxParry(); GUIUtility.ExitGUI(); }
        }
        int index = Mathf.Clamp(parrySession.selectedWindow, 0, parrySession.WindowCount - 1);
        int next = EditorGUILayout.Popup("Window", index, parrySession.windows.Select((w, i) => $"P{i + 1} → {ParryHitLabel(w)}").ToArray());
        if (next != index) { SelectHitboxParry(next); GUIUtility.ExitGUI(); }
        var window = parrySession.windows[index];
        bool rush = parrySession.skill.UsesTargetRush;
        if (rush) EditorGUILayout.LabelField("Open / Close phase", window.phase.ToString());
        DrawHitboxParryTime("Open", index, 0, window.phase, parrySession.StartAt(index));
        DrawHitboxParryTime("Close", index, 1, window.phase, parrySession.EndAt(index));
        if (parrySession.mode == DefensiveParryMode.TimedApproach || parrySession.mode == DefensiveParryMode.Cooperative)
        {
            bool impact = EditorGUILayout.Toggle("Impact marker", window.useImpactMarker);
            if (impact != window.useImpactMarker)
            {
                float time = float.IsFinite(window.impactNormalized) ? window.impactNormalized : parrySession.ImpactMinimum(index);
                parrySession.SetImpact(index, impact, Mathf.Clamp(time, parrySession.ImpactMinimum(index), parrySession.ImpactLimit(index)));
                UpdateAuthoringDirtyState(); GUIUtility.ExitGUI();
            }
            if (impact)
            {
                if (rush)
                {
                    var phases = Enum.GetValues(typeof(SkillAnimationPhase)).Cast<SkillAnimationPhase>()
                        .Where(phase => parrySession.CanSetImpactPhase(index, phase)).ToArray();
                    EditorGUI.BeginChangeCheck();
                    int phase = EditorGUILayout.Popup("Impact phase", Mathf.Max(0, Array.IndexOf(phases, window.ImpactPhase)), phases.Select(p => p.ToString()).ToArray());
                    if (EditorGUI.EndChangeCheck())
                    {
                        parrySession.SetImpactLocation(index, phases[phase], window.impactNormalized);
                        UpdateAuthoringDirtyState(); GUIUtility.ExitGUI();
                    }
                }
                DrawHitboxParryTime("Impact", index, 2, window.ImpactPhase, window.impactNormalized);
            }
            else GUILayout.Label("Impact marker is off — approach uses its duration.", EditorStyles.wordWrappedMiniLabel);
        }
        else GUILayout.Label("Contact mode — no timed Impact marker.", EditorStyles.wordWrappedMiniLabel);
        GUILayout.Label("Bound Hits: " + ParryHitLabel(window), EditorStyles.wordWrappedMiniLabel);
        if (GUILayout.Button("Edit Hit bindings...")) ShowHitboxParryBindings(index);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Parry settings..."))
            {
                var source = timelineDraft?.Source(ParryEntry(window.phase)) ?? GetSource();
                var menu = new GenericMenu();
                var previousPhase = parrySession.activePhase;
                parrySession.activePhase = window.phase;
                try { AddParryContextItems(menu, source, parrySession.StartAt(index), false); }
                finally { parrySession.activePhase = previousPhase; }
                menu.ShowAsContext();
            }
            if (GUILayout.Button("Remove Window"))
            {
                if (parrySession.WindowCount == 1) parrySession.DisableParry(); else parrySession.RemoveWindow(index);
                UpdateAuthoringDirtyState(); GUIUtility.ExitGUI();
            }
        }
        GUILayout.Label("Parry timing and Hit timing are edited independently.", EditorStyles.wordWrappedMiniLabel);
        if (parrySession.ValidationError != null) EditorGUILayout.HelpBox(parrySession.ValidationError, MessageType.Warning);
    }

    void ShowHitboxParryBindings(int index)
    {
        var session = parrySession;
        var window = session.windows[index];
        var menu = new GenericMenu();
        int count = hitboxSession.payloads.Select(p => p.steps.Count).DefaultIfEmpty(0).Max();
        var indices = Enumerable.Range(0, count).Concat(window.hitboxSteps ?? Array.Empty<int>()).Distinct().OrderBy(i => i);
        foreach (int step in indices)
        {
            bool bound = window.hitboxSteps?.Contains(step) == true;
            int owner = session.windows.FindIndex(w => w != window && w.hitboxSteps?.Contains(step) == true);
            string label = $"Hit {step + 1}" + (step >= count ? " (missing)" : owner >= 0 ? $" (bound to P{owner + 1})" : "");
            if (owner >= 0) menu.AddDisabledItem(new GUIContent(label), bound);
            else menu.AddItem(new GUIContent(label), bound, () =>
            {
                if (session == null || session != parrySession || !session.windows.Contains(window)) return;
                Undo.RecordObject(session, "Edit Parry Hit Bindings");
                var steps = (window.hitboxSteps ?? Array.Empty<int>()).ToList();
                if (!steps.Remove(step)) steps.Add(step);
                window.hitboxSteps = steps.OrderBy(s => s).ToArray();
                UpdateAuthoringDirtyState(); Repaint();
            });
        }
        menu.AddSeparator(""); menu.AddDisabledItem(new GUIContent("Hit numbers apply to all Hitbox payloads."));
        menu.ShowAsContext();
    }

    bool TryHitboxParryPlacement(out float from, out float to)
    {
        from = to = 0;
        var draft = hitboxPanel.Selected(hitboxSession);
        var hit = draft != null ? hitboxSession.Windows(draft).Find(w => w.Start.id == hitboxWorkspace.hitId) : default;
        if (hit.Start == null || parrySession == null) return false;
        var clip = hitboxSession.skill.skillClip?.Clip;
        float frame = AnimationTimelineViewport.HasFrames(clip) ? 1f / (clip.length * clip.frameRate) : .001f;
        float duration = Mathf.Max(frame, clip != null && clip.length > 0 ? .2f / clip.length : .1f);
        float lower = 0, best = float.PositiveInfinity;
        var ranges = Enumerable.Range(0, parrySession.WindowCount).Where(i => parrySession.windows[i].phase == SkillAnimationPhase.Hit).ToList();
        foreach (int index in ranges.Concat(new[] { -1 }))
        {
            float upper = index < 0 ? 1 : parrySession.StartAt(index) - frame;
            float end = Mathf.Clamp(hit.Start.time, lower + frame, upper);
            float start = Mathf.Max(lower, end - duration);
            start = AnimationTimelineViewport.Snap(start, clip, viewport.snap);
            end = AnimationTimelineViewport.Snap(end, clip, viewport.snap);
            if (start >= lower - .00001f && end <= upper + .00001f && end - start >= frame * .99f && Mathf.Abs(end - hit.Start.time) < best)
            { from = start; to = end; best = Mathf.Abs(end - hit.Start.time); }
            if (index >= 0)
            {
                var w = parrySession.windows[index];
                lower = Mathf.Max(parrySession.EndAt(index), w.useImpactMarker && w.ImpactPhase == w.phase ? w.impactNormalized : 0) + frame;
            }
        }
        return float.IsFinite(best);
    }

    void AddHitboxParry()
    {
        int step = SelectedHitboxParryStep;
        if (step < 0 || parrySession.windows.Any(w => w.hitboxSteps?.Contains(step) == true) || !TryHitboxParryPlacement(out float from, out float to)) return;
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
        parrySession.activePhase = SkillAnimationPhase.Hit;
        parrySession.AddWindow(from);
        int index = parrySession.selectedWindow;
        parrySession.SetRange(index, from, to);
        parrySession.windows[index].hitboxSteps = new[] { step };
        Undo.CollapseUndoOperations(group);
        SelectHitboxParry(index); UpdateAuthoringDirtyState();
    }
}
#endif
