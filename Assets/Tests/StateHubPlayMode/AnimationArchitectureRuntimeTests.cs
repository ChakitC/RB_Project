using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class AnimationArchitectureRuntimeTests
{
    [UnityTest]
    public IEnumerator MigratedSkillsCompleteAndCancelWithTheirOwnClips() => Run("RuntimeMigratedSkillPlayback");

    [UnityTest]
    public IEnumerator FourDirectionDashAndCharacterOwnedParry() => Run("RuntimeDashAndCharacterParry");

    [UnityTest]
    public IEnumerator ChainWatchdogBeforeCastInterrupts() => Run("RuntimeChainWatchdog", false);

    [UnityTest]
    public IEnumerator ChainWatchdogAfterCastReleasesOwedAdvanceAndCompletes() => Run("RuntimeChainWatchdog", true);

    [UnityTest]
    public IEnumerator MissingSpecialReactionClipCompletesIntoChainReady() => Run("RuntimeMissingSpecialReactionHandoff");

    [UnityTest]
    public IEnumerator ImpactAndEnemyStruggleKeepTheAttackClock() => Run("RuntimeImpactAndEnemyStruggleKeepTheAttackClock");

    static IEnumerator Run(string method, params object[] args)
    {
        Type type = Type.GetType("CharacterAnimBrainSmokeTests, Assembly-CSharp-Editor", true);
        object fixture = Activator.CreateInstance(type);
        try
        {
            type.GetMethod("SetUp").Invoke(fixture, null);
            yield return (IEnumerator)type.GetMethod(method).Invoke(fixture, args);
        }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }

    [UnityTest]
    public IEnumerator LiveAndCrawlConsumeMovementInTheWritingFrame()
    {
        Type type = Type.GetType("CharacterAnimBrainSmokeTests, Assembly-CSharp-Editor", true);
        object fixture = Activator.CreateInstance(type);
        try
        {
            type.GetMethod("SetUp").Invoke(fixture, null);
            yield return (IEnumerator)type.GetMethod("RuntimeMovementIntentOrder").Invoke(fixture, null);
        }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
