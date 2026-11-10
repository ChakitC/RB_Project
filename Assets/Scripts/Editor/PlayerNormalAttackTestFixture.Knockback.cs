using System.Collections;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed partial class PlayerNormalAttackTestFixture
{
    EnemyContext SpawnRector(Vector3 position)
    {
        var parent = Own(new GameObject("Rector knockback fixture"));
        parent.SetActive(false);
        var root = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Tests/DefensiveParry/Rector.Test.prefab"), parent.transform);
        var rector = root.GetComponentInChildren<EnemyContext>(true);
        foreach (var tree in root.GetComponentsInChildren<Opsive.BehaviorDesigner.Runtime.BehaviorTree>(true)) tree.enabled = false;
        foreach (var driver in root.GetComponentsInChildren<AgentMoveDriver>(true)) driver.enabled = false;
        foreach (var agent in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
        foreach (var vertical in root.GetComponentsInChildren<CharacterVerticalMotor>(true)) vertical.enabled = false;
        root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.back));
        parent.SetActive(true);
        return rector;
    }

    public IEnumerator RectorHeavyOpensOnPointBlankSelfGuard()
    {
        yield return Setup();
        Vector3 origin = ctx.transform.position;
        CollisionBox("Parry test floor", origin + Vector3.down * .1f, new Vector3(40, .2f, 40));
        var rector = SpawnRector(origin + Vector3.forward * .66f);
        yield return null;
        yield return null;
        ctx.interruptionCommand.defensiveParryEnabled = true;
        var skill = rector.baseStats.animProfile.heavyMeleeSkill.GetMeleeStep(0).executionSkill;
        // Hold the close spacing reached when the Player backs into a wall during the windup.
        var cast = rector.SkillManager.TryStartExternalSkill(skill, "PointBlankParry",
            usePlanarRootMotion: false, primaryTarget: SkillTargetHandle.For(ctx));
        Assert.That(cast.Started, Is.True);
        var attack = rector.DefensiveParryAttack;
        float deadline = Time.realtimeSinceStartup + 4f;
        while (!attack.CanRequestParry(ctx) && Time.realtimeSinceStartup < deadline) yield return null;
        float health = ctx.HealthSystem.currentHealth;
        int knockbacks = 0;
        ctx.KnockbackMotor.KnockbackStarted += _ => knockbacks++;
        Assert.That(ctx.interruptionCommand.TryExecuteInterruptionCommand(), Is.EqualTo(InterruptionCommandResult.Success));
        var guard = ctx.DefensiveParry;
        Assert.That(guard.IsSelfGuard, Is.True);
        Physics.SyncTransforms();
        Assert.That(guard.GuardCenter.z + guard.guardHalfDepth, Is.LessThan(ctx.ColliderRefs.CharacterPositionCollider.bounds.max.z),
            "The player's hurtbox must extend past the guard to exercise the point-blank tie.");
        while (ctx.DefensiveParry.IsExecuting && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(attack.SuccessCount, Is.EqualTo(1), attack.LastProbe);
        Assert.That(ctx.HealthSystem.currentHealth, Is.EqualTo(health));
        Assert.That(knockbacks, Is.Zero);
    }

    public IEnumerator RectorHeavyKnockbackDuringRomaHitOne(float lateralOffset)
    {
        yield return Setup();
        ctx.movement.enabled = true;
        var origin = ctx.transform.position;
        CollisionBox("Knockback test floor", origin + Vector3.down * .1f, new Vector3(40, .2f, 40));
        var rector = SpawnRector(origin + new Vector3(lateralOffset, 0, 3.4f));
        yield return null;
        yield return null;
        rector.ResolveReferences();
        rector.HealthSystem.SetInvincible(true);
        Assert.That(rector.baseStats.animProfile.heavyMeleeSkill.GetMeleeStep(0).executionSkill.displayName,
            Is.EqualTo("Rector Melee Heavy / Step 1"));
        Assert.That(ctx.baseStats.animProfile.lightMeleeSkill.GetMeleeStep(0).executionSkill.displayName,
            Is.EqualTo("Roma Auto Attack / Action 1"));
        Physics.SyncTransforms();
        TickTargetSelection();
        float healthBefore = ctx.HealthSystem.currentHealth;

        int hits = 0, interruptedStep = -1;
        float facingError = -1, contactFacingError = -1;
        Vector3 hitPosition = default, sourcePosition = default;
        KnockbackData received = default;
        void OnPlayback(CharacterAnimBrain.PlaybackSignal signal)
        {
            if (signal.Kind == CharacterAnimBrain.PlaybackKind.Melee && signal.Phase == CharacterAnimBrain.PlaybackPhase.Interrupted)
                interruptedStep = ctx.AnimBrain.CurrentMeleeStepIndex;
        }
        void OnKnockback(KnockbackData data)
        {
            hits++;
            received = data;
            hitPosition = ctx.transform.position;
            sourcePosition = rector.GetComponentInChildren<SkillHitboxSequenceRuntime>().transform.position;
            Vector3 towardSource = Vector3.ProjectOnPlane(sourcePosition - hitPosition, Vector3.up);
            facingError = Vector3.Angle(ctx.transform.forward, towardSource);
            contactFacingError = Vector3.Angle(Vector3.ProjectOnPlane(data.HitPoint - hitPosition, Vector3.up), towardSource);
        }
        ctx.AnimBrain.PlaybackEvent += OnPlayback;
        ctx.KnockbackMotor.KnockbackStarted += OnKnockback;
        try
        {
            Assert.That(rector.MeleeController.TryStartMelee(MeleeType.Heavy), Is.True);
            var enemyState = rector.Visual.animancer.Layers[0].CurrentState;
            float deadline = Time.realtimeSinceStartup + 3;
            while (enemyState.NormalizedTime < .35f && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ctx.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
            ctx.MeleeController.PressMelee(MeleeType.Light); // A buffered hit 2 must also be discarded.
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.Zero);
            string samples = "";
            while (hits == 0 && Time.realtimeSinceStartup < deadline)
            {
                var runtime = rector.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                if (runtime != null && runtime.TryGetActiveBounds(out var bounds))
                    samples = $"time={enemyState.NormalizedTime} bounds={bounds} Roma={ctx.cc.bounds} hp={ctx.HealthSystem.currentHealth} " +
                        $"invincible={ctx.HealthSystem.IsInvincible} Rector={rector.transform.position} RomaRoot={ctx.transform.position}";
                yield return null;
            }
            Assert.That(hits, Is.EqualTo(1), "The real Rector Heavy hitbox must damage Roma during hit 1. " + samples);
            Assert.That(interruptedStep, Is.Zero, "Knockback must interrupt Roma's first Action.");
            Assert.That(ctx.HealthSystem.currentHealth, Is.LessThan(healthBefore));
            Assert.That(received.Distance, Is.EqualTo(7));
            Assert.That(received.Duration, Is.EqualTo(1));
            Assert.That(ctx.MeleeController.IsComboActive, Is.False);
            Assert.That(ctx.AnimBrain.IsMeleePlaybackActive, Is.False);
            Assert.That(facingError, Is.LessThan(.1f), $"Contact heading error was {contactFacingError:0.###} degrees.");
            Quaternion facing = ctx.transform.rotation;
            deadline = Time.realtimeSinceStartup + 3;
            while (ctx.KnockbackMotor.IsActive && Time.realtimeSinceStartup < deadline)
            {
                Assert.That(Quaternion.Angle(ctx.transform.rotation, facing), Is.LessThan(.1f), "Old melee facing must not overwrite knockback.");
                Assert.That(ctx.MeleeController.IsComboActive, Is.False);
                yield return null;
            }
            Assert.That(ctx.KnockbackMotor.IsActive, Is.False);
            Assert.That(Vector3.Dot(ctx.transform.position - hitPosition, received.Direction), Is.GreaterThan(6.8f));
            Assert.That(ctx.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.Zero, "The buffered hit 2 cannot survive interruption.");
            Debug.Log($"RectorHeavy/RomaHit1 offset={lateralOffset}: facingError={facingError:0.###}, oldContactError={contactFacingError:0.###}, hits={hits}");
        }
        finally
        {
            ctx.AnimBrain.PlaybackEvent -= OnPlayback;
            ctx.KnockbackMotor.KnockbackStarted -= OnKnockback;
            ctx.MeleeController.InterruptMelee();
            rector.MeleeController.InterruptMelee();
        }
    }
}
