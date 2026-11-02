#if UNITY_EDITOR
using System;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Companion to the Timeline's IMGUI authoring panels. All camera resources are transient.
public sealed partial class CameraShakePreviewWindow : EditorWindow
{
    UnityEngine.Object settingsOwner;
    string propertyPrefix;
    PrefabHitboxSkillPayloadDef hitPayload;
    string hitStartId;
    Camera previewCamera;
    RenderTexture texture;
    Scene previewScene;
    Vector3 basePosition, initialPosition;
    Quaternion baseRotation, initialRotation;
    bool baseOrthographic, initialOrthographic;
    float baseSize, initialSize, baseFov, initialFov, baseAspect, initialAspect;
    ISignalSource6D signal;
    double startedAt, nextRepaint;
    bool looping;
    string message;
    internal Camera PreviewCamera => previewCamera;
    internal RenderTexture PreviewTexture => texture;
    internal bool IsRunning => signal != null || IsTimelinePreview;
    internal Rect PreviewOnceRect { get; private set; }

    internal static CameraShakePreviewWindow Open(SerializedProperty strength, SetAnimationVfxData target = null)
    {
        var window = GetWindow<CameraShakePreviewWindow>("Camera Shake Preview");
        window.Bind(strength, target);
        if (window.UseShoulderView(true)) window.Play(false);
        window.Show();
        return window;
    }

    internal void Bind(SerializedProperty strength, SetAnimationVfxData target = null)
    {
        Stop();
        settingsOwner = strength.serializedObject.targetObject;
        propertyPrefix = strength.propertyPath.Substring(0, strength.propertyPath.Length - "cameraShakeStrength".Length);
        hitPayload = null; hitStartId = null;
        if (settingsOwner is SkillHitboxAuthoringSession session)
        {
            // Keep the Hit's stable identity; array indices can change after delete/duplicate/Undo.
            for (int p = 0; p < session.payloads.Count; p++)
                for (int h = 0; h < session.payloads[p].startIds.Count; h++)
                    if (propertyPrefix == HitPrefix(p, h))
                    { hitPayload = session.payloads[p].source; hitStartId = session.payloads[p].startIds[h]; }
        }
        BindShoulderTarget(target);
        message = null;
    }

    static string HitPrefix(int payload, int hit) => $"payloads.Array.data[{payload}].steps.Array.data[{hit}].";

    bool TryReadSignal(out ISignalSource6D next)
    {
        next = null;
        if (!settingsOwner) { message = "Select a Hit or VFX and click Preview Shake again."; return false; }
        if (settingsOwner is SkillHitboxAuthoringSession session)
        {
            int p = session.payloads.FindIndex(item => item.source == hitPayload);
            int h = p >= 0 ? session.payloads[p].startIds.IndexOf(hitStartId) : -1;
            if (h < 0 || h >= session.payloads[p].steps.Count)
            { message = "This Hit was removed. Select a Hit and click Preview Shake again."; return false; }
            propertyPrefix = HitPrefix(p, h);
        }
        using var so = new SerializedObject(settingsOwner);
        var strength = so.FindProperty(propertyPrefix + "cameraShakeStrength");
        var disabled = so.FindProperty(propertyPrefix + "cameraShakeDisabled");
        if (strength == null || disabled == null || !CameraShakeAuthoringGUI.IsEnabled(strength, disabled))
        { message = "Enable Camera Shake and set Strength above 0 to preview."; return false; }
        var action = so.FindProperty("action");
        if (settingsOwner is SkillVfxAuthoringEntry && action != null && action.intValue == (int)AnimationVfxAction.StopLoop)
        { message = "Stop Loop does not trigger camera shake."; return false; }
        float duration = so.FindProperty(propertyPrefix + "cameraShakeDuration").floatValue;
        next = CreateSignal(strength.floatValue, duration,
            so.FindProperty(propertyPrefix + "cameraShakeFrequency").floatValue,
            (CameraShakeStrengthMode)so.FindProperty(propertyPrefix + "cameraShakeStrengthMode").intValue,
            so.FindProperty(propertyPrefix + "cameraShakeStrengthCurve").animationCurveValue);
        message = null;
        return true;
    }

    internal static ISignalSource6D CreateSignal(float strength, float duration, float frequency,
        CameraShakeStrengthMode mode, AnimationCurve curve) =>
        new CameraShakeImpulseSignal(new BumpSignal(strength, duration), frequency, mode, curve);

    // Cinemachine's Bump waveform, sampled without publishing an event to the global impulse manager.
    // The parity test checks this against GameplayCameraController's actual definition and velocity.
    sealed class BumpSignal : ISignalSource6D
    {
        readonly AnimationCurve bump = new(new Keyframe(0, 0, -4.9f, -4.9f),
            new Keyframe(.2f, 0, 8.25f, 8.25f), new Keyframe(1, 0, -.25f, -.25f));
        readonly Vector3 velocity;
        public float SignalDuration { get; }
        internal BumpSignal(float strength, float duration)
        {
            SignalDuration = float.IsFinite(duration) && duration > 0 ? duration : .2f;
            velocity = new Vector3(.12f, -.18f, -.08f) * strength;
        }
        public void GetSignal(float time, out Vector3 pos, out Quaternion rot)
        { pos = velocity * bump.Evaluate(time / SignalDuration); rot = Quaternion.identity; }
    }

    void OnEnable()
    {
        minSize = new Vector2(360, 290);
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += ReleaseCamera;
    }

    void OnDisable()
    {
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= PlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= ReleaseCamera;
        ReleaseCamera();
    }

    void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode) ReleaseCamera();
    }

    internal bool MatchSceneView(bool rememberInitial = false)
    {
        StopManualPreview();
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        var view = SceneView.lastActiveSceneView;
        if (!view || !view.camera)
        { message = "Open Scene View, frame the character, then click Match Scene View."; return false; }
        MatchCamera(view.camera, rememberInitial);
        return true;
    }

    internal void MatchCamera(Camera source, bool rememberInitial = false)
    {
        StopManualPreview();
        bool first = !previewCamera;
        EnsureCamera();
        shoulderView = false;
        previewCamera.CopyFrom(source);
        previewCamera.enabled = false;
        previewCamera.targetTexture = null;
        previewCamera.cameraType = CameraType.Game;
        // The camera lives in a private scene, but renders the scene visible to the author.
        previewCamera.overrideSceneCullingMask = source.overrideSceneCullingMask;
        previewCamera.scene = source.scene;
        previewCamera.rect = new Rect(0, 0, 1, 1);
        previewCamera.ResetProjectionMatrix();
        basePosition = source.transform.position; baseRotation = source.transform.rotation;
        baseOrthographic = source.orthographic; baseSize = source.orthographicSize;
        baseFov = source.fieldOfView; baseAspect = source.aspect;
        if (first || rememberInitial)
        {
            initialShoulderView = false;
            initialPosition = basePosition; initialRotation = baseRotation;
            initialOrthographic = baseOrthographic; initialSize = baseSize;
            initialFov = baseFov; initialAspect = baseAspect;
        }
        ApplyBasePose(); message = null; Repaint();
    }

    internal void ResetCamera()
    {
        StopManualPreview();
        if (initialShoulderView) { UseShoulderView(); return; }
        shoulderView = false;
        basePosition = initialPosition; baseRotation = initialRotation;
        baseOrthographic = initialOrthographic; baseSize = initialSize;
        baseFov = initialFov; baseAspect = initialAspect;
        ApplyBasePose(); Repaint();
    }

    void ApplyBasePose()
    {
        if (!previewCamera) return;
        if (shoulderView) UpdateShoulderPose();
        previewCamera.transform.SetPositionAndRotation(basePosition, baseRotation);
        previewCamera.orthographic = baseOrthographic; previewCamera.orthographicSize = baseSize;
        previewCamera.fieldOfView = baseFov; previewCamera.aspect = baseAspect;
    }

    internal bool Play(bool loop)
    {
        Stop();
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (!previewCamera && !UseShoulderView(true)) return false;
        if (!TryReadSignal(out signal)) { Repaint(); return false; }
        looping = loop; startedAt = EditorApplication.timeSinceStartup; Repaint(); return true;
    }

    internal void Stop()
    {
        ClearTimelinePreview(); StopManualPreview();
    }

    void StopManualPreview()
    {
        signal = null; looping = false; ApplyBasePose(); Repaint();
    }

    internal void Sample(float time)
    {
        ApplyBasePose();
        if (!previewCamera || signal == null) return;
        signal.GetSignal(time, out var pos, out var rot);
        previewCamera.transform.SetPositionAndRotation(basePosition + baseRotation * pos, baseRotation * rot);
    }

    void Tick()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !previewCamera) return;
        double now = EditorApplication.timeSinceStartup;
        if (shoulderView && !shoulderRoot)
        { Stop(); message = "The preview character is missing. Open Preview Shake from the Timeline again."; }
        if (IsTimelinePreview)
        {
            ApplyTimelinePose();
            if (now >= nextRepaint) { nextRepaint = now + 1d / 60d; Repaint(); }
            return;
        }
        if (signal == null) ApplyBasePose();
        if (signal != null)
        {
            if (!settingsOwner) Stop();
            else
            {
                float elapsed = (float)(now - startedAt);
                if (elapsed >= signal.SignalDuration)
                {
                    ApplyBasePose();
                    if (!looping) Stop();
                    else if (elapsed >= signal.SignalDuration + .25f) Play(true);
                }
                else Sample(elapsed);
            }
        }
        if (now >= nextRepaint) { nextRepaint = now + 1d / 60d; Repaint(); }
    }

    internal void RenderPreview(int width, int height)
    {
        if (!previewCamera) return;
        width = Mathf.Clamp(width, 64, 1280); height = Mathf.Clamp(height, 64, 720);
        if (!texture || texture.width != width || texture.height != height)
        {
            ReleaseTexture();
            texture = new RenderTexture(width, height, 24) { name = "Timeline Shake Preview", hideFlags = HideFlags.HideAndDontSave };
            texture.Create();
        }
        var previous = RenderTexture.active;
        try
        {
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = texture };
            if (GraphicsSettings.currentRenderPipeline != null && RenderPipeline.SupportsRenderRequest(previewCamera, request))
                RenderPipeline.SubmitRenderRequest(previewCamera, request);
            else { previewCamera.targetTexture = texture; previewCamera.Render(); }
        }
        finally { previewCamera.targetTexture = null; RenderTexture.active = previous; }
    }

    void ReleaseTexture()
    {
        if (!texture) return;
        if (previewCamera) previewCamera.targetTexture = null;
        texture.Release(); DestroyImmediate(texture); texture = null;
    }

    internal void ReleaseCamera()
    {
        Stop(); ReleaseTexture();
        if (previewCamera) DestroyImmediate(previewCamera.gameObject);
        previewCamera = null;
        if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
        previewScene = default;
    }

    void OnGUI()
    {
        GUILayout.Label(IsTimelinePreview ? "Timeline: " + (timelinePlaying ? "Playing" : "Paused") : settingsOwner ? "Draft: " + settingsOwner.name : "Camera Shake Preview", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!settingsOwner)) if (GUILayout.Button("Preview Once")) Play(false);
                if (Event.current.type == EventType.Repaint)
                {
                    var rect = GUILayoutUtility.GetLastRect();
                    PreviewOnceRect = new Rect(GUIUtility.GUIToScreenPoint(rect.position) - position.position, rect.size);
                }
                using (new EditorGUI.DisabledScope(!settingsOwner)) if (GUILayout.Button(looping ? "Looping…" : "Loop Preview")) Play(true);
                using (new EditorGUI.DisabledScope(!IsRunning)) if (GUILayout.Button("Stop")) Stop();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!shoulderRoot))
                    if (GUILayout.Button("Over Shoulder")) UseShoulderView();
                if (GUILayout.Button("Match Scene View")) MatchSceneView();
                using (new EditorGUI.DisabledScope(!previewCamera)) if (GUILayout.Button("Reset Camera")) ResetCamera();
            }
        }
        DrawShoulderSettings();
        GUILayout.Label("Timeline Play uses all enabled Hit/VFX shakes. HitStart simulates a successful hit. Baseline shake; gameplay aim attenuation is not included.", EditorStyles.wordWrappedMiniLabel);
        if (EditorApplication.isPlayingOrWillChangePlaymode) EditorGUILayout.HelpBox("Camera preview is available in Edit Mode.", MessageType.Info);
        else if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        var area = GUILayoutUtility.GetRect(64, 10000, 100, 10000, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
        if (Event.current.type != EventType.Repaint || !previewCamera) return;
        float aspect = Mathf.Max(.01f, baseAspect);
        var image = area;
        if (image.width / image.height > aspect) { image.width = image.height * aspect; image.x += (area.width - image.width) * .5f; }
        else { image.height = image.width / aspect; image.y += (area.height - image.height) * .5f; }
        EditorGUI.DrawRect(area, Color.black);
        RenderPreview(Mathf.RoundToInt(image.width), Mathf.RoundToInt(image.height));
        if (texture) GUI.DrawTexture(image, texture, ScaleMode.StretchToFill, false);
    }
}
#endif
