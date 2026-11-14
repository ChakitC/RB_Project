#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;

public sealed class SkillAerialTests
{
    [TestCase(0f)]
    [TestCase(90f)]
    [TestCase(180f)]
    [TestCase(270f)]
    public void WarpHitsRequestedImpactAndRetainsRetreat(float yaw)
    {
        Vector3 start = new(10f, 4f, 20f);
        Vector3 impact = new(.05f, -2.55f, 4.54f);
        Vector3 end = new(.38f, -3.25f, -.58f);
        Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
        Vector3 target = start + facing * Vector3.forward * 9f;
        target.y = .7f;
        Vector3 actual = SkillAerialTrajectory.Map(impact, impact, end, .5f, .5f, start, target, .02f, facing);
        Assert.That(Vector3.Distance(target, actual), Is.LessThan(.001f));
        Vector3 landing = SkillAerialTrajectory.Map(end, impact, end, 1f, .5f, start, target, .02f, facing);
        Assert.That(landing.y, Is.EqualTo(.02f).Within(.001f));
        Assert.That(Vector3.Dot(landing - target, facing * Vector3.forward), Is.LessThan(0f));
        Vector3 beginning = SkillAerialTrajectory.Map(Vector3.zero, impact, end, 0f, .5f, start, target, .02f, facing);
        Assert.That(Vector3.Distance(start, beginning), Is.LessThan(.001f));
    }

    [Test]
    public void ZeroDistanceAimDoesNotProduceNaN()
    {
        Vector3 start = new(0, 4, 0), impact = new(0, -2.5f, 4.5f), end = new(0, -3.2f, -.5f);
        for (int i = 0; i <= 60; i++)
        {
            float t = i / 60f;
            Vector3 p = SkillAerialTrajectory.Map(Vector3.Lerp(Vector3.zero, end, t), impact, end, t,
                .5f, start, new Vector3(0, .7f, 0), 0, Quaternion.identity);
            Assert.That(float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z));
        }
    }

    static CharacterActionFacts Facts(bool loop) => new()
    {
        Initialized = true, Life = LifeStateId.Alive, UI = UIStateId.Normal,
        AerialSkill = true, AerialLoop = loop, SkillPlayback = true,
        ShootBlockingPlayback = !loop, RootMotion = !loop,
        HasWeapon = true, HasSkill = true, HasMelee = true, HasDash = true,
    };

    [TestCase(CharacterAction.Move)]
    [TestCase(CharacterAction.Shoot)]
    [TestCase(CharacterAction.Aim)]
    [TestCase(CharacterAction.Rotate)]
    public void LoopEnablesOnlyRequestedControls(CharacterAction action)
    {
        Assert.That(CharacterActionPolicy.Evaluate(action, Facts(true)).Allowed, Is.True);
        Assert.That(CharacterActionPolicy.Evaluate(action, Facts(false)).Allowed, Is.False);
    }

    [TestCase(CharacterAction.Skill)]
    [TestCase(CharacterAction.Melee)]
    [TestCase(CharacterAction.Dash)]
    [TestCase(CharacterAction.Reload)]
    [TestCase(CharacterAction.Sprint)]
    [TestCase(CharacterAction.Crouch)]
    [TestCase(CharacterAction.Slide)]
    [TestCase(CharacterAction.Chain)]
    [TestCase(CharacterAction.Parry)]
    public void LoopDoesNotAdmitOtherActions(CharacterAction action)
    {
        Assert.That(CharacterActionPolicy.Evaluate(action, Facts(true)).Allowed, Is.False);
    }

    [Test]
    public void ContinuationStillStopsOnStunAndPauseBlocksShots()
    {
        var facts = Facts(true);
        Assert.That(CharacterActionPolicy.Evaluate(CharacterAction.Skill, facts, true).Allowed, Is.True);
        facts.Stunned = true;
        Assert.That(CharacterActionPolicy.Evaluate(CharacterAction.Skill, facts, true).Allowed, Is.False);
        facts.Stunned = false;
        facts.Paused = true;
        Assert.That(CharacterActionPolicy.Evaluate(CharacterAction.Shoot, facts).Allowed, Is.False);
    }
}
#endif
