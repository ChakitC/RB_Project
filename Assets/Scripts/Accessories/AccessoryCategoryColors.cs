using UnityEngine;

public static class AccessoryCategoryColors
{
    public static Color Resolve(AccessoryCategory category) => category switch
    {
        AccessoryCategory.Offensive => new Color32(235, 126, 17, 255),
        AccessoryCategory.Defensive => new Color32(135, 166, 62, 255),
        AccessoryCategory.Utility => new Color32(79, 181, 216, 255),
        _ => Color.white
    };
}
