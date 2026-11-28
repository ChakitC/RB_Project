#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    [Test]
    public void HitboxMergeReusesBoundNameAssetsForMovedAndNewMarkers()
    {
        var skill = Skill();
        var payload = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>());
        skill.payload = CompositeSkillFixture.Wrap(skill, payload); AssetDatabase.AddObjectToAsset(payload, skill);
        var startName = Track(ScriptableObject.CreateInstance<Animancer.StringAsset>());
        var endName = Track(ScriptableObject.CreateInstance<Animancer.StringAsset>());
        startName.name = "HitStart"; endName.name = "HitEnd";
        AssetDatabase.AddObjectToAsset(startName, skill); AssetDatabase.AddObjectToAsset(endName, skill);
        skill.skillClip.SerializedEvents.AddEvent(.1f, name: startName);
        skill.skillClip.SerializedEvents.AddEvent(.6f, name: endName);
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        string original = EditorJsonUtility.ToJson(skill);
        var draft = Session(skill); var source = draft.Source();
        var hits = Track(SkillHitboxAuthoringSession.Create(skill));
        draft.MergeHitbox(hits, source);
        var end = hits.markers.Single(m => m.name == CombatTimelineEventName.HitEnd);
        hits.MoveMarker(end.id, .8f); draft.MergeHitbox(hits, source);
        Assert.That(source.Transition.SerializedEvents.Names[draft.IndexOf(source, "hit:" + end.id)], Is.SameAs(endName));
        // New markers reuse a name already bound in this working sequence too.
        hits.AddMarker(CombatTimelineEventName.HitStart, .85f);
        hits.AddMarker(CombatTimelineEventName.HitEnd, .95f);
        draft.MergeHitbox(hits, source);
        foreach (var marker in hits.markers)
            Assert.That(source.Transition.SerializedEvents.Names[draft.IndexOf(source, "hit:" + marker.id)],
                Is.SameAs(marker.name == CombatTimelineEventName.HitStart ? startName : endName));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
    }

    [Test]
    public void CachedStatusFollowsTimingUndoRedoAndSave()
    {
        var skill = Skill(); var window = Window(skill, out _);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        string original = EditorJsonUtility.ToJson(skill);
        Assert.That(Call(window, "PendingSections"), Is.EqualTo("Saved"));
        Undo.IncrementCurrentGroup();
        draft.Move(draft.Source(), 0, .4f);
        Call(window, "UpdateAuthoringDirtyState");
        Assert.That(Call(window, "PendingSections").ToString(), Does.Contain("Timing"));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Call(window, "OnVfxPlacementUndoRedo");
        Assert.That(Call(window, "PendingSections"), Is.EqualTo("Saved"));
        Undo.PerformRedo(); Call(window, "OnVfxPlacementUndoRedo");
        Assert.That(Call(window, "PendingSections").ToString(), Does.Contain("Timing"));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.4f));
        Assert.That(Call(window, "PendingSections"), Is.EqualTo("Saved"));
    }

    [Test]
    public void CachedCleanStatusCannotBypassFreshDraftAndSaveConflictChecks()
    {
        var skill = Skill(); var window = Window(skill, out _);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        Assert.That(Call(window, "PendingSections"), Is.EqualTo("Saved"));
        Field(window, "nextStatusRefresh", double.MaxValue);
        draft.Move(draft.Source(), 0, .4f);
        Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.True,
            "Close/source-switch guards must bypass the display cache.");
        skill.skillClip.Speed = 1.25f;
        string external = EditorJsonUtility.ToJson(skill);
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        Assert.That(error, Does.Contain("changed outside"));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(external));
        Assert.That(draft.Source().Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.4f));
        Field(window, "nextStatusRefresh", 0d);
        Assert.That(Call(window, "PendingSections").ToString(), Does.Contain("Source conflict"),
            "The bounded refresh catches changes made without Undo notifications.");
    }

    [Test]
    public void CachedVfxStatusRefreshesPlacementWithoutActivePreview()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var cue = entry.CreateAnimationData();
        cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
        entry.Configure(cue);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(Call(window, "PendingSections"), Is.EqualTo("Saved"));
        Field(window, "nextStatusRefresh", double.MaxValue);
        var placement = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>().GetPlacementTransform();
        placement.localPosition += Vector3.right;
        Call(window, "OnVfxPlacementModified", (object)new[] { new UndoPropertyModification
        {
            currentValue = new PropertyModification { target = placement, propertyPath = "m_LocalPosition.x" }
        }});
        Assert.That(Call(window, "PendingSections").ToString(), Does.Contain("VFX"));
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(Call(window, "PendingSections"), Is.EqualTo("Saved"));
    }

    [Test]
    public void CachedVfxStatusCannotHideDetachedSlotAtSave()
    {
        var window = Window(Skill(), out var tool);
        Call(window, "PendingSections"); Field(window, "nextStatusRefresh", double.MaxValue);
        var slot = tool.FindSlot(0);
        slot.transform.SetParent(Track(new GameObject("Foreign parent")).transform);
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        Assert.That(error, Does.Contain("slot"));
    }

    [Test]
    public void CueComparisonDetectsEverySerializedFieldWithoutMutatingInputs()
    {
        var saved = new AnimationVfxCue();
        var prefab = Prefab(); var clip = Clip();
        foreach (var field in typeof(AnimationVfxCue).GetFields())
        {
            var changed = JsonUtility.FromJson<AnimationVfxCue>(JsonUtility.ToJson(saved));
            object value = field.GetValue(changed);
            if (field.FieldType == typeof(int)) value = (int)value + 1;
            else if (field.FieldType == typeof(float)) value = (float)value + .1f;
            else if (field.FieldType == typeof(bool)) value = !(bool)value;
            else if (field.FieldType == typeof(string)) value = "Changed";
            else if (field.FieldType == typeof(Vector3)) value = (Vector3)value + Vector3.one;
            else if (field.FieldType == typeof(GameObject)) value = prefab;
            else if (field.FieldType == typeof(AnimationClip)) value = clip;
            else if (field.FieldType == typeof(AnimationCurve)) value = AnimationCurve.Linear(0, 1, 1, 0);
            else if (field.FieldType.IsEnum) value = Enum.GetValues(field.FieldType).Cast<object>().First(v => !v.Equals(value));
            else Assert.Fail("Add comparison coverage for " + field.Name);
            field.SetValue(changed, value);
            string before = JsonUtility.ToJson(changed);
            Assert.That(SkillAnimationVfxEditorWindow.CuesMatch(saved, changed), Is.False, field.Name);
            Assert.That(JsonUtility.ToJson(changed), Is.EqualTo(before));
        }
        var wrapped = new AnimationVfxCue { localEulerAngles = new Vector3(360, -360, 720), customAnchorPath = "", loopKey = "" };
        Assert.That(SkillAnimationVfxEditorWindow.CuesMatch(saved, wrapped), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GuiSourceReuseKeepsMutableModesAndInputIndependent(bool multiMode)
    {
        var window = Window(multiMode ? CutsceneSkill() : Skill(), out _);
        Field(window, "readingTimelineGui", true);
        var first = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        if (multiMode) ((IAnimationVfxTimelineMultiMode)first).SetMode(true);
        var next = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        if (multiMode)
        {
            Assert.That(next, Is.Not.SameAs(first));
            Assert.That(((IAnimationVfxTimelineMultiMode)next).IsSecondaryMode, Is.False);
            Assert.That(((IAnimationVfxTimelineMultiMode)first).IsSecondaryMode, Is.True);
        }
        else Assert.That(next, Is.SameAs(first));
        Field(window, "readingTimelineGui", false);
        Assert.That(Call(window, "GetSource"), Is.Not.SameAs(next));
    }

    [Test]
    public void HitboxForwardScrubReusesOnlyUnchangedVfxAndFlushesOnRelease()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        tool.gameObject.AddComponent<Animator>(); Field(tool, "characterRoot", tool.transform);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var cue = entry.CreateAnimationData(); cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 3;
        entry.Configure(cue);
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        Field(window, "hitboxMode", true); Field(panel, "dragControl", 1);
        string original = EditorJsonUtility.ToJson(skill);
        void Sample(float time) { Field(window, "normalizedTime", time); Call(window, "SampleMainAtPlayhead"); }
        // Disable only the cadence limit so this test exercises full and incremental samples.
        void SampleNow(float time) { Field(window, "nextHitboxDragVfxTime", 0d); Sample(time); }
        try
        {
            SampleNow(.35f);
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.False);
            var root = Field<GameObject>(entry, "visualPreviewRoot");
            Assert.That(root, Is.Not.Null);
            var eventPosition = root.transform.position;
            SampleNow(.45f);
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.True);
            Assert.That(root.transform.position, Is.EqualTo(eventPosition), "World-space effect retains its event pose.");
            Assert.That(tool.transform.position.x, Is.EqualTo(.45f).Within(.002f));
            SampleNow(.3f);
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.False, "Backward seeks must restart.");
            entry.GetPlacementTransform().localPosition += Vector3.up;
            SampleNow(.4f);
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.False, "Unnotified placement edits invalidate reuse.");
            SampleNow(.5f);
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.True);
            // No coalesced sample is pending: releasing must still perform an exact full sample.
            Assert.That(Field<bool>(window, "hitboxDragVfxPending"), Is.False);
            Call(window, "ResetScrubVfxReuse");
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.True, "Invalidation must retain the release sample.");
            Field(panel, "dragControl", 0); Field(window, "nextPreviewUpdateTime", double.MaxValue);
            Call(window, "OnEditorUpdate");
            Assert.That(Field<bool>(window, "scrubVfxNeedsFinal"), Is.False);
            var finalPosition = Field<GameObject>(entry, "visualPreviewRoot").transform.position;
            SampleNow(.5f);
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot").transform.position, Is.EqualTo(finalPosition));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally { Field(panel, "dragControl", 0); Call(window, "StopPreview", false); }
    }

    [Test]
    public void HitboxDragPreviewKeepsPoseAndFlushesLatestVfxOnRelease()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        tool.gameObject.AddComponent<Animator>();
        Field(tool, "characterRoot", tool.transform);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var cue = entry.CreateAnimationData();
        cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 3;
        entry.Configure(cue);
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        Field(window, "hitboxMode", true);
        string original = EditorJsonUtility.ToJson(skill);
        void Tick(float time)
        {
            Call(window, "ScrubTo", time);
            Field(window, "nextPreviewUpdateTime", 0d);
            Call(window, "OnEditorUpdate");
        }
        try
        {
            Field(panel, "dragControl", 1);
            Field(window, "nextHitboxDragVfxTime", double.MaxValue);
            Tick(.35f); Tick(.45f);
            Assert.That(tool.transform.position.x, Is.EqualTo(.45f).Within(.002f));
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot"), Is.Null, "VFX waits while pose follows the drag.");
            Assert.That(Field<bool>(window, "hitboxDragVfxPending"), Is.True);
            Assert.That(Field<bool>(window, "editorUpdateSubscribed"), Is.True, "An empty VFX preview must still flush on release.");

            Field(panel, "dragControl", 0);
            Field(window, "nextPreviewUpdateTime", double.MaxValue);
            Call(window, "OnEditorUpdate");
            Assert.That(Field<bool>(window, "hitboxDragVfxPending"), Is.False);
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot"), Is.Not.Null);
            Assert.That(tool.transform.position.x, Is.EqualTo(.45f).Within(.002f));

            Field(panel, "dragControl", 1);
            Field(window, "nextHitboxDragVfxTime", double.MaxValue);
            Tick(.1f); // Backwards past the VFX event; newest pose must win.
            Assert.That(tool.transform.position.x, Is.EqualTo(.1f).Within(.002f));
            Field(panel, "dragControl", 0);
            Field(window, "nextPreviewUpdateTime", double.MaxValue);
            Call(window, "OnEditorUpdate");
            var root = Field<GameObject>(entry, "visualPreviewRoot");
            Assert.That(root == null || !root.activeSelf, Is.True);
            Assert.That(Field<bool>(window, "hitboxDragVfxPending"), Is.False);

            Field(panel, "dragControl", 1);
            Field(window, "nextHitboxDragVfxTime", double.MaxValue);
            Tick(.4f);
            Call(window, "StopPreview", false);
            Assert.That(Field<bool>(window, "hitboxDragVfxPending"), Is.False);
            Assert.That(Field<bool>(window, "editorUpdateSubscribed"), Is.False);
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally { Field(panel, "dragControl", 0); Call(window, "StopPreview", false); }
    }

    [Test]
    public void PreviewStillSamplesPoseAndCrossedVfxWhenWindowRepaintIsThrottled()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var animator = tool.gameObject.AddComponent<Animator>();
        Field(tool, "characterRoot", tool.transform);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var cue = entry.CreateAnimationData();
        cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 3;
        entry.Configure(cue);
        string original = EditorJsonUtility.ToJson(skill);
        try
        {
            Call(window, "PlayPreview", animator, skill.skillClip.Clip);
            Field(window, "nextWindowPreviewRepaint", double.MaxValue);
            Field(window, "nextPreviewUpdateTime", 0d);
            Field(window, "lastEditorTime", EditorApplication.timeSinceStartup - .35d);
            Call(window, "OnEditorUpdate");
            float time = Field<float>(window, "normalizedTime");
            Assert.That(time, Is.GreaterThan(.3f).And.LessThan(.7f));
            Assert.That(tool.transform.position.x, Is.EqualTo(time).Within(.002f));
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot"), Is.Not.Null);
            Assert.That(Field<double>(window, "nextWindowPreviewRepaint"), Is.EqualTo(double.MaxValue));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally { Call(window, "StopPreview", false); }
        Assert.That(tool.transform.position, Is.EqualTo(Vector3.zero));
        Assert.That(Field<bool>(window, "editorUpdateSubscribed"), Is.False);
    }
}
#endif
