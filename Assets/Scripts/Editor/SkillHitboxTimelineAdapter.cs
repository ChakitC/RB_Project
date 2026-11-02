#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    public int PayloadIndex, GroupIndex, ShapeIndex;
    public bool HideOthers;
    Vector2 browserScroll, inspectorScroll;
    bool colliderDetails;
    public readonly SkillHitboxSceneHandles SceneHandles = new();
    public Action Repaint;
    public Func<GameObject> RuntimeCharacter;
    public Action<GameObject> RuntimeCharacterSelected;
    readonly List<(Matrix4x4 basis, SkillHitboxLayoutData.HitBoxShapeData shape, int priority)> sceneOutlines = new();
    readonly HashSet<string> activeSceneGroups = new(StringComparer.OrdinalIgnoreCase);

    public SkillHitboxAuthoringSession.PayloadDraft Selected(SkillHitboxAuthoringSession session) =>
        session.payloads.Count == 0 ? null : session.payloads[Mathf.Clamp(PayloadIndex, 0, session.payloads.Count - 1)];

    public void DrawPanel(SkillHitboxAuthoringSession session, SetAnimationVfxData target) => DrawPanel(session, target, 300);

    public void DrawPanel(SkillHitboxAuthoringSession session, SetAnimationVfxData target, float height)
    {
        float width = EditorGUIUtility.currentViewWidth;
        float browserWidth = Mathf.Clamp(width * .25f, 220, 300);
        using (new EditorGUILayout.HorizontalScope(GUILayout.Height(height)))
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(browserWidth), GUILayout.Height(height)))
                DrawBrowser(session, height);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Height(height)))
            {
                float previousLabel = EditorGUIUtility.labelWidth;
                bool previousWide = EditorGUIUtility.wideMode;
                try
                {
                    EditorGUIUtility.labelWidth = 105;
                    EditorGUIUtility.wideMode = true;
                    DrawSelectionInspector(session, target, width - browserWidth - 25, height);
                }
                finally { EditorGUIUtility.labelWidth = previousLabel; EditorGUIUtility.wideMode = previousWide; }
            }
        }
    }

    void DrawBrowser(SkillHitboxAuthoringSession session, float height)
    {
        DrawHitBrowser(session);
    }

    void AddGroup(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft)
    {
        session.Record("Add Hitbox Group");
        var groups = draft.hitboxLayout.Groups.ToList();
        var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = UniqueKey(draft) };
        group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData()); groups.Add(group);
        draft.hitboxLayout.ReplaceGroups(groups); GroupIndex = groups.Count - 1; ShapeIndex = 0;
        GUIUtility.ExitGUI();
    }

    void AddShape(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft)
    {
        var group = draft.hitboxLayout.Groups[GroupIndex]; if (group == null) return;
        session.Record("Add Hitbox Shape"); group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData());
        ShapeIndex = group.Shapes.Count - 1; GUIUtility.ExitGUI();
    }

    void ShowGroupMenu(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, int index, string hitId)
        => CreateGroupMenu(session, draft, index, hitId).ShowAsContext();

    internal GenericMenu CreateGroupMenu(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, int index, string hitId)
    {
        var menu = new GenericMenu();
        if (session == null || !session.payloads.Contains(draft) || index < 0 || index >= draft.hitboxLayout.Groups.Count ||
            draft.hitboxLayout.Groups[index] == null) return menu;
        // Capture the clicked row's identities, not mutable selection or list indices.
        string key = draft.hitboxLayout.Groups[index].GroupKey;
        menu.AddItem(new GUIContent("Copy Group"), false, () => CopyGroup(session, draft, key));
        if (hitId != null) AddPasteGroupItem(menu, session, draft, hitId);
        menu.AddSeparator("");
        menu.AddItem(new GUIContent("Duplicate Group"), false, () =>
        {
            if (session == null || !session.payloads.Contains(draft)) return;
            var original = draft.hitboxLayout.Groups.FirstOrDefault(g => g != null && SameKey(g.GroupKey, key));
            if (original == null) return;
            session.Record("Duplicate Hitbox Group");
            var copy = JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(JsonUtility.ToJson(original));
            copy.GroupKey = UniqueKey(draft); var list = draft.hitboxLayout.Groups.ToList(); list.Add(copy);
            draft.hitboxLayout.ReplaceGroups(list); GroupIndex = list.Count - 1; ShapeIndex = 0; Repaint?.Invoke();
        });
        if (hitId != null)
        {
            if (StepFor(draft, hitId)?.GroupKeys.Any(k => SameKey(k, key)) == true)
                menu.AddItem(new GUIContent("Remove Group from This Hit"), false, () => RemoveGroupFromHit(session, draft, hitId, key));
        }
        else if (!draft.steps.Any(s => s != null && s.GroupKeys.Any(k => SameKey(k, key))))
            menu.AddItem(new GUIContent("Delete Unused Group"), false, () => DeleteUnusedGroup(session, draft, key));
        return menu;
    }

    void RemoveGroupFromHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string hitId, string key)
    {
        if (session == null || !session.payloads.Contains(draft) ||
            StepFor(draft, hitId)?.GroupKeys.Any(k => SameKey(k, key)) != true) return;
        Undo.IncrementCurrentGroup(); session.Record("Remove Group from Hit");
        using var so = new SerializedObject(session);
        var keys = SerializedStep(so, session, draft, hitId).FindPropertyRelative("groupKeys");
        for (int i = keys.arraySize - 1; i >= 0; i--)
            if (SameKey(keys.GetArrayElementAtIndex(i).stringValue, key)) keys.DeleteArrayElementAtIndex(i);
        PayloadIndex = session.payloads.IndexOf(draft);
        so.ApplyModifiedPropertiesWithoutUndo();
        // Keep the geometry, even after its last assignment is removed. It can be
        // reused from Add Existing Group or explicitly deleted under Unused Groups.
        SelectHit(session, hitId, false);
    }

    void DeleteUnusedGroup(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string key)
    {
        if (session == null || !session.payloads.Contains(draft) ||
            draft.steps.Any(s => s != null && s.GroupKeys.Any(k => SameKey(k, key)))) return;
        var groups = draft.hitboxLayout.Groups.ToList();
        int index = groups.FindIndex(g => g != null && SameKey(g.GroupKey, key));
        if (index < 0) return;
        Undo.IncrementCurrentGroup(); session.Record("Delete Unused Hitbox Group");
        groups.RemoveAt(index); draft.hitboxLayout.ReplaceGroups(groups);
        PayloadIndex = session.payloads.IndexOf(draft); GroupIndex = ShapeIndex = -1;
        SelectHit(session, selectedWindow, false);
    }

    void DrawSelectionInspector(SkillHitboxAuthoringSession session, SetAnimationVfxData target, float width, float height)
    {
        DrawWorkspaceDetails(session, target, width);
    }

    internal static bool TryBoneDropPath(Transform root, UnityEngine.Object[] references, out string path)
    {
        path = null;
        if (root == null || references == null || references.Length != 1) return false;
        var bone = references[0] is GameObject go ? go.transform : references[0] as Transform;
        if (bone == null || (bone != root && !bone.IsChildOf(root))) return false;
        string candidate = AnimationUtility.CalculateTransformPath(bone, root);
        // Serialized runtime paths must resolve to the exact dropped bone, even with duplicate names.
        if ((string.IsNullOrEmpty(candidate) ? root : root.Find(candidate)) != bone) return false;
        path = candidate; return true;
    }

    internal static bool AssignDroppedBone(SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group, UnityEngine.Object[] references,
        GameObject runtimeCharacter = null)
    {
        if (session == null || group == null) return false;
        if (runtimeCharacter == null && AssignTimelineBone(session, target, draft, group, references)) return true;
        var character = SkillHitboxRuntimeAnchorValidation.PreferredCharacter(session != null ? session.skill : null, target, runtimeCharacter);
        var space = group.Anchor;
        if (!TryRuntimeBonePath(character, space, references, out _) && space == SkillHitboxLayoutData.AnchorSpace.CasterRoot)
            space = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot;
        return AssignRuntimeBone(session, target, draft, group, character, space, references);
    }

    internal static bool TryRuntimeBonePath(CharacteContext character, SkillHitboxLayoutData.AnchorSpace space,
        UnityEngine.Object[] references, out string path)
    {
        path = null;
        return SkillHitboxRuntimeAnchorValidation.TryGetRoot(character, space, out var root, out _) &&
            TryBoneDropPath(root, references, out path) && SkillHitboxRuntimeAnchorValidation.TryResolve(character,
                new SkillHitboxLayoutData.HitBoxGroupData { Anchor = space, AnchorPath = path }, out _);
    }

    internal static bool AssignRuntimeBone(SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group,
        CharacteContext character, SkillHitboxLayoutData.AnchorSpace space, UnityEngine.Object[] references)
    {
        if (session == null || !session.payloads.Contains(draft) || !draft.hitboxLayout.Groups.Contains(group) ||
            group.Anchor == SkillHitboxLayoutData.AnchorSpace.Payload ||
            !TryRuntimeBonePath(character, space, references, out string path)) return false;
        if (path != group.AnchorPath || group.Anchor != space)
        {
            Undo.IncrementCurrentGroup();
            ChangeAnchor(session, target, draft, group, space, path);
        }
        return true;
    }

    internal static bool AssignTimelineBone(SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group, UnityEngine.Object[] references)
    {
        if (session == null || draft == null || group == null || !session.payloads.Contains(draft) ||
            !draft.hitboxLayout.Groups.Contains(group) || group.Anchor == SkillHitboxLayoutData.AnchorSpace.Payload ||
            !TryBoneDropPath(SkillHitboxSceneHandles.AnchorRoot(target, SkillHitboxLayoutData.AnchorSpace.AnimatorRoot), references, out var path)) return false;
        if (group.Anchor != SkillHitboxLayoutData.AnchorSpace.AnimatorRoot || group.AnchorPath != path)
        {
            Undo.IncrementCurrentGroup();
            ChangeAnchor(session, target, draft, group, SkillHitboxLayoutData.AnchorSpace.AnimatorRoot, path);
        }
        return true;
    }

    void HandleBoneDrop(Rect rect, SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group)
    {
        var current = Event.current;
        if (!GUI.enabled || !rect.Contains(current.mousePosition) ||
            (current.type != EventType.DragUpdated && current.type != EventType.DragPerform)) return;
        var actor = SkillHitboxRuntimeAnchorValidation.PreferredCharacter(session.skill, target, RuntimeCharacter?.Invoke());
        bool valid = RuntimeCharacter?.Invoke() == null && group.Anchor != SkillHitboxLayoutData.AnchorSpace.Payload &&
            TryBoneDropPath(SkillHitboxSceneHandles.AnchorRoot(target, SkillHitboxLayoutData.AnchorSpace.AnimatorRoot), DragAndDrop.objectReferences, out _) ||
            TryRuntimeBonePath(actor, group.Anchor, DragAndDrop.objectReferences, out _) ||
            group.Anchor == SkillHitboxLayoutData.AnchorSpace.CasterRoot &&
            TryRuntimeBonePath(actor, SkillHitboxLayoutData.AnchorSpace.AnimatorRoot, DragAndDrop.objectReferences, out _);
        DragAndDrop.visualMode = valid ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
        if (valid && current.type == EventType.DragPerform && AssignDroppedBone(session, target, draft, group, DragAndDrop.objectReferences, RuntimeCharacter?.Invoke()))
        {
            DragAndDrop.AcceptDrag(); GUI.changed = true;
            Repaint?.Invoke(); SceneView.RepaintAll();
        }
        current.Use();
    }

    public static void ChangeAnchor(SkillHitboxAuthoringSession session, SetAnimationVfxData target, SkillHitboxAuthoringSession.PayloadDraft draft,
        SkillHitboxLayoutData.HitBoxGroupData group, SkillHitboxLayoutData.AnchorSpace space, string path)
    {
        bool hadBasis = SkillHitboxSceneHandles.TryBasis(target, draft, group, out var oldBasis);
        session.Record("Change Hitbox Anchor"); group.Anchor = space; group.AnchorPath = path;
        if (!hadBasis || !SkillHitboxSceneHandles.TryBasis(target, draft, group, out var newBasis)) return;
        foreach (var shape in group.Shapes)
        {
            if (shape == null) continue;
            var local = newBasis.inverse * oldBasis * Matrix4x4.TRS(shape.LocalPosition, Quaternion.Euler(shape.LocalEulerAngles), shape.LocalScale);
            shape.LocalPosition = local.GetColumn(3); shape.LocalEulerAngles = local.rotation.eulerAngles; shape.LocalScale = local.lossyScale;
        }
    }

    static string UniqueKey(SkillHitboxAuthoringSession.PayloadDraft draft)
    {
        int i = 1;
        while (draft.hitboxLayout.Groups.Any(g => g != null && string.Equals(g.GroupKey, $"Group{i:00}", StringComparison.OrdinalIgnoreCase))) i++;
        return $"Group{i:00}";
    }

    public void DrawScene(SkillHitboxAuthoringSession session, SetAnimationVfxData target, float time)
    {
        sceneOutlines.Clear();
        for (int p = 0; p < session.payloads.Count; p++)
        {
            var draft = session.payloads[p];
            if (draft.source == null) continue;
            var windows = session.Windows(draft);
            activeSceneGroups.Clear();
            foreach (var window in windows)
                if (time >= window.Start.time && time < window.End.time && StepFor(draft, window.Start.id) is { } step)
                    foreach (var key in step.GroupKeys) activeSceneGroups.Add(key);
            for (int g = 0; g < draft.hitboxLayout.Groups.Count; g++)
            {
                if (HideOthers && (p != PayloadIndex || g != GroupIndex)) continue;
                var group = draft.hitboxLayout.Groups[g];
                if (group == null || !SkillHitboxSceneHandles.TryBasis(target, draft, group, out var basis)) continue;
                bool active = activeSceneGroups.Contains(group.GroupKey);
                for (int s = 0; s < group.Shapes.Count; s++)
                {
                    if (group.Shapes[s] == null) continue;
                    bool selected = p == PayloadIndex && g == GroupIndex && s == ShapeIndex;
                    if (Event.current.type == EventType.Repaint)
                        sceneOutlines.Add((basis, group.Shapes[s], active ? 2 : selected ? 1 : 0));
                    var color = active ? Color.green : selected ? SkillHitboxSceneHandles.SelectionColor : Color.gray;
                    if (SceneHandles.DrawInteractive(session, basis, group.Shapes[s], color, selected))
                    {
                        PayloadIndex = p;
                        var matching = windows.Where(w => StepFor(draft, w.Start.id)?.GroupKeys.Any(k => SameKey(k, group.GroupKey)) == true).ToList();
                        if (!matching.Any(w => w.Start.id == selectedWindow))
                        {
                            var hit = matching.Find(w => time >= w.Start.time && time < w.End.time);
                            SelectHit(session, hit.Start?.id ?? matching.FirstOrDefault().Start?.id, true);
                        }
                        GroupIndex = g; ShapeIndex = s; CaptureWorkspace(session); Repaint?.Invoke();
                    }
                    if (selected)
                    {
                        var hits = windows.Select((window, index) => new { window, index })
                            .Where(x => time >= x.window.Start.time && time < x.window.End.time &&
                                StepFor(draft, x.window.Start.id)?.GroupKeys.Any(k =>
                                    string.Equals(k, group.GroupKey, StringComparison.OrdinalIgnoreCase)) == true)
                            .Select(x => $"Hit {x.index + 1}");
                        string status = active ? string.Join(", ", hits) + " · ACTIVE" : "INACTIVE";
                        var center = SkillHitboxSceneHandles.BoundsFor(basis, group.Shapes[s]).center;
                        Handles.Label(center + Vector3.up * HandleUtility.GetHandleSize(center) * .25f,
                            $"SELECTED · {group.GroupKey} · {status}", EditorStyles.whiteLabel);
                    }
                }
            }
        }
        // Geometry is drawn once, in priority order. Interactive controls above
        // retain their stable order across Layout/input/Repaint events.
        if (Event.current.type == EventType.Repaint)
        {
            for (int priority = 0; priority < 3; priority++)
                foreach (var outline in sceneOutlines)
                    if (outline.priority == priority)
                        SkillHitboxSceneHandles.DrawWireframe(outline.basis, outline.shape,
                            priority == 2 ? Color.green : priority == 1 ? SkillHitboxSceneHandles.SelectionColor : Color.gray);
        }
        if (GUI.changed) { Repaint?.Invoke(); SceneView.RepaintAll(); }
    }

    void FrameSelected(SkillHitboxAuthoringSession session, SetAnimationVfxData target)
    {
        var draft = Selected(session);
        if (draft == null || GroupIndex < 0 || GroupIndex >= draft.hitboxLayout.Groups.Count) return;
        var group = draft.hitboxLayout.Groups[GroupIndex];
        if (group == null || ShapeIndex < 0 || ShapeIndex >= group.Shapes.Count || group.Shapes[ShapeIndex] == null || !SkillHitboxSceneHandles.TryBasis(target, draft, group, out var basis)) return;
        SceneView.lastActiveSceneView?.Frame(SkillHitboxSceneHandles.BoundsFor(basis, group.Shapes[ShapeIndex]), false);
    }

}
#endif
