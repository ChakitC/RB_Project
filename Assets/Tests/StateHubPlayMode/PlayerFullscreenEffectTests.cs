using System;
using System.Collections;
using UnityEngine.TestTools;

public sealed class PlayerFullscreenEffectTests
{
    [UnityTest] public IEnumerator InactiveHudPerfectDodge() => Run(false, false);
    [UnityTest] public IEnumerator HiddenHudDuringPerfectDodge() => Run(true, false);
    [UnityTest] public IEnumerator InactiveHudHealing() => Run(false, true);

    IEnumerator Run(bool hideAfterStart, bool heal)
    {
        var type = Type.GetType("PlayerFullscreenEffectTestFixture, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { yield return (IEnumerator)type.GetMethod("FadeAndCleanup").Invoke(fixture, new object[] { hideAfterStart, heal }); }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
