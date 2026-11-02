using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class DashChainTests
{
    [UnityTest] public IEnumerator TwoDashesAndRecovery() => Run("DashChain", false);
    [UnityTest] public IEnumerator NestedPeers() => Run("DashChain", true);
    [UnityTest] public IEnumerator InsufficientStaminaKeepsFirstDash() => Run("DashChainRejectedFollowup", "stamina");
    [UnityTest] public IEnumerator BlockedMovementKeepsFirstDash() => Run("DashChainRejectedFollowup", "geometry");
    [UnityTest] public IEnumerator CancelPauseAndDisable() => Run("DashChainCancellationAndPause");
    [UnityTest] public IEnumerator ProductionRomaAnimationRestart() => Run("RomaDashChain");

    IEnumerator Run(string method, params object[] args)
    {
        var type = Type.GetType("PlayerSprintTestFixture, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { yield return (IEnumerator)type.GetMethod(method).Invoke(fixture, args); }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
