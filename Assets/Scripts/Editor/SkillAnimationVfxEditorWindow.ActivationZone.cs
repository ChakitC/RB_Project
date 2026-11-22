using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] bool showActivationZone;
    readonly BoxBoundsHandle zoneBounds = new BoxBoundsHandle();

    SkillDefinition ZoneDraft => authoringTarget != null && timelineDraft != null &&
        timelineDraft.root == authoringTarget.TimelineSourceAsset && timelineDraft.root is SkillDefinition skill
        ? timelineDraft.Working(skill) : null;

    bool EditingActivationZone => showActivationZone && ZoneDraft is SkillDefinition skill && skill.ActivationZone.enabled;

    void DrawActivationZonePanel()
    {
        var draft = ZoneDraft;
        if (draft == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        bool open = EditorGUILayout.Foldout(showActivationZone, "Activation Zone", true);
        if (open != showActivationZone) SceneView.RepaintAll();
        showActivationZone = open;
        if (!open) return;
        var zone = draft.ActivationZone;
        EditorGUI.BeginChangeCheck();
        zone.enabled = EditorGUILayout.Toggle("Enabled", zone.enabled);
        using (new EditorGUI.DisabledScope(!zone.enabled))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                zone.direction = EditorGUILayout.FloatField("Direction (degrees)", zone.direction);
                zone.gap = EditorGUILayout.FloatField("Gap from body (m)", zone.gap);
                zone.sideOffset = EditorGUILayout.FloatField("Side offset (m)", zone.sideOffset);
            }
            var size = EditorGUILayout.Vector2Field("Width / Depth (m)", new Vector2(zone.width, zone.depth));
            var heights = EditorGUILayout.Vector2Field("Min / Max height (m)", new Vector2(zone.minHeight, zone.maxHeight));
            zone.width = size.x; zone.depth = size.y;
            zone.minHeight = heights.x; zone.maxHeight = heights.y;
        }
        if (EditorGUI.EndChangeCheck()) SetZoneDraft(draft, zone);
        if (!zone.enabled) return;
        if (!zone.IsValid)
            EditorGUILayout.HelpBox("Values must be finite, width and depth positive, and max height above min height.", MessageType.Warning);
        else if (!GetZoneBody(out _, out _, out _))
            EditorGUILayout.HelpBox("Bind CharacterPositionCollider on the preview character or choose a model with a bound body.", MessageType.Warning);
        else
            EditorGUILayout.LabelField("W: Move   E: Rotate   R: Resize   |   Direction: 0° front, 180° rear", EditorStyles.miniLabel);
    }

    void SetZoneDraft(SkillDefinition draft, SkillActivationZone zone)
    {
        Undo.RecordObject(draft, "Edit Skill Activation Zone");
        draft.SetActivationZoneForAuthoring(zone);
        UpdateAuthoringDirtyState();
        Repaint();
        SceneView.RepaintAll();
    }

    bool GetZoneBody(out Transform root, out Collider body, out CharacterPlacementFootprint footprint)
    {
        root = authoringTarget.CharacterRoot;
        var ctx = root != null ? CharacterContextModuleLookup.ResolveContext(root.gameObject) : null;
        var refs = ctx != null ? ctx.ColliderRefs : root != null ? root.GetComponent<CharacterColliderRefs>() : null;
        if (ctx != null) root = ctx.transform;
        body = refs != null ? refs.CharacterPositionCollider : null;
        return CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, root, out footprint, out _);
    }

    void DrawActivationZoneScene(SceneView view)
    {
        if (!showActivationZone || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var draft = ZoneDraft;
        if (draft == null || !draft.ActivationZone.enabled || !GetZoneBody(out var root, out var body, out var footprint)) return;
        var zone = draft.ActivationZone;
        var pose = previewSession.PreCastPose(root);
        if (!zone.TryGetBox(root, body, pose, out var box, out var edge)) return;
        var center = pose.position + pose.rotation * (Quaternion.Inverse(root.rotation) * root.TransformVector(footprint.CenterOffset));
        using (new Handles.DrawingScope(Color.cyan))
        {
            if (footprint.Shape == CharacterPlacementShape.Box)
            {
                using (new Handles.DrawingScope(Matrix4x4.TRS(center, pose.rotation * footprint.Rotation, Vector3.one)))
                    Handles.DrawWireCube(Vector3.zero, 2f * footprint.HalfExtents);
            }
            else Handles.DrawWireDisc(center, Vector3.up, footprint.Radius);
            Handles.ArrowHandleCap(0, center, Quaternion.Euler(0f, pose.rotation.eulerAngles.y, 0f), 1f, EventType.Repaint);
            Vector3 near = edge + box.rotation * Vector3.forward * zone.gap;
            Handles.DrawLine(edge, near);
            Handles.DrawDottedLine(near, near + box.rotation * Vector3.right * zone.sideOffset, 3f);
            Handles.Label(edge, $"Gap {zone.gap:0.##} m");
        }
        using (new Handles.DrawingScope(Color.green, Matrix4x4.TRS(edge, box.rotation, Vector3.one)))
        {
            EditorGUI.BeginChangeCheck();
            var offset = Vector3.zero;
            Vector3 localCenter = Quaternion.Inverse(box.rotation) * (box.position - edge);
            if (Tools.current == Tool.Scale || Tools.current == Tool.Rect)
            {
                zoneBounds.center = localCenter;
                zoneBounds.size = zone.Size;
                zoneBounds.DrawHandle();
                var size = Vector3.Max(zoneBounds.size, Vector3.one * 0.01f);
                offset = zoneBounds.center - localCenter;
                zone.gap += offset.z + (zone.depth - size.z) * 0.5f;
                zone.depth = size.z;
                zone.width = size.x;
                float mid = (zone.minHeight + zone.maxHeight) * 0.5f;
                zone.minHeight = mid - size.y * 0.5f; zone.maxHeight = mid + size.y * 0.5f;
            }
            else
            {
                Handles.DrawWireCube(localCenter, zone.Size);
                if (Tools.current == Tool.Rotate)
                {
                    using (new Handles.DrawingScope(Matrix4x4.identity))
                    {
                        var facing = Handles.Disc(box.rotation, center, Vector3.up, HandleUtility.GetHandleSize(center), false, 0f);
                        zone.direction = Mathf.DeltaAngle(pose.rotation.eulerAngles.y, facing.eulerAngles.y);
                    }
                }
                else if (Tools.current == Tool.Move || Tools.current == Tool.Transform)
                {
                    offset = Handles.PositionHandle(localCenter, Quaternion.identity) - localCenter;
                    zone.gap += offset.z;
                }
            }
            if (EditorGUI.EndChangeCheck())
            {
                zone.sideOffset += offset.x;
                zone.minHeight += offset.y; zone.maxHeight += offset.y;
                SetZoneDraft(draft, zone);
            }
        }
    }
}
