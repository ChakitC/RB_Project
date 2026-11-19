using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class GameplayCameraImpulseRuntimeTests
{
    [UnityTest] public IEnumerator NormalHitMovesOutputCamera() => Run(.5f);
    [UnityTest] public IEnumerator HeavyHitMovesOutputCamera() => Run(1f);
    [UnityTest] public IEnumerator LongDurationMovesOutputCamera() => RunDuration(false);
    [UnityTest] public IEnumerator OverlappingDurationsStayIndependent() => RunDuration(true);
    [UnityTest] public IEnumerator FrequencyAndCurveMoveOutputCamera() => RunModulation(false);
    [UnityTest] public IEnumerator ZeroCurveSuppressesOutputCameraMovement() => RunModulation(true);

    [UnityTest]
    public IEnumerator OutputImpulseSettlesDuringHitLag()
    {
        var type = Type.GetType("GameplayCameraImpulseTests, Assembly-CSharp-Editor", true);
        return (IEnumerator)type.GetMethod("DuringHitLag").Invoke(Activator.CreateInstance(type), null);
    }

    static IEnumerator RunModulation(bool zeroCurve)
    {
        var type = Type.GetType("GameplayCameraImpulseTests, Assembly-CSharp-Editor", true);
        return (IEnumerator)type.GetMethod("RuntimeRigModulation").Invoke(Activator.CreateInstance(type), new object[] { zeroCurve });
    }

    static IEnumerator RunDuration(bool overlap)
    {
        var type = Type.GetType("GameplayCameraImpulseTests, Assembly-CSharp-Editor", true);
        return (IEnumerator)type.GetMethod("RuntimeRigDuration").Invoke(Activator.CreateInstance(type), new object[] { 1f, .6f, overlap });
    }

    static IEnumerator Run(float strength)
    {
        var type = Type.GetType("GameplayCameraImpulseTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        return (IEnumerator)type.GetMethod("RuntimeRigMovesOutputCamera").Invoke(fixture, new object[] { strength });
    }
}
