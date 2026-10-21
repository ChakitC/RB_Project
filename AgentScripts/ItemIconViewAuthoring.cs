using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class ItemIconViewAuthoring
{
    static readonly Dictionary<Type, string> Fields = new Dictionary<Type, string>
    {
        {typeof(InventorySlotUI), "iconImage"},
        {typeof(DragItemUI), "iconImage"},
        {typeof(BasementAccessorySlotView), "icon"},
        {typeof(BasementGunMenuWeaponCard), "icon"},
        {typeof(BasementGunMenuWeapons), "equippedIcon"},
        {typeof(BasementSupplyItemCard), "icon"},
        {typeof(BasementSupplyScreenController), "detailIcon"},
        {typeof(ShopItemRowUI), "iconImage"}
    };

    public static string Run()
    {
        var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/ItemIconView.prefab");
        var paths = AssetDatabase.FindAssets("t:Prefab", new[] {"Assets/Prefab"})
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponentsInChildren<MonoBehaviour>(true)
                .Any(c => c != null && Fields.ContainsKey(c.GetType())))
            .OrderBy(p => AssetDatabase.GetDependencies(p).Length).ToArray();
        var report = new List<string>();
        foreach (var path in paths)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            int added = 0;
            bool dirty = false;
            try
            {
                foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (component == null || !Fields.TryGetValue(component.GetType(), out var field)) continue;
                    var so = new SerializedObject(component);
                    var icon = so.FindProperty(field).objectReferenceValue as Image;
                    if (icon == null) continue;
                    if (component is InventorySlotUI)
                    {
                        var legacy = so.FindProperty("rarityFrameImage").objectReferenceValue as Image;
                        if (legacy != null) UnityEngine.Object.DestroyImmediate(legacy.gameObject);
                        foreach (var old in new[] {"rarityFrameImage", "commonRarityFrame", "rareRarityFrame", "epicRarityFrame"})
                            if (so.FindProperty(old).objectReferenceValue != null) { so.FindProperty(old).objectReferenceValue = null; dirty = true; }
                        dirty |= so.ApplyModifiedPropertiesWithoutUndo();
                        if (legacy != null) dirty = true;
                    }
                    if (icon.GetComponentInChildren<ItemIconView>(true) != null) continue;
                    var child = (GameObject)PrefabUtility.InstantiatePrefab(template, icon.transform);
                    child.layer = icon.gameObject.layer;
                    added++;
                    dirty = true;
                }
                if (dirty) { PrefabUtility.SaveAsPrefabAsset(root, path); report.Add(path + ": added " + added); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        return string.Join("\n", report);
    }
}
