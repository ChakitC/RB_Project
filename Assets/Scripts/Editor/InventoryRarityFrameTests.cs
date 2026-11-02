#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using System.Collections;

public sealed class InventoryRarityFrameTests
{
    const string PrefabPath = "Assets/Prefab/User Interface/SlotUI.prefab";

    public IEnumerator TransparentHostStillReceivesGraphicRaycasts()
    {
        var canvasObject = new GameObject("Icon raycast canvas", typeof(Canvas), typeof(GraphicRaycaster));
        var eventObject = new GameObject("Icon raycast events", typeof(EventSystem));
        var item = ScriptableObject.CreateInstance<AccessoryDefinition>();
        try
        {
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var iconObject = new GameObject("Interactive icon", typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(canvasObject.transform, false);
            var icon = iconObject.GetComponent<Image>();
            icon.rectTransform.sizeDelta = new Vector2(128, 128);
            icon.raycastTarget = true;
            item.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Spain/Accessory_Icon/Cutout/SlowGoldWatch.png");
            var view = ItemIconView.BindDefinition(icon, item);
            // Graphic.depth is assigned by rendering, not by ForceUpdateCanvases alone.
            yield return null;
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(eventObject.GetComponent<EventSystem>())
                { position = RectTransformUtility.WorldToScreenPoint(null, icon.transform.position) };
            var hits = new List<RaycastResult>();
            canvasObject.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
            Assert.That(hits.Exists(hit => hit.gameObject == iconObject), Is.True);
            Assert.That(hits.Exists(hit => hit.gameObject == view.BackgroundImage.gameObject ||
                hit.gameObject == view.ArtworkImage.gameObject), Is.False);
        }
        finally { Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(eventObject); Object.DestroyImmediate(item); }
    }

    [Test]
    public void ProductionSlotsHaveSeparateNonBlockingFrameBindings()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/User Interface" }))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (var slot in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (slot == null) continue;
                string field = slot is InventorySlotUI || slot is DragItemUI || slot is ShopItemRowUI ? "iconImage" :
                    slot is BasementAccessorySlotView || slot is BasementGunMenuWeaponCard || slot is BasementSupplyItemCard ? "icon" :
                    slot is BasementGunMenuWeapons ? "equippedIcon" :
                    slot is BasementSupplyScreenController ? "detailIcon" : null;
                if (field == null) continue;
                var serialized = new SerializedObject(slot);
                var icon = serialized.FindProperty(field).objectReferenceValue as Image;
                if (icon == null) continue;
                var view = icon.GetComponentInChildren<ItemIconView>(true);
                Assert.That(view, Is.Not.Null, prefab.name + "/" + slot.name);
                var frame = view.FrameImage;
                Assert.That(frame.transform.parent, Is.EqualTo(icon.transform));
                Assert.That(frame.raycastTarget, Is.False);
                Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(view.gameObject),
                    Is.EqualTo("Assets/Resources/UI/ItemIconView.prefab"));
                var viewData = new SerializedObject(view);
                foreach (var frameField in new[] { "commonFrame", "rareFrame", "epicFrame" })
                    Assert.That(viewData.FindProperty(frameField).objectReferenceValue, Is.Not.Null, frameField);
                Assert.That(view.BackgroundImage, Is.Not.Null, prefab.name);
                Assert.That(view.ArtworkImage, Is.Not.Null, prefab.name);
                Assert.That(view.BackgroundImage.transform.parent, Is.EqualTo(view.transform));
                Assert.That(view.ArtworkImage.transform.parent, Is.EqualTo(view.transform));
                Assert.That(view.BackgroundImage.transform.GetSiblingIndex(), Is.LessThan(view.ArtworkImage.transform.GetSiblingIndex()));
                Assert.That(view.BackgroundImage.raycastTarget, Is.False);
                Assert.That(view.ArtworkImage.raycastTarget, Is.False);
                foreach (var set in new[] { "weaponBackgrounds", "offensiveBackgrounds", "defensiveBackgrounds", "utilityBackgrounds" })
                    foreach (var rarity in new[] { "common", "rare", "epic", "legendary" })
                        Assert.That(viewData.FindProperty(set).FindPropertyRelative(rarity).objectReferenceValue,
                            Is.Not.Null, prefab.name + "/" + set + "/" + rarity);
            }
        }
    }

    [Test]
    public void RebindingSlotSelectsRarityAndClearsEmptyOrMissingArtwork()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var go = Object.Instantiate(prefab);
        var item = ScriptableObject.CreateInstance<GunConfig>();
        try
        {
            var view = go.GetComponent<InventorySlotUI>();
            var iconView = go.transform.Find("Icon/ItemIconView").GetComponent<ItemIconView>();
            var frame = iconView.BackgroundImage;
            item.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Spain/Weapon_Icon/Cutout/SMG_RB01.png");
            Assert.That(item.icon, Is.Not.Null);
            Assert.That(frame.raycastTarget, Is.False);
            Assert.That(frame.rectTransform.offsetMin, Is.EqualTo(Vector2.zero));
            Assert.That(frame.rectTransform.offsetMax, Is.EqualTo(Vector2.zero));
            var data = new InventorySlotData { item = item, quantity = 1 };
            foreach (WeaponRarity rarity in System.Enum.GetValues(typeof(WeaponRarity)))
            {
                data.weaponInstance = new WeaponInstanceData { baseWeaponId = "test", rarity = rarity };
                view.Bind(null, 0, data);
                Assert.That(frame.enabled, Is.True);
                Assert.That(frame.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Spain/Weapon_Icon/BgWepon/Weapon_BG_" + BackgroundFile((ItemRarity)rarity) + ".png")));
                Assert.That(iconView.ArtworkImage.sprite, Is.SameAs(item.icon));
                Assert.That(iconView.FrameImage.enabled, Is.False);
            }
            data.weaponInstance = null;
            view.Bind(null, 0, data);
            Assert.That(frame.sprite.name, Is.EqualTo("Weapon_BG_Common"));
            item.icon = null;
            view.Bind(null, 0, data);
            Assert.That(frame.enabled, Is.False);
            Assert.That(iconView.ArtworkImage.enabled, Is.False);
            data.Clear();
            view.Bind(null, 0, data);
            Assert.That(frame.enabled, Is.False);
            Assert.That(frame.sprite, Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(item);
        }
    }

    [TestCase(AccessoryCategory.Offensive, "")]
    [TestCase(AccessoryCategory.Defensive, "Defensive/")]
    [TestCase(AccessoryCategory.Utility, "Utility/")]
    public void AccessoryBackgroundUsesDefinitionCategoryAndRarityInSlotsAndPreviews(AccessoryCategory category, string folder)
    {
        var go = new GameObject("Accessory icon", typeof(RectTransform), typeof(Image));
        var item = ScriptableObject.CreateInstance<AccessoryDefinition>();
        try
        {
            var icon = go.GetComponent<Image>();
            item.category = category;
            item.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Spain/Accessory_Icon/Cutout/SlowGoldWatch.png");
            var slot = new InventorySlotData { item = item, quantity = 1 };
            foreach (ItemRarity rarity in System.Enum.GetValues(typeof(ItemRarity)))
            {
                item.rarity = rarity;
                var view = ItemIconView.Bind(icon, slot);
                Assert.That(view.BackgroundImage.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Spain/Accessory_Icon/BgAccessory_Icon/" + folder + BackgroundFile(rarity) + ".png")));
                Assert.That(view.ArtworkImage.sprite, Is.SameAs(item.icon));
                Assert.That(view.ArtworkImage.color, Is.EqualTo(Color.white));
                Assert.That(view.BackgroundImage.color, Is.EqualTo(Color.white));
                var background = view.BackgroundImage.sprite;
                Assert.That(ItemIconView.BindDefinition(icon, item).BackgroundImage.sprite, Is.SameAs(background));
            }
        }
        finally { Object.DestroyImmediate(go); Object.DestroyImmediate(item); }
    }

    [Test]
    public void LayeredRebindPreservesHostSpriteHitTargetAndRestoresLegacyTint()
    {
        var go = new GameObject("Shop hit target", typeof(RectTransform), typeof(Image));
        var accessory = ScriptableObject.CreateInstance<AccessoryDefinition>();
        var material = ScriptableObject.CreateInstance<ItemDefinition>();
        try
        {
            var icon = go.GetComponent<Image>();
            icon.raycastTarget = true;
            var tint = new Color(0.8f, 0.9f, 1f, 0.75f);
            icon.color = tint;
            accessory.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Spain/Accessory_Icon/Cutout/SlowGoldWatch.png");
            material.icon = accessory.icon;
            var view = ItemIconView.BindDefinition(icon, accessory);
            Assert.That(icon.sprite, Is.SameAs(accessory.icon));
            Assert.That(icon.enabled, Is.True);
            Assert.That(icon.raycastTarget, Is.True);
            Assert.That(icon.color.a, Is.Zero);
            Assert.That(view.ArtworkImage.color, Is.EqualTo(tint));
            Assert.That(ItemIconView.BindDefinition(icon, accessory), Is.SameAs(view));
            Assert.That(go.GetComponentsInChildren<ItemIconView>(true).Length, Is.EqualTo(1));
            ItemIconView.BindDefinition(icon, material);
            Assert.That(icon.color, Is.EqualTo(tint));
            Assert.That(view.FrameImage.enabled, Is.True);
            Assert.That(view.BackgroundImage.enabled, Is.False);
            Assert.That(view.ArtworkImage.enabled, Is.False);
            ItemIconView.BindDefinition(icon, accessory);
            ItemIconView.Bind(icon, null);
            Assert.That(icon.enabled, Is.False);
            Assert.That(icon.color, Is.EqualTo(tint));
            Assert.That(view.BackgroundImage.sprite, Is.Null);
            Assert.That(view.ArtworkImage.sprite, Is.Null);
        }
        finally { Object.DestroyImmediate(go); Object.DestroyImmediate(accessory); Object.DestroyImmediate(material); }
    }

    static string BackgroundFile(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Rare => "Rear",
        ItemRarity.Legendary => "Legennary",
        _ => rarity.ToString()
    };

    [Test]
    public void DynamicIconReusesSharedViewAndPreservesShopRaycastTarget()
    {
        var go = new GameObject("Dynamic shop icon", typeof(RectTransform), typeof(Image));
        var item = ScriptableObject.CreateInstance<ItemDefinition>();
        try
        {
            var icon = go.GetComponent<Image>();
            icon.raycastTarget = true;
            item.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Spain/Accessory_Icon/Chibi/SlowGoldWatch.png");
            var first = ItemIconView.BindDefinition(icon, item);
            Assert.That(first.FrameImage.enabled, Is.True);
            Assert.That(ItemIconView.BindDefinition(icon, item), Is.SameAs(first));
            Assert.That(go.GetComponentsInChildren<ItemIconView>(true).Length, Is.EqualTo(1));
            Assert.That(icon.raycastTarget, Is.True);
            Assert.That(first.FrameImage.raycastTarget, Is.False);
            ItemIconView.BindDefinition(icon, null);
            Assert.That(icon.enabled, Is.False);
            Assert.That(first.FrameImage.enabled, Is.False);
        }
        finally { Object.DestroyImmediate(go); Object.DestroyImmediate(item); }
    }
}
#endif
