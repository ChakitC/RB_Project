#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    internal void DrawWorkspaceDetails(SkillHitboxAuthoringSession session, SetAnimationVfxData target, float width)
    {
        NormalizeWorkspace(session);
        var draft = Selected(session);
        float label = EditorGUIUtility.labelWidth; bool wide = EditorGUIUtility.wideMode;
        EditorGUIUtility.labelWidth = 105; EditorGUIUtility.wideMode = width >= 480;
        Workspace.detailsScroll = EditorGUILayout.BeginScrollView(Workspace.detailsScroll);
        try
        {
            if (draft?.source == null) { EditorGUILayout.HelpBox("Choose a Hitbox payload to begin.", MessageType.Info); return; }
            var window = session.Windows(draft).Find(w => w.Start.id == selectedWindow);
            Workspace.hitExpanded = EditorGUILayout.Foldout(Workspace.hitExpanded, "HIT", true, EditorStyles.foldoutHeader);
            if (Workspace.hitExpanded)
            {
                if (window.Start == null) EditorGUILayout.HelpBox("Select a Hit, or use + Hit at the playhead.", MessageType.Info);
                else DrawWorkspaceHit(session, draft, window);
            }
            var group = GroupIndex >= 0 && GroupIndex < draft.hitboxLayout.Groups.Count ? draft.hitboxLayout.Groups[GroupIndex] : null;
            Workspace.groupExpanded = EditorGUILayout.Foldout(Workspace.groupExpanded, "GROUP", true, EditorStyles.foldoutHeader);
            if (Workspace.groupExpanded)
            {
                if (group == null) EditorGUILayout.HelpBox("Choose an existing group or create one for this Hit.", MessageType.Info);
                else DrawWorkspaceAttachment(session, target, draft, group);
            }
            Workspace.shapeExpanded = EditorGUILayout.Foldout(Workspace.shapeExpanded, "SHAPE", true, EditorStyles.foldoutHeader);
            if (Workspace.shapeExpanded && group != null)
            {
                if (ShapeIndex < 0 || ShapeIndex >= group.Shapes.Count || group.Shapes[ShapeIndex] == null)
                {
                    EditorGUILayout.HelpBox("This group has no shape.", MessageType.Info);
                    if (GUILayout.Button("+ Shape")) AddShape(session, draft);
                }
                else DrawWorkspaceShape(session, draft, group);
            }
            Workspace.advanced = EditorGUILayout.Foldout(Workspace.advanced, "Advanced", true);
            if (Workspace.advanced)
            {
                showHitDetails = true; DrawHitDetails(session); showHitDetails = false;
                if (group != null && ShapeIndex >= 0 && ShapeIndex < group.Shapes.Count)
                {
                    using var so = new SerializedObject(session);
                    var shape = ShapeProperty(so, session, draft);
                    EditorGUILayout.PropertyField(shape.FindPropertyRelative("localScale"), new GUIContent("Shape Scale"));
                    EditorGUILayout.PropertyField(shape.FindPropertyRelative("center"), new GUIContent("Collider Center"));
                    so.ApplyModifiedProperties();
                    if (GUILayout.Toggle(SceneHandles.Mode == SkillHitboxSceneHandles.EditMode.Scale, "Scale in Scene", EditorStyles.miniButton)) SceneHandles.Mode = SkillHitboxSceneHandles.EditMode.Scale;
                }
                showMarkers = EditorGUILayout.Foldout(showMarkers, "Repair markers", true);
                DrawRepairMarkers(session);
            }
        }
        finally
        {
            EditorGUILayout.EndScrollView(); EditorGUIUtility.labelWidth = label; EditorGUIUtility.wideMode = wide;
            CaptureWorkspace(session);
        }
    }
    void DrawWorkspaceHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxAuthoringSession.Window window)
    {
        int number = session.Windows(draft).FindIndex(w => w.Start.id == window.Start.id) + 1;
        GUILayout.Label("Hit " + number, EditorStyles.boldLabel);
        var clip = session.skill.skillClip?.Clip;
        float length = clip != null ? clip.length : 0;
        DrawHitEndpoint(session, window, true, clip); DrawHitEndpoint(session, window, false, clip);
        EditorGUILayout.LabelField("Duration", $"{(window.End.time - window.Start.time) * length:0.###} s");
        GUILayout.Label("Timing affects: " + session.AffectedBy(window), EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add Existing Group")) ShowWindowGroups(session, draft, window.Start.id);
            if (GUILayout.Button("Create Group")) ShowCreateGroup(session);
        }
        var stepData = StepFor(draft, window.Start.id);
        GUILayout.Label("Groups: " + (stepData == null || stepData.GroupKeys.Count == 0 ? "None — assign a group" : string.Join(", ", stepData.GroupKeys)), EditorStyles.wordWrappedMiniLabel);
        using var so = new SerializedObject(session); var step = SerializedStep(so, session, draft, window.Start.id);
        if (step != null)
        {
            EditorGUILayout.PropertyField(step.FindPropertyRelative("damageMultiplier"), new GUIContent("Damage ×")); Remember("damage");
            EditorGUILayout.PropertyField(step.FindPropertyRelative("overrideKnockback"), new GUIContent("Knockback"));
            if (step.FindPropertyRelative("overrideKnockback").boolValue)
            {
                EditorGUILayout.PropertyField(step.FindPropertyRelative("knockbackDistance"), new GUIContent("Distance"));
                EditorGUILayout.PropertyField(step.FindPropertyRelative("knockbackDuration"), new GUIContent("Duration (s)"));
            }
            so.ApplyModifiedProperties();
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(!session.TryDuplicatePlacement(window, out _)))
                if (GUILayout.Button(new GUIContent("Duplicate Hit", "The new Hit uses the same groups. Make a group unique to edit its shapes independently.")))
                { DuplicateHit(session, draft, window.Start.id); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("Delete Hit")) { DeleteHit(session, draft, window.Start.id); GUIUtility.ExitGUI(); }
        }
    }
    void DrawHitEndpoint(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.Window window, bool start, AnimationClip clip)
    {
        var marker = start ? window.Start : window.End;
        string label = start ? "Start" : "End";
        float length = clip != null ? clip.length : 0, time = marker.time;
        using (new EditorGUI.DisabledScope(length <= 0))
        {
            EditorGUI.BeginChangeCheck(); float seconds = EditorGUILayout.DelayedFloatField(label + " (s)", time * length); Remember(start ? "start" : "end");
            if (EditorGUI.EndChangeCheck() && float.IsFinite(seconds) && length > 0) time = seconds / length;
        }
        bool frames = AnimationTimelineViewport.HasFrames(clip);
        using (new EditorGUI.DisabledScope(!frames))
        {
            EditorGUI.BeginChangeCheck(); int frame = EditorGUILayout.DelayedIntField(label + " frame", frames ? Mathf.RoundToInt(marker.time * length * clip.frameRate) : 0);
            if (EditorGUI.EndChangeCheck() && frames) time = frame / (length * clip.frameRate);
        }
        if (time == marker.time) return;
        if (SnapTime != null) time = SnapTime(time);
        time = start ? Mathf.Clamp(time, 0, Mathf.Max(0, window.End.time - .0001f)) : Mathf.Clamp(time, window.Start.time + .0001f, 1);
        Undo.IncrementCurrentGroup(); session.MoveMarker(marker.id, time);
        PreviewTime?.Invoke(time); Repaint?.Invoke(); SceneView.RepaintAll();
    }
    void DrawWorkspaceAttachment(SkillHitboxAuthoringSession session, SetAnimationVfxData target,
        SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group)
    {
        string key = EditorGUILayout.DelayedTextField("Group", group.GroupKey);
        if (key != group.GroupKey) { session.RenameGroup(draft, GroupIndex, key); CaptureWorkspace(session); GUIUtility.ExitGUI(); }
        var users = GroupUsers(session, draft, group.GroupKey);
        GUILayout.Label(users.Length > 1 ? "Shared with " + string.Join(", ", users.Select(i => "Hit " + i)) : users.Length == 1 ? "Used by Hit " + users[0] : "Unused group", EditorStyles.wordWrappedMiniLabel);
        if (users.Length > 1)
        {
            using (new EditorGUI.DisabledScope(StepFor(draft, selectedWindow)?.GroupKeys.Any(k => SameKey(k, group.GroupKey)) != true))
                if (GUILayout.Button("Make Group Unique for This Hit")) { MakeGroupUnique(session); GUIUtility.ExitGUI(); }
        }
        var anchor = (SkillHitboxLayoutData.AnchorSpace)EditorGUILayout.EnumPopup("Follow", group.Anchor);
        if (anchor != group.Anchor) ChangeAnchor(session, target, draft, group, anchor, "");
        if (group.Anchor != SkillHitboxLayoutData.AnchorSpace.Payload)
        {
            if (SkillHitboxSceneHandles.AnchorRoot(target, group.Anchor) == null) EditorGUILayout.HelpBox("Anchor root unavailable on this model.", MessageType.Warning);
            else
            {
                var rect = EditorGUILayout.GetControlRect(); HandleBoneDrop(rect, session, target, draft, group);
                var field = EditorGUI.PrefixLabel(rect, new GUIContent("Bone"));
                if (GUI.Button(field, new GUIContent(string.IsNullOrEmpty(group.AnchorPath) ? "(root) …" : group.AnchorPath, "Pick a bone, or drop a bone from Hierarchy."), EditorStyles.miniButton))
                    SkillHitboxBonePickerWindow.Open(session, target, draft, group, () => { Repaint?.Invoke(); SceneView.RepaintAll(); });
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            HideOthers = GUILayout.Toggle(HideOthers, "Solo Group", EditorStyles.miniButton);
            if (GUILayout.Button("Focus Shape in Scene")) FrameSelected(session, target);
        }
        int mode = SceneHandles.Mode == SkillHitboxSceneHandles.EditMode.Scale ? -1 : (int)SceneHandles.Mode;
        int next = GUILayout.Toolbar(mode, new[] { "Move", "Rotate", "Resize Collider" });
        if (next >= 0 && next != mode) SceneHandles.Mode = (SkillHitboxSceneHandles.EditMode)next;
        GUILayout.Label("Green = active · Gray = inactive · Outline/handles = selected", EditorStyles.wordWrappedMiniLabel);
    }
    SerializedProperty ShapeProperty(SerializedObject so, SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft) =>
        so.FindProperty("payloads").GetArrayElementAtIndex(session.payloads.IndexOf(draft)).FindPropertyRelative("hitboxLayout").FindPropertyRelative("groups")
            .GetArrayElementAtIndex(GroupIndex).FindPropertyRelative("shapes").GetArrayElementAtIndex(ShapeIndex);
    void DrawWorkspaceShape(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, SkillHitboxLayoutData.HitBoxGroupData group)
    {
        using var so = new SerializedObject(session); var shape = ShapeProperty(so, session, draft);
        EditorGUILayout.PropertyField(shape.FindPropertyRelative("shapeName"), new GUIContent("Name")); Remember("shapeName");
        EditorGUILayout.PropertyField(shape.FindPropertyRelative("type"));
        EditorGUILayout.PropertyField(shape.FindPropertyRelative("localPosition"), new GUIContent("Position"));
        EditorGUILayout.PropertyField(shape.FindPropertyRelative("localEulerAngles"), new GUIContent("Rotation"));
        var type = (SkillHitboxLayoutData.HitBoxType)shape.FindPropertyRelative("type").enumValueIndex;
        EditorGUILayout.PropertyField(shape.FindPropertyRelative(type == SkillHitboxLayoutData.HitBoxType.Box ? "size" : "radius"));
        if (type == SkillHitboxLayoutData.HitBoxType.Capsule)
        {
            EditorGUILayout.PropertyField(shape.FindPropertyRelative("height"));
            var direction = shape.FindPropertyRelative("direction"); direction.intValue = EditorGUILayout.Popup("Axis", direction.intValue, new[] { "X", "Y", "Z" });
        }
        so.ApplyModifiedProperties();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+ Shape")) AddShape(session, draft);
            if (GUILayout.Button("Duplicate"))
            { session.Record("Duplicate Hitbox Shape"); group.Shapes.Add(JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxShapeData>(JsonUtility.ToJson(group.Shapes[ShapeIndex]))); ShapeIndex = group.Shapes.Count - 1; GUIUtility.ExitGUI(); }
            if (GUILayout.Button("Delete Shape"))
            { session.Record("Remove Hitbox Shape"); group.Shapes.RemoveAt(ShapeIndex); ShapeIndex = Mathf.Clamp(ShapeIndex - 1, -1, group.Shapes.Count - 1); GUIUtility.ExitGUI(); }
        }
    }
}
#endif
