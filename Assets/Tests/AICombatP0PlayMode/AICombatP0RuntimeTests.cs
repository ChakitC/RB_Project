using System;
using System.Collections;
using UnityEngine.TestTools;
using NUnit.Framework;

public sealed class AICombatP0RuntimeTests
{
    [UnityTest] public IEnumerator SelectedSkillCastCounterIsPerActor() => Run(nameof(SelectedSkillCastCounterIsPerActor));
    [UnityTest] public IEnumerator WeightedSpecialUsesBranchWeights() => Run(nameof(WeightedSpecialUsesBranchWeights));
    [UnityTest] public IEnumerator WeightedBasicUsesBranchWeights() => Run(nameof(WeightedBasicUsesBranchWeights));
    [UnityTest] public IEnumerator WeightedSpecialWakesFromOrbitAndTracksShot() => Run(nameof(WeightedSpecialWakesFromOrbitAndTracksShot));
    [UnityTest] public IEnumerator TrainingAction07OpensShootPoints() => Run(nameof(TrainingAction07OpensShootPoints));
    [UnityTest] public IEnumerator TrainingAction07InterruptedKeepsCount() => Run(nameof(TrainingAction07InterruptedKeepsCount));
    [UnityTest] public IEnumerator TrainingAction07CountsVolleyAndPreservesStompRound() => Run(nameof(TrainingAction07CountsVolleyAndPreservesStompRound));
    [UnityTest] public IEnumerator TrainingAction07CounterOnTimeout() => Run("TrainingShootPointRound", 9, 0, false);
    [UnityTest] public IEnumerator TrainingAction07CounterWithOnePointLeft() => Run("TrainingShootPointRound", 9, 2, false);
    [UnityTest] public IEnumerator TrainingAction07CounterPreventedByBreakingAll() => Run("TrainingShootPointRound", 9, 3, false);
    [UnityTest] public IEnumerator TrainingBossCounterOnTimeoutNear() => Run("TrainingShootPointRound", 1, 0, false);
    [UnityTest] public IEnumerator TrainingBossCounterOnPartialTimeoutFar() => Run("TrainingShootPointRound", 1, 1, true);
    [UnityTest] public IEnumerator TrainingBossCounterPreventedByBreakingAll() => Run("TrainingShootPointRound", 1, 2, false);
    [UnityTest] public IEnumerator TrainingBossCounterPreventedByInterruptedStomp() => Run("TrainingShootPointRound", 1, -1, false);
    [UnityTest] public IEnumerator TrainingBossCounterInterruptedBeforeRelease() => Run("InterruptTrainingCounter", false);
    [UnityTest] public IEnumerator TrainingBossCounterInterruptedAfterRelease() => Run("InterruptTrainingCounter", true);
    [UnityTest] public IEnumerator TrainingBossCounterCancelledOnDeath() => Run("TrainingShootPointRound", 1, -2, false);
    [UnityTest] public IEnumerator TrainingStompHitsDuringPointCooldown() => Run("TrainingStompSkipsUnavailablePoints", false);
    [UnityTest] public IEnumerator TrainingStompHitsWithCounterPending() => Run("TrainingStompSkipsUnavailablePoints", true);
    [UnityTest] public IEnumerator TrainingCounterRequiresLineOfSight() => Run(nameof(TrainingCounterRequiresLineOfSight));
    [UnityTest] public IEnumerator TrainingRoundDurationBelongsToOneRequest() => Run(nameof(TrainingRoundDurationBelongsToOneRequest));
    [UnityTest] public IEnumerator TrainingMarkerOpensAllThreeSelectedAnchors() => Run("TrainingMarkerOpensSelectedAnchors", 3);
    [UnityTest] public IEnumerator TrainingMarkerOpensTwoOfThreeSelectedAnchors() => Run("TrainingMarkerOpensSelectedAnchors", 2);
    [UnityTest] public IEnumerator Xgrh01VariantsSpawnWithMainHealth() => Run(nameof(Xgrh01VariantsSpawnWithMainHealth));
    [UnityTest] public IEnumerator Xgrh01AllyShotHitsTorsoAfterModelRebuild() => Run(nameof(Xgrh01AllyShotHitsTorsoAfterModelRebuild));
    [UnityTest] public IEnumerator Xgrh01VariantsUseCharacterStaggerProfile() => Run(nameof(Xgrh01VariantsUseCharacterStaggerProfile));
    [UnityTest] public IEnumerator TrainingBossAimsAction04FromApproach() => Run(nameof(TrainingBossAimsAction04FromApproach));
    [UnityTest] public IEnumerator TrainingBossUsesSharedTurnSpeed() => Run(nameof(TrainingBossUsesSharedTurnSpeed));
    [UnityTest] public IEnumerator TrainingBossBackstepsFromCloseAlly() => Run("CheckTrainingBackstep", true, false);
    [UnityTest] public IEnumerator TrainingBossBackstepsFromClosePlayer() => Run("CheckTrainingBackstep", true, true);
    [UnityTest] public IEnumerator TrainingBossPrefersReadyStomp() => Run("CheckTrainingBackstep", false, true);
    [UnityTest] public IEnumerator TrainingBossAimsAction05FromApproach() => Run(nameof(TrainingBossAimsAction05FromApproach));
    [UnityTest] public IEnumerator TrainingBossAimsAction06UntilRelease() => Run(nameof(TrainingBossAimsAction06UntilRelease));
    [UnityTest] public IEnumerator SkillActivationZoneRectorCasts() => Run(nameof(SkillActivationZoneRectorCasts));
    [UnityTest] public IEnumerator SkillActivationZoneRoomSwitchAndReset() => Run(nameof(SkillActivationZoneRoomSwitchAndReset));
    [UnityTest] public IEnumerator SkillActivationZoneDisabledScytheDoesNotCast() => Run(nameof(SkillActivationZoneDisabledScytheDoesNotCast));
    [UnityTest] public IEnumerator TrainingBossApproachesForAction01() => Run("TrainingBossApproachesForBasic", 5);
    [UnityTest] public IEnumerator TrainingBossApproachesForAction02() => Run("TrainingBossApproachesForBasic", 6);
    [UnityTest] public IEnumerator TrainingBossApproachesForAction03() => Run("TrainingBossApproachesForBasic", 7);
    [UnityTest] public IEnumerator TrainingBossBacksUpForBasic() => Run(nameof(TrainingBossBacksUpForBasic));
    [UnityTest] public IEnumerator ApproachAndOrbitWithoutSkillSlots() => Run(nameof(ApproachAndOrbitWithoutSkillSlots), true);
    [UnityTest] public IEnumerator FixedOrbitAcceptsReversedRadii() => Run(nameof(ApproachAndOrbitWithoutSkillSlots), false);
    [UnityTest] public IEnumerator TrainingBossInterruptsOrbitForRearZone() => Run(nameof(TrainingBossInterruptsOrbitForRearZone));
    [UnityTest] public IEnumerator TrainingBossInterruptsOrbitForLeftRearZone() => Run(nameof(TrainingBossInterruptsOrbitForLeftRearZone));
    [UnityTest] public IEnumerator TrainingBossUsesBasicBetweenStomps() => Run(nameof(TrainingBossUsesBasicBetweenStomps));
    [UnityTest] public IEnumerator SkillActivationZoneStompCasts() => Run(nameof(SkillActivationZoneStompCasts));
    [UnityTest, Category("FormationFollow")] public IEnumerator FormationWarpSurvivesClampedFrames() => Run(nameof(FormationWarpSurvivesClampedFrames));
    [UnityTest, Category("FormationFollow")] public IEnumerator FormationWarpCompletesWithoutSelfAbort() => Run(nameof(FormationWarpCompletesWithoutSelfAbort));
    [UnityTest, Category("FormationFollow")] public IEnumerator FormationWarpInterruptionsReleaseOnlyOwnedControl() => Run(nameof(FormationWarpInterruptionsReleaseOnlyOwnedControl));
    [UnityTest, Category("FormationFollow")] public IEnumerator FormationWarpFallbackTimeoutAndPause() => Run(nameof(FormationWarpFallbackTimeoutAndPause));
    [UnityTest, Category("FormationFollow")] public IEnumerator FormationGraphsWarpAndKeepStatePerActor() => Run(nameof(FormationGraphsWarpAndKeepStatePerActor));
    [UnityTest, Category("FormationFollow")] public IEnumerator FormationInvalidPathHandsOffAndFailedWarpCleansUp() => Run(nameof(FormationInvalidPathHandsOffAndFailedWarpCleansUp));
    [UnityTest] public IEnumerator NavigationAndRecovery() => Run(nameof(NavigationAndRecovery));
    [UnityTest] public IEnumerator ReloadAndAbort() => Run(nameof(ReloadAndAbort));
    [UnityTest] public IEnumerator LastObservationIsFrozenAndConsumedOnce() => Run(nameof(LastObservationIsFrozenAndConsumedOnce));
    [UnityTest] public IEnumerator LiveTreeSharesAssetButNotActorState() => Run(nameof(LiveTreeSharesAssetButNotActorState));
    [UnityTest] public IEnumerator FiringCandidateFailuresAndRetarget() => Run(nameof(FiringCandidateFailuresAndRetarget));
    [UnityTest] public IEnumerator RealReloadCompletesWithoutHeldFire() => Run(nameof(RealReloadCompletesWithoutHeldFire));
    [UnityTest] public IEnumerator WorldSlowPauseAndMovementHandoff() => Run(nameof(WorldSlowPauseAndMovementHandoff));
    [UnityTest, Category("FormationFollow")] public IEnumerator ExistingMovementOwnershipRegression() => Run(nameof(ExistingMovementOwnershipRegression));
    [UnityTest, PrebuildSetup(typeof(AIContextGraphPrebuild)), PostBuildCleanup(typeof(AIContextGraphPrebuild))]
    public IEnumerator ContextNestedTreesAndLifecycle() => Run(nameof(ContextNestedTreesAndLifecycle));
    [UnityTest, Category("FormationFollow")] public IEnumerator ContextFormationControlAndAbort() => Run(nameof(ContextFormationControlAndAbort));
    [UnityTest, Category("FormationFollow")] public IEnumerator LegacyAllyTreesFollowMovingPlayer() => Run(nameof(LegacyAllyTreesFollowMovingPlayer));
    object fixture;

    IEnumerator Run(string name, params object[] args)
    {
        var type = Type.GetType("AICombatP0Checks, Assembly-CSharp-Editor", true);
        fixture = Activator.CreateInstance(type);
        yield return (IEnumerator)type.GetMethod(name).Invoke(fixture, args);
    }

    [TearDown]
    public void TearDown()
    {
        fixture?.GetType().GetMethod("TearDown").Invoke(fixture, null);
        fixture = null;
    }
}
