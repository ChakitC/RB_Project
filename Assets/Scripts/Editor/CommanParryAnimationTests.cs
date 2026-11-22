#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

public sealed class CommanParryAnimationTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    CharacterAnimBrain brain;
    AnimancerComponent animancer;
    CharacterAnimProfileSO profile;

    [SetUp]
    public void SetUp()
    {
        var go = new GameObject("CommanParry test"); created.Add(go);
        var animator = go.AddComponent<Animator>();
        animancer = go.AddComponent<AnimancerComponent>(); animancer.Animator = animator;
        brain = go.AddComponent<CharacterAnimBrain>();
        typeof(CharacterAnimBrain).GetField("animancer", Hidden).SetValue(brain, animancer);
        profile = ScriptableObject.CreateInstance<CharacterAnimProfileSO>(); created.Add(profile);
        profile.upperBodyMask = new AvatarMask(); created.Add(profile.upperBodyMask);
        var clip = new AnimationClip { name = "CommanParry test clip" }; created.Add(clip);
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 1, 0));
        var dirs = profile.locomotionDirectionalClips;
        dirs.idle = dirs.forward = dirs.backward = dirs.left = dirs.right = clip;
        profile.commanParry = new ClipTransition { Clip = clip };
        profile.parry.beginClip = profile.parry.impactClip = clip;
        brain.SetAnimProfileOverride(profile);
        Assert.That(Invoke("TryInitialize"), Is.True);
    }

    [TearDown]
    public void TearDown()
    {
        // Destroy the graph before the clips and profile it references.
        Object.DestroyImmediate(brain.gameObject);
        for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    object NewPlayback() => typeof(CharacterAnimBrain).GetMethod("CreatePlayback", Hidden).Invoke(brain, null);
    object PlaybackOptions(ClipTransition transition)
    {
        var type = typeof(CharacterAnimBrain).Assembly.GetType("AnimationPlaybackOptions", true);
        var options = System.Activator.CreateInstance(type);
        type.GetField("Transition", Hidden).SetValue(options, transition);
        type.GetField("InvokeAuthoredEnd", Hidden).SetValue(options, true);
        return options;
    }
    AnimancerState StartPlayback(object playback, object options, System.Action completed)
        => (AnimancerState)playback.GetType().GetMethod("Play", Hidden).Invoke(playback, new object[] { options, null, completed });
    void StopPlayback(object playback) => playback.GetType().GetMethod("Stop", Hidden).Invoke(playback, null);

    [Test]
    public void PlaybackSlotReplayPreservesTimingAndRejectsOldCallback()
    {
        var slot = NewPlayback();
        var clip = NewTransition("Slot replay", .1f); clip.Events.NormalizedEndTime = .35f;
        var options = PlaybackOptions(clip); int completions = 0;
        var first = StartPlayback(slot, options, () => completions++);
        var oldEnd = first.SharedEvents.OnEnd;
        StopPlayback(slot); StopPlayback(slot);
        var second = StartPlayback(slot, options, () => completions++);
        oldEnd();
        Assert.That(completions, Is.Zero);
        Assert.That(second.NormalizedEndTime, Is.EqualTo(.35f));
        second.SharedEvents.OnEnd();
        Assert.That(completions, Is.EqualTo(1));
        StopPlayback(slot);
    }

    [Test]
    public void StaleSlotStopCannotClearAnotherSlotOnTheSameState()
    {
        var oldSlot = NewPlayback(); var newSlot = NewPlayback();
        var options = PlaybackOptions(NewTransition("Shared state", .1f)); int completions = 0;
        var oldState = StartPlayback(oldSlot, options, null);
        var current = StartPlayback(newSlot, options, () => completions++);
        Assert.That(current, Is.SameAs(oldState));
        StopPlayback(oldSlot);
        Assert.That(current.SharedEvents, Is.Not.Null);
        current.SharedEvents.OnEnd();
        Assert.That(completions, Is.EqualTo(1));
        StopPlayback(newSlot);
    }

    [Test]
    public void AuthoredEndCanReplaySlotWithoutCompletingTheNewPlayback()
    {
        var slot = NewPlayback(); int oldComplete = 0, newComplete = 0;
        var next = PlaybackOptions(NewTransition("Next slot", .1f));
        AnimancerState replacement = null;
        var clip = NewTransition("Authored replay", .1f);
        clip.Events.OnEnd = () => replacement = StartPlayback(slot, next, () => newComplete++);
        var state = StartPlayback(slot, PlaybackOptions(clip), () => oldComplete++);
        state.SharedEvents.OnEnd();
        Assert.That(oldComplete, Is.Zero); Assert.That(newComplete, Is.Zero);
        replacement.SharedEvents.OnEnd(); Assert.That(newComplete, Is.EqualTo(1));
        StopPlayback(slot);
    }

    [Test]
    public void SharedTransitionDoesNotShareRuntimeCallbacksBetweenActors()
    {
        var other = new CommanParryAnimationTests(); other.SetUp();
        try
        {
            var transition = NewTransition("Shared actor clip", .1f);
            var one = NewPlayback(); var two = other.NewPlayback(); int first = 0, second = 0;
            var a = StartPlayback(one, PlaybackOptions(transition), () => first++);
            var b = other.StartPlayback(two, other.PlaybackOptions(transition), () => second++);
            StopPlayback(one); b.SharedEvents.OnEnd();
            Assert.That(first, Is.Zero); Assert.That(second, Is.EqualTo(1));
            Assert.That(transition.Events.OnEnd, Is.Null);
            other.StopPlayback(two);
        }
        finally { other.TearDown(); }
    }

    [Test]
    public void TimelineReentrySkipsRemainingOldSubscribers()
    {
        var slot = NewPlayback(); int staleCalls = 0;
        var next = PlaybackOptions(NewTransition("Replacement", .1f));
        var clip = NewTransition("Reentrant timeline", .1f);
        System.Action callbacks = () => StartPlayback(slot, next, null);
        callbacks += () => staleCalls++;
        clip.Events.Add(.2f, callbacks);
        var state = StartPlayback(slot, PlaybackOptions(clip), null);
        var oldEvent = state.SharedEvents[0].callback;
        oldEvent(); oldEvent();
        Assert.That(staleCalls, Is.Zero);
        StopPlayback(slot);
    }

    [Test]
    public void ThrowingAuthoredSubscriberDoesNotDropCompletion()
    {
        var slot = NewPlayback(); int received = 0;
        var clip = NewTransition("Throwing end", .1f);
        clip.Events.OnEnd = () => throw new System.InvalidOperationException("slot observer failure");
        clip.Events.OnEnd += () => received++;
        UnityEngine.TestTools.LogAssert.Expect(LogType.Exception,
            new System.Text.RegularExpressions.Regex("slot observer failure"));
        var state = StartPlayback(slot, PlaybackOptions(clip), () => received++);
        var end = state.SharedEvents.OnEnd;
        end(); end();
        Assert.That(received, Is.EqualTo(2));
        StopPlayback(slot);
    }

    [Test]
    public void SlotVfxCleanupIsIdempotentAndIsolatedBetweenActors()
    {
        var other = new CommanParryAnimationTests(); other.SetUp();
        try
        {
            var track = new AnimationVfxTrack();
            track.ReplaceCues(new[] { new AnimationVfxCue { action = AnimationVfxAction.StopLoop, loopKey = "probe" } });
            var transition = NewTransition("Shared VFX clip", .1f);
            var options = PlaybackOptions(transition);
            options.GetType().GetField("Vfx", Hidden).SetValue(options, track);
            var one = NewPlayback(); var two = other.NewPlayback();
            StartPlayback(one, options, null); other.StartPlayback(two, options, null);
            Assert.That(VfxCount(), Is.EqualTo(1)); Assert.That(other.VfxCount(), Is.EqualTo(1));
            one.GetType().GetMethod("EndVfx", Hidden).Invoke(one, null);
            StopPlayback(one); StopPlayback(one);
            Assert.That(VfxCount(), Is.Zero); Assert.That(other.VfxCount(), Is.EqualTo(1));
            other.StopPlayback(two); Assert.That(other.VfxCount(), Is.Zero);
        }
        finally { other.TearDown(); }
    }

    int VfxCount()
    {
        object snapshot = Invoke("GetDiagnosticSnapshot");
        return (int)snapshot.GetType().GetField("VfxSessions", Hidden).GetValue(snapshot);
    }

    [Test]
    public void StartsImmediatelyAndFinishesWithoutTakingLocomotion()
    {
        bool rootMotion = animancer.Animator.applyRootMotion;
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        var fullBodyMask = animancer.Layers[2].Mask;
        Assert.That(fullBodyMask, Is.Not.SameAs(profile.upperBodyMask));
        // Every humanoid body part must be included by the command's owned mask.
        if (fullBodyMask != null)
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                Assert.That(fullBodyMask.GetHumanoidBodyPartActive((AvatarMaskBodyPart)i), Is.True);
        Assert.That(brain.CurrentAnimationMode, Is.EqualTo(CharacterAnimationMode.Locomotion));
        var state = animancer.Layers[2].CurrentState;
        Assert.That(state.Clip, Is.SameAs(profile.commanParry.Clip));
        Assert.That(state.NormalizedTime, Is.EqualTo(0));
        Assert.That(animancer.Animator.applyRootMotion, Is.EqualTo(rootMotion));
        animancer.Evaluate(0.1f);
        state.Events(brain).OnEnd();
        var sm = typeof(CharacterAnimBrain).GetField("actionSM", Hidden).GetValue(brain);
        Assert.That(sm.GetType().GetProperty("CurrentState").GetValue(sm).GetType().Name, Is.EqualTo("Action_Empty"));
        Assert.That(animancer.Layers[1].Mask, Is.SameAs(profile.upperBodyMask));
        Assert.That(animancer.Layers[2].Mask, Is.SameAs(fullBodyMask));
        Assert.That(animancer.Layers[2].Weight, Is.GreaterThan(0f), "The outgoing full-body pose must survive completion.");
        Assert.That(animancer.Layers[2].TargetWeight, Is.Zero);
    }

    [Test]
    public void MissingClipDoesNotStartGesture()
    {
        profile.commanParry = null;
        Assert.That(brain.TryPlayCommanParry(), Is.False);
    }

    [Test]
    public void SelfGuardTakesPriorityOverCommandGesture()
    {
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        var begin = typeof(CharacterAnimBrain).GetMethod("TryBeginParry", Hidden, null, new[] { typeof(int) }, null);
        Assert.That(begin.Invoke(brain, new object[] { 7 }), Is.True);
        Assert.That(brain.TryPlayCommanParry(), Is.False);
        Assert.That(brain.CurrentAnimationMode, Is.EqualTo(CharacterAnimationMode.Parry));
        Assert.That(animancer.Layers[1].Mask, Is.SameAs(profile.upperBodyMask), "Interruption must restore the action mask.");
    }

    [Test]
    public void RomaProfileUsesRequestedAsset()
    {
        var roma = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>("Assets/Data/Animation/Roma/Roma_AnimProfile.asset");
        // Renaming the FBX asset preserves its embedded take name and clip identity.
        Assert.That(roma.commanParry?.Clip?.name, Is.EqualTo("Roma_CommanBlock"));
        Assert.That(AssetDatabase.GetAssetPath(roma.commanParry.Clip), Is.EqualTo("Assets/Animation/Ch_Roma_Anim/Roma_CommanParry.fbx"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MovementAndRotationLockReleasesWithoutClearingOtherOwners(bool disable)
    {
        var ctx = brain.gameObject.AddComponent<PlayerContext>();
        var hub = brain.gameObject.AddComponent<StateHub>();
        ctx.stateHub = hub;
        // Edit Mode does not invoke Awake; admission queries require initialization.
        typeof(StateHub).GetMethod("Awake", Hidden).Invoke(hub, null);
        typeof(CharacterAnimBrain).GetField("ctx", Hidden).SetValue(brain, ctx);
        int other = hub.AcquireExternalControlBlockToken(ControlBlockFlags.Rotate);
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Assert.That(hub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.Move | ControlBlockFlags.Rotate));
        Assert.That(hub.CanRotate(), Is.False);
        if (disable) typeof(CharacterAnimBrain).GetMethod("OnDisable", Hidden).Invoke(brain, null);
        else
        {
            animancer.Layers[2].CurrentState.Events(brain).OnEnd();
        }
        Assert.That(hub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.Rotate));
        hub.ReleaseExternalControlBlockToken(other);
        Assert.That(hub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.None));
        Assert.That(hub.CanRotate(), Is.True);
    }

    [Test]
    public void AuthoredEndTimeEndsGestureBeforeClipLength()
    {
        profile.commanParry.Events.NormalizedEndTime = 0.35f;
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.25f);
        Assert.That(CurrentActionName(), Is.EqualTo("Action_CommanParry"));
        Advance(0.2f);
        Assert.That(CurrentActionName(), Is.EqualTo("Action_Empty"));
    }

    [Test]
    public void ReplayedLocomotionReactionKeepsAuthoredEndTimeAfterCancel()
    {
        profile.miniStune = NewTransition("Reaction", 0.1f);
        profile.miniStune.Events.NormalizedEndTime = 0.35f;
        for (int replay = 0; replay < 3; replay++)
        {
            Assert.That(brain.TryPlaySpecialReaction(71, 0.6f), Is.True);
            var state = animancer.Layers[0].CurrentState;
            Assert.That(state.NormalizedEndTime, Is.EqualTo(0.35f).Within(0.001f));
            brain.CancelSpecialReaction(71);
        }
        Assert.That(profile.miniStune.Events.NormalizedEndTime, Is.EqualTo(0.35f));
    }

    [Test]
    public void ReplayedGestureKeepsAuthoredEndTimeAfterCleanup()
    {
        profile.commanParry.Events.NormalizedEndTime = 0.35f;
        for (int replay = 0; replay < 3; replay++)
        {
            Assert.That(brain.TryPlayCommanParry(), Is.True);
            var state = animancer.Layers[2].CurrentState;
            Assert.That(state.NormalizedEndTime, Is.EqualTo(0.35f).Within(0.001f),
                $"Playback {replay} must restore authored timing after the previous callbacks were released.");
            Advance(0.4f);
            Assert.That(CurrentActionName(), Is.EqualTo("Action_Empty"));
            // Alternate replay during the outgoing fade and after it has finished.
            if (replay == 1) Advance(0.3f);
        }
        Assert.That(profile.commanParry.Events.NormalizedEndTime, Is.EqualTo(0.35f));
    }

    [Test]
    public void UpperActionStartsDuringFullBodyFadeWithoutChangingMasks()
    {
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.1f);
        var mask = animancer.Layers[2].Mask;
        animancer.Layers[2].CurrentState.Events(brain).OnEnd();
        var upper = PlayUpper(NewTransition("Upper", 0.3f), UpperBodyAction.ShootHold);
        Advance(0.02f);
        Assert.That(animancer.Layers[2].Weight, Is.GreaterThan(0f));
        Assert.That(animancer.Layers[1].Weight, Is.GreaterThan(0f));
        Assert.That(upper.IsPlaying, Is.True);
        Assert.That(animancer.Layers[1].Mask, Is.SameAs(profile.upperBodyMask));
        Assert.That(animancer.Layers[2].Mask, Is.SameAs(mask));
        Advance(0.2f);
        Assert.That(animancer.Layers[2].Weight, Is.Zero);
        Assert.That(animancer.Layers[1].Weight, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void ReplayingGestureDuringFadeCancelsPreviousExit()
    {
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.1f);
        animancer.Layers[2].CurrentState.Events(brain).OnEnd();
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.15f);
        Assert.That(CurrentActionName(), Is.EqualTo("Action_CommanParry"));
        Assert.That(animancer.Layers[2].Weight, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void TemporaryPoseSurvivesFadeAndIsDestroyedAfterwards()
    {
        var state = PlayTemporary();
        InvokePresentation("RetireTemporaryState", state);
        animancer.Layers[0].Play(NewTransition("Next", 0.2f));
        Advance(0.05f);
        Assert.That(state.Playable.IsValid(), Is.True);
        Assert.That(state.Weight, Is.GreaterThan(0f));
        Assert.That(state.Speed, Is.Zero);
        Advance(0.3f);
        Assert.That(state.Playable.IsValid(), Is.False);
    }

    [Test]
    public void ReclaimedTemporaryPoseIsNotDestroyedByOldCleanup()
    {
        var state = PlayTemporary();
        InvokePresentation("RetireTemporaryState", state);
        animancer.Layers[0].Play(NewTransition("Next", 0.2f));
        Advance(0.05f);
        PlayTemporaryState(state);
        Advance(0.3f);
        Assert.That(state.Playable.IsValid(), Is.True);
        Assert.That(state.Weight, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void DisableClearsFadesAndTemporaryPoses()
    {
        var state = PlayTemporary();
        InvokePresentation("RetireTemporaryState", state);
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.05f);
        Invoke("OnDisable");
        Assert.That(state.Playable.IsValid(), Is.False);
        Assert.That(animancer.Layers[1].Weight, Is.Zero);
        Assert.That(animancer.Layers[2].Weight, Is.Zero);
        Invoke("OnEnable");
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.1f);
        Assert.That(animancer.Layers[2].Weight, Is.GreaterThan(0f));
    }

    [Test]
    public void ParryExitKeepsSampledPoseFrozen()
    {
        var begin = typeof(CharacterAnimBrain).GetMethod("TryBeginParry", Hidden, null, new[] { typeof(int) }, null);
        Assert.That(begin.Invoke(brain, new object[] { 7 }), Is.True);
        var state = animancer.Layers[0].CurrentState;
        state.NormalizedTime = 0.68f;
        Advance(0.1f);
        Invoke("EndParry", 7, true);
        double time = state.Time;
        Advance(0.05f);
        Assert.That(state.Speed, Is.Zero);
        Assert.That(state.Time, Is.EqualTo(time).Within(0.0001));
    }

    [Test]
    public void FullBodyPoseBlendsAfterEndWithExcludedUpperMaskBone()
    {
        var leg = new GameObject("Leg");
        leg.transform.SetParent(brain.transform, false);
        profile.upperBodyMask.transformCount = 1;
        profile.upperBodyMask.SetTransformPath(0, "Leg");
        profile.upperBodyMask.SetTransformActive(0, false);
        var clip = new AnimationClip { name = "Leg gesture" }; created.Add(clip);
        clip.SetCurve("Leg", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 2f, 1f, 2f));
        profile.commanParry = new ClipTransition { Clip = clip };
        profile.locomotionDirectionalClips.idle.SetCurve("Leg", typeof(Transform), "localPosition.x",
            AnimationCurve.Linear(0, 0, 1, 0));
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.1f);
        Assert.That(leg.transform.localPosition.x, Is.EqualTo(2f).Within(0.01f));
        animancer.Layers[2].CurrentState.Events(brain).OnEnd();
        Advance(0.02f);
        Assert.That(leg.transform.localPosition.x, Is.InRange(0.1f, 1.99f),
            "The excluded leg must blend toward Idle instead of snapping to it.");
        Advance(0.2f);
        Assert.That(leg.transform.localPosition.x, Is.EqualTo(0f).Within(0.01f));
    }

    [Test]
    public void RebindReleasesOldPresentationAndAllowsNewGesture()
    {
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.1f);
        var oldMask = animancer.Layers[2].Mask;
        var replacement = Object.Instantiate(profile); created.Add(replacement);
        brain.SetAnimProfileOverride(replacement);
        Assert.That(Invoke("TryInitialize"), Is.True);
        Assert.That(oldMask == null, Is.True);
        Assert.That(animancer.Layers[2].Weight, Is.Zero);
        Assert.That(brain.TryPlayCommanParry(), Is.True);
        Advance(0.1f);
        Assert.That(animancer.Layers[2].Weight, Is.GreaterThan(0f));
    }

    private ClipTransition NewTransition(string name, float fade)
    {
        var clip = new AnimationClip { name = name }; created.Add(clip);
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 1, 1));
        return new ClipTransition { Clip = clip, FadeDuration = fade };
    }

    private AnimancerState PlayUpper(ClipTransition transition, UpperBodyAction action)
        => (AnimancerState)Invoke("PlayActionPresentation", transition, action, false, null);

    private AnimancerState PlayTemporary()
    {
        var state = new ClipState(NewTransition("Temporary", 0f).Clip);
        PlayTemporaryState(state);
        return state;
    }

    private void PlayTemporaryState(AnimancerState state)
        => Presentation.GetType().GetMethod("PlayLocomotionTransition", Hidden, null,
            new[] { typeof(AnimancerState), typeof(float) }, null).Invoke(Presentation, new object[] { state, 0f });

    private object Presentation => typeof(CharacterAnimBrain).GetField("presentation", Hidden).GetValue(brain);
    private object InvokePresentation(string method, params object[] args)
        => Presentation.GetType().GetMethod(method, Hidden).Invoke(Presentation, args);

    private object Invoke(string method, params object[] args)
        => typeof(CharacterAnimBrain).GetMethod(method, Hidden).Invoke(brain, args);

    private string CurrentActionName()
    {
        var sm = typeof(CharacterAnimBrain).GetField("actionSM", Hidden).GetValue(brain);
        return sm.GetType().GetProperty("CurrentState").GetValue(sm).GetType().Name;
    }

    private void Advance(float duration)
    {
        int steps = Mathf.CeilToInt(duration / 0.01f);
        for (int i = 0; i < steps; i++)
        {
            animancer.Evaluate(duration / steps);
            InvokePresentation("UpdatePresentationTransitions");
        }
    }
}
#endif
