using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal static class ComboGraphLayout
{
    public static Dictionary<string, Vector2> Arrange(SkillDefinition graph)
    {
        var result = new Dictionary<string, Vector2>();
        var valid = new HashSet<string>(graph.ComboSteps.Select(s => s.EntryId)) { ComboGraphEdge.Start };
        var outgoing = graph.ComboGraphEdges.Where(e => e != null && valid.Contains(e.to))
            .GroupBy(e => e.from).ToDictionary(g => g.Key, g => g.Select(e => e.to).ToArray());
        int row = 0;
        void Visit(string id, int depth)
        {
            if (result.ContainsKey(id)) return;
            result[id] = new Vector2(60 + depth * 330, 80 + row * 210);
            if (!outgoing.TryGetValue(id, out var targets)) return;
            bool first = true;
            foreach (var target in targets)
            {
                if (result.ContainsKey(target)) continue;
                if (!first) row++;
                first = false; Visit(target, depth + 1);
            }
        }
        Visit(ComboGraphEdge.Start, 0);
        foreach (var step in graph.ComboSteps)
            if (!result.ContainsKey(step.EntryId)) { row += 2; Visit(step.EntryId, 0); }
        return result;
    }

    public static HashSet<string> Reachable(SkillDefinition graph)
    {
        var found = new HashSet<string>(); var queue = new Queue<string>(); queue.Enqueue(ComboGraphEdge.Start);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue(); if (!found.Add(id)) continue;
            foreach (var edge in graph.ComboGraphEdges)
                if (edge != null && edge.from == id && !found.Contains(edge.to)) queue.Enqueue(edge.to);
        }
        return found;
    }
}
