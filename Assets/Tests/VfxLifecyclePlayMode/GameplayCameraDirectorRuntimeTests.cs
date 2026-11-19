using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class GameplayCameraDirectorRuntimeTests
{
    [NUnit.Framework.Test]
    public void PooledTargetInvalidatesPreviousLife()
    {
        var fixture = Type.GetType("PlayerTargetingLifecycleTests, Assembly-CSharp-Editor", true);
        fixture.GetMethod("DisableEnable_InvalidatesOldLifeHandle_AndRegistryDoesNotDuplicate")
            .Invoke(Activator.CreateInstance(fixture), null);
    }

    [UnityTest]
    public IEnumerator MeleeTargetSurvivesPresentation()
    {
        var fixture = Type.GetType("GameplayCameraDirectorTests, Assembly-CSharp-Editor", true);
        return (IEnumerator)fixture.GetMethod("MeleeLockAcrossCameraHandoff").Invoke(null, null);
    }

    [UnityTest]
    public IEnumerator IntroShopAndSkillShareProductionOutput()
    {
        var fixture = Type.GetType("GameplayCameraDirectorTests, Assembly-CSharp-Editor", true);
        return (IEnumerator)fixture.GetMethod("PresentationHandoffs").Invoke(null, null);
    }
}
