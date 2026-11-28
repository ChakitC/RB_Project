#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed partial class MeleeSkillIntegrationTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> objects = new();

    // Runs the same assertions without the Test Runner's scene save/switch prompt.
    public static string RunSmokeChecks()
    {
        var results = new List<string>();
        foreach (var method in typeof(MeleeSkillIntegrationTests).GetMethods())
        {
            var cases = method.GetCustomAttributes<TestCaseAttribute>();
            foreach (var testCase in cases) Run(method, testCase.Arguments);
            if (method.GetCustomAttribute<TestAttribute>() != null) Run(method, Array.Empty<object>());
        }
        string report = string.Join("\n", results);
        System.IO.File.WriteAllText("../BuildArtifacts/melee-skill-smoke.txt", report);
        return report;

        void Run(MethodInfo method, object[] arguments)
        {
            var fixture = new MeleeSkillIntegrationTests();
            string name = method.Name + "(" + string.Join(",", arguments) + ")";
            try { method.Invoke(fixture, arguments); results.Add("PASS " + name); }
            catch (Exception ex) { results.Add("FAIL " + name + ": " + (ex.InnerException ?? ex)); }
            finally { fixture.Cleanup(); }
        }
    }

    [TearDown]
    public void Cleanup()
    {
        for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
        objects.Clear();
    }

    [Test]
    public void ComboSkillParryBindsHitboxesAndInterruptClearsTheCombo()
    {
        var context = MakeRig(false);
        context.SetIdentity(AITargetIdentity.Enemy);
        var target = Track(new GameObject("Locked Parry recipient")).AddComponent<PlayerContext>();
        context.AITargetSensor = context.gameObject.AddComponent<AITargetSensor>();
        context.AITargetSensor.enabled = false;
        Set(context.AITargetSensor, "snapshot", new AITargetSnapshot(new AITargetHandle(target), default, default,
            target.transform.position, Vector3.zero, 0f, 1f, 1f, true, true, AITargetSelectionReason.None));
        ActiveSkillCastInfo started = default;
        context.SkillManager.CastStarted += info => started = info;
        var combo = MakeCombo(2);
        var skill = combo.ComboSteps[0].executionSkill;
        var profile = new SkillDefensiveParrySettings();
        profile.windowStartNormalized = 0f; profile.windowEndNormalized = .95f;
        skill.defensiveParry = profile;
        context.baseStats.animProfile.lightMeleeSkill = combo;
        var block = context.gameObject.AddComponent<DefensiveParryAttack>();
        Call(block, "Awake"); Call(block, "OnEnable"); context.ResolveReferences();
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        Assert.IsTrue(started.PrimaryTarget.TryResolveLiveContext(out var lockedTarget));
        Assert.AreSame(target, lockedTarget);
        Set(context.AITargetSensor, "snapshot", AITargetSnapshot.Empty);
        Assert.IsTrue(started.PrimaryTarget.TryResolveLiveContext(out lockedTarget));
        Assert.AreSame(target, lockedTarget, "Sensor changes cannot redirect the cast.");
        context.GetComponent<AnimancerComponent>().Evaluate(.1f);
        Assert.That(block.skill, Is.SameAs(skill));
        Assert.That(block.WindowOpen, Is.True);
        var runtime = context.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        Assert.That(runtime, Is.Not.Null);
        Assert.That(typeof(SkillHitboxSequenceRuntime).GetField("_defensiveParry", Hidden).GetValue(runtime), Is.SameAs(block));
        context.MeleeController.PressMelee(MeleeType.Light);
        Call(block, "StopOwnedSkill");
        Assert.That(context.MeleeController.IsComboActive, Is.False);
        Assert.That(context.stateHub.WeaponSM.CurrentId, Is.EqualTo(WeaponStateId.Ready));
        Assert.That(block.WindowOpen, Is.False);
        // A new request without a profile must not inherit the previous window.
        skill.defensiveParry = null;
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        context.GetComponent<AnimancerComponent>().Evaluate(.1f);
        Assert.That(block.WindowOpen, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ContactMeleeInterceptsAtCloseRangeWithoutTimedApproach(bool overlap)
    {
        var caster = MakeRig(false); var combo = MakeCombo(1, twoWindows: overlap);
        var skill = combo.ComboSteps[0].executionSkill;
        skill.defensiveParry = new SkillDefensiveParrySettings { windowEndNormalized = .95f };
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        if (overlap)
        {
            skill.defensiveParry.hitboxSteps = new[] { 0 };
            Set(payload, "endEventSteps", new List<int> { 1, 0 });
        }
        payload.HitboxLayout.Groups[0].Shapes[0].Size = Vector3.one * 2f;
        caster.transform.position = new Vector3(0, 0, 2f);
        caster.transform.rotation = Quaternion.LookRotation(Vector3.back);
        caster.baseStats.animProfile.lightMeleeSkill = combo;
        var attack = caster.gameObject.AddComponent<DefensiveParryAttack>();
        Call(attack, "Awake"); Call(attack, "OnEnable"); caster.ResolveReferences();

        var receiver = MakeRig(false);
        var settings = Track(ScriptableObject.CreateInstance<DefensiveParryActorProfile>());
        receiver.baseStats.animProfile.parry.beginClip = MakeClip();
        receiver.baseStats.animProfile.parry.impactClip = MakeClip();
        settings.hitLagDuration = 0; settings.cameraEnabled = false;
        receiver.baseStats.defensiveParry = settings;
        var guard = receiver.gameObject.AddComponent<DefensiveParryController>(); Call(guard, "Awake");
        var player = Track(new GameObject("Protected Player")).AddComponent<PlayerContext>();
        player.HealthSystem = player.gameObject.AddComponent<HealthSystem>();
        player.HealthSystem.CTX = player;
        player.HealthSystem.maximumHealth = player.HealthSystem.currentHealth = 100;
        player.transform.position = Vector3.back * 2;

        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        caster.GetComponent<AnimancerComponent>().Evaluate(.1f);
        caster.GetComponent<AnimancerComponent>().Evaluate(.01f); // Dispatch the evaluated HitStart event.
        Assert.That(attack.CanApproachGuard(player, guard), Is.True);
        Assert.That(attack.IsTimedApproach, Is.False);
        // The same close attack must not bypass timed movement planning when opted in.
        skill.defensiveParry.mode = DefensiveParryMode.TimedApproach;
        Assert.That(attack.CanApproachGuard(player, guard), Is.False);
        skill.defensiveParry.mode = DefensiveParryMode.Contact;

        // Stage an accepted guard reservation, then exercise actual runtime interception.
        int request = attack.RequestId;
        var runtime = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        if (overlap)
        {
            Assert.That(skill.defensiveParry.AllowsStep(0, 1), Is.False);
            Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
        }
        Set(attack, "acceptedWindow", 0); Set(attack, "defender", guard); Set(attack, "protectedPlayer", player);
        Set(guard, "attack", attack); Set(guard, "player", player); Set(guard, "request", request);
        Set(guard, "life", receiver.LifeGeneration); Set(guard, "playerLife", player.LifeGeneration);
        Set(guard, "sessionDefinition", receiver.baseStats); Set(guard, "active", true); Set(guard, "arrived", true);
        // Arrival initializes the contact plane in production; reproduce it for this staged reservation.
        Call(guard, "ResolveActiveGuardOffset");
        Assert.That(receiver.AnimDriver.TryBeginParry(request), Is.True);
        Assert.That(guard.IsReadyFor(attack, request), Is.True);
        Vector3 lunge = Vector3.back * 3f;
        Assert.That(attack.ConstrainContactRootMotion(caster.transform.position, lunge).z,
            Is.EqualTo(-.55f).Within(.001f), "Ready Contact guard must stop the root before it passes the guard.");
        Set(guard, "arrived", false);
        Assert.That(attack.ConstrainContactRootMotion(caster.transform.position, lunge), Is.EqualTo(lunge),
            "A pending warp cannot hold the attacker.");
        Set(guard, "arrived", true);
        skill.defensiveParry.mode = DefensiveParryMode.TimedApproach;
        Assert.That(attack.ConstrainContactRootMotion(caster.transform.position, lunge), Is.EqualTo(lunge));
        skill.defensiveParry.mode = DefensiveParryMode.Contact;
        Physics.SyncTransforms();
        Assert.That(attack.WindowOpen, Is.True, "Contact window remains open before interception.");
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(overlap ? 1 : 0));
        Assert.That(runtime.TryGetActiveBounds(out _), Is.True);
        Assert.That(Vector3.Dot(caster.transform.forward, guard.transform.forward), Is.LessThan(-.25f));
        Assert.That(attack.TryIntercept(runtime), Is.True, attack.LastProbe);
        Assert.That(attack.SuccessCount, Is.EqualTo(1));
        Assert.That(caster.MeleeController.IsComboActive, Is.False);
        Assert.That(player.HealthSystem.currentHealth, Is.EqualTo(100));
        Assert.That(attack.TryIntercept(runtime), Is.False, "A consumed contact cannot resolve twice.");
        Assert.That(attack.ConstrainContactRootMotion(caster.transform.position, lunge), Is.EqualTo(lunge),
            "Resolving the guard must release its root motion constraint.");
    }

    [Test]
    public void ComboSkillUsesStableIdsAndRejectsNestedCombos()
    {
        var combo = MakeCombo(2);
        Assert.That(combo.ValidateMelee(out _), Is.True);
        var first = combo.ComboSteps[0]; var second = combo.ComboSteps[1];
        Set(combo, "comboSteps", new List<SkillComboStep> { second, first });
        Assert.That(combo.TryGetComboStep(first.EntryId, out var selected, out int index), Is.True);
        Assert.That(index, Is.EqualTo(1)); Assert.That(selected.executionSkill, Is.SameAs(first.executionSkill));
        combo.SetComboChainWindow(first.EntryId, new Vector2(.2f, .4f));
        Assert.That(combo.ComboSteps[0].chainWindowN, Is.EqualTo(second.chainWindowN));
        Assert.That(combo.ComboSteps[1].chainWindowN, Is.EqualTo(new Vector2(.2f, .4f)));
        Set(combo, "comboSteps", new List<SkillComboStep> { new SkillComboStep(combo, "nested", Vector2.zero, false) });
        Assert.That(combo.ValidateMelee(out _), Is.False);
    }

    [Test]
    public void ContinuingParrySuppressesOnlyTheOwnedStepAndComboCanAdvance()
    {
        var context = MakeRig(false); var combo = MakeCombo(2);
        var first = combo.ComboSteps[0].executionSkill;
        var profile = new SkillDefensiveParrySettings();
        profile.windows = new[] { new DefensiveParryWindow { startNormalized = 0f, endNormalized = .95f,
            hitboxSteps = new[] { 0 }, onSuccess = DefensiveParryOutcome.ContinueSkill } };
        first.defensiveParry = profile; context.baseStats.animProfile.lightMeleeSkill = combo;
        var block = context.gameObject.AddComponent<DefensiveParryAttack>();
        Call(block, "Awake"); Call(block, "OnEnable"); context.ResolveReferences();
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var animancer = context.GetComponent<AnimancerComponent>(); animancer.Evaluate(.1f);
        int request = block.RequestId;
        Set(block, "acceptedWindow", 0); Call(block, "SuppressAcceptedWindow");
        Assert.That(context.MeleeController.IsComboActive, Is.True);
        Assert.That(block.OwnsCurrentSkill, Is.True);
        Assert.That(block.WindowOpen, Is.False);
        context.MeleeController.PressMelee(MeleeType.Light);
        animancer.Evaluate(.4f); animancer.Evaluate(.01f);
        Assert.That(context.AnimBrain.CurrentMeleeStepIndex, Is.Zero);
        animancer.Evaluate(.6f); animancer.Evaluate(.01f);
        Assert.That(context.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(1));
        Assert.That(context.MeleeController.IsComboActive, Is.True);
        Assert.That(block.Matches(request), Is.False, "Old Parry requests must not affect the new combo step.");
    }

    [Test]
    public void BasicMeleeNeverTouchesEnergyOrSharedCharges()
    {
        var skill = MakeSkill();
        skill.baseManaCost = 500;
        skill.baseMaxCharges = 5;
        skill.baseCooldown = 20;
        var user = Track(new GameObject("user")).AddComponent<ProbeSkillUserBehaviour>();
        var pool = new SkillChargeState();
        pool.Refresh(1, Time.time);
        pool.TryReserve(1001, Time.time);
        var instance = new SkillInstance { def = skill };
        instance.BindCharges(pool);
        Assert.That(instance.TryReserveCast(user, SkillCastCostPolicy.Normal, true, out var reservation,
            SkillExecutionKind.BasicMelee), Is.True);
        Assert.That(pool.AvailableCharges, Is.Zero, "A basic attack must not resize/refresh the shared pool.");
        reservation.Commit();
        Assert.That(pool.AvailableCharges, Is.Zero);
        Assert.That(pool.RechargingCount, Is.Zero);
        Assert.That(pool.ReleaseReservation(1001), Is.True, "It must not consume another cast's reservation.");
        Assert.That(user.currentEnagy, Is.EqualTo(100));
    }

    [Test]
    public void MeleeTagAloneDoesNotMakeAnActiveSkillFree()
    {
        var skill = MakeSkill();
        skill.tags = SkillTag.Melee;
        skill.baseManaCost = 500;
        var user = Track(new GameObject("user")).AddComponent<ProbeSkillUserBehaviour>();
        Assert.That(new SkillInstance { def = skill }.TryReserveCast(user, SkillCastCostPolicy.Normal, true, out _), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PlayerPressAdvancesComboAndReusesHost(bool nestedModules)
    {
        var context = MakeRig(nestedModules);
        var melee = context.MeleeController;
        var combo = MakeCombo(2);
        context.baseStats.animProfile.lightMeleeSkill = combo;
        context.stateHub.RequestMeleePress(MeleeType.Light);
        Assert.That(melee.IsComboActive, Is.True);
        Assert.That(context.AnimBrain.IsMeleePlaybackActive, Is.True);
        Assert.That(context.AnimBrain.IsSkillPlaybackActive, Is.False);
        Assert.That(context.stateHub.CanUseSkill(), Is.False);
        var firstRuntime = melee.GetComponentInChildren<SkillHitboxSequenceRuntime>(true);
        Assert.That(firstRuntime, Is.Not.Null);
        int first = RequestId(context.AnimBrain);
        context.stateHub.RequestMeleePress(MeleeType.Light);
        Call(context.AnimBrain, "RaiseMeleeChainWindow", first, true);
        Assert.That(context.AnimBrain.CurrentMeleeStepIndex, Is.Zero, "Chain windows must not cut playback short.");
        Assert.That(RequestId(context.AnimBrain), Is.EqualTo(first));
        var animancer = context.GetComponent<AnimancerComponent>();
        // Evaluate the new graph before crossing its end time so events have a prior sample.
        animancer.Evaluate(.01f); animancer.Evaluate(.01f);
        animancer.Evaluate(1f); animancer.Evaluate(.01f);
        Assert.That(context.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(1));
        Assert.That(RequestId(context.AnimBrain), Is.Not.EqualTo(first));
        Assert.That(melee.GetComponentsInChildren<SkillHitboxSequenceRuntime>(true).Length, Is.EqualTo(2));
        Assert.That(melee.GetComponentInChildren<SkillHitboxSequenceRuntime>(true), Is.SameAs(firstRuntime));
        int second = RequestId(context.AnimBrain);
        context.stateHub.RequestMeleePress(MeleeType.Light);
        Call(context.AnimBrain, "RaiseMeleeChainWindow", second, true);
        Assert.That(RequestId(context.AnimBrain), Is.EqualTo(second));
        animancer.Evaluate(.01f); animancer.Evaluate(.01f);
        animancer.Evaluate(1f); animancer.Evaluate(.01f);
        Assert.That(RequestId(context.AnimBrain), Is.Not.EqualTo(second));
        Assert.That(melee.GetComponentsInChildren<SkillHitboxSequenceRuntime>(true).Length, Is.EqualTo(2), "Repeating a payload must reuse its collider host.");
        Call(context.AnimBrain, "RaiseMeleeChainWindow", first, true);
        Assert.That(context.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(1), "Old request callbacks must not advance a new step.");
        melee.InterruptMelee();
        Assert.That(melee.IsComboActive, Is.False);
        Assert.That(context.stateHub.WeaponSM.CurrentId, Is.EqualTo(WeaponStateId.Ready));
        Assert.That(context.AnimBrain.IsMeleePlaybackActive, Is.False);
        Assert.That(context.GetComponentInChildren<SkillHitboxGroup>().Colliders[0].enabled, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SkillAcceptancePreservesReloadOnRejectionAndSurvivesMenu(bool nestedModules)
    {
        var context = MakeRig(nestedModules);
        var weapon = context.SkillManager.gameObject.AddComponent<WeaponSystem>();
        context.WeaponSystem = weapon; weapon.ctx = context;
        context.stateHub.RefreshOwnerBindings();
        var profile = context.baseStats.animProfile;
        profile.reload = new ClipTransition { Clip = MakeClip() };
        profile.reloadBodyMode = CharacterAnimProfileSO.ReloadBodyMode.FullBody;
        Set(weapon, "isReloading", true);
        context.AnimBrain.PlayReload(2f);

        var invalid = MakeSkill();
        invalid.skillClip = null;
        Assert.That(context.SkillManager.TryStartExternalSkill(invalid, "rejected-test").Started, Is.False);
        Assert.That(weapon.IsReloading, Is.True);
        Assert.That(context.AnimBrain.CurrentAnimationMode, Is.EqualTo(CharacterAnimationMode.FullBodyReload));

        var valid = MakeSkill();
        valid.skillId = "test.accepted.menu";
        context.SkillManager.CastStarted += _ => Assert.That(weapon.IsReloading, Is.False,
            "Gameplay reload must be canceled before the cast-start notification.");
        var result = context.SkillManager.TryStartExternalSkill(valid, "accepted-test");
        Assert.That(result.Started, Is.True);
        int menu = context.stateHub.AcquireUIStateToken(UIStateId.Inventory);
        Call(context.SkillManager, "Update");
        Assert.That(context.SkillManager.TryGetActiveCast(out var cast), Is.True);
        Assert.That(cast.RequestId, Is.EqualTo(result.RequestId));
        Assert.That(context.stateHub.CanUseSkill(), Is.False, "Menu blocks a new cast, not continuation.");
        context.stateHub.ReleaseUIStateToken(menu);
        context.stateHub.SetStatusEffectControlState(ControlBlockFlags.None, true);
        Assert.That(context.SkillManager.TryGetActiveCast(out _), Is.False);
        Assert.That(context.AnimBrain.IsSkillPlaybackActive, Is.False);
    }

    [Test]
    public void FrameZeroHitboxAndNormalCompletionUseTheSharedAnimationTimeline()
    {
        var context = MakeRig(false);
        context.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = context.MeleeController.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        var animancer = context.GetComponent<AnimancerComponent>();
        // Animancer dispatches evaluated events on its next graph update.
        animancer.Evaluate(.01f);
        animancer.Evaluate(.01f);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(0));
        animancer.Evaluate(.3f);
        animancer.Evaluate(.01f);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(-1));
        animancer.Evaluate(1f);
        animancer.Evaluate(.01f);
        Assert.That(context.MeleeController.IsComboActive, Is.False);
        Assert.That(context.stateHub.WeaponSM.CurrentId, Is.EqualTo(WeaponStateId.Ready));
        Assert.That(context.GetComponentInChildren<SkillHitboxGroup>().Colliders[0].enabled, Is.False);
    }

    [TestCase(0f)]
    [TestCase(.5f)]
    [TestCase(2f)]
    public void CameraShakeRequiresDamageAndUsesEachHitStrength(float strength)
    {
        var instance = typeof(GameplayCameraController).GetProperty("Instance");
        var previousCamera = GameplayCameraController.Instance;
        var manager = Unity.Cinemachine.CinemachineImpulseManager.Instance;
        var eventsField = manager.GetType().GetField("m_ActiveEvents", Hidden);
        var previousEvents = eventsField.GetValue(manager);
        var impulses = new List<Unity.Cinemachine.CinemachineImpulseManager.ImpulseEvent>();
        var cameraObject = Track(new GameObject("Hit camera shake test")); cameraObject.SetActive(false);
        var camera = cameraObject.AddComponent<GameplayCameraController>();
        var source = cameraObject.AddComponent<Unity.Cinemachine.CinemachineImpulseSource>();
        source.ImpulseDefinition.ImpulseShape = Unity.Cinemachine.CinemachineImpulseDefinition.ImpulseShapes.Bump;
        source.ImpulseDefinition.ImpulseType = Unity.Cinemachine.CinemachineImpulseDefinition.ImpulseTypes.Uniform;
        source.ImpulseDefinition.ImpulseDuration = .2f;
        source.ImpulseDefinition.DissipationDistance = 100f;
        Set(camera, "impulseSource", source);
        instance.SetValue(null, camera); eventsField.SetValue(manager, impulses);
        try
        {
            var caster = MakeRig(false);
            var target = MakeRig(true); var other = MakeRig(false); var blocked = MakeRig(false);
            caster.transform.position = Vector3.up * 10000f;
            target.transform.position = caster.transform.position + Vector3.right * 100f;
            other.transform.position = target.transform.position + Vector3.right * 10f;
            blocked.transform.position = other.transform.position + Vector3.right * 10f;
            blocked.HealthSystem.SetInvincible(true);
            var blockedCollider = blocked.gameObject.AddComponent<BoxCollider>();
            var collider = target.gameObject.AddComponent<BoxCollider>();
            var secondCollider = target.gameObject.AddComponent<SphereCollider>();
            var otherCollider = other.gameObject.AddComponent<BoxCollider>();
            var combo = MakeCombo(1, twoWindows: true);
            var payload = combo.ComboSteps[0].executionSkill.Component<PrefabHitboxSkillPayloadDef>();
            Set(payload.Steps[0], "cameraShakeStrength", strength);
            Set(payload.Steps[1], "cameraShakeStrength", strength * 3f);
            Set(payload.Steps[0], "cameraShakeDuration", .1f);
            Set(payload.Steps[1], "cameraShakeDuration", .6f);
            Set(payload.Steps[0], "cameraShakeFrequency", 20f);
            Set(payload.Steps[1], "cameraShakeFrequency", 20f / 6f);
            foreach (var step in payload.Steps)
            {
                Set(step, "cameraShakeStrengthMode", CameraShakeStrengthMode.Curve);
                Set(step, "cameraShakeStrengthCurve", AnimationCurve.Linear(0, .5f, 1, .5f));
            }
            Assert.That(payload.Steps[0].ImpactVfx.IsEnabled, Is.False, "Shake must not require a VFX prefab.");
            caster.baseStats.animProfile.lightMeleeSkill = combo;
            for (int cast = 0; cast < 3; cast++)
            {
                bool enabled = cast != 0;
                Set(payload.Steps[0], "cameraShakeDisabled", !enabled);
                Set(payload.Steps[1], "cameraShakeDisabled", !enabled);
                Assert.That(payload.Steps[0].CameraShakeStrength, Is.EqualTo(strength), "Disabling preserves strength.");
                impulses.Clear();
                Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
                var runtime = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                int request = RequestId(caster.AnimBrain);
                Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
                Assert.That(impulses, Is.Empty, "Opening a Hit without damage must not shake.");
                float health = target.HealthSystem.currentHealth;
                Call(runtime, "ProcessContact", blockedCollider);
                Assert.That(blocked.HealthSystem.currentHealth, Is.EqualTo(1000f));
                Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(health));
                Assert.That(impulses, Is.Empty, "Prevented damage must not consume the shake.");
                Call(runtime, "ProcessContact", collider);
                Assert.That(target.HealthSystem.currentHealth, Is.LessThan(health));
                Call(runtime, "ProcessContact", collider);
                Call(runtime, "ProcessContact", secondCollider);
                Call(runtime, "ProcessContact", otherCollider);
                Assert.That(impulses.Count, Is.EqualTo(enabled && strength > 0f ? 1 : 0), "Disabled hits still damage but do not shake; enabled Hits shake once.");
                Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitEnd);
                Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
                Call(runtime, "ProcessContact", collider);
                Assert.That(impulses.Count, Is.EqualTo(enabled && strength > 0f ? 2 : 0));
                if (enabled && strength > 0f)
                {
                    Assert.That(impulses[0].SignalSource.SignalDuration, Is.EqualTo(.1f));
                    Assert.That(impulses[1].SignalSource.SignalDuration, Is.EqualTo(.6f));
                    Assert.That(impulses[0].SignalSource, Is.TypeOf<CameraShakeImpulseSignal>());
                    Assert.That(impulses[1].SignalSource, Is.TypeOf<CameraShakeImpulseSignal>());
                    impulses[0].SignalSource.GetSignal(.015f, out var first, out _);
                    impulses[1].SignalSource.GetSignal(.09f, out var second, out _);
                    Assert.That(first.magnitude, Is.GreaterThan(0));
                    Assert.That(second.magnitude, Is.EqualTo(first.magnitude * 3f).Within(.00001f));
                }
                caster.MeleeController.InterruptMelee();
                int count = impulses.Count;
                Call(runtime, "ProcessContact", collider);
                Assert.That(impulses.Count, Is.EqualTo(count), "An interrupted Hit must not shake.");
            }
        }
        finally { instance.SetValue(null, previousCamera); eventsField.SetValue(manager, previousEvents); }
    }

    [Test]
    public void MissingExecutionSkillFailsWithoutEnteringMeleeState()
    {
        var context = MakeRig(false);
        var combo = Track(ScriptableObject.CreateInstance<SkillDefinition>());
        combo.comboEnabled = true; Set(combo, "comboSteps", new List<SkillComboStep> { new SkillComboStep() });
        context.baseStats.animProfile.heavyMeleeSkill = combo;
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Heavy), Is.False);
        Assert.That(context.stateHub.WeaponSM.CurrentId, Is.EqualTo(WeaponStateId.Ready));
    }

    // Invoked by the dedicated SkillDefinition.Tests assembly, reusing this fixture's rig.
    public void AssertInvalidComboStepRejectedBeforePlayback(bool missingMarker)
    {
        var context = MakeRig(false);
        var combo = MakeCombo(1);
        var stepSkill = combo.ComboSteps[0].executionSkill;
        if (missingMarker)
            stepSkill.skillClip = new ClipTransition { Clip = MakeClip() };
        else
            stepSkill.payload = Track(CompositeSkillFixture.Wrap(stepSkill, Track(ScriptableObject.CreateInstance<ProjectileSkillPayloadDef>())));
        context.baseStats.animProfile.lightMeleeSkill = combo;

        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.False);
        Assert.That(context.MeleeController.IsComboActive, Is.False);
        Assert.That(context.AnimBrain.IsMeleePlaybackActive, Is.False);
        Assert.That(context.stateHub.WeaponSM.CurrentId, Is.EqualTo(WeaponStateId.Ready));
        Assert.That(context.GetComponentsInChildren<SkillHitboxSequenceRuntime>(true), Is.Empty);
    }

    public void AssertTauntAfterCastPointReceivesTimelineEvent(bool crossBothInOneFrame)
        => AssertTauntTimeline(crossBothInOneFrame, SkillExecutionKind.StandardSkill, .4001f);

    public void AssertBasicMeleeTauntReceivesTimelineEvent(float eventTime)
        => AssertTauntTimeline(true, SkillExecutionKind.BasicMelee, eventTime);

    public void AssertInvalidDefinitionRejectedBeforeReservation(bool unused)
    {
        var caster = MakeRig(false);
        var user = caster.GetComponentInChildren<ProbeSkillUserBehaviour>();
        var skill = Track(ScriptableObject.CreateInstance<SkillDefinition>());
        skill.payload = Track(CompositeSkillFixture.Wrap(skill, Track(ScriptableObject.CreateInstance<ProjectileSkillPayloadDef>())));
        skill.baseManaCost = 25f;
        var instance = new SkillInstance { def = skill };
        float energy = user.currentEnagy;
        var orchestrator = new SkillCastOrchestrator(caster);
        var result = orchestrator.TryStartCast(new SkillCastRequest(instance, user, caster.AnimDriver));
        Assert.That(result.Kind, Is.EqualTo(SkillCastStartKind.Rejected));
        Assert.That(orchestrator.HasPendingCast, Is.False);
        Assert.That(user.currentEnagy, Is.EqualTo(energy));
        Assert.That(instance.TryGetChargeStatus(user, out var charges), Is.True);
        Assert.That(charges.Available, Is.EqualTo(charges.Max));
        skill.comboEnabled = true;
        Assert.That(instance.CanCast(user), Is.False, "A Combo cannot cast its stale root payload.");
    }

    private void AssertTauntTimeline(bool crossBothInOneFrame, SkillExecutionKind kind, float eventTime)
    {
        var caster = MakeRig(false);
        var target = MakeRig(false);
        caster.SetIdentity(AITargetIdentity.Player);
        target.SetIdentity(AITargetIdentity.Enemy);
        caster.transform.position = new Vector3(0f, 0f, 20000f);
        target.transform.position = caster.transform.position + Vector3.forward;
        caster.TargetInfo = caster.gameObject.AddComponent<AITargetInfo>();
        target.StatusEffects = target.gameObject.AddComponent<StatusEffectController>();
        Call(target.StatusEffects, "Awake");
        var sensor = target.gameObject.AddComponent<AITargetSensor>();
        Call(sensor, "Awake");
        target.ResolveReferences();
        Assert.That(sensor.CanAcceptTaunt(caster.transform), Is.True);

        var skill = Track(ScriptableObject.CreateInstance<SkillDefinition>());
        skill.skillClip = new ClipTransition { Clip = MakeClip() };
        skill.castPointNormalized = .4f;
        AddEvent(skill.skillClip, eventTime, CombatTimelineEventName.TauntApply);
        var payload = Track(ScriptableObject.CreateInstance<TauntSkillPayloadDef>());
        skill.payload = Track(CompositeSkillFixture.Wrap(skill, payload));
        var status = Track(ScriptableObject.CreateInstance<StatusEffectDef>());
        status.effectId = "test.timeline.taunt";
        status.tags.Add(StatusEffectTags.Taunt);
        status.separatePerSource = true;
        Set(payload, "tauntStatus", new StatusApplicationSpec { effect = status });
        var issues = new List<SkillValidationIssue>();
        skill.CollectValidationIssues(issues, kind);
        Assert.That(issues, Is.Empty, string.Join("\n", issues));

        int requestId = 9401;
        int releases = 0;
        int markers = 0;
        GameObject tauntHost = null;
        caster.AnimBrain.SkillTimelineEventRaised += (id, marker) =>
        {
            if (id == requestId && marker == CombatTimelineEventName.TauntApply) markers++;
        };
        caster.AnimBrain.SkillCastMomentReached += id =>
        {
            releases++;
            if (kind == SkillExecutionKind.BasicMelee) return; // The real orchestrator executes it.
            var cast = new SkillCastContext(caster.GetComponent<ProbeSkillUserBehaviour>(), skill,
                new FinalSkillStats(), caster.AnimBrain, id);
            Assert.That(payload.ExecuteWithResult(cast).Success, Is.True);
            foreach (var runtime in Object.FindObjectsByType<TauntSkillRuntime>(FindObjectsSortMode.None))
                if (((SkillCastContext)typeof(TauntSkillRuntime).GetField("context", Hidden).GetValue(runtime)).CasterObject == caster.gameObject)
                    tauntHost = Track(runtime.gameObject);
        };
        try
        {
            if (kind == SkillExecutionKind.BasicMelee)
            {
                var combo = MakeCombo(1);
                Set(combo, "comboSteps", new List<SkillComboStep> { new SkillComboStep(skill, "taunt", Vector2.zero, false) });
                caster.baseStats.animProfile.lightMeleeSkill = combo;
                Assert.That(combo.ValidateMelee(out var reason), Is.True, reason);
                Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
                requestId = RequestId(caster.AnimBrain);
                foreach (var runtime in Object.FindObjectsByType<TauntSkillRuntime>(FindObjectsSortMode.None))
                    if (((SkillCastContext)typeof(TauntSkillRuntime).GetField("context", Hidden).GetValue(runtime)).CasterObject == caster.gameObject)
                        tauntHost = Track(runtime.gameObject);
            }
            else
                Assert.That(caster.AnimBrain.TryPlaySkill(requestId, skill, skill.GetCastPointNormalized()), Is.True);
            var animancer = caster.GetComponent<AnimancerComponent>();
            // Apply the newly created state's initial time before measuring evaluated frame steps.
            animancer.Evaluate(0f);
            if (crossBothInOneFrame)
            {
                animancer.Evaluate(.6f);
                animancer.Evaluate(.01f);
            }
            else
            {
                animancer.Evaluate(.2f);
                animancer.Evaluate(.01f);
                Assert.That(target.StatusEffects.HasEffect(status), Is.False);
                animancer.Evaluate(.19005f);
                animancer.Evaluate(.00001f);
                Assert.That(target.StatusEffects.HasEffect(status), Is.False);
                animancer.Evaluate(.1f);
                animancer.Evaluate(.01f);
            }
            Assert.That(releases, Is.EqualTo(1), "Cast Point must execute the payload once.");
            Assert.That(markers, Is.EqualTo(1), "The animation must dispatch TauntApply once.");
            Assert.That(target.StatusEffects.HasEffect(status), Is.True,
                "A listener armed at Cast Point must receive the later marker, even in the same evaluated frame.");
        }
        finally
        {
            // Close the request while its animation assets still exist; queued callbacks must
            // not return to locomotion after the fixture has destroyed its temporary clips.
            // Remove the listener first: its production interruption path uses deferred Destroy.
            if (tauntHost != null)
            {
                // Ordinary MonoBehaviour lifecycle messages are not dispatched in Edit Mode.
                Call(tauntHost.GetComponent<TauntSkillRuntime>(), "OnDisable");
                Object.DestroyImmediate(tauntHost);
            }
            caster.AnimDriver.CancelSkillCastRequest(requestId);
        }
    }

    [TestCase("death")]
    [TestCase("downed")]
    [TestCase("disable")]
    public void InterruptedActorsCloseTheHitWindowImmediately(string reason)
    {
        var context = MakeRig(false);
        context.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = context.MeleeController.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        int request = RequestId(context.AnimBrain);
        Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(0));
        if (reason == "death") context.AnimBrain.PlayDead();
        else if (reason == "downed") context.AnimBrain.SetDowned(true);
        else Call(context.MeleeController, "OnDisable");
        Assert.That(context.MeleeController.IsComboActive, Is.False);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(-1));
        Assert.That(context.GetComponentInChildren<SkillHitboxGroup>().Colliders[0].enabled, Is.False);
        Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(-1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void HitWindowsApplyLiveMeleeDamageOnceAndPublishMeleeMetadata(bool nestedModules)
    {
        var caster = MakeRig(nestedModules);
        var target = MakeRig(!nestedModules);
        target.transform.position = Vector3.right * 100f;
        caster.baseStats.Damage = 20;
        caster.baseStats.critRate = 0;
        caster.StatsHub.MarkDirty();
        target.HealthSystem.maximumHealth = target.HealthSystem.currentHealth = 1000;
        var collider = target.gameObject.AddComponent<BoxCollider>();
        var combo = MakeCombo(1, twoWindows: true);
        caster.baseStats.animProfile.lightMeleeSkill = combo;
        var facts = new List<PassiveEventContext>();
        caster.CombatEventBus.EventPublished += facts.Add;
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = caster.MeleeController.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        int request = RequestId(caster.AnimBrain);
        float expected = caster.StatsHub.GetSkillBaseDamage();
        Assert.That(expected, Is.GreaterThan(0f));
        Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
        Call(runtime, "ProcessContact", collider);
        Call(runtime, "ProcessContact", collider);
        Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(1000 - expected).Within(.001f));
        Assert.That(facts.Count, Is.EqualTo(1));
        Assert.That(facts[0].Metadata.SourceKind, Is.EqualTo(CombatSourceKind.Melee));
        string firstAttack = facts[0].AttackId;
        Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitEnd);
        caster.baseStats.Damage = 40;
        caster.StatsHub.MarkDirty();
        float secondDamage = caster.StatsHub.GetSkillBaseDamage();
        Call(runtime, "OnSkillTimelineEventRaised", request, CombatTimelineEventName.HitStart);
        Call(runtime, "ProcessContact", collider);
        Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(1000 - expected - secondDamage).Within(.001f));
        Assert.That(facts.Count, Is.EqualTo(2));
        Assert.That(facts[1].AttackId, Is.Not.EqualTo(firstAttack));
        caster.MeleeController.InterruptMelee();
        Call(runtime, "ProcessContact", collider);
        Assert.That(facts.Count, Is.EqualTo(2), "Interrupted hitboxes must stop immediately.");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OverlappingHitsDamageOnceEachAndCloseIndependently(bool suppressInner)
    {
        var caster = MakeRig(false);
        var target = MakeRig(true);
        target.transform.position = Vector3.right * 100f;
        caster.baseStats.Damage = 20;
        caster.baseStats.critRate = 0;
        caster.StatsHub.MarkDirty();
        target.HealthSystem.maximumHealth = target.HealthSystem.currentHealth = 1000;
        var hurtbox = target.gameObject.AddComponent<BoxCollider>();
        var combo = MakeCombo(1, twoWindows: true);
        var skill = combo.ComboSteps[0].executionSkill;
        skill.skillClip = new ClipTransition { Clip = MakeClip() };
        AddEvent(skill.skillClip, .05f, CombatTimelineEventName.HitStart);
        AddEvent(skill.skillClip, .05f, CombatTimelineEventName.HitStart);
        AddEvent(skill.skillClip, .35f, CombatTimelineEventName.HitEnd);
        AddEvent(skill.skillClip, .65f, CombatTimelineEventName.HitEnd);
        Set(skill.Component<PrefabHitboxSkillPayloadDef>(), "endEventSteps", new List<int> { 1, 0 });
        caster.baseStats.animProfile.lightMeleeSkill = combo;
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = caster.MeleeController.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        int request = RequestId(caster.AnimBrain);
        var animator = caster.GetComponent<AnimancerComponent>();
        void Advance(float seconds)
        {
            animator.Evaluate(seconds);
            animator.Evaluate(.001f);
        }
        Advance(.01f); // Prime the graph before crossing either authored start.
        Advance(.12f);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(1), "Both same-time HitStart events must reach the runtime.");
        if (suppressInner)
            Assert.That(runtime.SuppressSteps(request, caster.LifeGeneration, new[] { 1 }), Is.True);
        var shape = caster.GetComponentInChildren<SkillHitboxGroup>().Colliders[0];
        Call(runtime, "ProcessContactFromShape", shape, hurtbox);
        Call(runtime, "ProcessContactFromShape", shape, hurtbox);
        float expected = caster.StatsHub.GetSkillBaseDamage() * (suppressInner ? 1 : 2);
        Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(1000 - expected).Within(.001f));
        Advance(.30f);
        Assert.That(runtime.ActiveStepIndex, Is.Zero);
        Assert.That(shape.enabled, Is.True);
        Advance(.30f);
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(-1));
        Assert.That(shape.enabled, Is.False);
    }

    [Test]
    public void SkillOnlyBlockDoesNotBlockBasicMelee()
    {
        var context = MakeRig(false);
        context.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        context.stateHub.SetStatusEffectControlState(ControlBlockFlags.Skill, false);
        Assert.That(context.stateHub.CanUseSkill(), Is.False);
        Assert.That(context.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
    }

    [Test]
    public void ComboBufferExpiryAndLastStepRepeatKeepTheirRules()
    {
        var combo = MakeCombo(2);
        Type type = typeof(MeleeController).Assembly.GetType("MeleeComboSession");
        var session = Activator.CreateInstance(type, true);
        CallPublic(session, "Start", combo);
        Assert.That(CallPublic(session, "QueuePress").ToString(), Is.EqualTo("Continue"));
        Assert.That(CallPublic(session, "NotifyChainWindowOpened").ToString(), Is.EqualTo("Continue"));
        CallPublic(session, "NotifyChainWindowClosed");
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Advance"));
        Assert.That(CallPublic(session, "QueuePress").ToString(), Is.EqualTo("Continue"));
        Assert.That(CallPublic(session, "NotifyChainWindowOpened").ToString(), Is.EqualTo("Continue"));
        CallPublic(session, "NotifyChainWindowClosed");
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Advance"));
        Assert.That(type.GetProperty("CurrentStepIndex").GetValue(session), Is.EqualTo(1));
        CallPublic(session, "Start", combo);
        CallPublic(session, "NotifyChainWindowClosed");
        CallPublic(session, "QueuePress");
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Complete"));
    }

    [Test]
    public void RapidPressesBufferOnlyOneStepUntilCompletion()
    {
        var combo = MakeCombo(3);
        Type type = typeof(MeleeController).Assembly.GetType("MeleeComboSession");
        var session = Activator.CreateInstance(type, true);
        CallPublic(session, "Start", combo);
        for (int i = 0; i < 20; i++)
            Assert.That(CallPublic(session, "QueuePress").ToString(), Is.EqualTo("Continue"));
        Assert.That(CallPublic(session, "NotifyChainWindowOpened").ToString(), Is.EqualTo("Continue"));
        for (int i = 0; i < 20; i++)
            Assert.That(CallPublic(session, "QueuePress").ToString(), Is.EqualTo("Continue"));
        Assert.That(type.GetProperty("CurrentStepIndex").GetValue(session), Is.Zero);
        CallPublic(session, "NotifyChainWindowClosed");
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Advance"));
        Assert.That(type.GetProperty("CurrentStepIndex").GetValue(session), Is.EqualTo(1));
        CallPublic(session, "NotifyChainWindowOpened");
        CallPublic(session, "NotifyChainWindowClosed");
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Complete"),
            "Clicks during Action 1 must not carry over into an Action 3 request.");
        CallPublic(session, "Start", combo);
        CallPublic(session, "QueuePress");
        CallPublic(session, "Clear");
        CallPublic(session, "Start", combo);
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Complete"),
            "Interrupt/restart must clear the pending action.");
    }

    [Test]
    public void BoneMotionSamplesNewContactsAndFiltersAttackColliders()
    {
        var caster = MakeRig(true);
        var target = MakeRig(false);
        target.transform.position = new Vector3(100, 0, 0);
        var hurtbox = target.gameObject.AddComponent<BoxCollider>();
        caster.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        var group = caster.GetComponentInChildren<SkillHitboxGroup>();
        var hand = caster.transform.Find("Hand");
        Assert.That(group.transform.parent, Is.SameAs(hand));
        Call(runtime, "OnSkillTimelineEventRaised", RequestId(caster.AnimBrain), CombatTimelineEventName.HitStart);
        Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(1000));
        hand.position = target.transform.position;
        hand.rotation = Quaternion.Euler(20, 45, 10);
        hand.localScale = new Vector3(2, 3, 4);
        Physics.SyncTransforms();
        Call(runtime, "LateUpdate");
        float remaining = target.HealthSystem.currentHealth;
        Assert.That(remaining, Is.LessThan(1000), "Motion after HitStart must be sampled.");
        Assert.That(Vector3.Distance(group.Colliders[0].transform.lossyScale, hand.lossyScale), Is.LessThan(.001f));
        Call(runtime, "LateUpdate");
        Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(remaining), "One target per hit window.");
        Assert.That(runtime.CanDamageCollider(group.Colliders[0]), Is.False);
        var attack = new GameObject("OtherAttack"); attack.transform.SetParent(target.transform, false);
        var attackCollider = attack.AddComponent<BoxCollider>(); attackCollider.isTrigger = true;
        attack.AddComponent<SkillHitboxGroup>().Configure("Other", new[] { attackCollider });
        Assert.That(runtime.CanDamageCollider(attackCollider), Is.False);
        Set(caster.MeleeController, "targetMask", (LayerMask)0);
        Assert.That(runtime.CanDamageCollider(hurtbox), Is.False);
    }

    [Test]
    public void ModelAnimatorWinsOverTheRootPlaceholderAnimator()
    {
        var caster = MakeRig(false);
        var container = new GameObject("VisualModel"); container.transform.SetParent(caster.transform, false);
        var model = new GameObject("Model"); model.transform.SetParent(container.transform, false);
        model.AddComponent<Animator>();
        var hand = new GameObject("Hand"); hand.transform.SetParent(model.transform, false);
        caster.Visual = caster.gameObject.AddComponent<CharacterVisualController>();
        Set(caster.Visual, "modelRoot", container.transform);
        caster.Visual.animator = caster.GetComponent<Animator>();
        caster.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var group = caster.GetComponentInChildren<SkillHitboxGroup>();
        Assert.That(group.transform.parent, Is.SameAs(hand.transform));
    }

    [Test]
    public void CachedLayoutRebindsAfterAnimatorReplacementAndCleansDetachedGroups()
    {
        var caster = MakeRig(false);
        caster.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        var group = caster.GetComponentInChildren<SkillHitboxGroup>();
        caster.MeleeController.InterruptMelee();
        var model = new GameObject("ReplacementModel"); model.transform.SetParent(caster.transform, false);
        var animator = model.AddComponent<Animator>();
        var hand = new GameObject("Hand"); hand.transform.SetParent(model.transform, false);
        caster.GetComponent<AnimancerComponent>().Animator = animator;
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        Assert.That(caster.GetComponentInChildren<SkillHitboxSequenceRuntime>(), Is.SameAs(runtime));
        Assert.That(group.transform.parent, Is.SameAs(hand.transform));
        caster.MeleeController.InterruptMelee();
        // These fixtures run without entering Play Mode, so invoke MonoBehaviour teardown explicitly.
        Call(runtime, "OnDestroy");
        Object.DestroyImmediate(runtime.gameObject);
        Assert.That(group == null, Is.True, "Runtime owns groups even when they are parented to model bones.");
    }

    [Test]
    public void DestroyedBoneClosesWindowAndCachedLayoutCanBeRebuilt()
    {
        var caster = MakeRig(false);
        caster.baseStats.animProfile.lightMeleeSkill = MakeCombo(1);
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        var runtime = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
        Call(runtime, "OnSkillTimelineEventRaised", RequestId(caster.AnimBrain), CombatTimelineEventName.HitStart);
        Object.DestroyImmediate(caster.transform.Find("Hand").gameObject);
        Call(runtime, "LateUpdate");
        Assert.That(runtime.ActiveStepIndex, Is.EqualTo(-1));
        caster.MeleeController.InterruptMelee();
        var hand = new GameObject("Hand"); hand.transform.SetParent(caster.transform, false);
        Assert.That(caster.MeleeController.TryStartMelee(MeleeType.Light), Is.True);
        Assert.That(caster.GetComponentInChildren<SkillHitboxGroup>(), Is.Not.Null);
        Assert.That(caster.GetComponentsInChildren<SkillHitboxSequenceRuntime>().Length, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MissingBoneRefusesExecutionWithoutLeavingColliders(bool basic)
    {
        var caster = MakeRig(false);
        var skill = MakeSkill();
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        payload.HitboxLayout.Groups[0].AnchorPath = "MissingBone";
        var user = caster.GetComponentInChildren<ProbeSkillUserBehaviour>();
        var context = new SkillCastContext(user, skill, default, caster.AnimBrain, 123,
            executionKind: basic ? SkillExecutionKind.BasicMelee : SkillExecutionKind.StandardSkill);
        var result = payload.ExecuteWithResult(context);
        Assert.That(result.Success, Is.False);
        Assert.That(caster.GetComponentsInChildren<SkillHitboxGroup>().Length, Is.Zero);
        Assert.That(user.currentEnagy, Is.EqualTo(100));
    }

    [Test]
    public void BoneLayoutRoundTripsThroughTheSceneAuthoringTool()
    {
        var caster = MakeRig(false);
        var skill = MakeSkill();
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        var hand = caster.transform.Find("Hand");
        hand.localPosition = new Vector3(3, 4, 5);
        hand.localRotation = Quaternion.Euler(0, 50, 10);
        hand.localScale = new Vector3(2, 3, 4);
        var shape = payload.HitboxLayout.Groups[0].Shapes[0];
        shape.LocalPosition = new Vector3(.2f, .4f, .6f);
        shape.Size = new Vector3(1, 2, 3);
        var tool = caster.gameObject.AddComponent<SetSkillHitBoxData>();
        Set(tool, "skill", skill);
        Call(tool, "LoadLayoutFromData");
        var group = hand.GetComponentInChildren<SkillHitboxGroup>();
        Assert.That(group, Is.Not.Null);
        Assert.That(group.transform.parent, Is.SameAs(hand));
        Call(tool, "SaveLayoutFromSource");
        var saved = payload.HitboxLayout.Groups[0];
        Assert.That(saved.Anchor, Is.EqualTo(SkillHitboxLayoutData.AnchorSpace.AnimatorRoot));
        Assert.That(saved.AnchorPath, Is.EqualTo("Hand"));
        Assert.That(Vector3.Distance(saved.Shapes[0].LocalPosition, shape.LocalPosition), Is.LessThan(.001f));
        Assert.That(Vector3.Distance(saved.Shapes[0].LocalScale, Vector3.one), Is.LessThan(.001f));
        Assert.That(saved.Shapes[0].Size, Is.EqualTo(shape.Size));
        var clone = new SkillHitboxLayoutData(); clone.CopyFrom(payload.HitboxLayout.Groups);
        Assert.That(clone.Groups[0].AnchorPath, Is.EqualTo("Hand"));
        Assert.That(clone.Groups[0].Shapes[0], Is.Not.SameAs(saved.Shapes[0]));
    }

    IdentityProbeContext MakeRig(bool nested)
    {
        var root = Track(new GameObject("MeleeTestRig"));
        var context = root.AddComponent<IdentityProbeContext>();
        context.baseStats = Track(ScriptableObject.CreateInstance<CharacterStats>());
        context.baseStats.Damage = 10;
        context.baseStats.maxHP = 1000;
        var module = root;
        if (nested) { module = new GameObject("GamePlayStats_System"); module.transform.SetParent(root.transform, false); }
        context.StatsHub = module.AddComponent<StatsHub>();
        Call(context.StatsHub, "Awake");
        context.CombatEventBus = module.AddComponent<CombatEventBus>();
        context.HealthSystem = module.AddComponent<HealthSystem>();
        context.HealthSystem.CTX = context;
        context.HealthSystem.maximumHealth = context.HealthSystem.currentHealth = 1000;
        context.stateHub = root.AddComponent<StateHub>();
        Call(context.stateHub, "Awake");
        var animator = root.AddComponent<Animator>();
        var animancer = root.AddComponent<AnimancerComponent>();
        animancer.Animator = animator;
        context.AnimBrain = root.AddComponent<CharacterAnimBrain>();
        Set(context.AnimBrain, "animancer", animancer);
        var profile = Track(ScriptableObject.CreateInstance<CharacterAnimProfileSO>());
        context.baseStats.animProfile = profile;
        profile.locomotionDirectionalClips.idle = MakeClip();
        profile.locomotionDirectionalClips.forward = MakeClip();
        profile.locomotionDirectionalClips.backward = MakeClip();
        profile.locomotionDirectionalClips.left = MakeClip();
        profile.locomotionDirectionalClips.right = MakeClip();
        profile.crawlMixer = profile.ResolveLocomotionMixer();
        profile.crawling = new ClipTransition { Clip = MakeClip() };
        profile.dead = new ClipTransition { Clip = MakeClip() };
        context.AnimBrain.SetAnimProfileOverride(profile);
        Call(context.AnimBrain, "Update");
        context.AnimDriver = root.AddComponent<CharacterAnimDriver>();
        Call(context.AnimDriver, "Awake");
        module.AddComponent<ProbeSkillUserBehaviour>();
        context.SkillManager = module.AddComponent<CharacterSkillManager>();
        var bone = new GameObject("Hand"); bone.transform.SetParent(root.transform, false);
        context.MeleeController = root.AddComponent<MeleeController>();
        Call(context.MeleeController, "Awake");
        Call(context.MeleeController, "OnEnable");
        context.ResolveReferences();
        return context;
    }

    SkillDefinition MakeSkill(bool twoWindows = false)
    {
        var skill = Track(ScriptableObject.CreateInstance<SkillDefinition>());
        skill.name = skill.displayName = "Test Melee";
        skill.skillId = "test.melee";
        skill.tags = SkillTag.Melee;
        skill.baseDamage = skill.baseStaggerPower = skill.baseCritChance = 0f;
        skill.damageCoefficient = 1f;
        skill.baseManaCost = skill.baseCooldown = skill.baseCastTime = skill.castPointNormalized = 0f;
        skill.skillClip = new ClipTransition { Clip = MakeClip() };
        AddEvent(skill.skillClip, 0f, CombatTimelineEventName.HitStart);
        AddEvent(skill.skillClip, .25f, CombatTimelineEventName.HitEnd);
        if (twoWindows)
        {
            AddEvent(skill.skillClip, .4f, CombatTimelineEventName.HitStart);
            AddEvent(skill.skillClip, .6f, CombatTimelineEventName.HitEnd);
        }
        var payload = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>());
        payload.name = "Melee Hitboxes";
        skill.payload = Track(CompositeSkillFixture.Wrap(skill, payload));
        var data = new SerializedObject(payload);
        data.FindProperty("anchorMode").enumValueIndex = (int)PrefabHitboxSkillPayloadDef.HitboxAnchorMode.CasterRoot;
        var steps = data.FindProperty("steps"); steps.arraySize = twoWindows ? 2 : 1;
        for (int i = 0; i < steps.arraySize; i++)
        {
            var hit = steps.GetArrayElementAtIndex(i);
            var keys = hit.FindPropertyRelative("groupKeys"); keys.arraySize = 1;
            keys.GetArrayElementAtIndex(0).stringValue = "Strike";
            hit.FindPropertyRelative("damageMultiplier").floatValue = 1f;
            hit.FindPropertyRelative("hitPolicy").enumValueIndex = (int)PrefabHitboxSkillPayloadDef.HitPolicy.OncePerStep;
            hit.FindPropertyRelative("clearHitCacheOnEnter").boolValue = true;
            hit.FindPropertyRelative("overrideKnockback").boolValue = false;
            hit.FindPropertyRelative("knockbackDistance").floatValue = 0f;
            hit.FindPropertyRelative("knockbackDuration").floatValue = 0f;
            hit.FindPropertyRelative("knockbackInterruptsActions").boolValue = false;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        ConfigureTestLayout(skill);
        return skill;
    }
    SkillDefinition MakeCombo(int count, bool twoWindows = false)
    {
        var combo = Track(ScriptableObject.CreateInstance<SkillDefinition>());
        var steps = new List<SkillComboStep>();
        for (int i = 0; i < count; i++)
        {
            var skill = MakeSkill(twoWindows);
            skill.skillId = "test.melee." + i;
            skill.name = skill.displayName = "Step " + i;
            // Damage-number pooling is Play Mode presentation, outside these combat assertions.
            Set(skill.Component<PrefabHitboxSkillPayloadDef>(), "showDamageNumbers", false);
            steps.Add(new SkillComboStep(skill, "step-" + i, new Vector2(.35f, .85f), true));
        }
        combo.comboEnabled = true; Set(combo, "comboSteps", steps);
        return combo;
    }
    static void ConfigureTestLayout(SkillDefinition skill)
    {
        var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = "Strike",
            Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot, AnchorPath = "Hand" };
        group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { Type = SkillHitboxLayoutData.HitBoxType.Box });
        (skill.Component<PrefabHitboxSkillPayloadDef>()).ReplaceHitboxLayoutGroups(new List<SkillHitboxLayoutData.HitBoxGroupData> { group });
    }

    AnimationClip MakeClip()
    {
        var clip = Track(new AnimationClip());
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0,0,1,0));
        return clip;
    }
    static void AddEvent(ClipTransition clip, float time, CombatTimelineEventName name)
    {
        var nameAsset = StringAsset.Find(CombatTimelineEventNames.ToStringReference(name), out _);
        Assert.That(nameAsset, Is.Not.Null, "The project must contain the combat timeline event asset.");
        clip.SerializedEvents ??= new AnimancerEvent.Sequence.Serializable();
        clip.SerializedEvents.AddEvent(time, name: nameAsset);
    }
    static int RequestId(CharacterAnimBrain brain)
    {
        object channel = typeof(CharacterAnimBrain).GetProperty("_skillChannel", Hidden).GetValue(brain);
        return (int)channel.GetType().GetProperty("RequestId").GetValue(channel);
    }
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Hidden).Invoke(target, args);
    static object CallPublic(object target, string name, params object[] args) => target.GetType().GetMethod(name).Invoke(target, args);
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Hidden).SetValue(target, value);
    T Track<T>(T value) where T : Object { objects.Add(value); return value; }
}
#endif
