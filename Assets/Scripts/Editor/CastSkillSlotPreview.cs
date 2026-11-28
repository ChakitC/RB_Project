using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Opsive.GraphDesigner.Editor;
using Opsive.GraphDesigner.Runtime;
using UnityEditor;
using UnityEngine;

internal static class CastSkillSlotPreview
{
    // The existing private field is also the key in serialized Behavior Designer graphs.
    internal static readonly FieldInfo Slot = typeof(TryCastSkillFromSlot).GetField("SlotIndex",
        BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly Dictionary<IGraph, CharacteContext> previews = new();
    static readonly Dictionary<IGraph, CharacteContext> inferred = new();
    internal static event Action<IGraph> Changed;

    static CastSkillSlotPreview() => EditorApplication.projectChanged += inferred.Clear;

    internal static CharacteContext Owner(IGraph graph, GraphWindow window)
    {
        if (graph == null) return null;
        var component = graph as Component;
        if (!component && window != null && window.Graph == graph)
            component = window.AttachedToGraph?.Graph as Component;
        if (component) return component.GetComponentInParent<CharacteContext>();
        if (previews.TryGetValue(graph, out var chosen) && chosen) return chosen;
        if (inferred.TryGetValue(graph, out var cached)) return cached;
        string path = AssetDatabase.GetAssetPath(graph as UnityEngine.Object);
        if (string.IsNullOrEmpty(path)) return null;
        var folder = Path.GetDirectoryName(path).Replace('\\', '/');
        var owners = Directory.EnumerateFiles(folder, "*.prefab")
            .Select(p => p.Replace('\\', '/'))
            .Where(p => AssetDatabase.GetDependencies(p, false).Contains(path))
            .SelectMany(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponentsInChildren<CharacteContext>(true))
            .Take(2).ToArray();
        return inferred[graph] = owners.Length == 1 ? owners[0] : null;
    }

    internal static void Choose(IGraph graph, CharacteContext owner)
    {
        if (owner) previews[graph] = owner;
        else previews.Remove(graph);
        Notify(graph);
    }

    internal static void Notify(IGraph graph) => Changed?.Invoke(graph);

    internal static List<string> Labels(CharacteContext owner)
    {
        var labels = new List<string>();
        if (!owner || !owner.SkillManager) return labels;
        var manager = owner.SkillManager;
        if (Application.IsPlaying(owner))
        {
            foreach (var slot in manager.AutonomousSlots)
                labels.Add(Label(labels.Count, slot?.skillAsset));
            return labels;
        }
        using var serialized = new SerializedObject(manager);
        var slots = serialized.FindProperty("autonomousSlots");
        var stats = owner.baseStats ? owner.baseStats.skillSlots : null;
        for (int i = 0; i < Mathf.Max(slots.arraySize, stats?.Count ?? 0); i++)
        {
            var entry = stats != null && i < stats.Count ? stats[i] : null;
            UnityEngine.Object skill = null;
            if (entry != null)
            {
                if (entry.TryGetDefaultOption(out _, out var option)) skill = option.skillAsset;
            }
            else if (i < slots.arraySize)
                skill = slots.GetArrayElementAtIndex(i).FindPropertyRelative("skillAsset").objectReferenceValue;
            labels.Add(Label(i, skill));
        }
        return labels;
    }

    static string Label(int index, UnityEngine.Object skill) => $"{index} · {(skill ? skill.name : "ว่าง")}";
}
