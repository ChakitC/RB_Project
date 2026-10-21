using UnityEngine;
using UnityEngine.UI;

/// <summary>Shared icon presentation, hosted under an existing UI Image.</summary>
[DisallowMultipleComponent]
public sealed class ItemIconView : MonoBehaviour
{
    const string PrefabPath = "UI/ItemIconView";
    [SerializeField] private Image frameImage;
    [SerializeField] private Sprite commonFrame;
    [SerializeField] private Sprite rareFrame;
    [SerializeField] private Sprite epicFrame;
    static ItemIconView prefab;

    public Image FrameImage => frameImage;

    public static ItemIconView Bind(Image image, InventorySlotData data)
    {
        bool filled = data != null && !data.IsEmpty;
        var rarity = filled && data.HasWeaponInstance ? data.weaponInstance.rarity : WeaponRarity.Common;
        return BindImage(image, filled ? data.item.icon : null, rarity);
    }

    public static ItemIconView BindDefinition(Image image, ItemDefinition item)
    {
        return BindImage(image, item != null ? item.icon : null, WeaponRarity.Common);
    }

    public static ItemIconView BindImage(Image image, Sprite sprite, WeaponRarity rarity = WeaponRarity.Common)
    {
        if (image == null) return null;
        image.sprite = sprite;
        image.enabled = sprite != null;
        image.preserveAspect = true;
        var view = Ensure(image);
        if (view == null) return null;
        view.frameImage.sprite = sprite == null ? null : rarity switch
        {
            WeaponRarity.Rare => view.rareFrame,
            WeaponRarity.Epic => view.epicFrame,
            _ => view.commonFrame
        };
        view.frameImage.enabled = sprite != null && view.frameImage.sprite != null;
        return view;
    }

    public static ItemIconView Ensure(Image image)
    {
        if (image == null) return null;
        // Direct children only: nested cards are independent icon owners.
        for (int i = 0; i < image.transform.childCount; i++)
            if (image.transform.GetChild(i).TryGetComponent<ItemIconView>(out var existing))
                return existing;
        if (prefab == null) prefab = Resources.Load<ItemIconView>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("Missing Resources/UI/ItemIconView prefab.", image);
            return null;
        }
        var view = Instantiate(prefab, image.transform, false);
        view.name = "ItemIconView";
        view.gameObject.layer = image.gameObject.layer;
        return view;
    }
}
