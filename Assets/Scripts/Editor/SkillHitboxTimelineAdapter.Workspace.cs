#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    internal SkillHitboxWorkspaceState Workspace = new();
    public Action<float> PreviewTime;
    internal Action CreateFirstHitbox;
    internal readonly Dictionary<string, Rect> WorkspaceRects = new();
    bool browserFocused;
    GUIStyle hitRowStyle;

    internal void CaptureWorkspace(SkillHitboxAuthoringSession session)
    {
        Workspace.payloadIndex = PayloadIndex; Workspace.groupIndex = GroupIndex; Workspace.shapeIndex = ShapeIndex;
        Workspace.hitId = selectedWindow; Workspace.solo = HideOthers; Workspace.editMode = SceneHandles.Mode;
        var groups = Selected(session)?.hitboxLayout.Groups;
        Workspace.groupKey = groups != null && GroupIndex >= 0 && GroupIndex < groups.Count ? groups[GroupIndex]?.GroupKey : null;
    }
    internal void RestoreWorkspace(SkillHitboxAuthoringSession session)
    {
        PayloadIndex = Workspace.payloadIndex; GroupIndex = Workspace.groupIndex; ShapeIndex = Workspace.shapeIndex;
        selectedWindow = Workspace.hitId; HideOthers = Workspace.solo; SceneHandles.Mode = Workspace.editMode;
        var draft = Selected(session);
        if (draft == null) { GroupIndex = ShapeIndex = -1; return; }
        int group = draft.hitboxLayout.Groups.ToList().FindIndex(g => g != null && g.GroupKey == Workspace.groupKey);
        if (group >= 0) GroupIndex = group;
        NormalizeWorkspace(session);
    }
    internal void NormalizeWorkspace(SkillHitboxAuthoringSession session)
    {
        PayloadIndex = session.payloads.Count == 0 ? -1 : Mathf.Clamp(PayloadIndex, 0, session.payloads.Count - 1);
        var draft = Selected(session); if (draft == null) { selectedWindow = null; GroupIndex = ShapeIndex = -1; return; }
        var windows = session.Windows(draft);
        if ((selectedWindow != null || windows.Count > 0) && !windows.Any(w => w.Start.id == selectedWindow))
            SelectHit(session, windows.FirstOrDefault().Start?.id, false);
        GroupIndex = draft.hitboxLayout.Groups.Count == 0 ? -1 : Mathf.Clamp(GroupIndex, -1, draft.hitboxLayout.Groups.Count - 1);
        var group = GroupIndex >= 0 ? draft.hitboxLayout.Groups[GroupIndex] : null;
        ShapeIndex = group == null || group.Shapes.Count == 0 ? -1 : Mathf.Clamp(ShapeIndex, 0, group.Shapes.Count - 1);
    }
    internal void SelectHit(SkillHitboxAuthoringSession session, string id, bool seek)
    {
        selectedWindow = id;
        var draft = Selected(session); var step = draft != null ? StepFor(draft, id) : null;
        if (draft != null)
        {
            bool usesCurrent = GroupIndex >= 0 && GroupIndex < draft.hitboxLayout.Groups.Count &&
                draft.hitboxLayout.Groups[GroupIndex] is { } group && step?.GroupKeys.Any(k => SameKey(k, group.GroupKey)) == true;
            if (!usesCurrent)
            {
                GroupIndex = draft.hitboxLayout.Groups.ToList().FindIndex(g => g != null && step?.GroupKeys.Any(k => SameKey(k, g.GroupKey)) == true);
                ShapeIndex = GroupIndex >= 0 && draft.hitboxLayout.Groups[GroupIndex].Shapes.Count > 0 ? 0 : -1;
            }
            var window = session.Windows(draft).Find(w => w.Start.id == id);
            if (seek && window.Start != null) PreviewTime?.Invoke((window.Start.time + window.End.time) * .5f);
        }
        CaptureWorkspace(session); Repaint?.Invoke(); SceneView.RepaintAll();
    }
    static bool SameKey(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    void Remember(string key)
    {
        if (Event.current.type != EventType.Repaint) return;
        var rect = GUILayoutUtility.GetLastRect();
        WorkspaceRects[key] = new Rect(GUIUtility.GUIToScreenPoint(rect.position), rect.size);
    }
    internal void DrawHitBrowser(SkillHitboxAuthoringSession session)
    {
        NormalizeWorkspace(session);
        GUILayout.Label("HITS", EditorStyles.boldLabel);
        if (session.payloads.Count == 0)
        {
            EditorGUILayout.HelpBox("This attack has no Hitbox yet. Create its first Hit, group and shape at the playhead.", MessageType.Info);
            if (session.skill?.payload != null)
                EditorGUILayout.HelpBox("Adds Hitbox execution alongside the existing payload in a Composite. Existing execution is preserved.", MessageType.Info);
            using (new EditorGUI.DisabledScope(CreateFirstHitbox == null || session.skill?.skillClip?.Clip == null))
                if (GUILayout.Button("+ Create First Hitbox")) { CreateFirstHitbox?.Invoke(); GUIUtility.ExitGUI(); }
            Remember("createFirstHitbox");
            return;
        }
        float labelWidth = EditorGUIUtility.labelWidth; EditorGUIUtility.labelWidth = 48;
        int next = EditorGUILayout.Popup("Hitbox", Mathf.Max(0, PayloadIndex), session.payloads.Select(p => p.source != null ? p.source.name : "Missing payload").ToArray());
        EditorGUIUtility.labelWidth = labelWidth;
        if (next != PayloadIndex)
        { EndTimelineDrag(); PayloadIndex = next; GroupIndex = ShapeIndex = -1; SelectHit(session, selectedWindow, false); }
        var draft = Selected(session);
        if (draft?.source == null) { EditorGUILayout.HelpBox("Hitbox payload is missing. Revert All to reload the source.", MessageType.Error); return; }
        Workspace.browserScroll = EditorGUILayout.BeginScrollView(Workspace.browserScroll);
        DrawUnpairedMarkers(session, draft);
        // miniButton has a fixed single-line height, including when GUILayout.Height
        // reserves more space. Clear it so both the background and label use the row.
        hitRowStyle ??= new GUIStyle(EditorStyles.miniButton)
        {
            fixedHeight = 0, alignment = TextAnchor.MiddleLeft,
            clipping = TextClipping.Clip, padding = new RectOffset(6, 6, 3, 3)
        };
        var windows = session.Windows(draft);
        for (int i = 0; i < windows.Count; i++)
        {
            var hit = windows[i]; var step = StepFor(draft, hit.Start.id);
            float seconds = session.skill.skillClip?.Clip != null ? session.skill.skillClip.Clip.length : 0;
            int groupCount = step?.GroupKeys.Count ?? 0;
            string label = $"Hit {i + 1}   {hit.Start.time * seconds:0.###}–{hit.End.time * seconds:0.###}s\n{groupCount} {(groupCount == 1 ? "group" : "groups")}";
            EditorGUI.BeginChangeCheck();
            GUILayout.Toggle(selectedWindow == hit.Start.id, new GUIContent(label, label), hitRowStyle, GUILayout.MinWidth(0), GUILayout.Height(38));
            if (EditorGUI.EndChangeCheck()) SelectWindow(session, hit.Start.id);
            Remember("hit:" + hit.Start.id);
            if (selectedWindow != hit.Start.id) continue;
            if (step == null || step.GroupKeys.Count == 0) EditorGUILayout.HelpBox("Assign a group in Hit details.", MessageType.Info);
            foreach (var key in step?.GroupKeys ?? Array.Empty<string>())
            {
                int groupIndex = draft.hitboxLayout.Groups.ToList().FindIndex(g => g != null && SameKey(g.GroupKey, key));
                if (groupIndex < 0) { GUILayout.Label("Missing group: " + key, EditorStyles.miniLabel); continue; }
                DrawWorkspaceGroup(session, draft, groupIndex, hit.Start.id);
            }
        }
        if (windows.Count == 0) EditorGUILayout.HelpBox("Use + Hit above the timeline to add a hit at the playhead.", MessageType.Info);
        Workspace.unusedExpanded = EditorGUILayout.Foldout(Workspace.unusedExpanded, "Unused Groups", true);
        if (Workspace.unusedExpanded)
            for (int g = 0; g < draft.hitboxLayout.Groups.Count; g++)
                if (draft.hitboxLayout.Groups[g] is { } group && !draft.steps.Any(s => s.GroupKeys.Any(k => SameKey(k, group.GroupKey))))
                    DrawWorkspaceGroup(session, draft, g, null);
        EditorGUILayout.EndScrollView();
        if (HandleHitDelete(session, Event.current, browserFocused && GUI.enabled, EditorGUIUtility.editingTextField)) GUIUtility.ExitGUI();
        CaptureWorkspace(session);
    }

    void DrawUnpairedMarkers(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft)
    {
        var unpaired = session.UnpairedMarkers(draft);
        if (unpaired.Count == 0) return;
        EditorGUILayout.HelpBox($"{unpaired.Count} unpaired marker(s) are not drawn as Hit bars and block Save. Select a marker to seek; delete unwanted markers or edit them under Advanced > Repair markers. Shared payloads are affected.", MessageType.Error);
        var clip = session.skill.skillClip?.Clip;
        foreach (var marker in unpaired)
        {
            float seconds = marker.time * (clip != null ? clip.length : 0);
            string label = clip != null ? $"{marker.name} · {seconds:0.###}s (frame {seconds * clip.frameRate:0.##})" : $"{marker.name} · normalized {marker.time:0.###}";
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent(label, label), EditorStyles.miniButton, GUILayout.MinWidth(0)))
                { PreviewTime?.Invoke(marker.time); Repaint?.Invoke(); }
                if (GUILayout.Button("Delete", GUILayout.Width(48)))
                {
                    Undo.IncrementCurrentGroup(); session.RemoveMarker(marker.id);
                    Repaint?.Invoke(); SceneView.RepaintAll(); GUIUtility.ExitGUI();
                }
            }
        }
    }
    internal void SetBrowserFocus(Rect bounds)
    {
        if (Event.current.rawType == EventType.MouseDown)
        {
            browserFocused = bounds.Contains(Event.current.mousePosition);
            if (browserFocused) { GUI.FocusControl(null); EditorGUIUtility.editingTextField = false; }
        }
    }
    void DrawWorkspaceGroup(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, int index, string hitId)
    {
        var group = draft.hitboxLayout.Groups[index];
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(8);
            if (GUILayout.Toggle(GroupIndex == index, new GUIContent(group.GroupKey, group.GroupKey), EditorStyles.miniButton, GUILayout.MinWidth(0)))
            { if (GroupIndex != index) { GroupIndex = index; ShapeIndex = group.Shapes.Count > 0 ? 0 : -1; } }
            if (GUILayout.Button("…", GUILayout.Width(24))) ShowGroupMenu(session, draft, index, hitId);
        }
        if (GroupIndex != index) return;
        for (int s = 0; s < group.Shapes.Count; s++)
        {
            var shape = group.Shapes[s]; if (shape == null) continue;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(20);
                if (GUILayout.Toggle(ShapeIndex == s, new GUIContent(shape.ShapeName, shape.Type + " · " + shape.ShapeName), EditorStyles.miniButton, GUILayout.MinWidth(0))) ShapeIndex = s;
            }
        }
    }
    internal void CreateGroupForHit(SkillHitboxAuthoringSession session, SkillHitboxLayoutData.HitBoxType type)
    {
        var draft = Selected(session); if (draft == null || StepFor(draft, selectedWindow) == null) return;
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup(); session.Record("Create Hitbox Group for Hit");
        var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = UniqueKey(draft) };
        group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { Type = type });
        var groups = draft.hitboxLayout.Groups.ToList(); groups.Add(group); draft.hitboxLayout.ReplaceGroups(groups);
        GroupIndex = groups.Count - 1; ShapeIndex = 0;
        ToggleWindowGroup(session, draft, selectedWindow, group.GroupKey);
        Undo.CollapseUndoOperations(undo); CaptureWorkspace(session); Repaint?.Invoke(); SceneView.RepaintAll();
    }
    void ShowCreateGroup(SkillHitboxAuthoringSession session)
    {
        var menu = new GenericMenu();
        foreach (SkillHitboxLayoutData.HitBoxType type in Enum.GetValues(typeof(SkillHitboxLayoutData.HitBoxType)))
        { var captured = type; menu.AddItem(new GUIContent(type.ToString()), false, () => CreateGroupForHit(session, captured)); }
        menu.ShowAsContext();
    }
    internal int[] GroupUsers(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string key) =>
        session.Windows(draft).Select((w, i) => new { w, i }).Where(x => StepFor(draft, x.w.Start.id)?.GroupKeys.Any(k => SameKey(k, key)) == true).Select(x => x.i + 1).ToArray();
    internal void MakeGroupUnique(SkillHitboxAuthoringSession session)
    {
        var draft = Selected(session);
        if (draft == null || GroupIndex < 0 || GroupIndex >= draft.hitboxLayout.Groups.Count) return;
        var original = draft.hitboxLayout.Groups[GroupIndex]; var step = StepFor(draft, selectedWindow);
        if (original == null || step?.GroupKeys.Any(k => SameKey(k, original.GroupKey)) != true || GroupUsers(session, draft, original.GroupKey).Length < 2) return;
        Undo.IncrementCurrentGroup(); session.Record("Make Hitbox Group Unique");
        var copy = JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(JsonUtility.ToJson(original)); copy.GroupKey = UniqueKey(draft);
        var groups = draft.hitboxLayout.Groups.ToList(); groups.Add(copy); draft.hitboxLayout.ReplaceGroups(groups);
        using var so = new SerializedObject(session);
        var keys = SerializedStep(so, session, draft, selectedWindow).FindPropertyRelative("groupKeys");
        for (int i = 0; i < keys.arraySize; i++) if (SameKey(keys.GetArrayElementAtIndex(i).stringValue, original.GroupKey)) keys.GetArrayElementAtIndex(i).stringValue = copy.GroupKey;
        so.ApplyModifiedPropertiesWithoutUndo(); GroupIndex = groups.Count - 1;
        CaptureWorkspace(session); Repaint?.Invoke(); SceneView.RepaintAll();
    }
}
#endif
