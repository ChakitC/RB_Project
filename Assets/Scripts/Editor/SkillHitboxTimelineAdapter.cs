#if UNITY_EDITOR
using System;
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

    void ShowGroupMenu(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, int index)
    {
        var menu = new GenericMenu();
        menu.AddItem(new GUIContent("Duplicate Group"), false, () =>
        {
            if (session == null || !session.payloads.Contains(draft) || index >= draft.hitboxLayout.Groups.Count) return;
            session.Record("Duplicate Hitbox Group");
            var copy = JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(JsonUtility.ToJson(draft.hitboxLayout.Groups[index]));
            copy.GroupKey = UniqueKey(draft); var list = draft.hitboxLayout.Groups.ToList(); list.Add(copy);
            draft.hitboxLayout.ReplaceGroups(list); GroupIndex = list.Count - 1; ShapeIndex = 0; Repaint?.Invoke();
        });
        menu.AddItem(new GUIContent("Delete Group"), false, () =>
        {
            if (session == null || !session.payloads.Contains(draft) || index >= draft.hitboxLayout.Groups.Count) return;
            session.Record("Remove Hitbox Group");
            string key = draft.hitboxLayout.Groups[index]?.GroupKey;
            var so = new SerializedObject(session);
            var steps = so.FindProperty("payloads").GetArrayElementAtIndex(session.payloads.IndexOf(draft)).FindPropertyRelative("steps");
            for (int i = 0; i < steps.arraySize; i++)
            {
                var keys = steps.GetArrayElementAtIndex(i).FindPropertyRelative("groupKeys");
                for (int j = keys.arraySize - 1; j >= 0; j--)
                    if (string.Equals(keys.GetArrayElementAtIndex(j).stringValue, key, StringComparison.OrdinalIgnoreCase)) keys.DeleteArrayElementAtIndex(j);
            }
            int payload = session.payloads.IndexOf(draft);
            so.ApplyModifiedPropertiesWithoutUndo();
            var current = session.payloads[payload]; var list = current.hitboxLayout.Groups.ToList(); list.RemoveAt(index);
            current.hitboxLayout.ReplaceGroups(list); GroupIndex = Mathf.Max(0, index - 1); ShapeIndex = 0; Repaint?.Invoke();
        });
        menu.ShowAsContext();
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
        if (bone == null || EditorUtility.IsPersistent(bone) || (bone != root && !bone.IsChildOf(root))) return false;
        string candidate = AnimationUtility.CalculateTransformPath(bone, root);
        // Serialized runtime paths must resolve to the exact dropped bone, even with duplicate names.
        if ((string.IsNullOrEmpty(candidate) ? root : root.Find(candidate)) != bone) return false;
        path = candidate; return true;
    }

    internal static bool AssignDroppedBone(SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group, UnityEngine.Object[] references)
    {
        if (session == null || !session.payloads.Contains(draft) || !draft.hitboxLayout.Groups.Contains(group) ||
            group.Anchor == SkillHitboxLayoutData.AnchorSpace.Payload ||
            !TryBoneDropPath(SkillHitboxSceneHandles.AnchorRoot(target, group.Anchor), references, out string path)) return false;
        if (path != group.AnchorPath)
        {
            Undo.IncrementCurrentGroup();
            ChangeAnchor(session, target, draft, group, group.Anchor, path);
        }
        return true;
    }

    void HandleBoneDrop(Rect rect, SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group)
    {
        var current = Event.current;
        if (!GUI.enabled || !rect.Contains(current.mousePosition) ||
            (current.type != EventType.DragUpdated && current.type != EventType.DragPerform)) return;
        bool valid = TryBoneDropPath(SkillHitboxSceneHandles.AnchorRoot(target, group.Anchor), DragAndDrop.objectReferences, out _);
        DragAndDrop.visualMode = valid ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
        if (valid && current.type == EventType.DragPerform && AssignDroppedBone(session, target, draft, group, DragAndDrop.objectReferences))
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
        for (int p = 0; p < session.payloads.Count; p++)
        {
            var draft = session.payloads[p];
            if (draft.source == null) continue;
            for (int g = 0; g < draft.hitboxLayout.Groups.Count; g++)
            {
                if (HideOthers && (p != PayloadIndex || g != GroupIndex)) continue;
                var group = draft.hitboxLayout.Groups[g];
                if (group == null || !SkillHitboxSceneHandles.TryBasis(target, draft, group, out var basis)) continue;
                bool active = session.IsGroupActive(draft, group.GroupKey, time);
                for (int s = 0; s < group.Shapes.Count; s++)
                {
                    if (group.Shapes[s] == null) continue;
                    bool selected = p == PayloadIndex && g == GroupIndex && s == ShapeIndex;
                    if (SceneHandles.Draw(session, basis, group.Shapes[s], active ? Color.green : Color.gray, selected))
                    {
                        PayloadIndex = p;
                        var matching = session.Windows(draft).Where(w => StepFor(draft, w.Start.id)?.GroupKeys.Any(k => SameKey(k, group.GroupKey)) == true).ToList();
                        if (!matching.Any(w => w.Start.id == selectedWindow))
                        {
                            var hit = matching.Find(w => time >= w.Start.time && time < w.End.time);
                            SelectHit(session, hit.Start?.id ?? matching.FirstOrDefault().Start?.id, true);
                        }
                        GroupIndex = g; ShapeIndex = s; CaptureWorkspace(session); Repaint?.Invoke();
                    }
                    if (selected)
                    {
                        var hits = session.Windows(draft).Select((window, index) => new { window, index })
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
