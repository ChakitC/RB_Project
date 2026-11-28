#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ThreeBeatParryTestAuthoring
{
    public const string Folder = "Assets/Tests/DefensiveParry/ThreeBeat";
    public const string ScenePath = Folder + "/RectorThreeBeatParry.unity";
    const string HeavyPath = "Assets/Data/Combat/MeleeSkills/ef78d3c80f0621e49a6b64aeab7f4a83_72a785bedb9b40cc8be7e7e656340dbf.asset";

    [MenuItem("Tools/RB/Defensive Parry/Create or Upgrade Three Beat Test")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        RectorThreeBeatSkillAuthoring.Build();
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(DefensiveParryTestSceneBuilder.Folder, "ThreeBeat");
        var beats = new[] {
            CopySkill(DefensiveParryProductionAuthoring.SkillPath, "01_Charge", true, false),
            CopySkill(HeavyPath, "02_Melee", false, false),
            CopySkill(HeavyPath, "03_Finisher", false, true)
        };
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null && !AssetDatabase.CopyAsset(DefensiveParryTestSceneBuilder.ScenePath, ScenePath))
            throw new InvalidOperationException("Could not copy the test arena.");
        var original = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.IsValid() && scene.isLoaded;
        if (opened && scene.isDirty) throw new InvalidOperationException("Save the Three Beat scene first.");
        if (!opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var harness = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DefensiveParryTestHarness>(true)).Single();
            harness.rectorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefensiveParryProductionAuthoring.RectorPath);
            harness.chargeSkill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(RectorThreeBeatSkillAuthoring.SkillPath);
            harness.startDistance = 4f;
            if (harness.SelectedEnemy != null)
                harness.SelectedEnemy.skills = harness.SelectedEnemy.skills.Concat(new[] { harness.chargeSkill }).Distinct().ToArray();
            harness.autoParry = false; harness.pauseAutomaticCombat = true;
            var controller = harness.GetComponent<ThreeBeatParryTestController>() ?? harness.gameObject.AddComponent<ThreeBeatParryTestController>();
            controller.beats = beats; controller.meleeDistance = 2.8f; controller.recoveryGap = .35f;
            controller.enabled = false;
            // Keep the original missed-hit knockback while providing room for three misses.
            var surface = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Unity.AI.Navigation.NavMeshSurface>(true)).Single();
            surface.transform.localScale = new Vector3(40f, .5f, 60f);
            string navPath = Folder + "/ArenaNavMesh.asset";
            var nav = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(navPath);
            if (nav == null)
            {
                surface.RemoveData(); surface.navMeshData = null;
                surface.BuildNavMesh();
                AssetDatabase.CreateAsset(surface.navMeshData, navPath);
            }
            else { surface.RemoveData(); surface.navMeshData = nav; surface.AddData(); }
            EditorUtility.SetDirty(surface);
            EditorUtility.SetDirty(harness); EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save Three Beat arena.");
        }
        finally
        {
            if (!opened) EditorSceneManager.CloseScene(scene, true);
            if (original.IsValid() && original.isLoaded) SceneManager.SetActiveScene(original);
        }
    }

    static SkillDefinition CopySkill(string source, string name, bool charge, bool final)
    {
        string path = Folder + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<SkillDefinition>(path) == null && !AssetDatabase.CopyAsset(source, path))
            throw new InvalidOperationException("Could not copy " + source);
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
        if (skill.payload == null || AssetDatabase.GetAssetPath(skill.payload) != path)
            throw new InvalidOperationException("Test skill must own its payload: " + path);
        var original = AssetDatabase.LoadAssetAtPath<SkillDefinition>(source);
        skill.defensiveParry = original.defensiveParry.Copy();
        var settings = skill.defensiveParry;
        settings.mode = charge ? DefensiveParryMode.TimedApproach : DefensiveParryMode.Contact;
        settings.windupSeconds = charge ? 1f : 0f;
        settings.slideDistance = 1.5f; settings.slideSeconds = .35f;
        settings.windows = new[] { new DefensiveParryWindow {
            startNormalized = charge ? 0f : original.defensiveParry.windowStartNormalized,
            // Heavy Hit_On is at .7198 and Hit_Off at .7878; Contact must remain
            // open through contact, not close at the source asset's .7063.
            endNormalized = charge ? .2345f : .80f,
            hitboxSteps = new[] { 0 },
            onSuccess = final ? DefensiveParryOutcome.InterruptSkill : DefensiveParryOutcome.ContinueSkill
        }};
        var serialized = new SerializedObject(skill);
        serialized.FindProperty("displayName").stringValue = "Three Beat " + name;
        serialized.FindProperty("skillId").stringValue = "test.threebeat." + name;
        // External Skill execution uses skill damage, unlike the source basic-melee entry.
        serialized.FindProperty("baseDamage").floatValue = 100f;
        serialized.FindProperty("baseCooldown").floatValue = 0f;
        if (charge)
        {
            // Skill 1's source clip contains later swings. Retain only its charge
            // segment/events so this fixture presents exactly three attacks.
            var times = serialized.FindProperty("skillClip._Events._NormalizedTimes");
            times.arraySize = 4;
            times.GetArrayElementAtIndex(0).floatValue = .11291548f;
            times.GetArrayElementAtIndex(1).floatValue = .11657459f;
            times.GetArrayElementAtIndex(2).floatValue = .17460591f;
            times.GetArrayElementAtIndex(3).floatValue = .25f;
            serialized.FindProperty("skillClip._Events._Names").arraySize = 3;
            var vfx = serialized.FindProperty("skillVfxEvents");
            for (int i = vfx.arraySize - 1; i >= 0; i--)
                if (vfx.GetArrayElementAtIndex(i).FindPropertyRelative("cueIndex").intValue > 0)
                    vfx.DeleteArrayElementAtIndex(i);
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (!skill.TryFindPayload(out PrefabHitboxSkillPayloadDef hitbox) ||
            AssetDatabase.GetAssetPath(hitbox) != AssetDatabase.GetAssetPath(skill))
            throw new InvalidOperationException("Expected an embedded Hitbox on the sample.");
        var payload = new SerializedObject(hitbox);
        payload.FindProperty("steps").arraySize = 1;
        payload.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(hitbox); EditorUtility.SetDirty(skill);
        AssetDatabase.SaveAssetIfDirty(hitbox); AssetDatabase.SaveAssetIfDirty(skill);
        return skill;
    }
}
#endif
