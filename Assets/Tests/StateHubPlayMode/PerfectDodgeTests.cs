using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class PerfectDodgeTests
{
    [UnityTest] public IEnumerator LateHitAndExpiry() => Run("LateHit", false);
    [UnityTest] public IEnumerator NestedLateHitAndExpiry() => Run("LateHit", true);
    [UnityTest] public IEnumerator RemainingIFramesAfterMovement() => Run("IFramesOutlastMovement", false);
    [UnityTest] public IEnumerator NewDashReplacesOldIFrameTimer() => Run("IFramesOutlastMovement", true);
    [UnityTest] public IEnumerator ZeroIFrames() => Run("EndEligibility", "zero");
    [UnityTest] public IEnumerator CancelEndsEligibility() => Run("EndEligibility", "cancel");
    [UnityTest] public IEnumerator DisableEndsEligibility() => Run("EndEligibility", "disable");
    [UnityTest] public IEnumerator OtherInvincibilityDoesNotQualify() => Run("EndEligibility", "other-token");
    [UnityTest] public IEnumerator ThreatScanAfterOldWindow() => Run("LateThreatScan");
    [UnityTest] public IEnumerator CompactSuccessFeedbackAndCleanup() => Run("SuccessFeedback", true);
    [UnityTest] public IEnumerator DisabledFeedbackStaysSilent() => Run("SuccessFeedback", false);
    [UnityTest] public IEnumerator LegacyFullscreenFeedbackStillWorks() => Run("LegacyFullscreenFeedback");

    IEnumerator Run(string method, params object[] args)
    {
        var type = Type.GetType("PerfectDodgeTestFixture, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { yield return (IEnumerator)type.GetMethod(method).Invoke(fixture, args); }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
