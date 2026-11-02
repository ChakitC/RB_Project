using System;
using UnityEngine;

[Serializable]
public sealed class ItemRaritySprites
{
    public Sprite common;
    public Sprite rare;
    public Sprite epic;
    public Sprite legendary;

    public Sprite Resolve(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Rare => rare,
        ItemRarity.Epic => epic,
        ItemRarity.Legendary => legendary,
        _ => common
    };
}
