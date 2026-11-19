#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using Animancer;
using NUnit.Framework;
using UnityEngine;

public sealed class DefensiveParryRangeTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    CharacterAnimBrainSmokeTests animation;
    CharacterAnimBrain brain;
    GameObject casterObject, playerObject;
    EnemyContext caster;
    PlayerContext player;
    DefensiveParryAttack attack;
    SkillDefinition skill;
    int request;
    DefensiveParryActorProfile guardSettings;
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Hidden).SetValue(target, value);
    static void Call(object target, string method) => target.GetType().GetMethod(method, Hidden).Invoke(target, null);

    [SetUp] public void SetUp()
    {
        animation = new CharacterAnimBrainSmokeTests(); animation.SetUp();
        var rig = typeof(CharacterAnimBrainSmokeTests).GetMethod("CreateRig", Hidden)
            .Invoke(animation, new object[] { null, true });
        brain = (CharacterAnimBrain)rig.GetType().GetField("Brain").GetValue(rig);
        casterObject = new GameObject("Range test caster");
        casterObject.transform.position = new Vector3(16000, 0, 16000);
        brain.transform.SetParent(casterObject.transform, false);
        caster = casterObject.AddComponent<EnemyContext>();
        caster.HealthSystem = casterObject.AddComponent<HealthSystem>();
        caster.HealthSystem.enabled = false;
        attack = casterObject.AddComponent<DefensiveParryAttack>();
        Set(attack, "ctx", caster); caster.AnimBrain = brain;
        playerObject = new GameObject("Range test player");
        player = playerObject.AddComponent<PlayerContext>();
        player.HealthSystem = playerObject.AddComponent<HealthSystem>();
        player.HealthSystem.enabled = false;
        player.interruptionCommand = playerObject.AddComponent<InterruptionCommandController>();
        player.interruptionCommand.defensiveParryEnabled = true;
        player.stateHub = playerObject.AddComponent<StateHub>();
        Call(player.stateHub, "Awake");
        Set(player.interruptionCommand, "playerContext", player);
        CharacterContextRegistry.Register(player);
        skill = ScriptableObject.CreateInstance<SkillDefinition>();
        skill.skillClip = ((SkillDefinition)rig.GetType().GetField("Skill").GetValue(rig)).skillClip;
        skill.defensiveParry = new SkillDefensiveParrySettings { commandRange = 8f, worldLayers = 0,
            windows = new[] {
                new DefensiveParryWindow { startNormalized = 0f, endNormalized = .3f, hitboxSteps = new[] { 0 } },
                new DefensiveParryWindow { startNormalized = .5f, endNormalized = .8f, hitboxSteps = new[] { 1 } }
            } };
        Move(9f);
        BeginCast();
    }

    [TearDown] public void TearDown()
    {
        if (player != null) CharacterContextRegistry.Unregister(player);
        Object.DestroyImmediate(casterObject); Object.DestroyImmediate(playerObject);
        Object.DestroyImmediate(skill);
        Object.DestroyImmediate(guardSettings);
        animation?.TearDown();
    }

    void Move(float distance) => player.transform.position = caster.transform.position + Vector3.forward * distance;
    void BeginCast()
    {
        brain.CancelSkillCastRequest(request);
        Assert.IsTrue(brain.TryPlaySkill(++request, skill, 0f));
        // Freeze only clip time; disabling the Brain tears down its playback binding in Play Mode.
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.Speed = 0f;
        typeof(DefensiveParryAttack).GetMethod("OnCastStarted", Hidden).Invoke(attack, new object[] {
            new ActiveSkillCastInfo(request, null, skill, null, null, 0f, true, false, "Targeted offer test", primaryTarget: SkillTargetHandle.For(player)) });
        Assert.IsTrue(attack.WindowOpen);
    }
    void Tick() => Call(attack, "Update");
    void AssertReady() => Assert.IsTrue(attack.CanAcceptCommand(player), attack.DescribeParryCommand(player));
    int OfferCount => ((ICollection)typeof(InterruptionCommandController).GetField("parryOffers", Hidden)
        .GetValue(player.interruptionCommand)).Count;

    [Test] public void LegacyRangeDoesNotLimitEntryOrReentry()
    {
        foreach (float distance in new[] { 9f, 8f, 7f, 8.01f, 12f, 7f })
        { Move(distance); Tick(); AssertReady(); }
        attack.commandRange = 0f;
        skill.defensiveParry.commandRange = 0f;
        Assert.IsTrue(skill.defensiveParry.IsConfigured);
        AssertReady();
        Assert.AreEqual(1, OfferCount);
    }

    [Test] public void WindowDistanceControlsBoundaryReentryAndNextWindow()
    {
        skill.defensiveParry.windows[0].maxCommandDistance = 8f;
        skill.defensiveParry.windows[1].maxCommandDistance = 12f;
        foreach (var mode in new[] { DefensiveParryMode.Contact, DefensiveParryMode.TimedApproach })
        {
            skill.defensiveParry.mode = mode;
            brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = 0f;
            Move(8f); AssertReady();
            Move(8.01f); Assert.IsFalse(attack.CanAcceptCommand(player));
            Assert.That(attack.DescribeParryCommand(player), Does.Contain("Outside Parry window command distance"));
            Assert.AreEqual(1, OfferCount);
            attack.commandRange = 100f; skill.defensiveParry.commandRange = 100f;
            Assert.IsFalse(attack.CanAcceptCommand(player));
            Move(7f); AssertReady();
            Move(10f);
            brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
            AssertReady();
        }
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = 0f;
        skill.defensiveParry.mode = DefensiveParryMode.Cooperative;
        Move(8.01f);
        Assert.That(attack.DescribeParryCommand(player), Does.Contain("Outside Parry window command distance"));
        Move(8f);
        Assert.That(attack.DescribeParryCommand(player), Does.Contain("Waiting for bound hitbox damage snapshot"));
    }

    [Test] public void WindowDistanceDraftCopyValidationAndSnapshotUpgrade()
    {
        var draft = DefensiveParryTimelineSession.Create(skill);
        try
        {
            Assert.IsFalse(draft.IsDirty);
            draft.SetCommandDistance(0, 6f);
            Assert.IsTrue(draft.IsDirty);
            Assert.AreEqual(0f, skill.defensiveParry.windows[0].maxCommandDistance);
            Assert.AreEqual(6f, draft.windows[0].Copy().maxCommandDistance);
            UnityEditor.Undo.FlushUndoRecordObjects(); UnityEditor.Undo.PerformUndo();
            Assert.AreEqual(0f, draft.windows[0].maxCommandDistance);
            draft.SetCommandDistance(0, float.NaN);
            Assert.That(draft.ValidationError, Does.Contain("Max Parry Distance"));
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
                Assert.IsFalse(new DefensiveParryWindow { maxCommandDistance = invalid }.IsValid);
            var json = UnityEngine.JsonUtility.ToJson(new DefensiveParryWindow());
            var old = json.Replace(",\"customPosition\":" + JsonUtility.ToJson(new ParryPositionSettings()), "")
                .Replace(",\"maxCommandDistance\":0.0", "").Replace(",\"maxCommandDistance\":0", "");
            Assert.AreEqual(json, DefensiveParryTimelineSession.UpgradeImpactPhaseSnapshot(old));
            draft.Reload(); Assert.IsFalse(draft.IsDirty); Assert.IsFalse(draft.HasConflict);
            skill.defensiveParry.windows = System.Array.Empty<DefensiveParryWindow>();
            draft.Reload(); draft.SetCommandDistance(0, 4f); draft.ApplyTo(skill);
            Assert.AreEqual(4f, skill.defensiveParry.windows[0].maxCommandDistance);
            draft.Reload(); Assert.IsFalse(draft.IsDirty);
            Assert.AreEqual(4f, draft.windows[0].maxCommandDistance);
        }
        finally { Object.DestroyImmediate(draft); }
    }

    [Test] public void ContactLaneAndFloorRejectOnlyWhileOutside()
    {
        Move(7f); Tick(); AssertReady();
        player.transform.position += Vector3.right * 10f;
        Assert.IsFalse(attack.CanAcceptCommand(player));
        Move(7f); AssertReady();
        player.transform.position += Vector3.up * 2f;
        Assert.IsFalse(attack.CanAcceptCommand(player));
        Move(7f); AssertReady();
    }

    [Test] public void WindowGapKeepsOfferButDoesNotAllowInput()
    {
        Move(7f); Tick(); AssertReady();
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .4f;
        Tick(); Assert.AreEqual(1, OfferCount); Assert.IsFalse(attack.CanAcceptCommand(player));
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
        Tick(); Assert.AreEqual(1, attack.WindowIndex); AssertReady();
    }

    [Test] public void PlayerNewLifeRequiresANewTargetedCast()
    {
        Move(7f); Tick(); AssertReady();
        typeof(CharacteContext).GetField("_lifeGeneration", Hidden).SetValue(player, player.LifeGeneration + 1);
        Tick(); Assert.IsFalse(attack.CanAcceptCommand(player)); Assert.AreEqual(0, OfferCount);
        BeginCast(); Tick(); AssertReady(); Assert.AreEqual(1, OfferCount);
    }

    [Test] public void MissingOrDifferentTargetCannotRequestParry()
    {
        Move(7f); Tick();
        var otherObject = new GameObject("Non-target Player");
        try
        {
            var other = otherObject.AddComponent<PlayerContext>();
            Assert.AreEqual(InterruptionCommandResult.NoValidTarget, attack.RequestParry(other));
            Set(attack, "parryTarget", SkillTargetHandle.None);
            Tick(); Assert.AreEqual(0, OfferCount);
            Assert.AreEqual(InterruptionCommandResult.NoValidTarget, attack.RequestParry(player));
        }
        finally { Object.DestroyImmediate(otherObject); }
    }

    [Test] public void ReceiverReenableAndReplacementRestoreOnlyCurrentOffer()
    {
        Move(7f); Tick(); Assert.AreEqual(1, OfferCount);
        var old = player.interruptionCommand;
        old.enabled = false; Call(old, "OnDisable"); Tick(); Assert.AreEqual(0, OfferCount);
        old.enabled = true; Tick(); Tick(); Assert.AreEqual(1, OfferCount);
        var child = new GameObject("Replacement receiver"); child.transform.SetParent(player.transform);
        var next = child.AddComponent<InterruptionCommandController>();
        Set(next, "playerContext", player); next.defensiveParryEnabled = true;
        player.interruptionCommand = next;
        Tick(); Assert.AreEqual(1, OfferCount);
        Assert.AreEqual(0, ((ICollection)typeof(InterruptionCommandController).GetField("parryOffers", Hidden).GetValue(old)).Count);
    }

    [Test] public void CancelledPlaybackAndStaleWithdrawalCannotAffectNextCast()
    {
        Move(7f); Tick(); int oldRequest = request;
        var oldTarget = (SkillTargetHandle)typeof(DefensiveParryAttack).GetField("parryTarget", Hidden).GetValue(attack);
        brain.CancelSkillCastRequest(request); Tick(); Assert.AreEqual(0, OfferCount);
        BeginCast(); Tick(); AssertReady();
        typeof(InterruptionCommandController).GetMethod("UnregisterParryOffer", Hidden)
            .Invoke(player.interruptionCommand, new object[] { attack, oldRequest, caster.LifeGeneration });
        typeof(DefensiveParryAttack).GetMethod("OnOfferCastCancelled", Hidden).Invoke(attack, new object[] {
            new ActiveSkillCastInfo(oldRequest, null, skill, null, null, 0f, false, false, "old", primaryTarget: oldTarget),
            SkillCastCancelReason.Disabled });
        Assert.AreEqual(1, OfferCount); AssertReady();
    }

    [Test] public void BlockedLineOfSightDoesNotConsumeOffer()
    {
        Move(7f); Tick();
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.layer = 31; wall.transform.position = caster.transform.position + new Vector3(0, 1, 3);
            wall.transform.localScale = new Vector3(5, 3, 1); attack.worldLayers = 1 << 31;
            Physics.SyncTransforms(); Assert.IsFalse(attack.CanAcceptCommand(player));
            wall.SetActive(false); Physics.SyncTransforms(); AssertReady(); Assert.AreEqual(1, OfferCount);
        }
        finally { Object.DestroyImmediate(wall); }
    }

    void EnableSelfGuard()
    {
        playerObject.AddComponent<SkillUserSystem>();
        player.SkillManager = playerObject.AddComponent<CharacterSkillManager>();
        var rig = typeof(CharacterAnimBrainSmokeTests).GetMethod("CreateRig", Hidden).Invoke(animation,
            new object[] { new System.Action<CharacterAnimProfileSO>(p => {
                p.parry.beginClip = skill.skillClip.Clip;
                p.parry.impactClip = skill.skillClip.Clip;
            }), true });
        player.AnimBrain = (CharacterAnimBrain)rig.GetType().GetField("Brain").GetValue(rig);
        player.AnimBrain.transform.SetParent(player.transform, false);
        Call(player.AnimBrain, "Update");
        player.AnimDriver = playerObject.AddComponent<CharacterAnimDriver>();
        Set(player.AnimDriver, "CTX", player); Set(player.AnimDriver, "brain", player.AnimBrain);
        Set(player.AnimDriver, "hub", player.stateHub);
        player.cc = playerObject.AddComponent<CharacterController>();
        player.cc.center = Vector3.up; player.cc.height = 2f; player.cc.radius = .3f;
        player.FieldAllyMember = playerObject.AddComponent<FieldAllyMember>();
        Set(player.FieldAllyMember, "actorContext", player);
        Set(player.FieldAllyMember, "actorRoot", player.transform);
        Set(player.FieldAllyMember, "actorRole", ChainActorRole.Player);
        guardSettings = ScriptableObject.CreateInstance<DefensiveParryActorProfile>();
        player.DefensiveParry = playerObject.AddComponent<DefensiveParryController>();
        Set(player.DefensiveParry, "ctx", player);
        player.DefensiveParry.member = player.FieldAllyMember;
        player.DefensiveParry.defaultSettings = guardSettings;
        Assert.IsTrue(attack.CanRequestParry(player), player.DefensiveParry.DescribeParryReadiness(player, attack));
    }

    [Test] public void ReadySelectionPinsUntilWindowOrEligibilityEnds()
    {
        Move(7f); Tick(); EnableSelfGuard();
        var other = new DefensiveParryRangeTests();
        try
        {
            other.SetUp();
            other.caster.transform.position = caster.transform.position + Vector3.forward * 3f;
            Set(other.attack, "parryTarget", SkillTargetHandle.For(player)); other.Tick();
            Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out var selected));
            Assert.AreSame(other.attack, selected, "First selection uses estimated time to impact.");
            other.caster.transform.position = caster.transform.position - Vector3.forward * 4f;
            Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out selected));
            Assert.AreSame(other.attack, selected, "A faster new candidate cannot steal a ready selection.");
            other.brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .4f;
            Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out selected));
            Assert.AreSame(attack, selected, "Window end releases selection.");
            other.brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
            other.caster.transform.position = caster.transform.position + Vector3.forward * 3f;
            Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out selected));
            Assert.AreSame(attack, selected);
            brain.CancelSkillCastRequest(request);
            Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out selected));
            Assert.AreSame(other.attack, selected);
        }
        finally { other.TearDown(); }
    }

    [Test] public void CueAndInputShareReadinessAndNeverShowUnavailableWarning()
    {
        Move(7f); Tick(); EnableSelfGuard();
        var cue = playerObject.AddComponent<DefensiveParryReadyCue>();
        Call(cue, "OnEnable");
        Call(cue, "LateUpdate");
        Assert.IsTrue(cue.IsReady); Assert.AreSame(attack, cue.ReadyAttack);
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .4f;
        Call(cue, "LateUpdate");
        Assert.IsFalse(cue.IsReady); Assert.IsNull(cue.ThreatAttack); Assert.IsFalse(cue.IsVisible);
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
        var reservation = new object(); Assert.IsTrue(player.FieldAllyMember.TryReserve(reservation));
        Call(cue, "LateUpdate"); Assert.IsFalse(cue.IsReady); Assert.IsFalse(cue.IsVisible);
        player.FieldAllyMember.ReleaseReservation(reservation);
        Call(cue, "LateUpdate"); Assert.IsTrue(cue.IsReady);
        Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out var selected));
        Assert.AreSame(cue.ReadyAttack, selected);
    }

    [Test] public void ConsumedWindowCannotBeSelectedAgain()
    {
        Move(7f); Tick(); EnableSelfGuard();
        Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
        var consumed = (System.Collections.Generic.HashSet<int>)typeof(DefensiveParryAttack).GetField("consumedWindows", Hidden).GetValue(attack);
        consumed.Add(0);
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
        Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .2f;
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
    }

    void BeginConfirmedRecovery()
    {
        Move(7f); Tick(); EnableSelfGuard();
        skill.defensiveParry.windows[0].onSuccess = DefensiveParryOutcome.ContinueSkill;
        Assert.AreEqual(InterruptionCommandResult.Success, attack.RequestParry(player));
        typeof(DefensiveParryAttack).GetMethod("CompleteParry", Hidden)
            .Invoke(attack, new object[] { player.DefensiveParry });
        Assert.AreEqual(1, attack.SuccessCount);
        Assert.IsTrue(player.DefensiveParry.IsExecuting);
    }

    [Test] public void ConfirmedRecoveryCanChainOnlyIntoTheNextOpenWindow()
    {
        BeginConfirmedRecovery();
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _), "No repeat in consumed window");
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .4f;
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _), "No input in gap");
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
        Tick();
        Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out var selected),
            player.DefensiveParry.DescribeParryReadiness(player, attack));
        Assert.AreSame(attack, selected);
        Assert.IsTrue(player.DefensiveParry.IsExecuting, "Readiness must not cancel recovery");
        Assert.AreEqual(1, attack.SuccessCount);
        Assert.AreEqual(InterruptionCommandResult.Success, player.interruptionCommand.TryExecuteInterruptionCommand());
        Assert.IsTrue(player.DefensiveParry.IsReadyFor(attack, request), "New guard replaces recovery");
        Assert.IsFalse(attack.CanAcceptCommand(player), "Do not restart an unconfirmed guard");
    }

    [Test] public void RecoveryReadinessPreservesOtherOwnersControlLocks()
    {
        BeginConfirmedRecovery();
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
        int token = player.stateHub.AcquireExternalControlBlockToken(ControlBlockFlags.Move, "Other owner");
        try
        {
            Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
            Assert.IsTrue(player.DefensiveParry.IsExecuting);
        }
        finally { player.stateHub.ReleaseExternalControlBlockToken(token); }
        Assert.IsTrue(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
        player.stateHub.SetStatusEffectControlState(ControlBlockFlags.Skill, true);
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
    }

    [Test] public void UnconfirmedGuardCannotChainEvenWhenNextWindowOpens()
    {
        Move(7f); Tick(); EnableSelfGuard();
        skill.defensiveParry.windows[0].onSuccess = DefensiveParryOutcome.ContinueSkill;
        Assert.AreEqual(InterruptionCommandResult.Success, attack.RequestParry(player));
        brain.GetComponent<AnimancerComponent>().Layers[0].CurrentState.NormalizedTime = .5f;
        Assert.IsFalse(player.interruptionCommand.TrySelectDefensiveParryAttack(out _));
        Assert.IsTrue(player.DefensiveParry.IsExecuting);
        Assert.AreEqual(0, attack.SuccessCount);
    }

    public IEnumerator RuntimeExitWithoutInput()
    {
        Move(7f); yield return null; yield return null; AssertReady();
        Move(12f); yield return null; yield return null; AssertReady();
        Move(7f); yield return null; yield return null; AssertReady(); Assert.AreEqual(1, OfferCount);
        brain.CancelSkillCastRequest(request); yield return null;
        Assert.IsFalse(attack.CanAcceptCommand(player)); Assert.AreEqual(0, OfferCount);
        BeginCast(); yield return null; AssertReady();
    }
}
#endif
