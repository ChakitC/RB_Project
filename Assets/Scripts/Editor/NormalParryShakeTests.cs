#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class NormalParryShakeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject root;
    GameplayCameraController camera;
    DefensiveParryActorProfile profile;
    readonly object owner = new object();

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Normal Parry shake test");
        root.SetActive(false);
        camera = root.AddComponent<GameplayCameraController>();
        profile = ScriptableObject.CreateInstance<DefensiveParryActorProfile>();
        Set("parryShotOwner", owner);
        Call("ConfigureNormalParryShake", profile);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(profile);
    }

    [Test]
    public void ContactStartsOnceWithSnapshotAndOwnerCheckedCleanup()
    {
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        camera.PlayNormalParryImpact(new object());
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        camera.PlayNormalParryImpact(owner);
        Assert.That(Sample().x, Is.EqualTo(-1.2f));
        Call("AdvanceNormalParryShake", .04f, false);
        Vector3 first = Sample();
        Assert.That(first.magnitude, Is.GreaterThan(0f).And.LessThan(1.2f));
        profile.normalImpactShakeDegrees = 50f;
        camera.PlayNormalParryImpact(owner);
        camera.EndDefensiveParryShot(new object(), false);
        Assert.That(Sample(), Is.EqualTo(first));
        Call("AdvanceNormalParryShake", .2f, false);
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        camera.PlayNormalParryImpact(owner);
        Assert.That(Sample(), Is.EqualTo(Vector3.zero), "Duplicate contact must not restart shake.");
        camera.EndDefensiveParryShot(owner, false);
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        Assert.That((bool)typeof(GameplayCameraController).GetField("normalParryShakeStarted", Private).GetValue(camera), Is.False);
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(144)]
    public void RealTimeDecayPausesAndEndsAtEveryFrameRate(int fps)
    {
        camera.PlayNormalParryImpact(owner);
        Vector3 initial = Sample();
        Call("AdvanceNormalParryShake", 10f, true);
        Assert.That(Sample(), Is.EqualTo(initial));
        for (int i = 0; i < Mathf.CeilToInt(.15f * fps) + 1; i++)
            Call("AdvanceNormalParryShake", 1f / fps, false);
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void CooperativeAndDisabledProfilesDoNotReceiveNormalShake()
    {
        Set("cooperativeShotAlly", root.transform);
        camera.PlayNormalParryImpact(owner);
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        Set("cooperativeShotAlly", null);
        foreach (float strength in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            profile.normalImpactShakeDegrees = strength;
            Call("ConfigureNormalParryShake", profile);
            camera.PlayNormalParryImpact(owner);
            Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        }
    }

    [Test]
    public void ClearingInterruptedShotImmediatelyRemovesShake()
    {
        camera.PlayNormalParryImpact(owner);
        Assert.That(Sample().sqrMagnitude, Is.GreaterThan(0f));
        Call("ClearDefensiveParryShot");
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
        camera.PlayNormalParryImpact(owner);
        Assert.That(Sample(), Is.EqualTo(Vector3.zero));
    }

    void Set(string name, object value) => typeof(GameplayCameraController).GetField(name, Private).SetValue(camera, value);
    object Call(string name, params object[] args) => typeof(GameplayCameraController).GetMethod(name, Private).Invoke(camera, args);
    Vector3 Sample() => (Vector3)Call("SampleNormalParryShake");
}
#endif
