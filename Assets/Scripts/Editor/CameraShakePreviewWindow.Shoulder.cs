#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class CameraShakePreviewWindow
{
    SetAnimationVfxData shoulderAuthoring;
    Transform shoulderRoot;
    CharacterStats shoulderStats;
    GameplayCameraController shoulderCameraSettings;
    readonly ThirdPersonCharacterProfile defaultShoulderProfile = ThirdPersonCharacterProfile.CreateDefault();
    float shoulderPitch = 12f;
    bool shoulderView, initialShoulderView, showShoulderSettings;
    string shoulderWarning;
    internal Transform ShoulderRoot => shoulderRoot;
    internal CharacterStats ShoulderStats => shoulderStats;
    internal bool IsShoulderView => shoulderView;

    void EnsureCamera()
    {
        if (previewCamera) return;
        previewScene = EditorSceneManager.NewPreviewScene();
        var go = EditorUtility.CreateGameObjectWithHideFlags("Timeline Camera Shake Preview", HideFlags.HideAndDontSave, typeof(Camera));
        SceneManager.MoveGameObjectToScene(go, previewScene);
        previewCamera = go.GetComponent<Camera>();
        previewCamera.enabled = false;
    }

    void BindShoulderTarget(SetAnimationVfxData target)
    {
        shoulderAuthoring = target;
        shoulderRoot = target ? target.CharacterRoot : null;
        shoulderWarning = null;
        shoulderStats = ResolveShoulderStats(shoulderRoot, out var context, out shoulderWarning);
        // Runtime pivots belong to the actor, not its animated shoulder bone.
        if (context) shoulderRoot = context.transform;
        var controllers = shoulderRoot ? Resources.FindObjectsOfTypeAll<GameplayCameraController>()
            .Where(c => c.gameObject.scene == shoulderRoot.gameObject.scene).ToArray() : new GameplayCameraController[0];
        shoulderCameraSettings = controllers.Length == 1 ? controllers[0] : null;
        ReadShoulderPitch();
    }

    internal static CharacterStats ResolveShoulderStats(Transform root, out CharacteContext context, out string warning)
    {
        warning = null;
        context = root ? root.GetComponentInParent<CharacteContext>(true) : null;
        if (context && context.baseStats) return context.baseStats;
        if (!root) return null;
        var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root.gameObject);
        if (string.IsNullOrEmpty(prefabPath)) return null;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        // Resolve standalone Timeline models by an explicit prefab reference, never by their name.
        var matches = AssetDatabase.FindAssets("t:CharacterStats")
            .Select(g => AssetDatabase.LoadAssetAtPath<CharacterStats>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(stats => stats && stats.CharacterPrefab == prefab).ToArray();
        if (matches.Length == 1) return matches[0];
        if (matches.Length > 1) warning = "Several character profiles use this prefab. Select Camera Profile below; defaults are used until then.";
        return null;
    }

    void ReadShoulderPitch()
    {
        shoulderPitch = 12f;
        if (!shoulderCameraSettings) return;
        using var so = new SerializedObject(shoulderCameraSettings);
        var pitch = so.FindProperty("initialPitch");
        if (pitch != null) shoulderPitch = pitch.floatValue;
    }

    internal bool UseShoulderView(bool rememberInitial = false)
    {
        StopManualPreview();
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (!shoulderRoot)
        { message = "Select the Timeline character and click Preview Shake again, or use Match Scene View."; return false; }
        bool first = !previewCamera;
        EnsureCamera();
        var source = shoulderCameraSettings ? shoulderCameraSettings.GetComponent<Camera>() : null;
        if (source) previewCamera.CopyFrom(source);
        previewCamera.enabled = false;
        previewCamera.targetTexture = null;
        previewCamera.cameraType = CameraType.Game;
        previewCamera.scene = shoulderRoot.gameObject.scene;
        previewCamera.overrideSceneCullingMask = EditorSceneManager.GetSceneCullingMask(shoulderRoot.gameObject.scene);
        previewCamera.rect = new Rect(0, 0, 1, 1);
        previewCamera.ResetProjectionMatrix();
        if (!source) { previewCamera.nearClipPlane = .1f; previewCamera.farClipPlane = 1000f; }
        shoulderView = true;
        if (first || rememberInitial) initialShoulderView = true;
        baseAspect = 16f / 9f;
        baseOrthographic = false;
        ReadShoulderPitch();
        ApplyBasePose(); message = null; Repaint(); return true;
    }

    internal static void GetShoulderPose(Transform root, ThirdPersonCharacterProfile profile, float pitch,
        out Vector3 position, out Quaternion rotation)
    {
        // Same undamped, unobstructed rig geometry as CinemachineThirdPersonFollow.
        float yaw = root.eulerAngles.y;
        rotation = Quaternion.Euler(-pitch, yaw, 0);
        var shoulder = profile.shoulderOffset;
        shoulder.x = Mathf.Lerp(-shoulder.x, shoulder.x, profile.cameraSide);
        position = root.TransformPoint(profile.pivotOffset) + Quaternion.Euler(0, yaw, 0) * shoulder
            + rotation * new Vector3(0, profile.verticalArmLength, -profile.cameraDistance);
    }

    void UpdateShoulderPose()
    {
        if (!shoulderRoot) return;
        GetShoulderPose(shoulderRoot, shoulderStats?.thirdPersonProfile ?? defaultShoulderProfile, shoulderPitch,
            out basePosition, out baseRotation);
        baseFov = ThirdPersonCameraSettings.FieldOfView;
    }

    void DrawShoulderSettings()
    {
        if (!shoulderAuthoring) return;
        GUILayout.Label(shoulderView ? "Following: " + (shoulderRoot ? shoulderRoot.name : "Missing character") : "View: Scene View angle", EditorStyles.miniLabel);
        showShoulderSettings = EditorGUILayout.Foldout(showShoulderSettings, "Shoulder Camera Settings", true);
        if (!showShoulderSettings) return;
        shoulderStats = (CharacterStats)EditorGUILayout.ObjectField("Camera Profile", shoulderStats, typeof(CharacterStats), false);
        EditorGUI.BeginChangeCheck();
        shoulderCameraSettings = (GameplayCameraController)EditorGUILayout.ObjectField("Camera Settings", shoulderCameraSettings, typeof(GameplayCameraController), true);
        if (EditorGUI.EndChangeCheck()) ReadShoulderPitch();
        if (!string.IsNullOrEmpty(shoulderWarning) && !shoulderStats) EditorGUILayout.HelpBox(shoulderWarning, MessageType.Info);
        if (!shoulderStats) GUILayout.Label("Using the default third-person profile.", EditorStyles.wordWrappedMiniLabel);
    }
}
#endif
