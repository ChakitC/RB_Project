using System;
using NUnit.Framework;

public sealed class DefensiveParryPlayerRecoilRunnerTests
{
    [TestCase("CustomWarpValidatesLandingInsteadOfTravelPath")]
    [TestCase("FollowsRequestedPlanarDistance")]
    [TestCase("SkillRecoilIsSharedAndCapturedPerGuard")]
    [TestCase("SkillRecoilCopyAndValidation")]
    [TestCase("WallStopsPlayerBeforePenetration")]
    [TestCase("NavMeshEdgeCapsRecoil")]
    [TestCase("MissingNavMeshDoesNotMovePlayer")]
    [TestCase("RecoilCleanupPreservesOtherControlOwnersAndSkipsSelfGuard")]
    [TestCase("CustomAllyPreservesPlayerFollowRecoilAfterSourceEnds")]
    [TestCase("ApproachStillRejectsWallsAndMissingFloor")]
    public void Run(string name)
    {
        var type = Type.GetType("DefensiveParryPlayerRecoilTests, Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try { type.GetMethod("SetUp").Invoke(fixture, null); type.GetMethod(name).Invoke(fixture, null); }
        finally { type.GetMethod("TearDown").Invoke(fixture, null); }
    }
}
