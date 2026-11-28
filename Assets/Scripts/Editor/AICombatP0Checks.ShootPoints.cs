using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AICombatP0Checks
{
    const string TrainingBossPath = "Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab";

    EnemyContext SpawnTrainingBoss(float targetDistance)
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        opponent.transform.position = origin + Vector3.forward * targetDistance;
        return Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TrainingBossPath),
            origin, Quaternion.identity)).GetComponent<EnemyContext>();
    }

    IEnumerator EarnTrainingAction07(EnemyContext boss)
    {
        var tree = boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>();
        var manager = boss.SkillManager;
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(9, out var special));
        var requests = new HashSet<int>();
        int[] countedSlots = { 0, 1, 4, 5, 6, 7 };
        int countAtFirstSpecial = -1;
        void Committed(ActiveSkillCastInfo cast)
        {
            if (countedSlots.Any(slot => manager.AutonomousSlots[slot].runtimeSkill == cast.RuntimeSkill))
                requests.Add(cast.RequestId);
        }
        void Started(ActiveSkillCastInfo cast)
        {
            if (cast.SkillDef == special && countAtFirstSpecial < 0) countAtFirstSpecial = requests.Count;
        }
        manager.CastCommitted += Committed;
        manager.CastStarted += Started;
        try
        {
            yield return new WaitForSeconds(.2f);
            Assert.AreEqual(-1, countAtFirstSpecial, "Action07 must not open the encounter.");
            var count = tree.GetVariable<int>("Attacks Since Action07");
            Assert.NotNull(count);
            float end = Time.realtimeSinceStartup + 30f;
            while (countAtFirstSpecial < 0 && Time.realtimeSinceStartup < end)
            {
                // First earn a projectile cast, then two melee casts. Outside both bands only slot 9 can open.
                float distance = requests.Count == 0 ? 9f : requests.Count < 3 ? 4.1f : 18f;
                opponent.transform.position = boss.transform.position + boss.transform.forward * distance;
                Assert.AreEqual(requests.Count, count.Value, "Count each committed cast once and retain it until the round opens.");
                yield return null;
            }
            Assert.AreEqual(3, countAtFirstSpecial, "Action07 should become eligible on the third committed attack.");
        }
        finally
        {
            manager.CastCommitted -= Committed;
            manager.CastStarted -= Started;
        }
    }

    public IEnumerator TrainingAction07OpensShootPoints()
    {
        var boss = SpawnTrainingBoss(17f);
        var manager = boss.SkillManager;
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(9, out var skill));
        Assert.AreEqual("XGRH01_Action07", skill.name);
        Assert.IsTrue(skill.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef points));
        int castId = 0, markerId = 0;
        manager.CastStarted += cast => { if (cast.SkillDef == skill) castId = cast.RequestId; };
        boss.AnimBrain.SkillTimelineEventRaised += (id, name) =>
        {
            if (id == castId && name == CombatTimelineEventName.OpenSpecialShootPoints) markerId = id;
        };
        yield return EarnTrainingAction07(boss);
        var controller = boss.SpecialShootPoints;
        float deadline = Time.realtimeSinceStartup + 15f;
        while (controller.Phase != SpecialShootPointPhase.Telegraph && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.Positive(castId, "The combat graph must cast slot 9 on a visible target.");
        Assert.AreEqual(castId, markerId);
        Assert.AreEqual(SpecialShootPointPhase.Telegraph, controller.Phase);
        Assert.AreEqual(points.PointCount, controller.PointsRemaining);
        Assert.Zero(boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>()
            .GetVariable<int>("Attacks Since Action07").Value);
        Assert.AreEqual(points.ActiveDuration, controller.ActiveDuration);
        var bones = controller.ActivePoints.Select(p => p.transform.parent.name).ToArray();
        CollectionAssert.AllItemsAreUnique(bones);
        CollectionAssert.IsSubsetOf(bones, points.SelectedAnchorIds);
        while (controller.Phase == SpecialShootPointPhase.Telegraph && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.AreEqual(SpecialShootPointPhase.Active, controller.Phase);
    }

    public IEnumerator TrainingShootPointRound(int slot, int breaks, bool retreat)
    {
        var boss = SpawnTrainingBoss(slot == 9 ? 17f : 1.8f);
        var controller = boss.SpecialShootPoints;
        var manager = boss.SkillManager;
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(slot, out var opener));
        Assert.IsTrue(opener.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef points));
        var counter = GetTrainingCounter(manager);
        var status = counter.removeSelfStatusOnCompletion;
        Assert.AreSame(status, points.TimeoutStatus);
        int openerId = 0, counterId = 0, completedId = 0;
        bool released = false;
        manager.CastStarted += cast =>
        {
            if (cast.SkillDef == opener) openerId = cast.RequestId;
            if (cast.SkillDef == counter) counterId = cast.RequestId;
        };
        manager.ProjectileReleased += (id, _) => { if (id == counterId) released = true; };
        boss.AnimBrain.PlaybackEvent += signal =>
        {
            if (signal.Kind == CharacterAnimBrain.PlaybackKind.Skill && signal.RequestId == counterId &&
                signal.Phase == CharacterAnimBrain.PlaybackPhase.Completed) completedId = signal.RequestId;
        };
        if (slot == 9) yield return EarnTrainingAction07(boss);
        float deadline = Time.realtimeSinceStartup + 15f;
        while (openerId == 0 && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.Positive(openerId, $"The combat graph must cast slot {slot}.");
        if (breaks == -1)
        {
            boss.AnimBrain.CancelSkillCastRequest(openerId);
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(0, controller.CurrentRequestId);
            Assert.IsFalse(boss.StatusEffects.HasEffect(status));
            yield break;
        }
        while (controller.Phase != SpecialShootPointPhase.Telegraph && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(SpecialShootPointPhase.Telegraph, controller.Phase);
        int total = slot == 9 ? 3 : 2;
        Assert.AreEqual(total, controller.PointsRemaining);
        Assert.AreEqual(slot == 9 ? 15f : 4f, controller.ActiveDuration);
        Assert.IsFalse(controller.TryStartRound(), "An active skill round cannot be replaced by a BT round.");
        if (breaks == -2)
        {
            boss.HealthSystem.Die();
            Assert.AreEqual(SpecialShootPointOutcome.Cancelled, controller.LastOutcome);
            Assert.IsFalse(boss.StatusEffects.HasEffect(status));
            yield break;
        }
        while (controller.Phase == SpecialShootPointPhase.Telegraph && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(SpecialShootPointPhase.Active, controller.Phase);
        deadline = Time.realtimeSinceStartup + controller.ActiveDuration + 10f;
        if (retreat) opponent.transform.position = boss.transform.position + boss.transform.forward * 16f;
        var player = Actor<PlayerContext>(origin + Vector3.right * 22f, false);
        player.gameObject.SetActive(true);
        bool miniStun = false;
        boss.AnimBrain.PlaybackEvent += signal => miniStun |= signal.Kind == CharacterAnimBrain.PlaybackKind.SpecialReaction;
        float beforeStagger = controller.Meter.CurrentStagger;
        for (int i = 0; i < breaks; i++)
            Assert.IsTrue(controller.ApplyPointDamage(controller.ActivePoints[i], float.MaxValue, player.gameObject));
        if (breaks == total) Assert.Greater(controller.Meter.CurrentStagger, beforeStagger);
        while (controller.LastOutcome == SpecialShootPointOutcome.None && Time.realtimeSinceStartup < deadline)
        {
            Assert.IsFalse(boss.StatusEffects.HasEffect(status));
            Assert.Zero(counterId);
            yield return null;
        }
        Assert.AreEqual(breaks == total ? SpecialShootPointOutcome.Succeeded : SpecialShootPointOutcome.TimedOut, controller.LastOutcome);
        if (breaks == total)
        {
            Assert.IsTrue(miniStun);
            Assert.IsFalse(boss.StatusEffects.HasEffect(status));
            Assert.Zero(counterId);
            yield break;
        }
        Assert.IsTrue(boss.StatusEffects.HasEffect(status));
        deadline = Time.realtimeSinceStartup + 20f;
        while (!released && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.Positive(counterId);
        Assert.IsTrue(released);
        Assert.IsTrue(boss.StatusEffects.HasEffect(status), "The release must preserve the status during recovery.");
        while (completedId == 0 && Time.realtimeSinceStartup < deadline)
        {
            Assert.IsTrue(boss.StatusEffects.HasEffect(status));
            yield return null;
        }
        Assert.AreEqual(counterId, completedId);
        Assert.IsFalse(boss.StatusEffects.HasEffect(status));
    }

    public IEnumerator TrainingAction07InterruptedKeepsCount()
    {
        var boss = SpawnTrainingBoss(18f);
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(9, out var special));
        int request = 0;
        boss.SkillManager.CastStarted += cast => { if (cast.SkillDef == special) request = cast.RequestId; };
        yield return EarnTrainingAction07(boss);
        Assert.Positive(request);
        boss.AnimBrain.CancelSkillCastRequest(request);
        yield return new WaitForSeconds(.3f);
        Assert.Zero(boss.SpecialShootPoints.CurrentRequestId);
        Assert.AreEqual(3, boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>()
            .GetVariable<int>("Attacks Since Action07").Value);
    }

    public IEnumerator TrainingAction07CountsVolleyAndPreservesStompRound()
    {
        var boss = SpawnTrainingBoss(9f);
        var manager = boss.SkillManager;
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(4, out var original));
        var volley = Own(Object.Instantiate(original));
        volley.projectileReleases.Add(new ProjectileReleaseMarker { id = "late-test-volley", normalizedTime = .8f });
        manager.AssignSkillToSlot(4, volley);
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(1, out var stomp));
        int volleyRequest = 0, releases = 0, stompRequest = 0, opened = 0;
        manager.CastStarted += cast =>
        {
            if (cast.SkillDef == volley) volleyRequest = cast.RequestId;
            if (cast.SkillDef == stomp) stompRequest = cast.RequestId;
        };
        manager.ProjectileReleased += (request, _) => { if (request == volleyRequest) releases++; };
        boss.SpecialShootPoints.SkillRoundOpened += request => opened = request;
        float end = Time.realtimeSinceStartup + 12f;
        while (releases < volley.projectileReleases.Count && Time.realtimeSinceStartup < end) yield return null;
        Assert.Positive(volleyRequest);
        Assert.GreaterOrEqual(releases, 2);
        Assert.AreEqual(volley.projectileReleases.Count, releases);
        var count = boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>()
            .GetVariable<int>("Attacks Since Action07");
        Assert.AreEqual(1, count.Value);
        while ((opened == 0 || count.Value < 2) && Time.realtimeSinceStartup < end)
        {
            opponent.transform.position = boss.transform.position + boss.transform.forward * 1.8f;
            yield return null;
        }
        Assert.Positive(stompRequest);
        Assert.AreEqual(stompRequest, opened);
        Assert.AreEqual(2, count.Value, "The stomp counts as an attack and keeps the previous volley.");
    }

    public IEnumerator SelectedSkillCastCounterIsPerActor()
    {
        var first = SpawnTrainingBoss(4f);
        opponent.gameObject.layer = 30; // Both trees stay idle while the test requests specific casts.
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrainingBossPath);
        var second = Own(Object.Instantiate(prefab, origin + Vector3.right * 5f, Quaternion.identity)).GetComponent<EnemyContext>();
        yield return null;
        TrackCastsBetweenShootPointRounds Tracker(EnemyContext actor) =>
            actor.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>().FindTask<TrackCastsBetweenShootPointRounds>();
        var a = Tracker(first);
        var b = Tracker(second);
        Assert.AreNotSame(a, b);
        Assert.AreNotSame(a.count, b.count);
        a.countedSlots = new[] { 4 };
        b.countedSlots = new[] { 5 };
        b.roundSlot = 4;
        b.resetWhen = TrackCastsBetweenShootPointRounds.ResetTiming.CastCommitted;
        second.SpecialShootPoints.enabled = false;
        var targetHandle = SkillTargetHandle.For(opponent);
        Assert.IsTrue(first.SkillManager.TryStartCastSlot(4, targetHandle).Started);
        float deadline = Time.realtimeSinceStartup + 8f;
        while (a.count.Value == 0 && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(1, a.count.Value);
        Assert.Zero(b.count.Value);
        Assert.IsTrue(second.SkillManager.TryStartCastSlot(5, targetHandle).Started);
        deadline = Time.realtimeSinceStartup + 8f;
        while ((b.count.Value == 0 || !second.SkillManager.CanStartCastSlot(4)) &&
               Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(1, b.count.Value);
        Assert.IsTrue(second.SkillManager.TryStartCastSlot(4, targetHandle).Started);
        deadline = Time.realtimeSinceStartup + 8f;
        while (b.count.Value != 0 && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.Zero(b.count.Value);
        Assert.AreEqual(1, a.count.Value);
    }

    static SkillDefinition GetTrainingCounter(CharacterSkillManager manager)
    {
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(10, out var counter));
        Assert.AreEqual("XGRH01_Action08_Ualtimeat", counter.name);
        Assert.IsNotNull(counter.removeSelfStatusOnCompletion);
        Assert.AreEqual("XGRH01_CounterReady", counter.removeSelfStatusOnCompletion.name);
        return counter;
    }

    public IEnumerator InterruptTrainingCounter(bool afterRelease)
    {
        var boss = SpawnTrainingBoss(16f);
        var counter = GetTrainingCounter(boss.SkillManager);
        var status = counter.removeSelfStatusOnCompletion;
        boss.StatusEffects.ApplyEffect(status, boss.gameObject);
        int request = 0, released = 0;
        boss.SkillManager.CastStarted += cast => { if (cast.SkillDef == counter) request = cast.RequestId; };
        boss.SkillManager.ProjectileReleased += (id, _) => { if (id == request) released = id; };
        float end = Time.realtimeSinceStartup + 10f;
        while ((request == 0 || (afterRelease && released == 0)) && Time.realtimeSinceStartup < end) yield return null;
        Assert.Positive(request);
        Assert.AreEqual(afterRelease, released == request);
        int interrupted = request;
        boss.AnimBrain.CancelSkillCastRequest(interrupted);
        yield return null;
        Assert.IsTrue(boss.StatusEffects.HasEffect(status));
        end = Time.realtimeSinceStartup + 20f;
        while (boss.StatusEffects.HasEffect(status) && Time.realtimeSinceStartup < end) yield return null;
        Assert.AreNotEqual(interrupted, request, "The counter must retry in a new cast.");
        Assert.AreEqual(request, released);
        Assert.IsFalse(boss.StatusEffects.HasEffect(status));
    }

    public IEnumerator TrainingStompSkipsUnavailablePoints(bool alreadyEntitled)
    {
        var boss = SpawnTrainingBoss(1.8f);
        var points = boss.SpecialShootPoints;
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(1, out var stomp));
        Assert.IsTrue(stomp.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef openingPayload));
        var status = openingPayload.TimeoutStatus;
        int request = 0;
        bool hit = false, opening = false;
        boss.SkillManager.CastStarted += cast => { if (cast.SkillDef == stomp) request = cast.RequestId; };
        boss.AnimBrain.SkillTimelineEventRaised += (id, marker) =>
        {
            if (request == 0 || id != request) return;
            hit |= marker == CombatTimelineEventName.HitStart;
            opening |= marker == CombatTimelineEventName.OpenSpecialShootPoints;
        };
        float end = Time.realtimeSinceStartup + 10f;
        while (request == 0 && Time.realtimeSinceStartup < end) yield return null;
        Assert.Positive(request);
        if (alreadyEntitled) boss.StatusEffects.ApplyEffect(status, boss.gameObject);
        else
        {
            Assert.IsTrue(points.TryStartRound());
            points.CancelRound(startCooldown: true);
        }
        int rounds = 0;
        points.PhaseChanged += phase => { if (phase == SpecialShootPointPhase.Telegraph) rounds++; };
        while ((!hit || !opening) && Time.realtimeSinceStartup < end) yield return null;
        Assert.IsTrue(hit && opening);
        Assert.Zero(rounds);
        Assert.AreEqual(alreadyEntitled, boss.StatusEffects.HasEffect(status));
    }

    public IEnumerator TrainingCounterRequiresLineOfSight()
    {
        var wall = Own(GameObject.CreatePrimitive(PrimitiveType.Cube));
        wall.transform.position = origin + Vector3.forward * 8f;
        wall.transform.localScale = new Vector3(80f, 20f, 1f);
        Physics.SyncTransforms();
        var boss = SpawnTrainingBoss(16f);
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(10, out var counter));
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(1, out var stomp));
        Assert.IsTrue(stomp.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef openingPayload));
        boss.StatusEffects.ApplyEffect(openingPayload.TimeoutStatus, boss.gameObject);
        bool started = false;
        boss.SkillManager.CastStarted += cast => started |= cast.SkillDef == counter;
        yield return new WaitForSeconds(.75f);
        Assert.IsFalse(started);
        Assert.IsTrue(boss.StatusEffects.HasEffect(openingPayload.TimeoutStatus));
        wall.SetActive(false);
        Physics.SyncTransforms();
        float end = Time.realtimeSinceStartup + 6f;
        while (!started && Time.realtimeSinceStartup < end) yield return null;
        Assert.IsTrue(started);
    }

    public IEnumerator TrainingRoundDurationBelongsToOneRequest()
    {
        var boss = SpawnTrainingBoss(20f);
        var tree = boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>();
        tree.StopBehavior(true);
        tree.enabled = false;
        yield return null;
        var controller = boss.SpecialShootPoints;
        foreach (float seconds in new[] { 4f, 1.5f, 0f })
        {
            bool started = seconds > 0f ? controller.TryStartRound(2, seconds) : controller.TryStartRound();
            Assert.IsTrue(started);
            Assert.AreEqual(seconds > 0f ? seconds : 30f, controller.ActiveDuration);
            controller.CancelRound(startCooldown: false);
        }
    }

    public IEnumerator TrainingMarkerOpensSelectedAnchors(int count)
    {
        var boss = SpawnTrainingBoss(1.8f);
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(1, out var original));
        var stomp = Own(Object.Instantiate(original));
        var composite = Own(Object.Instantiate((CompositeSkillPayloadDef)original.payload));
        stomp.payload = composite;
        var step = composite.Steps.OfType<PayloadStep>().Single(s => s.Payload is OpenSpecialShootPointsSkillPayloadDef);
        var points = Own(Object.Instantiate((OpenSpecialShootPointsSkillPayloadDef)step.Payload));
        step.SetPayload(points);
        var anchors = new List<string> { "head.x", "forearm_twist.l", "thigh_stretch.r" };
        Set(points, "pointCount", count);
        Set(points, "useSelectedAnchors", true);
        Set(points, "selectedAnchorIds", anchors);
        boss.SkillManager.AssignSkillToSlot(1, stomp);
        var controller = boss.SpecialShootPoints;
        float end = Time.realtimeSinceStartup + 10f;
        while (controller.Phase != SpecialShootPointPhase.Telegraph && Time.realtimeSinceStartup < end) yield return null;
        Assert.AreEqual(SpecialShootPointPhase.Telegraph, controller.Phase);
        Assert.AreEqual(count, controller.PointsRemaining);
        var bones = controller.ActivePoints.Select(p => p.transform.parent.name).ToArray();
        CollectionAssert.AllItemsAreUnique(bones);
        CollectionAssert.IsSubsetOf(bones, anchors);
        if (count == anchors.Count) CollectionAssert.AreEquivalent(anchors, bones);
    }
}
