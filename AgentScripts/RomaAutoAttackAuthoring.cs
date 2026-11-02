using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class RomaAutoAttackAuthoring
{
    const string Fbx = "Assets/Animation/Ch_Roma_Anim/Test Auto Attack/Roma_AutoAttack_Test.fbx";
    const string Profile = "Assets/Data/Animation/Roma/Roma_AnimProfile.asset";
    const string Output = "../BuildArtifacts/RomaAutoAttack";

    public static string PrepareTimeline()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Timeline authoring requires Edit Mode.");
        const string folder = "Assets/Tests/RomaAutoAttack";
        const string path = folder + "/Roma_AutoAttack_Timeline.prefab";
        var combo = AssetDatabase.LoadAssetAtPath<SkillDefinition>(
            "Assets/Data/Combat/ComboSkills/Roma_AutoAttack_Test_Combo.asset");
        if (combo == null || !combo.ValidateMelee(out _)) throw new InvalidOperationException("Missing valid Roma combo.");
        foreach (var existing in Resources.FindObjectsOfTypeAll<SkillAnimationVfxEditorWindow>())
            if (existing.hasUnsavedChanges) throw new InvalidOperationException("Preserve the existing Timeline draft before switching.");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Tests", "RomaAutoAttack");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("Roma Auto Attack Timeline");
                root.tag = "EditorOnly";
                SceneManager.MoveGameObjectToScene(root, scene);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Charactor/Roma.prefab"), scene);
                model.transform.SetParent(root.transform, false);
                var tool = SkillHitboxCharacterSetup.PrepareModel(model);
                tool.SetTimelineSource(combo, combo.GetMeleeStep(0).EntryId);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save Roma authoring prefab.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        var stage = PrefabStageUtility.OpenPrefab(path);
        if (stage == null) throw new InvalidOperationException("Prefab Mode was not opened.");
        var target = stage.prefabContentsRoot.GetComponentInChildren<SetAnimationVfxData>(true);
        Selection.activeGameObject = target.gameObject;
        SkillAnimationVfxEditorWindow.OpenForSkill(combo, combo.GetMeleeStep(0).EntryId);
        var window = EditorWindow.GetWindow<SkillAnimationVfxEditorWindow>();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        bool bound = (bool)typeof(SkillAnimationVfxEditorWindow).GetMethod("TryBindInspectorRequest", flags)
            .Invoke(window, new object[] { target, null });
        if (!bound) throw new InvalidOperationException("Could not bind Roma Timeline.");
        SceneView.lastActiveSceneView?.FrameSelected();
        window.Show();
        window.Focus();
        return path + " is open in Prefab Mode, bound to the runtime combo's first Action.";
    }

    public static object InspectTimelineStep(int index)
    {
        var combo = AssetDatabase.LoadAssetAtPath<SkillDefinition>(
            "Assets/Data/Combat/ComboSkills/Roma_AutoAttack_Test_Combo.asset");
        var window = Resources.FindObjectsOfTypeAll<SkillAnimationVfxEditorWindow>().Single();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var type = typeof(SkillAnimationVfxEditorWindow);
        if (window.hasUnsavedChanges) throw new InvalidOperationException("Pending Timeline draft.");
        var entry = combo.GetMeleeStep(index);
        type.GetMethod("SetSourceSelection", flags).Invoke(window, new object[] { combo, entry.EntryId });
        var source = (IAnimationVfxTimelineSource)type.GetMethod("GetSource", flags).Invoke(window, null);
        type.GetMethod("EnsureTimelineHitboxSession", flags).Invoke(window, new object[] { source });
        type.GetMethod("ScrubTo", flags).Invoke(window, new object[] { .6f });
        type.GetMethod("PerformPendingScrubSample", flags).Invoke(window, null);
        var issues = new System.Collections.Generic.List<string>();
        source.CollectValidationIssues(issues);
        window.Repaint();
        return new { step = index + 1, source.DisplayName, clip = source.Transition.Clip.name,
            lanes = source.Lanes.Select(l => l.Label).ToArray(), chainWindow = source.RangeValue.ToString(),
            animator = ((Animator)type.GetMethod("GetPreviewAnimator", flags).Invoke(window, null))?.name,
            markers = SkillTimelineMarkerAudit.ReadMarkers(entry.executionSkill).Select(m => new { m.RawName, m.NormalizedTime }).ToArray(),
            issues, pending = type.GetMethod("HasPendingAuthoringChanges", flags).Invoke(window, null) };
    }

    public static string Configure()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Configure outside Play Mode.");
        Directory.CreateDirectory(Output);
        var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>(Profile);
        string templatePath = "Assets/Data/Combat/MeleeSkills/d16447a5b5fa9274b8bf020390af7750_a8e1449a4bae41d2b9a67ba90b235ab6.asset";
        var template = AssetDatabase.LoadAssetAtPath<SkillDefinition>(templatePath);
        var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>()
            .Where(c => c.name.Contains("Action_")).OrderBy(c => c.name).ToArray();
        var imported = ((ModelImporter)AssetImporter.GetAtPath(Fbx)).clipAnimations.OrderBy(c => c.name).ToArray();
        if (clips.Length != 3 || imported.Length != 3) throw new InvalidOperationException("Expected three authored Actions.");
        string folder = "Assets/Data/Combat/MeleeSkills/RomaAutoAttack";
        string comboPath = "Assets/Data/Combat/ComboSkills/Roma_AutoAttack_Test_Combo.asset";
        if (AssetDatabase.LoadAssetAtPath<SkillDefinition>(comboPath) != null)
            throw new InvalidOperationException("Trial assets already exist; inspect before rerunning.");
        if (!File.Exists(Output + "/Roma_AnimProfile.before.asset")) File.Copy(Profile, Output + "/Roma_AnimProfile.before.asset");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Data/Combat/MeleeSkills", "RomaAutoAttack");
        var skills = new SkillDefinition[3];
        float[] hitStartFrames = { 6f, 31f, 62f };
        float[] hitEndFrames = { 14f, 54f, 100f };
        for (int i = 0; i < 3; i++)
        {
            var skill = UnityEngine.Object.Instantiate(template);
            skill.name = "Roma_AutoAttack_Action" + (i + 1);
            skill.displayName = "Roma Auto Attack / Action " + (i + 1);
            skill.skillId = "melee.roma.auto_attack.action_" + (i + 1);
            skill.description = "Trial basic attack using the authored Roma_AutoAttack_Test Action " + (i + 1) + ".";
            skill.baseCastTime = 0f;
            skill.skillClip = new Animancer.ClipTransition { Clip = clips[i], Speed = 1f, FadeDuration = .04f, NormalizedStartTime = 0f };
            skill.skillClip.SerializedEvents = new Animancer.AnimancerEvent.Sequence.Serializable();
            float span = imported[i].lastFrame - imported[i].firstFrame;
            AddEvent(skill, (hitStartFrames[i] - imported[i].firstFrame) / span, CombatTimelineEventName.HitStart);
            AddEvent(skill, (hitEndFrames[i] - imported[i].firstFrame) / span, CombatTimelineEventName.HitEnd);
            var payload = UnityEngine.Object.Instantiate((PrefabHitboxSkillPayloadDef)template.payload);
            payload.name = "Roma Action " + (i + 1) + " Hitboxes";
            skill.payload = payload;
            AssetDatabase.CreateAsset(skill, folder + "/" + skill.name + ".asset");
            AssetDatabase.AddObjectToAsset(payload, skill);
            EditorUtility.SetDirty(payload);
            EditorUtility.SetDirty(skill);
            AssetDatabase.SaveAssetIfDirty(skill);
            skills[i] = skill;
        }
        var combo = ScriptableObject.CreateInstance<SkillDefinition>();
        combo.name = "Roma_AutoAttack_Test_Combo";
        combo.displayName = "Roma Auto Attack Test (3 Actions)";
        combo.skillId = "combo.roma.auto_attack_test";
        combo.tags = SkillTag.Melee;
        combo.comboEnabled = true;
        combo.baseManaCost = 0;
        combo.description = "Click Light: Action 1, Action 2, Action 3. Preserves the imported Action frame ranges.";
        var serialized = new SerializedObject(combo);
        var steps = serialized.FindProperty("comboSteps");
        steps.arraySize = 3;
        var windows = new[] { new Vector2(14f / 17f, .99f), new Vector2(41f / 46f, .99f), Vector2.zero };
        for (int i = 0; i < 3; i++)
        {
            var step = steps.GetArrayElementAtIndex(i);
            step.FindPropertyRelative("executionSkill").objectReferenceValue = skills[i];
            step.FindPropertyRelative("entryId").stringValue = Guid.NewGuid().ToString("N");
            step.FindPropertyRelative("chainWindowN").vector2Value = windows[i];
            step.FindPropertyRelative("dropBufferOnWindowExpire").boolValue = true;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (!combo.ValidateMelee(out var error)) throw new InvalidOperationException(error);
        AssetDatabase.CreateAsset(combo, comboPath);
        AssetDatabase.SaveAssetIfDirty(combo);
        Undo.RecordObject(profile, "Try Roma three-action basic attack");
        profile.lightMeleeSkill = combo;
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssetIfDirty(profile);
        return comboPath + " assigned to Roma Light. Imported frame ranges and Milano are unchanged.";
    }

    static void AddEvent(SkillDefinition skill, float time, CombatTimelineEventName name)
    {
        var eventName = Animancer.StringAsset.Find(CombatTimelineEventNames.ToStringReference(name), out _);
        if (!eventName) throw new InvalidOperationException("Missing timeline event " + name);
        skill.skillClip.SerializedEvents.AddEvent(Mathf.Clamp01(time), name: eventName);
    }

    public static string StartLiveTrial()
    {
        var harness = UnityEngine.Object.FindAnyObjectByType<DefensiveParryTestHarness>();
        if (!Application.isPlaying || harness == null || harness.IsResetting)
            throw new InvalidOperationException("TestSkill must be ready in Play Mode.");
        harness.StartCoroutine(LiveTrial(harness));
        return "Started three-action input trial; evidence will be written to " + Output;
    }

    static IEnumerator LiveTrial(DefensiveParryTestHarness harness)
    {
        Directory.CreateDirectory(Output);
        var report = new StringBuilder();
        var player = harness.Player;
        var enemy = harness.Rector;
        var keyboard = InputSystem.AddDevice<Keyboard>("RomaAutoAttackTrialKeyboard");
        var action = new InputAction("Roma trial click", InputActionType.Button, "<Keyboard>/f12");
        var handler = player.GetComponentInChildren<PlayerInputHandler>(true);
        var settings = InputSystem.settings;
        var oldBackground = settings.backgroundBehavior;
        var oldEditor = settings.editorInputBehaviorInPlayMode;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        action.performed += handler.OnFire;
        action.canceled += handler.OnFire;
        action.Enable();
        bool success = true;
        try
        {
            harness.SetTestControlsOpen(false);
            enemy.transform.position = player.transform.position + player.transform.forward * 1.4f;
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(.25f);
            float hp = enemy.HealthSystem.currentHealth;
            int ammo = player.WeaponSystem.CurrentAmmo;
            for (int step = 0; step < 3; step++)
            {
                InputState.Change(keyboard, new KeyboardState());
                yield return null;
                InputState.Change(keyboard, new KeyboardState(Key.F12));
                double deadline = Time.realtimeSinceStartupAsDouble + 4;
                while ((!player.MeleeController.IsComboActive || player.AnimBrain.CurrentMeleeStepIndex != step) &&
                    Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                var state = player.Visual.animancer.Layers[0].CurrentState;
                bool matched = player.MeleeController.IsComboActive && player.AnimBrain.CurrentMeleeStepIndex == step &&
                    state?.Clip?.name == "Roma_AutoAttack_Test Action_" + (step + 1);
                success &= matched;
                report.AppendLine($"{(matched ? "PASS" : "FAIL")} step={step + 1} clip={state?.Clip?.name} root={player.transform.position}");
                if (!matched) break;
                yield return new WaitForSeconds(state.Clip.length * .55f);
                CaptureCamera(Output + "/live-action-" + (step + 1) + ".png");
                report.AppendLine($"sample step={step + 1} normalized={state.NormalizedTime:F3} root={player.transform.position} enemyHP={enemy.HealthSystem.currentHealth:F2}");
            }
            InputState.Change(keyboard, new KeyboardState());
            double end = Time.realtimeSinceStartupAsDouble + 6;
            while (player.MeleeController.IsComboActive && Time.realtimeSinceStartupAsDouble < end) yield return null;
            success &= !player.MeleeController.IsComboActive && player.WeaponSystem.CurrentAmmo == ammo;
            report.AppendLine($"ended={!player.MeleeController.IsComboActive} ammo={ammo}->{player.WeaponSystem.CurrentAmmo} enemyHP={hp:F2}->{enemy.HealthSystem.currentHealth:F2} playerRoot={player.transform.position}");
            report.AppendLine(success ? "PASS three-action live trial" : "FAIL three-action live trial");
        }
        finally
        {
            action.Disable();
            action.Dispose();
            InputSystem.RemoveDevice(keyboard);
            settings.backgroundBehavior = oldBackground;
            settings.editorInputBehaviorInPlayMode = oldEditor;
            File.WriteAllText(Output + "/live-trial.txt", report.ToString());
            harness.ResetTrial();
            harness.SetTestControlsOpen(false);
        }
    }

    static void CaptureCamera(string path)
    {
        var camera = Camera.main;
        var previous = camera.targetTexture;
        var active = RenderTexture.active;
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            rt.Create();
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previous;
            RenderTexture.active = active;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }

    public static string Preview()
    {
        Directory.CreateDirectory(Output);
        var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>()
            .Where(c => c.name.Contains("Action_")).OrderBy(c => c.name).ToArray();
        var scene = EditorSceneManager.NewPreviewScene();
        var oldTarget = RenderTexture.active;
        RenderTexture rt = null;
        Texture2D sheet = null, tile = null;
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Charactor/Roma.prefab"), scene);
            foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            var animator = model.GetComponentInChildren<Animator>();
            if (animator) animator.enabled = false;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            var baked = skins.Select(s =>
            {
                var go = new GameObject("Baked " + s.name, typeof(MeshFilter), typeof(MeshRenderer));
                SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.SetParent(s.transform, false);
                go.GetComponent<MeshRenderer>().sharedMaterials = s.sharedMaterials;
                var mesh = new Mesh();
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                s.enabled = false;
                return mesh;
            }).ToArray();
            var cameraObject = new GameObject("Pose preview camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>();
            camera.scene = scene;
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 1.65f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .14f, .18f);
            var lightObject = new GameObject("Pose preview light", typeof(Light));
            SceneManager.MoveGameObjectToScene(lightObject, scene);
            lightObject.transform.rotation = Quaternion.Euler(35, -30, 0);
            lightObject.GetComponent<Light>().type = LightType.Directional;
            lightObject.GetComponent<Light>().intensity = 1.5f;
            const int cell = 320;
            rt = new RenderTexture(cell, cell, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            camera.targetTexture = rt;
            tile = new Texture2D(cell, cell, TextureFormat.RGB24, false);
            sheet = new Texture2D(cell * 5, cell * clips.Length, TextureFormat.RGB24, false);
            float[] times = { .05f, .25f, .5f, .75f, .95f };
            for (int row = 0; row < clips.Length; row++)
                for (int col = 0; col < times.Length; col++)
                {
                    clips[row].SampleAnimation(model, clips[row].length * times[col]);
                    model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    for (int index = 0; index < skins.Length; index++) skins[index].BakeMesh(baked[index]);
                    int bodyIndex = Array.FindIndex(skins, s => s.name == "Roma_Body");
                    var center = bodyIndex >= 0
                        ? skins[bodyIndex].transform.TransformPoint(baked[bodyIndex].bounds.center)
                        : Vector3.up;
                    camera.transform.position = center + new Vector3(2.2f, 1.3f, 4.2f);
                    camera.transform.LookAt(center);
                    camera.Render();
                    RenderTexture.active = rt;
                    tile.ReadPixels(new Rect(0, 0, cell, cell), 0, 0);
                    tile.Apply();
                    sheet.SetPixels(col * cell, (clips.Length - 1 - row) * cell, cell, cell, tile.GetPixels());
                }
            sheet.Apply();
            File.WriteAllBytes(Output + "/poses.png", sheet.EncodeToPNG());
            foreach (var mesh in baked) UnityEngine.Object.DestroyImmediate(mesh);
            return Path.GetFullPath(Output + "/poses.png") + " (rows Action 1/2/3; columns 5/25/50/75/95 percent)";
        }
        finally
        {
            RenderTexture.active = oldTarget;
            if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            if (tile) UnityEngine.Object.DestroyImmediate(tile);
            if (sheet) UnityEngine.Object.DestroyImmediate(sheet);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
