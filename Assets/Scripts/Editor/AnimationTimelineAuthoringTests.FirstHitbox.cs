#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    SkillAnimationVfxEditorWindow EmptyHitboxWindow(out SkillDefinition skill)
    {
        skill = Skill(); var window = Window(skill, out _);
        Field(window, "hitboxMode", true); Field(window, "normalizedTime", .4f);
        return window;
    }

    [Test]
    public void FirstHitboxDraftUndoRedoSaveAndReload()
    {
        var window = EmptyHitboxWindow(out var skill);
        string before = EditorJsonUtility.ToJson(skill), path = AssetDatabase.GetAssetPath(skill);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var timeline = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        Assert.That(session.ValidateSave(), Is.Empty);
        Assert.That(session.payloads[0].steps.Single().GroupKeys, Is.EqualTo(new[] { "Group01" }));
        Assert.That(panel.GroupIndex, Is.Zero); Assert.That(panel.ShapeIndex, Is.Zero);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<SkillPayloadDef>(), Is.Empty);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(session.payloads, Is.Empty); Assert.That(timeline.Working(skill).payload, Is.Null);
        Assert.That(timeline.IsDirty, Is.False);
        Undo.PerformRedo();
        Assert.That(session.payloads.Count, Is.EqualTo(1)); Assert.That(session.payloads[0].source, Is.Not.Null);
        Assert.That(session.HasConflict(), Is.False); Assert.That(timeline.HasConflict, Is.False);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        var saved = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
        var payload = saved.Component<PrefabHitboxSkillPayloadDef>();
        Assert.That(payload, Is.Not.Null); Assert.That(AssetDatabase.GetAssetPath(payload), Is.EqualTo(path));
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<SkillPayloadDef>().Count(), Is.EqualTo(2));
        Assert.That(payload.HitboxLayout.Groups.Single().Shapes.Count, Is.EqualTo(1));
        Assert.That(payload.Steps.Single().DamageMultiplier, Is.EqualTo(1));
        var reopened = Track(SkillHitboxAuthoringSession.Create(saved));
        Assert.That(reopened.ValidateSave(), Is.Empty); Assert.That(reopened.Windows(reopened.payloads[0]).Single().Start.time, Is.EqualTo(.4f).Within(.001));
        Assert.That(saved.skillClip.SerializedEvents.Names.Count(n => n != null && n.name == "Vfx"), Is.EqualTo(2));
        Assert.That(saved.skillClip.SerializedEvents.NormalizedTimes.Last(), Is.EqualTo(.95f));
        Undo.PerformUndo(); Assert.That(skill.payload, Is.Null, "Save is one Undo including embedded assets.");
        Call(window, "GetSource");
        Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.False, "Undo Save refreshes the clean window instead of retaining a missing-payload draft.");
        Undo.PerformRedo(); Assert.That(skill.payload, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(skill.payload), Is.EqualTo(path));
    }

    [Test]
    public void FirstHitboxRevertPreservesOtherDraftsAndLeavesNoAssets()
    {
        var window = EmptyHitboxWindow(out var skill);
        var timeline = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        timeline.Move(timeline.Source(), 0, .3f);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        var pending = Field<SkillHitboxAuthoringSession>(window, "hitboxSession").payloads[0].source;
        window.RevertHitboxChanges();
        Assert.That(pending == null, Is.True); Assert.That(timeline.Working(skill).payload, Is.Null);
        Assert.That(timeline.Source().Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.3f));
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.payload, Is.Null);
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(skill)).OfType<SkillPayloadDef>(), Is.Empty);
        Assert.That(window.TryAddHitAtPlayhead(out error), Is.True, error);
        window.DiscardChanges();
        Assert.That(Field<SkillHitboxAuthoringSession>(window, "hitboxSession").payloads, Is.Empty);
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft").IsDirty, Is.False);
    }

    [Test]
    public void FirstHitboxWrapsExistingExecutionAndAppendsToComposite()
    {
        foreach (bool alreadyComposite in new[] { false, true })
        {
            var skill = Skill(); var heal = Track(ScriptableObject.CreateInstance<HealAreaSkillPayloadDef>());
            heal.name = "Existing Heal"; AssetDatabase.AddObjectToAsset(heal, skill); skill.payload = heal;
            using (var so = new SerializedObject(heal))
            { so.FindProperty("helperFacingMode").enumValueIndex = 1; so.FindProperty("chainContinueNormalizedTime").floatValue = .37f; so.ApplyModifiedPropertiesWithoutUndo(); }
            CompositeSkillPayloadDef originalComposite = null;
            if (alreadyComposite)
            {
                originalComposite = Track(ScriptableObject.CreateInstance<CompositeSkillPayloadDef>());
                AssetDatabase.AddObjectToAsset(originalComposite, skill); skill.payload = originalComposite;
                NodeAbilityAuthoringService.CopyRootOwnedExecutionFields(heal, originalComposite);
                NodeAbilityAuthoringService.ResetChildExecutionFieldsToCompositeDefaults(heal);
                var step = new PayloadStep { RequiredUpgradeId = "KeepThisGate" }; step.SetPayload(heal); originalComposite.AddStep(step);
                EditorUtility.SetDirty(originalComposite);
            }
            EditorUtility.SetDirty(skill); EditorUtility.SetDirty(heal); AssetDatabase.SaveAssetIfDirty(skill);
            var oldRoot = skill.payload; string oldJson = EditorJsonUtility.ToJson(oldRoot);
            var window = Window(skill, out _); Field(window, "normalizedTime", .4f);
            Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
            Assert.That(skill.payload, Is.SameAs(oldRoot)); Assert.That(EditorJsonUtility.ToJson(oldRoot), Is.EqualTo(oldJson));
            Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
            var composite = (CompositeSkillPayloadDef)skill.payload;
            Assert.That(composite.Steps.Count, Is.EqualTo(2));
            Assert.That(((PayloadStep)composite.Steps[0]).Payload, Is.SameAs(heal));
            Assert.That(((PayloadStep)composite.Steps[1]).Payload, Is.TypeOf<PrefabHitboxSkillPayloadDef>());
            using var rootSo = new SerializedObject(composite);
            Assert.That(rootSo.FindProperty("helperFacingMode").enumValueIndex, Is.EqualTo(1));
            Assert.That(rootSo.FindProperty("chainContinueNormalizedTime").floatValue, Is.EqualTo(.37f));
            if (alreadyComposite)
            { Assert.That(composite, Is.SameAs(originalComposite)); Assert.That(composite.Steps[0].RequiredUpgradeId, Is.EqualTo("KeepThisGate")); }
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(skill)).OfType<SkillPayloadDef>().Count(), Is.EqualTo(3));
        }
    }

    [Test]
    public void FirstHitboxComboStepEmbedsOnlyInItsExecutionSkill()
    {
        var child = Skill(); var sibling = Skill(); var combo = Skill(); combo.comboEnabled = true;
        Field(combo, "comboSteps", new System.Collections.Generic.List<SkillComboStep> {
            new SkillComboStep(child, "step-a", new Vector2(.2f, .6f), false),
            new SkillComboStep(sibling, "step-b", new Vector2(.2f, .6f), false) });
        EditorUtility.SetDirty(combo); AssetDatabase.SaveAssetIfDirty(combo);
        string comboBefore = EditorJsonUtility.ToJson(combo), siblingBefore = EditorJsonUtility.ToJson(sibling);
        var timeline = Session(combo, "step-a"); var hitbox = Track(SkillHitboxAuthoringSession.Create(child));
        Assert.That(timeline.TryCreateFirstHitbox(hitbox, timeline.Source(), .4f, out var error), Is.True, error);
        Assert.That(timeline.Commit(out error), Is.True, error);
        Assert.That(AssetDatabase.GetAssetPath(child.payload), Is.EqualTo(AssetDatabase.GetAssetPath(child)));
        Assert.That(EditorJsonUtility.ToJson(combo), Is.EqualTo(comboBefore));
        Assert.That(EditorJsonUtility.ToJson(sibling), Is.EqualTo(siblingBefore));
        var reopened = Track(SkillHitboxAuthoringSession.Create(child)); Assert.That(reopened.ValidateSave(), Is.Empty);
    }

    [Test]
    public void FirstHitboxRejectsConflictsAndInvalidSaveWithoutWriting()
    {
        var window = EmptyHitboxWindow(out var skill);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        session.payloads[0].hitboxLayout.Groups[0].Shapes[0].Radius = -1;
        Assert.That(window.TrySaveAllChanges(out error), Is.False);
        Assert.That(skill.payload, Is.Null);
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(skill)).OfType<SkillPayloadDef>(), Is.Empty);
        session.payloads[0].hitboxLayout.Groups[0].Shapes[0].Radius = .5f;
        skill.castPointNormalized = .73f;
        Assert.That(window.TrySaveAllChanges(out error), Is.False); StringAssert.Contains("changed outside", error);
        Assert.That(skill.payload, Is.Null); Assert.That(session.payloads.Count, Is.EqualTo(1));
    }

    [Test]
    public void NestedHitsKeepTheirOwnEndsAfterSave()
    {
        var skill = Skill(); var payload = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>());
        AssetDatabase.AddObjectToAsset(payload, skill); skill.payload = CompositeSkillFixture.Wrap(skill, payload); EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _); Field(window, "normalizedTime", .4f);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        Assert.That(session.payloads.Single().source, Is.SameAs(payload));
        Assert.That(session.payloads[0].steps[0].GroupKeys.Count, Is.EqualTo(1));
        Assert.That(window.TryAddHitAtPlayhead(out error), Is.True, error);
        var inner = session.Windows(session.payloads[0])[1];
        session.MoveWindow(inner.Start.id, inner.End.id, .42f, .02f);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        var reopened = Track(SkillHitboxAuthoringSession.Create(skill));
        var draft = reopened.payloads.Single();
        var hits = reopened.Windows(draft);
        Assert.That(hits.Count, Is.EqualTo(2));
        Assert.That(hits[0].Start.time, Is.EqualTo(.4f).Within(.001f));
        Assert.That(hits[0].End.time, Is.EqualTo(.5f).Within(.001f));
        Assert.That(hits[1].Start.time, Is.EqualTo(.42f).Within(.001f));
        Assert.That(hits[1].End.time, Is.EqualTo(.44f).Within(.001f));
        Assert.That(draft.steps.Select(s => s.GroupKeys.Single()), Is.EqualTo(new[] { "Group01", "Group02" }));
    }

    [Test]
    public void FirstHitboxAdoptsExistingMarkersAndPreservesCallbacks()
    {
        var skill = Skill(); var events = skill.skillClip.SerializedEvents;
        events.AddEvent(.05f, new Callback { value = "keep" }, Name(CombatTimelineEventName.HitStart));
        events.AddEvent(.15f, name: Name(CombatTimelineEventName.HitEnd)); events.Events = null;
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _); Field(window, "normalizedTime", .4f);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That((skill.Component<PrefabHitboxSkillPayloadDef>()).Steps.Count, Is.EqualTo(2));
        Assert.That(((Callback)skill.skillClip.SerializedEvents.Callbacks[0]).value, Is.EqualTo("keep"));
    }

    SkillAnimationVfxEditorWindow Action06Window(SkillDefinition skill)
    {
        var window = Window(skill, out var tool);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tests/XGRH01/XGRH01_TestModel.prefab");
        Object.Instantiate(model, tool.transform).transform.SetAsFirstSibling();
        return window;
    }

    [Test]
    public void FirstHitboxPreservesAction06ProjectileAndParry()
    {
        var skill = Action06ProjectileCopy(out var projectile);
        string projectileBefore = EditorJsonUtility.ToJson(projectile);
        string parryBefore = JsonUtility.ToJson(skill.ParrySettings);
        float release = skill.castPointNormalized;
        var window = Action06Window(skill);
        Field(window, "normalizedTime", release + .05f);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        Assert.That(skill.Component<ProjectileSkillPayloadDef>(), Is.SameAs(projectile), "Creating the draft must leave the saved skill intact.");
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.payload, Is.TypeOf<CompositeSkillPayloadDef>());
        Assert.That(skill.TryFindPayload(out ProjectileSkillPayloadDef saved), Is.True);
        Assert.That(saved, Is.SameAs(projectile));
        Assert.That(EditorJsonUtility.ToJson(saved), Is.EqualTo(projectileBefore));
        Assert.That(skill.TryFindPayload(out PrefabHitboxSkillPayloadDef hitbox), Is.True);
        Assert.That(hitbox.Steps, Is.Not.Empty);
        Assert.That(skill.castPointNormalized, Is.EqualTo(release));
        Assert.That(JsonUtility.ToJson(skill.ParrySettings), Is.EqualTo(parryBefore));
        Assert.That(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out error), Is.True, error);
    }

    [Test]
    public void FirstHitboxRevertKeepsProjectileLaunchEdits()
    {
        var skill = Action06ProjectileCopy(out var projectile);
        var window = Action06Window(skill);
        var working = Field<AnimationTimelineDraftSession>(window, "timelineDraft").Working(projectile);
        var edited = projectile.LaunchOffset + Vector3.up;
        Call(window, "SetLaunchOffset", working, edited);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        window.RevertHitboxChanges();
        Assert.That(working.LaunchOffset, Is.EqualTo(edited));
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.Component<ProjectileSkillPayloadDef>(), Is.SameAs(projectile));
        Assert.That(projectile.LaunchOffset, Is.EqualTo(edited));
    }

    public static void PrepareAction06MixedFlight()
    {
        var fixture = new AnimationTimelineAuthoringTests();
        fixture.Setup();
        try
        {
            fixture.FirstHitboxPreservesAction06ProjectileAndParry();
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/__Action06MixedFlight.asset");
            Assert.IsEmpty(AssetDatabase.MoveAsset(fixture.folder + "/Action06.asset", path));
            SessionState.SetString(ProjectileParryChecks.MixedFlightKey, path);
        }
        finally { fixture.Cleanup(); }
    }

    [TestCase(typeof(ProjectileSkillPayloadDef), "one projectile payload")]
    [TestCase(typeof(PrefabHitboxSkillPayloadDef), "one hitbox payload")]
    public void FirstHitboxCompositeRejectsRepeatedPayloadType(System.Type type, string message)
    {
        var composite = Track(ScriptableObject.CreateInstance<CompositeSkillPayloadDef>());
        for (int i = 0; i < 2; i++)
        {
            var step = new PayloadStep();
            step.SetPayload((SkillPayloadDef)Track(ScriptableObject.CreateInstance(type)));
            composite.AddStep(step);
        }
        var issues = new System.Collections.Generic.List<string>();
        composite.CollectValidationIssues(issues);
        Assert.That(issues.Any(issue => issue.Contains(message)), Is.True);
    }

    public IEnumerator FirstHitboxEmptyStateButtonCreatesEditableShape()
    {
        var window = EmptyHitboxWindow(out var skill); Field(window, "selectionLocked", true);
        var previous = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("First Hitbox UI test"); window.Show();
        try
        {
            window.position = new Rect(40, 40, 1500, 900); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
            var point = panel.WorkspaceRects["createFirstHitbox"].center - window.position.position;
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            yield return null; yield return null;
            Assert.That(Field<SkillHitboxAuthoringSession>(window, "hitboxSession").payloads.Count, Is.EqualTo(1));
            Assert.That(panel.GroupIndex, Is.Zero); Assert.That(panel.ShapeIndex, Is.Zero);
            Assert.That(skill.payload, Is.Null);
            window.DiscardChanges();
        }
        finally { if (previous != null) previous.Focus(); }
    }
}
#endif
