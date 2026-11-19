using System;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;

// Discover the camera fixtures in the default Editor assembly through Test Runner.
public sealed class DefensiveParryCameraRunnerTests
{
    public static IEnumerable Cases()
    {
        foreach (string name in new[] { "DefensiveParryCameraSideTests", "DefensiveParryCameraTests",
            "GameplayCameraDirectorTests", "DefensiveParryCameraObstacleTests", "NormalParryShakeTests", "SpacebarParryHudTests" })
        {
            var type = Type.GetType(name + ", Assembly-CSharp-Editor", true);
            foreach (var method in type.GetMethods())
            {
                if (method.IsDefined(typeof(TestAttribute), false))
                    yield return new TestCaseData(name, method.Name, Array.Empty<object>()).SetName("ParryCamera." + name + "." + method.Name);
                foreach (TestCaseAttribute c in method.GetCustomAttributes(typeof(TestCaseAttribute), false))
                    yield return new TestCaseData(name, method.Name, c.Arguments).SetName("ParryCamera." + name + "." + method.Name + "(" + string.Join(",", c.Arguments) + ")");
            }
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void Run(string fixtureName, string method, object[] args)
    {
        var type = Type.GetType(fixtureName + ", Assembly-CSharp-Editor", true);
        var fixture = Activator.CreateInstance(type);
        try
        {
            foreach (var setup in type.GetMethods())
                if (setup.IsDefined(typeof(SetUpAttribute), false)) setup.Invoke(fixture, null);
            type.GetMethod(method).Invoke(fixture, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        finally
        {
            foreach (var teardown in type.GetMethods())
                if (teardown.IsDefined(typeof(TearDownAttribute), false)) teardown.Invoke(fixture, null);
        }
    }
}
