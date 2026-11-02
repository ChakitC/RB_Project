#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class LegendaryRarityTests
{
    [Test]
    public void SaveRoundTripPreservesAllRaritiesAndExistingNumericValues()
    {
        Assert.That((int)WeaponRarity.Common, Is.EqualTo(0));
        Assert.That((int)WeaponRarity.Rare, Is.EqualTo(1));
        Assert.That((int)WeaponRarity.Epic, Is.EqualTo(2));
        Assert.That((int)WeaponRarity.Legendary, Is.EqualTo(3));
        foreach (WeaponRarity rarity in System.Enum.GetValues(typeof(WeaponRarity)))
        {
            var save = new PlayerInventoryData();
            save.slots.Add(new InventorySlotSaveData { itemId = "weapon", amount = 1,
                weaponInstance = new WeaponInstanceData { instanceId = "saved", baseWeaponId = "weapon", rarity = rarity } });
            var restored = JsonUtility.FromJson<PlayerInventoryData>(JsonUtility.ToJson(save));
            Assert.That(restored.slots[0].weaponInstance.rarity, Is.EqualTo(rarity));
            Assert.That(restored.slots[0].weaponInstance.DeepClone().rarity, Is.EqualTo(rarity));
            Assert.That(WeaponRarityUtility.FromItemRarity(ItemRarityUtility.FromWeaponRarity(rarity)), Is.EqualTo(rarity));
        }
        Assert.That(JsonUtility.FromJson<WeaponInstanceData>("{\"baseWeaponId\":\"old\",\"rarity\":2}").rarity,
            Is.EqualTo(WeaponRarity.Epic));
    }

    [Test]
    public void LegendaryUsesEpicAffixesAndCapButRetainsItsIdentity()
    {
        var gun = ScriptableObject.CreateInstance<GunConfig>();
        var curve = ScriptableObject.CreateInstance<WeaponUpgradeCurve>();
        var randomState = Random.state;
        try
        {
            gun.itemId = "legendary-test";
            gun.WeaponType = WeaponType.Rifle;
            gun.maxMagazine = 30;
            var database = AssetDatabase.LoadAssetAtPath<WeaponAffixDatabase>("Assets/Scripts/Weapons/WeaponAffixDatabase.asset");
            Random.InitState(1234);
            var epic = WeaponInstanceFactory.CreateInstance(gun, WeaponRarity.Epic, database);
            Random.InitState(1234);
            var legendary = WeaponInstanceFactory.CreateInstance(gun, WeaponRarity.Legendary, database);
            Assert.That(legendary.rarity, Is.EqualTo(WeaponRarity.Legendary));
            Assert.That(legendary.HasMainAffix, Is.True);
            Assert.That(legendary.subAffixes.Count, Is.EqualTo(2));
            Assert.That(legendary.mainAffix.affixId, Is.EqualTo(epic.mainAffix.affixId));
            for (int i = 0; i < 2; i++) Assert.That(legendary.subAffixes[i].affixId, Is.EqualTo(epic.subAffixes[i].affixId));
            curve.maxLevel = 10;
            curve.rarityLevelCaps.Add(new WeaponRarityLevelCap { rarity = WeaponRarity.Epic, maxLevel = 20 });
            Assert.That(curve.GetMaxLevel(WeaponRarity.Legendary), Is.EqualTo(20));
            curve.rarityLevelCaps.Add(new WeaponRarityLevelCap { rarity = WeaponRarity.Legendary, maxLevel = 25 });
            Assert.That(curve.GetMaxLevel(WeaponRarity.Legendary), Is.EqualTo(25));
        }
        finally { Random.state = randomState; Object.DestroyImmediate(gun); Object.DestroyImmediate(curve); }
    }

    [Test]
    public void LegendaryShopPriceAndDismantleRewardMatchEpic()
    {
        var gun = ScriptableObject.CreateInstance<GunConfig>();
        try
        {
            gun.baseBuyPrice = 300;
            var price = typeof(RandomShopCatalog).GetMethod("ResolveWeaponBuyPrice", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(price.Invoke(null, new object[] { gun, WeaponRarity.Legendary, 0, null }),
                Is.EqualTo(price.Invoke(null, new object[] { gun, WeaponRarity.Epic, 0, null })));
            var reward = typeof(WeaponUpgradeService).GetMethod("CalculateScrapReward", BindingFlags.Static | BindingFlags.NonPublic);
            var epic = new WeaponInstanceData { rarity = WeaponRarity.Epic, upgradeLevel = 4 };
            var legendary = new WeaponInstanceData { rarity = WeaponRarity.Legendary, upgradeLevel = 4 };
            Assert.That(reward.Invoke(null, new object[] { legendary, 10, 20, 30, 1, 2, 3, 5 }),
                Is.EqualTo(reward.Invoke(null, new object[] { epic, 10, 20, 30, 1, 2, 3, 5 })));
            var entry = new ShopCatalogEntry { item = gun, weaponRarity = WeaponRarity.Legendary, rollWeaponAffixes = true };
            Assert.That(entry.ResolveWeaponInlineSummary(), Does.Contain("Legendary"));
            Assert.That(entry.ResolveWeaponInlineSummary(), Does.Contain("3 Affixes"));
            Assert.That(entry.CreatePreviewSlotData().weaponInstance.rarity, Is.EqualTo(WeaponRarity.Legendary));
        }
        finally { Object.DestroyImmediate(gun); }
    }

    [Test]
    public void LegendaryDropPoolUsesEpicFallbackAndExplicitOverride()
    {
        var profile = ScriptableObject.CreateInstance<EnemyDropProfile>();
        var epic = ScriptableObject.CreateInstance<DropTable>();
        var legendary = ScriptableObject.CreateInstance<DropTable>();
        try
        {
            profile.epicPool = epic;
            Assert.That(DropLogic.GetPoolFromProfile(profile, ItemRarity.Legendary), Is.SameAs(epic));
            profile.legendaryPool = legendary;
            Assert.That(DropLogic.GetPoolFromProfile(profile, ItemRarity.Legendary), Is.SameAs(legendary));
        }
        finally { Object.DestroyImmediate(profile); Object.DestroyImmediate(epic); Object.DestroyImmediate(legendary); }
    }

    [Test]
    public void LegendaryPickupUsesEpicFallbackAndExplicitOverride()
    {
        var go = new GameObject("Pickup rarity test");
        go.SetActive(false);
        var epic = new GameObject("Epic template");
        var legendary = new GameObject("Legendary template");
        try
        {
            var manager = go.AddComponent<ItemDropManager>();
            var data = new SerializedObject(manager);
            data.FindProperty("epicPickupPrefab").objectReferenceValue = epic;
            data.ApplyModifiedPropertiesWithoutUndo();
            var resolve = typeof(ItemDropManager).GetMethod("ResolveDefaultPickupPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(resolve.Invoke(manager, new object[] { WeaponRarity.Legendary }), Is.SameAs(epic));
            data.FindProperty("legendaryPickupPrefab").objectReferenceValue = legendary;
            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(resolve.Invoke(manager, new object[] { WeaponRarity.Legendary }), Is.SameAs(legendary));
        }
        finally { Object.DestroyImmediate(go); Object.DestroyImmediate(epic); Object.DestroyImmediate(legendary); }
    }
}
#endif
