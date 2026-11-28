using System;
using System.Collections.Generic;
using UnityEditor;

internal sealed class SkillAssetCreationTracker : AssetModificationProcessor
{
    // Unity reports a copied .asset here before its objects are available to inspect.
    static readonly HashSet<string> created = new(StringComparer.Ordinal);

    static void OnWillCreateAsset(string path)
    {
        if (path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            created.Add(path);
    }

    internal static bool Take(string path) => created.Remove(path);
}
