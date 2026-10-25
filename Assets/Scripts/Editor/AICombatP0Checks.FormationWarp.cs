using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Wrappers;
using Opsive.GraphDesigner.Runtime.Variables;

public sealed partial class AICombatP0Checks
{
    PlayerContext formationPlayer;
    SharedVariable<FormationFollowState> formationData;
    SharedVariable<bool> formationCombat;
    CharacterAnimProfileSO formationProfile;
    float? formationOriginalTimeScale;

    WarpToFormation PrepareFormationWarp(bool animated = true, bool nested = true)
    {
        formationOriginalTimeScale = Time.timeScale;
        Time.timeScale = 1f;
        Setup(true, !nested);
        owner.gameObject.SetActive(false);
        opponent.gameObject.SetActive(false);
        opponent.transform.position = origin + Vector3.back * 20f;
        opponent.NavigationAgent = opponent.gameObject.AddComponent<NavMeshAgent>();
        opponent.NavigationAgent.speed = 4f;
        opponent.CharacterLoad = opponent.TargetInfo.gameObject.AddComponent<CharacterContextPartyLoader>();
        opponent.CharacterLoad.ConfigurePartyIndex(1);
        opponent.FieldAllyMember = opponent.TargetInfo.gameObject.AddComponent<FieldAllyMember>();
        if (animated)
        {
            formationProfile = Own(UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>(
                "Assets/Data/Animation/Aires/Aires_AnimProfile.asset")));
            ClipTransition Clip(string name)
            {
                var clip = Own(new AnimationClip { name = name });
                clip.SetCurve("FormationTestBone", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, .35f, .01f));
                return new ClipTransition { Clip = clip, FadeDuration = 0f };
            }
            formationProfile.utilityWarpOutClip = Clip("formation warp out");
            formationProfile.utilityWarpInClip = Clip("formation warp in");
            formationProfile.utilityWarpOutCastPointNormalized = .5f;
            opponent.baseStats.animProfile = formationProfile;
            var visual = new GameObject("FormationTestVisual");
            visual.transform.SetParent(opponent.transform, false);
            new GameObject("FormationTestBone").transform.SetParent(visual.transform, false);
            var animator = visual.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var animancer = visual.AddComponent<AnimancerComponent>();
            animancer.Animator = animator;
            opponent.AnimBrain = visual.AddComponent<CharacterAnimBrain>();
            Set(opponent.AnimBrain, "ctx", opponent);
            Set(opponent.AnimBrain, "animancer", animancer);
            opponent.AnimDriver = visual.AddComponent<CharacterAnimDriver>();
        }
        var playerObject = Own(new GameObject("Formation warp player"));
        playerObject.SetActive(false);
        playerObject.transform.position = origin;
        formationPlayer = playerObject.AddComponent<PlayerContext>();
        formationPlayer.partyFormation = playerObject.AddComponent<PartyFormationController>();
        Set(formationPlayer.partyFormation, "playerContext", formationPlayer);
        opponent.gameObject.SetActive(true);
        opponent.ResolveReferences();
        context.Value = opponent;
        formationData = new SharedVariable<FormationFollowState> { Name = FormationGraphAuthoring.StateName,
            Scope = SharedVariable.SharingScope.Graph };
        formationCombat = new SharedVariable<bool> { Value = false };
        return Bind(new WarpToFormation { player = new SharedVariable<GameObject> { Value = playerObject },
            InCombat = formationCombat, formationState = formationData });
    }

    public IEnumerator FormationWarpCompletesWithoutSelfAbort()
    {
        var warp = PrepareFormationWarp();
        yield return null;
        opponent.AnimBrain.InvalidateAnimationBinding();
        Assert.IsTrue((bool)typeof(CharacterAnimBrain).GetMethod("TryResolveChainUtilityWarpOutAnimationClip", Hidden)
            .Invoke(opponent.AnimBrain, new object[] { null, null }),
            "A model/profile rebind must dispose presentation layers and still admit utility playback.");
        int starts = 0, casts = 0, interrupts = 0;
        opponent.AnimBrain.ChainCastMomentReached += _ => casts++;
        opponent.AnimBrain.ChainPlaybackInterrupted += _ => interrupts++;
        opponent.AnimBrain.PlaybackEvent += s => { if (s.Phase == CharacterAnimBrain.PlaybackPhase.Started) starts++; };
        Vector3 before = opponent.transform.position;
        warp.OnStart();
        Assert.AreEqual(TaskStatus.Running, warp.OnUpdate());
        Assert.IsFalse(opponent.stateHub.CanMove(), "Own utility playback deliberately blocks ordinary movement.");
        Assert.IsTrue(opponent.FieldAllyMember.IsReserved);
        int moves = 0;
        TaskStatus status = TaskStatus.Running;
        float deadline = Time.time + 3f;
        Vector3 last = before;
        while (status == TaskStatus.Running && Time.time < deadline)
        {
            yield return null;
            // Headless fixture has no rendered model; evaluate its real playable graph explicitly.
            opponent.AnimBrain.GetComponent<AnimancerComponent>().Evaluate(Time.deltaTime);
            status = warp.OnUpdate();
            if (Vector3.Distance(last, opponent.transform.position) > 5f) moves++;
            last = opponent.transform.position;
        }
        Assert.AreEqual(TaskStatus.Success, status, $"{formationData.Value.LastFailure}; starts={starts}, casts={casts}, interrupts={interrupts}, moves={moves}");
        Assert.AreEqual(1, moves); Assert.AreEqual(2, starts); Assert.AreEqual(2, casts); Assert.AreEqual(0, interrupts);
        warp.OnEnd(); warp.OnEnd();
        Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
        Assert.IsFalse(opponent.AnimBrain.IsChainPlaybackActive);
        Assert.IsTrue(opponent.stateHub.CanMove());
        Assert.Less(Vector3.Distance(opponent.transform.position, formationPlayer.transform.position), 4f);
        var follow = Bind(new MoveToFormationSlotNavMesh { player = warp.player, InCombat = formationCombat, formationState = formationData });
        formationPlayer.transform.position += Vector3.right * 6f;
        follow.OnStart();
        for (int i = 0; i < 10; i++) { follow.OnUpdate(); yield return null; }
        Assert.IsFalse(opponent.NavigationAgent.isStopped);
        follow.OnEnd();
    }

    public IEnumerator FormationWarpSurvivesClampedFrames()
    {
        var warp = PrepareFormationWarp();
        yield return null;
        var animancer = opponent.AnimBrain.GetComponent<AnimancerComponent>();
        animancer.Graph.PlayableGraph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
        float maximumDelta = Time.maximumDeltaTime;
        int starts = 0, casts = 0, interrupts = 0;
        opponent.AnimBrain.ChainCastMomentReached += _ => casts++;
        opponent.AnimBrain.ChainPlaybackInterrupted += _ => interrupts++;
        opponent.AnimBrain.PlaybackEvent += s => { if (s.Phase == CharacterAnimBrain.PlaybackPhase.Started) starts++; };
        try
        {
            Time.maximumDeltaTime = .02f;
            foreach (float scale in new[] { 1f, .5f })
            {
                if (scale < 1f) slowToken = TimeSlowManager.Instance.BeginPresentationSlow(scale);
                opponent.NavigationAgent.Warp(origin + Vector3.back * 20f);
                formationData.Value = null;
                int initialStarts = starts, initialCasts = casts;
                warp.OnStart();
                Assert.AreEqual(TaskStatus.Running, warp.OnUpdate());
                var last = opponent.transform.position;
                int moves = 0;
                bool sawClampedFrame = false;
                var status = TaskStatus.Running;
                for (int frame = 0; frame < 100 && status == TaskStatus.Running; frame++)
                {
                    // Deliberately produce real hitches while advancing a real playable by
                    // Unity's clamped game delta. Wall/world time must not expire this request.
                    System.Threading.Thread.Sleep(100);
                    yield return null;
                    sawClampedFrame |= Time.unscaledDeltaTime > Time.deltaTime * 3f;
                    animancer.Evaluate(Time.deltaTime);
                    status = warp.OnUpdate();
                    if (Vector3.Distance(last, opponent.transform.position) > 5f) moves++;
                    last = opponent.transform.position;
                    if (frame == 3)
                    {
                        pauseToken = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                        for (int paused = 0; paused < 3; paused++)
                        { yield return null; Assert.AreEqual(TaskStatus.Running, warp.OnUpdate()); }
                        GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken); pauseToken = 0;
                    }
                }
                Assert.IsTrue(sawClampedFrame, "Fixture must reproduce unscaled/clamped clock divergence.");
                Assert.AreEqual(TaskStatus.Success, status, $"scale={scale}: {formationData.Value.LastFailure}");
                Assert.AreEqual(2, starts - initialStarts); Assert.AreEqual(2, casts - initialCasts);
                Assert.AreEqual(1, moves); Assert.AreEqual(0, interrupts);
                Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
                Assert.IsFalse(opponent.AnimBrain.IsChainPlaybackActive);
                Assert.IsTrue(opponent.stateHub.CanMove());
                warp.OnEnd();
                if (slowToken != 0) { TimeSlowManager.Instance.EndPresentationSlow(slowToken); slowToken = 0; }
            }

            // A graph that really stops advancing still has a bounded timeout at low FPS.
            opponent.NavigationAgent.Warp(origin + Vector3.back * 20f);
            formationData.Value = null;
            warp.OnStart();
            var stalled = TaskStatus.Running;
            for (int frame = 0; frame < 40 && stalled == TaskStatus.Running; frame++)
            {
                System.Threading.Thread.Sleep(100);
                yield return null;
                stalled = warp.OnUpdate(); // Deliberately no Evaluate.
            }
            Assert.AreEqual(TaskStatus.Failure, stalled);
            Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
            Assert.IsFalse(opponent.AnimBrain.IsChainPlaybackActive);
            Assert.IsTrue(opponent.stateHub.CanMove());
            Assert.Greater(formationData.Value.RetryRemaining, 0f);
        }
        finally { warp.OnEnd(); Time.maximumDeltaTime = maximumDelta; }
    }

    public IEnumerator FormationWarpInterruptionsReleaseOnlyOwnedControl()
    {
        var warp = PrepareFormationWarp();
        yield return null;
        opponent.HealthSystem = opponent.TargetInfo.gameObject.AddComponent<HealthSystem>();
        opponent.KnockbackMotor = opponent.TargetInfo.gameObject.AddComponent<CharacterKnockbackMotor>();
        opponent.Visibility = opponent.TargetInfo.gameObject.AddComponent<CharacterVisibilityController>();
        foreach (string reason in new[] { "combat", "stun", "knockback", "cinematic", "lock", "down", "dead", "suspension", "abort", "rebind", "pool", "replacement", "reentrant", "agent" })
        {
            opponent.NavigationAgent.Warp(origin + Vector3.back * 20f);
            formationData.Value = null;
            warp.OnStart(); Assert.AreEqual(TaskStatus.Running, warp.OnUpdate(), reason);
            int external = 0;
            object reservation = null;
            int replacementId = 0;
            Action<int> replacementHandler = null;
            var runtime = typeof(WarpToFormation).GetField("runtime", Hidden).GetValue(warp);
            int request = (int)runtime.GetType().GetField("requestId", Hidden).GetValue(runtime);
            var oldCast = (Action<int>)Delegate.CreateDelegate(typeof(Action<int>), runtime, runtime.GetType().GetMethod("OnCast", Hidden));
            CharacterAnimDriver originalDriver = opponent.AnimDriver;
            switch (reason)
            {
                case "combat": formationCombat.Value = true; break;
                case "stun": opponent.stateHub.SetExternalControlState(ControlBlockFlags.None, true); break;
                case "knockback":
                    // Normal hit admission rejects Chain playback. Inject an external motor
                    // takeover to verify this task still observes an already-active knockback.
                    Set(opponent.KnockbackMotor, "_activeKnockback", new KnockbackData(Vector3.right, 1f, .5f,
                        opponent.transform.position, interruptActions: false));
                    Set(opponent.KnockbackMotor, "_targetDisplacement", Vector3.right);
                    Set(opponent.KnockbackMotor, "_elapsedTime", 0f);
                    break;
                case "cinematic": Assert.IsTrue(CutsceneDirector.Instance.TryBegin(this)); break;
                case "lock": opponent.stateHub.AddExternalControlBlock(ControlBlockFlags.Move); break;
                case "down": Set(opponent.HealthSystem, "<LifeState>k__BackingField", LifeStateId.Down); break;
                case "dead": Set(opponent.HealthSystem, "<LifeState>k__BackingField", LifeStateId.Dead); break;
                case "suspension": external = opponent.MovementMotor.AcquireAgentSuspension(opponent.NavigationAgent); break;
                case "abort": warp.OnEnd(); break;
                case "rebind": opponent.AnimDriver = null; break;
                case "pool":
                    opponent.gameObject.SetActive(false); opponent.gameObject.SetActive(true);
                    reservation = new object(); Assert.IsTrue(opponent.FieldAllyMember.TryReserve(reservation));
                    external = opponent.MovementMotor.AcquireAgentSuspension(opponent.NavigationAgent);
                    Vector3 newLifePosition = opponent.transform.position;
                    oldCast(request);
                    Assert.AreEqual(newLifePosition, opponent.transform.position);
                    break;
                case "replacement":
                    opponent.AnimDriver.CancelChainPlaybackRequest(request);
                    replacementId = request + 100000;
                    Assert.IsTrue(opponent.AnimDriver.TryPlayChainUtilityWarpIn(replacementId));
                    reservation = new object(); Assert.IsTrue(opponent.FieldAllyMember.TryReserve(reservation));
                    oldCast(request);
                    break;
                case "agent": opponent.NavigationAgent.enabled = false; break;
                case "reentrant":
                    replacementHandler = id =>
                    {
                        if (id != request) return;
                        replacementId = request + 100000;
                        Assert.IsTrue(opponent.AnimDriver.TryPlayChainUtilityWarpIn(replacementId));
                        reservation = new object(); Assert.IsTrue(opponent.FieldAllyMember.TryReserve(reservation));
                        opponent.Visibility.SetHiddenImmediate();
                    };
                    opponent.AnimBrain.ChainPlaybackInterrupted += replacementHandler;
                    warp.OnEnd();
                    Assert.IsTrue(opponent.Visibility.IsHidden);
                    Assert.IsFalse(opponent.Visibility.IsTransitioning, "Old cleanup must not reveal the new request.");
                    break;
            }
            if (reason != "abort") Assert.AreEqual(TaskStatus.Failure, warp.OnUpdate(), reason);
            warp.OnEnd(); warp.OnEnd();
            if (replacementHandler != null) opponent.AnimBrain.ChainPlaybackInterrupted -= replacementHandler;
            Assert.AreEqual(reservation != null, opponent.FieldAllyMember.IsReserved, reason);
            if (reservation != null) opponent.FieldAllyMember.ReleaseReservation(reservation);
            if (replacementId != 0)
            {
                Assert.IsTrue(opponent.AnimBrain.IsChainUtilityPlaybackActive);
                opponent.AnimDriver.CancelChainPlaybackRequest(replacementId);
            }
            if (external != 0)
            {
                Assert.IsFalse(opponent.NavigationAgent.updatePosition);
                Assert.IsTrue(opponent.NavigationAgent.isStopped);
                opponent.MovementMotor.ReleaseAgentSuspension(external);
            }
            opponent.AnimDriver = originalDriver;
            if (reason == "cinematic") CutsceneDirector.Instance.End(this);
            Set(opponent.HealthSystem, "<LifeState>k__BackingField", LifeStateId.Alive);
            opponent.KnockbackMotor.StopKnockback(clearReactionState: true);
            opponent.NavigationAgent.enabled = true;
            formationCombat.Value = false;
            opponent.stateHub.SetExternalControlState(ControlBlockFlags.None, false);
            yield return null;
        }
    }

    public IEnumerator FormationWarpFallbackTimeoutAndPause()
    {
        var warp = PrepareFormationWarp();
        yield return null;
        // No animation: admitted instant warp remains available.
        var clip = formationProfile.utilityWarpOutClip;
        formationProfile.utilityWarpOutClip = null;
        warp.OnStart(); Assert.AreEqual(TaskStatus.Success, warp.OnUpdate()); warp.OnEnd();
        Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
        formationProfile.utilityWarpOutClip = clip;
        opponent.NavigationAgent.Warp(origin + Vector3.back * 20f);
        formationData.Value = null;
        warp.OnStart(); Assert.AreEqual(TaskStatus.Running, warp.OnUpdate());
        // Simulate a stalled animation stream, so neither cast polling nor its end event can advance.
        var animancer = opponent.AnimBrain.GetComponent<AnimancerComponent>();
        animancer.Graph.PlayableGraph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
        pauseToken = GlobalTimeScaleManager.Instance.AcquirePauseToken();
        for (int i = 0; i < 5; i++) { yield return null; Assert.AreEqual(TaskStatus.Running, warp.OnUpdate()); }
        GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken); pauseToken = 0;
        // The Brain stays enabled, but the manual graph receives no Evaluate call or animation events.
        TaskStatus status = TaskStatus.Running;
        float deadline = Time.time + 2f;
        while (status == TaskStatus.Running && Time.time < deadline) { yield return null; status = warp.OnUpdate(); }
        Assert.AreEqual(TaskStatus.Failure, status);
        Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
        Assert.Greater(formationData.Value.RetryRemaining, 0f);
        warp.OnEnd();
        float retry = formationData.Value.RetryRemaining;
        pauseToken = GlobalTimeScaleManager.Instance.AcquirePauseToken();
        for (int i = 0; i < 5; i++) { yield return null; warp.OnStart(); Assert.AreEqual(TaskStatus.Failure, warp.OnUpdate()); warp.OnEnd(); }
        Assert.AreEqual(retry, formationData.Value.RetryRemaining);
        GlobalTimeScaleManager.Instance.ReleasePauseToken(pauseToken); pauseToken = 0;
    }

    public IEnumerator FormationGraphsWarpAndKeepStatePerActor()
    {
        var task = PrepareFormationWarp(nested: false);
        yield return null;
        var second = Own(UnityEngine.Object.Instantiate(opponent.gameObject)).GetComponent<AllyContext>();
        second.name = "Second formation ally";
        second.CharacterLoad.ConfigurePartyIndex(2);
        second.ResolveReferences();
        foreach (string path in FormationGraphAuthoring.GraphPaths)
        {
            var tree = opponent.TargetInfo.gameObject.AddComponent<BehaviorTree>();
            tree.StartWhenEnabled = false;
            tree.Subgraph = AssetDatabase.LoadAssetAtPath<Subtree>(path);
            tree.UpdateMode = Opsive.BehaviorDesigner.Runtime.Components.UpdateMode.Manual;
            opponent.NavigationAgent.Warp(origin + Vector3.back * 2f);
            Assert.IsTrue(tree.StartBehavior(), path);
            tree.GetVariable<GameObject>("player").Value = formationPlayer.gameObject;
            var otherTree = second.TargetInfo.gameObject.AddComponent<BehaviorTree>();
            otherTree.StartWhenEnabled = false;
            otherTree.Subgraph = tree.Subgraph;
            otherTree.UpdateMode = Opsive.BehaviorDesigner.Runtime.Components.UpdateMode.Manual;
            second.NavigationAgent.Warp(origin + Vector3.back * 2f + Vector3.right * 2f);
            Assert.IsTrue(otherTree.StartBehavior());
            otherTree.GetVariable<GameObject>("player").Value = formationPlayer.gameObject;
            for (int warmup = 0; warmup < 3; warmup++) { tree.Tick(); otherTree.Tick(); yield return null; }
            var firstWarpTask = tree.FindTasks<WarpToFormation>().Single();
            var secondWarpTask = otherTree.FindTasks<WarpToFormation>().Single();
            Assert.AreNotSame(firstWarpTask, secondWarpTask);
            Assert.AreNotSame(typeof(WarpToFormation).GetField("runtime", Hidden).GetValue(firstWarpTask),
                typeof(WarpToFormation).GetField("runtime", Hidden).GetValue(secondWarpTask));
            opponent.NavigationAgent.Warp(origin + Vector3.back * 20f);
            second.NavigationAgent.Warp(origin + Vector3.back * 20f + Vector3.right * 3f);
            int starts = 0;
            var signals = new List<string>();
            Action<CharacterAnimBrain.PlaybackSignal> handler = s =>
            {
                signals.Add($"{s.Kind}:{s.Phase}:{s.RequestId}");
                if (s.Phase == CharacterAnimBrain.PlaybackPhase.Started) starts++;
            };
            opponent.AnimBrain.PlaybackEvent += handler;
            float deadline = Time.time + 2f;
            while (Time.time < deadline)
            {
                tree.Tick(); otherTree.Tick();
                opponent.AnimBrain.GetComponent<AnimancerComponent>().Evaluate(Time.deltaTime);
                second.AnimBrain.GetComponent<AnimancerComponent>().Evaluate(Time.deltaTime);
                yield return null;
            }
            Assert.Less(Vector3.Distance(opponent.transform.position, formationPlayer.transform.position), 4f, path);
            Assert.AreEqual(2, starts, path + " must execute one Warp Out and one Warp In. " + string.Join(", ", signals));
            var firstState = tree.GetVariable<FormationFollowState>(FormationGraphAuthoring.StateName).Value;
            Assert.AreEqual(new AITargetHandle(opponent), firstState.Owner);
            var secondState = otherTree.GetVariable<FormationFollowState>(FormationGraphAuthoring.StateName).Value;
            Assert.AreNotSame(firstState, secondState);
            Assert.AreEqual(new AITargetHandle(second), secondState.Owner);
            Assert.Less(Vector3.Distance(second.transform.position, formationPlayer.transform.position), 4f);
            tree.StopBehavior(false);
            otherTree.StopBehavior(false);
            Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
            opponent.AnimBrain.PlaybackEvent -= handler;
            UnityEngine.Object.DestroyImmediate(tree);
            UnityEngine.Object.DestroyImmediate(otherTree);
        }
    }

    public IEnumerator FormationInvalidPathHandsOffAndFailedWarpCleansUp()
    {
        var warp = PrepareFormationWarp(animated: false);
        Set(formationPlayer.partyFormation, "teleportDistance", 200f);
        formationPlayer.transform.position = origin + Vector3.right * 100f;
        yield return null;
        var follow = Bind(new MoveToFormationSlotNavMesh { player = warp.player, InCombat = formationCombat, formationState = formationData });
        follow.OnStart();
        TaskStatus result = TaskStatus.Running;
        float began = Time.time;
        while (Time.time - began < 4f && result == TaskStatus.Running) { result = follow.OnUpdate(); yield return null; }
        Assert.AreEqual(TaskStatus.Failure, result);
        Assert.AreEqual("InvalidPath", formationData.Value.WarpReason);
        Assert.GreaterOrEqual(Time.time - began, 2f);
        follow.OnEnd();
        warp.OnStart(); Assert.AreEqual(TaskStatus.Success, warp.OnUpdate()); warp.OnEnd();
        Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
        // Force an admitted destination to disappear before the cast event.
        formationData.Value = null;
        formationPlayer.transform.position = origin;
        FormationFollowState.Resolve(formationData, opponent).WarpRequested = true;
        opponent.NavigationAgent.areaMask = 0;
        warp.OnStart(); Assert.AreEqual(TaskStatus.Failure, warp.OnUpdate()); warp.OnEnd();
        Assert.IsFalse(opponent.FieldAllyMember.IsReserved);
        Assert.Greater(formationData.Value.RetryRemaining, 0f);
    }

    public void FormationGraphMigrationIsIdempotent()
    {
        foreach (string path in FormationGraphAuthoring.GraphPaths)
        {
            var graph = Own(UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<Subtree>(path)));
            graph.Deserialize(true);
            var guids = graph.LogicNodeProperties.Select(p => p.GuidString).ToArray();
            Assert.IsFalse(FormationGraphAuthoring.Migrate(graph));
            CollectionAssert.AreEqual(guids, graph.LogicNodeProperties.Select(p => p.GuidString).ToArray());
            FormationGraphAuthoring.Validate(graph);
        }
    }
}
