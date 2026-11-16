using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class DefensiveParryRangeRuntimeTests
{
    [UnityTest] public IEnumerator WindowDistanceLimitsCommandsAndAllowsReentry()
    {
        var type = Type.GetType("DefensiveParryRangeTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try
        {
            type.GetMethod("SetUp").Invoke(fixture, null);
            type.GetMethod("WindowDistanceControlsBoundaryReentryAndNextWindow").Invoke(fixture, null);
            yield return null;
        }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
    [UnityTest] public IEnumerator ConfirmedRecoveryAcceptsTheNextParryInput()
    {
        var type = Type.GetType("DefensiveParryRangeTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try
        {
            type.GetMethod("SetUp").Invoke(fixture, null);
            type.GetMethod("ConfirmedRecoveryCanChainOnlyIntoTheNextOpenWindow").Invoke(fixture, null);
            yield return null;
        }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }

    [UnityTest] public IEnumerator ExitWithoutInputCannotReenterUntilNextCast()
    {
        var type = Type.GetType("DefensiveParryRangeTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try
        {
            type.GetMethod("SetUp").Invoke(fixture, null);
            yield return (IEnumerator)type.GetMethod("RuntimeExitWithoutInput").Invoke(fixture, null);
        }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
