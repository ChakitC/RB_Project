#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class DefensiveParryContactOrderTests
{
    [Test]
    public void CloseGuardStopsForwardLungeWithoutMovingTheAttackerBackwards()
    {
        Vector3 guardRoot = new Vector3(0f, .083f, .8f);
        Vector3 caster = new Vector3(0f, .083f, 1.16f);
        float offset = DefensiveParryGeometry.ContactGuardOffset(guardRoot, Vector3.forward, caster, 1.4f, .05f);
        Assert.That(offset, Is.EqualTo(.31f).Within(.0001f));
        Vector3 guard = guardRoot + Vector3.forward * offset + Vector3.up * 1.2f;
        Vector3 delta = DefensiveParryGeometry.ConstrainMotionAtGuard(caster, new Vector3(0f, .1f, -1f),
            guard, Vector3.forward, .65f, .05f);
        Assert.That(delta.z, Is.EqualTo(0f).Within(.0001f));
        Assert.That(delta.y, Is.EqualTo(.1f));
        // The authored Heavy volume now touches the guard when HitStart fires.
        Vector3 hitCenter = caster + new Vector3(.12f, .45f, -2.11f);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepGuard(hitCenter, hitCenter, 2.19f,
            guard, Vector3.forward, .65f, 1.2f, .05f, out _));
        Assert.That(DefensiveParryGeometry.ContactGuardOffset(guardRoot, Vector3.forward,
            Vector3.forward * 4f, 1.4f, .05f), Is.EqualTo(1.4f));
    }

    [Test]
    public void GuardMotionConstraintAllowsMissRetreatAndAlreadyPassedActors()
    {
        Vector3 forward = Vector3.forward, guard = Vector3.zero;
        Vector3 incoming = Vector3.back * 10f;
        Assert.That(DefensiveParryGeometry.ConstrainMotionAtGuard(Vector3.forward * 3f, incoming,
            guard, forward, .65f, .05f).z, Is.EqualTo(-2.95f).Within(.0001f));
        Assert.That(DefensiveParryGeometry.ConstrainMotionAtGuard(new Vector3(2, 0, 3), incoming,
            guard, forward, .65f, .05f), Is.EqualTo(incoming));
        Assert.That(DefensiveParryGeometry.ConstrainMotionAtGuard(Vector3.forward, forward,
            guard, forward, .65f, .05f), Is.EqualTo(forward));
        Assert.That(DefensiveParryGeometry.ConstrainMotionAtGuard(Vector3.back, incoming,
            guard, forward, .65f, .05f), Is.EqualTo(incoming));
    }

    [Test]
    public void GuardBeforePlayerWinsAcrossOneLongFrame()
    {
        Vector3 previous = new Vector3(0, 1, 8), current = new Vector3(0, 1, -3);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepGuard(previous, current, 1,
            new Vector3(0, 1, 3), Vector3.forward, .65f, 1.2f, .05f, out float guard));
        var player = new Bounds(Vector3.up, Vector3.one);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepBounds(previous, current, Vector3.one,
            player.center, player, out float victim));
        Assert.IsTrue(DefensiveParryGeometry.GuardContactWins(guard, victim));
    }

    [Test]
    public void PlayerAheadOfGuardWinsRegardlessOfCallbackOrder()
    {
        Vector3 previous = new Vector3(0, 1, 8), current = new Vector3(0, 1, -3);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepGuard(previous, current, 1,
            new Vector3(0, 1, 3), Vector3.forward, .65f, 1.2f, .05f, out float guard));
        var player = new Bounds(new Vector3(0, 1, 5), Vector3.one);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepBounds(previous, current, Vector3.one,
            player.center, player, out float victim));
        Assert.IsFalse(DefensiveParryGeometry.GuardContactWins(guard, victim));
    }

    [Test]
    public void InitialOverlapAndTiesCannotRetroactivelyProtectPlayer()
    {
        var player = new Bounds(Vector3.zero, Vector3.one);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepBounds(Vector3.zero, Vector3.back * 4,
            Vector3.one, player.center, player, out float victim));
        Assert.AreEqual(0f, victim);
        Assert.IsFalse(DefensiveParryGeometry.GuardContactWins(.25f, victim));
        Assert.IsFalse(DefensiveParryGeometry.GuardContactWins(0f, victim));
        Assert.IsFalse(DefensiveParryGeometry.GuardContactWins(.5f, .5f));
        Assert.IsTrue(DefensiveParryGeometry.GuardContactWins(0f, 0f, 2f),
            "A ready guard ahead of Player can catch a wide hitbox on activation.");
        Assert.IsFalse(DefensiveParryGeometry.GuardContactWins(0f, 0f, -2f),
            "Player ahead of the guard must still win the contact.");
    }

    [Test]
    public void MovingPlayerUsesRelativeSweepAndMissDoesNotVetoGuard()
    {
        var target = new Bounds(new Vector3(0, 1, 4), Vector3.one);
        Assert.IsTrue(DefensiveParryGeometry.TrySweepBounds(new Vector3(0, 1, 4), new Vector3(0, 1, 4),
            Vector3.one, Vector3.up, target, out float victim));
        Assert.That(victim, Is.InRange(.6f, .7f));
        target.center += Vector3.right * 10;
        Assert.IsFalse(DefensiveParryGeometry.TrySweepBounds(new Vector3(0, 1, 8), new Vector3(0, 1, -3),
            Vector3.one, target.center, target, out victim));
        Assert.IsTrue(DefensiveParryGeometry.GuardContactWins(.5f, victim));
    }

    [Test]
    public void AppliedHitIsScopedToExecutionRequestLifeAndVictim()
    {
        var casterObject = new GameObject("Contact order caster");
        var victimObject = new GameObject("Contact order victim");
        var unrelatedObject = new GameObject("Unrelated execution");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var caster = casterObject.AddComponent<EnemyContext>();
            var attack = casterObject.AddComponent<DefensiveParryAttack>();
            var runtime = casterObject.AddComponent<SkillHitboxSequenceRuntime>();
            var otherRuntime = unrelatedObject.AddComponent<SkillHitboxSequenceRuntime>();
            var victim = victimObject.AddComponent<PlayerContext>();
            typeof(DefensiveParryAttack).GetField("ctx", flags).SetValue(attack, caster);
            typeof(DefensiveParryAttack).GetField("execution", flags).SetValue(attack, runtime);
            typeof(DefensiveParryAttack).GetField("requestId", flags).SetValue(attack, 12);
            typeof(DefensiveParryAttack).GetField("life", flags).SetValue(attack, caster.LifeGeneration);
            var passed = typeof(DefensiveParryAttack).GetMethod("HasPassedTarget", flags);
            attack.NotifyDamageApplied(otherRuntime, 12, caster.LifeGeneration, victim);
            attack.NotifyDamageApplied(runtime, 11, caster.LifeGeneration, victim);
            attack.NotifyDamageApplied(runtime, 12, caster.LifeGeneration + 1, victim);
            Assert.IsFalse((bool)passed.Invoke(attack, new object[] { victim }));
            attack.NotifyDamageApplied(runtime, 12, caster.LifeGeneration, victim);
            Assert.IsTrue((bool)passed.Invoke(attack, new object[] { victim }));
            Assert.IsFalse((bool)passed.Invoke(attack, new object[] { caster }));
            typeof(CharacteContext).GetField("_lifeGeneration", flags).SetValue(victim, victim.LifeGeneration + 1);
            Assert.IsFalse((bool)passed.Invoke(attack, new object[] { victim }), "A respawned victim is a new life.");
            attack.NotifyDamageApplied(runtime, 12, caster.LifeGeneration, victim);
            Assert.IsTrue((bool)passed.Invoke(attack, new object[] { victim }));
            Assert.IsFalse((bool)typeof(SkillHitboxSequenceRuntime).GetField("_isShuttingDown", flags).GetValue(runtime),
                "A missed guard must not cancel the enemy's hitboxes.");
            attack.ResetExecution();
            Assert.IsFalse((bool)passed.Invoke(attack, new object[] { victim }));
        }
        finally
        {
            Object.DestroyImmediate(casterObject);
            Object.DestroyImmediate(victimObject);
            Object.DestroyImmediate(unrelatedObject);
        }
    }

    [MenuItem("Tools/RB/Defensive Parry/Run Contact Order Tests")]
    public static void Run()
    {
        var tests = new DefensiveParryContactOrderTests();
        tests.CloseGuardStopsForwardLungeWithoutMovingTheAttackerBackwards();
        tests.GuardMotionConstraintAllowsMissRetreatAndAlreadyPassedActors();
        tests.GuardBeforePlayerWinsAcrossOneLongFrame();
        tests.PlayerAheadOfGuardWinsRegardlessOfCallbackOrder();
        tests.InitialOverlapAndTiesCannotRetroactivelyProtectPlayer();
        tests.MovingPlayerUsesRelativeSweepAndMissDoesNotVetoGuard();
        tests.AppliedHitIsScopedToExecutionRequestLifeAndVictim();
        Debug.Log("DefensiveParry: 7 contact order tests passed.");
    }
}
#endif
