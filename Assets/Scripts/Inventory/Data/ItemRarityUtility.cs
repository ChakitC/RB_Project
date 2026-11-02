public static class ItemRarityUtility
{
    public static ItemRarity Resolve(ItemDefinition item) =>
        item is AccessoryDefinition accessory ? accessory.rarity : ItemRarity.Common;

    public static ItemRarity Resolve(InventorySlotData slot)
    {
        if (slot == null || slot.IsEmpty) return ItemRarity.Common;
        if (slot.item is AccessoryDefinition accessory) return accessory.rarity;
        return slot.HasWeaponInstance ? FromWeaponRarity(slot.weaponInstance.rarity) : ItemRarity.Common;
    }

    public static ItemRarity FromWeaponRarity(WeaponRarity rarity) => rarity switch
    {
        WeaponRarity.Rare => ItemRarity.Rare,
        WeaponRarity.Epic => ItemRarity.Epic,
        WeaponRarity.Legendary => ItemRarity.Legendary,
        _ => ItemRarity.Common
    };
}
