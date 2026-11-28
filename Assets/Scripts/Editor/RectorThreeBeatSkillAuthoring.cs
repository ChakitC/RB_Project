#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// One ordinary execution Skill: its clip, payload and three Parry windows live in one asset.
public static class RectorThreeBeatSkillAuthoring
{
    public const string SkillPath = "Assets/Data/Skills/Enemies/Rector/Rector_ThreeBeat_Parry.asset";
    const float Duration = 5.7f;
    static readonly float[] SourceTimes = { 0f, .175f, .27f, .447f, .536f, .741f, 1f };
    static readonly float[] TargetTimes = { 0f, .5f, 2f, 2.8f, 4.3f, 5.1f, Duration };

    static float Remap(float normalized)
    {
        for (int i = 1; i < SourceTimes.Length; i++)
            if (normalized <= SourceTimes[i]) return Mathf.LerpUnclamped(TargetTimes[i - 1], TargetTimes[i],
                Mathf.InverseLerp(SourceTimes[i - 1], SourceTimes[i], normalized));
        return Duration;
    }

    [MenuItem("Tools/RB/Defensive Parry/Create Rector Single Skill")]
    public static void Build()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        var source = AssetDatabase.LoadAssetAtPath<SkillDefinition>(DefensiveParryProductionAuthoring.SkillPath);
        if (AssetDatabase.LoadAssetAtPath<SkillDefinition>(SkillPath) == null && !AssetDatabase.CopyAsset(DefensiveParryProductionAuthoring.SkillPath, SkillPath))
            throw new InvalidOperationException("Cannot copy Rector Skill 1.");
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(SkillPath);
        var payload = skill.payload;
        if (AssetDatabase.GetAssetPath(payload) != SkillPath) throw new InvalidOperationException("Payload must be embedded.");
        var clip = AssetDatabase.LoadAllAssetsAtPath(SkillPath).OfType<AnimationClip>().FirstOrDefault();
        if (clip == null)
        {
            clip = UnityEngine.Object.Instantiate(source.skillClip.Clip);
            clip.name = "Rector_ThreeBeat_Parry";
            AssetDatabase.AddObjectToAsset(clip, skill);
        }
        EditorUtility.CopySerialized(source.skillClip.Clip, clip);
        clip.name = "Rector_ThreeBeat_Parry";
        float sourceLength = source.skillClip.Clip.length;
        var bindings = AnimationUtility.GetCurveBindings(source.skillClip.Clip);
        foreach (var binding in bindings)
        {
            var curve = AnimationUtility.GetEditorCurve(source.skillClip.Clip, binding);
            var keys = curve.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                float n = keys[i].time / sourceLength;
                float scale = (Remap(Mathf.Min(1, n + .0001f)) - Remap(Mathf.Max(0, n - .0001f))) /
                    ((Mathf.Min(1, n + .0001f) - Mathf.Max(0, n - .0001f)) * sourceLength);
                keys[i].time = Remap(n);
                keys[i].inTangent /= scale; keys[i].outTangent /= scale;
            }
            curve.keys = keys;
            AnimationUtility.SetEditorCurve(clip, binding, curve);
        }
        // The source charge travels over ten metres. This version stays in front
        // of the defender after recoil and advances a short step for each melee hit.
        var root = new AnimationCurve(
            new Keyframe(0, 0), new Keyframe(Remap(.11657459f), 2f),
            new Keyframe(Remap(.27f), 2f), new Keyframe(Remap(.36574584f), 2.6f),
            new Keyframe(Remap(.536f), 2.6f), new Keyframe(Remap(.69060773f), 3.2f),
            new Keyframe(Duration, 3.2f));
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.z"), root);
        var clipSettings = AnimationUtility.GetAnimationClipSettings(source.skillClip.Clip);
        clipSettings.startTime = 0; clipSettings.stopTime = Duration; clipSettings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, clipSettings);
        clip.EnsureQuaternionContinuity();

        EditorUtility.CopySerialized(source, skill);
        skill.name = "Rector_ThreeBeat_Parry";
        skill.payload = payload;
        skill.skillClip.Clip = clip;
        var serialized = new SerializedObject(skill);
        serialized.FindProperty("displayName").stringValue = "Rector Three Beat Parry";
        serialized.FindProperty("skillId").stringValue = "rector.threebeat.parry";
        serialized.FindProperty("baseDamage").floatValue = 100;
        serialized.FindProperty("baseCooldown").floatValue = 0;
        serialized.FindProperty("castPointNormalized").floatValue = Remap(source.castPointNormalized) / Duration;
        var times = serialized.FindProperty("skillClip._Events._NormalizedTimes");
        for (int i = 0; i < times.arraySize; i++)
        {
            var item = times.GetArrayElementAtIndex(i);
            if (float.IsFinite(item.floatValue)) item.floatValue = Remap(item.floatValue) / Duration;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        skill.defensiveParry = source.defensiveParry.Copy();
        var parry = skill.defensiveParry;
        parry.mode = DefensiveParryMode.TimedApproach;
        parry.windupSeconds = 1f;
        parry.slideDistance = 1.5f; parry.slideSeconds = .35f;
        parry.windows = new[] {
            Window(0, .10f, .11657459f, 0, false),
            Window(.27f, .35f, .36574584f, 1, false),
            Window(.536f, .67f, .69060773f, 2, true)
        };
        if (!source.TryFindPayload(out PrefabHitboxSkillPayloadDef sourceHits) ||
            !skill.TryFindPayload(out PrefabHitboxSkillPayloadDef hits) || AssetDatabase.GetAssetPath(hits) != SkillPath)
            throw new InvalidOperationException("Rector requires an embedded Hitbox in each skill.");
        NodeAbilityAuthoringService.CopyRootOwnedExecutionFields(source.payload, payload);
        EditorUtility.SetDirty(payload);
        EditorUtility.CopySerialized(sourceHits, hits);
        var payloadData = new SerializedObject(hits);
        var steps = payloadData.FindProperty("steps");
        if (steps.arraySize != 3) throw new InvalidOperationException("Expected Rector's three payload steps.");
        for (int i = 0; i < steps.arraySize; i++)
        {
            // Misses recoil the same distance as guards, keeping later authored hits in range.
            steps.GetArrayElementAtIndex(i).FindPropertyRelative("knockbackDistance").floatValue = 1.5f;
            steps.GetArrayElementAtIndex(i).FindPropertyRelative("knockbackDuration").floatValue = .35f;
        }
        payloadData.FindProperty("maxSequenceLifetime").floatValue = 20f;
        payloadData.ApplyModifiedPropertiesWithoutUndo();
        var issues = new System.Collections.Generic.List<string>();
        skill.CollectExecutionValidationIssues(issues); skill.CollectRequiredTimelineValidationIssues(issues);
        if (issues.Count > 0 || !parry.IsConfigured) throw new InvalidOperationException(string.Join("\n", issues));
        EditorUtility.SetDirty(clip); EditorUtility.SetDirty(hits); EditorUtility.SetDirty(skill);
        AssetDatabase.SaveAssetIfDirty(skill);
    }

    static DefensiveParryWindow Window(float open, float close, float impact, int step, bool final) => new DefensiveParryWindow {
        startNormalized = Remap(open) / Duration, endNormalized = Remap(close) / Duration,
        useImpactMarker = true, impactNormalized = Remap(impact) / Duration,
        hitboxSteps = new[] { step },
        onSuccess = final ? DefensiveParryOutcome.InterruptSkill : DefensiveParryOutcome.ContinueSkill
    };

    [MenuItem("Tools/RB/Defensive Parry/Use Rector Single Skill In Test Scene")]
    public static void ConfigureScene()
    {
        Build();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != ThreeBeatParryTestAuthoring.ScenePath)
            throw new InvalidOperationException("Open the Three Beat test scene first.");
        var harness = UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        var controller = harness.GetComponent<ThreeBeatParryTestController>();
        if (controller != null) controller.enabled = false;
        harness.chargeSkill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(SkillPath);
        harness.autoParry = false;
        var choice = harness.SelectedEnemy;
        if (choice != null) choice.skills = choice.skills.Concat(new[] { harness.chargeSkill }).Distinct().ToArray();
        EditorUtility.SetDirty(harness); if (controller != null) EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
    }
}
#endif
