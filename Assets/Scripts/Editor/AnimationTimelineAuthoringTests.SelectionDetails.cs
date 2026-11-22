#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    public void SelectionDetailsAction05PreservesEightEventPoses()
    {
        const string original = "Assets/Data/Skills/Enemies/XGRH01/XGRH01_Action05.asset";
        string copy = folder + "/Action05.asset";
        var skill = Track(UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<SkillDefinition>(original)));
        skill.skillId = Guid.NewGuid().ToString("N");
        skill.payload = Track(UnityEngine.Object.Instantiate(skill.payload));
        AssetDatabase.CreateAsset(skill, copy);
        AssetDatabase.AddObjectToAsset(skill.payload, skill);
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out var tool);
        var model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tests/XGRH01/XGRH01_TestModel.prefab"), tool.transform);
        model.transform.SetAsFirstSibling();
        var animator = tool.PreviewAnimator;
        Assert.NotNull(animator);
        var bone = animator.GetComponentsInChildren<Transform>(true).First(t => t.name == "Weapon.L");
        string path = AnimationUtility.CalculateTransformPath(bone, animator.transform);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var events = source.Transition.SerializedEvents;
        var indices = Enumerable.Range(0, events.NormalizedTimes.Length - 1).Where(i => events.Names[i]?.name == "Vfx").ToArray();
        Assert.AreEqual(8, indices.Length);
        foreach (int i in indices)
        {
            var id = draft.IdAt(source, i);
            Call(window, "SelectMarkerForGroup", source, id, true);
            Field(window, "selectedEventId", id);
        }
        var entries = window.CollectSelectedShakeTargets(source).Select(t => (SkillVfxAuthoringEntry)t.Owner).ToArray();
        Assert.AreEqual(8, entries.Length);
        Field(window, "normalizedTime", .42f);
        void Sample(float time)
        {
            Call(window, "ConfigureMainPreview", source, animator, skill.skillClip.Clip);
            var session = Field<object>(window, "previewSession");
            session.GetType().GetMethod("Sample", BindingFlags.Public | BindingFlags.Instance).Invoke(session, new object[] { time });
        }

        var poses = entries.Select((e,i) =>
        {
            Sample(events.NormalizedTimes[indices[i]]);
            var t = e.GetPlacementTransform();
            return (t.position, t.rotation, t.lossyScale);
        }).ToArray();
        bool Change(string requested) => (bool)Call(window, "ChangeSelectedAnchors", source, entries,
            (Action<AnimationVfxCue>)(c => { c.anchor = AnimationVfxAnchor.GenericBone; c.customAnchorPath = requested; }));
        Assert.False(Change("Missing/Socket"));
        Assert.True(entries.All(e => e.AnimationAnchor == AnimationVfxAnchor.CastOrigin));
        Assert.True(Change(path), Field<string>(window, "timelineSaveError"));
        Assert.AreEqual(.42f, Field<float>(window, "normalizedTime"));
        Assert.True(entries.All(e => e.CustomAnchorPath == path));
        Undo.PerformUndo();
        Assert.True(entries.All(e => e.AnimationAnchor == AnimationVfxAnchor.CastOrigin));
        Undo.PerformRedo();
        Assert.True(entries.All(e => e.CustomAnchorPath == path));
        for (int i = 0; i < entries.Length; i++)
        {
            Sample(events.NormalizedTimes[indices[i]]);
            var t = entries[i].GetPlacementTransform();
            Assert.Less(Vector3.Distance(poses[i].position,t.position), .003f, $"Preview position {i}");
            Assert.Less(Quaternion.Angle(poses[i].rotation,t.rotation), .15f, $"Preview rotation {i}");
            Assert.Less(Vector3.Distance(poses[i].lossyScale,t.lossyScale), .005f, $"Preview scale {i}");
        }
        Assert.True(window.TrySaveAllChanges(out var error), error);
        AssetDatabase.ImportAsset(copy, ImportAssetOptions.ForceUpdate);
        var saved = new SkillVfxTimelineSource(AssetDatabase.LoadAssetAtPath<SkillDefinition>(copy));
        Assert.AreEqual(8, saved.CueCount);
        for (int i = 0; i < saved.CueCount; i++)
        {
            var cue = saved.GetCue(i);
            int ordinal = cue.CueIndex;
            Sample(events.NormalizedTimes[indices[ordinal]]);
            var anchor = AnimationVfxAnchorResolver.Resolve(SkillVfxAnchorResolver.CreateContext(tool.CharacterRoot), cue);
            Assert.AreSame(bone, anchor);
            AnimationVfxAnchorResolver.ResolvePose(anchor, cue, out var position, out var rotation);
            Assert.Less(Vector3.Distance(poses[ordinal].position, position), .003f, $"Saved position {ordinal}");
            Assert.Less(Quaternion.Angle(poses[ordinal].rotation, rotation), .15f, $"Saved rotation {ordinal}");
        }
    }

    const string RuntimeAction05Key = "GameRB.SelectionDetails.RuntimeAction05";

    public void PrepareSelectionDetailsRuntime()
    {
        SelectionDetailsAction05PreservesEightEventPoses();
        // The Test Runner reloads the domain before entering Play Mode. Keep the
        // exact saved test asset, including its payload subasset, across the reload.
        SessionState.SetString(RuntimeAction05Key, Convert.ToBase64String(System.IO.File.ReadAllBytes(folder + "/Action05.asset")));
    }

    public System.Collections.IEnumerator RuntimeSelectionDetailsAction05()
    {
        string encoded = SessionState.GetString(RuntimeAction05Key, "");
        SessionState.EraseString(RuntimeAction05Key);
        Assert.IsNotEmpty(encoded, "The Edit Mode setup must save the authored copy first.");
        string copy = folder + "/RuntimeAction05.asset";
        System.IO.File.WriteAllBytes(copy, Convert.FromBase64String(encoded));
        AssetDatabase.ImportAsset(copy, ImportAssetOptions.ForceSynchronousImport);
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(copy);
        var actor = Track(UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tests/XGRH01/XGRH01_TestModel.prefab")));
        var animator = actor.GetComponentInChildren<Animator>(true);
        var presenter = actor.AddComponent<AnimationVfxPresenter>();
        var context = new AnimationVfxAnchorContext(actor.transform, null, null, animator);
        var runtime = new VfxLifecycleTestFixture();
        runtime.SetUp();
        try
        {
            var token = presenter.BeginSession(new SkillVfxCueSource(skill.SkillVfxEvents), context);
            var events = skill.skillClip.Events;
            Assert.AreEqual(8, AnimationVfxEventBinder.Bind(events, index => presenter.HandleCue(token, index)));
            int ordinal = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (events.GetName(i) != CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx)) continue;
                int cueIndex = ordinal++;
                var cue = skill.SkillVfxEvents.Single(e => e.cueIndex == cueIndex);
                var data = (IAnimationVfxCue)cue;
                Assert.AreEqual(AnimationVfxAnchor.GenericBone, data.Anchor);
                skill.skillClip.Clip.SampleAnimation(animator.gameObject, events[i].normalizedTime * skill.skillClip.Clip.length);
                var anchor = AnimationVfxAnchorResolver.Resolve(context, data);
                Assert.AreEqual("Weapon.L", anchor.name);
                AnimationVfxAnchorResolver.ResolvePose(anchor, data, out var position, out var rotation);
                var before = Resources.FindObjectsOfTypeAll<PooledVfxHandle>().Where(h => h.gameObject.activeInHierarchy).ToArray();
                events[i].callback();
                var effect = Resources.FindObjectsOfTypeAll<PooledVfxHandle>().Single(h => !before.Contains(h) &&
                    h.SourcePrefab == data.Prefab && h.gameObject.activeInHierarchy);
                Assert.Less(Vector3.Distance(position, effect.transform.position), .003f);
                Assert.Less(Quaternion.Angle(rotation, effect.transform.rotation), .15f);
            }
            Assert.AreEqual(8, ordinal);
            presenter.EndSession(token);
            yield return null;
        }
        finally { runtime.TearDown(); }
    }

    public void SelectionDetailsSharedSlotAndAudioDrag()
    {
        var skill = Skill();
        var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var slot = tool.FindSlot(0);
        var prefab = Prefab();
        tool.AddPrefabsToSlot(slot, new[] { prefab, prefab, prefab });
        var entries = slot.GetComponentsInChildren<SkillVfxAuthoringEntry>();
        var transforms = entries.Select(e => e.GetPlacementTransform()).ToArray();
        for (int i = 0; i < transforms.Length; i++) transforms[i].localScale = new Vector3(i + 1, i + 3, i + 5);
        var scales = transforms.Select(t => t.localScale).ToArray();
        window.SetPlacementAxis(transforms, 0, 7, "Scale X", t => t.localScale, (t, v) => t.localScale = v);
        for (int i = 0; i < transforms.Length; i++)
            Assert.AreEqual(new Vector3(7, scales[i].y, scales[i].z), transforms[i].localScale);
        Undo.PerformUndo();
        Assert.That(transforms.Select(t => t.localScale), Is.EqualTo(scales));
        var audio = ((IAnimationAudioTimelineSource)source).AudioTrack;
        audio.cues.Add(new AnimationAudioCue { normalizedTime = .4f });
        var audioId = draft.AudioId(source, 0);
        var marker = draft.IdAt(source, 0);
        foreach (var id in new[] { marker, audioId })
        {
            Call(window, "SelectMarkerForGroup", source, id, true);
            Field(window, "selectedEventId", id);
        }
        Call(window, "CaptureMarkerGroup", source);
        Assert.True((bool)Call(window, "MoveMarkerGroup", source, .5f));
        Assert.AreEqual(.5f, audio.cues[0].normalizedTime, .0001f);
        Assert.AreEqual(.3f, source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, marker)], .0001f);
        Assert.AreEqual(audioId, draft.AudioId(source, 0));
        Action<AnimationVfxCue> change = c => { c.anchor = AnimationVfxAnchor.GenericBone; c.customAnchorPath = "root/c_traj"; };
        Assert.True((bool)Call(window, "ChangeSelectedAnchors", source, entries, change), Field<string>(window, "timelineSaveError"));
        Assert.AreEqual(2, source.MarkerCount);
        Assert.True(entries.All(e => e.GetComponentInParent<SkillVfxAuthoringSlot>() == slot));
        Undo.PerformUndo();
        Assert.True((bool)Call(window, "ChangeSelectedAnchors", source, entries.Take(2).ToArray(), change), Field<string>(window, "timelineSaveError"));
        Assert.AreEqual(3, source.MarkerCount);
        Assert.AreSame(slot, entries[2].GetComponentInParent<SkillVfxAuthoringSlot>());
        Assert.AreNotSame(slot, entries[0].GetComponentInParent<SkillVfxAuthoringSlot>());
        Undo.PerformUndo();
        Assert.AreEqual(2, draft.Source().MarkerCount);
        Assert.True(entries.All(e => e.GetComponentInParent<SkillVfxAuthoringSlot>() == slot));
    }
}
#endif
