using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Animancer;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class RomaAirborneOverlapProbe
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Output = "P:/Game_RB_Project/BuildArtifacts/RomaAirborneOverlap";
    static readonly StringBuilder Csv = new();
    public static string Start()
    {
        if (!Application.isPlaying) return "Play Mode required";
        System.IO.Directory.CreateDirectory(Output);
        Csv.Clear(); Csv.AppendLine("mode,time,normalized,rootY,rootZ,boneY,animDeltaY,enemyY,enemyZ,exclude,grounded,verticalOwned");
        var host = Object.FindAnyObjectByType<DefensiveParryTestHarness>();
        host.StartCoroutine(Run(host));
        return "Probe started";
    }
    static IEnumerator Run(DefensiveParryTestHarness host)
    {
        bool enabled = host.enabled, automatic = host.autoParry;
        host.enabled = false; host.autoParry = false;
        System.IO.File.WriteAllText(Output + "/status.txt", "running");
        try
        {
            foreach (var mode in new[] { "baseline", "body", "noBody", "noSeparation", "noSeparationNoBody", "noSeparationIgnore" })
                yield return Trial(mode);
            System.IO.File.WriteAllText(Output + "/status.txt", "complete");
        }
        finally
        {
            System.IO.File.WriteAllText(Output + "/trace.csv", Csv.ToString());
            host.enabled = enabled; host.autoParry = automatic;
        }
    }
    static IEnumerator Trial(string mode)
    {
        var fixture = new PlayerNormalAttackTestFixture();
        var owned = new List<Object>();
        PlayerContext player = null; EnemyContext enemy = null;
        try
        {
            yield return (IEnumerator)typeof(PlayerNormalAttackTestFixture).GetMethod("Setup", Hidden).Invoke(fixture, null);
            player = (PlayerContext)typeof(PlayerNormalAttackTestFixture).GetField("ctx", Hidden).GetValue(fixture);
            var stats = Object.Instantiate(player.baseStats); owned.Add(stats);
            var profile = Object.Instantiate(stats.animProfile); owned.Add(profile); stats.animProfile = profile;
            var combo = Object.Instantiate(profile.lightMeleeSkill); owned.Add(combo); profile.lightMeleeSkill = combo;
            typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, new List<SkillComboStep> { combo.ComboSteps[2] });
            player.baseStats = stats; player.AnimBrain.SetAnimProfileOverride(profile);
            var floor = new GameObject("Probe floor"); owned.Add(floor);
            floor.transform.position = player.transform.position + Vector3.down * .1f;
            floor.AddComponent<BoxCollider>().size = new Vector3(40, .2f, 40);
            player.VerticalMotor.enabled = true;
            player.movement.enabled = !mode.StartsWith("noSeparation", StringComparison.Ordinal);
            if (mode == "noSeparationIgnore") player.cc.excludeLayers |= LayerMask.GetMask("Enemy");
            if (mode != "baseline")
            {
                var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tests/TargetRush/GRS02/GRS02_Skill1_Test.prefab"));
                owned.Add(root); enemy = root.GetComponentInChildren<EnemyContext>(true);
                foreach (var x in root.GetComponentsInChildren<Opsive.BehaviorDesigner.Runtime.BehaviorTree>(true)) x.enabled = false;
                foreach (var x in root.GetComponentsInChildren<AgentMoveDriver>(true)) x.enabled = false;
                foreach (var x in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) x.enabled = false;
                foreach (var x in root.GetComponentsInChildren<CharacterVerticalMotor>(true)) x.enabled = false;
                root.transform.SetPositionAndRotation(player.transform.position + Vector3.forward * 2, Quaternion.LookRotation(Vector3.back));
                yield return null; yield return null;
                enemy.ResolveReferences(); enemy.HealthSystem.SetInvincible(true);
                if (mode == "noBody" || mode == "noSeparationNoBody") enemy.ColliderRefs.CharacterPositionCollider.enabled = false;
                enemy.SkillManager.AssignSkillToSlot(0, AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Tests/TargetRush/GRS02/Skill_2.asset"));
            }
            Physics.SyncTransforms();
            player.MeleeController.TryStartMelee(MeleeType.Light);
            if (enemy != null) enemy.SkillManager.TryStartCastSlot(0, SkillTargetHandle.For(player));
            var state = player.AnimBrain.GetComponent<AnimancerComponent>().Layers[0].CurrentState;
            var animator = player.AnimBrain.GetComponent<AnimancerComponent>().Animator;
            var bone = animator.transform.Find("root/c_traj/root.x");
            float began = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - began < 7 && (player.MeleeController.IsComboActive || Time.realtimeSinceStartup - began < 3))
            {
                yield return new WaitForEndOfFrame();
                var values = new float[] { Time.realtimeSinceStartup - began, state.NormalizedTime,
                    player.transform.position.y, player.transform.position.z, bone != null ? bone.position.y : float.NaN,
                    animator.deltaPosition.y, enemy != null ? enemy.transform.position.y : float.NaN,
                    enemy != null ? enemy.transform.position.z : float.NaN };
                Csv.Append(mode).Append(',').Append(string.Join(",", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture))))
                    .Append(',').Append(player.cc.excludeLayers.value).Append(',').Append(player.VerticalMotor.IsGrounded)
                    .Append(',').Append(player.MovementMotor.RootMotionOwnsY).AppendLine();
            }
        }
        finally
        {
            player?.MeleeController?.InterruptMelee();
            enemy?.AnimDriver?.InterruptActivePlaybackForExternalControlLoss();
            fixture.TearDown();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            System.IO.File.WriteAllText(Output + "/trace.csv", Csv.ToString());
        }
    }
}
