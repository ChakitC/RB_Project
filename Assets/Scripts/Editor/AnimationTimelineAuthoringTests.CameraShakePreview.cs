#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    public void CameraShakePreviewShoulderMatchesGameplayRig()
    {
        var actor = Track(new GameObject("Shoulder actor"));
        var context = actor.AddComponent<PlayerContext>();
        var stats = Track(ScriptableObject.CreateInstance<CharacterStats>());
        context.baseStats = stats;
        var profile = stats.thirdPersonProfile;
        profile.pivotOffset = new Vector3(.1f, 1.33f, 0); profile.shoulderOffset = new Vector3(.98f, .08f, .15f);
        profile.verticalArmLength = .25f; profile.cameraDistance = 3.2f;
        var model = Track(new GameObject("Nested model")); model.transform.SetParent(actor.transform, false);
        model.transform.localPosition = new Vector3(0, .2f, .3f);
        var authoring = model.AddComponent<SetAnimationVfxData>();
        var entry = model.AddComponent<SkillVfxAuthoringEntry>();
        entry.Configure(new AnimationVfxCue { cameraShakeStrength = .8f, cameraShakeDuration = .6f });
        var sourceCamera = Track(new GameObject("Gameplay settings")).AddComponent<Camera>(); sourceCamera.enabled = false;
        var controller = sourceCamera.gameObject.AddComponent<GameplayCameraController>();
        Field(controller, "initialPitch", 17f);
        var view = Track(ScriptableObject.CreateInstance<CameraShakePreviewWindow>());
        using (var so = new SerializedObject(entry)) view.Bind(so.FindProperty("cameraShakeStrength"), authoring);
        Assert.That(view.ShoulderRoot, Is.EqualTo(actor.transform));
        Assert.That(view.ShoulderStats, Is.EqualTo(stats));
        Assert.That(view.UseShoulderView(true), Is.True);
        var camera = view.PreviewCamera;
        var pivot = Track(new GameObject("Runtime camera pivot")).transform;
        var vcam = Track(new GameObject("Native third person camera")).AddComponent<CinemachineCamera>();
        vcam.enabled = false; vcam.Follow = pivot;
        var body = vcam.gameObject.AddComponent<CinemachineThirdPersonFollow>();
        body.Damping = Vector3.zero; body.AvoidObstacles = new CinemachineThirdPersonFollow.ObstacleSettings { Enabled = false };
        string before = EditorJsonUtility.ToJson(stats), cueBefore = EditorJsonUtility.ToJson(entry);
        foreach (float side in new[] { 0f, .5f, 1f })
        foreach (float yaw in new[] { 0f, 90f, 225f })
        {
            profile.cameraSide = side;
            actor.transform.SetPositionAndRotation(new Vector3(yaw / 10, 2, -3), Quaternion.Euler(0, yaw, 0));
            pivot.SetPositionAndRotation(actor.transform.TransformPoint(profile.pivotOffset), Quaternion.Euler(-17, yaw, 0));
            body.ShoulderOffset = profile.shoulderOffset; body.VerticalArmLength = profile.verticalArmLength;
            body.CameraSide = profile.cameraSide; body.CameraDistance = profile.cameraDistance;
            vcam.InternalUpdateCameraState(Vector3.up, -1);
            Call(view, "Tick");
            Assert.That(Vector3.Distance(camera.transform.position, vcam.State.RawPosition), Is.LessThan(.00001f));
            Assert.That(Quaternion.Angle(camera.transform.rotation, vcam.State.RawOrientation), Is.LessThan(.01f));
            Assert.That(camera.fieldOfView, Is.EqualTo(ThirdPersonCameraSettings.FieldOfView));
            Assert.That(camera.orthographic, Is.False);
        }
        var basePosition = camera.transform.position;
        Assert.That(view.Play(false), Is.True); view.Sample(.04f);
        Assert.That(Vector3.Distance(camera.transform.position, basePosition), Is.GreaterThan(.0001f));
        view.Stop(); Assert.That(camera.transform.position, Is.EqualTo(basePosition));
        sourceCamera.transform.position = new Vector3(30, 40, 50);
        view.MatchCamera(sourceCamera);
        actor.transform.position += Vector3.right;
        Call(view, "Tick"); Assert.That(camera.transform.position, Is.EqualTo(sourceCamera.transform.position));
        view.ResetCamera();
        Assert.That(view.IsShoulderView, Is.True);
        Assert.That(Vector3.Distance(camera.transform.position, basePosition + Vector3.right), Is.LessThan(.00001f));
        Assert.That(EditorJsonUtility.ToJson(stats), Is.EqualTo(before), "Preview must not write to the camera profile.");
        Assert.That(EditorJsonUtility.ToJson(entry), Is.EqualTo(cueBefore));
        view.ReleaseCamera(); Assert.That(camera == null, Is.True);

        // The same authoring binding also handles a root-level actor and a Hit session.
        var rootAuthoring = actor.AddComponent<SetAnimationVfxData>();
        var session = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
        using (var so = new SerializedObject(session)) view.Bind(so.FindProperty("payloads.Array.data[0].steps.Array.data[0].cameraShakeStrength"), rootAuthoring);
        Assert.That(view.ShoulderRoot, Is.EqualTo(actor.transform));
        Assert.That(view.ShoulderStats, Is.EqualTo(stats));
        Assert.That(view.UseShoulderView(), Is.True);
        view.ReleaseCamera();
    }

    public void CameraShakePreviewStandaloneProfileOwnership()
    {
        var prefab = Prefab();
        var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
        var first = Track(ScriptableObject.CreateInstance<CharacterStats>()); first.CharacterPrefab = prefab;
        AssetDatabase.CreateAsset(first, folder + "/FirstStats.asset");
        var result = CameraShakePreviewWindow.ResolveShoulderStats(instance.transform, out var context, out var warning);
        Assert.That(result, Is.EqualTo(first)); Assert.That(context, Is.Null); Assert.That(warning, Is.Null);
        var second = Track(ScriptableObject.CreateInstance<CharacterStats>()); second.CharacterPrefab = prefab;
        AssetDatabase.CreateAsset(second, folder + "/SecondStats.asset");
        result = CameraShakePreviewWindow.ResolveShoulderStats(instance.transform, out context, out warning);
        Assert.That(result, Is.Null, "Do not choose the first ambiguous profile."); Assert.That(warning, Is.Not.Empty);
        var actor = Track(new GameObject("Explicit owner")).AddComponent<EnemyContext>(); actor.baseStats = second;
        instance.transform.SetParent(actor.transform, false);
        result = CameraShakePreviewWindow.ResolveShoulderStats(instance.transform, out context, out warning);
        Assert.That(result, Is.EqualTo(second), "Context binding takes precedence over prefab lookup.");
        Assert.That(context, Is.EqualTo(actor)); Assert.That(warning, Is.Null);
    }

    public void CameraShakePreviewMatchesRuntimeSignal()
    {
        var controller = Track(new GameObject("Shake parity")).AddComponent<GameplayCameraController>();
        foreach (float duration in new[] { 0f, .13f, .6f })
        foreach (float frequency in new[] { 0f, 10f, 20f })
        foreach (var mode in new[] { CameraShakeStrengthMode.Constant, CameraShakeStrengthMode.Curve })
        {
            var curve = AnimationCurve.Linear(0, 1, 1, 0);
            var preview = CameraShakePreviewWindow.CreateSignal(.8f, duration, frequency, mode, curve);
            var definition = (CinemachineImpulseDefinition)typeof(GameplayCameraController)
                .GetMethod("CreateImpulseDefinition", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { duration > 0 ? duration : .2f });
            definition.ImpulseChannel = 0;
            var velocity = (Vector3)Call(controller, "ResolveImpulseVelocity", .8f);
            var impulse = definition.CreateAndReturnEvent(Vector3.zero, velocity);
            var runtime = new CameraShakeImpulseSignal(impulse.SignalSource, frequency, mode, curve);
            impulse.Cancel(0, true);
            curve.MoveKey(0, new Keyframe(0, 0)); // Running previews must own their curve snapshot.
            for (int i = 0; i <= 91; i++)
            {
                float time = (i - 1) / 90f * preview.SignalDuration;
                preview.GetSignal(time, out var p, out var q);
                runtime.GetSignal(time, out var expected, out var rotation);
                Assert.That(Vector3.Distance(p, expected), Is.LessThan(.000001f));
                Assert.That(Quaternion.Angle(q, rotation), Is.LessThan(.00001f));
            }
        }
    }

    public void CameraShakePreviewDraftAndCameraLifecycle()
    {
        var source = Track(new GameObject("Preview angle source")).AddComponent<Camera>(); source.enabled = false;
        source.transform.SetPositionAndRotation(new Vector3(2, 3, -5), Quaternion.Euler(15, 25, 0));
        source.fieldOfView = 47; source.aspect = 1.7f;
        var skill = WorkspaceSkill();
        var session = Track(SkillHitboxAuthoringSession.Create(skill));
        var hit = session.payloads[0].steps[0];
        Field(hit, "cameraShakeStrength", .8f); Field(hit, "cameraShakeDuration", .6f); Field(hit, "cameraShakeFrequency", 12f);
        Field(hit, "cameraShakeStrengthMode", CameraShakeStrengthMode.Curve);
        Field(hit, "cameraShakeStrengthCurve", AnimationCurve.Linear(0, 1, 1, 0));
        string draftBefore = EditorJsonUtility.ToJson(session), sourceBefore = EditorJsonUtility.ToJson(skill.payload);
        var scene = source.gameObject.scene; bool dirtyBefore = scene.isDirty;
        var view = Track(ScriptableObject.CreateInstance<CameraShakePreviewWindow>());
        using (var so = new SerializedObject(session)) view.Bind(so.FindProperty("payloads.Array.data[0].steps.Array.data[0].cameraShakeStrength"));
        int previewScenesBefore = EditorSceneManager.previewSceneCount;
        view.MatchCamera(source, true);
        var camera = view.PreviewCamera;
        Assert.That(EditorSceneManager.IsPreviewScene(camera.gameObject.scene), Is.True);
        Assert.That(camera.enabled, Is.False);
        Assert.That(camera.GetComponent<AudioListener>(), Is.Null);
        Assert.That(camera.transform.position, Is.EqualTo(source.transform.position));
        Assert.That(camera.fieldOfView, Is.EqualTo(47));
        Assert.That(view.Play(true), Is.True);
        view.Sample(.04f);
        Assert.That(Vector3.Distance(camera.transform.position, source.transform.position), Is.GreaterThan(.0001f));
        Assert.That(source.transform.position, Is.EqualTo(new Vector3(2, 3, -5)));
        view.Stop(); Assert.That(camera.transform.position, Is.EqualTo(source.transform.position));
        source.transform.position = new Vector3(8, 4, -2); source.orthographic = true; source.orthographicSize = 6;
        view.MatchCamera(source);
        Assert.That(camera.transform.position, Is.EqualTo(source.transform.position));
        Assert.That(camera.orthographic, Is.True);
        view.ResetCamera();
        Assert.That(camera.transform.position, Is.EqualTo(new Vector3(2, 3, -5)));
        Assert.That(camera.orthographic, Is.False);
        view.RenderPreview(240, 140);
        var texture = view.PreviewTexture;
        Assert.That(texture.IsCreated(), Is.True);
        Assert.That(EditorJsonUtility.ToJson(session), Is.EqualTo(draftBefore));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(sourceBefore));
        Assert.That(scene.isDirty, Is.EqualTo(dirtyBefore));

        // Replay uses current draft values, including disable and zero-curve changes.
        Field(hit, "cameraShakeStrengthCurve", AnimationCurve.Linear(0, 0, 1, 0));
        Assert.That(view.Play(false), Is.True); view.Sample(.04f);
        Assert.That(camera.transform.position, Is.EqualTo(new Vector3(2, 3, -5)));
        Field(hit, "cameraShakeDisabled", true);
        Assert.That(view.Play(false), Is.False);
        Field(hit, "cameraShakeDisabled", false);
        session.payloads[0].startIds.RemoveAt(0); session.payloads[0].steps.RemoveAt(0);
        Assert.That(view.Play(false), Is.False, "Never preview the next Hit when the bound Hit was deleted.");
        view.ReleaseCamera();
        Assert.That(camera == null && texture == null, Is.True);
        Assert.That(EditorSceneManager.previewSceneCount, Is.EqualTo(previewScenesBefore));
        Assert.That(scene.isDirty, Is.EqualTo(dirtyBefore));
    }

    public IEnumerator CameraShakePreviewVfxPlaybackAndRendering()
    {
        var source = Track(new GameObject("Preview render source")).AddComponent<Camera>(); source.enabled = false;
        source.transform.position = new Vector3(0, 0, -4); source.clearFlags = CameraClearFlags.SolidColor;
        source.backgroundColor = Color.black; source.aspect = 1.6f;
        var cube = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        cube.GetComponent<Renderer>().sharedMaterial = Track(new Material(Shader.Find("Universal Render Pipeline/Unlit")));
        cube.GetComponent<Renderer>().sharedMaterial.SetColor("_BaseColor", Color.red);
        var entry = Track(new GameObject("VFX preview draft")).AddComponent<SkillVfxAuthoringEntry>();
        entry.Configure(new AnimationVfxCue { cameraShakeStrength = 1, cameraShakeDuration = .6f, cameraShakeFrequency = 10 });
        string before = EditorJsonUtility.ToJson(entry);
        var view = Track(ScriptableObject.CreateInstance<CameraShakePreviewWindow>());
        using (var so = new SerializedObject(entry)) view.Bind(so.FindProperty("cameraShakeStrength"));
        view.MatchCamera(source, true);
        view.Show(); view.position = new Rect(100, 100, 600, 440); view.Focus(); view.Repaint();
        try
        {
            yield return null; yield return null;
            for (int frame = 0; frame < 20 && view.PreviewOnceRect.width <= 0; frame++) { view.Repaint(); yield return null; }
            Assert.That(view.PreviewOnceRect.width, Is.GreaterThan(0), "Preview controls painted before input.");
            var point = view.PreviewOnceRect.center;
            view.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
            view.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            Assert.That(view.IsRunning, Is.True, "Actual Preview Once button starts the draft.");
            view.Sample(.04f);
            Assert.That(Vector3.Distance(view.PreviewCamera.transform.position, source.transform.position), Is.GreaterThan(.0001f));
            view.Stop(); view.RenderPreview(320, 200);
            var previous = RenderTexture.active;
            var pixels = Track(new Texture2D(320, 200, TextureFormat.RGB24, false));
            try { RenderTexture.active = view.PreviewTexture; pixels.ReadPixels(new Rect(0, 0, 320, 200), 0, 0); pixels.Apply(); }
            finally { RenderTexture.active = previous; }
            Assert.That(pixels.GetPixels().Count(p => p.r > .3f && p.r > p.g * 2 && p.r > p.b * 2), Is.GreaterThan(100), "Temporary camera must render scene geometry, not an empty private scene.");

            Assert.That(view.Play(true), Is.True);
            Field(view, "startedAt", EditorApplication.timeSinceStartup - 1);
            using (var so = new SerializedObject(entry))
            { so.FindProperty("cameraShakeDuration").floatValue = .3f; so.ApplyModifiedPropertiesWithoutUndo(); }
            Call(view, "Tick");
            Assert.That(Field<ISignalSource6D>(view, "signal").SignalDuration, Is.EqualTo(.3f), "Loop reads draft changes next cycle.");
            Field(view, "startedAt", EditorApplication.timeSinceStartup - 1);
            using (var so = new SerializedObject(entry))
            { so.FindProperty("cameraShakeDisabled").boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
            Call(view, "Tick"); Assert.That(view.IsRunning, Is.False);
            EditorJsonUtility.FromJsonOverwrite(before, entry);
            view.Play(false); Field(view, "startedAt", EditorApplication.timeSinceStartup - 1); Call(view, "Tick");
            Assert.That(view.IsRunning, Is.False);
            Assert.That(view.PreviewCamera.transform.position, Is.EqualTo(source.transform.position));
            Assert.That(EditorJsonUtility.ToJson(entry), Is.EqualTo(before));
            var camera = view.PreviewCamera; var texture = view.PreviewTexture;
            Call(view, "PlayModeChanged", PlayModeStateChange.ExitingEditMode);
            Assert.That(camera == null && texture == null, Is.True);
            view.MatchCamera(source); camera = view.PreviewCamera;
            view.Close(); Assert.That(camera == null, Is.True);
        }
        finally { if (view) view.Close(); }
    }
}
#endif
