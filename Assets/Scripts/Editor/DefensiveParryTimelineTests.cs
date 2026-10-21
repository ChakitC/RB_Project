#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class DefensiveParryTimelineTests
{
    readonly List<Object> owned = new();
    string folder;
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    T Own<T>(T value) where T : Object { owned.Add(value); return value; }
    DefensiveParryTimelineSession Draft()
    {
        var skill = Own(ScriptableObject.CreateInstance<SkillDefinition>());
        skill.defensiveParry = new SkillDefensiveParrySettings();
        return Own(DefensiveParryTimelineSession.Create(skill));
    }
    void Persist(DefensiveParryTimelineSession draft)
    {
        folder = "Assets/__ParryTimelineTest_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
        AssetDatabase.CreateAsset(draft.skill, folder + "/Skill.asset");
        draft.Reload();
    }
    [TearDown] public void Cleanup()
    {
        for (int i = owned.Count - 1; i >= 0; i--)
            if (owned[i] != null)
            {
                Undo.ClearUndo(owned[i]);
                if (!AssetDatabase.Contains(owned[i])) Object.DestroyImmediate(owned[i]);
            }
        if (folder != null)
        {
            foreach (string id in AssetDatabase.FindAssets("", new[] { folder }))
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(id))) Undo.ClearUndo(asset);
            AssetDatabase.DeleteAsset(folder);
        }
    }

    [Test] public void DraftSupportsUndoRedoRevertWithoutChangingProfile()
    {
        var draft = Draft();
        float original = draft.end;
        Undo.RecordObject(draft, "Parry test"); draft.start = .2f; draft.end = .8f;
        Undo.FlushUndoRecordObjects();
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.profile.windowEndNormalized, Is.EqualTo(original));
        Undo.PerformUndo(); Assert.That(draft.IsDirty, Is.False);
        Undo.PerformRedo(); Assert.That(draft.start, Is.EqualTo(.2f));
        draft.Reload(); Assert.That(draft.IsDirty, Is.False);
        Assert.That(draft.end, Is.EqualTo(original));
    }

    [Test] public void SaveWritesOnlyTimingAndOtherAssetSavesCannotFlushTheDraft()
    {
        var draft = Draft(); Persist(draft);
        string skillBefore = EditorJsonUtility.ToJson(draft.skill);
        string profileBefore = JsonUtility.ToJson(draft.profile);
        draft.start = .2f; draft.end = .8f;
        EditorUtility.SetDirty(draft.skill); AssetDatabase.SaveAssetIfDirty(draft.skill);
        Assert.That(draft.profile.windowStartNormalized, Is.Zero);
        Assert.That(draft.Save(out var error), Is.True, error);
        string profilePath = folder + "/Skill.asset";
        AssetDatabase.ImportAsset(profilePath, ImportAssetOptions.ForceUpdate);
        var loaded = AssetDatabase.LoadAssetAtPath<SkillDefinition>(profilePath).defensiveParry;
        Assert.That(loaded.windowStartNormalized, Is.EqualTo(.2f));
        Assert.That(loaded.windowEndNormalized, Is.EqualTo(.8f));
        var expectedSkill = Own(Object.Instantiate(draft.skill));
        expectedSkill.name = draft.skill.name;
        expectedSkill.defensiveParry = JsonUtility.FromJson<SkillDefensiveParrySettings>(profileBefore);
        Assert.That(EditorJsonUtility.ToJson(expectedSkill), Is.EqualTo(skillBefore));
        var expected = new SkillDefensiveParrySettings();
        JsonUtility.FromJsonOverwrite(profileBefore, expected);
        expected.windowStartNormalized = .2f; expected.windowEndNormalized = .8f;
        Assert.That(JsonUtility.ToJson(loaded), Is.EqualTo(JsonUtility.ToJson(expected)));
    }

    [Test] public void ExternalProfileChangesAndRebindingBlockSaveUntilReload()
    {
        var draft = Draft(); Persist(draft); draft.end = .9f;
        draft.profile.knockbackDistance = 9f;
        Assert.That(draft.Save(out _), Is.False);
        draft.Reload(); draft.end = .9f;
        var other = new SkillDefensiveParrySettings();
        draft.skill.defensiveParry = other;
        Assert.That(draft.HasConflict, Is.True);
        Assert.That(draft.Save(out _), Is.False);
        draft.Reload(); Assert.That(JsonUtility.ToJson(draft.profile), Is.EqualTo(JsonUtility.ToJson(other)));
        Assert.That(draft.IsDirty, Is.False);
    }

    [Test] public void InvalidRangesAreRejectedAndEndpointsMatchRuntime()
    {
        var draft = Draft();
        foreach (var range in new[] { new Vector2(-.1f, .8f), new Vector2(.8f, .2f), new Vector2(0, 1.1f),
            new Vector2(float.NaN, .8f), new Vector2(0, float.PositiveInfinity) })
        { draft.start = range.x; draft.end = range.y; Assert.That(draft.ValidationError, Is.Not.Null); }
        draft.start = .2f; draft.end = .8f;
        foreach (float time in new[] { .2f, .8f, .5f, .8f, .2f }) Assert.That(draft.Contains(time), Is.True);
        foreach (float time in new[] { .19f, .81f, 0f, 1f }) Assert.That(draft.Contains(time), Is.False);
        draft.end = draft.start; Assert.That(draft.ValidationError, Is.Null);
    }

    [Test] public void OptionalImpactDraftSavesReloadsRevertsAndSupportsUndo()
    {
        var draft = Draft(); Persist(draft);
        draft.SetMode(DefensiveParryMode.TimedApproach);
        Assert.That(draft.Save(out var error), Is.True, error);
        draft.SetImpact(0, true, .75f); Undo.FlushUndoRecordObjects();
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.profile.TryGetImpact(0, out _), Is.False, "Draft must not change the asset.");
        Undo.PerformUndo(); Assert.That(draft.windows[0].useImpactMarker, Is.False);
        Undo.PerformRedo(); Assert.That(draft.windows[0].useImpactMarker, Is.True);
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile.TryGetImpact(0, out float impact), Is.True);
        Assert.That(impact, Is.EqualTo(.75f));
        draft.SetImpact(0, true, .9f); draft.Reload();
        Assert.That(draft.windows[0].impactNormalized, Is.EqualTo(.75f));
        draft.SetImpact(0, false, .75f);
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile.TryGetImpact(0, out _), Is.False);
        Assert.That(draft.IsDirty, Is.False);
    }

    [Test] public void EnemyStruggleClipDraftRoundTripsWithoutChangingAttackClip()
    {
        var draft = Draft(); Persist(draft);
        var clip = Own(new AnimationClip());
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 0f));
        AssetDatabase.CreateAsset(clip, folder + "/EnemyStruggle.anim");
        draft.SetMode(DefensiveParryMode.Cooperative);
        Assert.That(draft.Save(out var error), Is.True, error);
        var attackClip = draft.skill.skillClip;
        Undo.RecordObject(draft, "Set enemy struggle clip");
        draft.cooperative.enemyStruggleClip = clip;
        draft.cooperative.enemyStruggleFadeSeconds = .15f;
        Undo.FlushUndoRecordObjects();
        Assert.That(draft.profile.cooperative.enemyStruggleClip, Is.Null);
        Undo.PerformUndo(); Assert.That(draft.cooperative.enemyStruggleClip, Is.Null);
        Undo.PerformRedo(); Assert.That(draft.cooperative.enemyStruggleClip, Is.SameAs(clip));
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile.cooperative.enemyStruggleClip, Is.SameAs(clip));
        Assert.That(draft.profile.cooperative.enemyStruggleFadeSeconds, Is.EqualTo(.15f));
        draft.cooperative.enemyStruggleClip = null; draft.Reload();
        Assert.That(draft.cooperative.enemyStruggleClip, Is.SameAs(clip));
        draft.cooperative.enemyStruggleClip = null;
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile.cooperative.enemyStruggleClip, Is.Null);
        Assert.That(draft.skill.skillClip, Is.SameAs(attackClip));
    }

    [Test] public void EnemyStruggleRejectsInvalidClipAndFadeButAllowsHeldPose()
    {
        var settings = new CooperativeParrySettings();
        Assert.That(settings.IsValid, Is.True);
        var clip = Own(new AnimationClip());
        // A new Unity clip defaults to one second; author a zero-length curve explicitly.
        clip.SetCurve("", typeof(Transform), "localPosition.x", new AnimationCurve(new Keyframe(0f, 0f)));
        settings.enemyStruggleClip = clip;
        Assert.That(settings.IsValid, Is.False);
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 0f));
        Assert.That(settings.IsValid, Is.True);
        clip.legacy = true; Assert.That(settings.IsValid, Is.False);
        settings.enemyStruggleClip = null;
        foreach (float fade in new[] { -1f, float.NaN, float.PositiveInfinity })
        { settings.enemyStruggleFadeSeconds = fade; Assert.That(settings.IsValid, Is.False); }
        settings.enemyStruggleFadeSeconds = 0f;
        Assert.That(settings.IsValid, Is.True);
    }

    [Test] public void ImpactValidationMatchesRuntimeAndStaysBeforeNextWindow()
    {
        var draft = Draft();
        draft.SetMode(DefensiveParryMode.Cooperative);
        draft.SetRange(0, .1f, .4f);
        draft.AddWindow(.8f);
        foreach (float time in new[] { .39f, .8f, 1f, float.NaN, float.PositiveInfinity })
        {
            draft.SetImpact(0, true, time);
            Assert.That(draft.ValidationError, Is.Not.Null);
            var settings = new SkillDefensiveParrySettings { mode = draft.mode, windows = draft.windows.Select(w => w.Copy()).ToArray() };
            Assert.That(settings.IsConfigured, Is.False);
        }
        foreach (float time in new[] { .4f, .6f, .799f })
        {
            draft.SetImpact(0, true, time);
            Assert.That(draft.ValidationError, Is.Null);
            var settings = new SkillDefensiveParrySettings { mode = draft.mode, windows = draft.windows.Select(w => w.Copy()).ToArray() };
            Assert.That(settings.IsConfigured, Is.True);
        }
        draft.SetMode(DefensiveParryMode.Contact);
        Assert.That(draft.ValidationError, Is.Not.Null);
        draft.SetImpact(0, false, float.NaN);
        Assert.That(draft.ValidationError, Is.Null, "Unused marker values must not invalidate legacy playback.");
    }

    [Test] public void MainClipCoordinatesIncludeCutsceneOffsetAndRoundTrip()
    {
        var window = Own(ScriptableObject.CreateInstance<SkillAnimationVfxEditorWindow>());
        var type = window.GetType();
        type.GetField("_cutsceneSkillFraction", Hidden).SetValue(window, .25f);
        Rect row = new Rect(120, 0, 800, 38);
        foreach (float time in new[] { 0f, .2f, .8f, 1f })
        {
            var marker = (Rect)type.GetMethod("GetMarkerRect", Hidden).Invoke(window, new object[] { row, time });
            Assert.That(marker.center.x, Is.EqualTo(120 + 800 * (.25f + time * .75f)).Within(.001f));
            float roundTrip = (float)type.GetMethod("MouseToNormalized", Hidden).Invoke(window, new object[] { row, marker.center.x });
            Assert.That(roundTrip, Is.EqualTo(time).Within(.001f));
        }
    }

    [Test] public void RectorBindingLoadsCurrentProfileAndCutsceneHasNoParryTrack()
    {
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Enemies/Rector/Rector_Skill_1.asset");
        Assert.That(skill, Is.Not.Null);
        var draft = Own(DefensiveParryTimelineSession.Create(skill));
        Assert.That(skill.defensiveParry, Is.Not.Null);
        Assert.That(draft.start, Is.EqualTo(draft.profile.windowStartNormalized));
        Assert.That(draft.end, Is.EqualTo(draft.profile.windowEndNormalized));
        var window = Own(ScriptableObject.CreateInstance<SkillAnimationVfxEditorWindow>());
        var type = window.GetType();
        type.GetField("parrySession", Hidden).SetValue(window, draft);
        var show = type.GetMethod("ShowParryTrack", Hidden);
        Assert.That(show.Invoke(window, new object[] { new SkillVfxTimelineSource(skill) }), Is.True);
        Assert.That(show.Invoke(window, new object[] { new CutsceneSkillVfxTimelineSource(skill) }), Is.False);
        type.GetField("parrySession", Hidden).SetValue(window, null);
    }

    [Test] public void AddParryIsUndoableAndSavesInlineWithoutCreatingASubAsset()
    {
        var draft = Draft(); draft.skill.defensiveParry = null; Persist(draft);
        string before = File.ReadAllText(folder + "/Skill.asset");
        Assert.That(draft.IsEnabled, Is.False);
        draft.AddParry(); Undo.FlushUndoRecordObjects();
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.skill.defensiveParry, Is.Null);
        Assert.That(File.ReadAllText(folder + "/Skill.asset"), Is.EqualTo(before));
        Undo.PerformUndo(); Assert.That(draft.IsEnabled, Is.False);
        Undo.PerformRedo(); Assert.That(draft.IsEnabled, Is.True);
        draft.Reload(); Assert.That(draft.IsEnabled, Is.False);
        draft.AddParry(); draft.start = .1f; draft.end = .4f;
        Assert.That(draft.Save(out var error), Is.True, error);
        Assert.That(draft.skill.defensiveParry, Is.Not.Null);
        Assert.That(draft.profile.windowStartNormalized, Is.EqualTo(.1f));
        Assert.That(draft.IsDirty, Is.False);
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(folder + "/Skill.asset").Length, Is.EqualTo(1));
    }

    [Test] public void ForeignProfileIsCopiedWithoutEditingItsOwnerOrNonTimingValues()
    {
        var draft = Draft(); Persist(draft);
        var first = draft.skill;
        string before = File.ReadAllText(folder + "/Skill.asset");
        var second = Own(ScriptableObject.CreateInstance<SkillDefinition>());
        second.defensiveParry = first.defensiveParry;
        AssetDatabase.CreateAsset(second, folder + "/Second.asset");
        var secondDraft = Own(DefensiveParryTimelineSession.Create(second));
        Assert.That(second.defensiveParry, Is.Not.SameAs(first.defensiveParry));
        secondDraft.start = .25f;
        Assert.That(secondDraft.Save(out var error), Is.True, error);
        Assert.That(second.defensiveParry, Is.Not.Null);
        Assert.That(second.defensiveParry, Is.Not.SameAs(first.defensiveParry));
        Assert.That(second.defensiveParry.knockbackDistance, Is.EqualTo(first.defensiveParry.knockbackDistance));
        Assert.That(second.defensiveParry.hitboxSteps, Is.EqualTo(first.defensiveParry.hitboxSteps));
        Assert.That(File.ReadAllText(folder + "/Skill.asset"), Is.EqualTo(before));
        Assert.That(first.defensiveParry.windowStartNormalized, Is.Zero);
    }

    [Test] public void ModeAndApproachSettingsAreUndoableDraftAndSavedWithWindows()
    {
        var draft = Draft(); Persist(draft);
        draft.SetMode(DefensiveParryMode.TimedApproach);
        draft.timedApproachSeconds = .37f; draft.approachStandOff = 1.25f;
        Undo.FlushUndoRecordObjects();
        Assert.That(draft.profile.mode, Is.EqualTo(DefensiveParryMode.Contact));
        Undo.PerformUndo(); Assert.That(draft.IsDirty, Is.False);
        Undo.PerformRedo(); Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.Save(out var error), Is.True, error);
        Assert.That(draft.profile.mode, Is.EqualTo(DefensiveParryMode.TimedApproach));
        Assert.That(draft.profile.ApproachDuration, Is.EqualTo(.37f));
        Assert.That(draft.profile.approachStandOff, Is.EqualTo(1.25f));
        draft.DisableParry(); Assert.That(draft.profile, Is.Not.Null);
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile, Is.Null);
        draft.AddParry(); Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile.ApproachDuration, Is.EqualTo(.37f));
        Assert.That(draft.profile.approachStandOff, Is.EqualTo(1.25f));
    }

    [Test] public void InvalidTimedApproachCannotSaveAndContactIgnoresUnusedDuration()
    {
        var draft = Draft(); Persist(draft); draft.SetMode(DefensiveParryMode.TimedApproach);
        foreach (float duration in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            draft.timedApproachSeconds = duration;
            Assert.That(draft.Save(out _), Is.False);
            Assert.That(draft.profile.mode, Is.EqualTo(DefensiveParryMode.Contact));
        }
        draft.SetMode(DefensiveParryMode.Contact);
        draft.timedApproachSeconds = 0f;
        Assert.That(draft.Save(out var error), Is.True, error);
        Assert.That(draft.profile.IsConfigured, Is.True);
        Assert.That(draft.profile.ApproachDuration, Is.Zero);
    }
    [Test] public void DuplicatingSkillCopiesItsOwnProfileAndTimingsStayIndependent()
    {
        var draft = Draft(); Persist(draft);
        Assert.That(AssetDatabase.CopyAsset(folder + "/Skill.asset", folder + "/Copy.asset"), Is.True);
        var copy = AssetDatabase.LoadAssetAtPath<SkillDefinition>(folder + "/Copy.asset");
        Assert.That(copy.defensiveParry, Is.Not.Null);
        Assert.That(copy.defensiveParry, Is.Not.SameAs(draft.profile));
        var copyDraft = Own(DefensiveParryTimelineSession.Create(copy));
        copyDraft.end = .9f;
        Assert.That(copyDraft.Save(out var error), Is.True, error);
        Assert.That(draft.profile.windowEndNormalized, Is.EqualTo(.62f));
        Assert.That(copy.defensiveParry.windowEndNormalized, Is.EqualTo(.9f));
    }

    [Test] public void AddingParryDetectsAnotherToolAssigningProfileBeforeSave()
    {
        var draft = Draft(); draft.skill.defensiveParry = null; Persist(draft);
        draft.AddParry();
        draft.skill.defensiveParry = new SkillDefensiveParrySettings();
        Assert.That(draft.HasConflict, Is.True);
        Assert.That(draft.Save(out _), Is.False);
        Assert.That(AssetDatabase.LoadAllAssetsAtPath(folder + "/Skill.asset").Length, Is.EqualTo(1));
    }

    [Test] public void MultipleWindowsSaveIndependentRangesStepsAndOutcomes()
    {
        var draft = Draft(); Persist(draft);
        draft.SetRange(0, .1f, .25f);
        draft.AddWindow(.5f);
        draft.windows[0].onSuccess = DefensiveParryOutcome.ContinueSkill;
        Assert.That(draft.WindowCount, Is.EqualTo(2));
        Assert.That(draft.Contains(.35f), Is.False);
        Assert.That(draft.ValidationError, Is.Null);
        Assert.That(draft.Save(out var error), Is.True, error);
        Assert.That(draft.profile.windows.Length, Is.EqualTo(2));
        Assert.That(draft.profile.Outcome(0), Is.EqualTo(DefensiveParryOutcome.ContinueSkill));
        Assert.That(draft.profile.FindWindow(.55f), Is.EqualTo(1));
        Assert.That(draft.profile.Steps(1), Is.EqualTo(new[] { 2 }));
        draft.RemoveWindow(0);
        Assert.That(draft.Save(out error), Is.True, error);
        Assert.That(draft.profile.windows.Length, Is.EqualTo(1));
        Assert.That(draft.profile.FindWindow(.55f), Is.EqualTo(0));
    }

    [Test] public void MultipleWindowsRejectOverlapAndSharedStepsWithoutSaving()
    {
        var draft = Draft(); Persist(draft);
        draft.AddWindow(.8f);
        draft.SetRange(1, .5f, .9f);
        Assert.That(draft.Save(out _), Is.False);
        draft.SetRange(1, .8f, .9f);
        draft.windows[1].hitboxSteps = new[] { 0 };
        Assert.That(draft.Save(out _), Is.False);
        Assert.That(draft.profile.HasMultipleWindowData, Is.False);
        draft.Reload(); Assert.That(draft.WindowCount, Is.EqualTo(1));
    }

    public static string RunSmokeChecks()
    {
        var results = new List<string>();
        foreach (var method in typeof(DefensiveParryTimelineTests).GetMethods().Where(m => m.GetCustomAttribute<TestAttribute>() != null))
        {
            var test = new DefensiveParryTimelineTests();
            try { method.Invoke(test, null); results.Add("PASS " + method.Name); }
            catch (Exception ex) { results.Add("FAIL " + method.Name + ": " + (ex.InnerException ?? ex)); }
            finally { test.Cleanup(); }
        }
        string report = string.Join("\n", results);
        Directory.CreateDirectory("../BuildArtifacts");
        File.WriteAllText("../BuildArtifacts/block-timeline-tests.txt", report);
        return report;
    }
}
#endif
