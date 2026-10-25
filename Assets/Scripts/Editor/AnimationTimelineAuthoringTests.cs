#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class AnimationTimelineAuthoringTests
{
    string folder;
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    [Serializable] public sealed class Callback : IInvokable
    {
        public string value;
        public void Invoke() { }
    }
    readonly List<Object> objects = new();
    T Track<T>(T obj) where T : Object { objects.Add(obj); return obj; }
    [SetUp] public void Setup()
    {
        folder = "Assets/_TimelineAuthoringTests_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", folder.Substring(7));
    }
    [TearDown] public void Cleanup()
    {
        foreach (var window in objects.OfType<SkillAnimationVfxEditorWindow>())
            if (window != null)
            {
                Call(window, "ReleaseHitboxSession");
                Call(window, "ReleaseParrySession");
                Call(window, "ReleaseTimelineDraft");
                Field(window, "authoringTarget", null);
                Call(window, "UpdateAuthoringDirtyState");
            }
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null && !EditorUtility.IsPersistent(objects[i])) { Undo.ClearUndo(objects[i]); Object.DestroyImmediate(objects[i]); }
        AssetDatabase.DeleteAsset(folder);
    }
    AnimationClip Clip(float fps = 30)
    {
        var clip = Track(new AnimationClip { frameRate = fps });
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 1, 1));
        AssetDatabase.CreateAsset(clip, folder + "/Clip" + objects.Count + ".anim");
        return clip;
    }
    SkillDefinition Skill()
    {
        var skill = Track(ScriptableObject.CreateInstance<SkillDefinition>()); skill.name = "Timeline test";
        skill.skillClip = new ClipTransition { Clip = Clip() };
        skill.skillClip.SerializedEvents = new AnimancerEvent.Sequence.Serializable();
        skill.skillClip.SerializedEvents.AddEvent(.2f, name: Name(CombatTimelineEventName.Vfx));
        skill.skillClip.SerializedEvents.AddEvent(.7f, name: Name(CombatTimelineEventName.Vfx));
        skill.skillClip.SerializedEvents.SetNormalizedEndTime(.95f);
        AssetDatabase.CreateAsset(skill, folder + "/Skill" + objects.Count + ".asset");
        AssetDatabase.SaveAssetIfDirty(skill); return skill;
    }
    static StringAsset Name(CombatTimelineEventName name)
    {
        var asset = StringAsset.Find(CombatTimelineEventNames.ToStringReference(name), out _);
        Assert.That(asset, Is.Not.Null, "Existing event name: " + name); return asset;
    }
    AnimationTimelineDraftSession Session(ScriptableObject asset, string entry = "main") => Track(AnimationTimelineDraftSession.Create(asset, entry));
    static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Hidden).Invoke(target, args);
    static void Field(object target, string name, object value) => target.GetType().GetField(name, Hidden).SetValue(target, value);
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Hidden).GetValue(target);
    SkillAnimationVfxEditorWindow Window(SkillDefinition skill, out SetAnimationVfxData authoring)
    {
        var actor = Track(new GameObject("Timeline test actor"));
        authoring = actor.AddComponent<SetAnimationVfxData>(); authoring.SetTimelineSource(skill, "main");
        var selected = Selection.objects; Selection.objects = Array.Empty<Object>();
        var window = Track(ScriptableObject.CreateInstance<SkillAnimationVfxEditorWindow>());
        Call(window, "OnDisable"); Selection.objects = selected;
        Field(window, "authoringTarget", authoring);
        Call(window, "GetSource"); return window;
    }
    GameObject Prefab()
    {
        var go = Track(new GameObject("Timeline test effect"));
        return PrefabUtility.SaveAsPrefabAsset(go, folder + "/Effect.prefab");
    }
    [TestCase(AnimationVfxAnchor.CasterRoot, false)]
    [TestCase(AnimationVfxAnchor.CastOrigin, true)]
    [TestCase(AnimationVfxAnchor.AimTransform, true)]
    [TestCase(AnimationVfxAnchor.CustomChildPath, true)]
    [TestCase(AnimationVfxAnchor.HumanoidBone, true)]
    [TestCase(AnimationVfxAnchor.GenericBone, true)]
    public void AnchorDiagnosticsMatchModelOnlyResolverWithoutChangingDraft(AnimationVfxAnchor anchor, bool fallbackExpected)
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Move(draft.Source(), 0, .35f);
        string sourceJson = EditorJsonUtility.ToJson(skill);
        string draftJson = EditorJsonUtility.ToJson(draft);
        string workingJson = EditorJsonUtility.ToJson(draft.Working(skill));
        var cue = new AnimationVfxCue { anchor = anchor, customAnchorPath = "Missing/Bone", humanoidBone = HumanBodyBones.RightHand };
        SkillAnimationVfxEditorWindow.GetAnchorPreviewInfo(tool, cue, out var resolved, out var fallback);
        Assert.That(resolved, Is.SameAs(tool.ResolveEntryPreviewAnchor(cue)));
        Assert.That(resolved, Is.SameAs(tool.transform));
        Assert.That(!string.IsNullOrEmpty(fallback), Is.EqualTo(fallbackExpected));
        if (fallbackExpected) StringAssert.Contains("Preview fallback: Character Root", fallback);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(sourceJson));
        Assert.That(EditorJsonUtility.ToJson(draft), Is.EqualTo(draftJson));
        Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(workingJson));
    }

    [Test]
    public void AnchorDiagnosticsReportBoundTransformsAndFullHierarchyPaths()
    {
        var actor = Track(new GameObject("Diagnostic character")); actor.SetActive(false);
        var context = actor.AddComponent<PlayerContext>();
        var user = actor.AddComponent<SkillUserSystem>(); context.EnegySystem = user;
        var tool = actor.AddComponent<SetAnimationVfxData>();
        var model = new GameObject("Model"); model.transform.SetParent(actor.transform, false);
        model.AddComponent<Animator>();
        var hand = new GameObject("Hand"); hand.transform.SetParent(model.transform, false);
        foreach (var anchor in new[] { AnimationVfxAnchor.CustomChildPath, AnimationVfxAnchor.GenericBone, AnimationVfxAnchor.CastOrigin, AnimationVfxAnchor.AimTransform })
        {
            Field(user, "castOrigin", hand.transform); Field(user, "aimTransform", hand.transform);
            var cue = new AnimationVfxCue { anchor = anchor, customAnchorPath = anchor == AnimationVfxAnchor.GenericBone ? "Hand" : "Model/Hand" };
            SkillAnimationVfxEditorWindow.GetAnchorPreviewInfo(tool, cue, out var resolved, out var fallback);
            Assert.That(resolved, Is.SameAs(hand.transform));
            Assert.That(resolved, Is.SameAs(tool.ResolveEntryPreviewAnchor(cue)));
            Assert.That(fallback, Is.Null);
            Assert.That(SkillAnimationVfxEditorWindow.AnchorHierarchyPath(resolved), Is.EqualTo("Diagnostic character/Model/Hand"));
        }
        // Root can be the actual bound cast point; equality with root alone does not imply fallback.
        Field(user, "castOrigin", actor.transform);
        SkillAnimationVfxEditorWindow.GetAnchorPreviewInfo(tool, new AnimationVfxCue { anchor = AnimationVfxAnchor.CastOrigin }, out var root, out var rootFallback);
        Assert.That(root, Is.SameAs(actor.transform)); Assert.That(rootFallback, Is.Null);
        SkillAnimationVfxEditorWindow.GetAnchorPreviewInfo(null, new AnimationVfxCue(), out var missing, out var missingReason);
        Assert.That(missing, Is.Null); StringAssert.Contains("No preview anchor", missingReason);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AiresPartyCommandPreviewMatchesRuntimeCuePose(bool preserveHeight)
    {
        var savedSkill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Aires/Aires_Skill_1.asset");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Charactor/Aires.prefab");
        string savedJson = EditorJsonUtility.ToJson(savedSkill);
        var skill = Track(Object.Instantiate(savedSkill));
        Field(skill, "preserveVerticalRootMotion", preserveHeight);
        // Root-relative authoring must remain root-relative when an equipped
        // weapon supplies a different Cast Origin in the real Party Command actor.
        foreach (var cue in skill.SkillVfxEvents) cue.anchor = SkillVfxAnchor.CasterRoot;
        var actor = Track(Object.Instantiate(prefab));
        actor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var tool = actor.GetComponent<SetAnimationVfxData>() ?? actor.AddComponent<SetAnimationVfxData>();
        tool.SetTimelineSource(skill, "main");
        var selection = Selection.objects; Selection.objects = Array.Empty<Object>();
        var window = Track(ScriptableObject.CreateInstance<SkillAnimationVfxEditorWindow>());
        Call(window, "OnDisable"); Selection.objects = selection;
        Field(window, "authoringTarget", tool); Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        string draftJson = EditorJsonUtility.ToJson(draft.Working(skill));
        var source = AnimationVfxTimelineSourceFactory.Create(skill, "main");
        var runtime = new VfxLifecycleTestFixture(); runtime.SetUp();
        var runtimeRoot = Track(new GameObject("Party runtime root"));
        var muzzle = Track(new GameObject("Weapon FirePoint"));
        muzzle.transform.SetParent(runtimeRoot.transform, false);
        muzzle.transform.localPosition = new Vector3(.5f, 2f, 1f);
        muzzle.transform.localRotation = Quaternion.Euler(-42f, 21f, 13f);
        var presenter = runtimeRoot.AddComponent<AnimationVfxPresenter>();
        try
        {
            for (int i = 0; i < source.CueCount; i++)
            {
                var cue = source.GetCue(i);
                float time = source.Transition.SerializedEvents.NormalizedTimes[cue.CueIndex];
                Field(window, "normalizedTime", time); Call(window, "SampleMainAtPlayhead");
                if (preserveHeight)
                    Assert.That(actor.transform.position.y, Is.GreaterThan(.1f), "The authored jump must survive Party Command preview.");
                else
                    Assert.That(actor.transform.position.y, Is.EqualTo(0f).Within(.001f), "Existing planar skills must remain planar.");
                var entry = tool.FindSlot(cue.CueIndex).GetComponentInChildren<SkillVfxAuthoringEntry>(true);
                var preview = Field<GameObject>(entry, "visualPreviewRoot");
                Assert.That(preview, Is.Not.Null);
                // Exercise the real runtime presenter with the same planar actor pose
                // and a root-anchored copy of the production cue. Cast Origin must
                // be different from the root: using the root for both hid this bug.
                runtimeRoot.transform.SetPositionAndRotation(actor.transform.position, actor.transform.rotation);
                var token = presenter.BeginSession(new SkillVfxCueSource(skill.SkillVfxEvents),
                    new AnimationVfxAnchorContext(runtimeRoot.transform, muzzle.transform, runtimeRoot.transform, null));
                presenter.HandleCue(token, cue.CueIndex);
                var spawned = Resources.FindObjectsOfTypeAll<PooledVfxHandle>()
                    .First(h => h.SourcePrefab == cue.Prefab && h.gameObject.activeSelf);
                Assert.That(Vector3.Distance(preview.transform.position, spawned.transform.position), Is.LessThan(.002f), "Aires cue " + cue.CueIndex);
                Assert.That(Quaternion.Angle(preview.transform.rotation, spawned.transform.rotation), Is.LessThan(.02f));
                presenter.EndSession(token);
            }
            Assert.That(EditorJsonUtility.ToJson(savedSkill), Is.EqualTo(savedJson));
            Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(draftJson));
        }
        finally { Call(window, "StopPreview", false); runtime.TearDown(); }
    }

    [Test]
    public void VerticalRootMotionSettingKeepsOtherDraftEditsAndSupportsUndoSave()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = draft.Source(); draft.Move(source, 0, .35f);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var effectData = entry.CreateAnimationData();
        effectData.lifetimeMode = VfxLifetimeMode.Explicit; effectData.explicitLifetime = 1;
        entry.Configure(effectData);
        entry.GetPlacementTransform().localPosition = new Vector3(1, 2, 3);
        string pose = EditorJsonUtility.ToJson(entry.GetPlacementTransform());
        string original = EditorJsonUtility.ToJson(skill);
        Undo.IncrementCurrentGroup();
        Call(window, "SetPreserveVerticalRootMotion", source, true);
        Undo.FlushUndoRecordObjects();
        Assert.That(draft.Working(skill).PreserveVerticalRootMotion, Is.True);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Undo.PerformUndo();
        Assert.That(draft.Working(skill).PreserveVerticalRootMotion, Is.False);
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.35f));
        Undo.PerformRedo();
        Assert.That(draft.Working(skill).PreserveVerticalRootMotion, Is.True);
        Assert.That(EditorJsonUtility.ToJson(entry.GetPlacementTransform()), Is.EqualTo(pose));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.PreserveVerticalRootMotion, Is.True);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.35f));
    }

    public System.Collections.IEnumerator RuntimeAiresPartyCommandJump()
    {
        var saved = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Aires/Aires_Skill_1.asset");
        string original = EditorJsonUtility.ToJson(saved);
        var runtime = new VfxLifecycleTestFixture(); runtime.SetUp();
        try
        {
            foreach (bool preserve in new[] { false, true })
            {
                var skill = Track(Object.Instantiate(saved));
                Field(skill, "preserveVerticalRootMotion", preserve);
                foreach (var cue in skill.SkillVfxEvents) cue.anchor = SkillVfxAnchor.CasterRoot;
                // Remove blend-in only on the temporary copy to measure authored displacement.
                skill.skillClip.FadeDuration = 0;
                var actor = Track(new GameObject("Aires jump runtime actor"));
                actor.transform.position = new Vector3(preserve ? 1100 : 1000, 10, 1000);
                var cc = actor.AddComponent<CharacterController>();
                cc.center = Vector3.up; cc.height = 2; cc.radius = .3f;
                actor.AddComponent<CharacterMovementMotor>();
                var model = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Charactor/Aires.prefab")));
                model.transform.SetParent(actor.transform, false);
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                var animator = model.GetComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var graph = model.AddComponent<AnimancerComponent>(); graph.Animator = animator;
                var brain = model.AddComponent<CharacterAnimBrain>(); Field(brain, "animancer", graph);
                brain.SetAnimProfileOverride(AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>("Assets/Data/Animation/Aires/Aires_AnimProfile.asset"));
                var driver = model.AddComponent<RootMotionCCDriver>(); driver.Configure(brain, cc, animator);
                var vfxErrors = new List<float>();
                brain.SkillAnimationVfxCueRaised += signal =>
                {
                    foreach (var cue in skill.SkillVfxEvents.Where(c => c.cueIndex == signal.CueIndex))
                    {
                        AnimationVfxAnchorResolver.ResolvePose(actor.transform, cue, out var expected, out var rotation);
                        var instances = Resources.FindObjectsOfTypeAll<PooledVfxHandle>()
                            .Where(h => h.SourcePrefab == cue.prefab && h.gameObject.activeSelf).ToArray();
                        vfxErrors.Add(instances.Length == 0 ? float.PositiveInfinity :
                            instances.Min(h => Vector3.Distance(h.transform.position, expected) +
                                Quaternion.Angle(h.transform.rotation, rotation) * .01f));
                    }
                };
                Assert.That(brain.TryPlaySkill(701, skill, skill.GetCastPointNormalized(), null, true), Is.True);
                Assert.That(brain.RootMotionPlanarOnly, Is.EqualTo(!preserve));
                Assert.That(brain.RootMotionYawActive, Is.True, "Keeping jump height must not remove helper yaw.");
                float start = actor.transform.position.y, peak = start;
                var state = graph.Layers[0].CurrentState;
                // Drive the real imported animation through OnAnimatorMove and the CC motor.
                for (int i = 0; i < 180 && brain.IsSkillPlaybackActive; i++)
                {
                    graph.Evaluate(1f / 60f);
                    peak = Mathf.Max(peak, actor.transform.position.y);
                    if (i % 15 == 0) yield return null;
                }
                if (preserve) Assert.That(peak - start, Is.GreaterThan(2f));
                else Assert.That(peak - start, Is.LessThan(.01f));
                Assert.That(vfxErrors.Count, Is.EqualTo(skill.SkillVfxEvents.Count), "Both actual timeline cues must spawn.");
                Assert.That(vfxErrors.All(e => e < .01f), Is.True, "VFX must use the jumping actor root at its event: " + string.Join(",", vfxErrors));
                Assert.That(Mathf.Abs(actor.transform.position.y - start), Is.LessThan(.25f), "The jump must land near its starting height.");
                if (brain.IsSkillPlaybackActive) state.SharedEvents.OnEnd();
                Assert.That(brain.RootMotionActive, Is.False, "Completion must release movement ownership.");
                Object.DestroyImmediate(actor);
            }
            Assert.That(EditorJsonUtility.ToJson(saved), Is.EqualTo(original));
        }
        finally { runtime.TearDown(); }
    }

    [TestCase("PartyCommand", false)]
    [TestCase("PartyCommand", true)]
    [TestCase("FullClip", false)]
    [TestCase("FullClip", true)]
    [TestCase("InPlace", false)]
    [TestCase("InPlace", true)]
    public void PreviewMotionPolicyRestoresNestedActorAndKeepsClipPose(string policy, bool nested)
    {
        var actor = Track(new GameObject("Preview actor")); actor.transform.position = new Vector3(4, 5, 6);
        var model = nested ? Track(new GameObject("Preview model")) : actor;
        if (nested) model.transform.SetParent(actor.transform, false);
        var animator = model.AddComponent<Animator>(); var clip = Clip();
        clip.SetCurve("", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0, 0, 1, 3));
        var bone = Track(new GameObject("Bone")); bone.transform.SetParent(model.transform, false);
        clip.SetCurve("Bone", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0, 0, 1, 2));
        var type = typeof(SkillAnimationVfxEditorWindow).GetNestedType("AnimationPreviewSession", BindingFlags.NonPublic);
        var session = Activator.CreateInstance(type, true);
        var mode = Enum.Parse(typeof(SkillAnimationVfxEditorWindow).GetNestedType("PreviewMotion", BindingFlags.NonPublic), policy);
        try
        {
            type.GetMethod("ConfigureForMotion").Invoke(session, new object[] { animator, clip, actor.transform, mode });
            foreach (float time in new[] { .2f, .9f, .4f, .8f })
                type.GetMethod("Sample").Invoke(session, new object[] { time });
            Assert.That(actor.transform.position.x, Is.EqualTo(policy == "InPlace" ? 4f : 4.8f).Within(.001f));
            Assert.That(actor.transform.position.y, Is.EqualTo(policy == "FullClip" ? 7.4f : 5f).Within(.001f));
            Assert.That(bone.transform.localPosition.y, Is.EqualTo(1.6f).Within(.001f), "Bone animation must not be flattened.");
            if (nested) Assert.That(model.transform.localPosition, Is.EqualTo(Vector3.zero));
        }
        finally { type.GetMethod("Stop").Invoke(session, null); }
        Assert.That(actor.transform.position, Is.EqualTo(new Vector3(4, 5, 6)));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void VfxScrubAndPlaybackUseSameEventPose(bool cutscene, bool follow)
    {
        foreach (var anchorKind in new[] { AnimationVfxAnchor.CasterRoot, AnimationVfxAnchor.CastOrigin, AnimationVfxAnchor.GenericBone })
        {
            var skill = CutsceneSkill(); var window = Window(skill, out var tool);
            tool.gameObject.AddComponent<Animator>();
            Field(tool, "characterRoot", tool.transform); Field(tool, "cutsceneCharacterRoot", tool.transform);
            var bone = Track(new GameObject("Anchor")).transform; bone.SetParent(tool.transform, false);
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            var source = draft.Source();
            if (cutscene) ((IAnimationVfxTimelineMultiMode)source).SetMode(true);
            // Exercise a dirty event time, not only saved marker times.
            draft.Move(source, 0, .25f);
            var clip = source.Transition.Clip;
            clip.SetCurve("Anchor", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0, 0, 1, 2));
            tool.LoadAllTimelineVfxData();
            var entries = new List<SkillVfxAuthoringEntry>();
            var starts = new List<float>();
            foreach (var slot in tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true)
                         .Where(s => s.AuthoringEntry == (cutscene ? "cutscene" : "main")))
            {
                tool.AddEmptyEntryToSlot(slot);
                var entry = slot.GetComponentInChildren<SkillVfxAuthoringEntry>(true);
                var data = entry.CreateAnimationData(); data.prefab = Prefab();
                data.action = slot.CueIndex == 0 ? AnimationVfxAction.OneShot : AnimationVfxAction.StartLoop;
                data.loopKey = "Loop " + slot.CueIndex; data.lifetimeMode = VfxLifetimeMode.Explicit; data.explicitLifetime = 3f;
                data.anchor = anchorKind; data.customAnchorPath = "Anchor";
                data.anchorMode = follow ? AnimationVfxAnchorMode.FollowAnchor : AnimationVfxAnchorMode.WorldSpace;
                entry.Configure(data); entries.Add(entry);
                starts.Add(source.Transition.SerializedEvents.NormalizedTimes[slot.CueIndex]);
            }
            Field(window, "_cutsceneSkillFraction", .5f); Field(window, "_playheadInCutscene", cutscene);
            string saved = EditorJsonUtility.ToJson(skill), working = EditorJsonUtility.ToJson(draft.Working(skill));
            string sampleMethod = cutscene ? "SampleCutsceneAtPlayhead" : "SampleMainAtPlayhead";
            string timeField = cutscene ? "_cutsceneNormalizedTime" : "normalizedTime";
            try
            {
                Field(window, timeField, 0f); Call(window, sampleMethod);
                var preview = Field<object>(window, "previewSession");
                // Simulate continuous Play with frames deliberately skipping event times.
                foreach (float time in new[] { .17f, .36f, .58f, .83f })
                {
                    Field(window, timeField, time);
                    preview.GetType().GetMethod("Sample").Invoke(preview, new object[] { time });
                    Call(window, cutscene ? "SampleCutsceneTimelineVfx" : "SampleTimelineVfx", clip, false);
                }
                var positions = entries.Select(e => Field<GameObject>(e, "visualPreviewRoot").transform.position).ToArray();
                var rotations = entries.Select(e => Field<GameObject>(e, "visualPreviewRoot").transform.rotation).ToArray();
                if (!follow)
                    for (int i = 0; i < entries.Count; i++)
                        Assert.That(positions[i].x, Is.EqualTo(starts[i]).Within(.001f), "World Space must spawn at the exact event pose.");
                foreach (float time in new[] { .4f, .6f, .83f, .5f, .83f })
                {
                    Field(window, timeField, time); Call(window, sampleMethod);
                }
                for (int i = 0; i < entries.Count; i++)
                {
                    var root = Field<GameObject>(entries[i], "visualPreviewRoot");
                    Assert.That(Vector3.Distance(root.transform.position, positions[i]), Is.LessThan(.001f), anchorKind.ToString());
                    Assert.That(Quaternion.Angle(root.transform.rotation, rotations[i]), Is.LessThan(.01f));
                }
                Assert.That(tool.transform.position.x, Is.EqualTo(.83f).Within(.001f), "Restore actor to playhead after sampling event origins.");
                Assert.That(Field<float>(window, timeField), Is.EqualTo(.83f));
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(saved));
                Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
            }
            finally { Call(window, "StopPreview", false); }
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void VfxAnchorEditResamplesSamePlayheadAndPreservesDraft(bool cutscene, bool playing)
    {
        var skill = CutsceneSkill(); var window = Window(skill, out var tool);
        tool.gameObject.AddComponent<Animator>();
        Field(tool, "characterRoot", tool.transform);
        Field(tool, "cutsceneCharacterRoot", tool.transform);
        var anchor = Track(new GameObject("Anchor")).transform;
        anchor.SetParent(tool.transform, false);
        tool.LoadAllTimelineVfxData();
        var slot = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true)
            .First(s => s.AuthoringEntry == (cutscene ? "cutscene" : "main"));
        tool.AddEmptyEntryToSlot(slot);
        var entry = slot.GetComponentInChildren<SkillVfxAuthoringEntry>(true);
        var data = entry.CreateAnimationData();
        data.prefab = Prefab(); data.action = AnimationVfxAction.StartLoop; data.loopKey = "Anchor test";
        entry.Configure(data);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = draft.Source(); draft.Move(source, 0, .25f);
        string original = EditorJsonUtility.ToJson(skill), working = EditorJsonUtility.ToJson(draft.Working(skill));
        string id = draft.IdAt(source, 0); Field(window, "selectedEventId", id);
        // The hidden fixture does not run the layout pass that sets the split.
        Field(window, "_cutsceneSkillFraction", .5f);
        Field(window, "normalizedTime", .55f); Field(window, "_cutsceneNormalizedTime", .65f);
        Field(window, "_playheadInCutscene", cutscene); Field(window, "isPlaying", playing);
        var selection = Selection.objects;
        try
        {
            Call(window, "RefreshVfxPreviewAtPlayhead");
            Call(window, "PerformPendingScrubSample");
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot"), Is.Not.Null);
            using (var serialized = new SerializedObject(entry))
            {
                serialized.FindProperty("anchor").enumValueIndex = (int)AnimationVfxAnchor.CustomChildPath;
                serialized.FindProperty("customAnchorPath").stringValue = "Anchor";
                serialized.FindProperty("parentToAnchor").boolValue = true;
                serialized.ApplyModifiedProperties();
            }
            Call(window, "RefreshVfxPreviewAtPlayhead");
            Assert.That(Field<bool>(window, "_scrubSamplePending"), Is.True);
            Assert.That(Field<bool>(window, "_scrubSampleIsCutscene"), Is.EqualTo(cutscene));
            Call(window, "PerformPendingScrubSample");
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot").transform.parent, Is.SameAs(anchor));
            Assert.That(Field<bool>(window, "isPlaying"), Is.EqualTo(playing));
            Assert.That(Field<bool>(window, "_playheadInCutscene"), Is.EqualTo(cutscene));
            Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.55f));
            Assert.That(Field<float>(window, "_cutsceneNormalizedTime"), Is.EqualTo(.65f));
            Assert.That(Field<string>(window, "selectedEventId"), Is.EqualTo(id));
            Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
            Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
            Assert.That(Selection.objects, Is.EqualTo(selection));
        }
        finally { Call(window, "StopPreview", false); }
    }
    [Test]
    public void SelectionLockKeepsDirtyDraftAndSelectedEvent()
    {
        var skill = Skill(); var window = Window(skill, out var authoring);
        var other = Track(new GameObject("Other Timeline actor")).AddComponent<SetAnimationVfxData>();
        other.SetTimelineSource(Skill(), "main");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var session = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        string id = session.IdAt(source, 0), original = EditorJsonUtility.ToJson(skill);
        session.Move(source, 0, .4f);
        Field(window, "selectedEventId", id);
        Field(window, "selectionLocked", true);
        var selected = Selection.objects;
        try
        {
            Selection.activeGameObject = other.gameObject;
            Call(window, "OnSelectionChanged");
            Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.SameAs(authoring));
            Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(session));
            Assert.That(Field<string>(window, "selectedEventId"), Is.EqualTo(id));
            Assert.That(source.Transition.SerializedEvents.NormalizedTimes[session.IndexOf(source, id)], Is.EqualTo(.4f));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally { Selection.objects = selected; }
    }
    [TestCase(false)]
    [TestCase(true)]
    public void SelectionCanFollowWhenUnlockedOrExplicitlyRequested(bool explicitlyRequested)
    {
        var window = Window(Skill(), out _);
        var other = Track(new GameObject("Other Timeline actor")).AddComponent<SetAnimationVfxData>();
        var otherSkill = Skill(); other.SetTimelineSource(otherSkill, "main");
        Field(window, "selectionLocked", explicitlyRequested);
        var selected = Selection.objects;
        try
        {
            Selection.activeGameObject = other.gameObject;
            if (explicitlyRequested) Call(window, "TryUseCurrentSelection", true);
            else Call(window, "OnSelectionChanged");
            Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.SameAs(other));
            Assert.That(other.TimelineSourceAsset, Is.SameAs(otherSkill));
            Assert.That(Field<bool>(window, "selectionLocked"), Is.EqualTo(explicitlyRequested));
        }
        finally { Selection.objects = selected; }
    }
    [TestCase(false)] [TestCase(true)]
    public void HierarchyUnsupportedSelectionKeepsDirtyDraftAndDoesNotCreateComponents(bool hitbox)
    {
        var window=Window(WorkspaceSkill(),out var tool); Field(window,"hitboxMode",hitbox);
        var session=Field<AnimationTimelineDraftSession>(window,"timelineDraft"); var source=session.Source(); session.Move(source,0,.35f);
        var model=Track(new GameObject("Unconfigured character")); model.AddComponent<Animator>();
        var selection=Selection.objects;
        try
        {
            Selection.activeGameObject=model; Call(window,"OnSelectionChanged"); Call(window,"TryUseCurrentSelection",true);
            Assert.That(Field<SetAnimationVfxData>(window,"authoringTarget"),Is.SameAs(tool));
            Assert.That(Field<AnimationTimelineDraftSession>(window,"timelineDraft"),Is.SameAs(session));
            Assert.That(session.IsDirty,Is.True); Assert.That(model.GetComponent<SetAnimationVfxData>(),Is.Null);
            Assert.That(AnimationVfxHierarchySelection.Resolve(model,out var reason),Is.Null); Assert.That(reason,Does.Contain("no Animation VFX"));
        }
        finally { Selection.objects=selection; }
    }
    [Test]
    public void HierarchyContainerDoesNotChooseFirstActorAndExternalRootResolves()
    {
        var parent=Track(new GameObject("Two characters"));
        var first=Track(new GameObject("A")).AddComponent<SetAnimationVfxData>(); first.transform.SetParent(parent.transform);
        var second=Track(new GameObject("B")).AddComponent<SetAnimationVfxData>(); second.transform.SetParent(parent.transform);
        Assert.That(AnimationVfxHierarchySelection.Resolve(parent,out var reason),Is.Null); Assert.That(reason,Does.Contain("multiple"));
        Assert.That(AnimationVfxHierarchySelection.Resolve(first.gameObject,out _),Is.SameAs(first));
        var root=Track(new GameObject("External VFX root")); Field(first,"sourceVfxRoot",root.transform);
        Assert.That(AnimationVfxHierarchySelection.Resolve(root,out _),Is.SameAs(first));
        Field(second,"sourceVfxRoot",root.transform);
        Assert.That(AnimationVfxHierarchySelection.Resolve(root,out _),Is.Null);
    }
    [Test]
    public void HitboxFollowsExistingTargetAndUnlockImmediatelyUsesSelection()
    {
        var window=Window(WorkspaceSkill(),out var tool); Field(window,"hitboxMode",true); Field(window,"selectionLocked",true);
        var other=Track(new GameObject("Other model")).AddComponent<SetAnimationVfxData>(); other.SetTimelineSource(WorkspaceSkill(),"main");
        var bone=Track(new GameObject("Bone"));bone.transform.SetParent(other.transform);
        var selection=Selection.objects;
        try
        {
            Selection.activeGameObject=bone;Call(window,"OnSelectionChanged");
            Assert.That(Field<SetAnimationVfxData>(window,"authoringTarget"),Is.SameAs(tool));
            Call(window,"SetSelectionLocked",false);
            Assert.That(Field<SetAnimationVfxData>(window,"authoringTarget"),Is.SameAs(other));
            Assert.That(Selection.activeGameObject,Is.SameAs(bone));
        }
        finally { Selection.objects=selection; }
    }
    [Test]
    public void HierarchySlotSelectsItsEventWithoutRebuildingEffects()
    {
        var window=Window(Skill(),out var tool);var session=Field<AnimationTimelineDraftSession>(window,"timelineDraft");
        var slot=tool.FindSlot(1);tool.AddPrefabsToSlot(slot,new[]{Prefab(),Prefab()});
        var effects=slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(); var selection=Selection.objects;
        try
        {
            Selection.activeGameObject=effects[0].gameObject;Call(window,"OnSelectionChanged");
            Assert.That(Field<string>(window,"selectedEventId"),Is.EqualTo(session.IdAt(session.Source(),1)));
            Assert.That(Field<float>(window,"normalizedTime"),Is.EqualTo(.7f).Within(.0001));
            Assert.That(slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(),Is.EquivalentTo(effects));
            Assert.That(Field<AnimationTimelineDraftSession>(window,"timelineDraft"),Is.SameAs(session));
        }
        finally { Selection.objects=selection; }
    }
    [Test]
    public void DetachedSlotBlocksSaveAndRepairPreservesDraftEffectsAndUndo()
    {
        var skill=Skill();var window=Window(skill,out var tool);var session=Field<AnimationTimelineDraftSession>(window,"timelineDraft");
        var slot=tool.FindSlot(0);tool.AddPrefabsToSlot(slot,new[]{Prefab(),Prefab()});
        var effects=slot.GetComponentsInChildren<SkillVfxAuthoringEntry>();effects[0].transform.position=new Vector3(2,3,4);
        string before=EditorJsonUtility.ToJson(skill);var data=effects.Select(e=>JsonUtility.ToJson(e.CreateAnimationData())).ToArray();
        var wrong=Track(new GameObject("Wrong owner")).AddComponent<SetAnimationVfxData>();wrong.SetTimelineSource(Skill(),"main");
        Undo.SetTransformParent(slot.transform,wrong.transform,"Detach test slot");
        Assert.That(AnimationVfxHierarchySelection.Resolve(effects[0].gameObject,out _),Is.SameAs(tool));
        Assert.That(slot.ResolveAuthoring(),Is.Null);
        Assert.That(window.TrySaveAllChanges(out var error),Is.False);Assert.That(error,Does.Contain("slot"));
        Assert.That(wrong.CollectVfxSlotOwnershipIssues(),Is.Not.Empty);
        Assert.That(tool.RepairVfxSlotParent(slot,out error),Is.True,error);
        Assert.That(slot.transform.parent,Is.SameAs(tool.transform)); Assert.That(effects[0].transform.position,Is.EqualTo(new Vector3(2,3,4)));
        Assert.That(effects.Select(e=>JsonUtility.ToJson(e.CreateAnimationData())),Is.EqualTo(data));
        Assert.That(Field<AnimationTimelineDraftSession>(window,"timelineDraft"),Is.SameAs(session));
        Undo.FlushUndoRecordObjects();Undo.PerformUndo();Assert.That(slot.transform.parent,Is.SameAs(wrong.transform));
        Undo.PerformRedo();Assert.That(slot.transform.parent,Is.SameAs(tool.transform));
        Assert.That(EditorJsonUtility.ToJson(skill),Is.EqualTo(before));Assert.That(tool.CollectVfxSlotOwnershipIssues(),Is.Empty);
    }
    [Test]
    public void SlotBindingSurvivesSerializationAndSourceSwitchRebuildsOnlyItsOwner()
    {
        var window=Window(Skill(),out var tool);var slot=tool.FindSlot(0);
        // EditorJsonUtility writes file references, which do not exist yet for
        // this transient scene actor. JsonUtility preserves its live instance ID.
        string json=JsonUtility.ToJson(slot);slot.BindAuthoring(null,null,null);JsonUtility.FromJsonOverwrite(json,slot);
        Assert.That(slot.AuthoringOwner,Is.SameAs(tool));Assert.That(slot.AuthoringSource,Is.SameAs(tool.TimelineSourceAsset));
        var next=Skill();Call(window,"SetSourceSelection",next,"main");Call(window,"GetSource");
        Assert.That(tool.FindSlot(0).AuthoringSource,Is.SameAs(next));Assert.That(tool.CollectVfxSlotOwnershipIssues(),Is.Empty);
    }

    SkillDefinition CutsceneSkill()
    {
        var skill = Skill();
        Field(skill, "isCutsceneSkill", true);
        skill.CutsceneDef.characterCutsceneClip = new ClipTransition
        {
            Clip = Clip(24), SerializedEvents = new AnimancerEvent.Sequence.Serializable()
        };
        skill.CutsceneDef.characterCutsceneClip.SerializedEvents.AddEvent(.3f, name: Name(CombatTimelineEventName.Vfx));
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        return skill;
    }

    [TestCase(false, true, "main")]
    [TestCase(false, true, "cutscene")]
    [TestCase(true, true, "main")]
    [TestCase(true, true, "cutscene")]
    [TestCase(true, false, "main")]
    public void SourceSwitchRemovesPreviousSkillSlotsAcrossAllModes(bool oldMulti, bool nextMulti, string nextEntry)
    {
        var skill = oldMulti ? CutsceneSkill() : Skill();
        var window = Window(skill, out var tool);
        if (oldMulti) tool.LoadAllTimelineVfxData();
        var oldSlots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        if (oldMulti) oldSlots.First(s => s.AuthoringEntry == "cutscene").transform.parent.gameObject.SetActive(false);
        var prop = Track(new GameObject("Keep non-VFX child")); prop.transform.SetParent(tool.transform);
        var other = Track(new GameObject("Other owner")).AddComponent<SetAnimationVfxData>();
        other.SetTimelineSource(Skill(), "main");
        var otherSlots = other.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        var next = nextMulti ? CutsceneSkill() : Skill();
        string original = EditorJsonUtility.ToJson(skill), nextOriginal = EditorJsonUtility.ToJson(next);

        Call(window, "SetSourceSelection", next, nextEntry);
        Call(window, "GetSource");

        Assert.That(tool.TimelineSourceAsset, Is.SameAs(next));
        Assert.That(oldSlots.All(s => s == null), Is.True, "No previous-skill slots may survive in another mode or the flat root.");
        var slots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        Assert.That(slots, Is.Not.Empty);
        Assert.That(slots.All(s => s.AuthoringSource == next && tool.IsVfxSlotAttached(s)), Is.True);
        Assert.That(tool.CollectVfxSlotOwnershipIssues(), Is.Empty);
        Assert.That(prop != null && prop.transform.parent == tool.transform, Is.True);
        Assert.That(otherSlots.All(s => s != null && other.IsVfxSlotAttached(s)), Is.True);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(EditorJsonUtility.ToJson(next), Is.EqualTo(nextOriginal));
    }

    [Test]
    public void SourceSwitchUndoRestoresBothModesAndSourceTogether()
    {
        var skill = CutsceneSkill();
        var tool = Track(new GameObject("Source switch undo actor")).AddComponent<SetAnimationVfxData>();
        tool.SetTimelineSource(skill, "main"); tool.LoadAllTimelineVfxData();
        var oldSlots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        tool.AddEmptyEntryToSlot(oldSlots.First(s => s.AuthoringEntry == "cutscene"));
        var effect = tool.GetComponentInChildren<SkillVfxAuthoringEntry>(true);
        effect.transform.localPosition = new Vector3(2, 3, 4);
        var next = CutsceneSkill();
        Undo.FlushUndoRecordObjects();
        tool.SetTimelineSource(next, "main");
        Undo.FlushUndoRecordObjects();
        Undo.PerformUndo();
        Assert.That(tool.TimelineSourceAsset, Is.SameAs(skill));
        var restored = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        Assert.That(restored.Length, Is.EqualTo(3));
        Assert.That(restored.All(s => s.AuthoringSource == skill && tool.IsVfxSlotAttached(s)), Is.True);
        Assert.That(tool.GetComponentInChildren<SkillVfxAuthoringEntry>(true).transform.localPosition, Is.EqualTo(new Vector3(2, 3, 4)));
        Undo.PerformRedo();
        Assert.That(tool.TimelineSourceAsset, Is.SameAs(next));
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).All(s => s.AuthoringSource == next), Is.True);
        Assert.That(tool.CollectVfxSlotOwnershipIssues(), Is.Empty);
    }

    [Test]
    public void SameSkillModeSwitchKeepsBothDirtyDraftsAndSlotIdentity()
    {
        var skill = CutsceneSkill(); var window = Window(skill, out var tool);
        tool.LoadAllTimelineVfxData();
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var main = draft.Source(); var cutscene = draft.Source();
        ((IAnimationVfxTimelineMultiMode)cutscene).SetMode(true);
        draft.Move(main, 0, .4f); draft.Move(cutscene, 0, .6f);
        string mainId = draft.IdAt(main, 0), cutsceneId = draft.IdAt(cutscene, 0);
        var slots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        foreach (var slot in slots) tool.AddEmptyEntryToSlot(slot);
        var entries = tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
        for (int i = 0; i < entries.Length; i++) entries[i].transform.localPosition = new Vector3(i + 1, 2, 3);
        var poses = entries.Select(e => e.transform.localPosition).ToArray();
        string original = EditorJsonUtility.ToJson(skill), working = EditorJsonUtility.ToJson(draft.Working(skill));

        Call(window, "SetSourceSelection", skill, "cutscene");
        Call(window, "GetSource");
        tool.SetTimelineSource(skill, "main"); // Inspector/public API uses the same session guard.
        Call(window, "GetSource");

        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
        Assert.That(draft.IdAt(main, 0), Is.EqualTo(mainId));
        Assert.That(draft.IdAt(cutscene, 0), Is.EqualTo(cutsceneId));
        Assert.That(slots.All(s => s != null && tool.IsVfxSlotAttached(s)), Is.True);
        Assert.That(entries.Select(e => e.transform.localPosition), Is.EqualTo(poses));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));

        // Revert just Main's VFX authoring must not clear Cutscene's dirty effects.
        var cutsceneSlots = slots.Where(s => s.AuthoringEntry == "cutscene").ToArray();
        tool.LoadTimelineVfxData(main);
        Assert.That(cutsceneSlots.All(s => s != null), Is.True);
        Assert.That(cutsceneSlots[0].GetComponentInChildren<SkillVfxAuthoringEntry>(true), Is.Not.Null);
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RejectedSourceSwitchPreservesDirtyDraftAndEverySlot(bool invalidSave)
    {
        var skill = CutsceneSkill(); var window = Window(skill, out var tool);
        tool.LoadAllTimelineVfxData();
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Move(draft.Source(), 0, .4f);
        var slots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        tool.AddEmptyEntryToSlot(slots.First(s => s.AuthoringEntry == "cutscene"));
        string before = EditorJsonUtility.ToJson(draft), original = EditorJsonUtility.ToJson(skill);
        bool guardCalled = false;
        tool.TimelineSourceChangeGuard = (asset, entry) =>
        {
            guardCalled = true;
            if (!invalidSave) return false; // Cancel.
            bool saved = window.TrySaveAllChanges(out var error);
            Assert.That(error, Does.Contain("prefab"));
            return saved;
        };
        tool.SetTimelineSource(CutsceneSkill(), "main");
        Assert.That(guardCalled, Is.True);
        Assert.That(tool.TimelineSourceAsset, Is.SameAs(skill));
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(EditorJsonUtility.ToJson(draft), Is.EqualTo(before));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(slots.All(s => s != null && tool.IsVfxSlotAttached(s)), Is.True);
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length, Is.EqualTo(1));
    }

    [Test]
    public void CutsceneSlotRepairsIntoItsOwnModeAndKeepsMainDraft()
    {
        var skill=Skill();Field(skill,"isCutsceneSkill",true);
        skill.CutsceneDef.characterCutsceneClip=new ClipTransition {Clip=Clip(24),SerializedEvents=new AnimancerEvent.Sequence.Serializable()};
        skill.CutsceneDef.characterCutsceneClip.SerializedEvents.AddEvent(.3f,name:Name(CombatTimelineEventName.Vfx));
        var window=Window(skill,out var tool);var draft=Field<AnimationTimelineDraftSession>(window,"timelineDraft");
        draft.Move(draft.Source(),0,.4f);
        var cutscene=draft.Source(); ((IAnimationVfxTimelineMultiMode)cutscene).SetMode(true);
        Assert.That(tool.EnsureTimelineVfxSlot(cutscene,0),Is.True);
        var slot=tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).Single(s=>s.AuthoringEntry=="cutscene");
        var parent=slot.transform.parent;Undo.SetTransformParent(slot.transform,null,"Detach cutscene slot");
        Assert.That(tool.RepairVfxSlotParent(slot,out var error),Is.True,error);
        Assert.That(slot.transform.parent,Is.SameAs(parent));Assert.That(draft.IsDirty,Is.True);
        var selection=Selection.objects;
        try
        {
            Selection.activeGameObject=slot.gameObject;Call(window,"OnSelectionChanged");
            Assert.That(tool.TimelineEntryId,Is.EqualTo("cutscene"));Assert.That(Field<AnimationTimelineDraftSession>(window,"timelineDraft"),Is.SameAs(draft));
        }
        finally { Selection.objects=selection; }
    }
    [Test]
    public void StandaloneCutsceneKeepsSlotsAccessibleAfterPreviewSelectsMain()
    {
        var window=Window(Skill(),out var tool);
        var cutscene=Track(ScriptableObject.CreateInstance<CutsceneDefSO>());
        cutscene.cutscene.characterCutsceneClip=new ClipTransition {Clip=Clip(24),SerializedEvents=new AnimancerEvent.Sequence.Serializable()};
        cutscene.cutscene.characterCutsceneClip.SerializedEvents.AddEvent(.2f,name:Name(CombatTimelineEventName.Vfx));
        AssetDatabase.CreateAsset(cutscene,folder+"/Cutscene.asset");
        Call(window,"SetSourceSelection",cutscene,"cutscene");Call(window,"GetSource");
        var slot=tool.FindSlot(0);Assert.That(slot,Is.Not.Null);Assert.That(slot.AuthoringEntry,Is.EqualTo("cutscene"));
        Assert.That(slot.AuthoringSource,Is.SameAs(cutscene));Assert.That(tool.IsVfxSlotAttached(slot),Is.True);
    }
    [Test]
    public void ComboSlotFromAnotherEntryCannotBeSilentlySavedOrRepaired()
    {
        var child=Skill();var combo=Skill();combo.comboEnabled=true;
        Field(combo,"comboSteps",new List<SkillComboStep>{new SkillComboStep(child,"a",new Vector2(.2f,.6f),false),new SkillComboStep(child,"b",new Vector2(.2f,.6f),false)});
        var window=Window(child,out var tool);Call(window,"SetSourceSelection",combo,"a");Call(window,"GetSource");
        var slot=tool.FindSlot(0);Assert.That(slot.AuthoringEntry,Is.EqualTo("a"));
        tool.RestoreTimelineSelectionWithoutRebuild(combo,"b");
        Assert.That(tool.IsVfxSlotAttached(slot),Is.False);Assert.That(tool.CollectVfxSlotOwnershipIssues(),Is.Not.Empty);
        Assert.That(tool.RepairVfxSlotParent(slot,out _),Is.False);
        tool.RestoreTimelineSelectionWithoutRebuild(combo,"a");Assert.That(tool.IsVfxSlotAttached(slot),Is.True);
    }
    [Test]
    public void LegacySlotInInactiveCutsceneGroupAdoptsTheCutsceneEntry()
    {
        var skill=Skill();Field(skill,"isCutsceneSkill",true);
        skill.CutsceneDef.characterCutsceneClip=new ClipTransition {Clip=Clip(24),SerializedEvents=new AnimancerEvent.Sequence.Serializable()};
        skill.CutsceneDef.characterCutsceneClip.SerializedEvents.AddEvent(.3f,name:Name(CombatTimelineEventName.Vfx));
        var window=Window(skill,out var owner);var source=Field<AnimationTimelineDraftSession>(window,"timelineDraft").Source();
        ((IAnimationVfxTimelineMultiMode)source).SetMode(true);owner.EnsureTimelineVfxSlot(source,0);
        var slot=owner.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).Single(s=>s.AuthoringEntry=="cutscene");
        slot.BindAuthoring(null,null,null);slot.transform.parent.gameObject.SetActive(false);
        owner.BindExistingVfxSlotOwners();
        Assert.That(slot.AuthoringEntry,Is.EqualTo("cutscene"));Assert.That(owner.IsVfxSlotAttached(slot),Is.True);
        Assert.That(AnimationVfxHierarchySelection.Resolve(slot.gameObject,out _),Is.SameAs(owner));
        Assert.That(owner.CollectVfxSlotOwnershipIssues(),Is.Empty);
        owner.AddEmptyEntryToSlot(slot);slot.SetCueIndex(1);
        Assert.That(slot.GetComponentInChildren<SkillVfxAuthoringEntry>(true).CreateAnimationData().cueIndex,Is.EqualTo(1),"Inactive slots must remain the authority for effect indices after reordering.");
    }
    [Test]
    public void CreatingSlotUndoRedoRestoresParentAndOwnership()
    {
        var window=Window(Skill(),out var tool);var source=(IAnimationVfxTimelineSource)Call(window,"GetSource");
        Field(window,"normalizedTime",.45f);Call(window,"AddEventAtPlayhead",source,CombatTimelineEventName.Vfx,false);
        Undo.FlushUndoRecordObjects();Undo.PerformUndo();
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).Length,Is.EqualTo(2));
        Undo.PerformRedo();
        var slots=tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);Assert.That(slots.Length,Is.EqualTo(3));
        Assert.That(slots.All(s=>s.AuthoringOwner==tool&&s.AuthoringSource==tool.TimelineSourceAsset&&tool.IsVfxSlotAttached(s)),Is.True);
        Assert.That(tool.CollectVfxSlotOwnershipIssues(),Is.Empty);
    }
    [Test]
    public void SlotOwnerSurvivesSavingAndReloadingAnIsolatedHierarchy()
    {
        // Prefab Contents gives this test an isolated scene even when Test Runner
        // has an untitled scene open, without saving or closing the user's scene.
        var wrapper=Track(new GameObject("Saved hierarchy"));
        var actor=Track(new GameObject("Saved owner"));actor.transform.SetParent(wrapper.transform);
        var owner=actor.AddComponent<SetAnimationVfxData>();owner.SetTimelineSource(Skill(),"main");
        var slot=owner.FindSlot(0);Assert.That(slot.AuthoringOwner,Is.SameAs(owner));
        slot.transform.SetParent(wrapper.transform,true);
        string path=folder+"/SlotOwner.prefab";
        PrefabUtility.SaveAsPrefabAsset(wrapper,path);
        GameObject loaded=PrefabUtility.LoadPrefabContents(path);
        try
        {
            owner=loaded.GetComponentInChildren<SetAnimationVfxData>(true);
            slot=loaded.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).Single(s=>s.transform.parent==loaded.transform);
            Assert.That(slot.AuthoringOwner,Is.SameAs(owner));Assert.That(slot.AuthoringSource,Is.SameAs(owner.TimelineSourceAsset));
            Assert.That(owner.RepairVfxSlotParent(slot,out var error),Is.True,error);Assert.That(slot.transform.parent,Is.SameAs(owner.transform));
        }
        finally { PrefabUtility.UnloadPrefabContents(loaded); }
    }
    public System.Collections.IEnumerator RealWindowLayoutAndKeyboard()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        Field(window, "selectedEventId", Field<AnimationTimelineDraftSession>(window, "timelineDraft").IdAt(source, 0));
        string before = EditorJsonUtility.ToJson(skill);
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("Timeline UI test"); window.Show();
        try
        {
            foreach (var size in new[] { new Vector2(1920, 848), new Vector2(1920, 983), new Vector2(850, 700) })
            {
                window.position = new Rect(40, 40, size.x, size.y); window.Focus(); window.Repaint();
                yield return null; yield return null;
                Assert.That(window.position.width, Is.EqualTo(size.x).Within(1), "Allow display DPI rounding.");
                var panel = Field<Rect>(window, "eventPanelRect");
                var timeField = Field<Rect>(window, "eventTimeFieldRect");
                Assert.That(panel.width, Is.GreaterThan(250), "Event details need a usable layout width.");
                Assert.That(panel.height, Is.GreaterThan(110), "Event details must not be clipped by a Layout placeholder.");
                Assert.That(timeField.width, Is.GreaterThan(100));
                Assert.That(panel.Contains(timeField.min) && panel.Contains(timeField.max), Is.True,
                    $"Time field {timeField} must be visible inside details {panel} at {size}.");
                var panelHostOffset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                if (size.x >= 1000)
                {
                    Assert.That(Field<float>(window, "eventPanelWidth"), Is.EqualTo(320), "Layout must preserve the default panel width.");
                    Assert.That(panel.Contains(Field<Rect>(window, "eventPrefabFieldRect").center), Is.True, "The selected VFX prefab must be visible.");
                    var splitter = Field<Rect>(window, "eventPanelSplitterRect").center + panelHostOffset;
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = splitter });
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = splitter - Vector2.right * 100 });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = splitter - Vector2.right * 100 });
                    window.Repaint(); yield return null; yield return null;
                    Assert.That(Field<float>(window, "eventPanelWidth"), Is.EqualTo(420).Within(1), "Resized width must survive Layout/Repaint.");
                    Field(window, "eventPanelWidth", 320f); window.Repaint(); yield return null; yield return null;
                    timeField = Field<Rect>(window, "eventTimeFieldRect");
                }
                // An actually clickable field catches blank/clipped panels that a
                // successful OnGUI invocation alone cannot detect.
                var timeClick = new Vector2(timeField.xMax - 20, timeField.center.y) + panelHostOffset;
                window.Focus();
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = timeClick });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = timeClick });
                window.SendEvent(Event.KeyboardEvent("^a"));
                foreach (char c in "0.4") window.SendEvent(new Event { type = EventType.KeyDown, character = c });
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
                source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
                Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.4f).Within(.001), "Edit time through the visible details field.");
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
                Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.2f).Within(.001));
                GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false;
                var viewport = Field<AnimationTimelineViewport>(window, "viewport");
                viewport.SetZoom(8, .2f); window.Repaint(); yield return null;
                Field(window, "normalizedTime", .2f);
                window.Focus();
                EditorGUIUtility.editingTextField = false;
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.RightArrow });
                Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(7f / 30).Within(.0001),
                    $"Width {size.x}, focus {EditorWindow.focusedWindow?.titleContent.text}, hot control {GUIUtility.hotControl}");
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
                viewport.Fit(); window.Repaint(); yield return null; yield return null;
                var session = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
                source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
                string first = session.IdAt(source, 0), second = session.IdAt(source, 1);
                var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
                // EditorWindow.SendEvent includes the host title bar; GUI coordinates do not.
                var hostOffset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                var click = rects[first].center + hostOffset + Vector2.right * 8; // Outside the 10px drawing, inside its 20px target.
                var hierarchySelection = Selection.activeObject;
                Field(window, "selectedEventId", null);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = click + Vector2.right * 2 });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click + Vector2.right * 2 });
                Assert.That(Field<string>(window, "selectedEventId"), Is.EqualTo(first));
                Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.2f), "Click and small movement must not retime.");
                Assert.That(Selection.activeObject, Is.SameAs(hierarchySelection));
                float pixelsPerUnit = (rects[second].center.x - rects[first].center.x) / .5f;
                var destination = rects[first].center + hostOffset + Vector2.right * pixelsPerUnit * .7f;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = rects[first].center + hostOffset });
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = destination });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = destination });
                source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
                Assert.That(source.Transition.SerializedEvents.NormalizedTimes[session.IndexOf(source, first)], Is.EqualTo(.9f).Within(.001));
                Assert.That(Field<string>(window, "selectedEventId"), Is.EqualTo(first));
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
                Assert.That(source.Transition.SerializedEvents.NormalizedTimes[session.IndexOf(source, first)], Is.EqualTo(.2f));
                window.Repaint(); yield return null;
            }
            // Unity's runner already fails on errors/exceptions. Asset imports may
            // emit informational logs from installed packages during this UI test.
        }
        finally
        {
            Call(window, "ReleaseTimelineDraft"); Field(window, "authoringTarget", null); Call(window, "UpdateAuthoringDirtyState");
            window.Close(); if (previousFocus != null) previousFocus.Focus();
        }
    }

    public System.Collections.IEnumerator VfxDetailsFillPanelAndScrollToLastEffect()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        Field(window, "selectedEventId", draft.IdAt(source, 0));
        Field(window, "selectionLocked", true);
        string original = EditorJsonUtility.ToJson(skill);
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("VFX details scroll test"); window.Show();
        try
        {
            foreach (var size in new[] { new Vector2(1920, 983), new Vector2(1280, 720), new Vector2(1000, 720), new Vector2(998, 720), new Vector2(850, 700) })
            {
                window.position = new Rect(40, 40, size.x, size.y);
                Field(window, "eventPanelScroll", Vector2.zero);
                window.Focus(); window.Repaint(); yield return null; yield return null;
                var panel = Field<Rect>(window, "eventPanelRect");
                var view = Field<Rect>(window, "eventPanelViewportRect");
                Assert.That(view.height, Is.GreaterThanOrEqualTo(panel.height - 10),
                    $"Scroll viewport {view} must fill details {panel} at {size}, not leave a blank lower panel.");
                Assert.That(view.yMax, Is.InRange(panel.yMax - 8, panel.yMax + 1));
                Assert.That(view.xMin, Is.GreaterThanOrEqualTo(panel.xMin));
                Assert.That(view.xMax, Is.LessThanOrEqualTo(panel.xMax + 1));
                Assert.That(panel.yMax, Is.LessThanOrEqualTo(window.position.height + 1));
                var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                var timelineScroll = Field<Vector2>(window, "timelineScroll");
                for (int step = 0; step < 24; step++)
                {
                    var add = Field<Rect>(window, "eventAddEmptyEffectRect");
                    if (view.Contains(add.min) && view.Contains(add.max)) break;
                    window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = view.center + offset, delta = new Vector2(0, 8) });
                    window.Repaint(); yield return null; yield return null;
                }
                var button = Field<Rect>(window, "eventAddEmptyEffectRect");
                Assert.That(view.Contains(button.min) && view.Contains(button.max), Is.True,
                    $"The last effect and add controls must be reachable at {size}: {button} in {view}.");
                Assert.That(Field<Vector2>(window, "timelineScroll"), Is.EqualTo(timelineScroll), "Details scrolling must not scroll the Timeline.");
                // These controls were previously clipped at 110px even when the
                // outer panel filled the window. Exercise the bottom button.
                int count = tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length;
                var click = button.center + offset;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
                Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length, Is.EqualTo(count + 1));
                Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
                window.Repaint(); yield return null; yield return null;
            }
            Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length, Is.EqualTo(6),
                "Later sizes must also scroll correctly through multiple effects.");
        }
        finally
        {
            Call(window, "ReleaseTimelineDraft"); Field(window, "authoringTarget", null); Call(window, "UpdateAuthoringDirtyState");
            window.Close(); if (previousFocus != null) previousFocus.Focus();
        }
    }

    SkillDefinition WorkspaceSkill()
    {
        var skill = Skill();
        var payload = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>()); payload.name = "Workspace payload";
        AssetDatabase.AddObjectToAsset(payload, skill); skill.payload = payload;
        var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = "Shared", Anchor = SkillHitboxLayoutData.AnchorSpace.CasterRoot };
        group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { ShapeName = "Box", Type = SkillHitboxLayoutData.HitBoxType.Box, Size = Vector3.one });
        payload.ReplaceHitboxLayoutGroups(new List<SkillHitboxLayoutData.HitBoxGroupData> { group });
        using (var so = new SerializedObject(payload))
        {
            var steps = so.FindProperty("steps"); steps.arraySize = 2;
            for (int i = 0; i < 2; i++)
            {
                var keys = steps.GetArrayElementAtIndex(i).FindPropertyRelative("groupKeys"); keys.arraySize = 1; keys.GetArrayElementAtIndex(0).stringValue = "Shared";
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var events = skill.skillClip.SerializedEvents;
        events.AddEvent(.1f, name: Name(CombatTimelineEventName.HitStart)); events.AddEvent(.2f, name: Name(CombatTimelineEventName.HitEnd));
        events.AddEvent(.6f, name: Name(CombatTimelineEventName.HitStart)); events.AddEvent(.8f, name: Name(CombatTimelineEventName.HitEnd));
        events.Events = null; EditorUtility.SetDirty(skill); EditorUtility.SetDirty(payload); AssetDatabase.SaveAssetIfDirty(skill);
        return skill;
    }
    [TestCase(1200f)] [TestCase(1280f)] [TestCase(1920f)]
    public void HitboxColumnsKeepTimelineUsable(float width)
    {
        var state = new SkillHitboxWorkspaceState { browserWidth = 999, detailsWidth = 999 };
        state.FitColumns(width);
        Assert.That(state.browserWidth, Is.InRange(200, 360)); Assert.That(state.detailsWidth, Is.InRange(320, 520));
        Assert.That(width - state.browserWidth - state.detailsWidth - 24, Is.GreaterThanOrEqualTo(400));
    }
    [Test]
    public void NarrowLayoutKeepsWideColumnPreferences()
    {
        var state=new SkillHitboxWorkspaceState {browserWidth=280,detailsWidth=460};
        state.FitColumns(850); state.FitColumns(1920);
        Assert.That(state.browserWidth,Is.EqualTo(280)); Assert.That(state.detailsWidth,Is.EqualTo(460));
    }
    [Test]
    public void HitSelectionSeeksMidpointWithoutEditingOrChangingHierarchy()
    {
        var skill = WorkspaceSkill(); var session = Track(SkillHitboxAuthoringSession.Create(skill));
        var adapter = new SkillHitboxTimelineAdapter(); float preview = -1; adapter.PreviewTime = t => preview = t;
        var selection = Selection.activeObject; string before = EditorJsonUtility.ToJson(skill);
        var windows = session.Windows(session.payloads[0]);
        adapter.SelectHit(session, windows[1].Start.id, true);
        Assert.That(preview, Is.EqualTo(.7f).Within(.0001)); Assert.That(adapter.GroupIndex, Is.Zero);
        Assert.That(adapter.Workspace.hitId, Is.EqualTo(windows[1].Start.id));
        Assert.That(session.IsDirty, Is.False); Assert.That(Selection.activeObject, Is.SameAs(selection)); Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
    }
    [Test]
    public void UnusedGroupCanStaySelectedWithoutHits()
    {
        var session = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
        var draft = session.payloads[0]; session.markers.Clear(); draft.steps.Clear(); draft.startIds.Clear();
        var adapter = new SkillHitboxTimelineAdapter { GroupIndex = 0, ShapeIndex = 0 };
        adapter.NormalizeWorkspace(session); adapter.CaptureWorkspace(session);
        adapter.RestoreWorkspace(session); adapter.NormalizeWorkspace(session);
        Assert.That(adapter.GroupIndex, Is.Zero); Assert.That(adapter.ShapeIndex, Is.Zero);
        Assert.That(adapter.Workspace.hitId, Is.Null);
    }
    [Test]
    public void SharedGroupEditsAffectBothHitsWithoutChangingSource()
    {
        var skill = WorkspaceSkill(); string original = EditorJsonUtility.ToJson(skill.payload);
        var session = Track(SkillHitboxAuthoringSession.Create(skill)); var draft = session.payloads[0];
        var adapter = new SkillHitboxTimelineAdapter();
        Assert.That(adapter.GroupUsers(session,draft,"Shared"), Is.EqualTo(new[]{1,2}));
        session.Record("Edit shared shape"); draft.hitboxLayout.Groups[0].Shapes[0].Radius = 2;
        foreach(var step in draft.steps)
            Assert.That(draft.hitboxLayout.Groups.Single(g=>g.GroupKey==step.GroupKeys[0]).Shapes[0].Radius, Is.EqualTo(2));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(original));
    }
    [Test]
    public void MissingAnimatorAllowsSourceDiscovery()
    {
        var actor = Track(new GameObject("Hitbox without Animator"));
        Assert.DoesNotThrow(()=>SkillHitboxCharacterSetup.FindModelStats(actor));
    }
    [Test]
    public void UniqueGroupCopiesGeometryAndRewiresOnlySelectedHitWithUndo()
    {
        var skill = WorkspaceSkill(); string original = EditorJsonUtility.ToJson(skill.payload);
        var session = Track(SkillHitboxAuthoringSession.Create(skill)); var adapter = new SkillHitboxTimelineAdapter();
        var draft = session.payloads[0]; var id = session.Windows(draft)[1].Start.id;
        adapter.SelectHit(session, id, false); adapter.MakeGroupUnique(session);
        draft = session.payloads[0]; var unique = draft.hitboxLayout.Groups[1];
        Assert.That(draft.steps[0].GroupKeys[0], Is.EqualTo("Shared")); Assert.That(draft.steps[1].GroupKeys[0], Is.EqualTo(unique.GroupKey));
        Assert.That(unique.Shapes[0], Is.Not.SameAs(draft.hitboxLayout.Groups[0].Shapes[0]));
        Assert.That(unique.Shapes[0].Size, Is.EqualTo(Vector3.one));
        unique.Shapes[0].Size = Vector3.one * 2;
        Assert.That(draft.hitboxLayout.Groups[0].Shapes[0].Size, Is.EqualTo(Vector3.one));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(original));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); adapter.RestoreWorkspace(session);
        Assert.That(session.payloads[0].hitboxLayout.Groups.Count, Is.EqualTo(1));
        Assert.That(session.payloads[0].steps.All(s => s.GroupKeys.Single() == "Shared"), Is.True);
        Undo.PerformRedo(); Assert.That(session.payloads[0].hitboxLayout.Groups.Count, Is.EqualTo(2));
    }
    [TestCase(SkillHitboxLayoutData.HitBoxType.Box)]
    [TestCase(SkillHitboxLayoutData.HitBoxType.Sphere)]
    [TestCase(SkillHitboxLayoutData.HitBoxType.Capsule)]
    public void CreateGroupAssignsChosenShapeAndUndoRestoresAssociation(SkillHitboxLayoutData.HitBoxType type)
    {
        var skill = WorkspaceSkill(); var session = Track(SkillHitboxAuthoringSession.Create(skill)); var adapter = new SkillHitboxTimelineAdapter();
        adapter.SelectHit(session, session.Windows(session.payloads[0])[0].Start.id, false);
        adapter.CreateGroupForHit(session, type);
        Assert.That(session.payloads[0].hitboxLayout.Groups[1].Shapes[0].Type, Is.EqualTo(type));
        Assert.That(session.payloads[0].steps[0].GroupKeys.Count, Is.EqualTo(2)); Assert.That(session.payloads[0].steps[1].GroupKeys.Count, Is.EqualTo(1));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(session.payloads[0].hitboxLayout.Groups.Count, Is.EqualTo(1)); Assert.That(session.payloads[0].steps[0].GroupKeys.Count, Is.EqualTo(1));
    }
    [Test]
    public void HitboxRevertKeepsOtherTimingAndVfxDrafts()
    {
        var skill = WorkspaceSkill(); string original = EditorJsonUtility.ToJson(skill);
        var window = Window(skill, out var tool); var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft"); var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        int vfx = Array.FindIndex(source.Transition.SerializedEvents.Names, n => n != null && n.name == "Vfx"); string vfxId = draft.IdAt(source, vfx);
        draft.Move(source, vfx, .4f); tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        hitbox.MoveMarker(hitbox.markers[0].id, .15f); hitbox.payloads[0].hitboxLayout.Groups[0].Shapes[0].Size = Vector3.one * 2;
        Call(window, "GetSource"); window.RevertHitboxChanges(); source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Assert.That(hitbox.IsDirty, Is.False); Assert.That(hitbox.markers[0].time, Is.EqualTo(.1f));
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, vfxId)], Is.EqualTo(.4f));
        Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length, Is.EqualTo(1));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
    }
    [Test]
    public void CleanHitboxSessionKeepsIdentityAcrossWindowDisableEnable()
    {
        var window = Window(WorkspaceSkill(), out _); Field(window, "selectionLocked", true);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel"); panel.SelectHit(session, session.Windows(session.payloads[0])[1].Start.id, false);
        var id = panel.Workspace.hitId;
        Call(window, "OnDisable"); Call(window, "OnEnable");
        Assert.That(Field<SkillHitboxAuthoringSession>(window, "hitboxSession"), Is.SameAs(session));
        Assert.That(panel.Workspace.hitId, Is.EqualTo(id)); Assert.That(session.IsDirty, Is.False);
        Call(window, "OnDisable");
    }
    [TestCase(false)]
    [TestCase(true)]
    public void HitboxPickerRetainsDirectSourceWithoutCharacterStats(bool combo)
    {
        var initialSkill = WorkspaceSkill(); var skill = initialSkill; string entry = "main";
        if (combo)
        {
            var child = skill; skill = Skill(); entry = "step-a";
            skill.comboEnabled = true;
            Field(skill,"comboSteps",new List<SkillComboStep> { new SkillComboStep(child, entry, new Vector2(.2f,.6f),false) });
        }
        var window = Window(initialSkill,out var tool); tool.SetTimelineSource(skill,entry);
        string before = EditorJsonUtility.ToJson(skill);
        Call(window,"RefreshHitboxChoices"); Call(window,"RefreshHitboxChoices");
        var attacks = Field<List<SkillHitboxCharacterSetup.Attack>>(window,"hitboxAttacks");
        Assert.That(attacks.Count(a=>a.Source==skill && a.EntryId==entry), Is.EqualTo(1));
        Assert.That(attacks[0].Label, Is.Not.Empty);
        Assert.That(Field<string>(window,"hitboxAttackCategory"), Is.EqualTo("Skills"));
        Assert.That(tool.TimelineSourceAsset, Is.SameAs(skill)); Assert.That(tool.TimelineEntryId, Is.EqualTo(entry));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
    }
    [Test]
    public void HitboxPickerRebuildsAfterRebindingAndSourceChanges()
    {
        var window=Window(WorkspaceSkill(),out var tool);
        var draft=Field<AnimationTimelineDraftSession>(window,"timelineDraft");
        var hitbox=Field<SkillHitboxAuthoringSession>(window,"hitboxSession");
        Field(window,"authoringTarget",null); Call(window,"RefreshHitboxChoices");
        Assert.That(Field<List<SkillHitboxCharacterSetup.Attack>>(window,"hitboxAttacks"), Is.Empty);
        Field(window,"authoringTarget",tool); Call(window,"EnsureHitboxChoices");
        Assert.That(Field<List<SkillHitboxCharacterSetup.Attack>>(window,"hitboxAttacks").Single().Source, Is.SameAs(tool.TimelineSourceAsset));
        Assert.That(Field<AnimationTimelineDraftSession>(window,"timelineDraft"), Is.SameAs(draft));
        Assert.That(Field<SkillHitboxAuthoringSession>(window,"hitboxSession"), Is.SameAs(hitbox));
        var next=Skill(); tool.SetTimelineSource(next,"main"); Call(window,"EnsureHitboxChoices");
        Assert.That(Field<List<SkillHitboxCharacterSetup.Attack>>(window,"hitboxAttacks").Single().Source, Is.SameAs(next));
        tool.SetTimelineSource(null,"main"); Call(window,"EnsureHitboxChoices");
        Assert.That(Field<List<SkillHitboxCharacterSetup.Attack>>(window,"hitboxAttacks"), Is.Empty);
    }
    public System.Collections.IEnumerator HitboxWorkspaceLayoutAndInput()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out _); Field(window, "hitboxMode", true); Field(window, "selectionLocked", true);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession"); var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        string first = session.Windows(session.payloads[0])[0].Start.id, second = session.Windows(session.payloads[0])[1].Start.id;
        var previousFocus = EditorWindow.focusedWindow; string original = EditorJsonUtility.ToJson(skill), originalPayload = EditorJsonUtility.ToJson(skill.payload);
        window.titleContent = new GUIContent("Hitbox workspace UI test"); window.Show();
        try
        {
            foreach (var size in new[] { new Vector2(1920,983), new Vector2(1280,720), new Vector2(1200,720), new Vector2(1198,720), new Vector2(850,700) })
            {
                window.position = new Rect(40,40,size.x,size.y); window.Focus(); window.Repaint(); yield return null; yield return null; yield return null;
                var bounds = Field<Rect>(window,"hitboxDetailsRect"); var origin = Field<Vector2>(window,"windowGuiOrigin");
                var details = new Rect(bounds.position+origin,bounds.size); var start = panel.WorkspaceRects["start"];
                Assert.That(details.Contains(start.min)&&details.Contains(start.max), Is.True, $"Start {start} must be visible in {details} at {size}.");
                Assert.That(panel.TimelineScreenRect.width, Is.GreaterThanOrEqualTo(399));
                var browserBounds = Field<Rect>(window,"hitboxBrowserRect");
                var timelineBounds = new Rect(panel.TimelineScreenRect.position-origin,panel.TimelineScreenRect.size);
                Assert.That(timelineBounds.xMin-browserBounds.xMax, Is.InRange(0f,18f), "Timeline must start next to the Hit browser at " + size);
                if (size.x >= 1200)
                {
                    Assert.That(Field<Rect>(window,"hitboxLeftSplitterRect").width, Is.EqualTo(6).Within(.1));
                    Assert.That(Field<Rect>(window,"hitboxRightSplitterRect").width, Is.EqualTo(6).Within(.1));
                    Assert.That(bounds.xMin-timelineBounds.xMax, Is.InRange(0f,18f), "Timeline must fill the center up to the details panel at " + size);
                }
                else
                {
                    Assert.That(Field<Rect>(window,"hitboxBottomSplitterRect").height, Is.EqualTo(6).Within(.1));
                    Assert.That(window.position.width-timelineBounds.xMax, Is.InRange(0f,18f));
                }
                var row = panel.WorkspaceRects["hit:"+second];
                var rowStyle = Field<GUIStyle>(panel,"hitRowStyle");
                Assert.That(row.height, Is.GreaterThanOrEqualTo(38));
                Assert.That(rowStyle.fixedHeight, Is.Zero, "A one-line fixed style clips the two-line Hit label even inside a taller rect.");
                Assert.That(rowStyle.CalcHeight(new GUIContent("Hit 2   0.6–0.8s\n1 group"),row.width), Is.LessThanOrEqualTo(row.height));
                Assert.That(bounds.xMax, Is.LessThanOrEqualTo(window.position.width+1));
                Assert.That(bounds.yMax, Is.LessThanOrEqualTo(window.position.height+1));
                Assert.That(bounds.yMax, Is.GreaterThanOrEqualTo(window.position.height-5), "Details must fill available height at " + size);
                var click = panel.WorkspaceRects["hit:"+second].center-window.position.position;
                window.Focus(); window.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=click}); window.SendEvent(new Event {type=EventType.MouseUp,button=0,mousePosition=click});
                Assert.That(panel.Workspace.hitId, Is.EqualTo(second)); Assert.That(Field<float>(window,"normalizedTime"), Is.EqualTo(.7f).Within(.001));
                var timeline = panel.TimelineScreenRect;
                click = new Vector2(timeline.x+100+(timeline.width-112)*.15f,timeline.y+48)-window.position.position;
                window.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=click}); window.SendEvent(new Event {type=EventType.MouseUp,button=0,mousePosition=click});
                Assert.That(panel.Workspace.hitId, Is.EqualTo(first)); Assert.That(Field<float>(window,"normalizedTime"), Is.EqualTo(.15f).Within(.001));
                window.Repaint(); yield return null; yield return null;
                window.Focus(); start=panel.WorkspaceRects["start"]; click=new Vector2(start.xMax-20,start.center.y)-window.position.position;
                window.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=click}); window.SendEvent(new Event {type=EventType.MouseUp,button=0,mousePosition=click});
                window.SendEvent(Event.KeyboardEvent("^a")); foreach(char c in "0.133333") window.SendEvent(new Event {type=EventType.KeyDown,character=c});
                window.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.Return,character='\n'});
                Assert.That(session.markers.Find(m=>m.id==first).time, Is.EqualTo(4f/30).Within(.001), "Seconds input at " + size);
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Call(window,"HitboxUndoChanged");
                Assert.That(session.markers.Find(m=>m.id==first).time, Is.EqualTo(.1f).Within(.001));
                GUIUtility.keyboardControl=0; EditorGUIUtility.editingTextField=false;
                window.Repaint(); yield return null; yield return null; window.Focus(); origin=Field<Vector2>(window,"windowGuiOrigin");
                var split=Field<Rect>(window,size.x>=1200?"hitboxRightSplitterRect":"hitboxBottomSplitterRect");
                var offset=origin-window.position.position; click=split.center+offset;
                float previous=size.x>=1200?panel.Workspace.detailsWidth:panel.Workspace.compactTopFraction;
                var delta=size.x>=1200?Vector2.left*35:new Vector2(0,25); // IMGUI Y increases downward.
                window.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=click}); window.SendEvent(new Event {type=EventType.MouseDrag,button=0,mousePosition=click+delta}); window.SendEvent(new Event {type=EventType.MouseUp,button=0,mousePosition=click+delta});
                window.Repaint(); yield return null; yield return null;
                Assert.That(size.x>=1200?panel.Workspace.detailsWidth:panel.Workspace.compactTopFraction, Is.GreaterThan(previous),
                    $"Size {size}; split {split}; click {click}; origin {origin}; position {window.position}; start {Field<Vector2>(window,"hitboxSplitterStart")}; captured {Field<float>(window,"hitboxSplitterValue")}; workspace {Field<Rect>(window,"hitboxWorkspaceRect")}");
                panel.Workspace.detailsWidth=360; panel.Workspace.compactTopFraction=.52f;
            }
            // Exercise an actual Shape text field and independent panel scrolling.
            panel.Workspace.hitExpanded=false; panel.Workspace.groupExpanded=false; panel.Workspace.detailsScroll=Vector2.zero;
            window.Repaint(); yield return null; yield return null; window.Focus();
            var nameRect=panel.WorkspaceRects["shapeName"];
            var nameClick=new Vector2(nameRect.xMax-30,nameRect.center.y)-window.position.position;
            window.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=nameClick});
            window.SendEvent(new Event {type=EventType.MouseUp,button=0,mousePosition=nameClick});
            Assert.That(EditorGUIUtility.editingTextField, Is.True, $"Shape input {nameRect}; click {nameClick}; panel {Field<Rect>(window,"hitboxDetailsRect")}; origin {Field<Vector2>(window,"windowGuiOrigin")}");
            window.SendEvent(Event.KeyboardEvent("^a")); foreach(char c in "Edited Shape") window.SendEvent(new Event {type=EventType.KeyDown,character=c});
            window.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.Return,character='\n'});
            Assert.That(session.payloads[0].hitboxLayout.Groups[0].Shapes[0].ShapeName, Is.EqualTo("Edited Shape"));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
            Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(originalPayload));
            panel.Workspace.hitExpanded=panel.Workspace.groupExpanded=panel.Workspace.advanced=true;
            window.Repaint(); yield return null; yield return null; window.Focus();
            var detailRect=Field<Rect>(window,"hitboxDetailsRect"); var hostOffset=Field<Vector2>(window,"windowGuiOrigin")-window.position.position;
            window.SendEvent(new Event {type=EventType.ScrollWheel,mousePosition=detailRect.center+hostOffset,delta=new Vector2(0,5)});
            window.Repaint(); yield return null; yield return null;
            Assert.That(panel.Workspace.detailsScroll.y, Is.GreaterThan(0)); Assert.That(panel.Workspace.browserScroll, Is.EqualTo(Vector2.zero));

            // Render empty and crowded drafts without touching the fixture's source.
            var payload=session.payloads[0]; payload.hitboxLayout.Groups[0].Shapes.Clear();
            window.Repaint(); yield return null; yield return null;
            payload.hitboxLayout.ReplaceGroups(new List<SkillHitboxLayoutData.HitBoxGroupData>());
            window.Repaint(); yield return null; yield return null;
            session.markers.Clear(); payload.startIds.Clear(); payload.steps.Clear();
            window.Repaint(); yield return null; yield return null;
            for(int i=0;i<40;i++) session.AddWindow(payload,i*.02f,i*.02f+.01f);
            var longGroup=new SkillHitboxLayoutData.HitBoxGroupData { GroupKey=new string('G',120) };
            longGroup.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { ShapeName=new string('S',120) });
            payload.hitboxLayout.ReplaceGroups(new List<SkillHitboxLayoutData.HitBoxGroupData>{longGroup}); panel.Workspace.unusedExpanded=true;
            panel.SelectHit(session,session.Windows(payload)[0].Start.id,false);
            panel.GroupIndex=panel.ShapeIndex=0; window.Repaint(); yield return null; yield return null;
            Assert.That(Field<Rect>(window,"hitboxDetailsRect").xMax, Is.LessThanOrEqualTo(window.position.width+1));
            var browser=Field<Rect>(window,"hitboxBrowserRect");
            window.SendEvent(new Event {type=EventType.ScrollWheel,mousePosition=browser.center+hostOffset,delta=new Vector2(0,5)});
            window.Repaint(); yield return null; yield return null;
            Assert.That(panel.Workspace.browserScroll.y, Is.GreaterThan(0));
            session.payloads.Clear(); window.Repaint(); yield return null; yield return null;
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally
        {
            Call(window,"ReleaseHitboxSession"); Call(window,"ReleaseTimelineDraft"); Field(window,"authoringTarget",null); Call(window,"UpdateAuthoringDirtyState");
            window.Close(); if(previousFocus!=null) previousFocus.Focus();
        }
    }

    public System.Collections.IEnumerator RuntimeSavedDraftEffects()
    {
        var runtime = new VfxLifecycleTestFixture(); runtime.SetUp();
        try
        {
            var skill = Skill(); var prefab = Prefab(); var draft = Session(skill); var source = draft.Source();
            draft.Move(source, 0, .9f);
            source.ReplaceCues(new[] {
                new AnimationVfxCue { cueIndex = 1, prefab = prefab, action = AnimationVfxAction.StartLoop, loopKey = "draft", localPosition = Vector3.right },
                new AnimationVfxCue { cueIndex = 1, prefab = prefab, action = AnimationVfxAction.StartLoop, loopKey = "draft", localPosition = Vector3.up }
            });
            Assert.That(draft.Commit(out var error), Is.True, error);
            AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(skill), ImportAssetOptions.ForceUpdate);
            var actor = Track(new GameObject("Saved timeline runtime actor"));
            var presenter = actor.AddComponent<AnimationVfxPresenter>();
            var token = presenter.BeginSession(new SkillVfxCueSource(skill.SkillVfxEvents), new AnimationVfxAnchorContext(actor.transform, null, null, null));
            var events = skill.skillClip.Events;
            Assert.That(AnimationVfxEventBinder.Bind(events, cue => presenter.HandleCue(token, cue)), Is.EqualTo(2));
            events[0].callback();
            Assert.That(Resources.FindObjectsOfTypeAll<PooledVfxHandle>().Count(h => h.SourcePrefab == prefab && h.gameObject.activeSelf), Is.Zero);
            events[1].callback(); yield return null;
            var effects = Resources.FindObjectsOfTypeAll<PooledVfxHandle>().Where(h => h.SourcePrefab == prefab && h.gameObject.activeSelf).ToArray();
            Assert.That(effects.Length, Is.EqualTo(2));
            Assert.That(effects.Select(e => e.transform.position), Is.EquivalentTo(new[] { Vector3.right, Vector3.up }));
            presenter.EndSession(token); yield return null;
            Assert.That(effects.All(e => e == null || !e.gameObject.activeSelf), Is.True);
        }
        finally { runtime.TearDown(); }
    }
    [Test] public void MovingDeletingAndUndoRestoresAllEffectsForTheSameEvent()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var prefab = Prefab();
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { prefab, prefab });
        tool.AddPrefabsToSlot(tool.FindSlot(1), new[] { prefab });
        foreach (var entry in tool.GetComponentsInChildren<SkillVfxAuthoringEntry>())
        {
            var data = entry.CreateAnimationData(); data.lifetimeMode = VfxLifetimeMode.Explicit; data.explicitLifetime = 1;
            entry.Configure(data);
        }
        var first = tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>();
        var second = tool.FindSlot(1).GetComponentsInChildren<SkillVfxAuthoringEntry>();
        var id = Field<AnimationTimelineDraftSession>(window, "timelineDraft").IdAt(source, 0);
        string original = EditorJsonUtility.ToJson(skill);
        Call(window, "BuildTimelineEvents", source);
        Call(window, "CommitEventTime", source, 0, .9f);
        Assert.That(tool.FindSlot(1).GetComponentsInChildren<SkillVfxAuthoringEntry>(), Is.EquivalentTo(first));
        Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(), Is.EquivalentTo(second));
        Assert.That(Field<string>(window, "selectedEventId"), Is.EqualTo(id));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(), Is.EquivalentTo(first));
        Undo.PerformRedo();
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource"); Call(window, "BuildTimelineEvents", source);
        Field(window, "selectedEventIndex", 1); Call(window, "RemoveSelectedEvent", source);
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringEntry>().Length, Is.EqualTo(1));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(tool.FindSlot(1).GetComponentsInChildren<SkillVfxAuthoringEntry>().Length, Is.EqualTo(2));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.SkillVfxEvents.Count(v => v.cueIndex == 1), Is.EqualTo(2));
        Assert.That(skill.SkillVfxEvents.Count(v => v.cueIndex == 0), Is.EqualTo(1));
    }
    [Test] public void AddEmptyVfxAtPlayheadAndDiscardRestoresEveryCategory()
    {
        var skill = Skill(); skill.skillClip.SerializedEvents = new AnimancerEvent.Sequence.Serializable();
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out var tool); string before = EditorJsonUtility.ToJson(skill);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource"); Field(window, "normalizedTime", .4f);
        Call(window, "AddEventAtPlayhead", source, CombatTimelineEventName.Vfx, false);
        Assert.That(source.MarkerCount, Is.EqualTo(1)); Assert.That(tool.FindSlot(0), Is.Not.Null);
        Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>(), Is.Empty);
        Assert.That(Field<string>(window, "selectedEventId"), Is.Not.Null);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.GetSkillVfxMarkerCount(), Is.EqualTo(1));
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Field(window, "normalizedTime", .6f); Call(window, "AddEventAtPlayhead", source, CombatTimelineEventName.HitLag, false);
        source.SetPointValue(.3f); tool.AddEmptyEntryToSlot(tool.FindSlot(0));
        Assert.That(window.TrySaveAllChanges(out error), Is.False, "An unconfigured effect is an error, but an empty event is valid.");
        window.DiscardChanges(); source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes.Length, Is.EqualTo(2));
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(), Is.Empty);
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft").IsDirty, Is.False);
    }
    [Test] public void InsertVfxBeforeExistingSlotsIsOneUndoAndKeepsTheirContents()
    {
        var window = Window(Skill(), out var tool); var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var effect = tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>()[0];
        Field(window, "normalizedTime", .1f); Call(window, "AddEventAtPlayhead", source, CombatTimelineEventName.Vfx, false);
        Assert.That(tool.FindSlot(1).GetComponentsInChildren<SkillVfxAuthoringEntry>()[0], Is.SameAs(effect));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Assert.That(source.MarkerCount, Is.EqualTo(2));
        Assert.That(tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>()[0], Is.SameAs(effect));
        Assert.That(tool.FindSlot(2), Is.Null);
    }
    [Test] public void CutsceneAndMainDraftsKeepTheirOwnRatesAndCommitTogether()
    {
        var skill = Skill(); Field(skill, "isCutsceneSkill", true);
        skill.CutsceneDef.characterCutsceneClip = new ClipTransition { Clip = Clip(24), SerializedEvents = new AnimancerEvent.Sequence.Serializable() };
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out var tool); var main = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Field(window, "normalizedTime", .3f); Call(window, "AddEventAtPlayhead", main, CombatTimelineEventName.Vfx, false);
        Field(window, "_cutsceneModeActive", true); var cutscene = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Field(window, "normalizedTime", .314f); Call(window, "AddEventAtPlayhead", cutscene, CombatTimelineEventName.Vfx, false);
        Assert.That(cutscene.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(8f / 24).Within(.0001));
        Assert.That(skill.CutsceneDef.GetCutsceneVfxMarkerCount(), Is.Zero);
        var session = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        tool.SetTimelineSource(skill, "cutscene");
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(session));
        tool.SetTimelineSource(skill, "main");
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(session));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.GetSkillVfxMarkerCount(), Is.EqualTo(3)); Assert.That(skill.CutsceneDef.GetCutsceneVfxMarkerCount(), Is.EqualTo(1));
    }
    [Test] public void CallbacksAndEndCallbackSurviveMoveCommitAndAssetReload()
    {
        var skill = Skill();
        skill.skillClip.SerializedEvents.Callbacks = new IInvokable[] { new Callback { value = "first" }, new Callback { value = "second" }, new Callback { value = "end" } };
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var draft = Session(skill); draft.Move(draft.Source(), 0, .9f);
        Assert.That(draft.Commit(out var error), Is.True, error);
        AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(skill), ImportAssetOptions.ForceUpdate);
        Assert.That(skill.skillClip.SerializedEvents.Callbacks.Cast<Callback>().Select(c => c.value), Is.EqualTo(new[] { "second", "first", "end" }));
        Assert.That(skill.skillClip.SerializedEvents.GetNormalizedEndTime(), Is.EqualTo(.95f));
    }

    [Test] public void OpeningAndReadingDraftDoesNotDirtySource()
    {
        var skill = Skill(); string baseline = EditorJsonUtility.ToJson(skill);
        var draft = Session(skill); var source = draft.Source();
        Assert.That(source.SourceAsset, Is.SameAs(skill));
        Assert.That(source.Transition, Is.Not.SameAs(skill.skillClip));
        Assert.That(draft.IsDirty, Is.False);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(baseline));
        Assert.That(EditorUtility.IsDirty(skill), Is.False);
    }
    [Test] public void DraftCopiesDoNotReportDuplicatePersistentSkillIds()
    {
        var skill = Skill();
        skill.skillId = "timeline.test." + Guid.NewGuid().ToString("N");
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        string baseline = EditorJsonUtility.ToJson(skill);
        var draft = Session(skill); draft.Source().SetPointValue(.3f);
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(baseline));
        Assert.That(draft.Commit(out var error), Is.True, error);
    }
    [Test] public void AddMoveRemoveAreIsolatedUntilCommit()
    {
        var skill = Skill(); string before = EditorJsonUtility.ToJson(skill);
        var draft = Session(skill); var source = draft.Source();
        int added = draft.Add(source, .4f, Name(CombatTimelineEventName.HitLag));
        draft.Move(source, added, .8f); draft.Remove(source, 0);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.Commit(out var error), Is.True, error);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes.Take(2), Is.EqualTo(new[] { .7f, .8f }));
        Assert.That(draft.IsDirty, Is.False);
    }
    [Test] public void EventIdSurvivesCrossingAndEqualTimes()
    {
        var draft = Session(Skill()); var source = draft.Source();
        string first = draft.IdAt(source, 0), second = draft.IdAt(source, 1);
        int moved = draft.Move(source, 0, .9f);
        Assert.That(draft.IdAt(source, moved), Is.EqualTo(first));
        Assert.That(draft.IndexOf(source, second), Is.EqualTo(0));
        draft.Move(source, moved, .7f);
        Assert.That(draft.IndexOf(source, first), Is.GreaterThanOrEqualTo(0));
        Assert.That(draft.IndexOf(source, second), Is.Not.EqualTo(draft.IndexOf(source, first)));
    }
    [Test] public void DraftUndoRedoPreservesIdentityAndSource()
    {
        var skill = Skill(); string before = EditorJsonUtility.ToJson(skill);
        var draft = Session(skill); var source = draft.Source(); var id = draft.IdAt(source, 0);
        Undo.IncrementCurrentGroup(); draft.Move(source, 0, .9f); Undo.FlushUndoRecordObjects();
        Undo.PerformUndo(); source = draft.Source();
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)], Is.EqualTo(.2f));
        Undo.PerformRedo(); source = draft.Source();
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)], Is.EqualTo(.9f));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
    }
    [Test] public void ExternalChangeRejectsSaveAndRetainsDraft()
    {
        var skill = Skill(); var draft = Session(skill); var source = draft.Source();
        draft.Move(source, 0, .4f); skill.skillClip.SerializedEvents.SetNormalizedEndTime(.92f);
        string external = EditorJsonUtility.ToJson(skill);
        Assert.That(draft.Commit(out var error), Is.False);
        StringAssert.Contains("changed outside", error);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(external));
        Assert.That(draft.IsDirty, Is.True);
    }
    [Test] public void EndEventAndUntouchedNamedEventSurviveReorder()
    {
        var skill = Skill(); skill.skillClip.SerializedEvents.AddEvent(.4f, name: Name(CombatTimelineEventName.HitLag));
        AssetDatabase.SaveAssetIfDirty(skill);
        var draft = Session(skill); var source = draft.Source();
        draft.Move(source, 0, .8f); draft.Remove(source, 1);
        Assert.That(draft.Commit(out var error), Is.True, error);
        Assert.That(skill.skillClip.SerializedEvents.GetNormalizedEndTime(), Is.EqualTo(.95f));
        Assert.That(skill.skillClip.SerializedEvents.Names[0], Is.SameAs(Name(CombatTimelineEventName.HitLag)));
    }
    [Test] public void RevertVfxRetainsOtherTimingDrafts()
    {
        var skill = Skill(); var draft = Session(skill); var source = draft.Source();
        draft.Move(source, 0, .5f);
        draft.Add(source, .35f, Name(CombatTimelineEventName.HitLag));
        draft.RevertVfx(source);
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes.Take(3), Is.EqualTo(new[] { .2f, .35f, .7f }));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes.Take(2), Is.EqualTo(new[] { .2f, .7f }));
    }
    [Test] public void CommitLeavesUnrelatedDirtyAssetUnsaved()
    {
        var skill = Skill(); var unrelated = Skill(); unrelated.name = "Unsaved outside Timeline"; EditorUtility.SetDirty(unrelated);
        var draft = Session(skill); draft.Move(draft.Source(), 0, .4f);
        Assert.That(draft.Commit(out var error), Is.True, error);
        Assert.That(EditorUtility.IsDirty(unrelated), Is.True);
    }
    [Test] public void ComboDraftKeepsOwnerAndExecutionSkillIsolated()
    {
        var child = Skill(); var combo = Skill(); combo.comboEnabled = true;
        typeof(SkillDefinition).GetField("comboSteps", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(combo,
            new List<SkillComboStep> { new SkillComboStep(child, "step-a", new Vector2(.2f, .6f), false) });
        EditorUtility.SetDirty(combo); AssetDatabase.SaveAssetIfDirty(combo);
        string ownerBefore = EditorJsonUtility.ToJson(combo), childBefore = EditorJsonUtility.ToJson(child);
        var draft = Session(combo, "step-a"); var source = draft.Source();
        source.SetRangeValue(new Vector2(.4f, .8f)); draft.Move(source, 0, .3f);
        Assert.That(EditorJsonUtility.ToJson(combo), Is.EqualTo(ownerBefore));
        Assert.That(EditorJsonUtility.ToJson(child), Is.EqualTo(childBefore));
        Assert.That(draft.Commit(out var error), Is.True, error);
        Assert.That(combo.ComboSteps[0].chainWindowN, Is.EqualTo(new Vector2(.4f, .8f)));
        Assert.That(child.skillClip.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.3f));
        Assert.That(combo.ComboSteps[0].executionSkill, Is.SameAs(child));
    }
    [Test] public void ProfileEntryRemainsBoundToItsOwnTransition()
    {
        var profile = Track(ScriptableObject.CreateInstance<CharacterAnimProfileSO>());
        profile.reload = new ClipTransition { Clip = Clip(), SerializedEvents = new AnimancerEvent.Sequence.Serializable() };
        AssetDatabase.CreateAsset(profile, folder + "/Profile.asset");
        var draft = Session(profile, "reload"); var source = draft.Source();
        draft.Add(source, .5f, Name(CombatTimelineEventName.Vfx));
        Assert.That(profile.reload.SerializedEvents.NormalizedTimes?.Length ?? 0, Is.EqualTo(0));
        Assert.That(draft.Commit(out var error), Is.True, error);
        Assert.That(profile.reload.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.5f));
    }
    [Test] public void HitboxMergePreservesOtherDraftEvents()
    {
        var skill = Skill(); var payload = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>());
        skill.payload = payload; AssetDatabase.AddObjectToAsset(payload, skill);
        skill.skillClip.SerializedEvents.AddEvent(.1f, name: Name(CombatTimelineEventName.HitStart));
        skill.skillClip.SerializedEvents.AddEvent(.6f, name: Name(CombatTimelineEventName.HitEnd));
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var draft = Session(skill); var source = draft.Source(); var hitbox = Track(SkillHitboxAuthoringSession.Create(skill));
        draft.MergeHitbox(hitbox, source);
        Assert.That(draft.IsDirty, Is.False);
        draft.Add(source, .8f, Name(CombatTimelineEventName.HitLag));
        var start = hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart);
        hitbox.MoveMarker(start.id, .15f); draft.MergeHitbox(hitbox, source);
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes.Take(5), Is.EqualTo(new[] { .15f, .2f, .6f, .7f, .8f }));
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.1f));
    }
    [TestCase(24f)] [TestCase(30f)] [TestCase(60f)]
    public void FrameSnapUsesClipRateAndKeepsEndEventSeparate(float fps)
    {
        var clip = Clip(fps);
        Assert.That(AnimationTimelineViewport.Snap(.2345f, clip, true) * fps, Is.EqualTo(Mathf.Round(.2345f * fps)).Within(.0001f));
        Assert.That(AnimationTimelineViewport.Snap(1, clip, true, .999f), Is.LessThan(1));
        Assert.That(AnimationTimelineViewport.Snap(.2345f, clip, false), Is.EqualTo(.2345f));
    }
    [Test] public void InvalidClipAndNonfiniteInputAreSafe()
    {
        Assert.That(AnimationTimelineViewport.HasFrames(null), Is.False);
        Assert.That(AnimationTimelineViewport.Snap(float.NaN, null, true), Is.EqualTo(0));
        Assert.That(AnimationTimelineViewport.Snap(2, null, true), Is.EqualTo(1));
    }
    [TestCase(24f)] [TestCase(30f)] [TestCase(60f)]
    public void FrameRulerTicksStayOnDistinctWholeFramesAtEveryZoom(float fps)
    {
        foreach (float zoom in new[] { 1f, 4, 16, 64 })
        {
            float frames = AnimationTimelineViewport.TickStep(1 / zoom, 1200, fps) * fps;
            Assert.That(frames, Is.GreaterThanOrEqualTo(1));
            Assert.That(frames, Is.EqualTo(Mathf.Round(frames)).Within(.0001));
        }
    }
    [Test] public void ZoomPreservesCursorTimeAndRoundTripsCoordinates()
    {
        var view = new AnimationTimelineViewport(); var rect = new Rect(120, 0, 800, 200);
        float cursor = view.ToPixel(rect, .6f); view.SetZoom(4, .6f);
        Assert.That(view.ToPixel(rect, .6f), Is.EqualTo(cursor).Within(.0001f));
        Assert.That(view.ToTime(rect, view.ToPixel(rect, .7f)), Is.EqualTo(.7f).Within(.0001f));
        view.Fit(); Assert.That(view.start, Is.Zero); Assert.That(view.zoom, Is.EqualTo(1));
    }
}
#endif
