using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.BehaviorDesigner.Runtime.Tasks.Composites;
using Opsive.BehaviorDesigner.Runtime.Wrappers;
using Opsive.GraphDesigner.Runtime;
using Opsive.GraphDesigner.Runtime.Variables;

/// <summary>Explicit, repeatable migration of the two companion follow branches.</summary>
public static class FormationGraphAuthoring
{
    public static readonly string[] GraphPaths = { "Assets/Scripts/AI/Aires_Behavior.asset", "Assets/Scripts/AI/AllyAI.asset" };
    public const string StateName = "FormationFollowState";
    static SharedVariable<T> Binding<T>(string name) => new() { Name = name, Scope = SharedVariable.SharingScope.Graph };

    [MenuItem("Tools/RB/AI/Split Companion Follow and Warp")]
    public static void Apply()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Stop Play Mode before migrating graphs.");
        foreach (string path in GraphPaths)
        {
            var graph = AssetDatabase.LoadAssetAtPath<Subtree>(path);
            graph.Deserialize(true);
            Undo.RecordObject(graph, "Split formation follow and warp");
            if (!Migrate(graph)) continue;
            graph.Serialize();
            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssetIfDirty(graph);
        }
    }

    public static bool Migrate(Subtree graph)
    {
        if (graph.TreeLogicNodes.SelectMany(AIContextGraphAuthoring.Tasks).OfType<WarpToFormation>().Any())
        { Validate(graph); return false; }
        var original = graph.TreeLogicNodes;
        var candidate = original.Single(n => AIContextGraphAuthoring.Tasks(n).OfType<MoveToPlayerOffsetNavMesh>().Any());
        var oldTask = AIContextGraphAuthoring.Tasks(candidate).OfType<MoveToPlayerOffsetNavMesh>().Single();
        if (AIContextGraphAuthoring.Tasks(candidate).Count() != 1)
            throw new InvalidOperationException("Follow action must be isolated before migration.");
        var variables = graph.SharedVariables.ToList();
        var existing = variables.FirstOrDefault(v => v.Name == StateName);
        if (existing != null && !(existing is SharedVariable<FormationFollowState>))
            throw new InvalidOperationException("Incompatible formation state variable.");
        if (existing == null) variables.Add(Binding<FormationFollowState>(StateName));
        graph.SharedVariables = variables.ToArray();

        var nodes = original.ToList();
        var properties = graph.LogicNodeProperties.ToList();
        int at = nodes.IndexOf(candidate);
        // Keep the original follow node GUID as the visible selector, preserve unrelated nodes.
        nodes[at] = new Selector { Index = candidate.Index, ParentIndex = candidate.ParentIndex,
            SiblingIndex = candidate.SiblingIndex, Enabled = candidate.Enabled };
        properties[at].DisplayName = "Formation: Warp or Follow";
        var warp = new WarpToFormation { context = AIContextGraphAuthoring.Binding(),
            player = Binding<GameObject>(oldTask.Taget.Name), InCombat = Binding<bool>(oldTask.InCombat.Name),
            formationState = Binding<FormationFollowState>(StateName) };
        var follow = new MoveToFormationSlotNavMesh { context = AIContextGraphAuthoring.Binding(),
            player = Binding<GameObject>(oldTask.Taget.Name), InCombat = Binding<bool>(oldTask.InCombat.Name),
            formationState = Binding<FormationFollowState>(StateName) };
        // Temporary indices are outside the old range; remap every index after insertion.
        ushort warpIndex = (ushort)original.Length, followIndex = (ushort)(original.Length + 1);
        nodes.Insert(at + 1, new StackedAction { Index = warpIndex, ParentIndex = candidate.Index,
            SiblingIndex = followIndex, Enabled = true, Tasks = new Task[] { warp } });
        nodes.Insert(at + 2, new StackedAction { Index = followIndex, ParentIndex = candidate.Index,
            SiblingIndex = ushort.MaxValue, Enabled = true, Tasks = new Task[] { follow } });
        properties.Insert(at + 1, NewProperties("WarpToFormation", properties[at].Position + new Vector2(-140, 140)));
        properties.Insert(at + 2, NewProperties("FollowFormation", properties[at].Position + new Vector2(140, 140)));
        properties[at].ConnectionGuidStrings = new[] { properties[at + 1].GuidString, properties[at + 2].GuidString };
        var map = nodes.Select((n, i) => new { n.Index, NewIndex = (ushort)i }).ToDictionary(x => x.Index, x => x.NewIndex);
        foreach (var node in nodes)
        {
            node.Index = map[node.Index];
            if (node.ParentIndex != ushort.MaxValue) node.ParentIndex = map[node.ParentIndex];
            if (node.SiblingIndex != ushort.MaxValue) node.SiblingIndex = map[node.SiblingIndex];
        }
        foreach (var evt in graph.EventNodes)
        {
            var prop = evt.GetType().GetProperty("ConnectedIndex");
            if (prop != null) prop.SetValue(evt, map[(ushort)prop.GetValue(evt)]);
        }
        graph.DisabledLogicNodes = (graph.DisabledLogicNodes ?? Array.Empty<ushort>()).Select(i => map[i]).ToArray();
        graph.TreeLogicNodes = nodes.ToArray();
        graph.LogicNodeProperties = properties.ToArray();
        Validate(graph);
        return true;
    }

    static LogicNodeProperties NewProperties(string name, Vector2 position) => new()
        { GuidString = Guid.NewGuid().ToString(), DisplayName = name, Position = position, Width = 180f };

    public static void Validate(Subtree graph)
    {
        var errors = AIContextGraphAuthoring.Validate(graph);
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
        var tasks = graph.TreeLogicNodes.SelectMany(AIContextGraphAuthoring.Tasks).ToArray();
        if (tasks.OfType<WarpToFormation>().Count() != 1 || tasks.OfType<MoveToFormationSlotNavMesh>().Count() != 1)
            throw new InvalidOperationException("Expected one explicit Warp and one Follow action.");
        foreach (var task in tasks.Where(t => t is WarpToFormation || t is MoveToFormationSlotNavMesh))
        {
            var state = (SharedVariable<FormationFollowState>)task.GetType().GetField("formationState").GetValue(task);
            if (state == null || state.Name != StateName || state.Scope != SharedVariable.SharingScope.Graph)
                throw new InvalidOperationException("Formation tasks must share graph-local state.");
        }
    }
}
