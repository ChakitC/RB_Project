using System;
using System.Collections;
using UnityEngine.TestTools;
using UnityEngine;
using NUnit.Framework;

public sealed class TargetRushRuntimeTests
{
    Type fixtureType;
    object fixture;
    float previousScale;
    [SetUp] public void SetUp() => previousScale = Time.timeScale;
    [TearDown] public void TearDown()
    {
        try { if (fixture != null) fixtureType.GetMethod("Cleanup").Invoke(fixture, null); }
        finally { fixture = null; Time.timeScale = previousScale; }
    }
    [UnityTest] public IEnumerator FollowRootPeers() => Run(false, false);
    [UnityTest] public IEnumerator BlendHitboxBeforeArrival() => RunMethod("RuntimeBlendHitbox", "normal");
    [UnityTest] public IEnumerator BlendHitboxKnockback() => RunMethod("RuntimeBlendHitbox", "knockback");
    [UnityTest] public IEnumerator BlendHitboxAcrossArrival() => RunMethod("RuntimeBlendHitbox", "straddle");
    [UnityTest] public IEnumerator BlendHitboxMultipleWindows() => RunMethod("RuntimeBlendHitbox", "multi");
    [UnityTest] public IEnumerator BlendHitboxParryKeepsFutureWindows() => RunMethod("RuntimeBlendHitbox", "parry-loop-multi");
    [UnityTest] public IEnumerator BlendHitboxCoincidentCastPoint() => RunMethod("RuntimeBlendHitbox", "coincident");
    [UnityTest] public IEnumerator BlendHitboxCrossedFrame() => RunMethod("RuntimeBlendHitbox", "crossed");
    [UnityTest] public IEnumerator BlendHitboxNestedOwner() => RunMethod("RuntimeBlendHitbox", "nested");
    [UnityTest] public IEnumerator BlendHitboxPause() => RunMethod("RuntimeBlendHitbox", "pause");
    [UnityTest] public IEnumerator BlendHitboxCancel() => RunMethod("RuntimeBlendHitbox", "cancel");
    [UnityTest] public IEnumerator BlendHitboxDisable() => RunMethod("RuntimeBlendHitbox", "disable");
    [UnityTest] public IEnumerator BlendHitboxRebind() => RunMethod("RuntimeBlendHitbox", "rebind");
    [UnityTest] public IEnumerator BlendHitboxSamePhaseParry() => RunMethod("RuntimeBlendHitbox", "parry-loop");
    [UnityTest] public IEnumerator BlendHitboxCrossPhaseParry() => RunMethod("RuntimeBlendHitbox", "parry-hit");
    [UnityTest] public IEnumerator BlendHitboxCommitsOnce() => RunMethod("RuntimeBlendReleaseSettlement", false);
    [UnityTest] public IEnumerator BlendHitboxCancelAfterReleaseKeepsCost() => RunMethod("RuntimeBlendReleaseSettlement", true);
    [UnityTest] public IEnumerator HitPreblendOnlyReleasesAtArrival() => RunMethod("RuntimeHitPreblend", "normal");
    [UnityTest] public IEnumerator HitPreblendPauseFreezesPoseAndTravel() => RunMethod("RuntimeHitPreblend", "pause");
    [UnityTest] public IEnumerator HitPreblendCancellationCleansPose() => RunMethod("RuntimeHitPreblend", "cancel");
    [UnityTest] public IEnumerator HitPreblendDisableCleansPose() => RunMethod("RuntimeHitPreblend", "disable");
    [UnityTest] public IEnumerator HitPreblendRebindCleansPose() => RunMethod("RuntimeHitPreblend", "rebind");
    [UnityTest] public IEnumerator HitPreblendParrySuppressesPose() => RunMethod("RuntimeHitPreblend", "parry");
    [UnityTest] public IEnumerator PlayHitPreblendContinuesTime() => RunMethod("RuntimeHitPreblend", "play-normal");
    [UnityTest] public IEnumerator PlayHitPreblendPausesTime() => RunMethod("RuntimeHitPreblend", "play-pause");
    [UnityTest] public IEnumerator PlayHitPreblendCancelsMedia() => RunMethod("RuntimeHitPreblend", "play-cancel");
    [UnityTest] public IEnumerator PlayHitPreblendParrySuppressesPose() => RunMethod("RuntimeHitPreblend", "play-parry");
    [UnityTest] public IEnumerator PlayHitPreblendRebindCleansPose() => RunMethod("RuntimeHitPreblend", "play-rebind");
    [UnityTest] public IEnumerator PlayHitPreblendDisableCleansPose() => RunMethod("RuntimeHitPreblend", "play-disable");
    [UnityTest] public IEnumerator LoopHitImpactContinuesPlayHitTime() => RunMethod("RuntimeLoopHitImpact", true, "continue");
    [UnityTest] public IEnumerator LoopHitImpactBlendsFromHoldPose() => RunMethod("RuntimeLoopHitImpact", false, "continue");
    [UnityTest] public IEnumerator LoopHitImpactCancelRefunds() => RunMethod("RuntimeLoopHitImpact", true, "cancel");
    [UnityTest] public IEnumerator LoopHitImpactDisableCleansUp() => RunMethod("RuntimeLoopHitImpact", true, "disable");
    [UnityTest] public IEnumerator LoopHitImpactRebindCleansUp() => RunMethod("RuntimeLoopHitImpact", true, "rebind");
    [UnityTest] public IEnumerator FollowNestedPeers() => Run(false, true);
    [UnityTest] public IEnumerator LockedRootPeers() => Run(true, false);
    [UnityTest] public IEnumerator LockedNestedPeers() => Run(true, true);
    [UnityTest] public IEnumerator DurationAtShortDistance() => RunMethod("RuntimeDuration", 4f, .6f, false, false);
    [UnityTest] public IEnumerator DurationAtLongDistance() => RunMethod("RuntimeDuration", 10f, .6f, false, false);
    [UnityTest] public IEnumerator DurationFollowsMovingTarget() => RunMethod("RuntimeDuration", 8f, 1.5f, true, false);
    [UnityTest] public IEnumerator DurationKeepsLockedPoint() => RunMethod("RuntimeDuration", 8f, .6f, true, true);
    [UnityTest] public IEnumerator ParryUsesRemainingRushTime() => RunMethod("RuntimeParryRemainingDuration");
    [UnityTest] public IEnumerator NewObstacleCancels() => RunMethod("RuntimeCancellation", "wall");
    [UnityTest] public IEnumerator RemovedFloorCancels() => RunMethod("RuntimeCancellation", "gap");
    [UnityTest] public IEnumerator DeadTargetCancels() => RunMethod("RuntimeCancellation", "target death");
    [UnityTest] public IEnumerator PooledTargetCancels() => RunMethod("RuntimeCancellation", "pool");
    [UnityTest] public IEnumerator DisabledCasterCleansUp() => RunMethod("RuntimeCancellation", "disable");
    [UnityTest] public IEnumerator ModelRebindCleansUp() => RunMethod("RuntimeCancellation", "rebind");
    [UnityTest] public IEnumerator BodyColliderAndNavMesh() => RunMethod("RuntimeBodyTravel");
    [UnityTest] public IEnumerator PauseWorldSlowAndClampedFrames() => RunMethod("RuntimeClock");
    [UnityTest] public IEnumerator HitboxDamagesOnlyInHit() => RunMethod("RuntimeHitbox", false);
    [UnityTest] public IEnumerator LockedHitboxWhiffStillCommits() => RunMethod("RuntimeHitbox", true);
    [UnityTest] public IEnumerator ParryStartResumesRush() => RunMethod("RuntimeParrySuspension", false, false);
    [UnityTest] public IEnumerator ParryLoopResumesRush() => RunMethod("RuntimeParrySuspension", true, false);
    [UnityTest] public IEnumerator ParryStartCancellationRefunds() => RunMethod("RuntimeParrySuspension", false, true);
    [UnityTest] public IEnumerator ParryLoopCancellationRefunds() => RunMethod("RuntimeParrySuspension", true, true);
    IEnumerator Run(bool locked, bool nested)
        => RunMethod("RuntimeTravel", locked, nested);
    IEnumerator RunMethod(string method, params object[] args)
    {
        fixtureType = Type.GetType("SkillTargetRushTests, Assembly-CSharp-Editor", true);
        fixture = Activator.CreateInstance(fixtureType);
        Time.timeScale = 1f;
        yield return (IEnumerator)fixtureType.GetMethod(method).Invoke(fixture, args);
    }
}
