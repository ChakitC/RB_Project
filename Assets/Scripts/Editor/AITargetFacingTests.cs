using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Animancer;
using NUnit.Framework;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Typed Play Mode fixtures invoked by the dedicated test assembly.
public sealed class AITargetFacingTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly MeleeSkillIntegrationTests rigs = new();
    readonly List<Object> objects = new();
    DefensiveParryTestHarness harness;
    CharacteContext actor, target;
    int slowToken, animationRequest;

    T Keep<T>(T value) where T : Object { objects.Add(value); return value; }
    static object Call(object instance, string method, params object[] args)
        => instance.GetType().GetMethod(method, Hidden).Invoke(instance, args);
    void Tick() => Call(harness, "TickTestFacing");
    int Request => (int)typeof(DefensiveParryTestHarness).GetField("facingRequest", Hidden).GetValue(harness);

    public void Cleanup()
    {
        if (slowToken != 0) TimeSlowManager.Instance.EndPresentationSlow(slowToken);
        if (harness != null) Call(harness, "UnbindTestFacing");
        // End playback before the shared fixture destroys its animation assets.
        if (actor != null)
        {
            actor.SkillManager.TryCancelActiveCast(SkillCastCancelReason.InvalidState);
            actor.AnimDriver.CancelSkillCastRequest(animationRequest);
        }
        rigs.Cleanup();
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null) Object.DestroyImmediate(objects[i]);
    }

    CharacteContext Actor(bool nested)
    {
        var value = (CharacteContext)Call(rigs, "MakeRig", nested);
        return value;
    }

    SkillCastStartResult Setup(float length = 2f, float castPoint = .05f)
    {
        actor = Actor(false); target = Actor(true);
        target.AnimBrain.enabled = false;
        target.GetComponent<AnimancerComponent>().enabled = false;
        target.GetComponent<Animator>().enabled = false;
        target.transform.position = new Vector3(10f, 4f, 0f);
        actor.NavigationAgent = actor.gameObject.AddComponent<NavMeshAgent>();
        actor.NavigationAgent.enabled = false;
        actor.EnsureMovementMotor();
        harness = Keep(new GameObject("Facing trial fixture")).AddComponent<DefensiveParryTestHarness>();
        harness.enabled = false; // Prevent the scene-spawning Start method; tick this fixture explicitly.
        harness.followTargetDuringSkill = true; harness.turnSpeed = 90f; harness.pauseAutomaticCombat = true;
        Call(harness, "BindTestFacing", actor);
        var clip = Keep(new AnimationClip());
        clip.SetCurve("Hand", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, length, 0f));
        var skill = Keep(ScriptableObject.CreateInstance<SkillDefinition>());
        skill.name = skill.skillId = "test.facing";
        skill.payload = Keep(CompositeSkillFixture.Wrap(skill, Keep(ScriptableObject.CreateInstance<SkillArchitectureProbePayload>())));
        skill.skillClip = new ClipTransition { Clip = clip, FadeDuration = 0f };
        skill.castPointNormalized = castPoint; skill.baseManaCost = skill.baseCooldown = 0f;
        var result = actor.SkillManager.TryStartExternalSkill(skill, "Facing test", primaryTarget: SkillTargetHandle.For(target));
        Assert.That(result.Started, Is.True);
        animationRequest = result.RequestId;
        return result;
    }

    public IEnumerator RuntimeControlsAndAiParity()
    {
        Setup(4f);
        yield return null;
        var task = new AiFaceTarget
        {
            context = new SharedVariable<CharacteContext> { Name = "Ctx", Scope = SharedVariable.SharingScope.Graph, Value = actor },
            target = new SharedVariable<GameObject> { Value = target.gameObject },
            rotateRoot = new SharedVariable<GameObject> { Value = actor.gameObject },
            rotateSpeed = 90f, angleTolerance = 0f
        };
        task.OnStart();
        actor.transform.rotation = Quaternion.identity;
        task.OnUpdate();
        Quaternion aiRotation = actor.transform.rotation;
        task.OnEnd();
        actor.transform.rotation = Quaternion.identity;
        Tick();
        Assert.That(Quaternion.Angle(aiRotation, actor.transform.rotation), Is.LessThan(.02f), "AI and test must use the same facing step.");
        Assert.That(Vector3.Dot(actor.transform.up, Vector3.up), Is.GreaterThan(.999f), "Ignore target height.");
        float firstStep = Quaternion.Angle(Quaternion.identity, actor.transform.rotation);
        Assert.That(firstStep, Is.GreaterThan(0f));
        Assert.That(actor.NavigationAgent.updateRotation, Is.False);

        harness.turnSpeed = 180f; actor.transform.rotation = Quaternion.identity; Tick();
        Assert.That(Quaternion.Angle(Quaternion.identity, actor.transform.rotation), Is.EqualTo(firstStep * 2f).Within(.03f));
        foreach (string mode in new[] { "off", "zero", "live-ai" })
        {
            harness.followTargetDuringSkill = mode != "off";
            harness.turnSpeed = mode == "zero" ? 0f : 90f;
            harness.pauseAutomaticCombat = mode != "live-ai";
            actor.transform.rotation = Quaternion.identity; Tick();
            Assert.That(Quaternion.Angle(Quaternion.identity, actor.transform.rotation), Is.LessThan(.001f), mode);
            Assert.That(actor.NavigationAgent.updateRotation, Is.True, mode);
        }
        harness.followTargetDuringSkill = harness.pauseAutomaticCombat = true; harness.turnSpeed = 90f;
        Tick(); Assert.That(actor.NavigationAgent.updateRotation, Is.False);
        int otherOwner = actor.MovementMotor.AcquireAgentSuspension(actor.NavigationAgent, false, true);
        harness.followTargetDuringSkill = false; Tick();
        Assert.That(actor.NavigationAgent.updateRotation, Is.False, "Do not release another owner's rotation suspension.");
        actor.MovementMotor.ReleaseAgentSuspension(otherOwner);
        Assert.That(actor.NavigationAgent.updateRotation, Is.True);
    }

    public IEnumerator RuntimeBlocksAndClock()
    {
        Setup(4f); yield return null;
        Tick();
        int block = actor.stateHub.AcquireExternalControlBlockToken(ControlBlockFlags.Rotate, "Facing test approach");
        actor.transform.rotation = Quaternion.identity; Tick();
        Assert.That(actor.transform.rotation, Is.EqualTo(Quaternion.identity));
        Assert.That(actor.NavigationAgent.updateRotation, Is.True);
        actor.stateHub.ReleaseExternalControlBlockToken(block);
        slowToken = TimeSlowManager.Instance.BeginPresentationSlow(.25f);
        yield return null;
        actor.transform.rotation = Quaternion.identity; Tick();
        float expected = 90f * TimeSlowManager.Instance.WorldDeltaTime;
        Assert.That(Quaternion.Angle(Quaternion.identity, actor.transform.rotation), Is.EqualTo(expected).Within(.03f));
        Time.timeScale = 0f; yield return null;
        Quaternion paused = actor.transform.rotation; Tick();
        Assert.That(actor.transform.rotation, Is.EqualTo(paused));
        Time.timeScale = 1f;
    }

    public IEnumerator RuntimeAfterReleaseAndCompletion()
    {
        var result = Setup(.8f);
        float deadline = Time.realtimeSinceStartup + 5f;
        while (actor.SkillManager.TryGetActiveCast(out _) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(actor.AnimDriver.TryGetSkillAnimationPhase(result.RequestId, out _, out _), Is.True);
        target.transform.position = Vector3.left * 10f;
        actor.transform.rotation = Quaternion.identity; Tick();
        Assert.That(actor.transform.forward.x, Is.LessThan(0f), "Track a moving target after payload release.");
        while (actor.AnimDriver.TryGetSkillAnimationPhase(result.RequestId, out _, out _) && Time.realtimeSinceStartup < deadline)
        { Tick(); yield return null; }
        Tick(); Assert.That(Request, Is.Zero);
        Assert.That(actor.NavigationAgent.updateRotation, Is.True);
    }

    public IEnumerator RuntimeCleanup(string reason)
    {
        var result = Setup(4f, .9f); yield return null; Tick();
        Assert.That(actor.NavigationAgent.updateRotation, Is.False);
        switch (reason)
        {
            case "cancel": actor.SkillManager.TryCancelActiveCast(SkillCastCancelReason.InvalidState); break;
            case "animation": actor.AnimDriver.CancelSkillCastRequest(result.RequestId); break;
            case "target": target.gameObject.SetActive(false); break;
            case "disable": Call(harness, "OnDisable"); break;
            case "reset": typeof(DefensiveParryTestHarness).GetField("resetting", Hidden).SetValue(harness, true); break;
        }
        Tick(); Assert.That(Request, Is.Zero, reason);
        Assert.That(actor.NavigationAgent.updateRotation, Is.True, reason);
        actor.transform.rotation = Quaternion.identity; Tick();
        Assert.That(actor.transform.rotation, Is.EqualTo(Quaternion.identity));
    }
}
