using System.Collections;
using System.Collections.Generic;
using Animancer;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed partial class SkillTargetRushTests
{
    public IEnumerator RuntimeBlendHitbox(string scenario)
    {
        Floor(); var actor = Actor(scenario == "nested"); var target = Actor(true);
        target.transform.position = Vector3.forward * 8f;
        ((IdentityProbeContext)actor).SetIdentity(AITargetIdentity.Player);
        ((IdentityProbeContext)target).SetIdentity(AITargetIdentity.Enemy);
        bool multiple = scenario == "multi" || scenario == "parry-loop-multi";
        var skill = (SkillDefinition)typeof(MeleeSkillIntegrationTests).GetMethod("MakeSkill", Hidden).Invoke(rigs, new object[] { multiple });
        skill.skillClip = new ClipTransition { Clip = Clip(1f) };
        skill.castPointNormalized = scenario == "coincident" ? .1f : .05f;
        skill.baseDamage = 10f; skill.damageCoefficient = 0f;
        skill.TargetRush.enabled = true; skill.TargetRush.travelDuration = .8f;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip(.15f), FadeDuration = 0f };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip(.1f, true) };
        skill.TargetRush.hitPreBlend = true; skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .6f;
        float end = multiple || scenario == "normal" || scenario == "coincident" || scenario == "crossed" ? .2f : .8f;
        int first = skill.skillClip.Events.Add(.1f, () => { });
        skill.skillClip.Events.SetName(first, CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.HitStart));
        int last = skill.skillClip.Events.Add(end, () => { });
        skill.skillClip.Events.SetName(last, CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.HitEnd));
        if (multiple)
        {
            int second = skill.skillClip.Events.Add(.7f, () => { });
            skill.skillClip.Events.SetName(second, CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.HitStart));
            int close = skill.skillClip.Events.Add(.8f, () => { });
            skill.skillClip.Events.SetName(close, CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.HitEnd));
        }
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        typeof(PrefabHitboxSkillPayloadDef).GetField("showDamageNumbers", Hidden).SetValue(payload, false);
        var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = "Strike", Anchor = SkillHitboxLayoutData.AnchorSpace.CasterRoot };
        group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { Type = SkillHitboxLayoutData.HitBoxType.Box,
            Center = new Vector3(0f, 1f, 3f), Size = new Vector3(2f, 2f, 14f) });
        payload.ReplaceHitboxLayoutGroups(new List<SkillHitboxLayoutData.HitBoxGroupData> { group });
        if (scenario == "knockback")
        {
            target.KnockbackMotor = target.gameObject.AddComponent<CharacterKnockbackMotor>();
            var step = payload.Steps[0];
            step.GetType().GetField("overrideKnockback", Hidden).SetValue(step, true);
            step.GetType().GetField("knockbackDistance", Hidden).SetValue(step, 5f);
            step.GetType().GetField("knockbackDuration", Hidden).SetValue(step, .8f);
            step.GetType().GetField("knockbackProgressCurve", Hidden).SetValue(step, AnimationCurve.EaseInOut(0, 0, 1, 1));
        }
        Vector3 targetStart = target.transform.position;
        var user = actor.GetComponentInChildren<ProbeSkillUserBehaviour>(); var cast = Cast(actor);
        int released = 0, committed = 0, starts = 0, ends = 0, hits = 0;
        SkillAnimationPhase damagePhase = SkillAnimationPhase.Start;
        cast.CastReleased += _ => released++; cast.CastCommitted += _ => committed++;
        actor.AnimBrain.SkillTimelineEventRaised += (id, name) =>
        { if (name == CombatTimelineEventName.HitStart) starts++; if (name == CombatTimelineEventName.HitEnd) ends++; };
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var validation), Is.True, validation);
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True, "Rush admission failed after valid skill configuration.");
        target.HealthSystem.DamageTaken += (_, _) => { hits++; damagePhase = Phase(actor, result.RequestId); };
        bool acted = false, crossed = false; float hitPosition = 0f;
        float deadline = Time.realtimeSinceStartup + 8f;
        while (actor.AnimDriver.TryGetSkillAnimationPhase(result.RequestId, out var phase, out _) && Time.realtimeSinceStartup < deadline)
        {
            cast.Tick();
            if (scenario == "crossed" && !crossed && phase == SkillAnimationPhase.Loop)
            {
                crossed = true;
                typeof(CharacterAnimDriver).GetMethod("TryUpdateTargetRushHitPreblend", Hidden).Invoke(actor.AnimDriver, new object[] { result.RequestId, 1f });
            }
            if (!acted && hits > 0)
            {
                acted = true; hitPosition = actor.transform.position.z;
                Assert.That(damagePhase, Is.EqualTo(SkillAnimationPhase.Loop), "Damage must happen during blend, before arrival.");
                Assert.That(cast.HasPendingCast, Is.True, "Movement remains owned after early payload release.");
                if (scenario == "pause" || scenario == "parry-loop" || scenario == "parry-loop-multi")
                {
                    if (scenario == "pause") pauseToken = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                    else cast.SetTargetRushParrySuspended(result.RequestId, true);
                    var position = actor.transform.position;
                    for (int i = 0; i < 5; i++) { yield return null; cast.Tick(); }
                    Assert.That(actor.transform.position, Is.EqualTo(position)); Assert.That(starts, Is.EqualTo(1));
                    if (scenario == "pause") { GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken); pauseToken = 0; }
                    else
                    {
                        var runtime = actor.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                        Assert.That(((System.Collections.ICollection)typeof(SkillHitboxSequenceRuntime).GetField("_activeSteps", Hidden).GetValue(runtime)).Count, Is.Zero);
                        cast.SetTargetRushParrySuspended(result.RequestId, false);
                    }
                }
                else if (scenario == "cancel" || scenario == "disable" || scenario == "rebind")
                {
                    if (scenario == "cancel") cast.CancelPendingCast();
                    else if (scenario == "disable") actor.gameObject.SetActive(false);
                    else actor.AnimBrain.SetAnimProfileOverride(Keep(Object.Instantiate(actor.baseStats.animProfile)));
                    for (int i = 0; i < 3; i++) { yield return null; cast.Tick(); }
                    Assert.That(cast.HasPendingCast, Is.False);
                    var remaining = actor.GetComponentInChildren<SkillHitboxSequenceRuntime>(true);
                    if (scenario == "disable" && remaining != null)
                    {
                        // Disabled pooled actors can retain an inert runtime. It must
                        // never retain active colliders or resume the old request.
                        Assert.That((bool)typeof(SkillHitboxSequenceRuntime).GetField("_initialized", Hidden).GetValue(remaining), Is.False);
                        foreach (var collider in remaining.GetComponentsInChildren<Collider>(true)) Assert.That(collider.enabled, Is.False);
                        actor.gameObject.SetActive(true); yield return null; cast.Tick();
                        Assert.That((bool)typeof(SkillHitboxSequenceRuntime).GetField("_initialized", Hidden).GetValue(remaining), Is.False);
                    }
                    else Assert.That(remaining, Is.Null);
                    Assert.That(released, Is.EqualTo(1)); Assert.That(committed, Is.EqualTo(1)); Assert.That(hits, Is.EqualTo(1));
                    yield break;
                }
                else if (scenario == "parry-hit")
                {
                    Assert.That(cast.TryBeginTargetRushParryHit(result.RequestId, .9f), Is.True);
                    Assert.That(cast.HasPendingCast, Is.False, "Released travel finishes on the Parry Hit handoff.");
                    var position = actor.transform.position;
                    for (int i = 1; i <= 10; i++)
                    { actor.AnimDriver.TryAdvanceSkillImpactApproach(result.RequestId, i / 10f, out _); cast.Tick(); Evaluate(actor, 0); yield return null; }
                    Assert.That(actor.transform.position, Is.EqualTo(position));
                    actor.AnimDriver.TryEndSkillApproach(result.RequestId);
                }
            }
            yield return null;
        }
        Assert.That(acted, Is.True); Assert.That(cast.HasPendingCast, Is.False);
        Assert.That(released, Is.EqualTo(1)); Assert.That(committed, Is.EqualTo(1));
        int expected = multiple ? 2 : 1;
        Assert.That(starts, Is.EqualTo(expected)); Assert.That(ends, Is.EqualTo(expected)); Assert.That(hits, Is.EqualTo(expected));
        if (scenario != "parry-hit") Assert.That(actor.transform.position.z, Is.GreaterThan(hitPosition + .1f), "Early release must not stop the rush.");
        if (scenario == "knockback") Assert.That(target.transform.position.z - targetStart.z, Is.EqualTo(5f).Within(.03f), "Damage during blend must retain the complete authored knockback.");
    }

    public IEnumerator RuntimeBlendReleaseSettlement(bool cancel)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); skill.TargetRush.travelDuration = .8f;
        skill.TargetRush.hitPreBlend = true; skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .3f; skill.castPointNormalized = .1f;
        var cast = Cast(actor); var user = User();
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        float deadline = Time.realtimeSinceStartup + 5f;
        var payload = skill.Component<SkillArchitectureProbePayload>();
        while (payload.Executions == 0 && Time.realtimeSinceStartup < deadline) { cast.Tick(); yield return null; }
        Assert.That(payload.Executions, Is.EqualTo(1)); Assert.That(user.StoredEnergy, Is.EqualTo(75f));
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Loop));
        if (cancel) cast.CancelPendingCast();
        while (actor.AnimDriver.TryGetSkillAnimationPhase(result.RequestId, out _, out _) && Time.realtimeSinceStartup < deadline)
        { cast.Tick(); yield return null; }
        Assert.That(payload.Executions, Is.EqualTo(1)); Assert.That(user.StoredEnergy, Is.EqualTo(75f));
        Assert.That(cast.HasPendingCast, Is.False);
    }
}
