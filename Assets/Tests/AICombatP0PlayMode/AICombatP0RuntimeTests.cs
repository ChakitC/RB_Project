using System;
using System.Collections;
using UnityEngine.TestTools;
using NUnit.Framework;

public sealed class AICombatP0RuntimeTests
{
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
    IEnumerator Run(string name)
    {
        var type = Type.GetType("AICombatP0Checks, Assembly-CSharp-Editor", true);
        object fixture = Activator.CreateInstance(type);
        try { yield return (IEnumerator)type.GetMethod(name).Invoke(fixture, null); }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
