using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed partial class PlayerNormalAttackTestFixture
{
    Collider AddMeleeStopBody(EnemyContext target, bool controller)
    {
        if (controller)
        {
            target.cc = target.gameObject.AddComponent<CharacterController>();
            target.cc.radius = .5f;
            target.cc.height = 2f;
            target.cc.center = Vector3.up;
            return target.cc;
        }
        var child = new GameObject("Nested target movement body");
        child.transform.SetParent(target.transform, false);
        var body = child.AddComponent<CapsuleCollider>();
        body.radius = .5f;
        body.height = 2f;
        body.center = Vector3.up;
        target.ColliderRefs = child.AddComponent<CharacterColliderRefs>();
        target.ColliderRefs.CharacterPositionCollider = body;
        return body;
    }

    Vector3 ConstrainMeleeDelta(Vector3 delta) => (Vector3)typeof(PlayerMovementCC)
        .GetMethod("ConstrainMeleeRootMotion", Hidden).Invoke(ctx.movement, new object[] { delta });

    public IEnumerator MeleeRootMotionStopContract(bool controller)
    {
        yield return Setup();
        var combo = ConfigureMeleeApproachForTest();
        var source = new List<SkillComboStep>(combo.ComboSteps);
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        AddMeleeStopBody(target, controller);
        var origin = ctx.transform.position;
        for (int i = 0; i < source.Count; i++)
        {
            var step = source[i];
            step.approachStopDistance = .6f + i * .2f;
            step.approachMaxDistance = 0f;
            step.approachWindowN = Vector2.zero;
            typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, new List<SkillComboStep> { step });
            ctx.transform.SetPositionAndRotation(origin, Quaternion.identity);
            target.transform.position = origin + Vector3.forward * 2f;
            TickTargetSelection();
            MeleeClick(false);
            AssertLight();
            var state = ctx.Visual.animancer.Layers[0].CurrentState;
            state.Speed = 0;
            state.NormalizedTime = .9f;
            Vector3 stopped = ConstrainMeleeDelta(new Vector3(.2f, .3f, 10f));
            Assert.That(stopped.z, Is.EqualTo(1.5f - step.approachStopDistance).Within(.002f), $"Action {i + 1}");
            Assert.That(stopped.x / stopped.z, Is.EqualTo(.02f).Within(.001f), "Stopping must shorten the path, not deflect it around the target.");
            Assert.That(stopped.y, Is.EqualTo(.3f).Within(.001f));
            Assert.That(ConstrainMeleeDelta(Vector3.right * .2f), Is.EqualTo(Vector3.right * .2f));
            Assert.That(ConstrainMeleeDelta(Vector3.back * 2f), Is.EqualTo(Vector3.back * 2f));

            target.transform.position = origin + Vector3.forward * .8f;
            Physics.SyncTransforms();
            Assert.That(ConstrainMeleeDelta(Vector3.forward * 10f).magnitude, Is.LessThan(.001f), "Already close: stop, without snapping backward.");
            Assert.That(ConstrainMeleeDelta(new Vector3(.2f, 0f, 10f)).magnitude, Is.LessThan(.001f), "A diagonal inward burst must not become sideways skating.");
            ctx.transform.position += Vector3.up * 4f;
            Physics.SyncTransforms();
            Assert.That(ConstrainMeleeDelta(Vector3.forward * 10f).magnitude, Is.LessThan(.001f), "Airborne Actions retain the planar limit.");
            ctx.MeleeController.InterruptMelee();
            Assert.That(ConstrainMeleeDelta(Vector3.forward * 10f), Is.EqualTo(Vector3.forward * 10f), "Interruption releases the constraint.");
        }
        target.gameObject.SetActive(false);
        MeleeClick(false);
        AssertLight();
        Assert.That(ConstrainMeleeDelta(Vector3.forward * 10f), Is.EqualTo(Vector3.forward * 10f), "No target must preserve the clip's travel.");
    }

    public IEnumerator MeleeCloseFacingDoesNotReverse()
    {
        yield return Setup();
        ConfigureMeleeApproachForTest();
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        AddMeleeStopBody(target, false);
        target.transform.position = ctx.transform.position + Vector3.forward * .85f;
        TickTargetSelection();
        MeleeClick(false);
        var state = ctx.Visual.animancer.Layers[0].CurrentState;
        state.Speed = 0;
        var updateFacing = typeof(PlayerMovementCC).GetMethod("UpdateMeleeFacing", Hidden);
        updateFacing.Invoke(ctx.movement, null);
        Quaternion heading = ctx.transform.rotation;
        target.transform.position = ctx.transform.position - Vector3.forward * .85f;
        Physics.SyncTransforms();
        updateFacing.Invoke(ctx.movement, null);
        Assert.That(Quaternion.Angle(heading, ctx.transform.rotation), Is.LessThan(.01f), "A nearby target crossing the pivot must not flip the actor.");
        target.transform.position = ctx.transform.position + Vector3.right * 4f;
        Physics.SyncTransforms();
        updateFacing.Invoke(ctx.movement, null);
        Assert.That(Vector3.Angle(ctx.transform.forward, Vector3.right), Is.LessThan(.01f), "Tracking resumes outside the close range.");
        target.gameObject.SetActive(false);
        Assert.That(ConstrainMeleeDelta(Vector3.right * 10f), Is.EqualTo(Vector3.right * 10f), "A lost target releases root motion.");
    }

    public IEnumerator MeleeRootMotionStopsDuringWholeCombo(float initialDistance)
    {
        yield return Setup();
        var combo = ConfigureMeleeApproachForTest();
        // An empty assist window must not disable native motion stopping on any Action.
        var steps = new List<SkillComboStep>(combo.ComboSteps);
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i]; step.approachMaxDistance = 0; step.approachWindowN = Vector2.zero;
            steps[i] = step;
        }
        typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, steps);
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        AddMeleeStopBody(target, false);
        target.transform.position = ctx.transform.position + Vector3.forward * initialDistance;
        TickTargetSelection();
        float minimumGap = Mathf.Min(initialDistance - .5f, 1.2f);
        float capture = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 60f;
            MeleeClick(false);
            int queued = 1, seen = 0;
            float deadline = Time.realtimeSinceStartup + 15;
            Quaternion previous = ctx.transform.rotation;
            Vector3 previousPosition = ctx.transform.position;
            while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
            {
                int index = ctx.AnimBrain.CurrentMeleeStepIndex;
                seen |= 1 << index;
                if (queued < 4 && index == queued - 1) { MeleeClick(false); queued++; }
                yield return null;
                float gap = Vector3.ProjectOnPlane(target.transform.position - ctx.transform.position, Vector3.up).magnitude - .5f;
                Assert.That(gap, Is.GreaterThanOrEqualTo(minimumGap - .005f), $"Action {index + 1}: native motion crossed the stopping boundary.");
                Assert.That(Quaternion.Angle(previous, ctx.transform.rotation), Is.LessThan(45f), $"Action {index + 1}: facing snapped.");
                if (index == 0 && initialDistance < 1.7f)
                    Assert.That(Vector3.ProjectOnPlane(ctx.transform.position - previousPosition, Vector3.up).magnitude,
                        Is.LessThan(.2f), "The point-blank first Action must not turn its blocked burst into a sideways jump.");
                previous = ctx.transform.rotation;
                previousPosition = ctx.transform.position;
            }
            Assert.That(ctx.MeleeController.IsComboActive, Is.False);
            Assert.That(seen, Is.EqualTo(15), "All four production Actions must play.");
        }
        finally { Time.captureDeltaTime = capture; }
    }
}
