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
    [Header("Layered item artwork")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image artworkImage;
    [SerializeField] private ItemRaritySprites weaponBackgrounds = new();
    [SerializeField] private ItemRaritySprites offensiveBackgrounds = new();
    [SerializeField] private ItemRaritySprites defensiveBackgrounds = new();
    [SerializeField] private ItemRaritySprites utilityBackgrounds = new();
    static ItemIconView prefab;
    Color hostColor;
    bool hostHidden;

    public Image FrameImage => frameImage;
    public Image BackgroundImage => backgroundImage;
    public Image ArtworkImage => artworkImage;

    public static ItemIconView Bind(Image image, InventorySlotData data)
    {
        bool filled = data != null && !data.IsEmpty;
        return BindItem(image, filled ? data.item : null, ItemRarityUtility.Resolve(data));
    }

    public static ItemIconView BindDefinition(Image image, ItemDefinition item)
    {
        return BindItem(image, item, ItemRarityUtility.Resolve(item));
    }

    static ItemIconView BindItem(Image image, ItemDefinition item, ItemRarity rarity)
    {
        var category = item is AccessoryDefinition accessory ? accessory.category : AccessoryCategory.Offensive;
        var type = item is GunConfig ? ItemType.Weapon : item is AccessoryDefinition ? ItemType.Accessory :
            item != null ? item.itemType : ItemType.Material;
        return BindImage(image, item != null ? item.icon : null, type, rarity, category);
    }

    // Sprite-only callers retain the original frame presentation.
    public static ItemIconView BindImage(Image image, Sprite sprite, WeaponRarity rarity = WeaponRarity.Common)
    {
        return BindImage(image, sprite, ItemType.Material, ItemRarityUtility.FromWeaponRarity(rarity));
    }

    public static ItemIconView BindImage(Image image, Sprite sprite, ItemType itemType,
        ItemRarity rarity, AccessoryCategory category = AccessoryCategory.Offensive)
    {
        if (image == null) return null;
        image.sprite = sprite;
        image.enabled = sprite != null;
        image.preserveAspect = true;
        var view = Ensure(image);
        if (view == null) return null;
        bool layered = sprite != null && (itemType == ItemType.Weapon || itemType == ItemType.Accessory);
        if (layered && (view.backgroundImage == null || view.artworkImage == null))
        {
            Debug.LogError("ItemIconView is missing its background/artwork bindings.", view);
            layered = false;
        }

        if (layered)
        {
            if (!view.hostHidden) view.hostColor = image.color;
            view.hostHidden = true;
            // Keep the host's sprite/enabled/raycast contract used by drag and Supply.
            image.color = new Color(view.hostColor.r, view.hostColor.g, view.hostColor.b, 0f);
            var backgrounds = itemType == ItemType.Weapon ? view.weaponBackgrounds : category switch
            {
                AccessoryCategory.Defensive => view.defensiveBackgrounds,
                AccessoryCategory.Utility => view.utilityBackgrounds,
                _ => view.offensiveBackgrounds
            };
            SetImage(view.backgroundImage, backgrounds?.Resolve(rarity));
            SetImage(view.artworkImage, sprite);
            view.artworkImage.color = view.hostColor;
            view.backgroundImage.color = Color.white;
            SetImage(view.frameImage, null);
            return view;
        }

        if (view.hostHidden)
        {
            image.color = view.hostColor;
            view.hostHidden = false;
        }
        SetImage(view.backgroundImage, null);
        SetImage(view.artworkImage, null);
        SetImage(view.frameImage, sprite == null ? null : rarity switch
        {
            ItemRarity.Rare => view.rareFrame,
            ItemRarity.Epic or ItemRarity.Legendary => view.epicFrame,
            _ => view.commonFrame
        });
        return view;
    }

    static void SetImage(Image image, Sprite sprite)
    {
        if (image == null) return;
        image.sprite = sprite;
        image.enabled = sprite != null;
        image.preserveAspect = true;
        image.raycastTarget = false;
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
        foreach (var child in view.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = image.gameObject.layer;
        return view;
    }
}
