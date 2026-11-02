using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public sealed class RomaAutoAttackGroundingTests
{
    [TestCase(1)] [TestCase(2)] [TestCase(3)]
    public void PreservesAuthoredMotionAndTiming(int action)
    {
        var source = Source(action);
        var corrected = AssetDatabase.LoadAssetAtPath<AnimationClip>(RomaAutoAttackClipBuilder.OutputPath(action));
        Assert.That(corrected, Is.Not.Null);
        Assert.That(corrected.length, Is.EqualTo(source.length).Within(.00001f));
        Assert.That(corrected.frameRate, Is.EqualTo(source.frameRate));
        Assert.That(corrected.hasRootCurves, Is.EqualTo(source.hasRootCurves));
        Assert.That(JsonUtility.ToJson(AnimationUtility.GetAnimationClipSettings(corrected)),
            Is.EqualTo(JsonUtility.ToJson(AnimationUtility.GetAnimationClipSettings(source))));
        Assert.That(JsonUtility.ToJson(new Events { values = AnimationUtility.GetAnimationEvents(corrected) }),
            Is.EqualTo(JsonUtility.ToJson(new Events { values = AnimationUtility.GetAnimationEvents(source) })));
        foreach (var binding in AnimationUtility.GetCurveBindings(source).Where(b => b.type == typeof(Animator)))
            Assert.That(AnimationUtility.GetEditorCurve(corrected, binding).keys,
                Is.EqualTo(AnimationUtility.GetEditorCurve(source, binding).keys), binding.propertyName);
        var importer = (ModelImporter)AssetImporter.GetAtPath(RomaAutoAttackClipBuilder.SourcePath);
        var range = importer.clipAnimations.Single(c => c.name.EndsWith("Action_" + action));
        Assert.That(range.firstFrame, Is.EqualTo(new[] { 0, 14, 60 }[action - 1]));
        Assert.That(range.lastFrame, Is.EqualTo(new[] { 17, 60, 130 }[action - 1]));
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(
            "Assets/Data/Combat/MeleeSkills/RomaAutoAttack/Roma_AutoAttack_Action" + action + ".asset");
        Assert.That(skill.skillClip.Clip, Is.SameAs(corrected));
        if (action == 3)
        {
            var markers = SkillTimelineMarkerAudit.ReadMarkers(skill).ToArray();
            Assert.That(markers.Single(m => m.RawName == "HitStart").NormalizedTime, Is.EqualTo(2f / 70f).Within(.00001f));
            Assert.That(markers.Single(m => m.RawName == "HitEnd").NormalizedTime, Is.EqualTo(40f / 70f).Within(.00001f));
        }

        var scene = EditorSceneManager.NewPreviewScene();
        GameObject a = null, b = null;
        try
        {
            a = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RomaAutoAttackClipBuilder.ModelPath));
            b = Object.Instantiate(a);
            SceneManager.MoveGameObjectToScene(a, scene); SceneManager.MoveGameObjectToScene(b, scene);
            var bonesA = a.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body").bones;
            var bonesB = b.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body").bones;
            // Include off-key times so resampling errors cannot hide at the authored keys.
            for (int i = 0; i <= 180; i++)
            {
                float t = source.length * i / 180;
                source.SampleAnimation(a, t); corrected.SampleAnimation(b, t);
                for (int j = 0; j < bonesA.Length; j++)
                    Assert.That(Vector3.Distance(bonesA[j].position, bonesB[j].position), Is.LessThan(.005f),
                        $"Action {action}, {bonesA[j].name}, time {t}");
            }
        }
        finally { if (a != null) Object.DestroyImmediate(a); if (b != null) Object.DestroyImmediate(b); EditorSceneManager.ClosePreviewScene(scene); }
    }

    [TestCase(1)] [TestCase(2)] [TestCase(3)]
    public void BlendsBackToIdleAboveFloor(int action)
    {
        var attack = AssetDatabase.LoadAssetAtPath<AnimationClip>(RomaAutoAttackClipBuilder.OutputPath(action));
        var idle = AssetDatabase.LoadAllAssetsAtPath(RomaAutoAttackClipBuilder.IdlePath).OfType<AnimationClip>()
            .First(c => !c.name.StartsWith("__preview"));
        var scene = EditorSceneManager.NewPreviewScene();
        var clone = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RomaAutoAttackClipBuilder.ModelPath));
        SceneManager.MoveGameObjectToScene(clone, scene);
        var mesh = new Mesh();
        var graph = PlayableGraph.Create("Roma grounding regression");
        try
        {
            var animator = clone.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var mixer = AnimationMixerPlayable.Create(graph, 2);
            var a = AnimationClipPlayable.Create(graph, attack);
            var b = AnimationClipPlayable.Create(graph, idle);
            a.SetSpeed(0); b.SetSpeed(0);
            graph.Connect(a, 0, mixer, 0); graph.Connect(b, 0, mixer, 1);
            AnimationPlayableOutput.Create(graph, "Pose", animator).SetSourcePlayable(mixer);
            graph.Play();
            var body = clone.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body");
            foreach (bool rootMotion in new[] { false, true })
            {
                animator.applyRootMotion = rootMotion;
                for (int i = 0; i <= 40; i++)
                {
                    float weight = i / 40f;
                    a.SetTime(attack.length - .0001f); b.SetTime(weight * .35f);
                    mixer.SetInputWeight(0, 1 - weight); mixer.SetInputWeight(1, weight);
                    graph.Evaluate(0);
                    body.BakeMesh(mesh);
                    float min = mesh.vertices.Min(v => body.transform.TransformPoint(v).y - clone.transform.position.y);
                    // The production capsule rests 6.5 cm above the test floor.
                    Assert.That(min, Is.GreaterThan(-.065f), $"Action {action}, idle weight {weight}, root motion {rootMotion}");
                }
            }
        }
        finally { graph.Destroy(); Object.DestroyImmediate(mesh); Object.DestroyImmediate(clone); EditorSceneManager.ClosePreviewScene(scene); }
    }

    static AnimationClip Source(int action) => AssetDatabase.LoadAllAssetsAtPath(RomaAutoAttackClipBuilder.SourcePath)
        .OfType<AnimationClip>().Single(c => c.name.EndsWith("Action_" + action));

    [System.Serializable] sealed class Events { public AnimationEvent[] values; }
}
