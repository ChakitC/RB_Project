using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class ProjectileParryFlightTests
{
    static IEnumerator Trial(string scenario)
        => (IEnumerator)Type.GetType("ProjectileParryChecks, Assembly-CSharp-Editor", true)
            .GetMethod("Flight").Invoke(null, new object[] { scenario });

    public sealed class PrepareMixedFlight : IPrebuildSetup
    {
        public void Setup() => Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true)
            .GetMethod("PrepareAction06MixedFlight").Invoke(null, null);
    }

    [UnityTest, PrebuildSetup(typeof(PrepareMixedFlight))]
    public IEnumerator ProjectileParryWithAuthoredHitbox() =>
        (IEnumerator)Type.GetType("ProjectileParryChecks, Assembly-CSharp-Editor", true)
            .GetMethod("MixedFlight").Invoke(null, null);

    [UnityTest] public IEnumerator AICombatTracksPlayerThroughThreeReleases() => Trial("AIThreeReleases");
    [UnityTest] public IEnumerator ScytheFirstHitDamagesAndPushes() => Trial("ScytheFirst");
    [UnityTest] public IEnumerator ScytheSecondHitDamagesAndPushes() => Trial("ScytheSecond");
    [UnityTest] public IEnumerator ScheduleThreeReleasesAcrossOneFrame() => Trial("ScheduleCluster");
    [UnityTest] public IEnumerator ScheduleRefundAfterCastPointBeforeFirstShot() => Trial("ScheduleRefund");
    [UnityTest] public IEnumerator ScheduleInterruptAfterFirstShot() => Trial("ScheduleCancel");
    [UnityTest] public IEnumerator ScheduleLegacyCastPoint() => Trial("ScheduleLegacy");
    [UnityTest] public IEnumerator ScheduleParryFirstAndThird() => Trial("ScheduleParry");
    [UnityTest] public IEnumerator UnguardedShotDamagesPlayer() => Trial("Unguarded");
    [UnityTest] public IEnumerator EachReleaseUsesItsOwnLaunchOffsetAndConfig() => Trial("ReleaseOverrides");
    [UnityTest] public IEnumerator CustomLaunchPositionSpawnsAtAuthoredOffset() => Trial("LaunchPosition");
    [UnityTest] public IEnumerator OldVolleyCanImpactDuringNextCast() => Trial("NextCast");
    [UnityTest] public IEnumerator ReusedProjectileHasNoGuard() => Trial("Repeat");
    [UnityTest] public IEnumerator BarrierAbsorbsBeforeParry() => Trial("Barrier");
    [UnityTest] public IEnumerator CancelBeforeReleaseEndsGuard() => Trial("Cancel");
    [UnityTest] public IEnumerator WallEndsGuardWithoutImpact() => Trial("Wall");
    [UnityTest] public IEnumerator AllyDispersesShot() => Trial("Ally");
    [UnityTest] public IEnumerator SelfGuardAfterLaunchOutlivesClipInWorldSlow() => Trial("WorldSlow");
    [UnityTest] public IEnumerator OnlyFirstShotInVolleyIsDispersed() => Trial("Volley");
    [UnityTest] public IEnumerator TimedSideDashEarnsOnePerfectDodge() => Trial("TimedDash");
    [UnityTest] public IEnumerator DashingThroughIncomingShotEarnsOnePerfectDodge() => Trial("ForwardDash");
    [UnityTest] public IEnumerator FasterShotMissesEarlySideDashWithoutReward() => Trial("EarlyDash");
}
