using System.Collections;
using System.Collections.Generic;
using Animancer;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed partial class PlayerNormalAttackTestFixture
{
    SkillDefinition ConfigureAirborneMelee()
    {
        var stats = Own(Object.Instantiate(ctx.baseStats));
        var profile = Own(Object.Instantiate(stats.animProfile));
        var combo = Own(Object.Instantiate(profile.lightMeleeSkill));
        var step = combo.ComboSteps[2];
        var execution = Own(Object.Instantiate(step.executionSkill));
        step.executionSkill = execution;
        typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, new List<SkillComboStep> { step });
        stats.animProfile = profile;
        profile.lightMeleeSkill = combo;
        ctx.baseStats = stats;
        ctx.AnimBrain.SetAnimProfileOverride(profile);
        return execution;
    }

    BoxCollider CollisionBox(string name, Vector3 position, Vector3 size, int layer = 0)
    {
        var root = Own(new GameObject(name));
        root.layer = layer;
        root.transform.position = position;
        var collider = root.AddComponent<BoxCollider>();
        collider.size = size;
        return collider;
    }

    public IEnumerator MeleeCollisionPolicy(bool ignoreCharacters, bool completeNormally)
    {
        yield return Setup();
        var execution = ConfigureAirborneMelee();
        var setting = typeof(SkillDefinition).GetField("ignoreCharacterCollisionDuringRootMotion", Hidden);
        setting.SetValue(execution, ignoreCharacters);
        int preservedMask = LayerMask.GetMask("UI");
        int enemyMask = LayerMask.GetMask("Enemy");
        ctx.cc.excludeLayers = preservedMask;
        var origin = ctx.transform.position;
        CollisionBox("Melee collision floor", origin + Vector3.down * .1f, new Vector3(40, .2f, 40));
        CollisionBox("Melee collision wall", origin + new Vector3(0, 1, 4), new Vector3(10, 4, .1f));
        var other = CollisionBox("Melee other body", origin + new Vector3(0, 1, 1.5f),
            new Vector3(1, 3, .1f), LayerMask.NameToLayer("Enemy"));
        Physics.SyncTransforms();
        Assert.That(ctx.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var state = ctx.Visual.animancer.Layers[0].CurrentState;
        state.Speed = 0;
        Assert.That(ctx.AnimBrain.RootMotionIgnoresCharacterCollision, Is.EqualTo(ignoreCharacters));
        Assert.That(ctx.cc.excludeLayers.value & preservedMask, Is.EqualTo(preservedMask));
        Assert.That((ctx.cc.excludeLayers.value & enemyMask) != 0, Is.EqualTo(ignoreCharacters));
        Assert.That(ctx.AnimBrain.RootMotionPlanarOnly, Is.False, "Melee must retain its vertical animation policy.");
        Assert.That(ctx.AnimBrain.RootMotionYawActive, Is.False, "Melee facing is still owned by target tracking.");

        ctx.MovementMotor.Move(Vector3.forward * 8, CharacterMovementSettings.Default);
        float distance = ctx.transform.position.z - origin.z;
        Assert.That(distance, ignoreCharacters ? Is.InRange(3.2f, 3.9f) : Is.InRange(.7f, 1.4f),
            "The enemy body obeys the per-Action setting, while the world wall always blocks.");
        ctx.MovementMotor.Move(Vector3.down * 2, CharacterMovementSettings.Default);
        Assert.That(ctx.transform.position.y, Is.GreaterThanOrEqualTo(origin.y - .1f), "The floor must still block.");

        // Exercise the additional separation path, which otherwise bypasses controller masks.
        other.size = new Vector3(1, 2, 1);
        other.transform.position = ctx.cc.bounds.center + Vector3.right * .2f;
        Physics.SyncTransforms();
        var before = ctx.transform.position;
        typeof(PlayerMovementCC).GetMethod("ResolveCharacterOverlaps", Hidden).Invoke(ctx.movement, null);
        float separation = Vector3.Distance(before, ctx.transform.position);
        Assert.That(separation, ignoreCharacters ? Is.LessThan(.001f) : Is.GreaterThan(.01f));
        other.enabled = false;

        if (completeNormally)
        {
            state.NormalizedTime = .98f;
            state.Speed = 1;
            yield return WaitForComboEnd();
        }
        else ctx.MeleeController.InterruptMelee();
        Assert.That(ctx.cc.excludeLayers.value, Is.EqualTo(preservedMask), "Release only the melee collision mask.");
        Assert.That(ctx.AnimBrain.RootMotionActive, Is.False);

        // A later Action must read its own setting rather than inheriting the previous playback.
        setting.SetValue(execution, !ignoreCharacters);
        Assert.That(ctx.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        Assert.That((ctx.cc.excludeLayers.value & enemyMask) != 0, Is.EqualTo(!ignoreCharacters));
        ctx.MeleeController.InterruptMelee();
        Assert.That(ctx.cc.excludeLayers.value, Is.EqualTo(preservedMask));
    }

    public IEnumerator RomaAirborneMeleeIgnoresGrs02Body() => RomaAirborneCollision(true);
    public IEnumerator RomaAirborneMeleeBlocksGrs02Body() => RomaAirborneCollision(false);
    public IEnumerator RomaAirborneWallBlocksGrs02Push() => RomaAirborneCollision(false, true);

    IEnumerator RomaAirborneCollision(bool ignoreCharacters, bool wallBehindPlayer = false)
    {
        yield return Setup();
        var execution = ConfigureAirborneMelee();
        Assert.That(execution.IgnoreCharacterCollisionDuringRootMotion, Is.False, "The authored Roma Action uses body blocking.");
        typeof(SkillDefinition).GetField("ignoreCharacterCollisionDuringRootMotion", Hidden).SetValue(execution, ignoreCharacters);
        var origin = ctx.transform.position;
        CollisionBox("Airborne melee floor", origin + Vector3.down * .1f, new Vector3(40, .2f, 40));
        if (wallBehindPlayer)
            CollisionBox("Airborne melee wall", origin + new Vector3(0, 2, -1.2f), new Vector3(12, 6, .1f));
        ctx.VerticalMotor.enabled = true;
        ctx.movement.enabled = true;
        var parent = Own(new GameObject("Airborne melee enemy fixture"));
        parent.SetActive(false);
        var root = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Tests/TargetRush/GRS02/GRS02_Skill1_Test.prefab"), parent.transform);
        var enemy = root.GetComponentInChildren<EnemyContext>(true);
        foreach (var tree in root.GetComponentsInChildren<Opsive.BehaviorDesigner.Runtime.BehaviorTree>(true)) tree.enabled = false;
        foreach (var driver in root.GetComponentsInChildren<AgentMoveDriver>(true)) driver.enabled = false;
        foreach (var agent in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
        foreach (var vertical in root.GetComponentsInChildren<CharacterVerticalMotor>(true)) vertical.enabled = false;
        root.transform.SetPositionAndRotation(origin + Vector3.forward * 2, Quaternion.LookRotation(Vector3.back));
        parent.SetActive(true);
        yield return null;
        yield return null;
        enemy.ResolveReferences();
        enemy.HealthSystem.SetInvincible(true); // Keep the attack moving even when Roma's hitbox connects.
        var enemySkill = Own(Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(
            "Assets/Tests/TargetRush/GRS02/Skill_2.asset")));
        Assert.That(enemySkill.IgnoreCharacterCollisionDuringRootMotion, Is.False);
        typeof(SkillDefinition).GetField("ignoreCharacterCollisionDuringRootMotion", Hidden).SetValue(enemySkill, ignoreCharacters);
        enemy.SkillManager.AssignSkillToSlot(0, enemySkill);
        var body = enemy.ColliderRefs.CharacterPositionCollider;
        Assert.That(body.transform.parent, Is.SameAs(enemy.transform));
        Vector3 bodyLocal = body.transform.localPosition;
        Assert.That(enemy.MovementMotor.UsesPlanarCharacterCollision, Is.True);
        Physics.SyncTransforms();
        int previousMask = ctx.cc.excludeLayers.value;
        Assert.That(ctx.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        Assert.That(enemy.SkillManager.TryStartCastSlot(0, SkillTargetHandle.For(ctx)).Started, Is.True);
        var state = ctx.Visual.animancer.Layers[0].CurrentState;
        var bone = ctx.Visual.ModelAnimator.transform.Find("root/c_traj/root.x");
        Assert.That(bone, Is.Not.Null);
        float maxRoot = origin.y, maxPose = 0;
        bool contacted = false;
        float deadline = Time.realtimeSinceStartup + 6;
        try
        {
            while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (!ctx.MeleeController.IsComboActive) break;
                Assert.That((ctx.cc.excludeLayers.value & LayerMask.GetMask("Enemy")) != 0, Is.EqualTo(ignoreCharacters));
                Assert.That(body.transform.localPosition, Is.EqualTo(bodyLocal), "The locomotion body must not follow the animated pose.");
                Assert.That(body.transform.localRotation, Is.EqualTo(Quaternion.identity));
                if (!ignoreCharacters && body.bounds.max.y > ctx.cc.bounds.min.y + .01f &&
                    ctx.cc.bounds.max.y > body.bounds.min.y + .01f)
                {
                    Vector3 bodyGap = body.bounds.center - ctx.cc.bounds.center;
                    bodyGap.y = 0;
                    Assert.That(bodyGap.magnitude, Is.GreaterThan(body.bounds.extents.x + ctx.cc.radius - .1f),
                        "Characters must remain blocked on XZ, including while the recipient is against a wall.");
                }
                Assert.That(ctx.DefensiveParry.IsExecuting, Is.False, "No Parry input is needed for this collision policy.");
                if (state.NormalizedTime > .05f && state.NormalizedTime < .9f)
                {
                    maxRoot = Mathf.Max(maxRoot, ctx.transform.position.y);
                    maxPose = Mathf.Max(maxPose, bone.position.y - ctx.transform.position.y);
                    Vector3 gap = body.bounds.center - ctx.cc.bounds.center;
                    gap.y = 0;
                    contacted |= gap.magnitude <= body.bounds.extents.x + ctx.cc.radius + .15f;
                }
            }
            Assert.That(ctx.MeleeController.IsComboActive, Is.False, "Action 3 must finish normally.");
            Assert.That(contacted, Is.True, "The real GRS02 body must actually reach Roma's controller.");
            Assert.That(maxPose, Is.GreaterThan(2), "The airborne pose must remain in the animation.");
            Assert.That(maxRoot - origin.y, Is.LessThan(.15f), "GRS02 must not add collision lift to Roma's jump.");
            Assert.That(ctx.cc.excludeLayers.value, Is.EqualTo(previousMask));
            if (wallBehindPlayer)
                Assert.That(ctx.transform.position.z, Is.GreaterThan(origin.z - 1.2f + ctx.cc.radius - .1f));
        }
        finally
        {
            ctx.MeleeController.InterruptMelee();
            enemy.AnimDriver.InterruptActivePlaybackForExternalControlLoss();
        }
    }
}
