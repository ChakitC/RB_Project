using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Wrappers;
using UnityEditor;
using UnityEngine;

public sealed partial class AICombatP0Checks
{
    public IEnumerator WeightedSpecialUsesBranchWeights() => CheckBranchWeights("Choose a ready special");
    public IEnumerator WeightedBasicUsesBranchWeights() => CheckBranchWeights("Choose ready basic attack");

    IEnumerator CheckBranchWeights(string selectorName)
    {
        var boss = SpawnTrainingBoss(17f);
        opponent.gameObject.SetActive(false);
        yield return null;
        var tree = boss.GetComponentInChildren<BehaviorTree>();
        var graph = AssetDatabase.LoadAssetAtPath<Subtree>("Assets/Data/Map/XGRH01Training/XGRH01_Combat.asset");
        graph.Deserialize(true);
        var authored = graph.TreeLogicNodes.OfType<WeightedSelector>()
            .Single(s => graph.LogicNodeProperties[s.Index].DisplayName == selectorName);
        var selector = (WeightedSelector)tree.GetTask(authored.Index);
        var nodes = graph.TreeLogicNodes.Where(n => n.ParentIndex == authored.Index).ToArray();
        Assert.AreEqual(3, nodes.Length);
        var branches = nodes.Select(n => tree.GetTask(n.Index)).ToArray();
        var hits = new int[branches.Length];
        var random = UnityEngine.Random.state;
        try
        {
            // Check the prefab inherited the authored values, then exercise unequal weights on this actor only.
            int[] testWeights = { 20, 30, 50 };
            for (int i = 0; i < branches.Length; i++)
            {
                Assert.AreEqual(authored.GetWeight(nodes[i]), selector.GetWeight(branches[i]));
                selector.SetWeight(branches[i], testWeights[i]);
            }
            UnityEngine.Random.InitState(3602);
            for (int i = 0; i < 1000; i++)
            {
                selector.OnStart();
                Assert.AreEqual(TaskStatus.Running, selector.OnUpdate());
                int selected = Array.FindIndex(branches, b => b.RuntimeIndex == selector.NextChildIndex);
                Assert.GreaterOrEqual(selected, 0);
                hits[selected]++;
            }
            // The target is inactive and the tree does not tick between these calls.
            // Every failed/inactive child must be tried once before falling back.
            selector.OnStart();
            var tried = new System.Collections.Generic.HashSet<ushort>();
            foreach (var branch in branches)
            {
                Assert.AreEqual(TaskStatus.Running, selector.OnUpdate());
                Assert.IsTrue(tried.Add(selector.NextChildIndex), "Repeated a failed branch.");
            }
            Assert.AreEqual(TaskStatus.Failure, selector.OnUpdate());
            for (int i = 0; i < nodes.Length; i++)
            {
                int weight = testWeights[i];
                Assert.AreEqual(weight, selector.GetWeight(branches[i]));
                Assert.That(hits[i], Is.EqualTo(weight * 10).Within(55));
                selector.SetWeight(branches[i], 0);
            }
            selector.OnStart();
            Assert.AreEqual(TaskStatus.Failure, selector.OnUpdate());
            selector.SetWeight(branches[1], 1);
            selector.OnStart();
            Assert.AreEqual(TaskStatus.Running, selector.OnUpdate());
            Assert.AreEqual(branches[1].RuntimeIndex, selector.NextChildIndex);
        }
        finally { UnityEngine.Random.state = random; }
    }

    public IEnumerator WeightedSpecialWakesFromOrbitAndTracksShot()
    {
        var boss = SpawnTrainingBoss(6f);
        var manager = boss.SkillManager;
        for (int i = 0; i < manager.AutonomousSlots.Count; i++)
            if (i != 4) manager.ClearSlot(i);
        var tree = boss.GetComponentInChildren<BehaviorTree>();
        var orbits = tree.FindTasks<TargetOrbitNavMesh>();
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(4, out var shot));
        ActiveSkillCastInfo started = default;
        manager.CastStarted += cast => started = cast;
        float deadline = Time.realtimeSinceStartup + 10f;
        while (!orbits.Any(o => o.Status == TaskStatus.Running) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsTrue(orbits.Any(o => o.Status == TaskStatus.Running), "Boss must be circling before target moves.");
        Assert.IsFalse(started.IsValid);
        int released = 0;
        float angle = 180;
        manager.ProjectileReleased += (request, _) =>
        {
            if (request != started.RequestId) return;
            released++;
            angle = Vector3.Angle(boss.transform.forward,
                Vector3.ProjectOnPlane(opponent.transform.position - boss.transform.position, Vector3.up));
        };
        opponent.transform.position = boss.transform.position + boss.transform.forward * 9f;
        deadline = Time.realtimeSinceStartup + 2f;
        while (!started.IsValid && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreSame(shot, started.SkillDef, "Entering cast range must interrupt orbit.");
        opponent.transform.position = boss.transform.position + Quaternion.AngleAxis(30f, Vector3.up) * boss.transform.forward * 9f;
        int expected = shot.projectileReleases.Count;
        deadline = Time.realtimeSinceStartup + 6f;
        while (released < expected && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.Greater(expected, 0);
        Assert.AreEqual(expected, released);
        Assert.LessOrEqual(angle, 1.1f, "Track the moving target through the last release.");
    }
}
