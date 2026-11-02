#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

// Cache only asset dependencies, never character bindings or Bone validation results.
// Imports update the affected graph; Save synchronously finishes any pending work.
[InitializeOnLoad]
internal static class SkillHitboxPrefabDependencyIndex
{
    static readonly Dictionary<string, string[]> dependencies = new(StringComparer.Ordinal);
    static readonly Dictionary<string, HashSet<string>> dependents = new(StringComparer.Ordinal);
    static readonly HashSet<string> dirty = new(StringComparer.Ordinal);
    static HashSet<string> prefabPaths;
    static bool inventoryDirty = true;
    static bool updating;
    internal static int DependencyReadCount { get; private set; }

    static SkillHitboxPrefabDependencyIndex() => ScheduleUpdate();

    static bool IsPrefab(string path) => path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

    internal static void AssetsChanged(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        // A moved/deleted dependency changes paths in its parent prefabs too. Walk
        // the old graph before removing entries, including variants/nested prefabs.
        var changed = imported.Concat(deleted).Concat(moved).Concat(movedFrom).ToArray();
        var visited = new HashSet<string>(changed, StringComparer.Ordinal);
        var queue = new Queue<string>(visited);
        while (queue.Count > 0)
        {
            string path = queue.Dequeue();
            if (IsPrefab(path)) dirty.Add(path);
            if (!dependents.TryGetValue(path, out var parents)) continue;
            foreach (string parent in parents)
                if (visited.Add(parent)) queue.Enqueue(parent);
        }
        foreach (string path in deleted.Concat(movedFrom))
        {
            Remove(path);
            dirty.Remove(path);
        }
        if (changed.Any(IsPrefab)) inventoryDirty = true;
        if (inventoryDirty || dirty.Count > 0) ScheduleUpdate();
    }

    static void ScheduleUpdate()
    {
        if (updating) return;
        updating = true;
        EditorApplication.update += Update;
    }

    static void StopUpdate()
    {
        updating = false;
        EditorApplication.update -= Update;
    }

    static void Update()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        double deadline = EditorApplication.timeSinceStartup + .004;
        EnsureInventory();
        while (dirty.Count > 0 && EditorApplication.timeSinceStartup < deadline) ReadNext();
        if (dirty.Count == 0) StopUpdate();
    }

    static void EnsureInventory()
    {
        if (!inventoryDirty) return;
        prefabPaths = new HashSet<string>(AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath), StringComparer.Ordinal);
        foreach (string path in dependencies.Keys.Where(path => !prefabPaths.Contains(path)).ToArray()) Remove(path);
        dirty.RemoveWhere(path => !prefabPaths.Contains(path));
        foreach (string path in prefabPaths)
            if (!dependencies.ContainsKey(path)) dirty.Add(path);
        inventoryDirty = false;
    }

    static void Remove(string path)
    {
        if (!dependencies.TryGetValue(path, out var previous)) return;
        foreach (string dependency in previous)
            if (dependents.TryGetValue(dependency, out var parents))
            {
                parents.Remove(path);
                if (parents.Count == 0) dependents.Remove(dependency);
            }
        dependencies.Remove(path);
    }

    static void ReadNext()
    {
        string path = dirty.First();
        var next = AssetDatabase.GetDependencies(path, false);
        DependencyReadCount++;
        Remove(path);
        dependencies[path] = next;
        foreach (string dependency in next)
        {
            if (!dependents.TryGetValue(dependency, out var parents))
                dependents.Add(dependency, parents = new HashSet<string>(StringComparer.Ordinal));
            parents.Add(path);
        }
        dirty.Remove(path);
    }

    internal static HashSet<string> FindReferencingPrefabs(IEnumerable<string> owners)
    {
        EnsureInventory();
        // Never use a partial index to approve Save. Usually the sliced background
        // warm-up has finished; an immediate Save pays only for pending entries.
        while (dirty.Count > 0) ReadNext();
        StopUpdate();
        var visited = new HashSet<string>(owners, StringComparer.Ordinal);
        var queue = new Queue<string>(visited);
        var result = new HashSet<string>(StringComparer.Ordinal);
        while (queue.Count > 0)
        {
            if (!dependents.TryGetValue(queue.Dequeue(), out var parents)) continue;
            foreach (string path in parents)
                if (visited.Add(path)) { result.Add(path); queue.Enqueue(path); }
        }
        return result;
    }
}
#endif
