using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

// Typed gameplay fixture invoked by the dedicated PlayMode test assembly.
public sealed class PerfectDodgeTestFixture
{
    readonly List<Object> owned = new();
    readonly List<PassiveEventContext> perfectDodges = new();
    PlayerContext ctx;
    DashSetting settings;
    GameObject attacker;
    TimeSlowManager oldSlow;
    GlobalTimeScaleManager oldTime;
    VfxSpawner oldSpawner;
    AudioService oldAudio;
    float oldScale;
    float oldMaximumDeltaTime;
    T Own<T>(T value) where T : Object { owned.Add(value); return value; }

    public IEnumerator Setup(bool nested)
    {
        oldScale = Time.timeScale;
        oldMaximumDeltaTime = Time.maximumDeltaTime;
        // Editor asset/GC stalls must not jump a timed hit past the i-frame window.
        Time.maximumDeltaTime = 1f / 30f;
        Time.timeScale = 1f;
        oldSlow = Object.FindAnyObjectByType<TimeSlowManager>();
        oldTime = Object.FindAnyObjectByType<GlobalTimeScaleManager>();
        oldSpawner = Object.FindAnyObjectByType<VfxSpawner>();
        oldAudio = Object.FindAnyObjectByType<AudioService>();
        var root = Own(new GameObject("Perfect Dodge test actor"));
        root.SetActive(false);
        root.transform.position = new Vector3(4000, 1000, 4000);
        ctx = root.AddComponent<PlayerContext>();
        ctx.baseStats = Own(ScriptableObject.CreateInstance<CharacterStats>());
        ctx.baseStats.maxHP = 100;
        ctx.baseStats.maxStamina = 100;
        ctx.stateHub = root.AddComponent<StateHub>();
        ctx.CombatEventBus = root.AddComponent<CombatEventBus>();
        ctx.HealthSystem = root.AddComponent<HealthSystem>();
        ctx.HealthSystem.CTX = ctx;
        ctx.HealthSystem.maximumHealth = ctx.HealthSystem.currentHealth = 100;
        ctx.rb = root.AddComponent<Rigidbody>();
        ctx.rb.isKinematic = true;
        var body = root;
        if (nested)
        {
            body = new GameObject("Nested dash peers");
            body.transform.SetParent(root.transform, false);
        }
        ctx.cc = body.AddComponent<CharacterController>();
        ctx.cc.center = Vector3.up;
        ctx.cc.height = 2f;
        ctx.cc.radius = 0.3f;
        ctx.StaminaSystem = body.AddComponent<StaminaSystem>();
        ctx.DashSystem = body.AddComponent<DashSystem>();
        settings = Own(ScriptableObject.CreateInstance<DashSetting>());
        settings.dashCost = 0;
        settings.dashDistance = 0.1f;
        settings.dashDuration = 0.5f;
        settings.dashInvincibleTime = 0.4f;
        settings.perfectDodgeWindow = 0.15f; // Existing serialized value must not shorten eligibility.
        settings.obstacleMask = 0;
        settings.playsPerfectDodgeFeedback = false;
        typeof(DashSystem).GetField("dashSetting", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(ctx.DashSystem, settings);
        attacker = Own(new GameObject("Perfect Dodge test attack"));
        ctx.CombatEventBus.EventPublished += evt =>
        {
            if (evt.Type == PassiveEventType.PerfectDodge) perfectDodges.Add(evt);
        };
        root.SetActive(true);
        if (ctx.VerticalMotor != null) ctx.VerticalMotor.enabled = false;
        yield return null;
        ctx.moveInput = Vector2.up;
    }

    DamageResult Hit(string id)
    {
        var damage = new DamageContext(10f, attacker, "perfect-dodge-test", id,
            CombatEventBus.NextChainId(), 0, PassiveEventOrigin.External);
        return ctx.HealthSystem.TakeDamage(in damage);
    }

    IEnumerator WaitForIFrameEnd()
    {
        float deadline = Time.realtimeSinceStartup + 3f;
        while (ctx.HealthSystem.IsInvincible && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(ctx.HealthSystem.IsInvincible, Is.False, "Dash i-frames must expire.");
    }

    public IEnumerator LateHit(bool nested)
    {
        yield return Setup(nested);
        Assert.That(ctx.DashSystem.TryDash(), Is.True);
        float dashStartedAt = Time.time;
        yield return new WaitForSeconds(0.25f);
        Assert.That(Time.time - dashStartedAt, Is.InRange(.15f, settings.dashInvincibleTime),
            "The delayed attack must actually execute inside the late i-frame interval.");
        Assert.That(Hit("late").WasPrevented, Is.True);
        Assert.That(ctx.HealthSystem.currentHealth, Is.EqualTo(100f));
        Assert.That(perfectDodges.Count, Is.EqualTo(1), "A first hit after 0.15s must still trigger Perfect Dodge.");
        Assert.That(perfectDodges[0].Metadata.DashExecutionId, Is.EqualTo(ctx.DashSystem.ExecutionId));
        Hit("late");
        Assert.That(perfectDodges.Count, Is.EqualTo(1), "One attack must not publish twice.");
        Hit("second-attack");
        Assert.That(perfectDodges.Count, Is.EqualTo(2));
        yield return WaitForIFrameEnd();
        Assert.That(ctx.DashSystem.IsPerfectDodgeWindowActive, Is.False);
        Assert.That(Hit("expired").AppliedDamage, Is.EqualTo(10f));
        Assert.That(perfectDodges.Count, Is.EqualTo(2));
    }

    public IEnumerator IFramesOutlastMovement(bool restart)
    {
        yield return Setup(false);
        settings.dashDuration = 0.1f;
        Assert.That(ctx.DashSystem.TryDash(), Is.True);
        yield return new WaitForSeconds(0.2f);
        Assert.That(ctx.DashSystem.IsDashing, Is.False);
        Assert.That(Hit("tail").WasPrevented, Is.True);
        Assert.That(perfectDodges.Count, Is.EqualTo(1));
        if (restart)
        {
            ulong firstExecution = ctx.DashSystem.ExecutionId;
            Assert.That(ctx.DashSystem.TryDash(), Is.True);
            yield return new WaitForSeconds(0.25f);
            Assert.That(Hit("tail").WasPrevented, Is.True,
                "The old timer must not release the new dash token.");
            Assert.That(perfectDodges.Count, Is.EqualTo(2));
            Assert.That(perfectDodges[1].Metadata.DashExecutionId, Is.Not.EqualTo(firstExecution));
        }
        yield return WaitForIFrameEnd();
        Assert.That(Hit("expired").AppliedDamage, Is.EqualTo(10f));
    }

    public IEnumerator EndEligibility(string reason)
    {
        yield return Setup(false);
        if (reason == "zero") settings.dashInvincibleTime = 0;
        Assert.That(ctx.DashSystem.TryDash(), Is.True);
        if (reason != "zero") yield return new WaitForSeconds(0.2f);
        if (reason == "cancel") ctx.DashSystem.CancelDash();
        if (reason == "disable") ctx.DashSystem.enabled = false;
        if (reason == "other-token")
        {
            yield return WaitForIFrameEnd();
            int token = ctx.HealthSystem.AcquireInvincibilityToken();
            Assert.That(Hit("other").WasPrevented, Is.True);
            ctx.HealthSystem.ReleaseInvincibilityToken(token);
        }
        Assert.That(ctx.DashSystem.IsPerfectDodgeWindowActive, Is.False);
        Assert.That(Hit("after").AppliedDamage, Is.EqualTo(10f));
        Assert.That(perfectDodges.Count, Is.Zero);
    }

    public IEnumerator LateThreatScan()
    {
        yield return Setup(false);
        settings.perfectDodgeThreatLayers = 1 << 31;
        Assert.That(ctx.DashSystem.TryDash(), Is.True);
        yield return new WaitForSeconds(0.25f);
        Assert.That(perfectDodges.Count, Is.Zero);
        attacker.layer = 31;
        attacker.transform.position = ctx.cc.transform.TransformPoint(ctx.cc.center);
        var hitbox = attacker.AddComponent<BoxCollider>();
        hitbox.isTrigger = true;
        hitbox.size = Vector3.one * 0.2f;
        Physics.SyncTransforms();
        yield return null;
        yield return null;
        Assert.That(perfectDodges.Count, Is.EqualTo(1), "Late threat scans must use the same full i-frame window.");
        yield return WaitForIFrameEnd();
        Assert.That(perfectDodges.Count, Is.EqualTo(1));
    }

    public IEnumerator SuccessFeedback(bool feedbackEnabled)
    {
        yield return Setup(false);
        var production = UnityEditor.AssetDatabase.LoadAssetAtPath<DashSetting>("Assets/Data/Combat/DashSetting_Player.asset");
        Assert.That(production.perfectDodgeBurstPrefab, Is.Not.Null);
        Assert.That(production.perfectDashCue.HasAnyClip, Is.True);
        settings.playsPerfectDodgeFeedback = feedbackEnabled;
        settings.playsPerfectDodgeFullscreenEffect = false;
        settings.perfectDodgeBurstPrefab = production.perfectDodgeBurstPrefab;
        settings.perfectDashCue = production.perfectDashCue;
        settings.perfectDashSlowScale = production.perfectDashSlowScale;
        settings.perfectDashSlowDuration = production.perfectDashSlowDuration;
        settings.perfectDashSlowShape = production.perfectDashSlowShape;
        settings.worldSlowVisual = production.worldSlowVisual;
        var post = Own(new GameObject("Perfect Dodge post FX test")).AddComponent<WorldSlowPostFx>();
        int fullscreenCalls = 0;
        ctx.DashSystem.PerfectDodgeHandler = (_, _, _) => { fullscreenCalls++; return true; };
        var clip = settings.perfectDashCue.variations[0].clip;
        int Bursts() => Object.FindObjectsByType<PooledVfxHandle>(FindObjectsSortMode.None)
            .Count(v => v.SourcePrefab == settings.perfectDodgeBurstPrefab && v.gameObject.activeInHierarchy);
        int Voices() => Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
            .Count(source => source.clip == clip && source.isPlaying);

        Assert.That(ctx.DashSystem.TryDash(), Is.True);
        yield return new WaitForSeconds(.2f);
        Assert.That(Bursts(), Is.Zero, "Ordinary dash must not play success feedback.");
        Assert.That(Voices(), Is.Zero);
        Assert.That(Hit("feedback-first").WasPrevented, Is.True);
        yield return null;
        yield return null;
        Assert.That(Bursts(), Is.EqualTo(feedbackEnabled ? 1 : 0));
        Assert.That(Voices(), Is.EqualTo(feedbackEnabled ? 1 : 0));
        if (feedbackEnabled)
        {
            var burst = Object.FindObjectsByType<PooledVfxHandle>(FindObjectsSortMode.None)
                .Single(v => v.SourcePrefab == settings.perfectDodgeBurstPrefab && v.gameObject.activeInHierarchy);
            Assert.That(burst.transform.parent, Is.EqualTo(ctx.transform));
            Assert.That(burst.ParticleSystems.Sum(p => p.particleCount), Is.GreaterThan(0));
            Assert.That(TimeSlowManager.Instance.WorldTimeScale, Is.LessThan(.5f));
            Assert.That(post.GetComponent<UnityEngine.Rendering.Volume>().weight, Is.GreaterThan(0f));
        }
        else
        {
            Assert.That(TimeSlowManager.Instance.WorldTimeScale, Is.EqualTo(1f));
            Assert.That(post.GetComponent<UnityEngine.Rendering.Volume>().weight, Is.Zero);
        }
        Hit("feedback-first");
        Hit("feedback-second");
        Assert.That(Bursts(), Is.EqualTo(feedbackEnabled ? 1 : 0), "Success feedback is once per dash, including distinct attacks.");
        Assert.That(Voices(), Is.EqualTo(feedbackEnabled ? 1 : 0));
        Assert.That(fullscreenCalls, Is.Zero, "The compact style must not also play screen wind.");
        if (feedbackEnabled)
        {
            float initialSpeed = TimeSlowManager.Instance.WorldTimeScale;
            yield return new WaitForSecondsRealtime(settings.perfectDashSlowDuration * .45f);
            Assert.That(TimeSlowManager.Instance.WorldTimeScale, Is.GreaterThan(initialSpeed + .05f),
                "World speed must recover gradually while the success effect is still active.");
            Assert.That(TimeSlowManager.Instance.WorldTimeScale, Is.LessThan(.95f));
            Assert.That(post.GetComponent<UnityEngine.Rendering.Volume>().weight, Is.InRange(.01f, .99f));
            var burst = Object.FindObjectsByType<PooledVfxHandle>(FindObjectsSortMode.None)
                .Single(v => v.SourcePrefab == settings.perfectDodgeBurstPrefab && v.gameObject.activeInHierarchy);
            Assert.That(burst.ParticleSystems.Sum(p => p.particleCount), Is.GreaterThan(0),
                "Visible particles must last into the slow recovery, not only its first flash.");
        }
        yield return new WaitForSeconds(Mathf.Max(1.5f, settings.perfectDashSlowDuration + .5f));
        Assert.That(Bursts(), Is.Zero, "The pooled burst must finish independently of world slow.");
        Assert.That(Voices(), Is.Zero);
        Assert.That(TimeSlowManager.Instance.WorldTimeScale, Is.EqualTo(1f));
        Assert.That(post.GetComponent<UnityEngine.Rendering.Volume>().weight, Is.Zero);
    }

    public IEnumerator LegacyFullscreenFeedback()
    {
        yield return Setup(false);
        settings.playsPerfectDodgeFeedback = true;
        settings.perfectDashSlowDuration = 0f;
        int calls = 0;
        ctx.DashSystem.PerfectDodgeHandler = (_, _, _) => { calls++; return true; };
        Assert.That(settings.playsPerfectDodgeFullscreenEffect, Is.True);
        Assert.That(ctx.DashSystem.TryDash(), Is.True);
        Hit("legacy");
        Assert.That(calls, Is.EqualTo(1), "Existing settings must retain the custom fullscreen handler.");
    }

    public void TearDown()
    {
        if (ctx != null) Object.DestroyImmediate(ctx.gameObject);
        for (int i = owned.Count - 1; i >= 0; i--)
            if (owned[i]) Object.DestroyImmediate(owned[i]);
        owned.Clear();
        if (!oldSpawner)
        {
            var spawner = Object.FindAnyObjectByType<VfxSpawner>();
            if (spawner) Object.DestroyImmediate(spawner.gameObject);
        }
        if (!oldAudio)
        {
            var audio = Object.FindAnyObjectByType<AudioService>();
            if (audio) Object.DestroyImmediate(audio.gameObject);
        }
        if (!oldSlow)
        {
            var slow = Object.FindAnyObjectByType<TimeSlowManager>();
            if (slow) Object.DestroyImmediate(slow.gameObject);
        }
        if (!oldTime)
        {
            var time = Object.FindAnyObjectByType<GlobalTimeScaleManager>();
            if (time) Object.DestroyImmediate(time.gameObject);
        }
        Time.timeScale = oldScale;
        Time.maximumDeltaTime = oldMaximumDeltaTime;
    }
}
