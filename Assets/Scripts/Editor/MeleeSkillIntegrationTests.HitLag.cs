#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;

public sealed partial class MeleeSkillIntegrationTests
{
    public void HitLagRequiresSuccessfulDamageOncePerActivation()
    {
        var instance = typeof(GlobalTimeScaleManager).GetField("_instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var previous = instance.GetValue(null); float originalScale = Time.timeScale;
        instance.SetValue(null, null);
        var manager = Track(new GameObject("Hit lag test time")).AddComponent<GlobalTimeScaleManager>();
        try
        {
            var caster = MakeRig(false); var target = MakeRig(true); var other = MakeRig(false);
            caster.transform.position = Vector3.up * 10000;
            target.transform.position = caster.transform.position + Vector3.right * 100;
            other.transform.position = target.transform.position + Vector3.right * 10;
            var collider = target.gameObject.AddComponent<BoxCollider>();
            var extraCollider = target.gameObject.AddComponent<SphereCollider>();
            var otherCollider = other.gameObject.AddComponent<BoxCollider>();
            var combo = MakeCombo(1, twoWindows: true);
            var payload = combo.ComboSteps[0].executionSkill.Component<PrefabHitboxSkillPayloadDef>();
            Set(payload.Steps[0], "hitLagDuration", .1f); Set(payload.Steps[0], "hitLagTimeScale", .1f);
            Set(payload.Steps[1], "hitLagDuration", .3f); Set(payload.Steps[1], "hitLagTimeScale", .02f);
            Set(payload.Steps[1], "hitLagUseCurve", true);
            Set(payload.Steps[1], "hitLagCurve", AnimationCurve.Constant(0, 1, .5f));
            var requests = (IList)typeof(GlobalTimeScaleManager).GetField("_requests", Hidden).GetValue(manager);
            caster.baseStats.animProfile.lightMeleeSkill = combo;
            for (int cast = 0; cast < 3; cast++)
            {
                manager.ForceReset(); bool enabled = cast != 1;
                foreach (var step in payload.Steps) Set(step, "hitLagEnabled", enabled);
                Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
                var runtime = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                int request = RequestId(caster.AnimBrain);
                Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
                Assert.That(requests.Count, Is.Zero, "A miss must not trigger hit lag.");
                target.HealthSystem.SetInvincible(true);
                Call(runtime, "ProcessContact", collider);
                Assert.That(requests.Count, Is.Zero, "Prevented damage must not consume hit lag.");
                target.HealthSystem.SetInvincible(false);
                Call(runtime, "ProcessContact", collider);
                Call(runtime, "ProcessContact", extraCollider);
                Call(runtime, "ProcessContact", otherCollider);
                Assert.That(requests.Count, Is.EqualTo(enabled ? 1 : 0), "Multiple targets/colliders count once per activation.");
                Assert.That(Time.timeScale, Is.EqualTo(enabled ? .1f : 1).Within(.0001f));
                manager.ForceReset();
                Call(runtime, "ProcessContact", otherCollider);
                Assert.That(requests.Count, Is.Zero, "Finishing the lag must not retrigger it during the same Hit.");
                Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitEnd);
                Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
                Call(runtime, "ProcessContact", collider);
                Assert.That(requests.Count, Is.EqualTo(enabled ? 1 : 0));
                Assert.That(Time.timeScale, Is.EqualTo(enabled ? .51f : 1).Within(.0001f), "Second Hit uses its own curve/scale.");
                caster.MeleeController.InterruptMelee();
                manager.ForceReset(); Call(runtime, "ProcessContact", collider);
                Assert.That(requests.Count, Is.Zero);
            }
        }
        finally { manager.ForceReset(); instance.SetValue(null, previous); Time.timeScale = originalScale; }
    }

    public IEnumerator HitLagKeepsCameraShakeRealTime()
    {
        var timeInstance = typeof(GlobalTimeScaleManager).GetField("_instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var previousTime = timeInstance.GetValue(null); float originalScale = Time.timeScale;
        timeInstance.SetValue(null, null);
        var time = Track(new GameObject("Hit lag real time test")).AddComponent<GlobalTimeScaleManager>();
        var manager = CinemachineImpulseManager.Instance;
        var eventsField = manager.GetType().GetField("m_ActiveEvents", Hidden);
        var previousEvents = eventsField.GetValue(manager); bool ignored = manager.IgnoreTimeScale;
        var events = new System.Collections.Generic.List<CinemachineImpulseManager.ImpulseEvent>();
        eventsField.SetValue(manager, events);
        var go = Track(new GameObject("Hit lag shake test")); go.SetActive(false);
        var camera = go.AddComponent<GameplayCameraController>();
        Set(camera, "impulseSource", go.AddComponent<CinemachineImpulseSource>());
        try
        {
            camera.AddImpulse(1, .4f, 9, CameraShakeStrengthMode.Constant, null);
            time.RequestHitLag(.8f, .01f);
            camera.AddImpulse(.5f, .4f, 11, CameraShakeStrengthMode.Curve, AnimationCurve.Linear(0, 1, 1, 0));
            Assert.That(manager.IgnoreTimeScale, Is.True);
            float started = manager.CurrentTime;
            yield return new WaitForSecondsRealtime(.05f);
            Assert.That(manager.GetImpulseAt(Vector3.zero, false, 1, out var a, out _), Is.True);
            yield return new WaitForSecondsRealtime(.05f);
            Assert.That(manager.GetImpulseAt(Vector3.zero, false, 1, out var b, out _), Is.True);
            Assert.That((a - b).sqrMagnitude, Is.GreaterThan(.0000001f), "The actual Cinemachine impulse must move during slowdown.");
            Assert.That(manager.CurrentTime - started, Is.GreaterThan(.09f));
            Assert.That(Time.timeScale, Is.EqualTo(.01f).Within(.0001f));
            yield return new WaitForSecondsRealtime(.36f);
            Assert.That(manager.GetImpulseAt(Vector3.zero, false, 1, out _, out _), Is.False, "Both shakes finish in real time while hit lag is still active.");
            Assert.That(Time.timeScale, Is.EqualTo(.01f).Within(.0001f));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(Time.timeScale, Is.EqualTo(1), "Hit lag expires in real time too.");
        }
        finally
        {
            time.ForceReset(); timeInstance.SetValue(null, previousTime); Time.timeScale = originalScale;
            eventsField.SetValue(manager, previousEvents); manager.IgnoreTimeScale = ignored;
        }
    }
}
#endif
