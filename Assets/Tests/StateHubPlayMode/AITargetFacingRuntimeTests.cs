using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AITargetFacingRuntimeTests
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
    [UnityTest] public IEnumerator MenuControlsMatchAiFacing() => Run("RuntimeControlsAndAiParity");
    [UnityTest] public IEnumerator RespectControlBlocksPauseAndWorldSlow() => Run("RuntimeBlocksAndClock");
    [UnityTest] public IEnumerator TrackAfterReleaseUntilAnimationEnds() => Run("RuntimeAfterReleaseAndCompletion");
    [UnityTest] public IEnumerator CancelReleasesRotation() => Run("RuntimeCleanup", "cancel");
    [UnityTest] public IEnumerator AnimationCancelReleasesRotation() => Run("RuntimeCleanup", "animation");
    [UnityTest] public IEnumerator TargetDespawnReleasesRotation() => Run("RuntimeCleanup", "target");
    [UnityTest] public IEnumerator DisableReleasesRotation() => Run("RuntimeCleanup", "disable");
    [UnityTest] public IEnumerator ResetReleasesRotation() => Run("RuntimeCleanup", "reset");
    IEnumerator Run(string method, params object[] args)
    {
        fixtureType = Type.GetType("AITargetFacingTests, Assembly-CSharp-Editor", true);
        fixture = Activator.CreateInstance(fixtureType);
        Time.timeScale = 1f;
        yield return (IEnumerator)fixtureType.GetMethod(method).Invoke(fixture, args);
    }
}
