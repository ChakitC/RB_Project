using System.Collections;
using NUnit.Framework;
using UnityEngine;

public sealed partial class PlayerNormalAttackTestFixture
{
    SkillDefinition ConfigureMeleeApproachForTest()
    {
        var stats = Own(UnityEngine.Object.Instantiate(ctx.baseStats));
        var profile = Own(UnityEngine.Object.Instantiate(stats.animProfile));
        var combo = Own(UnityEngine.Object.Instantiate(profile.lightMeleeSkill));
        var steps = new System.Collections.Generic.List<SkillComboStep>(combo.ComboSteps);
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            step.approachMaxDistance = .6f;
            step.approachStopDistance = 1.2f;
            step.approachWindowN = new Vector2(0, 5f / 30f / step.executionSkill.skillClip.Clip.length);
            steps[i] = step;
        }
        typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, steps);
        stats.animProfile = profile;
        profile.lightMeleeSkill = combo;
        ctx.baseStats = stats;
        ctx.AnimBrain.SetAnimProfileOverride(profile);
        return combo;
    }

    // Sample the real request's playback clock before the next Animator tick. The measured
    // displacement then comes only from assistance, independently of that tick's root delta.
    float SampleAssist(float time)
    {
        ctx.Visual.animancer.Layers[0].CurrentState.NormalizedTime = time;
        Vector3 before = ctx.transform.position;
        typeof(PlayerMovementCC).GetMethod("LateUpdate", Hidden).Invoke(ctx.movement, null);
        return Vector3.Distance(before, ctx.transform.position);
    }

    public IEnumerator MeleeStepAssist()
    {
        yield return Setup();
        ConfigureMeleeApproachForTest();
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        var combo = ctx.baseStats.animProfile.lightMeleeSkill;
        // Isolate extra travel from the four very different native trajectories.
        // MeleeAssistDuringPlayback separately measures both together with the driver enabled.
        foreach (var driver in ctx.GetComponentsInChildren<RootMotionCCDriver>(true))
            typeof(RootMotionCCDriver).GetField("_movementMotor", Hidden).SetValue(driver, null);
        void PlaceTarget() => target.transform.position = ctx.transform.position + Vector3.forward * 1.75f;
        PlaceTarget();
        TickTargetSelection();
        MeleeClick(false);
        for (int index = 0; index < 4; index++)
        {
            float deadline = Time.realtimeSinceStartup + 4f;
            while (ctx.AnimBrain.CurrentMeleeStepIndex != index && Time.realtimeSinceStartup < deadline)
                yield return null;
            AssertLight();
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(index));
            var step = combo.GetMeleeStep(index);
            Assert.That(step.approachMaxDistance, Is.EqualTo(.6f).Within(.001f));
            Assert.That(step.approachWindowN.y * step.executionSkill.skillClip.Clip.length,
                Is.EqualTo(5f / 30f).Within(.001f));
            var beforeQueue = ctx.transform.position;
            if (index < 3) MeleeClick(false);
            Assert.That(ctx.transform.position, Is.EqualTo(beforeQueue), "Buffering must not move the actor.");
            Assert.That(SampleAssist(step.approachWindowN.y), Is.InRange(.01f, .601f), $"Action {index + 1}");
            Assert.That(SampleAssist(step.approachWindowN.y), Is.LessThan(.001f), "One budget per request.");
            PlaceTarget(); // A new gap exists before the buffered Action is admitted.
        }
        yield return WaitForComboEnd();
    }

    public IEnumerator MeleeAssistDuringPlayback()
    {
        yield return Setup();
        ConfigureMeleeApproachForTest();
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        var origin = ctx.transform.position;
        float capture = Time.captureDeltaTime;
        float baseline = 0f;
        try
        {
            Time.captureDeltaTime = 1f / 60f;
            for (int pass = 0; pass < 2; pass++)
            {
                ctx.transform.SetPositionAndRotation(origin, Quaternion.identity);
                float range = pass == 0 ? 15f : 1.2f + Mathf.Max(0f, baseline) + .35f;
                target.transform.position = origin + Vector3.forward * range;
                TickTargetSelection();
                MeleeClick(false);
                AssertLight();
                for (int frame = 0; frame < 12; frame++) yield return null;
                float travel = ctx.transform.position.z - origin.z;
                if (pass == 0) baseline = travel;
                else Assert.That(travel - baseline, Is.InRange(.08f, .605f),
                    $"Unassisted travel={baseline}, assisted={travel}, target at {range} m.");
                yield return WaitForComboEnd();
                yield return new WaitForSeconds(.4f);
            }
        }
        finally { Time.captureDeltaTime = capture; }
    }

    public IEnumerator MeleeAssistLimits(string scenario)
    {
        yield return Setup();
        ConfigureMeleeApproachForTest();
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        var origin = ctx.transform.position;
        var step = ctx.baseStats.animProfile.lightMeleeSkill.GetMeleeStep(0);
        // A real target body means the gap is measured to its surface, not its pivot.
        var body = target.gameObject.AddComponent<CapsuleCollider>();
        body.radius = .5f;
        body.height = 2f;
        body.center = Vector3.up;
        target.ColliderRefs = target.gameObject.AddComponent<CharacterColliderRefs>();
        target.ColliderRefs.CharacterPositionCollider = body;
        float range = scenario == "Far" ? 8f : scenario == "Close" ? 1.6f : 2.22f;
        target.transform.position = origin + Vector3.forward * range;
        TickTargetSelection();
        MeleeClick(false);
        AssertLight();
        if (scenario == "Lost") { target.gameObject.SetActive(false); CreateOtherTargetAtReticle(); }
        if (scenario == "Interrupt") ctx.MeleeController.InterruptMelee();
        if (scenario == "Retreat") target.transform.position += Vector3.forward * 5f;
        if (scenario == "Wall") CollisionBox("Wall in assist path", ctx.cc.bounds.center +
            Vector3.forward * (ctx.cc.radius + .14f), new Vector3(3, 4, .1f));
        Physics.SyncTransforms();
        float moved;
        if (scenario == "Interrupt")
        {
            typeof(PlayerMovementCC).GetMethod("LateUpdate", Hidden).Invoke(ctx.movement, null);
            moved = Vector3.Distance(origin, ctx.transform.position);
        }
        else moved = SampleAssist(step.approachWindowN.y);
        if (scenario == "Retreat") Assert.That(moved, Is.InRange(.02f, .521f));
        else if (scenario == "Wall") Assert.That(moved, Is.LessThan(.2f));
        else Assert.That(moved, Is.LessThan(.001f));
    }

    public IEnumerator MeleeVfxFollowsAssistOnSpawnFrame()
    {
        yield return Setup();
        var combo = ConfigureMeleeApproachForTest();
        var steps = new System.Collections.Generic.List<SkillComboStep>(combo.ComboSteps);
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i]; step.approachMaxDistance = 5f; steps[i] = step;
        }
        typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, steps);
        ctx.movement.enabled = true;
        var target = CreateMeleeFacingTarget();
        AddMeleeStopBody(target, false);
        var origin = ctx.transform.position;
        var anchorField = typeof(AnimationVfxFollowAnchor).GetField("anchor", Hidden);
        var positionField = typeof(AnimationVfxFollowAnchor).GetField("localPosition", Hidden);
        var budgetField = typeof(PlayerMovementCC).GetField("approachBudget", Hidden);
        var requestField = typeof(PlayerMovementCC).GetField("approachRequest", Hidden);
        float capture = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 60f;
            // The second pass exercises pooled followers re-enabled during a new marker.
            for (int pass = 0; pass < 2; pass++)
            {
                ctx.transform.SetPositionAndRotation(origin, Quaternion.identity);
                target.transform.position = origin + Vector3.forward * 6f;
                TickTargetSelection();
                MeleeClick(false);
                int queued = 1, seen = 0, samples = 0, assistedSamples = 0;
                float deadline = Time.realtimeSinceStartup + 15;
                while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
                {
                    int index = ctx.AnimBrain.CurrentMeleeStepIndex;
                    seen |= 1 << index;
                    if (queued < 4 && index == queued - 1) { MeleeClick(false); queued++; }
                    int request = (int)requestField.GetValue(ctx.movement);
                    float budget = (float)budgetField.GetValue(ctx.movement);
                    yield return new WaitForEndOfFrame();
                    bool assisted = request != 0 && (int)requestField.GetValue(ctx.movement) == request &&
                        budget - (float)budgetField.GetValue(ctx.movement) > .00001f;
                    foreach (var follower in UnityEngine.Object.FindObjectsByType<AnimationVfxFollowAnchor>(FindObjectsSortMode.None))
                    {
                        if (!follower.isActiveAndEnabled) continue;
                        var anchor = (Transform)anchorField.GetValue(follower);
                        if (!anchor || !anchor.IsChildOf(ctx.transform)) continue;
                        Vector3 expected = anchor.position + anchor.rotation * (Vector3)positionField.GetValue(follower);
                        Assert.That(Vector3.Distance(follower.transform.position, expected), Is.LessThan(.0001f),
                            $"Action {index + 1}, pass {pass}: VFX must match the final anchor pose, including the spawn frame.");
                        samples++;
                        if (assisted) assistedSamples++;
                    }
                }
                Assert.That(ctx.MeleeController.IsComboActive, Is.False);
                Assert.That(seen, Is.EqualTo(15));
                Assert.That(samples, Is.GreaterThan(0));
                Assert.That(assistedSamples, Is.GreaterThan(0), "This regression must actually move the player with Assist while VFX is active.");
                yield return new WaitForSeconds(.4f);
            }
        }
        finally { Time.captureDeltaTime = capture; }
    }
}
