#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    [TestCase(AnimationVfxAction.OneShot, AnimationVfxAnchorMode.WorldSpace)]
    [TestCase(AnimationVfxAction.StartLoop, AnimationVfxAnchorMode.FollowAnchor)]
    [TestCase(AnimationVfxAction.StopLoop, AnimationVfxAnchorMode.WorldSpace)]
    public void CueConversionsPreserveEveryValueAndOwnCurves(AnimationVfxAction action, AnimationVfxAnchorMode mode)
    {
        var cue = new AnimationVfxCue
        {
            cueIndex = 3, action = action, anchor = AnimationVfxAnchor.GenericBone, anchorMode = mode,
            prefab = Prefab(), animClip = Clip(), customAnchorPath = "Rig/Hand", humanoidBone = HumanBodyBones.LeftHand,
            localPosition = new Vector3(1, 2, 3), localEulerAngles = new Vector3(4, 5, 6), localScale = new Vector3(2, 3, 4),
            loopKey = "loop", lifetimeMode = VfxLifetimeMode.Explicit, explicitLifetime = 2.3f,
            extraLife = .7f, allowParticlesToFinish = false, sessionEndMode = (VfxSessionEndMode)1,
            cameraShakeStrength = 2, cameraShakeDuration = .4f, cameraShakeFrequency = 13, cameraShakeDisabled = true,
            cameraShakeStrengthMode = CameraShakeStrengthMode.Curve,
            cameraShakeStrengthCurve = new AnimationCurve(
                new Keyframe(0, .8f, .2f, .3f, .4f, .5f) { weightedMode = WeightedMode.Both },
                new Keyframe(1, .1f, .6f, .7f, .2f, .3f) { weightedMode = WeightedMode.Both })
            { preWrapMode = WrapMode.Loop, postWrapMode = WrapMode.PingPong }
        };
        var clone = AnimationVfxCueUtility.Clone(cue);
        var skill = AnimationVfxCueUtility.ToSkillEvent(cue);
        var roundTrip = AnimationVfxCueUtility.Clone(skill);
        AssertCueValues(cue, clone); AssertCueValues(cue, skill); AssertCueValues(cue, roundTrip);
        Assert.That(clone, Is.Not.SameAs(cue));
        Assert.That(skill.cameraShakeStrengthCurve, Is.Not.SameAs(roundTrip.cameraShakeStrengthCurve));
        clone.cameraShakeStrengthCurve.MoveKey(0, new Keyframe(0, 99));
        Assert.That(cue.cameraShakeStrengthCurve.keys[0].value, Is.EqualTo(.8f));
        Assert.That(skill.cameraShakeStrengthCurve.keys[0].value, Is.EqualTo(.8f));
        Assert.That(roundTrip.cameraShakeStrengthCurve.keys[0].value, Is.EqualTo(.8f));
        Assert.That(AnimationVfxCueUtility.Clone(null), Is.Null);
        Assert.That(AnimationVfxCueUtility.ToSkillEvent(null), Is.Null);
        cue.cameraShakeStrengthCurve = null;
        Assert.That(AnimationVfxCueUtility.Clone(cue).cameraShakeStrengthCurve, Is.Null);
        Assert.That(AnimationVfxCueUtility.ToSkillEvent(cue).cameraShakeStrengthCurve, Is.Null);
        cue.cameraShakeStrengthCurve = new AnimationCurve();
        AssertCueValues(cue, AnimationVfxCueUtility.ToSkillEvent(cue));
    }

    static void AssertCueValues(IAnimationVfxCue expected, IAnimationVfxCue actual)
    {
        // Enumerate the contract so future cue fields cannot silently escape this check.
        foreach (var property in typeof(IAnimationVfxCue).GetProperties())
        {
            var value = property.GetValue(expected);
            var copy = property.GetValue(actual);
            if (value is AnimationCurve curve)
            {
                Assert.That(copy, Is.Not.SameAs(curve), property.Name);
                var copiedCurve = (AnimationCurve)copy;
                Assert.That(copiedCurve.keys, Is.EqualTo(curve.keys), property.Name);
                Assert.That(copiedCurve.preWrapMode, Is.EqualTo(curve.preWrapMode));
                Assert.That(copiedCurve.postWrapMode, Is.EqualTo(curve.postWrapMode));
            }
            else Assert.That(copy, Is.EqualTo(value), property.Name);
        }
    }

    [TestCase(1, 3, new[] { 0, 3, 3, 1, 2 })]
    [TestCase(3, 1, new[] { 0, 2, 2, 3, 1 })]
    [TestCase(1, 1, new[] { 0, 1, 1, 2, 3 })]
    [TestCase(-1, 2, new[] { 0, 1, 1, 2, 3 })]
    [TestCase(2, -1, new[] { 0, 1, 1, 2, 3 })]
    public void CueReorderKeepsSkillAndTrackIndicesAligned(int from, int to, int[] expected)
    {
        var skill = Skill(); var track = new AnimationVfxTrack();
        var cues = new[] { 0, 1, 1, 2, 3 }.Select(i => new AnimationVfxCue { cueIndex = i }).ToArray();
        track.ReplaceCues(cues);
        skill.ReplaceSkillVfxEvents(cues.Select(AnimationVfxCueUtility.ToSkillEvent).ToList());
        track.MoveCueIndex(from, to); skill.MoveSkillVfxCue(from, to);
        Assert.That(track.Cues.Select(c => c.cueIndex), Is.EqualTo(expected));
        Assert.That(skill.SkillVfxEvents.Select(c => c.cueIndex), Is.EqualTo(expected));
    }

    [TestCase(-1, new[] { 0, 1, 1, 2, 3 })]
    [TestCase(1, new[] { 0, 1, 2 })]
    [TestCase(3, new[] { 0, 1, 1, 2 })]
    public void CueRemovalRetainsEachOwnersNullPolicy(int removed, int[] expected)
    {
        var skill = Skill(); var track = new AnimationVfxTrack();
        var cues = new[] { 0, 1, 1, 2, 3 }.Select(i => new AnimationVfxCue { cueIndex = i }).ToArray();
        track.ReplaceCues(cues);
        var saved = cues.Select(AnimationVfxCueUtility.ToSkillEvent).ToList(); saved.Add(null);
        skill.ReplaceSkillVfxEvents(saved);
        ((System.Collections.Generic.List<AnimationVfxCue>)track.Cues).Add(null);
        track.RemoveCueIndex(removed); skill.RemoveSkillVfxCue(removed);
        Assert.That(track.Cues.Where(c => c != null).Select(c => c.cueIndex), Is.EqualTo(expected));
        Assert.That(skill.SkillVfxEvents.Where(c => c != null).Select(c => c.cueIndex), Is.EqualTo(expected));
        Assert.That(track.Cues.Count(c => c == null), Is.EqualTo(removed < 0 ? 1 : 0));
        Assert.That(skill.SkillVfxEvents.Count(c => c == null), Is.EqualTo(1));
    }

    [Test]
    public void InactiveCueSlotsReorderRemoveAndUndoTogether()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        tool.LoadAllTimelineVfxData();
        var slots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).OrderBy(s => s.CueIndex).ToArray();
        Assert.That(slots.Length, Is.EqualTo(2));
        foreach (var slot in slots) { tool.AddEmptyEntryToSlot(slot); slot.gameObject.SetActive(false); }
        tool.AddEmptyEntryToSlot(slots[0]);
        var effects = slots[0].GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
        string original = EditorJsonUtility.ToJson(skill);
        Undo.IncrementCurrentGroup();
        tool.MoveTimelineVfxCue(0, 1);
        Undo.FlushUndoRecordObjects();
        Assert.That(slots.Select(s => s.CueIndex), Is.EqualTo(new[] { 1, 0 }));
        Assert.That(effects.Select(e => e.CueIndex), Is.All.EqualTo(1));
        Undo.PerformUndo();
        Assert.That(slots.Select(s => s.CueIndex), Is.EqualTo(new[] { 0, 1 }));
        Undo.PerformRedo();
        Assert.That(slots.Select(s => s.CueIndex), Is.EqualTo(new[] { 1, 0 }));
        Undo.IncrementCurrentGroup();
        tool.RemoveTimelineVfxCue(0);
        Undo.FlushUndoRecordObjects();
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).Single().CueIndex, Is.Zero);
        Undo.PerformUndo();
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true).Length, Is.EqualTo(2));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original), "Only the draft is edited.");
    }

    [Test]
    public void CutsceneCueReorderRetainsAdapterContents()
    {
        var skill = CutsceneSkill();
        var source = new CutsceneSkillVfxTimelineSource(skill);
        source.ReplaceCues(new[] { new AnimationVfxCue { cueIndex = 0 }, new AnimationVfxCue { cueIndex = 1 } });
        source.MoveCueIndex(0, 1);
        Assert.That(source.CueCount, Is.EqualTo(2));
        Assert.That(source.GetCue(0).CueIndex, Is.EqualTo(1));
        Assert.That(source.GetCue(1).CueIndex, Is.Zero);
        source.RemoveCueIndex(0);
        Assert.That(source.CueCount, Is.EqualTo(1));
        Assert.That(source.GetCue(0).CueIndex, Is.Zero);
        Assert.That(skill.CutsceneDef.cutsceneVfxEvents.Count, Is.EqualTo(1));
    }

    [Test]
    public void RevertVfxRestoresCompleteCueWithoutAliasing()
    {
        var skill = Skill();
        var curve = new AnimationCurve(
            new Keyframe(0, .8f, .2f, .3f, .4f, .5f) { weightedMode = WeightedMode.Both },
            new Keyframe(1, .1f, .6f, .7f, .2f, .3f) { weightedMode = WeightedMode.Both })
        { preWrapMode = WrapMode.Loop, postWrapMode = WrapMode.PingPong };
        var saved = new SkillVfxEvent
        {
            cueIndex = 0, cameraShakeStrength = 2.5f, cameraShakeDuration = .65f,
            cameraShakeDisabled = true, cameraShakeFrequency = 12,
            cameraShakeStrengthMode = CameraShakeStrengthMode.Curve, cameraShakeStrengthCurve = curve,
            localPosition = new Vector3(1, 2, 3), localEulerAngles = new Vector3(4, 5, 6),
            localScale = new Vector3(2, 3, 4), loopKey = "saved-loop"
        };
        skill.ReplaceSkillVfxEvents(new System.Collections.Generic.List<SkillVfxEvent> { saved });
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        string original = EditorJsonUtility.ToJson(skill);
        var draft = Session(skill); var source = draft.Source();
        draft.Move(source, 0, .5f);
        draft.Add(source, .35f, Name(CombatTimelineEventName.HitLag));
        int unrelated = System.Array.FindIndex(source.Transition.SerializedEvents.Names,
            n => n == Name(CombatTimelineEventName.HitLag));
        string unrelatedId = draft.IdAt(source, unrelated);
        source.ReplaceCues(new[] { new AnimationVfxCue { cameraShakeStrength = 9 } });

        Undo.IncrementCurrentGroup();
        draft.RevertVfx(source);
        var restored = source.GetCue(0);
        Assert.That(restored.CameraShakeStrength, Is.EqualTo(saved.cameraShakeStrength));
        Assert.That(restored.CameraShakeDuration, Is.EqualTo(saved.cameraShakeDuration));
        Assert.That(restored.CameraShakeDisabled, Is.True);
        Assert.That(restored.CameraShakeFrequency, Is.EqualTo(saved.cameraShakeFrequency));
        Assert.That(restored.CameraShakeStrengthMode, Is.EqualTo(CameraShakeStrengthMode.Curve));
        Assert.That(restored.CameraShakeStrengthCurve.keys, Is.EqualTo(curve.keys));
        Assert.That(restored.CameraShakeStrengthCurve.preWrapMode, Is.EqualTo(curve.preWrapMode));
        Assert.That(restored.CameraShakeStrengthCurve.postWrapMode, Is.EqualTo(curve.postWrapMode));
        Assert.That(restored.CameraShakeStrengthCurve, Is.Not.SameAs(curve));
        Assert.That(restored.LocalPosition, Is.EqualTo(saved.localPosition));
        Assert.That(restored.LocalEulerAngles, Is.EqualTo(saved.localEulerAngles));
        Assert.That(restored.LocalScale, Is.EqualTo(saved.localScale));
        Assert.That(restored.LoopKey, Is.EqualTo(saved.loopKey));
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes.Take(3), Is.EqualTo(new[] { .2f, .35f, .7f }));
        Assert.That(draft.IndexOf(source, unrelatedId), Is.EqualTo(1));
        Assert.That(source.Transition.SerializedEvents.GetNormalizedEndTime(), Is.EqualTo(.95f));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        restored.CameraShakeStrengthCurve.MoveKey(0, new Keyframe(0, 99));
        Assert.That(curve.keys[0].value, Is.EqualTo(.8f));
    }
}
#endif
