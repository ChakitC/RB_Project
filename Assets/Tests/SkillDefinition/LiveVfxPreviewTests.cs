using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// The authoring tool lives in Unity's default assemblies. Keep the runnable tests
// in this test assembly and use the same reflection boundary as the timeline runner.
public sealed class LiveVfxPreviewTests
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    object fixture, window;
    Component tool, entry;
    GameObject source;
    ObjectChangeEvents.ObjectChangeEventsHandler changeHandler;
    static object Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Fields).Invoke(target, args);
    static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Fields).GetValue(target);
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Fields).SetValue(target, value);
    GameObject Clone => Get<GameObject>(entry, "visualPreviewRoot");

    [SetUp]
    public void Setup()
    {
        fixture = Activator.CreateInstance(Type.GetType("AnimationTimelineAuthoringTests, Assembly-CSharp-Editor", true));
        Call(fixture, "Setup");
        var skill = Call(fixture, "Skill");
        object[] args = { skill, null };
        window = Call(fixture, "Window", args);
        tool = (Component)args[1];
        tool.gameObject.AddComponent<Animator>();
        Set(tool, "characterRoot", tool.transform);
        Call(tool, "LoadAllTimelineVfxData");
        var slot = tool.GetComponentInChildren(Type.GetType("SkillVfxAuthoringSlot, Assembly-CSharp", true), true);
        Call(tool, "AddEmptyEntryToSlot", slot);
        entry = slot.GetComponentInChildren(Type.GetType("SkillVfxAuthoringEntry, Assembly-CSharp", true), true);
        var template = new GameObject("Live VFX");
        try
        {
            var ps = template.AddComponent<ParticleSystem>();
            var main = ps.main; main.startLifetime = 5; main.startSpeed = 0; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, 1) });
            var shape = ps.shape; shape.enabled = false;
            var child = new GameObject("Child"); child.transform.SetParent(template.transform, false);
            child.AddComponent<ParticleSystem>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(template, Get<string>(fixture, "folder") + "/Live.prefab");
            Set(entry, "prefab", prefab);
            source = (GameObject)Call(entry, "CreateAuthoredPrefabInstance", "Test VFX");
        }
        finally { Object.DestroyImmediate(template); }
        Set(window, "normalizedTime", .5f);
        Call(window, "SampleMainAtPlayhead");
        Assert.That(Clone, Is.Not.Null);
    }

    [TearDown]
    public void Cleanup()
    {
        if (changeHandler != null) ObjectChangeEvents.changesPublished -= changeHandler;
        if (window != null) Call(window, "StopPreview", false);
        if (fixture != null) Call(fixture, "Cleanup");
    }

    void Notify(Object target)
    {
        Call(window, "OnVfxPlacementModified", (object)new[] { new UndoPropertyModification
        { currentValue = new PropertyModification { target = target, propertyPath = "m_LocalPosition.x" } } });
    }
    void Flush()
    {
        Assert.That(Get<bool>(window, "_scrubSamplePending"), Is.True);
        Call(window, "PerformPendingScrubSample");
        Assert.That(Get<float>(window, "normalizedTime"), Is.EqualTo(.5f));
        Assert.That(Get<float>(entry, "timelinePreviewElapsedTime"), Is.EqualTo(.3f).Within(.0001f));
    }

    [TestCase(ParticleSystemSimulationSpace.World)]
    [TestCase(ParticleSystemSimulationSpace.Local)]
    public void MoveReusesCloneAndResamplesParticlesAtSameTime(ParticleSystemSimulationSpace space)
    {
        var ps = source.GetComponent<ParticleSystem>(); var main = ps.main; main.simulationSpace = space;
        Notify(ps); if (Get<bool>(window, "_scrubSamplePending")) Flush();
        var before = Clone;
        var beforePosition = before.transform.position;
        source.transform.localPosition += Vector3.right * 2;
        Notify(source.transform); Notify(source.transform);
        Flush();
        Assert.That(Clone, Is.SameAs(before));
        // World-space cues remain bound at their event pose (.2), not the actor's
        // later playhead pose (.5). Editing placement should add exactly the delta.
        Assert.That(Clone.transform.position.x, Is.EqualTo(beforePosition.x + 2).Within(.001f));
        var particles = new ParticleSystem.Particle[10];
        var clonePs = Clone.GetComponent<ParticleSystem>();
        Assert.That(clonePs.GetParticles(particles), Is.GreaterThan(0));
        var position = space == ParticleSystemSimulationSpace.World ? particles[0].position : Clone.transform.TransformPoint(particles[0].position);
        Assert.That(position.x, Is.EqualTo(Clone.transform.position.x).Within(.001f));
        Notify(source.transform);
        Assert.That(Get<bool>(window, "_scrubSamplePending"), Is.False, "Duplicate notifications must be idle.");
    }

    [Test]
    public void ParticleAndChildEditsRebuildOnlyOnceAndKeepSeed()
    {
        int before = Clone.GetInstanceID();
        var ps = source.GetComponent<ParticleSystem>();
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = Vector3.zero; shape.position = Vector3.up;
        var main = ps.main; main.startColor = Color.red;
        source.transform.GetChild(0).localPosition = Vector3.forward * 2;
        Notify(ps); Notify(source.transform.GetChild(0));
        Flush();
        Assert.That(Clone.GetInstanceID(), Is.Not.EqualTo(before));
        Assert.That(Clone.GetComponent<ParticleSystem>().main.startColor.color, Is.EqualTo(Color.red));
        Assert.That(Clone.GetComponent<ParticleSystem>().shape.position, Is.EqualTo(Vector3.up));
        Assert.That(Clone.transform.GetChild(0).localPosition, Is.EqualTo(Vector3.forward * 2));
        Assert.That(Clone.GetComponent<ParticleSystem>().randomSeed, Is.EqualTo(1));
        before = Clone.GetInstanceID(); Notify(ps);
        Assert.That(Get<bool>(window, "_scrubSamplePending"), Is.False);
        Assert.That(Clone.GetInstanceID(), Is.EqualTo(before));
    }

    [Test]
    public void UnrelatedObjectsAndPlaybackClonesDoNotQueueWork()
    {
        Notify(Clone.GetComponent<ParticleSystem>());
        Notify(tool.transform);
        Assert.That(Get<bool>(window, "_scrubSamplePending"), Is.False);
        Assert.That(Get<bool>(entry, "previewContentDirty"), Is.False);
    }

    [Test]
    public void EditingOneCuePreservesOtherCloneAndParticleState()
    {
        var slot = entry.transform.parent.GetComponent(Type.GetType("SkillVfxAuthoringSlot, Assembly-CSharp", true));
        Call(tool, "AddEmptyEntryToSlot", slot);
        var entries = slot.GetComponentsInChildren(entry.GetType(), true);
        var other = entries[entries.Length - 1];
        Set(other, "prefab", PrefabUtility.GetCorrespondingObjectFromSource(source));
        Call(other, "CreateAuthoredPrefabInstance", "Second VFX");
        Call(window, "SampleMainAtPlayhead");
        var otherClone = Get<GameObject>(other, "visualPreviewRoot");
        var otherPs = otherClone.GetComponent<ParticleSystem>();
        var particles = new ParticleSystem.Particle[10];
        otherPs.GetParticles(particles); float life = particles[0].remainingLifetime;
        var main = source.GetComponent<ParticleSystem>().main; main.startColor = Color.blue;
        Notify(source.GetComponent<ParticleSystem>()); Flush();
        Assert.That(Get<GameObject>(other, "visualPreviewRoot"), Is.SameAs(otherClone));
        otherPs.GetParticles(particles);
        Assert.That(particles[0].remainingLifetime, Is.EqualTo(life));
        Assert.That(otherPs.main.startColor.color, Is.Not.EqualTo(Color.blue));
    }

    [UnityTest]
    public IEnumerator InspectorUndoRedoPublishesLiveChanges()
    {
        changeHandler = (ObjectChangeEvents.ObjectChangeEventsHandler)Delegate.CreateDelegate(
            typeof(ObjectChangeEvents.ObjectChangeEventsHandler), window,
            window.GetType().GetMethod("OnLiveVfxObjectsChanged", Fields));
        ObjectChangeEvents.changesPublished += changeHandler;
        // Drain initial creation notifications before measuring an actual edit.
        for (int i = 0; i < 3; i++) yield return null;
        var ps = source.GetComponent<ParticleSystem>();
        var original = ps.main.startColor.color;
        Undo.IncrementCurrentGroup();
        Undo.RecordObject(ps, "Live preview color");
        var main = ps.main; main.startColor = Color.green;
        EditorUtility.SetDirty(ps); Undo.FlushUndoRecordObjects();
        for (int i = 0; i < 10; i++) yield return null;
        Assert.That(Clone.GetComponent<ParticleSystem>().main.startColor.color, Is.EqualTo(Color.green));
        Undo.PerformUndo();
        for (int i = 0; i < 10; i++) yield return null;
        Assert.That(Clone.GetComponent<ParticleSystem>().main.startColor.color, Is.EqualTo(original));
        Undo.PerformRedo();
        for (int i = 0; i < 10; i++) yield return null;
        Assert.That(Clone.GetComponent<ParticleSystem>().main.startColor.color, Is.EqualTo(Color.green));
        Assert.That(Get<float>(window, "normalizedTime"), Is.EqualTo(.5f));
    }
}
