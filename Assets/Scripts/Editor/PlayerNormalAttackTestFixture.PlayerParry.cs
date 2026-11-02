using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Animancer;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

public sealed partial class PlayerNormalAttackTestFixture
{
    public IEnumerator PlayerParryWindow(string scenario)
    {
        yield return Setup();
        var original = ctx.baseStats;
        var stats = Own(Object.Instantiate(original));
        var profile = Own(Object.Instantiate(original.animProfile));
        var combo = Own(Object.Instantiate(profile.lightMeleeSkill));
        stats.animProfile = profile; profile.lightMeleeSkill = combo;
        stats.defensiveParry = Own(Object.Instantiate(ctx.DefensiveParry.Settings));
        stats.defensiveParry.hitLagDuration = 0; stats.defensiveParry.cameraEnabled = false;
        stats.defensiveParry.impactVfx = null; stats.defensiveParry.impactCue = null;
        ctx.baseStats = stats; ctx.AnimBrain.SetAnimProfileOverride(profile);
        ctx.interruptionCommand.defensiveParryEnabled = true;
        string id = combo.ComboSteps[0].EntryId;
        combo.SetComboPlayerParryEnabled(id, true);
        combo.EditComboPlayerParryWindow(id, 0, new Vector2(0, 1));
        if (scenario == "Disabled") combo.SetComboPlayerParryEnabled(id, false);
        if (scenario == "Outside") combo.EditComboPlayerParryWindow(id, 0, new Vector2(.8f, .9f));
        if (scenario == "EarlyHeld") combo.EditComboPlayerParryWindow(id, 0, new Vector2(.25f, 1));
        if (scenario == "MissingProfile") profile.parry = new ParryAnimationSettings();

        var floor = Own(new GameObject("GRS02 Parry test floor"));
        floor.transform.position = ctx.transform.position + Vector3.down * .1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(40, .2f, 40);
        var parent = Own(new GameObject("GRS02 Parry test enemy"));
        parent.SetActive(false);
        var enemyRoot = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Tests/TargetRush/GRS02/GRS02_Skill1_Test.prefab"), parent.transform);
        var enemy = enemyRoot.GetComponentInChildren<EnemyContext>(true);
        foreach (var tree in enemyRoot.GetComponentsInChildren<Opsive.BehaviorDesigner.Runtime.BehaviorTree>(true)) tree.enabled = false;
        foreach (var driver in enemyRoot.GetComponentsInChildren<AgentMoveDriver>(true)) driver.enabled = false;
        foreach (var vertical in enemyRoot.GetComponentsInChildren<CharacterVerticalMotor>(true)) vertical.enabled = false;
        foreach (var agent in enemyRoot.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
        enemyRoot.transform.SetPositionAndRotation(ctx.transform.position + Vector3.forward * 5, Quaternion.LookRotation(Vector3.back));
        parent.SetActive(true);
        yield return null; yield return null;
        enemy.ResolveReferences();
        var source = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Tests/TargetRush/GRS02/Skill_2.asset");
        var skill = Own(Object.Instantiate(source));
        Assert.That(source.ParrySettings.windows.All(w => w.onSuccess == DefensiveParryOutcome.InterruptSkill), Is.True);
        int window = scenario == "ThirdImpact" ? 2 : 0;
        if (scenario == "Continue") skill.ParrySettings.windows[window].onSuccess = DefensiveParryOutcome.ContinueSkill;
        if (scenario == "EnemyDisabled") skill.ParrySettings.enabled = false;
        enemy.SkillManager.AssignSkillToSlot(0, skill);
        NavMeshDataInstance navigation = default;
        try
        {
            var sources = new List<NavMeshBuildSource> { new() { shape = NavMeshBuildSourceShape.Box,
                transform = floor.transform.localToWorldMatrix, size = new Vector3(40, .2f, 40) } };
            var navigationData = Own(NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(ctx.transform.position, new Vector3(44, 8, 44)), Vector3.zero, Quaternion.identity));
            navigation = NavMesh.AddNavMeshData(navigationData);
            Assert.That(NavMesh.SamplePosition(enemy.transform.position, out var spawn, .25f, NavMesh.AllAreas), Is.True);
            enemy.transform.position = spawn.position;
            int request = 0;
            AnimancerState enemyState = null;
            if (scenario != "NoThreat")
            {
                var cast = enemy.SkillManager.TryStartCastSlot(0, SkillTargetHandle.For(ctx));
                Assert.That(cast.Started, Is.True, cast.ToString()); request = cast.RequestId;
                enemyState = enemy.AnimBrain.GetComponent<AnimancerComponent>().Layers[0].CurrentState;
                enemyState.Speed = 0;
                enemyState.NormalizedTime = scenario == "EnemyClosed" ? .01f : skill.ParrySettings.windows[window].startNormalized + .01f;
            }
            Physics.SyncTransforms();
            Buttons(left: true); AssertLight(); Buttons(); Buttons(left: true); Buttons();
            var action = input.actions.FindAction("Parry", true);
            var key = action.controls.OfType<UnityEngine.InputSystem.Controls.KeyControl>().First(c => c.device == keyboard).keyCode;
            void ParryButton(bool pressed)
            {
                InputSystem.QueueStateEvent(keyboard, pressed ? new KeyboardState(key) : new KeyboardState());
                InputSystem.Update();
            }
            if (scenario == "Menu") ctx.stateHub.AcquireUIStateToken(UIStateId.Inventory);
            if (scenario == "Obstructed")
            {
                var obstruction = Own(new GameObject("GRS02 Parry obstruction"));
                obstruction.transform.position = ctx.transform.position + new Vector3(0, 1, 2.5f);
                obstruction.AddComponent<BoxCollider>().size = new Vector3(4, 2, .3f);
                Physics.SyncTransforms();
            }
            float health = ctx.HealthSystem.currentHealth;
            int impactCount = 0;
            float impactPose = -1;
            ctx.DefensiveParry.Impacted += _ => { impactCount++; impactPose = enemyState != null ? enemyState.NormalizedTime : -1; };
            bool accepted = scenario == "Success" || scenario == "Tap" || scenario == "Cancel" || scenario == "Continue" || scenario == "ThirdImpact";
            if (accepted) enemyState.Speed = 1;
            if (scenario == "Success") ctx.movement.enabled = true;
            if (scenario != "NoInput") ParryButton(true);
            if (scenario == "Tap") ParryButton(false);
            if (scenario == "EarlyHeld")
            {
                float deadline = Time.realtimeSinceStartup + 3;
                while (!ctx.MeleeController.IsPlayerParryWindowOpen && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(ctx.MeleeController.IsPlayerParryWindowOpen, Is.True);
                Assert.That(ctx.DefensiveParry.IsExecuting, Is.False, "Held input cannot accept a newly opened window.");
                yield break;
            }
            string diagnostic = $"{scenario}: {enemy.DefensiveParryAttack.DescribeParryCommand(ctx)} / " +
                ctx.DefensiveParry.DescribeParryReadiness(ctx, enemy.DefensiveParryAttack);
            if (accepted && !ctx.DefensiveParry.IsExecuting)
            {
                var direction = (enemy.transform.position - ctx.transform.position).normalized;
                var destination = ctx.transform.position + direction * skill.ParrySettings.approachStandOff;
                bool nav = NavMesh.SamplePosition(destination, out var hit, .25f, NavMesh.AllAreas);
                var body = enemy.cc != null ? enemy.cc : enemy.ColliderRefs?.CharacterPositionCollider;
                bool footprint = CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, enemy.transform, out var shape, out var error);
                diagnostic += $" player={ctx.transform.position} enemy={enemy.transform.position} forward={enemy.transform.forward} " +
                    $"nav={nav}:{hit.position} footprint={footprint}:{error}:{body?.bounds} playback=" +
                    typeof(DefensiveParryAttack).GetMethod("CanPlanApproachPlayback", Hidden).Invoke(enemy.DefensiveParryAttack, null);
                var motorType = typeof(DefensiveParryAttack).Assembly.GetType("DefensiveParryApproachMotor");
                var hiddenStatic = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
                diagnostic += " ground=" + motorType.GetMethod("HasGround", hiddenStatic).Invoke(null, new object[] { hit.position, skill.ParrySettings.worldLayers }) +
                    " path=" + motorType.GetMethod("PathClear", hiddenStatic).Invoke(null, new object[] { enemy, shape, hit.position, skill.ParrySettings.worldLayers });
            }
            Assert.That(ctx.DefensiveParry.IsExecuting, Is.EqualTo(accepted), diagnostic);
            Assert.That(ctx.MeleeController.IsComboActive, Is.EqualTo(!accepted), diagnostic);
            if (!accepted)
            {
                var damage = ctx.HealthSystem.TakeDamage(new DamageContext(10, enemy.gameObject, "guard-gate-test", "hit", 123, 0, PassiveEventOrigin.External));
                Assert.That(damage.WasPrevented, Is.False, "An open player window or rejected press must not intercept damage.");
                Assert.That(ctx.HealthSystem.currentHealth, Is.LessThan(health));
                Assert.That(ctx.DefensiveParry.IsExecuting, Is.False);
                yield break;
            }
            Assert.That(enemy.DefensiveParryAttack.Defender, Is.SameAs(ctx.DefensiveParry));
            Assert.That(ctx.DefensiveParry.RequestId, Is.EqualTo(request), "Use the enemy request, not a second melee guard session.");
            Assert.That(impactCount, Is.Zero, "Accepted input starts preparation; Impact must wait for the authored marker.");
            foreach (var hit in ctx.GetComponentsInChildren<SkillHitboxGroup>(true))
                foreach (var collider in hit.Colliders) Assert.That(collider.enabled, Is.False);
            if (scenario == "Cancel") ctx.DefensiveParry.Cancel();
            else
            {
                float deadline = Time.realtimeSinceStartup + 4;
                while (impactCount == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(impactCount, Is.EqualTo(1), enemy.DefensiveParryAttack.LastResult);
                Assert.That(impactPose, Is.EqualTo(skill.ParrySettings.windows[window].impactNormalized).Within(.015f));
                Assert.That(ctx.HealthSystem.currentHealth, Is.EqualTo(health));
                bool continues = scenario == "Continue";
                Assert.That(enemy.AnimDriver.TryGetSkillAnimationPhase(request, out _, out _), Is.EqualTo(continues));
                if (!continues)
                    foreach (var hit in enemy.GetComponentsInChildren<SkillHitboxGroup>(true))
                        foreach (var collider in hit.Colliders) Assert.That(collider.enabled, Is.False);
                while ((ctx.DefensiveParry.IsExecuting || enemy.KnockbackMotor.IsActive) && Time.realtimeSinceStartup < deadline) yield return null;
                if (!continues)
                {
                    Vector3 stopped = enemy.transform.position;
                    yield return new WaitForSecondsRealtime(.2f);
                    Assert.That(Vector3.Distance(stopped, enemy.transform.position), Is.LessThan(.03f), "Root motion must not resume after recoil.");
                }
            }
            Assert.That(ctx.DefensiveParry.IsExecuting, Is.False);
            Assert.That(ctx.FieldAllyMember.IsReserved, Is.False);
            Assert.That(ctx.movement.enabled, Is.EqualTo(scenario == "Success"));
            Assert.That(ctx.MeleeController.IsComboActive, Is.False, "The queued follow-up stays cleared.");
            Buttons(left: true); AssertLight();
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.Zero);
        }
        finally
        {
            ctx.DefensiveParry.Cancel(); ctx.MeleeController.InterruptMelee();
            enemy.AnimDriver.InterruptActivePlaybackForExternalControlLoss();
            if (navigation.valid) navigation.Remove();
            ctx.baseStats = original; ctx.AnimBrain.SetAnimProfileOverride(original.animProfile);
        }
    }
}
