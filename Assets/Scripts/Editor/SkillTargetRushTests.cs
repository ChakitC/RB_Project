using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Typed harness for the dedicated Edit/Play Mode test assemblies.
public sealed partial class SkillTargetRushTests
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly MeleeSkillIntegrationTests rigs = new();
    readonly SkillCastTransactionSmokeTests energy = new();
    readonly List<Object> objects = new();
    readonly List<SkillCastOrchestrator> casts = new();
    string folder;
    NavMeshDataInstance navigation;
    int pauseToken, slowToken;
    float previousMaximumDelta = -1f;
    static readonly Vector3 Origin = Vector3.zero;

    T Keep<T>(T value) where T : Object { objects.Add(value); return value; }
    public void Cleanup()
    {
        if (pauseToken != 0) GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken);
        if (slowToken != 0) TimeSlowManager.Instance.EndPresentationSlow(slowToken);
        if (previousMaximumDelta > 0f) Time.maximumDeltaTime = previousMaximumDelta;
        foreach (var cast in casts) cast.CancelPendingCast();
        rigs.Cleanup(); energy.TearDown();
        if (navigation.valid) navigation.Remove();
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null && !EditorUtility.IsPersistent(objects[i])) Object.DestroyImmediate(objects[i]);
        if (folder != null) AssetDatabase.DeleteAsset(folder);
    }
    CharacteContext Actor(bool nested = false)
    {
        var actor = (CharacteContext)typeof(MeleeSkillIntegrationTests).GetMethod("MakeRig", Hidden).Invoke(rigs, new object[] { nested });
        actor.transform.position = Origin;
        actor.cc = actor.gameObject.AddComponent<CharacterController>();
        actor.cc.center = Vector3.up; actor.cc.height = 2f; actor.cc.radius = .35f;
        actor.cc.minMoveDistance = 0f;
        // The melee fixture's idle animates the actor root. Rush fixtures use a model-only pose.
        var profile = Keep(ScriptableObject.CreateInstance<CharacterAnimProfileSO>());
        profile.locomotionDirectionalClips.idle = Clip(1f);
        profile.locomotionDirectionalClips.forward = Clip(1f);
        profile.locomotionDirectionalClips.backward = Clip(1f);
        profile.locomotionDirectionalClips.left = Clip(1f);
        profile.locomotionDirectionalClips.right = Clip(1f);
        profile.crawlMixer = profile.ResolveLocomotionMixer();
        profile.crawling = new ClipTransition { Clip = Clip(1f) };
        profile.dead = new ClipTransition { Clip = Clip(1f) };
        actor.baseStats.animProfile = profile;
        actor.AnimBrain.SetAnimProfileOverride(profile);
        return actor;
    }
    void Floor()
    {
        var floor = Keep(new GameObject("Rush test floor"));
        floor.transform.position = Origin + Vector3.down * .1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(40f, .2f, 40f);
        Physics.SyncTransforms();
    }
    AnimationClip Clip(float length, bool loop = false)
    {
        var clip = Keep(new AnimationClip());
        clip.SetCurve("Hand", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, length, 0f));
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop; AnimationUtility.SetAnimationClipSettings(clip, settings);
        return clip;
    }
    SkillDefinition Skill()
    {
        var skill = Keep(ScriptableObject.CreateInstance<SkillDefinition>());
        skill.payload = Keep(CompositeSkillFixture.Wrap(skill, Keep(ScriptableObject.CreateInstance<SkillArchitectureProbePayload>())));
        skill.skillClip = new ClipTransition { Clip = Clip(.5f) };
        skill.castPointNormalized = .35f; skill.baseManaCost = 25f;
        skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip(.15f), FadeDuration = 0f };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip(.1f, true) };
        return skill;
    }
    SkillUserSystem User() => (SkillUserSystem)typeof(SkillCastTransactionSmokeTests).GetMethod("CreateEnergyUser", Hidden)
        .Invoke(energy, new object[] { 100f });
    SkillCastOrchestrator Cast(CharacteContext actor)
    { var cast = new SkillCastOrchestrator(actor); casts.Add(cast); return cast; }
    SkillCastStartResult Start(SkillCastOrchestrator cast, CharacteContext actor, CharacteContext target, SkillDefinition skill, ISkillUser user)
    {
        target.AnimBrain.enabled = false;
        target.GetComponent<AnimancerComponent>().enabled = false;
        target.GetComponent<Animator>().enabled = false;
        Physics.SyncTransforms();
        return cast.TryStartCast(new SkillCastRequest(new SkillInstance { def = skill }, user, actor.AnimDriver,
            primaryTarget: SkillTargetHandle.For(target), allowTargetRush: true));
    }
    static void Evaluate(CharacteContext actor, float seconds)
    { var graph = actor.GetComponent<AnimancerComponent>(); graph.Evaluate(0f); graph.Evaluate(seconds); graph.Evaluate(.001f); }
    static SkillAnimationPhase Phase(CharacteContext actor, int id)
    { Assert.That(actor.AnimDriver.TryGetSkillAnimationPhase(id, out var phase, out _), Is.True); return phase; }

    SkillDefensiveParrySettings RushParryProfile() => new()
    {
        mode = DefensiveParryMode.TimedApproach,
        windows = new[]
        {
            new DefensiveParryWindow { phase = SkillAnimationPhase.Start, startNormalized = .1f, endNormalized = .8f, hitboxSteps = Array.Empty<int>() },
            new DefensiveParryWindow { phase = SkillAnimationPhase.Loop, startNormalized = .1f, endNormalized = .8f, hitboxSteps = Array.Empty<int>() },
            new DefensiveParryWindow { phase = SkillAnimationPhase.Hit, startNormalized = .1f, endNormalized = .8f, hitboxSteps = new[] { 0 } }
        }
    };

    [Test] public void ParryPhaseValidationKeepsLegacyHitAndRejectsUnsupportedModes()
    {
        var profile = RushParryProfile();
        Assert.That(profile.IsConfigured, Is.True);
        Assert.That(profile.FindWindow(SkillAnimationPhase.Start, .2f), Is.Zero);
        Assert.That(profile.FindWindow(SkillAnimationPhase.Loop, .2f), Is.EqualTo(1));
        Assert.That(profile.FindWindow(.2f), Is.EqualTo(2));
        Assert.That(new DefensiveParryWindow().phase, Is.EqualTo(SkillAnimationPhase.Hit));
        Assert.That(profile.windows[0].Copy().phase, Is.EqualTo(SkillAnimationPhase.Start));
        var skill = Skill(); skill.defensiveParry = profile;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var error), Is.True, error);
        skill.defensiveParry.mode = DefensiveParryMode.Cooperative;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        profile.mode = DefensiveParryMode.TimedApproach;
        skill.defensiveParry = profile; skill.TargetRush.enabled = false;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
    }

    DefensiveParryAttack BindRushParry(CharacteContext actor, SkillCastOrchestrator cast)
    {
        typeof(CharacterSkillManager).GetField("castOrchestrator", Hidden).SetValue(actor.SkillManager, cast);
        var attack = actor.DefensiveParryAttack != null ? actor.DefensiveParryAttack : actor.gameObject.AddComponent<DefensiveParryAttack>();
        actor.DefensiveParryAttack = attack;
        typeof(DefensiveParryAttack).GetField("ctx", Hidden).SetValue(attack, actor);
        cast.CastStarted += info => typeof(DefensiveParryAttack).GetMethod("OnCastStarted", Hidden).Invoke(attack, new object[] { info });
        return attack;
    }

    float ParryDuration(DefensiveParryAttack attack)
    {
        object[] args = { 0f };
        Assert.That(typeof(DefensiveParryAttack).GetMethod("TryGetApproachDuration", Hidden).Invoke(attack, args), Is.True);
        return (float)args[0];
    }

    [Test] public void HitPreblendDefaultsAndValidation()
    {
        var skill = Skill();
        Assert.That(skill.TargetRush.hitPreBlend, Is.False);
        Assert.That(skill.TargetRush.hitBlendLeadTime, Is.EqualTo(.1f));
        Assert.That(skill.TargetRush.hitPreblendMode, Is.EqualTo(SkillHitPreblendMode.HoldFirstPose));
        skill.TargetRush.hitPreBlend = true;
        foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            skill.TargetRush.hitBlendLeadTime = invalid;
            Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        }
        skill.TargetRush.hitBlendLeadTime = 5f; // Runtime clamps the lead to this cast's travel duration.
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var error), Is.True, error);
    }

    [Test] public void HitPreblendDraftUpgradePreservesEditsAndConflicts()
    {
        var skill = Skill();
        var session = Keep(AnimationTimelineDraftSession.Create(skill, "main"));
        var owners = (List<AnimationTimelineDraftSession.Owner>)typeof(AnimationTimelineDraftSession)
            .GetField("owners", Hidden).GetValue(session);
        var owner = owners.First(o => o.original == skill);
        owner.baseline = System.Text.RegularExpressions.Regex.Replace(owner.baseline,
            "\\\"hitPreBlend\\\":false,\\\"hitBlendLeadTime\\\":[^,}]+,", "");
        owner.baseline = owner.baseline.Replace("\"hitPreblendMode\":0,", "");
        typeof(AnimationTimelineDraftSession).GetMethod("OnEnable", Hidden).Invoke(session, null);
        Assert.That(session.HasConflict, Is.False);
        Assert.That(session.IsDirty, Is.False);
        session.Working(skill).TargetRush.hitPreBlend = true;
        typeof(AnimationTimelineDraftSession).GetMethod("OnEnable", Hidden).Invoke(session, null);
        Assert.That(session.IsDirty, Is.True);
        Assert.That(session.HasConflict, Is.False);
        skill.TargetRush.hitBlendLeadTime = .6f;
        Assert.That(session.HasConflict, Is.True);
    }

    public IEnumerator RuntimeHitPreblend(string ending)
    {
        bool playHit = ending.StartsWith("play-");
        if (playHit) ending = ending.Substring(5);
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); skill.TargetRush.hitPreBlend = true;
        skill.TargetRush.travelDuration = .8f; skill.TargetRush.hitBlendLeadTime = .3f;
        if (playHit)
        {
            skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
            skill.castPointNormalized = .7f;
            // StopLoop with no live handle tests cue consumption without creating an audio singleton.
            skill.SkillAudio.cues.Add(new AnimationAudioCue { normalizedTime = .1f, action = AnimationAudioCue.Action.StopLoop, loopKey = "preblend" });
        }
        skill.skillClip.FadeDuration = .5f;
        var cast = Cast(actor); var user = User();
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        var state = typeof(CharacterAnimBrain).GetField("skill", Hidden).GetValue(actor.AnimBrain);
        var rushPlayback = state.GetType().GetField("rushPlayback", Hidden).GetValue(state);
        var poseField = rushPlayback.GetType().GetField("hitPose", Hidden);
        var currentField = state.GetType().GetField("_state", Hidden);
        var pending = typeof(SkillCastOrchestrator).GetField("pendingCast", Hidden).GetValue(cast);
        var rush = pending.GetType().GetField("Rush").GetValue(pending);
        var update = typeof(CharacterAnimDriver).GetMethod("TryUpdateTargetRushHitPreblend", Hidden);
        Assert.That(update.Invoke(actor.AnimDriver, new object[] { result.RequestId + 1, .5f }), Is.False);
        bool sawPose = false, acted = false; float previousWeight = 0f;
        float deadline = Time.realtimeSinceStartup + 8f;
        while (Time.realtimeSinceStartup < deadline && Phase(actor, result.RequestId) != SkillAnimationPhase.Hit)
        {
            cast.Tick();
            var pose = (AnimancerState)poseField.GetValue(rushPlayback);
            if (pose != null)
            {
                sawPose = true;
                Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Loop));
                Assert.That(pose.Time, Is.EqualTo(playHit ? pose.Weight * .3d : 0d).Within(.000001d));
                Assert.That(pose.Weight, Is.GreaterThanOrEqualTo(previousWeight));
                previousWeight = pose.Weight;
                Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
                if (!acted && pose.Weight > .2f)
                {
                    acted = true;
                    if (ending == "pause")
                    {
                        pauseToken = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                        var position = actor.transform.position; float weight = pose.Weight; double poseTime = pose.Time;
                        for (int i = 0; i < 5; i++) { yield return null; cast.Tick(); }
                        Assert.That(actor.transform.position, Is.EqualTo(position));
                        Assert.That(pose.Weight, Is.EqualTo(weight));
                        Assert.That(pose.Time, Is.EqualTo(poseTime));
                        GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken); pauseToken = 0;
                    }
                    else if (ending == "cancel" || ending == "disable" || ending == "rebind")
                    {
                        if (ending == "disable") actor.gameObject.SetActive(false);
                        else if (ending == "rebind")
                        {
                            actor.AnimBrain.SetAnimProfileOverride(Keep(Object.Instantiate(actor.baseStats.animProfile)));
                            yield return null; // Binding invalidation is consumed by the next Brain update.
                        }
                        else cast.CancelPendingCast();
                        cast.Tick();
                        Assert.That(poseField.GetValue(rushPlayback), Is.Null);
                        Assert.That(user.StoredEnergy, Is.EqualTo(100f));
                        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
                        if (ending == "disable") actor.gameObject.SetActive(true);
                        Assert.That(actor.stateHub.CanMove(), Is.True);
                        yield break;
                    }
                    else if (ending == "parry")
                    {
                        // This is the request-scoped handoff used by accepted Parry, including Continue.
                        typeof(CharacterAnimDriver).GetMethod("CancelTargetRushHitPreblend", Hidden)
                            .Invoke(actor.AnimDriver, new object[] { result.RequestId });
                        Assert.That(poseField.GetValue(rushPlayback), Is.Null);
                        Assert.That(update.Invoke(actor.AnimDriver, new object[] { result.RequestId, .9f }), Is.True);
                        Assert.That(poseField.GetValue(rushPlayback), Is.Null, "Parry must suppress recreation for this request");
                        cast.CancelPendingCast();
                        yield break;
                    }
                }
            }
            if (Phase(actor, result.RequestId) != SkillAnimationPhase.Hit) yield return null;
        }
        Assert.That(sawPose && acted, Is.True);
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Hit));
        Assert.That(poseField.GetValue(rushPlayback), Is.Null);
        var hit = (AnimancerState)currentField.GetValue(state);
        Assert.That(hit.Weight, Is.EqualTo(1f), "No second fade at arrival");
        // Entering the stop radius can finish travel just before the duration expires.
        // Handoff must preserve the sampled clock, rather than jump to the full lead time.
        float arrivalProgress = (float)rush.GetType().GetProperty("HitBlendProgress").GetValue(rush);
        Assert.That(arrivalProgress, Is.InRange(previousWeight, 1f));
        Assert.That(hit.Time, Is.EqualTo(playHit ? arrivalProgress * .3d : 0d).Within(.000001d));
        if (playHit)
        {
            var audio = (AnimationAudioSession)rushPlayback.GetType().GetField("hitAudio", Hidden).GetValue(rushPlayback);
            var played = (HashSet<int>)typeof(AnimationAudioSession).GetField("played", Hidden).GetValue(audio);
            Assert.That(played.Count, Is.EqualTo(1), "Early audio is consumed once and retained across the Hit handoff");
        }
        Evaluate(actor, .3f); Evaluate(actor, .4f);
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.EqualTo(1));
        Assert.That(user.StoredEnergy, Is.EqualTo(75f));
    }

    [Test] public void TestSkillReportsInvalidTimingAndKeepsControlsOpen()
    {
        var skill = Skill();
        skill.TargetRush.hitPreBlend = true;
        skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .6f;
        var harness = Keep(new GameObject("Invalid skill trial")).AddComponent<DefensiveParryTestHarness>();
        harness.chargeSkill = skill;
        harness.SetTestControlsOpen(true);
        harness.StartCharge();
        Assert.That(harness.Status, Does.Contain("Cannot cast").And.Contain("leave part of the Hit clip"));
        Assert.That(harness.TestControlsOpen, Is.True);
    }

    [TestCase("end")]
    [TestCase("mode")]
    public void PlayHitRejectsUnsafeTimingBeforeAcceptance(string invalid)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); skill.TargetRush.hitPreBlend = true;
        skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .1f; skill.castPointNormalized = .4f;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var error), Is.True, error);
        if (invalid == "end") skill.TargetRush.hitBlendLeadTime = .5f;
        if (invalid == "mode") skill.TargetRush.hitPreblendMode = (SkillHitPreblendMode)99;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        var user = User(); var cast = Cast(actor);
        Assert.That(Start(cast, actor, target, skill, user).Started, Is.False);
        Assert.That(user.StoredEnergy, Is.EqualTo(100f));
        Assert.That(cast.HasPendingCast, Is.False);
    }

    [Test] public void PlayHitAllowsGameplayBeforeArrival()
    {
        var skill = Skill(); skill.TargetRush.hitPreBlend = true;
        skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .2f; skill.castPointNormalized = .1f;
        int index = skill.skillClip.Events.Add(.15f, () => { });
        skill.skillClip.Events.SetName(index, CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.HitStart));
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var error), Is.True, error);
    }

    [TestCase(SkillAnimationPhase.Start, true, false)]
    [TestCase(SkillAnimationPhase.Loop, true, false)]
    [TestCase(SkillAnimationPhase.Hit, true, false)]
    [TestCase(SkillAnimationPhase.Hit, false, false)]
    [TestCase(SkillAnimationPhase.Start, true, true)]
    [TestCase(SkillAnimationPhase.Loop, true, true)]
    [TestCase(SkillAnimationPhase.Hit, true, true)]
    [TestCase(SkillAnimationPhase.Hit, false, true)]
    public void ParryDurationUsesRushCastSnapshotExceptHit(SkillAnimationPhase phase, bool rush, bool custom)
    {
        Floor(); var actor = Actor(); var target = Actor(true);
        target.transform.position = Vector3.forward * (phase == SkillAnimationPhase.Hit ? 1f : 8f);
        var skill = Skill(); skill.TargetRush.enabled = rush; skill.TargetRush.travelDuration = .8f;
        skill.defensiveParry = RushParryProfile(); skill.defensiveParry.timedApproachSeconds = .17f;
        for (int i = 0; i < skill.defensiveParry.windows.Length; i++)
        {
            skill.defensiveParry.windows[i].timingMode = custom ? DefensiveParryTimingMode.Custom : DefensiveParryTimingMode.Inherit;
            skill.defensiveParry.windows[i].approachDuration = .2f + i * .1f;
        }
        if (!rush) skill.defensiveParry.windows = new[] { skill.defensiveParry.windows[2] };
        var cast = Cast(actor); var attack = BindRushParry(actor, cast);
        var result = Start(cast, actor, target, skill, User()); Assert.That(result.Started, Is.True);
        if (rush && phase != SkillAnimationPhase.Start) { Evaluate(actor, .2f); cast.Tick(); }
        if (rush) Assert.That(Phase(actor, result.RequestId), Is.EqualTo(phase));
        actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .2f;
        skill.TargetRush.travelDuration = 1.2f;
        float expected = custom ? phase == SkillAnimationPhase.Start ? .2f : phase == SkillAnimationPhase.Loop ? .3f : .4f
            : rush && phase != SkillAnimationPhase.Hit ? .8f : .17f;
        Assert.That(ParryDuration(attack), Is.EqualTo(expected).Within(.0001f));
        Assert.That(actor.SkillManager.TryGetTargetRushRemainingTravelDuration(result.RequestId + 1, out _), Is.False);
        Assert.That(actor.SkillManager.TryGetTargetRushRemainingTravelDuration(result.RequestId, out _),
            Is.EqualTo(rush && phase != SkillAnimationPhase.Hit));
        cast.CancelPendingCast();
        Assert.That(actor.SkillManager.TryGetTargetRushRemainingTravelDuration(result.RequestId, out _), Is.False);
    }

    public IEnumerator RuntimeParryRemainingDuration()
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); skill.TargetRush.travelDuration = .8f; skill.defensiveParry = RushParryProfile();
        skill.defensiveParry.timedApproachSeconds = .17f;
        var cast = Cast(actor); var attack = BindRushParry(actor, cast); var user = User();
        // This fixture owns Tick; binding the query API must not also enable Update-driven ticks.
        actor.SkillManager.enabled = false;
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        Assert.That(ParryDuration(attack), Is.EqualTo(.8f).Within(.0001f));
        float deadline = Time.realtimeSinceStartup + 8f;
        while (Phase(actor, result.RequestId) == SkillAnimationPhase.Start && Time.realtimeSinceStartup < deadline)
        { cast.Tick(); yield return null; }
        float spent = 0f;
        while (spent < .3f && Time.realtimeSinceStartup < deadline)
        {
            spent += actor.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
            cast.Tick();
            Assert.That(ParryDuration(attack), Is.EqualTo(.8f - spent).Within(.001f));
            Vector3 once = actor.transform.position; cast.Tick(); Assert.That(actor.transform.position, Is.EqualTo(once));
            if (spent < .3f) yield return null;
        }
        Assert.That(spent, Is.GreaterThanOrEqualTo(.3f));
        // Animation can wrap many times without resetting the movement budget.
        Assert.That(ParryDuration(attack), Is.LessThanOrEqualTo(.501f).And.GreaterThan(0f));
        float remaining = ParryDuration(attack);
        var loopWindow = skill.defensiveParry.windows[1];
        // Select a valid Loop window after several animation cycles.
        actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = 3.2f;
        loopWindow.timingMode = DefensiveParryTimingMode.Custom; loopWindow.approachDuration = .65f;
        Assert.That(ParryDuration(attack), Is.EqualTo(.65f), "Custom is a fresh full duration, even longer than remaining Rush time.");
        loopWindow.timingMode = DefensiveParryTimingMode.Inherit;
        cast.SetTargetRushParrySuspended(result.RequestId, true);
        for (int i = 0; i < 4; i++) { yield return null; cast.Tick(); Assert.That(ParryDuration(attack), Is.EqualTo(remaining)); }
        cast.CancelPendingCast();
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f)); Assert.That(actor.stateHub.CanMove(), Is.True);
        var next = Start(cast, actor, target, skill, user); Assert.That(next.Started, Is.True);
        Assert.That(actor.SkillManager.TryGetTargetRushRemainingTravelDuration(result.RequestId, out _), Is.False);
        Assert.That(ParryDuration(attack), Is.EqualTo(.8f).Within(.0001f));
    }

    [TestCase(0f)] [TestCase(-.1f)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
    public void InvalidCustomWindowDurationRejectsBeforeAcceptance(float duration)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); skill.defensiveParry = RushParryProfile();
        skill.defensiveParry.windows[0].timingMode = DefensiveParryTimingMode.Custom;
        skill.defensiveParry.windows[0].approachDuration = duration;
        var user = User(); var cast = Cast(actor);
        Assert.That(skill.defensiveParry.IsConfigured, Is.False);
        Assert.That(Start(cast, actor, target, skill, user).Started, Is.False);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f));
    }

    [Test] public void LegacyParryWindowTimingDefaultsAndCopies()
    {
        var window = JsonUtility.FromJson<DefensiveParryWindow>("{\"onSuccess\":0}");
        Assert.That(window.timingMode, Is.EqualTo(DefensiveParryTimingMode.Inherit));
        window.timingMode = DefensiveParryTimingMode.Custom; window.approachDuration = .42f;
        Assert.That(window.Copy().approachDuration, Is.EqualTo(.42f));
        Assert.That(window.Copy().timingMode, Is.EqualTo(DefensiveParryTimingMode.Custom));
        window.timingMode = (DefensiveParryTimingMode)42; Assert.That(window.TimingIsValid, Is.False);
    }

    [Test] public void CrossPhaseImpactValidationAndLegacyDefaults()
    {
        var skill = Skill(); skill.defensiveParry = RushParryProfile(); var profile = skill.defensiveParry;
        var window = profile.windows[0]; window.useImpactMarker = true; window.impactNormalized = .3f;
        Assert.That(window.ImpactPhase, Is.EqualTo(SkillAnimationPhase.Start));
        Assert.That(window.IsValid, Is.False, "Same-phase Impact must follow Close.");
        window.impactPhase = DefensiveParryImpactPhase.Loop;
        Assert.That(window.Copy().DefersImpactToLoop, Is.True);
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var error), Is.True, error);
        profile.mode = DefensiveParryMode.Contact;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        profile.mode = DefensiveParryMode.TimedApproach;
        window.impactPhase = DefensiveParryImpactPhase.Hit;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        window.impactPhase = DefensiveParryImpactPhase.Loop;
        window.impactNormalized = 0f;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        window.impactNormalized = .3f;
        skill.TargetRush.loopClip.NormalizedStartTime = .4f;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        skill.TargetRush.loopClip = null;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
    }

    [Test] public void LoopHitImpactValidationUsesHitClipAndPreblendTime()
    {
        var skill = Skill(); skill.defensiveParry = RushParryProfile();
        var window = skill.defensiveParry.windows[1]; window.useImpactMarker = true;
        window.impactPhase = DefensiveParryImpactPhase.Hit; window.impactNormalized = .5f;
        Assert.That(window.Copy().DefersImpactToHit, Is.True);
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out var error), Is.True, error);
        skill.TargetRush.hitPreBlend = true; skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .1f; skill.castPointNormalized = .4f;
        window.impactNormalized = .15f;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False, "Impact before the maximum Play Hit time is unsafe for a late Loop command");
        window.impactNormalized = .5f; skill.skillClip.Events.NormalizedEndTime = .45f;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
        skill.skillClip.Events.NormalizedEndTime = float.NaN;
        window.onSuccess = DefensiveParryOutcome.ContinueSkill;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False, "Continue must identify suppressed Hitbox Steps");
        window.hitboxSteps = new[] { 3 };
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out error), Is.True, error);
        skill.defensiveParry.mode = DefensiveParryMode.Contact;
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out _), Is.False);
    }

    public IEnumerator RuntimeLoopHitImpact(bool playHit, string ending)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); skill.TargetRush.hitPreBlend = true;
        skill.TargetRush.hitPreblendMode = playHit ? SkillHitPreblendMode.PlayHit : SkillHitPreblendMode.HoldFirstPose;
        skill.TargetRush.hitBlendLeadTime = .2f; skill.TargetRush.travelDuration = .8f;
        skill.castPointNormalized = .6f;
        var user = User(); var cast = Cast(actor); var result = Start(cast, actor, target, skill, user);
        Assert.That(result.Started, Is.True);
        var state = typeof(CharacterAnimBrain).GetField("skill", Hidden).GetValue(actor.AnimBrain);
        var rushPlayback = state.GetType().GetField("rushPlayback", Hidden).GetValue(state);
        var poseField = rushPlayback.GetType().GetField("hitPose", Hidden);
        float deadline = Time.realtimeSinceStartup + 5f;
        AnimancerState pose;
        do { cast.Tick(); yield return null; pose = (AnimancerState)poseField.GetValue(rushPlayback); }
        while ((pose == null || pose.Weight < .2f) && Time.realtimeSinceStartup < deadline);
        Assert.That(pose, Is.Not.Null); Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Loop));
        float beforeTime = pose.NormalizedTime, beforeWeight = pose.Weight;
        Assert.That(cast.TryBeginTargetRushParryHit(result.RequestId + 1, .85f), Is.False);
        Assert.That(cast.TryBeginTargetRushParryHit(result.RequestId, .85f), Is.True);
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Hit));
        Assert.That(pose.NormalizedTime, Is.EqualTo(beforeTime).Within(.00001f));
        Assert.That(pose.Weight, Is.EqualTo(beforeWeight).Within(.00001f));
        Assert.That(actor.AnimBrain.RootMotion.Active, Is.False);
        var position = actor.transform.position;
        if (ending != "continue")
        {
            if (ending == "disable") actor.gameObject.SetActive(false);
            else if (ending == "rebind") { actor.AnimBrain.SetAnimProfileOverride(Keep(Object.Instantiate(actor.baseStats.animProfile))); yield return null; }
            else cast.CancelPendingCast();
            cast.Tick();
            Assert.That(poseField.GetValue(rushPlayback), Is.Null);
            Assert.That(user.StoredEnergy, Is.EqualTo(100f));
            Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
            if (ending == "disable") actor.gameObject.SetActive(true);
            yield break;
        }
        for (int i = 1; i <= 10; i++)
        {
            Assert.That(actor.AnimDriver.TryAdvanceSkillImpactApproach(result.RequestId, i / 10f, out _), Is.True);
            cast.Tick(); Evaluate(actor, 0f); yield return null;
            Assert.That(actor.transform.position, Is.EqualTo(position), "The old Rush motor must not resume in Hit");
        }
        Assert.That(pose.NormalizedTime, Is.EqualTo(.85f).Within(.00001f));
        Assert.That(pose.Weight, Is.EqualTo(1f));
        Assert.That(actor.AnimDriver.TryEndSkillApproach(result.RequestId), Is.True);
        Evaluate(actor, .2f);
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.EqualTo(1));
        Assert.That(user.StoredEnergy, Is.EqualTo(75f));
        Assert.That(poseField.GetValue(rushPlayback), Is.Null);
    }

    [TestCase(false)] [TestCase(true)]
    public void DeferredParryWaitsForStartAndForcesFirstLoop(bool near)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * (near ? 1f : 8f);
        var skill = Skill(); skill.defensiveParry = RushParryProfile();
        var window = skill.defensiveParry.windows[0];
        window.useImpactMarker = true; window.impactPhase = DefensiveParryImpactPhase.Loop; window.impactNormalized = .3f;
        window.onSuccess = DefensiveParryOutcome.ContinueSkill;
        var cast = Cast(actor); var attack = BindRushParry(actor, cast); var user = User();
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        var state = actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState; state.NormalizedTime = .2f;
        typeof(DefensiveParryAttack).GetField("acceptedWindow", Hidden).SetValue(attack, 0);
        Assert.That(CharacterPlacementFootprintUtility.TryGetColliderFootprint(actor.cc, actor.transform, out var footprint, out _), Is.True);
        Assert.That(typeof(DefensiveParryAttack).GetMethod("StartApproach", Hidden).Invoke(attack,
            new object[] { .3f, target.transform.position, Quaternion.LookRotation(Vector3.back), actor.transform.position, footprint }), Is.True);
        Assert.That(attack.IsTimedApproach, Is.True); Assert.That(attack.WindowOpen, Is.False);
        state.NormalizedTime = .9f; cast.Tick();
        Assert.That(attack.Matches(result.RequestId), Is.True, "Accepted Parry survives Start Close.");
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Start));
        Assert.That(actor.transform.position, Is.EqualTo(Vector3.zero));
        Evaluate(actor, .2f); cast.Tick();
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Loop), "An accepted deferred Impact cannot skip Loop when close.");
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
        Evaluate(actor, 1f);
        Assert.That(actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime, Is.LessThan(.01f),
            "The boundary binds Impact before a slow frame can skip the first Loop cycle.");
        Assert.That(actor.AnimDriver.TryAdvanceSkillImpactApproach(result.RequestId, 1f, out _), Is.True);
        var loopState = actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState;
        Assert.That(loopState.NormalizedTime, Is.EqualTo(.3f).Within(.001));
        var position = actor.transform.position; cast.Tick();
        Assert.That(actor.transform.position, Is.EqualTo(position), "Only Parry may move during its approach.");
        typeof(DefensiveParryAttack).GetMethod("ReleaseApproach", Hidden).Invoke(attack, null);
        actor.AnimDriver.TryEndSkillApproach(result.RequestId); cast.SetTargetRushParrySuspended(result.RequestId, false);
        cast.CancelPendingCast(); Assert.That(user.CurrentEnergy, Is.EqualTo(100f));
        Assert.That(actor.stateHub.CanMove(), Is.True);
    }

    [TestCase("cancel")] [TestCase("disable")] [TestCase("target")]
    public void DeferredParryWaitCancellationReleasesRequest(string reason)
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position = Vector3.forward * 8f;
        var skill = Skill(); var cast = Cast(actor); var user = User();
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        Assert.That(cast.TryAwaitTargetRushParryLoop(result.RequestId + 1), Is.False);
        Assert.That(cast.TryAwaitTargetRushParryLoop(result.RequestId), Is.True);
        if (reason == "cancel") cast.CancelPendingCast();
        else if (reason == "target") { target.gameObject.SetActive(false); cast.Tick(); }
        else { actor.gameObject.SetActive(false); cast.Tick(); }
        Assert.That(cast.HasPendingCast, Is.False);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f));
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
        actor.gameObject.SetActive(true); target.gameObject.SetActive(true);
        Assert.That(Start(cast, actor, target, skill, user).Started, Is.True, "No stale reservation blocks a replacement cast.");
        cast.CancelPendingCast();
    }

    [TestCase(SkillAnimationPhase.Start)] [TestCase(SkillAnimationPhase.Loop)] [TestCase(SkillAnimationPhase.Hit)]
    public void ParryWindowUsesActualPhaseAndLoopCycle(SkillAnimationPhase phase)
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position = Vector3.forward * (phase == SkillAnimationPhase.Hit ? 1f : 6f);
        var skill = Skill(); skill.defensiveParry = RushParryProfile(); var cast = Cast(actor);
        var attack = BindRushParry(actor, cast);
        var result = Start(cast, actor, target, skill, User()); Assert.That(result.Started, Is.True);
        if (phase != SkillAnimationPhase.Start) { Evaluate(actor, .2f); cast.Tick(); }
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(phase));
        var state = actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState;
        state.NormalizedTime = phase == SkillAnimationPhase.Loop ? 3.2f : .2f;
        Assert.That(attack.WindowIndex, Is.EqualTo(phase == SkillAnimationPhase.Start ? 0 : phase == SkillAnimationPhase.Loop ? 1 : 2));
        Assert.That(attack.WindowOpen, Is.True);
        var consumed = (HashSet<int>)typeof(DefensiveParryAttack).GetField("consumedWindows", Hidden).GetValue(attack);
        consumed.Add(attack.WindowIndex);
        if (phase == SkillAnimationPhase.Loop) state.NormalizedTime = 4.2f;
        Assert.That(attack.WindowOpen, Is.False, "Successful windows cannot be reused in a later Loop cycle.");
        consumed.Clear(); state.NormalizedTime = phase == SkillAnimationPhase.Loop ? 4.9f : .9f;
        Assert.That(attack.WindowOpen, Is.False);
    }

    public IEnumerator RuntimeParrySuspension(bool loop, bool cancel)
    {
        Floor(); var actor = Actor(true); var target = Actor(); target.transform.position = Vector3.forward * 8f;
        var sources = new List<NavMeshBuildSource> { new() { shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(Vector3.down * .1f, Quaternion.identity, Vector3.one), size = new Vector3(40f, .2f, 40f) } };
        var navigationData = Keep(NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(Vector3.zero, new Vector3(44f, 8f, 44f)), Vector3.zero, Quaternion.identity));
        navigation = NavMesh.AddNavMeshData(navigationData);
        var skill = Skill(); skill.TargetRush.startClip.Clip = Clip(2f); skill.TargetRush.loopClip.Clip = Clip(.5f, true);
        skill.defensiveParry = RushParryProfile(); var cast = Cast(actor); var user = User();
        // Exercise explicit Impact on a later Loop cycle, and the legacy duration path in Start.
        if (loop) { skill.defensiveParry.windows[1].useImpactMarker = true; skill.defensiveParry.windows[1].impactNormalized = .9f; }
        var attack = BindRushParry(actor, cast);
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        if (loop) { Evaluate(actor, 2.1f); cast.Tick(); }
        var state = actor.GetComponent<AnimancerComponent>().Layers[0].CurrentState;
        state.NormalizedTime = loop ? 2.2f : .2f;
        typeof(DefensiveParryAttack).GetField("acceptedWindow", Hidden).SetValue(attack, attack.WindowIndex);
        typeof(DefensiveParryAttack).GetField("acceptedWindowEnd", Hidden).SetValue(attack, .8f);
        Assert.That(typeof(DefensiveParryAttack).GetMethod("BeginApproachPlayback", Hidden).Invoke(attack, new object[] { .3f }), Is.True);
        Assert.That(CharacterPlacementFootprintUtility.TryGetColliderFootprint(actor.cc, actor.transform, out var footprint, out _), Is.True);
        var motorType = typeof(DefensiveParryAttack).Assembly.GetType("DefensiveParryApproachMotor", true);
        var motor = Activator.CreateInstance(motorType, new object[] { actor, footprint, actor.transform.position + Vector3.forward, .3f, (LayerMask)1 });
        try
        {
            for (int i = 0; i < 8; i++)
            {
                Assert.That(motorType.GetMethod("Advance").Invoke(motor, new object[] { .04f }), Is.True);
                Assert.That(typeof(DefensiveParryAttack).GetMethod("AdvanceApproachPlayback", Hidden).Invoke(attack,
                    new object[] { (float)motorType.GetProperty("Progress").GetValue(motor), false }), Is.True);
                var position = actor.transform.position; cast.Tick();
                Assert.That(actor.transform.position, Is.EqualTo(position), "Rush cannot move again while Parry owns movement.");
                Assert.That(Phase(actor, result.RequestId), Is.EqualTo(loop ? SkillAnimationPhase.Loop : SkillAnimationPhase.Start));
                Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
                yield return null;
            }
            if (loop) Assert.That(state.NormalizedTime, Is.EqualTo(2.9f).Within(.001f), "Impact belongs to the accepted Loop cycle.");
        }
        finally { motorType.GetMethod("Release").Invoke(motor, null); }
        if (cancel)
        {
            cast.CancelPendingCast(SkillCastCancelReason.Parried);
            Assert.That(user.CurrentEnergy, Is.EqualTo(100f)); Assert.That(actor.stateHub.CanMove(), Is.True);
            Assert.That(Start(cast, actor, target, skill, user).Started, Is.True);
            cast.CancelPendingCast();
        }
        else
        {
            Assert.That(actor.AnimDriver.TryEndSkillApproach(result.RequestId), Is.True);
            cast.SetTargetRushParrySuspended(result.RequestId, false);
            float deadline = Time.realtimeSinceStartup + 8f;
            while (cast.HasPendingCast && Time.realtimeSinceStartup < deadline) { cast.Tick(); yield return null; }
            Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.EqualTo(1));
            Assert.That(user.StoredEnergy, Is.EqualTo(75f));
        }
    }

    [Test]
    public void ValidationAndLegacyDefaults()
    {
        var skill = Skill(); var issues = new List<string>();
        skill.TargetRush.CollectValidationIssues(issues); Assert.That(issues, Is.Empty);
        Assert.That(skill.TargetRush.travelDuration, Is.EqualTo(1f));
        skill.TargetRush.travelDuration = float.NaN; skill.TargetRush.CollectValidationIssues(issues); Assert.That(issues, Is.Not.Empty);
        skill.TargetRush.travelDuration = 1f; skill.TargetRush.loopClip = skill.TargetRush.startClip; issues.Clear();
        skill.TargetRush.CollectValidationIssues(issues); Assert.That(issues.Any(i => i.Contains("Loop Time")), Is.True);
        var legacy = Keep(ScriptableObject.CreateInstance<SkillDefinition>()); Assert.That(legacy.UsesTargetRush, Is.False);
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip(.1f, true) };
        Assert.That(skill.ValidateExecution(SkillExecutionKind.BasicMelee, out _), Is.False);
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(3f)]
    public void InvalidDurationRejectsBeforeAcceptance(float duration)
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position = Vector3.forward * 6f;
        var skill = Skill(); skill.TargetRush.travelDuration = duration;
        var issues = new List<string>(); skill.TargetRush.CollectValidationIssues(issues);
        Assert.That(issues, Is.Not.Empty);
        var user = User(); var cast = Cast(actor); bool accepted = false;
        Physics.SyncTransforms();
        var result = cast.TryStartCast(new SkillCastRequest(new SkillInstance { def = skill }, user, actor.AnimDriver,
            primaryTarget: SkillTargetHandle.For(target), allowTargetRush: true, onAccepted: () => accepted = true));
        Assert.That(result.Started, Is.False); Assert.That(accepted, Is.False);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f)); Assert.That(cast.HasPendingCast, Is.False);
    }

    [Test]
    public void LegacySpeedIsPreservedWithoutBecomingSeconds()
    {
        var settings = JsonUtility.FromJson<SkillTargetRushSettings>("{\"speed\":6.01,\"maxDuration\":3}");
        Assert.That(settings.speed, Is.EqualTo(6.01f));
        Assert.That(settings.travelDuration, Is.EqualTo(1f));
        var copy = JsonUtility.FromJson<SkillTargetRushSettings>(JsonUtility.ToJson(settings));
        Assert.That(copy.travelDuration, Is.EqualTo(1f));
        Assert.That(copy.speed, Is.EqualTo(6.01f));
    }

    [TestCase("target")]
    [TestCase("wall")]
    [TestCase("distance")]
    [TestCase("height")]
    [TestCase("missing floor")]
    public void PreflightRefusesBeforeAcceptanceOrEnergy(string reason)
    {
        if (reason != "missing floor") Floor();
        var actor = Actor(); var target = Actor(true); target.transform.position += Vector3.forward * 6f;
        var skill = Skill(); var user = User(); var cast = Cast(actor);
        if (reason == "wall")
        {
            var wall = Keep(new GameObject("Rush wall")); wall.transform.position = Origin + Vector3.forward * 3f + Vector3.up;
            wall.AddComponent<BoxCollider>().size = new Vector3(4f, 3f, .3f);
        }
        if (reason == "distance") skill.TargetRush.maxDistance = 2f;
        if (reason == "height") target.transform.position += Vector3.up * 2f;
        Physics.SyncTransforms(); bool accepted = false;
        var result = cast.TryStartCast(new SkillCastRequest(new SkillInstance { def = skill }, user, actor.AnimDriver,
            primaryTarget: reason == "target" ? null : SkillTargetHandle.For(target), allowTargetRush: true,
            onAccepted: () => accepted = true));
        Assert.That(result.Started, Is.False); Assert.That(accepted, Is.False);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f)); Assert.That(cast.HasPendingCast, Is.False);
    }

    [Test]
    public void UnsupportedPathsNeverFallBackToImmediate()
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position += Vector3.forward * 3f;
        var skill = Skill(); var user = User(); var cast = Cast(actor); Physics.SyncTransforms();
        Assert.That(cast.TryStartCast(new SkillCastRequest(new SkillInstance { def = skill }, user, actor.AnimDriver,
            primaryTarget: SkillTargetHandle.For(target))).Started, Is.False);
        Assert.That(cast.TryStartCast(new SkillCastRequest(new SkillInstance { def = skill }, user,
            useAnimationDriver: false, allowTargetRush: true, primaryTarget: SkillTargetHandle.For(target))).Started, Is.False);
        Assert.That(actor.AnimDriver.TryPlaySkill(99, skill, .35f), Is.False);
        Assert.That(actor.AnimDriver.TryPlayChainSkill(99, skill, .35f, false, .5f), Is.False);
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NearTargetSkipsLoopAndReleasesOnceInHit(bool nested)
    {
        Floor(); var actor = Actor(nested); var target = Actor(!nested); target.transform.position += Vector3.forward;
        var skill = Skill(); var user = User(); var cast = Cast(actor); int releases = 0;
        cast.CastReleased += _ => releases++;
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Start));
        Assert.That(user.CurrentEnergy, Is.EqualTo(75f)); Assert.That(actor.AnimBrain.RootMotionActive, Is.False);
        Evaluate(actor, .2f); Assert.That(releases, Is.Zero); cast.Tick();
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Hit));
        Evaluate(actor, .3f); Evaluate(actor, .4f);
        Assert.That(releases, Is.EqualTo(1)); Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.EqualTo(1));
        Assert.That(user.StoredEnergy, Is.EqualTo(75f)); Assert.That(cast.HasPendingCast, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CancelPrefixRefundsAndAllowsNewRequest(bool loop)
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position += Vector3.forward * 6f;
        var skill = Skill(); var user = User(); var cast = Cast(actor);
        var first = Start(cast, actor, target, skill, user); Assert.That(first.Started, Is.True);
        if (loop) { Evaluate(actor, .2f); cast.Tick(); Assert.That(Phase(actor, first.RequestId), Is.EqualTo(SkillAnimationPhase.Loop)); }
        cast.CancelPendingCast(SkillCastCancelReason.Disabled);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f)); Assert.That(actor.stateHub.CanMove(), Is.True);
        Assert.That(Start(cast, actor, target, skill, user).Started, Is.True);
        actor.AnimDriver.CancelSkillCastRequest(first.RequestId);
        Assert.That(cast.HasPendingCast, Is.True, "Old request cannot cancel the new one.");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LostTargetCancelsBeforePayload(bool recycle)
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position += Vector3.forward * 6f;
        var skill = Skill(); var user = User(); var cast = Cast(actor);
        Assert.That(Start(cast, actor, target, skill, user).Started, Is.True);
        if (recycle)
        {
            target.gameObject.SetActive(false); target.gameObject.SetActive(true);
            if (!Application.isPlaying) typeof(CharacteContext).GetMethod("OnEnable", Hidden).Invoke(target, null);
        }
        else target.HealthSystem.Die();
        cast.Tick(); Assert.That(cast.HasPendingCast, Is.False);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f)); Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
    }

    [Test]
    public void PartyPlanRequiresTargetAndKeepsTheFieldAllysPosition()
    {
        Floor(); var skill = Skill(); var target = Actor();
        ((IdentityProbeContext)target).SetIdentity(AITargetIdentity.Enemy);
        target.transform.position = Vector3.forward * 6f;
        var player = Keep(new GameObject("Rush commander")).AddComponent<PlayerContext>();
        player.Targeting = player.gameObject.AddComponent<PlayerTargetingController>();
        typeof(PlayerTargetingController).GetField("owner", Hidden).SetValue(player.Targeting, player);
        var ally = Keep(new GameObject("Field rush ally")).AddComponent<AllyContext>();
        ally.transform.position = Vector3.left * 3f;
        ally.cc = ally.gameObject.AddComponent<CharacterController>();
        ally.cc.center = Vector3.up; ally.cc.height = 2f; ally.cc.radius = .35f;
        Physics.SyncTransforms();
        Assert.That(PartyCommandSkillExecution.TryCreatePlan(player, ally, skill, out _), Is.False);
        typeof(PlayerTargetingController).GetMethod("CommitTarget", Hidden).Invoke(player.Targeting, new object[] { target });
        Vector3 before = ally.transform.position;
        Assert.That(PartyCommandSkillExecution.TryCreatePlan(player, ally, skill, out var plan), Is.True);
        Assert.That(plan.IsTargetRush && plan.KeepCurrentPosition, Is.True);
        Assert.That(plan.Request, Is.Null, "Rush must not reserve a warp placement.");
        Assert.That(ally.transform.position, Is.EqualTo(before));
        Assert.That(PartyCommandSkillExecution.TryStart(plan, controlFieldAlly: false).Started, Is.False, "Helper path is unsupported.");
        Assert.That(ally.transform.position, Is.EqualTo(before));
    }

    [Test]
    public void AudioLoopsFireOncePerPhaseAndCancellationStopsOwnedSounds()
    {
        var host = Keep(new GameObject("Rush audio test"));
        var service = host.AddComponent<AudioService>();
        var cue = Keep(ScriptableObject.CreateInstance<AudioCue>());
        cue.variations.Add(new AudioCue.Variation { clip = Keep(AudioClip.Create("Rush test", 44100, 1, 44100, false)),
            weight = 1f, volumeMultiplier = 1f, pitchMultiplier = 1f });
        var track = new AnimationAudioTrack();
        track.cues.Add(new AnimationAudioCue { cue = cue, action = AnimationAudioCue.Action.StartLoop, loopKey = "travel", normalizedTime = .1f });
        track.cues.Add(new AnimationAudioCue { cue = cue, action = AnimationAudioCue.Action.OneShot, normalizedTime = .2f, followCaster = false });
        var session = new AnimationAudioSession(host.transform, service);
        var active = (IList)typeof(AudioService).GetField("_activePlaybacks", Hidden).GetValue(service);
        try
        {
            session.BeginPhase(track); session.Sample(0f, .5f); Assert.That(active.Count, Is.EqualTo(2));
            session.Sample(0f, .5f); Assert.That(active.Count, Is.EqualTo(2));
            session.BeginPhase(null); Assert.That(active.Count, Is.EqualTo(1), "Phase exit preserves one-shot lifetime.");
            session.End(true); Assert.That(active.Count, Is.Zero);
            session.BeginPhase(track); session.Sample(0f, .5f);
            session.End(false); Assert.That(active.Count, Is.EqualTo(1));
        }
        finally { session.End(true); }
    }

    [Test]
    public void DraftKeepsMainAndSeparatesPhaseAudioAndMarkers()
    {
        var skill = Skill(); folder = "Assets/_RushTests_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", folder.Substring(7));
        AssetDatabase.CreateAsset(skill, folder + "/Skill.asset");
        foreach (var clip in new[] { skill.skillClip.Clip, skill.TargetRush.startClip.Clip, skill.TargetRush.loopClip.Clip }) AssetDatabase.AddObjectToAsset(clip, skill);
        AssetDatabase.AddObjectToAsset(skill.Component<SkillArchitectureProbePayload>(), skill);
        AssetDatabase.AddObjectToAsset(skill.payload, skill); EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var draft = Keep(AnimationTimelineDraftSession.Create(skill, "main"));
        CollectionAssert.AreEqual(new[] { "rush.start", "rush.loop", "main" }, AnimationVfxTimelineSourceFactory.GetEntries(skill).Select(e => e.Id));
        var start = draft.Source("rush.start"); var loop = draft.Source("rush.loop"); var hit = draft.Source("main");
        Assert.That(start.Lanes, Is.Empty); Assert.That(loop.Lanes, Is.Empty); Assert.That(hit.Lanes.Count, Is.GreaterThan(0));
        var marker = StringAsset.Find(CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx), out _);
        draft.Add(start, .2f, marker); draft.Add(loop, .3f, marker); draft.Add(hit, .4f, marker);
        Undo.IncrementCurrentGroup(); draft.Record(start, "Audio test");
        ((IAnimationAudioTimelineSource)start).AudioTrack.cues.Add(new AnimationAudioCue { action = AnimationAudioCue.Action.StopLoop, loopKey = "rush" });
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(((IAnimationAudioTimelineSource)draft.Source("rush.start")).AudioTrack.cues, Is.Empty);
        Undo.PerformRedo();
        Assert.That(((IAnimationAudioTimelineSource)draft.Source("rush.start")).AudioTrack.cues.Count, Is.EqualTo(1));
        Assert.That(draft.Commit(out var error), Is.True, error);
        Assert.That(skill.TargetRush.startAudio.cues.Count, Is.EqualTo(1)); Assert.That(skill.SkillAudio.cues, Is.Empty);
        Assert.That(skill.skillClip.Events[0].normalizedTime, Is.EqualTo(.4f));
        var next = Keep(AnimationTimelineDraftSession.Create(skill, "main"));
        next.Record(next.Source(), "unsaved"); next.Working(skill).TargetRush.travelDuration = .8f;
        Assert.That(skill.TargetRush.travelDuration, Is.EqualTo(1f));
        skill.TargetRush.travelDuration = .9f; Assert.That(next.HasConflict, Is.True); Assert.That(next.Commit(out _), Is.False);
    }

    public IEnumerator RuntimeDuration(float distance, float duration, bool moving, bool locked)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * distance;
        var skill = Skill(); skill.TargetRush.travelDuration = duration;
        skill.TargetRush.mode = locked ? SkillTargetRushMode.LockedPosition : SkillTargetRushMode.FollowTarget;
        // The obsolete speed must have no effect on arrival time.
        skill.TargetRush.speed = .01f;
        var user = User(); var cast = Cast(actor); var result = Start(cast, actor, target, skill, user);
        Assert.That(result.Started, Is.True);
        float deadline = Time.realtimeSinceStartup + 10f;
        while (Phase(actor, result.RequestId) == SkillAnimationPhase.Start && Time.realtimeSinceStartup < deadline)
        { cast.Tick(); yield return null; }
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Loop));
        float elapsed = 0f, largestFrame = 0f;
        while (Phase(actor, result.RequestId) == SkillAnimationPhase.Loop && Time.realtimeSinceStartup < deadline)
        {
            float dt = actor.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
            elapsed += dt; largestFrame = Mathf.Max(largestFrame, dt);
            if (moving) { target.transform.position += Vector3.right * dt; Physics.SyncTransforms(); }
            cast.Tick();
            Vector3 once = actor.transform.position; cast.Tick(); Assert.That(actor.transform.position, Is.EqualTo(once));
            Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
            if (Phase(actor, result.RequestId) == SkillAnimationPhase.Loop) yield return null;
        }
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Hit));
        Assert.That(elapsed, Is.InRange(duration - .02f, duration + largestFrame + .02f));
        Vector3 endpoint = locked ? Vector3.forward * (distance - skill.TargetRush.stoppingDistance) :
            target.transform.position - actor.transform.forward * skill.TargetRush.stoppingDistance;
        Assert.That(Vector3.ProjectOnPlane(actor.transform.position - endpoint, Vector3.up).magnitude, Is.LessThan(.02f));
        Evaluate(actor, .3f); Evaluate(actor, .4f);
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.EqualTo(1));
        Assert.That(user.StoredEnergy, Is.EqualTo(75f));
    }

    public IEnumerator RuntimeTravel(bool locked, bool nested) => Travel(locked, nested, false);
    public IEnumerator RuntimeBodyTravel() => Travel(false, true, true);
    IEnumerator Travel(bool locked, bool nested, bool body)
    {
        Floor(); var actor = Actor(nested); var target = Actor(!nested); target.transform.position += Vector3.forward * 7f;
        if (body)
        {
            var sources = new List<NavMeshBuildSource> { new() { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Vector3.down * .1f, Quaternion.identity, Vector3.one), size = new Vector3(40f, .2f, 40f) } };
            var data = Keep(NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(Vector3.zero, new Vector3(44f, 8f, 44f)), Vector3.zero, Quaternion.identity));
            navigation = NavMesh.AddNavMeshData(data);
            Object.DestroyImmediate(actor.cc); actor.cc = null;
            actor.ColliderRefs = actor.gameObject.AddComponent<CharacterColliderRefs>();
            var capsule = actor.gameObject.AddComponent<CapsuleCollider>(); capsule.center = Vector3.up; capsule.radius = .35f; capsule.height = 2f;
            actor.ColliderRefs.CharacterPositionCollider = capsule;
            actor.rb = actor.gameObject.AddComponent<Rigidbody>(); actor.rb.isKinematic = true;
            actor.gameObject.AddComponent<NavMeshAgent>(); actor.ResolveReferences();
        }
        var skill = Skill(); skill.TargetRush.mode = locked ? SkillTargetRushMode.LockedPosition : SkillTargetRushMode.FollowTarget;
        var user = User(); var cast = Cast(actor); var result = Start(cast, actor, target, skill, user);
        Assert.That(result.Started, Is.True, $"start refused; energy={user.CurrentEnergy}; actor={actor.transform.position}; target={target.transform.position}; alive={target.HealthSystem.IsAlive}");
        string cancelled = "none";
        cast.CastCancelled += (_, reason) => cancelled = reason.ToString();
        float deadline = Time.realtimeSinceStartup + 10f; bool shifted = false; float maxLoop = 0f;
        while (cast.HasPendingCast && Time.realtimeSinceStartup < deadline)
        {
            cast.Tick();
            if (actor.AnimDriver.TryGetSkillAnimationPhase(result.RequestId, out var phase, out var time) && phase == SkillAnimationPhase.Loop)
            {
                maxLoop = Mathf.Max(maxLoop, time);
                if (!shifted) { target.transform.position += Vector3.right * 3f; shifted = true; Physics.SyncTransforms(); }
            }
            Vector3 once = actor.transform.position; cast.Tick(); Assert.That(actor.transform.position, Is.EqualTo(once));
            yield return null;
        }
        Assert.That(maxLoop, Is.GreaterThan(1f), $"cancel={cancelled}; pending={cast.HasPendingCast}; actor={actor.transform.position}; target={target.transform.position}; timeScale={Time.timeScale}");
        var payload = skill.Component<SkillArchitectureProbePayload>();
        Assert.That(payload.Executions, Is.EqualTo(1)); Assert.That(user.StoredEnergy, Is.EqualTo(75f));
        Assert.That(actor.transform.position.x - Origin.x, locked ? Is.EqualTo(0f).Within(.05f) : Is.GreaterThan(1f));
        Assert.That(Vector3.Dot(payload.LastContext.AimDirection, actor.transform.forward), Is.GreaterThan(.99f));
        actor.AnimDriver.CancelSkillCastRequest(result.RequestId);
        if (body) Assert.That(actor.MovementMotor.IsAgentTransformSuspended, Is.False);
    }

    public IEnumerator RuntimeClock()
    {
        Floor(); var actor = Actor(); var target = Actor(); target.transform.position = Vector3.forward * 7f;
        var skill = Skill(); var cast = Cast(actor); var result = Start(cast, actor, target, skill, User());
        Assert.That(result.Started, Is.True);
        float deadline = Time.realtimeSinceStartup + 15f;
        while (Phase(actor, result.RequestId) == SkillAnimationPhase.Start && Time.realtimeSinceStartup < deadline)
        { cast.Tick(); yield return null; }
        pauseToken = GlobalTimeScaleManager.Instance.AcquirePauseToken();
        Vector3 paused = actor.transform.position;
        for (int i = 0; i < 3; i++) { cast.Tick(); yield return null; Assert.That(actor.transform.position, Is.EqualTo(paused)); }
        GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken); pauseToken = 0;
        slowToken = TimeSlowManager.Instance.BeginPresentationSlow(.5f);
        previousMaximumDelta = Time.maximumDeltaTime; Time.maximumDeltaTime = .02f;
        int frames = 0;
        while (cast.HasPendingCast && Time.realtimeSinceStartup < deadline)
        {
            Vector3 before = actor.transform.position; cast.Tick();
            float distance = Vector3.ProjectOnPlane(actor.transform.position - before, Vector3.up).magnitude;
            float speed = (7f - skill.TargetRush.stoppingDistance) / skill.TargetRush.travelDuration;
            Assert.That(distance, Is.LessThanOrEqualTo(speed * TimeSlowManager.Instance.WorldDeltaTime + .01f));
            if (frames++ < 3) System.Threading.Thread.Sleep(80);
            yield return null;
        }
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.EqualTo(1));
        actor.AnimDriver.CancelSkillCastRequest(result.RequestId);
    }

    public IEnumerator RuntimeHitbox(bool dodge)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 6f;
        ((IdentityProbeContext)actor).SetIdentity(AITargetIdentity.Player);
        ((IdentityProbeContext)target).SetIdentity(AITargetIdentity.Enemy);
        var skill = (SkillDefinition)typeof(MeleeSkillIntegrationTests).GetMethod("MakeSkill", Hidden).Invoke(rigs, new object[] { false });
        skill.skillClip.Clip = Clip(1f); skill.baseDamage = 10f; skill.damageCoefficient = 0f;
        skill.TargetRush.enabled = true; skill.TargetRush.mode = SkillTargetRushMode.LockedPosition;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip(.15f), FadeDuration = 0f };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip(.1f, true) };
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        typeof(PrefabHitboxSkillPayloadDef).GetField("showDamageNumbers", Hidden).SetValue(payload, false);
        var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = "Strike", Anchor = SkillHitboxLayoutData.AnchorSpace.CasterRoot };
        group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { Type = SkillHitboxLayoutData.HitBoxType.Box,
            Center = new Vector3(0f, 1f, 1.5f), Size = new Vector3(1f, 2f, 2f) });
        payload.ReplaceHitboxLayoutGroups(new List<SkillHitboxLayoutData.HitBoxGroupData> { group });
        var user = actor.GetComponentInChildren<ProbeSkillUserBehaviour>(); var cast = Cast(actor);
        int committed = 0; cast.CastCommitted += _ => committed++;
        int damageHits = 0; float receivedDamage = 0f;
        target.HealthSystem.DamageTaken += (damage, _) => { damageHits++; receivedDamage += damage; };
        var result = Start(cast, actor, target, skill, user); Assert.That(result.Started, Is.True);
        bool shifted = false; float deadline = Time.realtimeSinceStartup + 10f;
        while (actor.AnimDriver.TryGetSkillAnimationPhase(result.RequestId, out var phase, out _) && Time.realtimeSinceStartup < deadline)
        {
            if (phase != SkillAnimationPhase.Hit) Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(1000f));
            if (dodge && phase == SkillAnimationPhase.Loop && !shifted)
            { target.transform.position += Vector3.right * 4f; shifted = true; Physics.SyncTransforms(); }
            cast.Tick(); yield return null;
        }
        Assert.That(committed, Is.EqualTo(1));
        Assert.That(damageHits, Is.EqualTo(dodge ? 0 : 1));
        if (!dodge) Assert.That(receivedDamage, Is.GreaterThan(0f).And.LessThanOrEqualTo(10f));
        Assert.That(target.HealthSystem.currentHealth, Is.EqualTo(1000f - receivedDamage).Within(.001f));
    }

    public IEnumerator RuntimeCancellation(string reason)
    {
        Floor(); var actor = Actor(); var target = Actor(true); target.transform.position = Vector3.forward * 7f;
        var skill = Skill(); var user = User(); var cast = Cast(actor);
        var result = Start(cast, actor, target, skill, user);
        Assert.That(result.Started, Is.True);
        float deadline = Time.realtimeSinceStartup + 10f;
        while (Phase(actor, result.RequestId) == SkillAnimationPhase.Start && Time.realtimeSinceStartup < deadline)
        { cast.Tick(); yield return null; }
        Assert.That(Phase(actor, result.RequestId), Is.EqualTo(SkillAnimationPhase.Loop));
        if (reason == "wall")
        {
            var wall = Keep(new GameObject("New obstacle"));
            wall.transform.position = actor.transform.position + Vector3.forward + Vector3.up;
            wall.AddComponent<BoxCollider>().size = new Vector3(4f, 3f, .25f);
        }
        else if (reason == "gap") Object.DestroyImmediate(objects.OfType<GameObject>().First(o => o.name == "Rush test floor"));
        else if (reason == "target death") target.HealthSystem.Die();
        else if (reason == "pool") { target.gameObject.SetActive(false); target.gameObject.SetActive(true); }
        else if (reason == "disable") actor.gameObject.SetActive(false);
        else if (reason == "rebind") actor.AnimBrain.SetAnimProfileOverride(Keep(Object.Instantiate(actor.baseStats.animProfile)));
        Physics.SyncTransforms();
        while (cast.HasPendingCast && Time.realtimeSinceStartup < deadline) { cast.Tick(); yield return null; }
        Assert.That(cast.HasPendingCast, Is.False);
        Assert.That((skill.Component<SkillArchitectureProbePayload>()).Executions, Is.Zero);
        Assert.That(user.CurrentEnergy, Is.EqualTo(100f));
        if (reason == "disable") actor.gameObject.SetActive(true);
        Assert.That(actor.stateHub.CanMove(), Is.True);
    }
}
