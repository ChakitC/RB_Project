#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed partial class AnimationTimelineAuthoringTests
{
    SkillAnimationVfxEditorWindow PreviewWindow()
    {
        var selection = Selection.objects;
        Selection.objects = System.Array.Empty<Object>();
        var window = CreateTestWindow();
        Call(window, "OnDisable");
        Field(window, "previewCameraWithTimeline", false);
        Selection.objects = selection;
        return window;
    }

    GameObject PreviewPrefab(out Material material)
    {
        var root = Track(new GameObject("Preview character"));
        root.AddComponent<Animator>();
        new GameObject("root").transform.SetParent(root.transform, false);
        var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mesh.transform.SetParent(root.transform, false);
        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        AssetDatabase.CreateAsset(material, folder + "/Character.mat");
        mesh.GetComponent<Renderer>().sharedMaterial = material;
        var child = Track(new GameObject("Nested character part"));
        var nested = PrefabUtility.SaveAsPrefabAsset(child, folder + "/Nested.prefab");
        PrefabUtility.InstantiatePrefab(nested, root.transform);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, folder + "/Character.prefab");
        Object.DestroyImmediate(root); Object.DestroyImmediate(child);
        return prefab;
    }

    [Test]
    public void TimelineCharacterPreviewSaveOnlyChangesSkill()
    {
        var skill = Skill(); var prefab = PreviewPrefab(out var material);
        string effectPath = AssetDatabase.GetAssetPath(Prefab());
        var effectBytes = File.ReadAllBytes(effectPath);
        var prefabBytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(prefab));
        var materialBytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(material));
        var window = PreviewWindow();
        // The native runner can own an unsaved Untitled scene; Unity rejects
        // opening another scene additively in that state. Observe its dirty flag
        // directly: preview authoring must not modify the existing main scene.
        var main = SceneManager.GetActiveScene();
        bool dirty = main.isDirty;
        try
        {
            Assert.That(window.OpenCharacterPreview(prefab, skill), Is.True);
            var stage = Field<TimelineCharacterPreviewStage>(window, "characterPreviewStage");
            Assert.That(StageUtility.GetCurrentStage(), Is.SameAs(stage));
            Assert.That(PrefabStageUtility.GetCurrentPrefabStage(), Is.Null);
            Assert.That(EditorSceneManager.IsPreviewScene(stage.scene), Is.True);
            foreach (var transform in stage.character.GetComponentsInChildren<Transform>(true))
                Assert.That(PrefabUtility.IsPartOfPrefabInstance(transform), Is.False);
            stage.character.transform.position = new Vector3(4, 5, 6);
            var copy = stage.character.GetComponentInChildren<Renderer>().sharedMaterial;
            Assert.That(copy, Is.Not.SameAs(material)); copy.color = Color.magenta;
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            Assert.That(draft, Is.Not.Null, "Preview must initialize its draft before returning.");
            Assert.That(draft.Working(skill), Is.Not.Null, "Preview draft must own the requested skill: " + draft.root);
            draft.Working(skill).skillClip.Speed = 1.75f;
            var tool = Field<SetAnimationVfxData>(window, "authoringTarget");
            tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { AssetDatabase.LoadAssetAtPath<GameObject>(effectPath) });
            var entry = tool.GetComponentInChildren<SkillVfxAuthoringEntry>(true);
            var cue = entry.CreateAnimationData(); cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
            entry.Configure(cue);
            entry.GetPlacementTransform().localPosition = new Vector3(.25f, .5f, .75f);
            Field(window, "hitboxMode", true); Field(window, "normalizedTime", .4f);
            Assert.That(window.TryAddHitAtPlayhead(out var addError), Is.True, addError);
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            Assert.That(skill.skillClip.Speed, Is.EqualTo(1.75f));
            Assert.That(skill.SkillVfxEvents.Count, Is.EqualTo(1));
            Assert.That(skill.SkillVfxEvents[0].localPosition, Is.EqualTo(new Vector3(.25f, .5f, .75f)));
            Assert.That(skill.payload, Is.InstanceOf<PrefabHitboxSkillPayloadDef>());
            Assert.That(AssetDatabase.GetAssetPath(skill.payload), Is.EqualTo(AssetDatabase.GetAssetPath(skill)));
            Assert.That(File.ReadAllBytes(AssetDatabase.GetAssetPath(prefab)), Is.EqualTo(prefabBytes));
            Assert.That(File.ReadAllBytes(AssetDatabase.GetAssetPath(material)), Is.EqualTo(materialBytes));
            Assert.That(File.ReadAllBytes(effectPath), Is.EqualTo(effectBytes));
            Assert.That(main.isDirty, Is.EqualTo(dirty));
            var clone = stage.character;
            StageUtility.GoToMainStage();
            Assert.That(clone == null, Is.True);
            Assert.That(copy == null, Is.True);
            Assert.That(window.HasCharacterPreview, Is.False);
        }
        finally
        {
            window.CloseCharacterPreview();
        }
    }

    [Test]
    public void TimelineCharacterPreviewRetainsUnsavedDraftWhenLeavingStage()
    {
        var skill = Skill(); var prefab = PreviewPrefab(out _); var window = PreviewWindow();
        string effectPath = AssetDatabase.GetAssetPath(Prefab());
        try
        {
            Assert.That(window.OpenCharacterPreview(prefab, skill), Is.True);
            var stage = Field<TimelineCharacterPreviewStage>(window, "characterPreviewStage");
            var clone = stage.character;
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            Assert.That(draft, Is.Not.Null, "Preview must initialize its draft before returning.");
            Assert.That(draft.Working(skill), Is.Not.Null, "Preview draft must own the requested skill: " + draft.root);
            draft.Working(skill).skillClip.Speed = 1.5f;
            var tool = Field<SetAnimationVfxData>(window, "authoringTarget");
            tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { AssetDatabase.LoadAssetAtPath<GameObject>(effectPath) });
            var entry = tool.GetComponentInChildren<SkillVfxAuthoringEntry>(true);
            var cue = entry.CreateAnimationData(); cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
            entry.Configure(cue);
            entry.GetPlacementTransform().localPosition = Vector3.up * .8f;
            StageUtility.GoToMainStage();
            Assert.That(clone != null, Is.True);
            Assert.That(Field<GameObject>(window, "detachedPreviewCharacter"), Is.SameAs(clone));
            var holdingScene = clone.scene;
            Assert.That(EditorSceneManager.IsPreviewScene(holdingScene), Is.True);
            Assert.That((bool)Call(window, "ReopenCharacterPreview", new object[] { null }), Is.True);
            Assert.That(Field<TimelineCharacterPreviewStage>(window, "characterPreviewStage").character, Is.SameAs(clone));
            Assert.That(holdingScene.IsValid(), Is.False);
            Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
            Assert.That(draft.Working(skill).skillClip.Speed, Is.EqualTo(1.5f));
            Assert.That(entry.GetPlacementTransform().localPosition, Is.EqualTo(Vector3.up * .8f));
            StageUtility.GoToMainStage();
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            Assert.That(skill.skillClip.Speed, Is.EqualTo(1.5f));
            Assert.That(skill.SkillVfxEvents[0].localPosition, Is.EqualTo(Vector3.up * .8f));
            window.CloseCharacterPreview();
            Assert.That(clone == null, Is.True);
        }
        finally { window.CloseCharacterPreview(); }
    }

    [Test]
    public void TimelineCharacterPreviewReusesCloneAndRejectsOtherTargets()
    {
        var skill = Skill(); var prefab = PreviewPrefab(out _); var window = PreviewWindow();
        try
        {
            Assert.That(window.OpenCharacterPreview(prefab, skill), Is.True);
            var stage = Field<TimelineCharacterPreviewStage>(window, "characterPreviewStage");
            var authoring = Field<SetAnimationVfxData>(window, "authoringTarget");
            var next = Skill();
            Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.False, "A new preview must not inherit prefab authoring changes.");
            Assert.That(window.OpenCharacterPreview(prefab, next), Is.True);
            Assert.That(Field<TimelineCharacterPreviewStage>(window, "characterPreviewStage"), Is.SameAs(stage));
            Assert.That(authoring.TimelineSourceAsset, Is.SameAs(next));
            var other = Track(new GameObject("Unrelated authoring target")).AddComponent<SetAnimationVfxData>();
            Call(window, "SetAuthoringTarget", other);
            Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.SameAs(other));
            Assert.That(window.HasCharacterPreview, Is.False);
            Assert.That(stage == null, Is.True);
        }
        finally { window.CloseCharacterPreview(); }
    }

    [TestCase(0, false, false)]
    [TestCase(1, false, false)]
    [TestCase(2, false, false)]
    [TestCase(0, true, false)]
    [TestCase(1, true, false)]
    [TestCase(2, true, false)]
    [TestCase(0, false, true)]
    [TestCase(1, false, true)]
    [TestCase(2, false, true)]
    [TestCase(0, true, true)]
    [TestCase(1, true, true)]
    [TestCase(2, true, true)]
    public void TimelineCharacterPreviewSelectionConfirmsAndSwitches(int choice, bool hidden, bool needsSetup)
    {
        var skill = Skill(); var prefab = PreviewPrefab(out _); var window = PreviewWindow();
        var other = Track(new GameObject("Next character"));
        other.AddComponent<Animator>();
        if (!needsSetup) other.AddComponent<SetAnimationVfxData>();
        var unrelated = Track(new GameObject("Unrelated selection"));
        var selection = Selection.objects;
        float originalSpeed = skill.skillClip.Speed;
        try
        {
            Assert.That(window.OpenCharacterPreview(prefab, skill), Is.True);
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            var previous = Field<SetAnimationVfxData>(window, "authoringTarget");
            draft.Working(skill).skillClip.Speed = 1.75f;
            if (hidden) StageUtility.GoToMainStage();
            int prompts = 0;
            window.confirmTimelineChanges = () => { prompts++; return choice; };
            Field(window, "selectionLocked", false);
            Selection.activeGameObject = unrelated;
            Call(window, "OnSelectionChanged");
            Assert.That(prompts, Is.Zero);
            Field(window, "selectionLocked", true);
            Selection.activeGameObject = other;
            Call(window, "OnSelectionChanged");
            Assert.That(prompts, Is.Zero);
            Field(window, "selectionLocked", false);
            Call(window, "OnSelectionChanged");
            Assert.That(prompts, Is.EqualTo(1));
            Assert.That(skill.skillClip.Speed, Is.EqualTo(choice == 0 ? 1.75f : originalSpeed));
            if (choice == 1)
            {
                Assert.That(window.HasCharacterPreview, Is.True);
                Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.SameAs(previous));
                Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
                Assert.That(draft.Working(skill).skillClip.Speed, Is.EqualTo(1.75f));
                if (needsSetup) Assert.That(other.GetComponent<SetAnimationVfxData>(), Is.Null);
            }
            else
            {
                Assert.That(window.HasCharacterPreview, Is.False);
                Assert.That(previous == null, Is.True);
                Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.SameAs(other.GetComponent<SetAnimationVfxData>()));
                Assert.That(other.GetComponent<SetAnimationVfxData>(), Is.Not.Null);
            }
        }
        finally { window.CloseCharacterPreview(); Selection.objects = selection; }
    }

    [Test]
    public void TimelineCharacterPreviewAiresSamplesWithoutChangingPrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Charactor/Aires.prefab");
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Aires/Aires_Skill_1.asset");
        var bytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(prefab));
        string original = EditorJsonUtility.ToJson(skill);
        var window = PreviewWindow();
        try
        {
            Assert.That(window.OpenCharacterPreview(prefab, skill), Is.True);
            Assert.That(Call(window, "GetPreviewAnimator"), Is.Not.Null);
            Field(window, "normalizedTime", .45f);
            Call(window, "SampleMainAtPlayhead");
            Assert.That(PrefabStageUtility.GetCurrentPrefabStage(), Is.Null);
            Assert.That(File.ReadAllBytes(AssetDatabase.GetAssetPath(prefab)), Is.EqualTo(bytes));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally { window.CloseCharacterPreview(); }
    }
}
#endif
