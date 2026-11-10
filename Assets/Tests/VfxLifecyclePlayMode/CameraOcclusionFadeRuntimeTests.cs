using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class CameraOcclusionFadeRuntimeTests
{
    static IEnumerator Run(string method, params object[] args)
    {
        var type = Type.GetType("CameraOcclusionFadeTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { yield return (IEnumerator)type.GetMethod(method).Invoke(fixture, args); }
        finally { type.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityTest] public IEnumerator RootVisibilityComposesOwners() => Run("CameraFadeComposesWithTeleportAndOtherOwners", false);
    [UnityTest] public IEnumerator NestedVisibilityComposesOwners() => Run("CameraFadeComposesWithTeleportAndOtherOwners", true);
    [UnityTest] public IEnumerator ModelAndWeaponChanges() => Run("ModelReplacementAndWeaponRefreshRetainOnlyCurrentModelFade");
    [UnityTest] public IEnumerator DitherDisableAndPooling() => Run("DisabledDitherAndPooledActorsCannotKeepAStaleCameraFade");
    [UnityTest] public IEnumerator ParryLensAndParticipants() => Run("CameraPipelineFadesBystandersAndProtectsParryParticipants");
    [UnityTest] public IEnumerator OrbitPastEnemyAndWall() => Run("FollowCameraPassesEnemyButStopsAtWall");
    [UnityTest] public IEnumerator ReplacedVisibilityBinding() => Run("ReplacedVisibilityBindingReleasesThePreviousController");
    [UnityTest] public IEnumerator CloseAllyGuardRoot() => Run("CloseAllyStaysVisibleThroughGuardRecovery", false);
    [UnityTest] public IEnumerator CloseAllyGuardNested() => Run("CloseAllyStaysVisibleThroughGuardRecovery", true);
}
