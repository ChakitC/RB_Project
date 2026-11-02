using System;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;

public sealed class TargetRushRunnerTests
{
    static Type Fixture => Type.GetType("SkillTargetRushTests, Assembly-CSharp-Editor", true);
    public static IEnumerable Cases()
    {
        foreach (var method in Fixture.GetMethods())
        {
            if (method.IsDefined(typeof(TestAttribute), false))
                yield return new TestCaseData(method.Name, Array.Empty<object>()).SetName("TargetRush." + method.Name);
            foreach (TestCaseAttribute c in method.GetCustomAttributes(typeof(TestCaseAttribute), false))
                yield return new TestCaseData(method.Name, c.Arguments).SetName("TargetRush." + method.Name + "(" + string.Join(",", c.Arguments) + ")");
        }
    }
    [TestCaseSource(nameof(Cases))]
    public void Run(string name, object[] args)
    {
        var fixture = Activator.CreateInstance(Fixture);
        try { Fixture.GetMethod(name).Invoke(fixture, args); }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        finally { Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
}
