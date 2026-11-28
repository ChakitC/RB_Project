#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;

public sealed class ThreeBeatParryTests
{
    [TestCase("01_Charge", DefensiveParryMode.TimedApproach, DefensiveParryOutcome.ContinueSkill)]
    [TestCase("02_Melee", DefensiveParryMode.Contact, DefensiveParryOutcome.ContinueSkill)]
    [TestCase("03_Finisher", DefensiveParryMode.Contact, DefensiveParryOutcome.InterruptSkill)]
    public void TestSkillsOwnTheirSingleHitAndExpectedOutcome(string name, DefensiveParryMode mode, DefensiveParryOutcome outcome)
    {
        string path = ThreeBeatParryTestAuthoring.Folder + "/" + name + ".asset";
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
        Assert.NotNull(skill);
        var issues = new System.Collections.Generic.List<string>();
        skill.CollectExecutionValidationIssues(issues);
        skill.CollectRequiredTimelineValidationIssues(issues);
        Assert.IsEmpty(issues, "Trimmed clips must retain valid payload and VFX markers.");
        Assert.AreEqual(path, AssetDatabase.GetAssetPath(skill.payload), "Never modify production payloads through test copies.");
        Assert.AreEqual(1, (skill.Component<PrefabHitboxSkillPayloadDef>()).Steps.Count);
        Assert.IsTrue(skill.defensiveParry.IsConfigured);
        Assert.AreEqual(mode, skill.defensiveParry.mode);
        Assert.AreEqual(1, skill.defensiveParry.windows.Length);
        Assert.AreEqual(outcome, skill.defensiveParry.Outcome(0));
        CollectionAssert.AreEqual(new[] { 0 }, skill.defensiveParry.Steps(0));
        if (mode == DefensiveParryMode.Contact)
            Assert.Greater(skill.defensiveParry.WindowEnd(0), .7878f, "Contact window must outlive Heavy's Hit_On and Hit_Off.");
        else
        {
            Assert.AreEqual(0, skill.defensiveParry.FindWindow(0), "Windup must accept input before the clip advances.");
            Assert.AreEqual(1f, skill.defensiveParry.windupSeconds);
        }
    }
}
#endif
