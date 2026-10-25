using System;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;

// Test-assembly bridge for the editor tool living in Unity's default Editor assembly.
public sealed class TimelineAuthoringRunnerTests
{
    static Type Fixture => Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true);
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator RealWindowLayoutAndKeyboard()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("RealWindowLayoutAndKeyboard").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator HitboxWorkspaceLayoutAndInput()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("HitboxWorkspaceLayoutAndInput").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    [UnityEngine.TestTools.UnityTest]
    public IEnumerator VfxDetailsFillPanelAndScrollToLastEffect()
    {
        var fixture = Activator.CreateInstance(Fixture);
        Fixture.GetMethod("Setup").Invoke(fixture, null);
        IEnumerator routine = null;
        try
        {
            routine = (IEnumerator)Fixture.GetMethod("VfxDetailsFillPanelAndScrollToLastEffect").Invoke(fixture, null);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally { (routine as IDisposable)?.Dispose(); Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
    public static IEnumerable Cases()
    {
        foreach (var method in Fixture.GetMethods())
        {
            if (method.IsDefined(typeof(TestAttribute), false))
                yield return new TestCaseData(method.Name, Array.Empty<object>()).SetName("Timeline." + method.Name);
            foreach (TestCaseAttribute c in method.GetCustomAttributes(typeof(TestCaseAttribute), false))
                yield return new TestCaseData(method.Name, c.Arguments).SetName("Timeline." + method.Name + "(" + string.Join(",", c.Arguments) + ")");
        }
    }
    [TestCaseSource(nameof(Cases))]
    public void Run(string name, object[] args)
    {
        var fixture = Activator.CreateInstance(Fixture);
        try
        {
            Fixture.GetMethod("Setup").Invoke(fixture, null);
            Fixture.GetMethod(name).Invoke(fixture, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        finally { Fixture.GetMethod("Cleanup").Invoke(fixture, null); }
    }
}
