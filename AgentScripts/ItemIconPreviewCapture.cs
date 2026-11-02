using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ItemIconPreviewCapture
{
    public static string Capture()
    {
        Directory.CreateDirectory("BuildArtifacts/ItemIcons");
        CaptureGrid(true, "BuildArtifacts/ItemIcons/rarity-category-preview.png");
        CaptureGrid(false, "BuildArtifacts/ItemIcons/all-item-preview.png");
        return "Captured the real ItemIconView prefab: 16 category/rarity combinations and all 24 cutouts.";
    }

    static void CaptureGrid(bool matrix, string path)
    {
        int columns = matrix ? 4 : 6;
        int width = matrix ? 1120 : 1500;
        int height = 1160;
        int cell = 220;
        var scene = EditorSceneManager.NewPreviewScene();
        var previousTarget = RenderTexture.active;
        RenderTexture target = null;
        Texture2D result = null;
        try
        {
            var cameraObject = new GameObject("Icon preview camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>();
            camera.scene = scene;
            camera.orthographic = true;
            camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(24, 29, 37, 255);
            camera.cullingMask = 1 << 5;
            camera.enabled = false;
            var light = new GameObject("Preview light", typeof(Light));
            SceneManager.MoveGameObjectToScene(light, scene);
            light.GetComponent<Light>().type = LightType.Directional;
            var canvasObject = new GameObject("Icon preview canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvasObject, scene);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
            canvasObject.layer = 5;
            Label(canvas.transform, matrix ? "ITEM ICONS  /  CATEGORY + RARITY" : "ITEM ICONS  /  COMPLETE CUTOUT SET",
                new Vector2(0, height / 2f - 44), new Vector2(width - 40, 44), 28);

            var accessoryPaths = Directory.GetFiles("Assets/Spain/Accessory_Icon/Cutout", "*.png").OrderBy(p => p).ToArray();
            var weaponPaths = Directory.GetFiles("Assets/Spain/Weapon_Icon/Cutout", "*.png").OrderBy(p => p).ToArray();
            var all = accessoryPaths.Concat(weaponPaths).ToArray();
            string[] rowNames = { "OFFENSIVE", "DEFENSIVE", "UTILITY", "WEAPON" };
            string[] rowArtwork = { "Assets/Spain/Accessory_Icon/Cutout/RabbitGlove.png",
                "Assets/Spain/Accessory_Icon/Cutout/CarrotleafHeavyWeaveArmor.png",
                "Assets/Spain/Accessory_Icon/Cutout/SlowGoldWatch.png",
                "Assets/Spain/Weapon_Icon/Cutout/SMG_RB01.png" };
            int count = matrix ? 16 : all.Length;
            for (int i = 0; i < count; i++)
            {
                int row = i / columns, column = i % columns;
                float x = (column - (columns - 1) / 2f) * (cell + 18);
                float y = height / 2f - 210 - row * 264;
                string spritePath = matrix ? rowArtwork[row] : all[i].Replace('\\', '/');
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (sprite == null) throw new InvalidOperationException(spritePath);
                var itemType = spritePath.Contains("Weapon_Icon") ? ItemType.Weapon : ItemType.Accessory;
                var category = AccessoryCategory.Offensive;
                if (matrix && row < 3) category = (AccessoryCategory)row;
                if (!matrix && itemType == ItemType.Accessory)
                {
                    foreach (var guid in AssetDatabase.FindAssets("t:AccessoryDefinition"))
                    {
                        var item = AssetDatabase.LoadAssetAtPath<AccessoryDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                        if (item.icon == sprite) { category = item.category; break; }
                    }
                }
                var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconObject.transform.SetParent(canvas.transform, false);
                iconObject.layer = 5;
                var rect = (RectTransform)iconObject.transform;
                rect.sizeDelta = new Vector2(cell, cell);
                rect.anchoredPosition = new Vector2(x, y);
                ItemIconView.BindImage(iconObject.GetComponent<Image>(), sprite, itemType,
                    matrix ? (ItemRarity)column : ItemRarity.Common, category);
                string caption = matrix ? rowNames[row] + " / " + ((ItemRarity)column).ToString()
                    : Path.GetFileNameWithoutExtension(spritePath);
                Label(canvas.transform, caption, new Vector2(x, y - cell / 2f - 17), new Vector2(cell + 12, 30), 16);
            }
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            target.Create();
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            result = new Texture2D(width, height, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            result.Apply();
            File.WriteAllBytes(path, result.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previousTarget;
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            if (result != null) UnityEngine.Object.DestroyImmediate(result);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void Label(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        go.layer = 5;
        var text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color32(237, 227, 202, 255);
        text.raycastTarget = false;
        text.rectTransform.anchoredPosition = position;
        text.rectTransform.sizeDelta = size;
    }
}
