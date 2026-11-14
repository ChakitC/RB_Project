using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class AiresUmbrellaAnimationImportTests
{
    const string Source = "Assets/Animation/Ch_Aires/Meleecombo/Aires_MeleeCombo_Test_Root.fbx";
    const string Model = "Assets/Prefab/Charactor/Aires.prefab";

    static AnimationClip FindClip(string path, string name) =>
        AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single(c => c.name == name);

    [TestCase("Action_1")]
    [TestCase("Action_2")]
    public void MeleeClosesProductionUmbrellaAndIdleReopensIt(string action)
    {
        var clip = FindClip(Source, "Aires_MeleeCombo_Test_Root " + action);
        var idle = FindClip("Assets/Animation/Ch_Aires/Aires_Idle.fbx", "Aires_Idle");
        var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
        try
        {
            var umbrella = model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Single(r => r.name == "Umballa.001");
            int shape = umbrella.sharedMesh.GetBlendShapeIndex("Off");
            Assert.That(shape, Is.GreaterThanOrEqualTo(0));
            idle.SampleAnimation(model, 0f);
            Assert.That(umbrella.GetBlendShapeWeight(shape), Is.EqualTo(0f).Within(.01f));
            foreach (float normalized in new[] { 0f, .25f, .5f, 1f })
            {
                clip.SampleAnimation(model, clip.length * normalized);
                Assert.That(umbrella.GetBlendShapeWeight(shape), Is.EqualTo(100f).Within(.01f),
                    action + " at " + normalized);
            }
            idle.SampleAnimation(model, .1f);
            Assert.That(umbrella.GetBlendShapeWeight(shape), Is.EqualTo(0f).Within(.01f));
        }
        finally
        {
            Object.DestroyImmediate(model);
        }
    }

    [TestCase("Skill_Start", 100f, 0f)]
    [TestCase("Skill Loop", 0f, 0f)]
    [TestCase("Skill Cast", 0f, 100f)]
    public void ExistingSkillUmbrellaCurvesKeepTheirAuthoredMotion(string suffix, float start, float end)
    {
        var clip = FindClip("Assets/Animation/Ch_Aires/Meleecombo/Aires_Skill_Jump.fbx",
            "Aires_MeleeCombo_Test_Root " + suffix);
        var binding = EditorCurveBinding.FloatCurve("Umballa.001", typeof(SkinnedMeshRenderer), "blendShape.Off");
        var curve = AnimationUtility.GetEditorCurve(clip, binding);
        Assert.That(curve, Is.Not.Null);
        Assert.That(curve.Evaluate(0f), Is.EqualTo(start).Within(.01f));
        Assert.That(curve.Evaluate(clip.length), Is.EqualTo(end).Within(.01f));
    }
}
