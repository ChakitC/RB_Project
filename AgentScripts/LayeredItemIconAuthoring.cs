using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Run through Unity MCP run_script. Only touches the shared icon and its item assets.
public static class LayeredItemIconAuthoring
{
    const string AccessoryRoot = "Assets/Spain/Accessory_Icon/";
    const string WeaponRoot = "Assets/Spain/Weapon_Icon/";
    const string PrefabPath = "Assets/Resources/UI/ItemIconView.prefab";
    static readonly string[] RarityFiles = { "Common", "Rear", "Epic", "Legennary" };
    static readonly string[] RarityFields = { "common", "rare", "epic", "legendary" };

    public static string Apply()
    {
        var imported = new List<string>();
        foreach (var folder in new[] { AccessoryRoot + "Cutout", WeaponRoot + "Cutout",
            AccessoryRoot + "BgAccessory_Icon", WeaponRoot + "BgWepon" })
        {
            foreach (var file in Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories))
            {
                var path = file.Replace('\\', '/');
                ImportSprite(path);
                imported.Add(path);
            }
        }
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            root.layer = LayerMask.NameToLayer("UI");
            var background = Layer(root.transform, "Background", 0f);
            var artwork = Layer(root.transform, "Artwork", 0.04f);
            background.transform.SetAsFirstSibling();
            artwork.transform.SetAsLastSibling();
            var serialized = new SerializedObject(root.GetComponent<ItemIconView>());
            serialized.FindProperty("backgroundImage").objectReferenceValue = background;
            serialized.FindProperty("artworkImage").objectReferenceValue = artwork;
            BindSet(serialized, "weaponBackgrounds", WeaponRoot + "BgWepon/Weapon_BG_");
            BindSet(serialized, "offensiveBackgrounds", AccessoryRoot + "BgAccessory_Icon/");
            BindSet(serialized, "defensiveBackgrounds", AccessoryRoot + "BgAccessory_Icon/Defensive/");
            BindSet(serialized, "utilityBackgrounds", AccessoryRoot + "BgAccessory_Icon/Utility/");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var legacy = root.GetComponent<Image>();
            legacy.sprite = null;
            legacy.enabled = false;
            legacy.raycastTarget = false;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        var remapped = new List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:ItemDefinition"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (item == null || item.icon == null) continue;
            var source = AssetDatabase.GetAssetPath(item.icon);
            string replacement = source.StartsWith(AccessoryRoot + "Chibi/")
                ? source.Replace(AccessoryRoot + "Chibi/", AccessoryRoot + "Cutout/")
                : source.StartsWith(WeaponRoot + "ScreenPrint/")
                    ? source.Replace(WeaponRoot + "ScreenPrint/", WeaponRoot + "Cutout/") : null;
            if (replacement == null) continue;
            item.icon = RequireSprite(replacement);
            EditorUtility.SetDirty(item);
            AssetDatabase.SaveAssetIfDirty(item);
            remapped.Add(path);
        }
        int layeredPrefabs = MatchHostLayers();
        return "Imported " + imported.Count + " sprites; updated shared prefab; matched layers on " + layeredPrefabs +
            " screen prefabs; remapped " + remapped.Count +
            " item definitions:\n" + string.Join("\n", remapped);
    }

    static int MatchHostLayers()
    {
        int changed = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/User Interface" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            bool needsChange = false;
            foreach (var view in asset.GetComponentsInChildren<ItemIconView>(true))
                if (view.transform.parent != null)
                    foreach (var child in view.GetComponentsInChildren<Transform>(true))
                        needsChange |= child.gameObject.layer != view.transform.parent.gameObject.layer;
            if (!needsChange) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var view in root.GetComponentsInChildren<ItemIconView>(true))
                {
                    if (view.transform.parent == null) continue;
                    foreach (var child in view.GetComponentsInChildren<Transform>(true))
                    {
                        child.gameObject.layer = view.transform.parent.gameObject.layer;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                    }
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                changed++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        return changed;
    }

    static void ImportSprite(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
    }

    static Image Layer(Transform parent, string name, float inset)
    {
        var child = parent.Find(name);
        var go = child != null ? child.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.one * inset;
        rect.anchorMax = Vector2.one * (1f - inset);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        var image = go.GetComponent<Image>();
        image.color = Color.white;
        image.sprite = null;
        image.enabled = false;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    static void BindSet(SerializedObject serialized, string field, string prefix)
    {
        for (int i = 0; i < RarityFields.Length; i++)
            serialized.FindProperty(field).FindPropertyRelative(RarityFields[i]).objectReferenceValue =
                RequireSprite(prefix + RarityFiles[i] + ".png");
    }

    static Sprite RequireSprite(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) throw new InvalidOperationException("Missing sprite: " + path);
        return sprite;
    }
}
