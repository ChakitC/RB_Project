public enum WeaponRarity
{
    Common = 0,
    Rare = 1,
    Epic = 2,
    Legendary = 3
}

public static class WeaponRarityUtility
{
    public static WeaponRarity FromItemRarity(ItemRarity rarity)
    {
        return rarity switch
        {
            ItemRarity.Rare => WeaponRarity.Rare,
            ItemRarity.Epic => WeaponRarity.Epic,
            ItemRarity.Legendary => WeaponRarity.Legendary,
            _ => WeaponRarity.Common
        };
    }
}
