using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    ParryPositionPreview parryPositionPreview;
    DefensiveParryTimelineSession positionPreviewDraft;
    SetAnimationVfxData positionPreviewTarget;
    int positionPreviewIndex;

    void DrawCustomParryPosition(int index)
    {
        var data = parrySession.windows[index].customPosition ?? new ParryPositionSettings();
        EditorGUI.BeginChangeCheck();
        bool enabled = EditorGUILayout.ToggleLeft("Use Custom Parry Position", data.enabled);
        var position = data.localPosition; float yaw = data.localYaw, seconds = data.slideSeconds;
        if (enabled)
        {
            position = EditorGUILayout.Vector3Field(new GUIContent(parrySession.mode == DefensiveParryMode.Cooperative ? "Pair center (m)" : "Defender position (m)", "Attacker-root local coordinates in meters, using root yaw only. Y must resolve onto nearby ground."), position);
            yaw = EditorGUILayout.FloatField(new GUIContent("Facing Y", "Degrees relative to the attacker root. 180 faces back toward the attacker from local +Z."), yaw);
            seconds = EditorGUILayout.FloatField(new GUIContent(parrySession.mode == DefensiveParryMode.Cooperative
                ? "Slide duration (s)" : "Impact timing (s)", "Ally substitutes fade out, warp, then fade in using their guard profile. This duration aligns the attack impact after arrival; self guard and Cooperative slide over this duration."), seconds);
        }
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(parrySession, "Edit Custom Parry Position");
            data = data.Copy(); data.enabled = enabled; data.localPosition = position; data.localYaw = yaw; data.slideSeconds = seconds;
            parrySession.windows[index].customPosition = data;
            UpdateAuthoringDirtyState(); SceneView.RepaintAll();
        }
        if (!enabled) { CleanupParryPositionPreview(); return; }
        EditorGUILayout.HelpBox(parrySession.mode == DefensiveParryMode.Cooperative
            ? "Move/rotate the pair center in Scene while scrubbing. Coordinates are relative to the attacker root; pair markers show approximate body spacing. The attacker stays in place."
            : "Move/rotate the defender position in Scene while scrubbing. An Ally starts guarding, fades out, then warps and reappears at this attacker-relative point. The Player is placed safely behind it only when needed, then follows its recoil. Impact timing aligns the attack; self guard still slides. The attacker stays in place.", MessageType.Info);
        if (GUILayout.Button("Create / Select Position"))
            SelectParryPositionPreview(index);
    }

    void SelectParryPositionPreview(int index)
    {
        if (positionPreviewDraft != parrySession || positionPreviewTarget != authoringTarget || positionPreviewIndex != index)
            CleanupParryPositionPreview();
        if (parryPositionPreview == null) parryPositionPreview = CreateInstance<ParryPositionPreview>();
        parryPositionPreview.hideFlags = HideFlags.HideAndDontSave;
        parryPositionPreview.name = "Parry Window " + (index + 1) + " Position";
        positionPreviewDraft = parrySession; positionPreviewTarget = authoringTarget; positionPreviewIndex = index;
        Selection.activeObject = parryPositionPreview;
        SceneView.RepaintAll();
    }

    void CleanupParryPositionPreview()
    {
        if (parryPositionPreview != null) DestroyImmediate(parryPositionPreview);
        parryPositionPreview = null; positionPreviewDraft = null; positionPreviewTarget = null;
    }

    void DrawParryPositionScene(SceneView view)
    {
        if (parryPositionPreview == null) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || parrySession == null || parrySession != positionPreviewDraft ||
            authoringTarget == null || authoringTarget != positionPreviewTarget || parrySession.selectedWindow != positionPreviewIndex ||
            positionPreviewIndex >= parrySession.windows.Count || parrySession.windows[positionPreviewIndex].customPosition?.enabled != true)
        { CleanupParryPositionPreview(); return; }
        var root = authoringTarget.CharacterRoot;
        if (root == null) return;
        var data = parrySession.windows[positionPreviewIndex].customPosition;
        data.Resolve(root, out var center, out var rotation);
        Handles.color = Color.cyan;
        Handles.DrawWireDisc(center, Vector3.up, .15f);
        bool pair = parrySession.mode == DefensiveParryMode.Cooperative;
        if (pair)
            foreach (float side in new[] { -.425f, .425f })
                Handles.DrawWireDisc(center + rotation * Vector3.right * side, Vector3.up, .35f);
        else Handles.DrawWireDisc(center, Vector3.up, .35f);
        Handles.ArrowHandleCap(0, center, rotation, .8f, EventType.Repaint);
        Handles.Label(center + Vector3.up * .2f, "Parry " + (positionPreviewIndex + 1) + (pair ? " · Pair center" : " · Defender position"));
        EditorGUI.BeginChangeCheck();
        var next = Tools.current == Tool.Rotate ? center : Handles.PositionHandle(center, rotation);
        var facing = Tools.current == Tool.Rotate ? Handles.RotationHandle(rotation, center) : rotation;
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(parrySession, "Move Parry Position");
            var basis = Quaternion.Euler(0, root.eulerAngles.y, 0);
            data.localPosition = Quaternion.Inverse(basis) * (next - root.position);
            data.localYaw = Mathf.DeltaAngle(root.eulerAngles.y, facing.eulerAngles.y);
            UpdateAuthoringDirtyState(); Repaint();
        }
    }
}
