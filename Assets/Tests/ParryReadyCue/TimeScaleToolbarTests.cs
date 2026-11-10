using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TimeScaleToolbarTests
{
    const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string SpeedKey = "TimeScaleToolbar_TimeScale";
    Type managerType, toolbarType;
    FieldInfo instanceField;
    object previousInstance;
    Component manager;
    GameObject root;
    float previousScale, previousToolbarScale, previousSavedSpeed;
    bool previousForcedOverride, hadSavedSpeed;

    [SetUp]
    public void SetUp()
    {
        managerType = Type.GetType("GlobalTimeScaleManager, Assembly-CSharp", true);
        toolbarType = Type.GetType("bl4st.TimeScaleToolbar.TimeScaleToolbar, TimeScaleToolbar.Editor", true);
        RuntimeHelpers.RunClassConstructor(Type.GetType("GameplayTimeScaleToolbarBridge, Assembly-CSharp-Editor", true).TypeHandle);
        instanceField = managerType.GetField("_instance", StaticFlags);
        previousInstance = instanceField.GetValue(null);
        previousScale = Time.timeScale;
        previousToolbarScale = (float)ToolbarField("_timeScale").GetValue(null);
        previousForcedOverride = (bool)ToolbarField("_forcedOverride").GetValue(null);
        hadSavedSpeed = EditorPrefs.HasKey(SpeedKey);
        previousSavedSpeed = EditorPrefs.GetFloat(SpeedKey);
        instanceField.SetValue(null, null);
        root = new GameObject("TimeScale toolbar test");
        manager = root.AddComponent(managerType);
        // Ordinary MonoBehaviour Awake is not dispatched in Edit Mode.
        instanceField.SetValue(null, manager);
        ToolbarField("_timeScale").SetValue(null, 1f);
        ToolbarField("_forcedOverride").SetValue(null, true);
        Time.timeScale = 1f;
    }

    [TearDown]
    public void TearDown()
    {
        if (root != null) Object.DestroyImmediate(root);
        instanceField.SetValue(null, previousInstance);
        ToolbarField("_timeScale").SetValue(null, previousToolbarScale);
        ToolbarField("_forcedOverride").SetValue(null, previousForcedOverride);
        if (hadSavedSpeed) EditorPrefs.SetFloat(SpeedKey, previousSavedSpeed);
        else EditorPrefs.DeleteKey(SpeedKey);
        Time.timeScale = previousScale;
    }

    FieldInfo ToolbarField(string name) => toolbarType.GetField(name, StaticFlags);
    void ToolbarCall(string name, params object[] args) => toolbarType.GetMethod(name, StaticFlags).Invoke(null, args);
    object ManagerCall(string name, params object[] args) => managerType.GetMethod(name).Invoke(manager, args);
    bool RuntimeOwnsTimeScale => (bool)managerType.GetProperty("HasActiveTimeScaleOverride").GetValue(null);
    void HitLag(float scale = .1f)
    {
        managerType.GetMethod("RequestHitLag", new[] { typeof(float), typeof(float), typeof(AnimationCurve) })
            .Invoke(manager, new object[] { .5f, scale, AnimationCurve.Constant(0f, 1f, 1f) });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void HitLagSurvivesToolbarSyncAndKeepsSelectedSpeed(bool forced)
    {
        ToolbarField("_forcedOverride").SetValue(null, forced);
        HitLag();
        ToolbarCall("SynchronizeTimeScale");
        ToolbarCall("ApplyTimeScale", 1f);
        Assert.That(Time.timeScale, Is.EqualTo(.1f).Within(.0001f));
        Assert.That(ToolbarField("_timeScale").GetValue(null), Is.EqualTo(1f));
        Assert.That(EditorPrefs.GetFloat(SpeedKey), Is.EqualTo(previousSavedSpeed));
    }

    [Test]
    public void PauseTokensHoldUntilLastReleaseThenRestoreForcedSpeed()
    {
        ToolbarField("_timeScale").SetValue(null, .5f);
        int first = (int)ManagerCall("AcquirePauseToken");
        int second = (int)ManagerCall("AcquirePauseToken");
        ManagerCall("ReleasePauseToken", first);
        ToolbarCall("SynchronizeTimeScale");
        ToolbarCall("ApplyTimeScale", 1f);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(RuntimeOwnsTimeScale, Is.True);
        ManagerCall("ReleasePauseToken", second);
        ToolbarCall("SynchronizeTimeScale");
        Assert.That(RuntimeOwnsTimeScale, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(.5f));
    }

    [Test]
    public void PauseReleaseDoesNotOverrideRemainingHitLag()
    {
        HitLag();
        int token = (int)ManagerCall("AcquirePauseToken");
        ManagerCall("ReleasePauseToken", token);
        ToolbarCall("SynchronizeTimeScale");
        Assert.That(RuntimeOwnsTimeScale, Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(.1f).Within(.0001f));
    }

    [Test]
    public void PendingRequestOwnsClockEvenAtNormalScale()
    {
        HitLag(1f);
        ToolbarCall("ApplyTimeScale", .5f);
        Assert.That(RuntimeOwnsTimeScale, Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(1f));
    }

    [Test]
    public void ResetReleasesClockBackToForcedSpeed()
    {
        ToolbarField("_timeScale").SetValue(null, .5f);
        HitLag();
        ManagerCall("ForceReset");
        ToolbarCall("SynchronizeTimeScale");
        Assert.That(RuntimeOwnsTimeScale, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(.5f));
    }

    [Test]
    public void OwnershipQueryDoesNotCreateManager()
    {
        instanceField.SetValue(null, null);
        Assert.That(RuntimeOwnsTimeScale, Is.False);
        ToolbarCall("SynchronizeTimeScale");
        Assert.That(instanceField.GetValue(null), Is.Null);
    }
}
