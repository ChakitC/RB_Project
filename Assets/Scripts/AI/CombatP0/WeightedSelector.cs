using System;
using System.Collections.Generic;
using Opsive.BehaviorDesigner.Runtime.Components;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Composites;
using Opsive.GraphDesigner.Runtime;
using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Combat")]
public sealed class WeightedSelector : CompositeNode, IConditionalAbortParent
{
    [SerializeField] ConditionalAbortType abortType;
    // Graph Designer remaps node references when nodes are moved or subtrees are instantiated.
    [SerializeField] ILogicNode[] branches = Array.Empty<ILogicNode>();
    [SerializeField] int[] weights = Array.Empty<int>();

    struct Candidate
    {
        public ushort Index;
        public int Weight;
    }

    [NonSerialized] List<Candidate> remaining;
    [NonSerialized] ushort active = ushort.MaxValue;
    public override ushort NextChildIndex => active;
    public ConditionalAbortType AbortType { get => abortType; set => abortType = value; }

    public int GetWeight(ILogicNode branch)
    {
        int i = Array.IndexOf(branches, branch);
        return i >= 0 && i < weights.Length ? weights[i] : 1;
    }

    public void SetWeight(ILogicNode branch, int weight)
    {
        if (branch == null) throw new ArgumentNullException(nameof(branch));
        int i = Array.IndexOf(branches, branch);
        if (i < 0)
        {
            i = branches.Length;
            Array.Resize(ref branches, i + 1);
            Array.Resize(ref weights, i + 1);
            branches[i] = branch;
        }
        weights[i] = Mathf.Max(0, weight);
    }

    public override void OnStart()
    {
        active = ushort.MaxValue;
        remaining ??= new List<Candidate>();
        remaining.Clear();
        var tasks = m_BehaviorTree.World.EntityManager.GetBuffer<TaskComponent>(m_BehaviorTree.Entity, true);
        for (int child = RuntimeIndex + 1; child < tasks.Length && tasks[child].ParentIndex == RuntimeIndex;
             child = tasks[child].SiblingIndex)
        {
            var node = m_BehaviorTree.GetTask(child);
            int weight = GetWeight(node);
            if (node.Enabled && weight > 0)
                remaining.Add(new Candidate { Index = (ushort)child, Weight = weight });
        }
    }

    public override TaskStatus OnUpdate()
    {
        if (active != ushort.MaxValue)
        {
            var status = m_BehaviorTree.GetRuntimeNodeStatus(active);
            if (status == TaskStatus.Success) return TaskStatus.Success;
            if (status == TaskStatus.Queued || status == TaskStatus.Running) return TaskStatus.Running;
        }
        if (remaining == null || remaining.Count == 0) return TaskStatus.Failure;

        double total = 0;
        foreach (var candidate in remaining) total += candidate.Weight;
        double roll = UnityEngine.Random.value * total;
        int pick = 0;
        while (pick < remaining.Count - 1 && roll >= remaining[pick].Weight)
            roll -= remaining[pick++].Weight;
        active = remaining[pick].Index;
        remaining.RemoveAt(pick);
        return TaskStatus.Running;
    }
}
