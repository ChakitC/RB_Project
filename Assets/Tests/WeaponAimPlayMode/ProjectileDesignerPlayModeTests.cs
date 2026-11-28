using System;
using System.Collections;
using System.Reflection;
using UnityEngine.TestTools;

public sealed class ProjectileDesignerPlayModeTests
{
    static IEnumerator Run(string method, params object[] args) =>
        (IEnumerator)Type.GetType("ProjectileDesignerTests, Assembly-CSharp-Editor", true)
            .GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);

    [UnityTest] public IEnumerator StaticTarget() => Run("RangeCase", false, false, false);
    [UnityTest] public IEnumerator CrossingTarget() => Run("RangeCase", true, false, false);
    [UnityTest] public IEnumerator InsideSpread() => Run("RangeCase", false, false, true);
    [UnityTest] public IEnumerator ThinWall() => Run("RangeCase", false, true, false);
    [UnityTest] public IEnumerator GunAndSkillSharePresets() => Run("GunAndSkill");
}
