#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZLZ.AnimeShader;

public sealed class SceneDirtyRegressionTests
{
    Scene scene;
    Scene previousScene;
    string scenePath;

    [SetUp]
    public void SetUp()
    {
        previousScene = SceneManager.GetActiveScene();
        scenePath = "Assets/__SceneDirtyRegression_" + Guid.NewGuid().ToString("N") + ".unity";
        // Test Runner supplies an untitled scene and restores the user's scene setup.
        // Unity cannot open another scene additively until that test scene is saved.
        var mode = NewSceneMode.Additive;
        if (string.IsNullOrEmpty(previousScene.path))
            mode = NewSceneMode.Single;
        scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
    }

    [TearDown]
    public void TearDown()
    {
        if (scene.IsValid() && scene.isLoaded)
        {
            if (SceneManager.sceneCount == 1)
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            else
                EditorSceneManager.CloseScene(scene, true);
        }
        if (previousScene.IsValid() && previousScene.isLoaded)
            SceneManager.SetActiveScene(previousScene);
        if (!string.IsNullOrEmpty(scenePath))
            AssetDatabase.DeleteAsset(scenePath);
    }

    [Test]
    public void UnchangedHeadBindingDoesNotDirtySavedScene()
    {
        var dashboard = CreateDashboard();
        SaveBaseline();

        Validate(dashboard);
        Validate(dashboard);

        Assert.That(scene.isDirty, Is.False, "Repeated validation must not request another scene save.");
    }

    [Test]
    public void ChangedHeadBindingStillSynchronizesAndMarksSceneDirty()
    {
        var dashboard = CreateDashboard();
        var replacement = new GameObject("Replacement Head");
        SceneManager.MoveGameObjectToScene(replacement, scene);
        dashboard.headBone = replacement.transform;
        SaveBaseline();

        Validate(dashboard);

        Assert.That(dashboard.GetComponent<ZLZ_HeadDirectionBinder>().headBone,
            Is.SameAs(replacement.transform));
        Assert.That(scene.isDirty, Is.True, "A real reference change must still be saved.");
    }

    [Test]
    public void ReimportingTestChainPrefabDoesNotDirtySavedScene()
    {
        const string prefabPath = "Assets/Prefab/Test_Modlue/Test_Chain.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Assert.That(prefab, Is.Not.Null);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Assert.That(instance.GetComponentInChildren<ZLZ_CharacterDashboard>(true), Is.Not.Null);
        SaveBaseline();

        AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);

        Assert.That(scene.isDirty, Is.False, "Reimporting an unchanged prefab must not dirty its scene.");
    }

    ZLZ_CharacterDashboard CreateDashboard()
    {
        var actor = new GameObject("Head Binding Test");
        SceneManager.MoveGameObjectToScene(actor, scene);
        var dashboard = actor.AddComponent<ZLZ_CharacterDashboard>();
        dashboard.headBone = actor.transform;
        dashboard.GetComponent<ZLZ_HeadDirectionBinder>().headBone = actor.transform;
        return dashboard;
    }

    void SaveBaseline()
    {
        Assert.That(EditorSceneManager.SaveScene(scene, scenePath), Is.True);
        Assert.That(scene.isDirty, Is.False);
    }

    static void Validate(ZLZ_CharacterDashboard dashboard)
    {
        typeof(ZLZ_CharacterDashboard).GetMethod("OnValidate",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dashboard, null);
    }
}
#endif
