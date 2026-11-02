using System;
using System.Reflection;
using NUnit.Framework;

// Default-assembly fixtures are accessed by reflection, matching the other UI suites.
public sealed class ItemIconRunnerTests
{
    [TestCase("InventoryRarityFrameTests", "ProductionSlotsHaveSeparateNonBlockingFrameBindings")]
    [TestCase("InventoryRarityFrameTests", "RebindingSlotSelectsRarityAndClearsEmptyOrMissingArtwork")]
    [TestCase("InventoryRarityFrameTests", "LayeredRebindPreservesHostSpriteHitTargetAndRestoresLegacyTint")]
    [TestCase("InventoryRarityFrameTests", "DynamicIconReusesSharedViewAndPreservesShopRaycastTarget")]
    [TestCase("LegendaryRarityTests", "SaveRoundTripPreservesAllRaritiesAndExistingNumericValues")]
    [TestCase("LegendaryRarityTests", "LegendaryUsesEpicAffixesAndCapButRetainsItsIdentity")]
    [TestCase("LegendaryRarityTests", "LegendaryShopPriceAndDismantleRewardMatchEpic")]
    [TestCase("LegendaryRarityTests", "LegendaryDropPoolUsesEpicFallbackAndExplicitOverride")]
    [TestCase("LegendaryRarityTests", "LegendaryPickupUsesEpicFallbackAndExplicitOverride")]
    public void RunFixture(string typeName, string method)
    {
        var type = Type.GetType(typeName + ", Assembly-CSharp-Editor", true);
        Invoke(type.GetMethod(method), Activator.CreateInstance(type), null);
    }

    [TestCase("Offensive", "")]
    [TestCase("Defensive", "Defensive/")]
    [TestCase("Utility", "Utility/")]
    public void AccessoryCategoryAndRarity(string category, string folder)
    {
        var type = Type.GetType("InventoryRarityFrameTests, Assembly-CSharp-Editor", true);
        var method = type.GetMethod("AccessoryBackgroundUsesDefinitionCategoryAndRarityInSlotsAndPreviews");
        var value = Enum.Parse(method.GetParameters()[0].ParameterType, category);
        Invoke(method, Activator.CreateInstance(type), new[] { value, folder });
    }

    static void Invoke(MethodInfo method, object fixture, object[] args)
    {
        try { method.Invoke(fixture, args); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
}
