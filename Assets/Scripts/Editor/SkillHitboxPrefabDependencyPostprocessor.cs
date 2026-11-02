#if UNITY_EDITOR
using UnityEditor;

internal sealed class SkillHitboxPrefabDependencyPostprocessor : AssetPostprocessor
{
    static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
    {
        SkillHitboxPrefabDependencyIndex.AssetsChanged(importedAssets, deletedAssets, movedAssets, movedFromAssetPaths);
    }
}
#endif
