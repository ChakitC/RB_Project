using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    ParryPositionPreview parryPositionPreview;
    DefensiveParryTimelineSession positionPreviewDraft;
    SetAnimationVfxData positionPreviewTarget;
    int positionPreviewIndex;
    ProjectileSkillPayloadDef launchPreviewPayload;
    AnimationTimelineDraftSession launchPreviewTimeline;
    string launchPreviewEntry;
    SkillDefinition launchPreviewSkill;
    string launchPreviewReleaseId;

    void DrawLaunchPositions(IAnimationVfxTimelineSource source, float releaseTime, ProjectileReleaseMarker marker = null)
    {
        if (source?.SourceAsset is not SkillDefinition skill || timelineDraft == null) return;
        foreach (var payload in SkillPayloadAssetUtility.GetReachablePayloads(skill.payload))
        {
            if (payload is not ProjectileSkillPayloadDef projectile) continue;
            var working = timelineDraft.ProjectileDraft(projectile);
            if (payload != skill.payload) EditorGUILayout.LabelField(payload.name, EditorStyles.boldLabel);
            var releaseSkill = marker != null ? timelineDraft.Working(skill) : null;
            if (marker != null)
            {
                var config = (ProjectileConfig)EditorGUILayout.ObjectField(new GUIContent("Projectile Config",
                    "Applies to this volley, including Base Speed. None uses the payload or prefab config and the skill speed."), marker.projectileConfig, typeof(ProjectileConfig), false);
                if (config != marker.projectileConfig)
                {
                    Undo.RecordObject(releaseSkill, "Set Release Projectile Config");
                    marker.projectileConfig = config;
                    UpdateAuthoringDirtyState();
                }
                var shotOverride = (ShotPattern)EditorGUILayout.ObjectField(new GUIContent("Shot Pattern",
                    "Applies to this release. None inherits the payload pattern or its count and spread."),
                    marker.shotPattern, typeof(ShotPattern), false);
                if (shotOverride != marker.shotPattern)
                {
                    Undo.RecordObject(releaseSkill, "Set Release Shot Pattern");
                    marker.shotPattern = shotOverride;
                    UpdateAuthoringDirtyState();
                }
                var selectedPattern = working.ResolvePattern(marker);
                var selectedConfig = working.ResolveConfig(marker);
                EditorGUILayout.LabelField(ProjectileDesigner.ReleaseSummary(selectedPattern, selectedConfig,
                    releaseSkill.baseProjectilesCount), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField($"Pattern: {(marker.shotPattern ? "Release" : "Payload")}    Motion: {(marker.projectileConfig ? "Release" : "Payload / prefab")}", EditorStyles.miniLabel);
                if (GUILayout.Button("Open Projectile Designer") ||
                    (releaseDesigner && GUIUtility.hotControl == 0 && (launchPreviewReleaseId != marker.id || sampledReleaseTime != marker.normalizedTime)
                        && (!launchPreviewPayload || launchPreviewPayload == working)))
                    OpenDesignerForRelease(source, working, marker);
                if (releaseDesigner && launchPreviewPayload == working && launchPreviewReleaseId == marker.id)
                    DrawReleaseScrubber();
                bool custom = EditorGUILayout.Toggle("Override Launch Offset", marker.overrideLaunchOffset);
                if (custom != marker.overrideLaunchOffset)
                    SetReleaseOffset(releaseSkill, marker, custom, working.LaunchOffset);
            }
            EditorGUI.BeginChangeCheck();
            var offset = EditorGUILayout.Vector3Field(new GUIContent("Launch position (m)",
                "Offset from Cast Origin at release. Editing a release sets its own offset."), working.ResolveLaunchOffset(marker));
            if (EditorGUI.EndChangeCheck())
            {
                if (marker != null) SetReleaseOffset(releaseSkill, marker, true, offset);
                else SetLaunchOffset(working, offset);
            }
            if (GUILayout.Button("Create / Select Launch Position"))
                SelectLaunchPositionPreview(working, releaseTime, releaseSkill, marker?.id);
        }
    }

    void SetLaunchOffset(ProjectileSkillPayloadDef working, Vector3 offset)
    {
        using var serialized = new SerializedObject(working);
        serialized.FindProperty("launchOffset").vector3Value = offset;
        serialized.ApplyModifiedProperties();
        UpdateAuthoringDirtyState();
        SceneView.RepaintAll();
        Repaint();
    }

    void SetReleaseOffset(SkillDefinition working, ProjectileReleaseMarker marker, bool useOverride, Vector3 offset)
    {
        Undo.RecordObject(working, "Edit ProjectileRelease Launch Offset");
        marker.overrideLaunchOffset = useOverride;
        marker.launchOffset = useOverride ? offset : Vector3.zero;
        UpdateAuthoringDirtyState();
        SceneView.RepaintAll();
        Repaint();
    }

    void SelectLaunchPositionPreview(ProjectileSkillPayloadDef working, float releaseTime,
        SkillDefinition releaseSkill, string markerId)
    {
        ScrubTo(releaseTime);
        if (launchPreviewPayload != working || positionPreviewTarget != authoringTarget)
            CleanupParryPositionPreview();
        launchPreviewPayload = working;
        launchPreviewTimeline = timelineDraft;
        launchPreviewEntry = authoringTarget.TimelineEntryId;
        launchPreviewSkill = releaseSkill;
        launchPreviewReleaseId = markerId;
        SelectPositionMarker("Projectile Launch Position", -1);
    }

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
        SelectPositionMarker("Parry Window " + (index + 1) + " Position", index);
    }

    void SelectPositionMarker(string label, int index)
    {
        if (parryPositionPreview == null) parryPositionPreview = CreateInstance<ParryPositionPreview>();
        parryPositionPreview.hideFlags = HideFlags.HideAndDontSave;
        parryPositionPreview.name = label;
        positionPreviewDraft = parrySession; positionPreviewTarget = authoringTarget; positionPreviewIndex = index;
        Selection.activeObject = parryPositionPreview;
        SceneView.RepaintAll();
    }

    void CleanupParryPositionPreview()
    {
        if (parryPositionPreview != null) DestroyImmediate(parryPositionPreview);
        parryPositionPreview = null; positionPreviewDraft = null; positionPreviewTarget = null;
        launchPreviewPayload = null; launchPreviewTimeline = null; launchPreviewEntry = null;
        launchPreviewSkill = null; launchPreviewReleaseId = null;
    }

    void DrawParryPositionScene(SceneView view)
    {
        if (parryPositionPreview == null) return;
        if (positionPreviewIndex == -1)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || launchPreviewPayload == null ||
                timelineDraft == null || launchPreviewTimeline != timelineDraft || authoringTarget == null ||
                positionPreviewTarget != authoringTarget || launchPreviewEntry != authoringTarget.TimelineEntryId)
            { CleanupParryPositionPreview(); return; }
            var anchors = SkillVfxAnchorResolver.CreateContext(authoringTarget.CharacterRoot);
            var origin = anchors.CastOrigin != null ? anchors.CastOrigin : authoringTarget.CharacterRoot;
            if (origin == null) return;
            ProjectileReleaseMarker marker = null;
            if (launchPreviewReleaseId != null)
            {
                marker = launchPreviewSkill != null ? launchPreviewSkill.projectileReleases.Find(m => m.id == launchPreviewReleaseId) : null;
                if (marker == null || selectedRelease != launchPreviewReleaseId)
                { CleanupParryPositionPreview(); return; }
            }
            var frame = releaseDesigner && marker != null ? sampledOrigin : new Pose(origin.position, origin.rotation);
            Vector3 point = launchPreviewPayload.ResolveLaunchPosition(frame, marker);
            using var color = new Handles.DrawingScope(Color.cyan);
            Handles.DrawWireDisc(point, origin.forward, .12f);
            Handles.Label(point + Vector3.up * .16f, "Projectile Launch Position");
            EditorGUI.BeginChangeCheck();
            var moved = Handles.PositionHandle(point, frame.rotation);
            if (EditorGUI.EndChangeCheck())
            {
                var offset = Quaternion.Inverse(frame.rotation) * (moved - frame.position);
                if (marker != null) SetReleaseOffset(launchPreviewSkill, marker, true, offset);
                else SetLaunchOffset(launchPreviewPayload, offset);
            }
            return;
        }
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
