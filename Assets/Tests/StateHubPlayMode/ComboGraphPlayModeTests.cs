using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class ComboGraphPlayModeTests
{
    object fixture;
    [TearDown] public void Cleanup()
    {
        fixture?.GetType().GetMethod("TearDown").Invoke(fixture, null);
        fixture = null;
    }
    [UnityTest] public IEnumerator MeleeToAerialToMelee() => Run("GraphAiresMeleeBranchesIntoFullAerialSkill");
    [UnityTest] public IEnumerator HeldEarlyAndNativeAim() => Run("GraphHeldAndEarlyButtonsDoNotAdvanceAndAimStillShoots");
    [UnityTest] public IEnumerator FreeSkillAndReleaseOwnership() => Run("GraphStartSkillIsFreeAndReleaseCannotAlsoSelectBranch");
    [UnityTest] public IEnumerator GamepadAndInputLoss() => Run("GraphGamepadAndDisabledInputClearPending");
    IEnumerator Run(string name)
    {
        var type = Type.GetType("PlayerNormalAttackTestFixture, Assembly-CSharp-Editor", true);
        fixture = Activator.CreateInstance(type);
        yield return (IEnumerator)type.GetMethod(name).Invoke(fixture, null);
    }
}
