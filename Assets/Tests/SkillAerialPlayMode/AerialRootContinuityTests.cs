using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class AerialRootContinuityTests
{
    static IEnumerator Run(bool cancel, bool turn = false, bool startTurn = false, float recoilAimDistance = -1f) => (IEnumerator)Type.GetType(
        "SkillAerialRootContinuityTests, Assembly-CSharp-Editor", true)
        .GetMethod("Verify").Invoke(null, new object[] { cancel, turn, startTurn, recoilAimDistance });
    [UnityTest] public IEnumerator StartTracksLiveAimAndPreservesTakeoff() => Run(false, false, true);
    [UnityTest] public IEnumerator StartLoopCastPreservesVisualHeight() => Run(false);
    [UnityTest] public IEnumerator AerialTurningIsSmoothAndLocksCastAim() => Run(false, true);
    [UnityTest] public IEnumerator HoverCancellationReleasesExtraction() => Run(true);
    [UnityTest] public IEnumerator NearAimRetainsSourceRecoilDistance() => Run(false, recoilAimDistance: 2f);
    [UnityTest] public IEnumerator FarAimRetainsSourceRecoilDistance() => Run(false, recoilAimDistance: 10f);
}
