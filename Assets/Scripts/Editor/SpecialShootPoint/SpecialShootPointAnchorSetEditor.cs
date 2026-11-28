using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(SpecialShootPointAnchorSet))]
public sealed class SpecialShootPointAnchorSetEditor : Editor
{
    int selected = -1;
    bool hidTransformTool;
    // Unity stores gizmo flags by component type across all Scene views. Only
    // one Inspector may own and restore those flags, including locked Inspectors.
    static SpecialShootPointAnchorSetEditor previewOwner;
    readonly Dictionary<Type, bool> originalGizmos = new();
    SceneView enabledGizmosIn;
    bool showBodyColliders;
    bool showAllRadii;
    internal enum PreviewMode { Collider, VFX, Both }
    static readonly string[] PreviewLabels = { "Collider", "VFX", "Both" };
    PreviewMode mode;
    SpecialShootPointProfileSO previewProfile;
    bool showAllVfx = true;
    Scene vfxScene;
    readonly List<SpecialShootPointVfxPreview> previews = new();
    double lastPreviewTime;
    SpecialShootPointAnchorSet Set => (SpecialShootPointAnchorSet)target;
    SerializedProperty Points => serializedObject.FindProperty("anchors");

    bool CanEdit => target != null && !EditorApplication.isPlayingOrWillChangePlaymode &&
        PrefabStageUtility.GetCurrentPrefabStage() is PrefabStage stage &&
        stage.IsPartOfPrefabContents(Set.gameObject);

    void OnEnable() => Selection.selectionChanged += OnSelectionChanged;

    void OnSelectionChanged()
    {
        if (target == null || Selection.activeGameObject != Set.gameObject) EndPreview();
    }

    void OnDisable()
    {
        Selection.selectionChanged -= OnSelectionChanged;
        EndPreview();
    }

    void BeginPreview()
    {
        if (previewOwner == this) return;
        if (previewOwner != null) previewOwner.EndPreview();
        previewOwner = this;
        foreach (var collider in Set.GetComponentsInChildren<Collider>(true))
        {
            var type = collider.GetType();
            if (!originalGizmos.ContainsKey(type) && GizmoUtility.TryGetGizmoInfo(type, out var info) && info.hasGizmo)
                originalGizmos.Add(type, info.gizmoEnabled);
        }
        SetBodyCollidersVisible(false);
        SceneView.duringSceneGui += DrawPlacement;
        PrefabStage.prefabStageClosing += OnStageClosing;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += EndPreview;
        EditorApplication.quitting += EndPreview;
    }

    void OnStageClosing(PrefabStage stage)
    {
        if (target != null && stage.IsPartOfPrefabContents(Set.gameObject)) EndPreview();
    }

    void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode) EndPreview();
    }

    internal void SetBodyCollidersVisible(bool visible)
    {
        showBodyColliders = visible;
        foreach (var type in originalGizmos.Keys) GizmoUtility.SetGizmoEnabled(type, visible, false);
        var view = SceneView.lastActiveSceneView;
        if (visible && view != null && !view.drawGizmos)
        {
            enabledGizmosIn = view;
            view.drawGizmos = true;
        }
        if (!visible) RestoreViewGizmos();
        SceneView.RepaintAll();
    }

    void RestoreViewGizmos()
    {
        if (enabledGizmosIn != null) enabledGizmosIn.drawGizmos = false;
        enabledGizmosIn = null;
    }

    internal void EndPreview()
    {
        RestoreTransformTool();
        selected = -1;
        if (!ReferenceEquals(previewOwner, this)) return;
        previewOwner = null;
        SetPreviewMode(PreviewMode.Collider);
        previewProfile = null;
        SceneView.duringSceneGui -= DrawPlacement;
        PrefabStage.prefabStageClosing -= OnStageClosing;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= EndPreview;
        EditorApplication.quitting -= EndPreview;
        foreach (var entry in originalGizmos) GizmoUtility.SetGizmoEnabled(entry.Key, entry.Value, false);
        originalGizmos.Clear();
        RestoreViewGizmos();
        showAllRadii = false;
        SceneView.RepaintAll();
        Repaint();
    }

    void RestoreTransformTool()
    {
        if (hidTransformTool) Tools.hidden = false;
        hidTransformTool = false;
    }

    internal void SelectPoint(int index)
    {
        if (index < 0) EndPreview();
        else
        {
            if (CanEdit && Selection.activeGameObject == Set.gameObject) BeginPreview();
            selected = index;
            if (mode != PreviewMode.Collider) UpdateVfx(0f);
        }
        Repaint();
        SceneView.RepaintAll();
    }

    internal void SetPreviewMode(PreviewMode next)
    {
        mode = next;
        EditorApplication.update -= TickVfx;
        if (next == PreviewMode.Collider)
        {
            ReleaseVfx();
        }
        else
        {
            if (previewProfile == null)
            {
                var controller = Set.GetComponentInParent<SpecialShootPointController>();
                previewProfile = controller != null ? controller.Profile :
                    AssetDatabase.LoadAssetAtPath<SpecialShootPointProfileSO>(AssetDatabase.GUIDToAssetPath("b4ca8893df0556a4b82aadc4653a6f3e"));
            }
            lastPreviewTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += TickVfx;
            UpdateVfx(0f);
        }
        SceneView.RepaintAll();
    }

    void ReleaseVfx()
    {
        foreach (var preview in previews) preview?.Dispose();
        previews.Clear();
        if (vfxScene.IsValid() && vfxScene.isLoaded) EditorSceneManager.ClosePreviewScene(vfxScene);
        vfxScene = default;
    }

    internal void SetShowAllVfx(bool show)
    {
        showAllVfx = show;
        if (mode != PreviewMode.Collider) UpdateVfx(0f);
        SceneView.RepaintAll();
    }

    void TickVfx()
    {
        if (!CanEdit || Selection.activeGameObject != Set.gameObject) { EndPreview(); return; }
        double now = EditorApplication.timeSinceStartup;
        float elapsed = (float)(now - lastPreviewTime);
        if (elapsed < 1f / 30f) return;
        lastPreviewTime = now;
        UpdateVfx(Mathf.Min(elapsed, .1f));
        if (vfxScene.IsValid()) SceneView.RepaintAll();
    }

    void UpdateVfx(float seconds)
    {
        var prefab = previewProfile != null ? previewProfile.runtimePointPrefab : null;
        if (prefab == null || Set.Count == 0) { ReleaseVfx(); return; }
        for (int i = previews.Count - 1; i >= Set.Count; i--)
        {
            previews[i]?.Dispose();
            previews.RemoveAt(i);
        }
        while (previews.Count < Set.Count) previews.Add(null);
        for (int i = 0; i < previews.Count; i++)
        {
            var point = Set.GetAnchor(i);
            bool visible = point?.anchor != null && (showAllVfx ? point.enabled : i == selected);
            var preview = previews[i];
            if (preview != null && (!visible || preview.Bone != point.anchor || preview.Source != prefab))
            {
                preview.Dispose();
                previews[i] = null;
            }
            if (!visible) continue;
            if (!vfxScene.IsValid())
            {
                vfxScene = EditorSceneManager.NewPreviewScene();
                EditorSceneManager.SetSceneCullingMask(vfxScene, EditorSceneManager.GetSceneCullingMask(Set.gameObject.scene));
            }
            previews[i] ??= new SpecialShootPointVfxPreview(vfxScene, previewProfile, point);
            previews[i].Advance(previewProfile, point, seconds);
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var points = Points;
        bool editing = CanEdit;
        if (!editing)
            EditorGUILayout.HelpBox("Open the visual model in Prefab Mode to edit its shoot points.", MessageType.Info);

        if (selected >= points.arraySize) EndPreview();
        for (int i = 0; i < points.arraySize; i++)
        {
            var point = Set.GetAnchor(i);
            string name = point?.anchor != null ? point.anchor.name : "Missing bone";
            if (point != null && !point.enabled) name += " (disabled)";
            if (GUILayout.Toggle(i == selected, $"Point {i + 1}   {name}", EditorStyles.miniButton) && i != selected)
                SelectPoint(i);
        }

        using (new EditorGUI.DisabledScope(!editing))
        {
            if (GUILayout.Button("Add Point")) OpenPicker(-1);
            if (selected < 0) return;
            if (previewOwner == this)
            {
                var next = (PreviewMode)GUILayout.Toolbar((int)mode, PreviewLabels);
                if (next != mode) SetPreviewMode(next);
                if (mode != PreviewMode.Collider)
                {
                    bool allVfx = EditorGUILayout.Toggle("Show All VFX", showAllVfx);
                    if (allVfx != showAllVfx) SetShowAllVfx(allVfx);
                    EditorGUI.BeginChangeCheck();
                    previewProfile = (SpecialShootPointProfileSO)EditorGUILayout.ObjectField(
                        "Preview Profile", previewProfile, typeof(SpecialShootPointProfileSO), false);
                    if (EditorGUI.EndChangeCheck()) { ReleaseVfx(); UpdateVfx(0f); }
                    if (previewProfile == null || previewProfile.runtimePointPrefab == null)
                        EditorGUILayout.HelpBox("Choose a profile with a Runtime Point Prefab.", MessageType.Info);
                }
                bool visible = EditorGUILayout.Toggle("Show Body Colliders", showBodyColliders);
                if (visible != showBodyColliders) SetBodyCollidersVisible(visible);
                if (mode != PreviewMode.VFX)
                {
                    bool all = EditorGUILayout.Toggle("Show All Radii", showAllRadii);
                    if (all != showAllRadii) { showAllRadii = all; SceneView.RepaintAll(); }
                }
                if (GUILayout.Button("Done")) { EndPreview(); return; }
            }
            var entry = points.GetArrayElementAtIndex(selected);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Change Bone")) OpenPicker(selected);
                if (GUILayout.Button("Remove Point"))
                {
                    points.DeleteArrayElementAtIndex(selected);
                    serializedObject.ApplyModifiedProperties();
                    SelectPoint(-1);
                    return;
                }
            }
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("enabled"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("anchorId"), new GUIContent("Anchor ID", "Used by skill markers. Leave blank to use the bone name."));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("localPosition"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("localEulerAngles"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("hitZone"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("colliderRadius"),
                new GUIContent("Collider Radius", "Radius in point-local units. The wire sphere includes the bone's scale."));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("vfxScale"));
            if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
        }
    }

    internal SkillHitboxBonePickerWindow OpenPicker(int index)
    {
        var owner = Set;
        var original = Points.contentHash;
        var bone = owner.GetAnchor(index)?.anchor;
        bool StillEditing()
        {
            if (this == null || !CanEdit || Set != owner || (index >= 0 && selected != index)) return false;
            serializedObject.Update();
            return Points.contentHash == original;
        }

        return SkillHitboxBonePickerWindow.OpenForShootPoint(owner.transform, bone, StillEditing, chosen =>
        {
            string error = AssignBone(serializedObject, index, chosen);
            if (error == null)
            {
                SelectPoint(index < 0 ? owner.Count - 1 : index);
                if (Tools.current != Tool.Rotate) Tools.current = Tool.Move;
            }
            return error;
        });
    }

    // index -1 appends a fresh entry; a rebind keeps the current world pose.
    internal static string AssignBone(SerializedObject data, int index, Transform bone)
    {
        var owner = (SpecialShootPointAnchorSet)data.targetObject;
        data.Update();
        if (bone == null || !bone.IsChildOf(owner.transform)) return "Choose a bone on this model.";
        if (index < -1 || index >= owner.Count) return "The point list changed. Reopen Bone Picker.";
        for (int i = 0; i < owner.Count; i++)
            if (i != index && owner.GetAnchor(i)?.anchor == bone)
                return $"Point {i + 1} already uses {bone.name}. Choose another bone.";

        var points = data.FindProperty("anchors");
        if (index == -1)
        {
            index = points.arraySize;
            points.arraySize = index + 1;
            points.GetArrayElementAtIndex(index).boxedValue = new SpecialShootPointAnchor { anchor = bone, anchorId = bone.name };
        }
        else
        {
            var old = owner.GetAnchor(index);
            if (old.anchor == bone) return null;
            var entry = points.GetArrayElementAtIndex(index);
            if (old.anchor != null)
            {
                if (string.IsNullOrWhiteSpace(old.anchorId)) entry.FindPropertyRelative("anchorId").stringValue = old.Id;
                Vector3 world = old.anchor.TransformPoint(old.localPosition);
                Quaternion rotation = old.anchor.rotation * old.LocalRotation;
                entry.FindPropertyRelative("localPosition").vector3Value = bone.InverseTransformPoint(world);
                entry.FindPropertyRelative("localEulerAngles").vector3Value = (Quaternion.Inverse(bone.rotation) * rotation).eulerAngles;
            }
            entry.FindPropertyRelative("anchor").objectReferenceValue = bone;
        }
        data.ApplyModifiedProperties();
        return null;
    }

    void OnSceneGUI()
    {
        if (previewOwner != null || !CanEdit || Selection.activeGameObject != Set.gameObject) return;
        DrawPoints(SceneView.currentDrawingSceneView);
    }

    void DrawPlacement(SceneView view)
    {
        if (!CanEdit || Selection.activeGameObject != Set.gameObject || Set.GetAnchor(selected) == null)
        {
            EndPreview();
            return;
        }
        if (!StageUtility.IsGameObjectRenderedByCamera(Set.gameObject, view.camera)) return;
        DrawPoints(view);
    }

    void DrawPoints(SceneView view)
    {
        if (view == null || view.camera == null) return;
        serializedObject.Update();
        for (int i = 0; i < Set.Count; i++)
        {
            var point = Set.GetAnchor(i);
            if (point?.anchor == null) continue;
            var center = point.anchor.TransformPoint(point.localPosition);
            using (new Handles.DrawingScope(i == selected ? Color.yellow : point.enabled ? Color.cyan : Color.gray))
            {
                bool current = i == selected;
                if (mode != PreviewMode.VFX && (current || showAllRadii))
                {
                    float radius = WorldRadius(point);
                    var camera = view.camera;
                    Vector3 towardView = camera.orthographic ? -camera.transform.forward :
                        (camera.transform.position - center).normalized;
                    if (towardView.sqrMagnitude > 0f)
                    {
                        float width = current ? 2f : 1f;
                        Handles.DrawWireDisc(center, towardView, radius, width);
                        DrawColliderMeridian(center, radius, Vector3.up, towardView, width);
                        DrawColliderMeridian(center, radius, Vector3.right, towardView, width);
                        DrawColliderMeridian(center, radius, Vector3.forward, towardView, width);
                    }
                    if (current)
                    {
                        Handles.DrawLine(point.anchor.position, center);
                        Handles.Label(center + camera.transform.right * radius,
                            $" SphereCollider · {point.anchor.name} · r {radius:0.###} m", EditorStyles.whiteBoldLabel);
                    }
                }
                float size = HandleUtility.GetHandleSize(center) * 0.06f;
                if (!current && Handles.Button(center, Quaternion.identity, size, size, Handles.SphereHandleCap))
                    SelectPoint(i);
            }
        }

        var active = Set.GetAnchor(selected);
        if (active?.anchor == null || (Tools.current != Tool.Move && Tools.current != Tool.Rotate))
        {
            RestoreTransformTool();
            return;
        }
        if (!Tools.hidden) { Tools.hidden = true; hidTransformTool = true; }
        var bone = active.anchor;
        var position = bone.TransformPoint(active.localPosition);
        var rotation = bone.rotation * active.LocalRotation;
        var axes = Tools.pivotRotation == PivotRotation.Local ? rotation : Quaternion.identity;
        var entry = Points.GetArrayElementAtIndex(selected);
        EditorGUI.BeginChangeCheck();
        if (Tools.current == Tool.Move)
        {
            Vector3 moved = Handles.PositionHandle(position, axes);
            if (EditorGUI.EndChangeCheck())
                entry.FindPropertyRelative("localPosition").vector3Value = bone.InverseTransformPoint(moved);
        }
        else
        {
            Quaternion turned = Handles.RotationHandle(axes, position);
            if (EditorGUI.EndChangeCheck())
            {
                var result = turned * Quaternion.Inverse(axes) * rotation;
                entry.FindPropertyRelative("localEulerAngles").vector3Value = (Quaternion.Inverse(bone.rotation) * result).eulerAngles;
            }
        }
        if (serializedObject.ApplyModifiedProperties()) Repaint();
    }

    static void DrawColliderMeridian(Vector3 center, float radius, Vector3 axis, Vector3 towardView, float width)
    {
        Vector3 start = Vector3.Cross(towardView, axis);
        if (start.sqrMagnitude < .0001f) return; // This circle already coincides with the outline.
        start.Normalize();
        var back = Handles.color;
        back.a *= .32f;
        using (new Handles.DrawingScope(back))
            Handles.DrawWireArc(center, axis, -start, 180f, radius, width);
        Handles.DrawWireArc(center, axis, start, 180f, radius, width);
    }

    internal static float WorldRadius(SpecialShootPointAnchor point)
    {
        // Bind parents a unit-scale point with a centered SphereCollider to this bone.
        // PhysX uses the Transform scale along the rotated point axes. Under a
        // nonuniformly scaled bone, matrix.lossyScale includes shear and overstates it.
        var rotation = point.LocalRotation;
        var matrix = Matrix4x4.Rotate(Quaternion.Inverse(point.anchor.rotation * rotation))
            * point.anchor.localToWorldMatrix * Matrix4x4.Rotate(rotation);
        return Mathf.Max(.01f, point.colliderRadius) *
            Mathf.Max(Mathf.Abs(matrix.m00), Mathf.Max(Mathf.Abs(matrix.m11), Mathf.Abs(matrix.m22)));
    }
}
