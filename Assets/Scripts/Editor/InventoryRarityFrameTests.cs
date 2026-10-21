#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class InventoryRarityFrameTests
{
    const string PrefabPath = "Assets/Prefab/User Interface/SlotUI.prefab";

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
            var frame = go.transform.Find("Icon/ItemIconView").GetComponent<Image>();
            item.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Spain/Accessory_Icon/Chibi/SlowGoldWatch.png");
            Assert.That(item.icon, Is.Not.Null);
            Assert.That(frame.raycastTarget, Is.False);
            Assert.That(frame.rectTransform.offsetMin, Is.EqualTo(Vector2.zero));
            Assert.That(frame.rectTransform.offsetMax, Is.EqualTo(Vector2.zero));
            var data = new InventorySlotData { item = item, quantity = 1 };
            foreach (var rarity in new[] { WeaponRarity.Common, WeaponRarity.Rare, WeaponRarity.Epic })
            {
                data.weaponInstance = new WeaponInstanceData { baseWeaponId = "test", rarity = rarity };
                view.Bind(null, 0, data);
                Assert.That(frame.enabled, Is.True);
                Assert.That(frame.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Spain/UI/ItemRarityFrames/" + rarity + ".png")));
            }
            data.weaponInstance = null;
            view.Bind(null, 0, data);
            Assert.That(frame.sprite.name, Is.EqualTo("Common"));
            item.icon = null;
            view.Bind(null, 0, data);
            Assert.That(frame.enabled, Is.False);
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
