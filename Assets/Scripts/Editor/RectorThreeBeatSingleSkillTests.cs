#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class RectorThreeBeatSingleSkillTests
{
    static SkillDefinition Skill => AssetDatabase.LoadAssetAtPath<SkillDefinition>(RectorThreeBeatSkillAuthoring.SkillPath);

    [Test]
    public void OneExecutionSkillOwnsClipAndPayload()
    {
        var skill = Skill;
        Assert.NotNull(skill);
        Assert.IsFalse(skill.IsCombo);
        Assert.AreEqual(RectorThreeBeatSkillAuthoring.SkillPath, AssetDatabase.GetAssetPath(skill.skillClip.Clip));
        Assert.AreEqual(RectorThreeBeatSkillAuthoring.SkillPath, AssetDatabase.GetAssetPath(skill.payload));
        var issues = new List<string>();
        skill.CollectExecutionValidationIssues(issues); skill.CollectRequiredTimelineValidationIssues(issues);
        Assert.IsEmpty(issues);
        Assert.AreEqual(3, (skill.Component<PrefabHitboxSkillPayloadDef>()).Steps.Count);
    }

    [Test]
    public void ThreeDistinctWindowsEndOnlyOnTheFinisher()
    {
        var settings = Skill.defensiveParry;
        Assert.IsTrue(settings.IsConfigured);
        Assert.AreEqual(1f, settings.windupSeconds);
        Assert.AreEqual(3, settings.windows.Length);
        for (int i = 0; i < 3; i++)
        {
            CollectionAssert.AreEqual(new[] { i }, settings.Steps(i));
            Assert.IsTrue(settings.TryGetImpact(i, out float impact));
            Assert.Greater(impact, settings.WindowEnd(i));
            Assert.AreEqual(i == 2 ? DefensiveParryOutcome.InterruptSkill : DefensiveParryOutcome.ContinueSkill, settings.Outcome(i));
            if (i > 0) Assert.Greater((settings.windows[i].startNormalized - settings.windows[i - 1].impactNormalized) * Skill.skillClip.Clip.length, 1.5f);
        }
    }

    [Test]
    public void EmbeddedClipStaysWithinMeleeFollowDistance()
    {
        var clip = Skill.skillClip.Clip;
        Assert.AreEqual(5.7f, clip.length, .001f);
        var curve = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.z"));
        Assert.AreEqual(0, curve.Evaluate(0), .001f);
        Assert.AreEqual(3.2f, curve.Evaluate(clip.length), .001f);
        for (float t = 0; t <= clip.length; t += .01f)
            Assert.That(curve.Evaluate(t), Is.InRange(-.001f, 3.201f));
    }
}
#endif
