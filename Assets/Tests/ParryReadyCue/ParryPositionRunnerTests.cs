using System;
using NUnit.Framework;

public sealed class ParryPositionRunnerTests
{
    [TestCase("MigratedDistanceFormattingPreservesDraftAndDetectsRealConflicts")]
    [TestCase("PositionUsesRootYawAndMetersWithoutScale")]
    [TestCase("DraftKeepsIndependentPositionsAndDisabledValuesThroughSaveUndoRevert")]
    [TestCase("LegacySnapshotsAndInvalidPositionsAreHandled")]
    [TestCase("DamageProtectionReleasesOnlyItsOwnTokens")]
    [TestCase("CustomSubstituteAllyProtectsStationaryPlayerAndReleasesOnlyOwnTokens")]
    [TestCase("SceneMarkerIsReusedAndDestroyedWithItsDraft")]
    [TestCase("SubstituteOrderingUsesThreatDirectionAndRejectsCrossingSlides")]
    [TestCase("ApproachBodyQueryRetainsCollisionAndLayerRules")]
    public void Run(string method)
    {
        var type = Type.GetType("ParryPositionTests, Assembly-CSharp-Editor", true);
        type.GetMethod(method).Invoke(Activator.CreateInstance(type), null);
    }
}
