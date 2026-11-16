using System;
using System.Reflection;
using NUnit.Framework;

public sealed class SkillAerialRunnerTests
{
    void Run(string method, params object[] arguments)
    {
        Type type = Type.GetType("SkillAerialTests, Assembly-CSharp-Editor", true);
        MethodInfo target = type.GetMethod(method);
        var parameters = target.GetParameters();
        for (int i = 0; i < arguments.Length; i++)
            if (parameters[i].ParameterType.IsEnum) arguments[i] = Enum.Parse(parameters[i].ParameterType, (string)arguments[i]);
        try { target.Invoke(Activator.CreateInstance(type), arguments); }
        catch (TargetInvocationException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
    }

    [TestCase(0f), TestCase(90f), TestCase(180f), TestCase(270f)]
    public void AimedStrikeAndAuthoredRetreat(float yaw) => Run("WarpHitsRequestedImpactAndRetainsRetreat", yaw);
    [Test] public void ZeroDistanceAim() => Run("ZeroDistanceAimDoesNotProduceNaN");
    [TestCase(0f, 90f), TestCase(2f, 0f), TestCase(6f, 90f), TestCase(12f, 180f)]
    public void UnscaledPostImpactMotion(float distance, float yaw) => Run("PostImpactMotionKeepsAuthoredDistance", distance, yaw);
    [TestCase("Move"), TestCase("Shoot"), TestCase("Aim"), TestCase("Rotate")]
    public void LoopControls(string action) => Run("LoopEnablesOnlyRequestedControls", action);
    [TestCase("Skill"), TestCase("Melee"), TestCase("Dash"), TestCase("Reload"), TestCase("Sprint"), TestCase("Crouch"), TestCase("Slide"), TestCase("Chain"), TestCase("Parry")]
    public void ConflictingActions(string action) => Run("LoopDoesNotAdmitOtherActions", action);
    [Test] public void StunAndPause() => Run("ContinuationStillStopsOnStunAndPauseBlocksShots");
}
