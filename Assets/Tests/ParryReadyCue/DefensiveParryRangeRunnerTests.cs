using System;
using NUnit.Framework;

public sealed class DefensiveParryRangeRunnerTests
{
    [TestCase("WindowDistanceControlsBoundaryReentryAndNextWindow")]
    [TestCase("WindowDistanceDraftCopyValidationAndSnapshotUpgrade")]
    [TestCase("LegacyRangeDoesNotLimitEntryOrReentry")]
    [TestCase("ContactLaneAndFloorRejectOnlyWhileOutside")]
    [TestCase("WindowGapKeepsOfferButDoesNotAllowInput")]
    [TestCase("PlayerNewLifeRequiresANewTargetedCast")]
    [TestCase("MissingOrDifferentTargetCannotRequestParry")]
    [TestCase("ReceiverReenableAndReplacementRestoreOnlyCurrentOffer")]
    [TestCase("CancelledPlaybackAndStaleWithdrawalCannotAffectNextCast")]
    [TestCase("BlockedLineOfSightDoesNotConsumeOffer")]
    [TestCase("ReadySelectionPinsUntilWindowOrEligibilityEnds")]
    [TestCase("CueAndInputShareReadinessAndNeverShowUnavailableWarning")]
    [TestCase("ConsumedWindowCannotBeSelectedAgain")]
    [TestCase("ConfirmedRecoveryCanChainOnlyIntoTheNextOpenWindow")]
    [TestCase("RecoveryReadinessPreservesOtherOwnersControlLocks")]
    [TestCase("UnconfirmedGuardCannotChainEvenWhenNextWindowOpens")]
    public void Run(string method)
    {
        var type = Type.GetType("DefensiveParryRangeTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try
        {
            type.GetMethod("SetUp").Invoke(fixture, null);
            type.GetMethod(method).Invoke(fixture, null);
        }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
