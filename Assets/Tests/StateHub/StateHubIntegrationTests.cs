using System;
using NUnit.Framework;

public sealed class StateHubIntegrationTests
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void PlanarKnockbackGroundCorrection(bool nested, bool wall) => Run("CharacterMovementIntegrationTests",
        "PlanarKnockbackSurvivesControllerGroundCorrection", "TearDown", nested, wall);

    [TestCase("SkillOnlyBlockDoesNotBlockBasicMelee")]
    [TestCase("ComboSkillParryBindsHitboxesAndInterruptClearsTheCombo")]
    [TestCase("MissingExecutionSkillFailsWithoutEnteringMeleeState")]
    [TestCase("BasicMeleeNeverTouchesEnergyOrSharedCharges")]
    public void MeleeOwner(string name) => Run("MeleeSkillIntegrationTests", name, "Cleanup");

    [TestCase(0f)]
    [TestCase(.5f)]
    [TestCase(2f)]
    public void PerHitCameraShake(float strength) => Run("MeleeSkillIntegrationTests",
        "CameraShakeRequiresDamageAndUsesEachHitStrength", "Cleanup", strength);

    [TestCase(false)]
    [TestCase(true)]
    public void MeleeRootAndNested(bool nested) => Run("MeleeSkillIntegrationTests",
        "PlayerPressAdvancesComboAndReusesHost", "Cleanup", nested);

    [TestCase(false)]
    [TestCase(true)]
    public void SkillAcceptanceAndMenu(bool nested) => Run("MeleeSkillIntegrationTests",
        "SkillAcceptancePreservesReloadOnRejectionAndSurvivesMenu", "Cleanup", nested);

    [TestCase("ScopedTokenAddsAndRemovesOnlyItsOwnBlocks")]
    [TestCase("ReleasingAScopedTokenDoesNotClearLegacyExternalBlocks")]
    [TestCase("TwoScopedOwnersReleaseIndependently")]
    [TestCase("ReleasingAnUnknownTokenIsANoOp")]
    [TestCase("AcquiringNoFlagsReturnsAnInertToken")]
    public void ExistingTokenUsers(string name) => Run("StageIntroSmokeTests", name, "TearDown");

    static void Run(string fixtureName, string method, string cleanup, params object[] args)
    {
        var type = Type.GetType(fixtureName + ", Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { type.GetMethod(method).Invoke(fixture, args); }
        finally { type.GetMethod(cleanup).Invoke(fixture, null); }
    }
}
