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

public sealed partial class AnimationTimelineAuthoringTests
{
    string folder;
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    [Serializable] public sealed class Callback : IInvokable
    {
        public string value;
        public void Invoke() { }
    }
    readonly List<Object> objects = new();
    SkillAnimationVfxEditorWindow[] openTimelines;
    Object[] originalSelection;
    T Track<T>(T obj) where T : Object { objects.Add(obj); return obj; }
    SkillAnimationVfxEditorWindow CreateTestWindow()
    {
        var window = Track(ScriptableObject.CreateInstance<SkillAnimationVfxEditorWindow>());
        // Preserve the draft if a simulated selection change prompts during a test.
        window.confirmTimelineChanges = () => 1;
        return window;
    }
    [SetUp] public void Setup()
    {
        folder = "Assets/_TimelineAuthoringTests_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", folder.Substring(7));
        originalSelection = Selection.objects;
        openTimelines = Resources.FindObjectsOfTypeAll<SkillAnimationVfxEditorWindow>()
            .Where(window => !Field<bool>(window, "selectionLocked")).ToArray();
        foreach (var window in openTimelines) Field(window, "selectionLocked", true);
    }
    [TearDown] public void Cleanup()
    {
        try { ReleaseTestObjects(); }
        finally
        {
            try { Selection.objects = originalSelection.Where(o => o != null).ToArray(); }
            finally
            {
                foreach (var window in openTimelines)
                    if (window != null) Field(window, "selectionLocked", false);
            }
        }
    }
    void ReleaseTestObjects()
    {
        foreach (var window in objects.OfType<SkillAnimationVfxEditorWindow>())
            if (window != null)
            {
                Call(window, "ReleaseHitboxSession");
                Call(window, "ReleaseParrySession");
                Call(window, "ReleaseTimelineDraft");
                Field(window, "authoringTarget", null);
                Call(window, "UpdateAuthoringDirtyState");
                // DestroyImmediate alone leaves a shown native host behind as
                // "Failed to load". Hidden test windows have no host to close.
                if (typeof(EditorWindow).GetField("m_Parent", Hidden).GetValue(window) is Object parent && parent != null)
                    window.Close();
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
        var window = CreateTestWindow();
        Field(window, "previewCameraWithTimeline", false); // Tests opt in when verifying the companion camera.
        Call(window, "OnDisable"); Selection.objects = selected;
        Field(window, "authoringTarget", authoring);
        Call(window, "GetSource"); return window;
    }
    SkillDefinition Action06ProjectileCopy(out ProjectileSkillPayloadDef saved)
    {
        string path = folder + "/Action06.asset";
        var original = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Enemies/XGRH01/XGRH01_Action06.asset");
        var skill = Track(Object.Instantiate(original));
        // Legacy timeline fixtures exercise the inherited launch config.
        foreach (var release in skill.projectileReleases)
        {
            release.shotPattern = null;
            release.projectileConfig = null;
            release.launchFacing = ProjectileReleaseMarker.Facing.SkillAim;
        }
        skill.skillId = Guid.NewGuid().ToString("N");
        AssetDatabase.CreateAsset(skill, path);
        Assert.IsTrue(original.TryFindPayload(out ProjectileSkillPayloadDef projectile));
        saved = Track(Object.Instantiate(projectile));
        // The fixture exercises all three VFX slots even when Action06 has no authored flash.
        using var presentation = new SerializedObject(saved);
        presentation.FindProperty("projectileSpawnFlashPrefab").objectReferenceValue = projectile.GetResolvedProjectilePrefab().spawnFlashPrefab;
        presentation.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.AddObjectToAsset(saved, skill);
        skill.payload = CompositeSkillFixture.Wrap(skill, saved);
        EditorUtility.SetDirty(skill);
        AssetDatabase.SaveAssetIfDirty(skill);
        return skill;
    }
    [Test] public void Action06ProjectileVfxPreviewFollowsReleaseImpactAndInspectorEdits()
    {
        var skill = Action06ProjectileCopy(out var payload);
        var original = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Enemies/XGRH01/XGRH01_Action06.asset");
        var marker = skill.projectileReleases.Single();
        marker.shotPattern = original.projectileReleases.Single().shotPattern;
        marker.projectileConfig = original.projectileReleases.Single().projectileConfig;
        var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        float release = marker.normalizedTime;
        float length = skill.skillClip.Clip.length;
        var shots = Field<System.Collections.IList>(window, "previewShots");
        void Seek(float age)
        {
            float seconds = release * length + age;
            Call(window, "ScrubTo", release + age / length);
            Field(window, "releaseTailSeconds", Mathf.Max(0f, seconds - length));
            Call(window, "PerformPendingScrubSample");
        }
        Transform Visual(int index, string role)
        {
            var slot = Field<object>(shots[index], role);
            var entry = Field<SkillVfxAuthoringEntry>(slot, "entry");
            return entry && entry.TryGetWorldTimelinePivot(entry.transform, out var pivot) && pivot.gameObject.activeInHierarchy ? pivot : null;
        }
        try
        {
            Seek(-.01f);
            Assert.AreEqual(0, shots.Count);
            Seek(0);
            Assert.AreEqual(5, shots.Count);
            var launch = Visual(2, "flash");
            Assert.IsNotNull(launch);
            Assert.AreSame(payload.ProjectileSpawnFlashPrefab, Field<GameObject>(Field<object>(shots[2], "flash"), "prefab"));
            Vector3 muzzle = launch.position;
            Seek(.3f);
            Assert.Greater(Vector3.Distance(muzzle, Visual(2, "trail").position), 0.1f);
            Assert.IsNull(Visual(2, "hit"));
            float hitAge = .62f;
            Seek(hitAge);
            var impact = Visual(2, "hit");
            Assert.IsNotNull(impact);
            Assert.AreEqual(.6f * payload.ResolveSpeed(marker, skill), Vector3.Distance(muzzle, impact.position), .05f);
            var tail = Visual(2, "trail");
            Assert.IsNotNull(tail);
            Assert.Less(Vector3.Distance(tail.position, impact.position), .01f);
            Assert.IsTrue(tail.GetComponentsInChildren<ParticleSystem>().Any(ps => ps.particleCount > 0), "Already emitted particles survive impact.");
            Assert.Greater(impact.GetComponentsInChildren<ParticleSystem>(true).Length, 0);
            using var data = new SerializedObject(payload);
            data.FindProperty("projectileHitVfxPrefab").objectReferenceValue = null;
            data.ApplyModifiedProperties();
            Assert.IsFalse(Field<AnimationTimelineDraftSession>(window, "timelineDraft").HasConflict);
            Seek(hitAge);
            Assert.IsNull(Visual(2, "hit"));
            Seek(hitAge + 20f);
            Assert.IsNull(Visual(2, "trail"), "The tail finishes without looping.");
            Field(window, "projectileImpactDistance", 8f);
            Seek(8f / payload.ResolveSpeed(marker, skill) + .02f);
            Assert.AreEqual(8f, Vector3.Distance(muzzle, Visual(2, "trail").position), .05f, "Explicit preview distance still applies.");
            Seek(-.01f);
            Assert.AreEqual(0, shots.Count);
            Assert.IsTrue(launch == null, "Rewind releases the disposable visual.");
            Assert.IsFalse(EditorApplication.isPlaying);
        }
        finally { Call(window, "StopPreview", true); }
    }

    [Test] public void ProjectileVfxSyncPreservesTimelineEdits()
    {
        var skill = Action06ProjectileCopy(out var shot);
        var window = Window(skill, out var authoring);
        AddPreviewBone(authoring);
        var session = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var local = session.Working(shot);
        var marker = session.Working(skill).projectileReleases[0];
        marker.normalizedTime = .43f;
        Call(window, "SetLaunchOffset", local, Vector3.up);
        using var source = new SerializedObject(shot);
        var flash = shot.ProjectileSpawnFlashPrefab;
        var trail = shot.ProjectileTrailVfxPrefab;
        var fade = shot.FadeTrailAfterImpact;
        Undo.IncrementCurrentGroup();
        source.FindProperty("projectileSpawnFlashPrefab").objectReferenceValue = null;
        source.FindProperty("projectileTrailVfxPrefab").objectReferenceValue = flash;
        source.FindProperty("fadeTrailAfterImpact").boolValue = !fade;
        source.FindProperty("projectileHitVfxPrefab").objectReferenceValue = trail;
        source.FindProperty("projectileHitVfxScale").floatValue = 2.5f;
        source.ApplyModifiedProperties();
        Assert.IsTrue(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill));
        Assert.IsFalse(session.HasConflict);
        Assert.AreSame(session, Field<AnimationTimelineDraftSession>(window, "timelineDraft"));
        Assert.IsNull(local.ProjectileSpawnFlashPrefab);
        Assert.AreSame(flash, local.ProjectileTrailVfxPrefab);
        Assert.AreEqual(!fade, local.FadeTrailAfterImpact);
        Assert.AreSame(trail, local.ProjectileHitVfxPrefab);
        Assert.AreEqual(2.5f, local.ProjectileHitVfxScale);
        Assert.AreEqual(Vector3.up, local.LaunchOffset);
        Assert.AreEqual(.43f, marker.normalizedTime);
        Undo.FlushUndoRecordObjects();
        Undo.PerformUndo();
        Assert.IsFalse(session.HasConflict);
        Assert.AreSame(flash, local.ProjectileSpawnFlashPrefab);
        Undo.PerformRedo();
        Assert.IsFalse(session.HasConflict);
        Assert.IsNull(local.ProjectileSpawnFlashPrefab);
        // Save immediately after a second Inspector edit, before a Timeline repaint.
        source.Update();
        source.FindProperty("projectileHitVfxScale").floatValue = 3f;
        source.ApplyModifiedProperties();
        Assert.IsTrue(window.TrySaveAllChanges(out var error), error);
        Assert.AreEqual(3f, shot.ProjectileHitVfxScale);
        Assert.AreEqual(Vector3.up, shot.LaunchOffset);
        Assert.AreEqual(.43f, skill.projectileReleases[0].normalizedTime);
    }

    [Test] public void ProjectileVfxSyncKeepsOverlappingEditsAsConflicts()
    {
        var skill = Action06ProjectileCopy(out var shot);
        var session = Session(skill);
        var local = session.Working(shot);
        using var draft = new SerializedObject(local);
        draft.FindProperty("projectileHitVfxScale").floatValue = 2f;
        draft.ApplyModifiedPropertiesWithoutUndo();
        using var source = new SerializedObject(shot);
        source.FindProperty("projectileHitVfxScale").floatValue = 3f;
        source.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsFalse(session.Commit(out _));
        Assert.AreEqual(2f, local.ProjectileHitVfxScale);
        Assert.AreEqual(3f, shot.ProjectileHitVfxScale);
        source.FindProperty("projectileHitVfxScale").floatValue = 2f;
        source.FindProperty("spreadAngle").floatValue = 71f;
        source.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsTrue(session.HasConflict, "A change outside Presentation still conflicts.");
    }

    [Test] public void ReleaseSpeedCanBeEditedWithoutChangingTheInheritedConfig()
    {
        var skill = Action06ProjectileCopy(out var payload);
        var original = payload.DefaultProjectileConfig;
        float originalSpeed = original.baseSpeed;
        skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "second", normalizedTime = .8f });
        var draft = Session(skill);
        var work = draft.Working(skill);
        var shot = draft.Working(payload);
        Undo.IncrementCurrentGroup();
        draft.SetReleaseSpeed(skill, shot, work.projectileReleases[0], 12f);
        Assert.AreEqual(12f, shot.ResolveSpeed(work.projectileReleases[0], work));
        Undo.FlushUndoRecordObjects();
        Undo.PerformUndo();
        Assert.IsNull(work.projectileReleases[0].projectileConfig);
        Undo.PerformRedo();
        Assert.IsTrue(draft.Commit(out var error), error);
        var saved = skill.projectileReleases[0].projectileConfig;
        Assert.AreEqual(12f, saved.baseSpeed);
        Assert.AreSame(original.motion, saved.motion);
        Assert.AreEqual(original.lifeTime, saved.lifeTime);
        Assert.AreEqual(originalSpeed, original.baseSpeed);
        Assert.AreEqual(skill.projectileSpeed, payload.ResolveSpeed(skill.projectileReleases[1], skill));
        var reopened = Session(skill);
        reopened.SetReleaseSpeed(skill, reopened.Working(payload), reopened.Working(skill).projectileReleases[0], 24f);
        Assert.IsTrue(reopened.Commit(out error), error);
        Assert.AreSame(saved, skill.projectileReleases[0].projectileConfig);
        Assert.AreEqual(24f, saved.baseSpeed);
        var local = reopened.Working(skill).projectileReleases[0];
        local.useSkillSpeed = true;
        reopened.SetReleaseLifetime(skill, reopened.Working(payload), local, 7.25f);
        reopened.Working(skill).projectileSpeed = 16;
        Assert.IsTrue(reopened.Commit(out error), error);
        Assert.AreEqual(16f, payload.ResolveSpeed(skill.projectileReleases[0], skill));
        Assert.AreEqual(7.25f, saved.lifeTime);
        Assert.AreEqual(24f, saved.baseSpeed);
        Assert.AreSame(original.motion, saved.motion);
        Assert.AreEqual(original.lifeTime, payload.ResolveConfig(skill.projectileReleases[1]).lifeTime);
    }

    [Test] public void ReleaseDesignerEditsStayLocalAcrossReorderUndoSaveAndRevert()
    {
        var skill = Action06ProjectileCopy(out var payload);
        var inheritedConfig = payload.DefaultProjectileConfig;
        var shared = Track(ScriptableObject.CreateInstance<ShotPattern>());
        shared.Generate(ShotPattern.Template.Single, 1, 0, 0);
        AssetDatabase.CreateAsset(shared, folder + "/Shared.asset");
        payload.shotPattern = shared;
        skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "other", normalizedTime = .2f });
        EditorUtility.SetDirty(skill); EditorUtility.SetDirty(payload); AssetDatabase.SaveAssetIfDirty(skill);
        var d = Session(skill);
        var originalId = skill.projectileReleases[0].id;
        var edit = Track(ScriptableObject.CreateInstance<ShotPattern>());
        edit.Generate(ShotPattern.Template.Fan, 5, 40, 0);
        var flight = Track(ScriptableObject.CreateInstance<ProjectileMotion>());
        flight.phases = new() { new ProjectileMotion.Phase { distance = 90 } };
        var work = d.Working(skill);
        var marker = work.projectileReleases[0];
        Assert.IsFalse(d.IsDirty);
        Undo.IncrementCurrentGroup();
        d.ApplyReleaseEdit(skill, d.Working(payload), marker, edit);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.IsNull(work.projectileReleases[0].shotPattern);
        Undo.PerformRedo();
        marker = work.projectileReleases[0];
        Assert.AreEqual(5, marker.shotPattern.shots.Count);
        d.ApplyReleaseEdit(skill, d.Working(payload), marker, flight);
        marker.normalizedTime = .1f;
        work.projectileReleases.Reverse();
        Assert.IsTrue(d.Commit(out var error), error);
        var saved = skill.projectileReleases.Find(m => m.id == originalId);
        Assert.AreSame(shared, payload.ResolvePattern(skill.projectileReleases.Find(m => m.id == "other")));
        Assert.AreSame(inheritedConfig, payload.DefaultProjectileConfig);
        Assert.AreEqual(1, shared.shots.Count);
        var savedMotion = saved.projectileConfig.motion;
        var savedPattern = saved.shotPattern;
        Assert.IsTrue(AssetDatabase.IsSubAsset(savedMotion) && AssetDatabase.IsSubAsset(savedPattern));
        var window = Window(skill, out _);
        var reopened = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var second = reopened.Working(skill).projectileReleases.Find(m => m.id == originalId);
        edit.Generate(ShotPattern.Template.Fan, 3, 20, 0);
        reopened.ApplyReleaseEdit(skill, reopened.Working(payload), second, edit);
        Assert.IsTrue(reopened.Commit(out error), error);
        Assert.AreSame(savedPattern, skill.projectileReleases.Find(m => m.id == originalId).shotPattern);
        Assert.AreEqual(3, savedPattern.shots.Count);
        flight.phases[0].distance = 8;
        reopened.ApplyReleaseEdit(skill, reopened.Working(payload), second, flight);
        savedMotion.phases[0].duration += .5f;
        EditorUtility.SetDirty(savedMotion);
        AssetDatabase.SaveAssetIfDirty(savedMotion);
        Assert.IsTrue(reopened.HasConflict);
        Assert.IsFalse(window.TrySaveAllChanges(out error));
        Assert.AreEqual(8, second.projectileConfig.motion.phases[0].distance);
        window.DiscardChanges();
        var restored = Field<AnimationTimelineDraftSession>(window, "timelineDraft").Working(skill);
        Assert.AreEqual(90, restored.projectileReleases.Find(m => m.id == originalId).projectileConfig.motion.phases[0].distance);
        Assert.AreSame(savedMotion, skill.projectileReleases.Find(m => m.id == originalId).projectileConfig.motion);
        Assert.AreEqual(90, savedMotion.phases[0].distance);
        var tilted = Quaternion.Euler(25, 71, 16);
        var offAxis = ProjectileSkillPayloadDef.LaunchRotation(new ProjectileReleaseMarker {
            launchFacing = ProjectileReleaseMarker.Facing.CharacterForwardOnGround }, Quaternion.identity, tilted, Vector3.up + Vector3.left);
        Assert.Less(Vector3.Angle(Vector3.ProjectOnPlane(tilted * Vector3.forward, Vector3.up), offAxis * Vector3.forward), .1f);
    }

    [Test] public void ProjectileReleaseContextMenuCopiesTheClickedMarker()
    {
        var skill = Action06ProjectileCopy(out _);
        var window = Window(skill, out _);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "BuildTracks", source);
        Call(window, "EnsureParrySession", source);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var releases = draft.Working(skill).projectileReleases;
        releases.Single().normalizedTime = .25f;
        var clicked = new ProjectileReleaseMarker { id = "clicked", normalizedTime = .75f, overrideLaunchOffset = true, launchOffset = Vector3.up };
        releases.Add(clicked);
        Field(window, "selectedRelease", releases[0].id);
        Field(window, "selectedLaneIndex", -1);
        Field(window, "selectedEventId", "previous event");
        var row = new Rect(-500, 40, 2000, 38);
        GenericMenu MenuAt(float time)
        {
            var markerRect = (Rect)Call(window, "GetMarkerRect", row, time);
            var menu = new GenericMenu();
            Call(window, "AddReleaseContextItems", menu, source, row, markerRect.center, time);
            return menu;
        }
        var empty = MenuAt(.5f);
        Assert.AreEqual(1, empty.GetItemCount());
        Assert.NotNull(GroupMenuAction(empty, "Add ProjectileRelease Here"));
        var duplicate = GroupMenuAction(MenuAt(.75f), "Duplicate ProjectileRelease");
        Assert.NotNull(duplicate);
        duplicate();
        var copy = releases.Last();
        Assert.AreEqual(3, releases.Count);
        Assert.AreEqual(clicked.launchOffset, copy.launchOffset);
        Assert.AreNotEqual(clicked.id, copy.id);
        Assert.AreEqual(copy.id, Field<string>(window, "selectedRelease"));
        Assert.IsNull(Field<string>(window, "selectedEventId"));
        var tracks = Field<System.Collections.IList>(window, "tracks");
        var lane = tracks[Field<int>(window, "selectedLaneIndex")];
        Assert.AreEqual("ProjectileRelease", lane.GetType().GetField("Kind").GetValue(lane).ToString());

        copy.normalizedTime = clicked.normalizedTime;
        copy.launchOffset = Vector3.left;
        var overlapping = MenuAt(.75f);
        Assert.AreEqual(3, overlapping.GetItemCount());
        var third = GroupMenuAction(overlapping, $"Duplicate ProjectileRelease/Release 3 ({copy.normalizedTime:P1})");
        Assert.NotNull(third);
        third();
        Assert.AreEqual(Vector3.left, releases.Last().launchOffset);
    }

    [Test] public void DuplicateProjectileReleasePreservesLocalOverridesAndParry()
    {
        var skill = Action06ProjectileCopy(out var payload);
        var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var releases = draft.Working(skill).projectileReleases;
        var original = releases.Single();
        original.overrideLaunchOffset = true;
        original.launchOffset = Vector3.right;
        original.launchFacing = ProjectileReleaseMarker.Facing.CharacterForwardOnGround;
        var pattern = Track(ScriptableObject.CreateInstance<ShotPattern>());
        pattern.Generate(ShotPattern.Template.Fan, 3, 40, 0);
        var motion = Track(ScriptableObject.CreateInstance<ProjectileMotion>());
        motion.phases = new() { new ProjectileMotion.Phase { distance = 12 } };
        draft.ApplyReleaseEdit(skill, draft.Working(payload), original, pattern);
        draft.ApplyReleaseEdit(skill, draft.Working(payload), original, motion);
        draft.SetReleaseSpeed(skill, draft.Working(payload), original, 17);
        parry.SetRange(0, .3f, .6f);
        Undo.FlushUndoRecordObjects();
        Undo.IncrementCurrentGroup();
        Call(window, "DuplicateRelease", source, original);
        var copy = releases.Last();
        string id = copy.id;
        Assert.AreNotEqual(original.id, id);
        Assert.AreEqual(id, Field<string>(window, "selectedRelease"));
        Assert.That(copy.normalizedTime, Is.GreaterThan(original.normalizedTime));
        Assert.AreEqual(copy.normalizedTime, Field<float>(window, "normalizedTime"));
        float delta = copy.normalizedTime - original.normalizedTime;
        Assert.AreEqual(.3f + delta, parry.StartAt(1), .00001f);
        Assert.AreEqual(.6f + delta, parry.EndAt(1), .00001f);
        Assert.AreEqual(id, parry.windows[1].projectileReleaseId);
        Assert.AreNotSame(original.shotPattern, copy.shotPattern);
        Assert.AreNotSame(original.projectileConfig, copy.projectileConfig);
        Assert.AreNotSame(original.projectileConfig.motion, copy.projectileConfig.motion);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.AreEqual(1, draft.Working(skill).projectileReleases.Count);
        Assert.AreEqual(1, parry.WindowCount);
        Undo.PerformRedo();
        Assert.AreEqual(id, parry.windows[1].projectileReleaseId);
        Call(window, "DeleteRelease", source, draft.Working(skill).projectileReleases[0]);
        Assert.IsTrue(window.TrySaveAllChanges(out var error), error);
        var reopened = Session(skill).Working(skill);
        var saved = reopened.projectileReleases.Single();
        Assert.AreEqual(id, saved.id);
        Assert.IsTrue(saved.overrideLaunchOffset);
        Assert.AreEqual(Vector3.right, saved.launchOffset);
        Assert.AreEqual(ProjectileReleaseMarker.Facing.CharacterForwardOnGround, saved.launchFacing);
        Assert.IsFalse(saved.useSkillSpeed);
        Assert.AreEqual(17, saved.projectileConfig.baseSpeed);
        Assert.AreEqual(3, saved.shotPattern.shots.Count);
        Assert.AreEqual(12, saved.projectileConfig.motion.phases[0].distance);
        Assert.AreEqual(id, reopened.ParrySettings.windows.Single().projectileReleaseId);
    }

    [Test] public void DuplicateProjectileReleaseKeepsDefaultsAndSharedPresetsAtClipEnd()
    {
        var skill = Action06ProjectileCopy(out _);
        var window = Window(skill, out _);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var working = draft.Working(skill);
        working.skillClip.SerializedEvents.SetNormalizedEndTime(.5f);
        var frames = working.skillClip.Clip.length * working.skillClip.Clip.frameRate;
        var releases = working.projectileReleases;
        var last = releases.Single();
        last.normalizedTime = (Mathf.CeilToInt(.5f * frames) - 1) / frames;
        last.useSkillSpeed = true;
        Call(window, "DuplicateRelease", source, last);
        var copy = releases.Last();
        Assert.AreEqual(last.normalizedTime - 1 / frames, copy.normalizedTime, .00001f);
        Assert.IsNull(copy.projectileConfig);
        Assert.IsNull(copy.shotPattern);
        Assert.IsTrue(copy.useSkillSpeed);
        var preset = Track(ScriptableObject.CreateInstance<ShotPattern>());
        AssetDatabase.CreateAsset(preset, folder + "/SharedPattern.asset");
        last.shotPattern = preset;
        Call(window, "DuplicateRelease", source, last);
        Assert.AreSame(preset, releases.Last().shotPattern);
        Assert.AreEqual(last.normalizedTime - 2 / frames, releases.Last().normalizedTime, .00001f);
    }

    [Test] public void ProjectileReleaseCrossDeleteUndoSaveAndReopen()
    {
        var skill = Action06ProjectileCopy(out var payload);
        var json = Newtonsoft.Json.Linq.JObject.Parse(EditorJsonUtility.ToJson(skill));
        var snapshot = new Newtonsoft.Json.Linq.JObject { ["projectileReleases"] = (json["MonoBehaviour"] ?? json)["projectileReleases"] };
        string currentReleaseData = snapshot.ToString();
        var oldMarker = (Newtonsoft.Json.Linq.JObject)snapshot["projectileReleases"][0];
        oldMarker.Remove("overrideLaunchOffset");
        oldMarker.Remove("launchOffset");
        oldMarker.Remove("projectileConfig");
        Assert.IsTrue(AnimationTimelineSnapshotComparer.AreEquivalent(snapshot.ToString(), currentReleaseData));
        var config = ScriptableObject.CreateInstance<ProjectileConfig>();
        AssetDatabase.CreateAsset(config, folder + "/ReleaseConfig.asset");
        var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        var working = draft.Working(skill);
        string original = working.projectileReleases.Single().id;
        Assert.AreEqual(original, parry.windows.Single().projectileReleaseId);
        Call(window, "AddRelease", source, .2f);
        var second = working.projectileReleases.Last();
        string id = second.id;
        parry.ToggleReleaseWindow(second, true);
        second.normalizedTime = .8f;
        Call(window, "SetReleaseOffset", working, second, true, Vector3.zero);
        second.projectileConfig = config;
        Undo.FlushUndoRecordObjects();
        Assert.AreEqual(id, parry.windows.Last().projectileReleaseId);
        Undo.IncrementCurrentGroup();
        Call(window, "DeleteRelease", source, second);
        Assert.AreEqual(1, working.projectileReleases.Count);
        Assert.AreEqual(original, parry.windows.Single().projectileReleaseId);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.AreEqual(id, working.projectileReleases.Last().id);
        Assert.AreEqual(id, parry.windows.Last().projectileReleaseId);
        Assert.IsTrue(window.TrySaveAllChanges(out var error), error);
        var reopened = Window(skill, out _);
        var saved = Field<AnimationTimelineDraftSession>(reopened, "timelineDraft").Working(skill);
        var restored = saved.projectileReleases.Single(m => m.id == id);
        Assert.AreEqual(.8f, restored.normalizedTime);
        Assert.IsTrue(restored.overrideLaunchOffset);
        Assert.AreEqual(Vector3.zero, payload.ResolveLaunchOffset(restored));
        Assert.AreEqual(config, restored.projectileConfig);
        var inherited = saved.projectileReleases.Single(m => m.id == original);
        Assert.IsFalse(inherited.overrideLaunchOffset);
        Assert.AreEqual(payload.LaunchOffset, payload.ResolveLaunchOffset(inherited));
        Assert.IsNull(inherited.projectileConfig);
        Assert.AreEqual(id, saved.defensiveParry.windows.Last().projectileReleaseId);
    }

    [Test] public void ProjectileLaunchPositionMarkerSavesAndUndoesIndependentlyOfParry()
    {
        var skill = Action06ProjectileCopy(out var saved);
        Vector3 initial = saved.LaunchOffset;
        var window = Window(skill, out _);
        var session = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var working = session.Working(saved);
        Assert.NotNull(working);
        var selection = Selection.objects;
        try
        {
            float releaseTime = skill.projectileReleases.Single().normalizedTime;
            Call(window, "SelectLaunchPositionPreview", working, releaseTime, null, null);
            Assert.AreEqual(releaseTime, Field<float>(window, "normalizedTime"));
            var marker = Selection.activeObject;
            Assert.IsInstanceOf<ParryPositionPreview>(marker);
            Call(window, "SelectLaunchPositionPreview", working, .8f, null, null);
            Assert.AreEqual(.8f, Field<float>(window, "normalizedTime"));
            Assert.AreSame(marker, Selection.activeObject);
            Assert.IsFalse(session.IsDirty);
            Vector3 moved = initial + new Vector3(.75f, -.25f, .5f);
            Undo.IncrementCurrentGroup();
            Call(window, "SetLaunchOffset", working, moved);
            Assert.IsTrue(session.IsDirty);
            Assert.AreEqual(initial, saved.LaunchOffset);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo(); Assert.AreEqual(initial, working.LaunchOffset);
            Undo.PerformRedo(); Assert.AreEqual(moved, working.LaunchOffset);
            string windows = JsonUtility.ToJson(skill.ParrySettings);
            Assert.IsTrue(window.TrySaveAllChanges(out string error), error);
            Assert.AreEqual(moved, saved.LaunchOffset);
            Assert.AreEqual(windows, JsonUtility.ToJson(skill.ParrySettings));
            Call(window, "ReleaseTimelineDraft");
            Assert.IsTrue(marker == null);
            var reopened = Session(skill);
            Assert.AreEqual(moved, reopened.Working(saved).LaunchOffset);
        }
        finally { Selection.objects = selection; }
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
        var window = CreateTestWindow();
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
        AddPreviewBone(tool);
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

    [Test] public void VfxCameraShakePreservesUndoSaveAndCueConversions()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var data = entry.CreateAnimationData(); data.lifetimeMode = VfxLifetimeMode.Explicit; data.explicitLifetime = 1f;
        entry.Configure(data);
        string original = EditorJsonUtility.ToJson(skill);
        Undo.IncrementCurrentGroup();
        using (var so = new SerializedObject(entry))
        {
            so.FindProperty("cameraShakeStrength").floatValue = .75f;
            so.FindProperty("cameraShakeDuration").floatValue = .6f;
            so.FindProperty("cameraShakeFrequency").floatValue = 12f;
            so.FindProperty("cameraShakeStrengthMode").enumValueIndex = (int)CameraShakeStrengthMode.Curve;
            so.FindProperty("cameraShakeStrengthCurve").animationCurveValue = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            so.ApplyModifiedProperties();
        }
        Undo.FlushUndoRecordObjects();
        Undo.PerformUndo(); Assert.That(entry.CreateAnimationData().cameraShakeStrength, Is.Zero);
        Undo.PerformRedo(); Assert.That(entry.CreateAnimationData().cameraShakeDuration, Is.EqualTo(.6f));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        var saved = skill.SkillVfxEvents[0];
        Assert.That(saved.cameraShakeStrength, Is.EqualTo(.75f));
        Assert.That(saved.cameraShakeDuration, Is.EqualTo(.6f));
        StringAssert.Contains("cameraShakeDuration: 0.6", System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill)));
        var source = new SkillVfxTimelineSource(skill);
        var cue = source.GetCue(0);
        Assert.That(cue.CameraShakeStrength, Is.EqualTo(.75f));
        Assert.That(cue.CameraShakeDuration, Is.EqualTo(.6f));
        entry.Configure(cue);
        Assert.That(entry.CreateData().cameraShakeDuration, Is.EqualTo(.6f));
        Assert.That(entry.CreateAnimationData().cameraShakeStrength, Is.EqualTo(.75f));
        Assert.That(cue.CameraShakeFrequency, Is.EqualTo(12f));
        Assert.That(entry.CreateData().cameraShakeStrengthMode, Is.EqualTo(CameraShakeStrengthMode.Curve));
        Assert.That(entry.CreateAnimationData().cameraShakeStrengthCurve.Evaluate(.25f), Is.EqualTo(.75f).Within(.0001f));
        var copy = entry.CreateAnimationData(); copy.cameraShakeStrengthCurve.MoveKey(0, new Keyframe(0, 8));
        Assert.That(entry.CreateAnimationData().cameraShakeStrengthCurve.Evaluate(0), Is.EqualTo(1f), "Conversions must copy mutable curves.");
    }

    [Test] public void VfxCameraShakeSnapshotDefaultsDoNotHideAuthoredChanges()
    {
        var cue = new SkillVfxEvent();
        string current = JsonUtility.ToJson(cue);
        string old = current.Replace(",\"cameraShakeStrength\":0.0", "").Replace(",\"cameraShakeDuration\":0.0", "").Replace(",\"cameraShakeDisabled\":false", "");
        var oldData = Newtonsoft.Json.Linq.JObject.Parse(old);
        foreach (var field in new[] { "cameraShakeFrequency", "cameraShakeStrengthMode", "cameraShakeStrengthCurve" }) oldData.Remove(field);
        old = oldData.ToString(Newtonsoft.Json.Formatting.None);
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, current), Is.True);
        cue.cameraShakeStrength = .5f;
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, JsonUtility.ToJson(cue)), Is.False);
        cue.cameraShakeStrength = 0f; cue.cameraShakeDuration = .6f;
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, JsonUtility.ToJson(cue)), Is.False);
        cue.cameraShakeDuration = 0; cue.cameraShakeFrequency = 12;
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, JsonUtility.ToJson(cue)), Is.False);
        cue.cameraShakeFrequency = 0; cue.cameraShakeStrengthMode = CameraShakeStrengthMode.Curve;
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, JsonUtility.ToJson(cue)), Is.False);
        cue.cameraShakeStrengthMode = CameraShakeStrengthMode.Constant; cue.cameraShakeStrengthCurve = AnimationCurve.Linear(0, 1, 1, 0);
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, JsonUtility.ToJson(cue)), Is.False);
        cue.cameraShakeStrengthCurve = null;
        cue.cameraShakeDuration = 0; cue.cameraShakeDisabled = true;
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(old, JsonUtility.ToJson(cue)), Is.False);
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
    [TestCase(false)] [TestCase(true)]
    public void UseSelectionRecoversMissingTargetWithoutSavingOrDiscardingDrafts(bool deleted)
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var original);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        draft.Working(skill).baseDamage += 7;
        parry.timedApproachSeconds += .1f;
        hitbox.MoveMarker(hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart).id, .17f);
        Call(window, "GetSource");
        string parryJson = EditorJsonUtility.ToJson(parry), hitboxJson = EditorJsonUtility.ToJson(hitbox);
        string working = EditorJsonUtility.ToJson(draft.Working(skill)), saved = EditorJsonUtility.ToJson(skill);
        SetAnimationVfxData target = original;
        if (deleted)
        {
            target = Track(new GameObject("Restored character")).AddComponent<SetAnimationVfxData>();
            target.SetTimelineSource(skill, "main");
            Object.DestroyImmediate(original.gameObject);
            Call(window, "HierarchyChanged");
        }
        else Field(window, "authoringTarget", null); // Reference lost after scene recreation.
        var slots = target.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        Field(window, "selectionLocked", true);
        var selected = Selection.objects;
        try
        {
            Selection.activeGameObject = target.gameObject;
            Call(window, "TryUseCurrentSelection", true);
            Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.SameAs(target));
            Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
            Assert.That(Field<SkillHitboxAuthoringSession>(window, "hitboxSession"), Is.SameAs(hitbox));
            Assert.That(Field<DefensiveParryTimelineSession>(window, "parrySession"), Is.SameAs(parry));
            Assert.That(EditorJsonUtility.ToJson(parry), Is.EqualTo(parryJson));
            Assert.That(EditorJsonUtility.ToJson(hitbox), Is.EqualTo(hitboxJson));
            Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(saved), "Use Selection must not save the draft.");
            Assert.That(target.GetComponentsInChildren<SkillVfxAuthoringSlot>(true), Is.EqualTo(slots));
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            Assert.That(skill.baseDamage, Is.EqualTo(draft.Working(skill).baseDamage));
            Assert.That(parry.IsDirty || hitbox.IsDirty || draft.IsDirty, Is.False);
        }
        finally { Selection.objects = selected; }
    }

    [TestCase("source")] [TestCase("entry")] [TestCase("existing")]
    public void MissingTargetRecoveryDoesNotBypassSourceSwitchGuards(string mismatch)
    {
        var skill = WorkspaceSkill(); skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
        var window = Window(skill, out var original);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        parry.timedApproachSeconds += .1f;
        string before = EditorJsonUtility.ToJson(parry);
        var target = Track(new GameObject("Different selection")).AddComponent<SetAnimationVfxData>();
        target.SetTimelineSource(mismatch == "source" ? Skill() : skill, mismatch == "entry" ? "rush.start" : "main");
        if (mismatch != "existing") Field(window, "authoringTarget", null);
        Assert.That((bool)Call(window, "TryRebindMissingAuthoringTarget", target), Is.False);
        Assert.That(Field<SetAnimationVfxData>(window, "authoringTarget"), Is.EqualTo(mismatch == "existing" ? original : null));
        Assert.That(EditorJsonUtility.ToJson(parry), Is.EqualTo(before));
        Assert.That(parry.IsDirty, Is.True);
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
    public System.Collections.IEnumerator ParryInvalidImpactRemainsDraggable()
    {
        var previousFocus = EditorWindow.focusedWindow;
        foreach (bool rush in new[] { false, true })
        {
            var skill = Skill();
            if (rush)
            {
                skill.TargetRush.enabled = true;
                skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
                skill.TargetRush.loopClip = new ClipTransition { Clip = Clip() };
            }
            var window = Window(skill, out _);
            var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
            Call(window, "EnsureParrySession", source);
            var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
            parry.parryEnabled = true; parry.mode = DefensiveParryMode.TimedApproach;
            parry.start = .1f; parry.end = .2f;
            parry.windows = new List<DefensiveParryWindow> {
                new() { startNormalized = .1f, endNormalized = .2f, useImpactMarker = true, impactNormalized = .7f },
                new() { startNormalized = .4f, endNormalized = .5f, hitboxSteps = new[] { 1 } },
                new() { startNormalized = .6f, endNormalized = .7f, hitboxSteps = new[] { 2 } }
            };
            Call(window, "BuildTracks", source);
            var tracks = Field<System.Collections.IList>(window, "tracks");
            int Lane(string kind) => Enumerable.Range(0, tracks.Count).Single(i =>
                tracks[i].GetType().GetField("Kind").GetValue(tracks[i]).ToString() == kind);
            int lane = Lane("Parry"), vfxLane = Lane("Vfx");
            Field(window, "selectedLaneIndex", lane);
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            string sourceBefore = EditorJsonUtility.ToJson(skill);
            string otherWindows = string.Join("|", parry.windows.Skip(1).Select(JsonUtility.ToJson));
            window.titleContent = new GUIContent("Parry Impact recovery test"); window.Show();
            try
            {
                foreach (float width in new[] { 1920f, 850f })
                {
                    window.position = new Rect(40, 40, width, 800); window.Focus(); window.Repaint();
                    yield return null; yield return null;
                    Assert.That(parry.ValidationError, Is.Not.Null, "Reproduce the existing out-of-range Impact draft.");
                    StringAssert.Contains("Window 1", parry.ValidationError);
                    StringAssert.Contains("Window 2 Open", parry.ValidationError);
                    Assert.That(parry.ValidateSave(out _), Is.False, "Invalid drafts cannot be saved.");
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(.7f), "Repainting must not silently repair authored values.");
                    var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
                    var first = rects[draft.IdAt(source, 0)]; var second = rects[draft.IdAt(source, 1)];
                    var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                    Vector2 Point(float time) => offset + new Vector2(
                        first.center.x + (time - .2f) / .5f * (second.center.x - first.center.x),
                        first.center.y + (lane - vfxLane) * 38 - 11);
                    void Drag(float from, float to)
                    {
                        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = Point(from) });
                        window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = Point(to) });
                        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = Point(to) });
                    }
                    Drag(.7f, .3f);
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(.3f).Within(.002),
                        $"An invalid Impact must stay draggable (Rush={rush}, width={width}).");
                    Assert.That(parry.selectedWindow, Is.Zero);
                    Assert.That(parry.ValidationError, Is.Null);
                    Assert.That(parry.ValidateSave(out var error), Is.True, error);
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(.7f), "Undo restores the invalid but editable draft.");
                    Undo.PerformRedo();
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(.3f).Within(.002));
                    Drag(.3f, .05f);
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(parry.EndAt(0)).Within(.002), "Impact cannot precede Close.");
                    Drag(parry.EndAt(0), .8f);
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(parry.ImpactLimit(0)).Within(.002), "Impact cannot pass the next Open.");
                    Assert.That(parry.ValidationError, Is.Null);
                    Assert.That(string.Join("|", parry.windows.Skip(1).Select(JsonUtility.ToJson)), Is.EqualTo(otherWindows));
                    Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(sourceBefore));
                    Assert.That(GUIUtility.hotControl, Is.Zero);
                    // An invalid later window's Impact must remain reachable over an earlier Close.
                    parry.SetImpact(1, true, .2f);
                    Drag(.2f, .56f);
                    Assert.That(parry.selectedWindow, Is.EqualTo(1));
                    Assert.That(parry.windows[1].impactNormalized, Is.EqualTo(17f / 30f).Within(.002));
                    parry.SetImpact(1, false, .7f);
                    parry.SetImpact(0, false, .7f); parry.selectedWindow = 0;
                    Undo.FlushUndoRecordObjects(); Undo.IncrementCurrentGroup();
                    window.Repaint(); yield return null; yield return null;
                    var toggle = Field<Rect>(window, "parryImpactToggleRect");
                    var click = toggle.center + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
                    Assert.That(parry.windows[0].useImpactMarker, Is.True,
                        $"Enable Impact using the actual details toggle (Rush={rush}, width={width}, toggle={toggle}, click={click}).");
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(parry.EndAt(0)), "An invalid stored default starts at Close when enabled.");
                    Assert.That(parry.ValidationError, Is.Null);
                    Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(sourceBefore));
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                    Assert.That(parry.windows[0].useImpactMarker, Is.False, "Enabling remains undoable.");
                    Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(.7f));
                    parry.SetImpact(0, true, .7f);
                }
            }
            finally { if (previousFocus != null) previousFocus.Focus(); }
        }
    }

    public System.Collections.IEnumerator ParryRangeClickSelectsWindow()
    {
        var previousFocus = EditorWindow.focusedWindow;
        foreach (bool rush in new[] { false, true })
        {
            var skill = Skill();
            if (rush)
            {
                skill.TargetRush.enabled = true;
                skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
                skill.TargetRush.loopClip = new ClipTransition { Clip = Clip() };
            }
            var window = Window(skill, out var tool);
            var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
            Call(window, "EnsureParrySession", source);
            var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
            parry.parryEnabled = true; parry.start = .1f; parry.end = .2f;
            parry.windows = new List<DefensiveParryWindow> {
                new() { startNormalized = .1f, endNormalized = .2f },
                new() { startNormalized = .3f, endNormalized = .4f, hitboxSteps = new[] { 1 } },
                new() { startNormalized = .6f, endNormalized = .7f, hitboxSteps = new[] { 2 } }
            };
            Assert.That(parry.ValidationError, Is.Null);
            Call(window, "BuildTracks", source);
            var tracks = Field<System.Collections.IList>(window, "tracks");
            int Lane(string kind) => Enumerable.Range(0, tracks.Count).Single(i =>
                tracks[i].GetType().GetField("Kind").GetValue(tracks[i]).ToString() == kind);
            int lane = Lane("Parry"), vfxLane = Lane("Vfx");
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            string sourceBefore = EditorJsonUtility.ToJson(skill);
            string rangesBefore = string.Join("|", parry.windows.Select(JsonUtility.ToJson));
            window.titleContent = new GUIContent("Parry range selection test"); window.Show();
            try
            {
                foreach (float width in new[] { 1920f, 850f })
                {
                    parry.selectedWindow = 2;
                    window.position = new Rect(40, 40, width, 800); window.Focus(); window.Repaint();
                    yield return null; yield return null;
                    var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
                    var first = rects[draft.IdAt(source, 0)]; var second = rects[draft.IdAt(source, 1)];
                    var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                    Vector2 Point(float time) => offset + new Vector2(
                        first.center.x + (time - .2f) / .5f * (second.center.x - first.center.x),
                        first.center.y + (lane - vfxLane) * 38);
                    foreach (int index in new[] { 0, 1, 2, 0 })
                    {
                        float time = (parry.StartAt(index) + parry.EndAt(index)) * .5f;
                        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = Point(time) });
                        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = Point(time) });
                        window.Repaint(); yield return null;
                        Assert.That(parry.selectedWindow, Is.EqualTo(index), $"Clicking range {index + 1} must select its details (Rush={rush}, width={width}, click={Point(time)}, time={Field<float>(window, "normalizedTime")}, error={parry.ValidationError}, lane={lane}, first={first}).");
                        Assert.That(Field<int>(window, "selectedLaneIndex"), Is.EqualTo(lane));
                        Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(time).Within(.003), "Range selection keeps scrubbing.");
                        Assert.That(Field<int>(window, "parryDragControl"), Is.Zero, "Body clicks must not capture a boundary drag.");
                    }
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = Point(.25f) });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = Point(.25f) });
                    Assert.That(parry.selectedWindow, Is.Zero, "Scrubbing a gap must not select an unrelated window.");
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = Point(.3f) });
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = Point(.32f) });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = Point(.32f) });
                    Assert.That(parry.selectedWindow, Is.EqualTo(1), "Open handles still select and drag their own window.");
                    Assert.That(parry.StartAt(1), Is.EqualTo(10f / 30f).Within(.002));
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                    Assert.That(string.Join("|", parry.windows.Select(JsonUtility.ToJson)), Is.EqualTo(rangesBefore));
                    Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(sourceBefore));
                    Assert.That(GUIUtility.hotControl, Is.Zero);
                }
            }
            finally { if (previousFocus != null) previousFocus.Focus(); }
        }
    }

    public System.Collections.IEnumerator StandardSkillParryDetailsLayoutAndInput()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        parry.parryEnabled = true;
        parry.start = .1f; parry.end = .2f;
        parry.windows = new List<DefensiveParryWindow> {
            new() { startNormalized = .1f, endNormalized = .2f },
            new() { startNormalized = .3f, endNormalized = .4f },
            new() { startNormalized = .6f, endNormalized = .7f }
        };
        parry.selectedWindow = 2;
        Call(window, "BuildTracks", source);
        var tracks = Field<System.Collections.IList>(window, "tracks");
        int lane = Enumerable.Range(0, tracks.Count).Single(i =>
            tracks[i].GetType().GetField("Kind").GetValue(tracks[i]).ToString() == "Parry");
        Field(window, "selectedLaneIndex", lane);
        string sourceBefore = EditorJsonUtility.ToJson(skill);
        string otherWindow = JsonUtility.ToJson(parry.windows[1]);
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("Standard Skill Parry test"); window.Show();
        try
        {
            foreach (var mode in new[] { DefensiveParryMode.Contact, DefensiveParryMode.TimedApproach, DefensiveParryMode.Cooperative })
            foreach (float width in new[] { 1920f, 850f })
            foreach (bool customPosition in new[] { false, true })
            {
                parry.windows[2].customPosition.enabled = customPosition;
                parry.SetMode(mode);
                Field(window, "eventTimeFieldRect", Rect.zero);
                Field(window, "eventPanelScroll", Vector2.zero);
                window.position = new Rect(40, 40, width, 800); window.Focus(); window.Repaint();
                yield return null; yield return null;
                var field = Field<Rect>(window, "eventTimeFieldRect");
                var panel = Field<Rect>(window, "eventPanelRect");
                Assert.That(field.width, Is.GreaterThan(100), $"Standard {mode} must draw Parry settings at {width}px.");
                Assert.That(panel.Contains(field.center), Is.True, $"Close time must be inside the settings panel: {mode}, width={width}, custom={customPosition}, field={field}, panel={panel}.");
                var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                var click = new Vector2(field.xMax - 20, field.center.y) + offset;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
                window.SendEvent(Event.KeyboardEvent("^a"));
                foreach (char c in "0.75") window.SendEvent(new Event { type = EventType.KeyDown, character = c });
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
                Assert.That(parry.EndAt(2), Is.EqualTo(.75f).Within(.001), "Close edit must affect the selected window draft.");
                Assert.That(parry.mode, Is.EqualTo(mode));
                Assert.That(parry.selectedWindow, Is.EqualTo(2));
                Assert.That(JsonUtility.ToJson(parry.windows[1]), Is.EqualTo(otherWindow));
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(sourceBefore), "Settings remain an unsaved draft.");
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(parry.EndAt(2), Is.EqualTo(.7f).Within(.001));
                GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false;
            }
        }
        finally { if (previousFocus != null) previousFocus.Focus(); }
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
            window.position = new Rect(40, 40, 1280, 900); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
            string cueBefore = JsonUtility.ToJson(entry.CreateAnimationData());
            var foldouts = Field<System.Collections.Generic.Dictionary<string, Rect>>(window, "vfxDetailsFoldoutRects");
            var addBefore = Field<Rect>(window, "eventAddEmptyEffectRect");
            foreach (string section in new[] { "Attachment", "CameraShake", "Playback", "Transform" })
            {
                ClickVfxDetailsFoldout(window, entry, section); yield return null; yield return null;
                Assert.That(Field<Rect>(window, "eventAddEmptyEffectRect").y, Is.GreaterThan(addBefore.y), "Expanding must expose the selected category.");
                ClickVfxDetailsFoldout(window, entry, section); yield return null; yield return null;
                Assert.That(Field<Rect>(window, "eventAddEmptyEffectRect").y, Is.EqualTo(addBefore.y).Within(1));
            }
            ClickVfxDetailsFoldout(window, entry, "CameraShake"); yield return null; yield return null;
            ClickVfxDetailsFoldout(window, entry, "Effect"); yield return null; yield return null;
            Assert.That(foldouts.Count, Is.EqualTo(1), "A collapsed effect keeps only its own header.");
            ClickVfxDetailsFoldout(window, entry, "Effect"); yield return null; yield return null;
            Assert.That(Field<System.Collections.Generic.Dictionary<int, Rect>>(window, "cameraShakeVfxToggleRects").ContainsKey(entry.GetInstanceID()), Is.True,
                "Reopening an effect remembers its expanded categories.");
            tool.AddPrefabsToSlot(tool.FindSlot(1), new[] { Prefab() });
            var otherEntry = tool.FindSlot(1).GetComponentInChildren<SkillVfxAuthoringEntry>();
            Field(window, "selectedEventId", draft.IdAt(source, 1));
            window.Repaint(); yield return null; yield return null;
            Assert.That(Field<System.Collections.Generic.Dictionary<int, Rect>>(window, "cameraShakeVfxToggleRects").ContainsKey(otherEntry.GetInstanceID()), Is.True,
                "Switching VFX events retains the lane's open categories.");
            Field(window, "selectedEventId", draft.IdAt(source, 0));
            window.Repaint(); yield return null; yield return null;
            ClickVfxDetailsFoldout(window, entry, "CameraShake"); yield return null; yield return null;
            Assert.That(JsonUtility.ToJson(entry.CreateAnimationData()), Is.EqualTo(cueBefore), "Foldouts only change window presentation.");
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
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

    static void ClickVfxDetailsFoldout(SkillAnimationVfxEditorWindow window, SkillVfxAuthoringEntry entry, string section)
    {
        var rect = Field<System.Collections.Generic.Dictionary<string, Rect>>(window, "vfxDetailsFoldoutRects")[entry.GetInstanceID() + ":" + section];
        var point = new Vector2(rect.x + 8, rect.center.y) + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
        window.Repaint();
    }

    SkillDefinition WorkspaceSkill()
    {
        var skill = Skill();
        skill.castPointNormalized = .05f; // Arm StandardSkill payload before the first hit.
        var payload = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>()); payload.name = "Workspace payload";
        AssetDatabase.AddObjectToAsset(payload, skill); skill.payload = CompositeSkillFixture.Wrap(skill, payload);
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
    GameObject RuntimeBoneModel(string name)
    {
        var model = Track(new GameObject(name)); model.SetActive(false); model.AddComponent<Animator>();
        var root = new GameObject("root"); root.transform.SetParent(model.transform, false);
        var bone = new GameObject("c_traj"); bone.transform.SetParent(root.transform, false);
        return PrefabUtility.SaveAsPrefabAsset(model, folder + "/" + name + ".prefab");
    }
    CharacteContext RuntimeBoneActor(string name, bool nested = true)
    {
        var actor = Track(new GameObject(name)); actor.SetActive(false);
        var ctx = actor.AddComponent<PlayerContext>();
        var modelRoot = new GameObject("VisualModel"); modelRoot.transform.SetParent(actor.transform, false);
        var modules = nested ? new GameObject("Modules") : actor;
        if (nested) modules.transform.SetParent(actor.transform, false);
        ctx.Visual = modules.AddComponent<CharacterVisualController>();
        Field(ctx.Visual, "_ctx", ctx); Field(ctx.Visual, "modelRoot", modelRoot.transform);
        // This is a placeholder, not the dynamically built model's Animator.
        ctx.Visual.animator = modules.AddComponent<Animator>();
        ctx.baseStats = Track(ScriptableObject.CreateInstance<CharacterStats>());
        ctx.baseStats.CharacterPrefab = RuntimeBoneModel(name + "Model");
        AssetDatabase.CreateAsset(ctx.baseStats, folder + "/" + name + "Stats.asset");
        return ctx;
    }
    void AddPreviewBone(SetAnimationVfxData tool)
    {
        tool.gameObject.AddComponent<Animator>();
        var root = new GameObject("root"); root.transform.SetParent(tool.transform, false);
        new GameObject("c_traj").transform.SetParent(root.transform, false);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NewVfxUsesAnimatorRootBoneInWorldSpace(bool empty)
    {
        Window(Skill(), out var tool);
        AddPreviewBone(tool);
        var bone = tool.transform.Find("root");
        bone.SetLocalPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(0, 35, 0));
        var slot = tool.FindSlot(0);
        if (empty) tool.AddEmptyEntryToSlot(slot);
        else tool.AddPrefabsToSlot(slot, new[] { Prefab() });

        var entry = slot.GetComponentInChildren<SkillVfxAuthoringEntry>();
        Assert.That(entry.AnimationAnchor, Is.EqualTo(AnimationVfxAnchor.GenericBone));
        Assert.That(entry.CustomAnchorPath, Is.EqualTo("root"));
        Assert.That(entry.AnimationAnchorMode, Is.EqualTo(AnimationVfxAnchorMode.WorldSpace));
        Assert.That(slot.transform.parent, Is.SameAs(bone));
        Assert.That(entry.GetPlacementTransform().position, Is.EqualTo(bone.position));
        Assert.That(Quaternion.Angle(entry.GetPlacementTransform().rotation, bone.rotation), Is.LessThan(.01f));
    }
    [TestCase(false)] [TestCase(true)]
    public void SaveAllRuntimeBonesRejectPreviewOnlyPathAndKeepDraft(bool timingOnly)
    {
        var skill = WorkspaceSkill();
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        if (timingOnly)
        {
            payload.HitboxLayout.Groups[0].AnchorPath = "root/c_traj";
            EditorUtility.SetDirty(payload); AssetDatabase.SaveAssetIfDirty(payload);
        }
        var window = Window(skill, out var preview); AddPreviewBone(preview);
        var actor = RuntimeBoneActor("RealCaster"); Field(window, "runtimeBoneCharacter", actor.gameObject);
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var timeline = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        timeline.Working(skill).castPointNormalized = .06f;
        if (!timingOnly) hitbox.payloads[0].hitboxLayout.Groups[0].AnchorPath = "root/c_traj";
        Assert.That(hitbox.IsDirty, Is.EqualTo(!timingOnly));
        string saved = EditorJsonUtility.ToJson(payload), draft = JsonUtility.ToJson(hitbox);
        string timing = EditorJsonUtility.ToJson(timeline.Working(skill));
        string actorJson = EditorJsonUtility.ToJson(actor), visualJson = EditorJsonUtility.ToJson(actor.Visual);
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        StringAssert.Contains("Shared", error); StringAssert.Contains("RealCaster", error);
        StringAssert.Contains("CasterRoot 'root/c_traj'", error); StringAssert.Contains("AnimatorRoot", error);
        Assert.That(EditorJsonUtility.ToJson(payload), Is.EqualTo(saved));
        Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(draft));
        Assert.That(EditorJsonUtility.ToJson(timeline.Working(skill)), Is.EqualTo(timing));
        Assert.That(EditorJsonUtility.ToJson(actor), Is.EqualTo(actorJson));
        Assert.That(EditorJsonUtility.ToJson(actor.Visual), Is.EqualTo(visualJson));
        hitbox.payloads[0].hitboxLayout.Groups[0].Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot;
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(payload.HitboxLayout.Groups[0].Anchor, Is.EqualTo(SkillHitboxLayoutData.AnchorSpace.AnimatorRoot));
    }
    [TestCase(false)] [TestCase(true)]
    public void RuntimeBonesUseActualDynamicAndPreplacedModels(bool nested)
    {
        var actor = RuntimeBoneActor("Caster", nested);
        var group = new SkillHitboxLayoutData.HitBoxGroupData { Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot, AnchorPath = "root/c_traj" };
        Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out var error), Is.True, error);
        group.AnchorPath = "PreviewOnly";
        Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out error), Is.False);
        StringAssert.Contains("CasterModel", error);
        var model = Track(Object.Instantiate(actor.baseStats.CharacterPrefab, actor.Visual.ModelRoot));
        model.name = "StalePreview";
        group.Anchor = SkillHitboxLayoutData.AnchorSpace.CasterRoot;
        group.AnchorPath = "VisualModel/StalePreview/root/c_traj";
        Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out _), Is.False, "BuildModel destroys this child.");
        group.AnchorPath = "VisualModel/CasterModel(Clone)/root/c_traj";
        Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out error), Is.True, error);
        Field(actor.Visual, "buildModelAutomatically", false);
        group.AnchorPath = "VisualModel/StalePreview/root/c_traj";
        Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out error), Is.True, error);
        group.Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot; group.AnchorPath = "root/c_traj";
        Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out error), Is.True, error);
        Assert.That(SkillHitboxGroup.TryResolveAnchor(group.Anchor, group.AnchorPath, actor.transform, actor, out _), Is.True);
    }
    [Test]
    public void RuntimeBoneDependencyCacheTracksVariantsBindingsMovesAndDeletes()
    {
        var skill = WorkspaceSkill(); var otherSkill = Skill();
        var actor = RuntimeBoneActor("CachedCaster"); actor.baseStats.chainAttackSkill = skill;
        EditorUtility.SetDirty(actor.baseStats); AssetDatabase.SaveAssetIfDirty(actor.baseStats);
        string basePath = folder + "/Caster.prefab", variantPath = folder + "/Variant.prefab", nestedPath = folder + "/Nested.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(actor.gameObject, basePath);
        var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
        var variant = PrefabUtility.SaveAsPrefabAsset(instance, variantPath);
        Object.DestroyImmediate(instance); Object.DestroyImmediate(actor.gameObject);
        var wrapper = Track(new GameObject("NestedCaster"));
        PrefabUtility.InstantiatePrefab(variant, wrapper.transform);
        PrefabUtility.SaveAsPrefabAsset(wrapper, nestedPath); Object.DestroyImmediate(wrapper);
        HashSet<string> Paths(SkillDefinition selected)
        {
            var issues = new List<string>();
            var found = SkillHitboxRuntimeAnchorValidation.FindCharacters(selected, null, null, issues);
            Assert.That(issues, Is.Empty);
            return found.Select(AssetDatabase.GetAssetPath).Where(path => path.StartsWith(folder + "/", StringComparison.Ordinal)).ToHashSet();
        }
        Assert.That(Paths(skill), Is.EquivalentTo(new[] { basePath, variantPath, nestedPath }), "An immediate lookup must finish pending imports, including variants and nested owners.");
        int reads = SkillHitboxPrefabDependencyIndex.DependencyReadCount;
        Assert.That(Paths(skill), Is.EquivalentTo(new[] { basePath, variantPath, nestedPath }));
        Assert.That(SkillHitboxPrefabDependencyIndex.DependencyReadCount, Is.EqualTo(reads), "A warm Save must not reread every prefab's dependencies.");

        var ctx = prefab.GetComponent<CharacteContext>();
        ctx.baseStats.chainAttackSkill = otherSkill;
        EditorUtility.SetDirty(ctx.baseStats); AssetDatabase.SaveAssetIfDirty(ctx.baseStats);
        Assert.That(Paths(skill), Is.Empty, "CharacterStats bindings are read afresh, not cached with the dependency graph.");
        Assert.That(Paths(otherSkill), Is.EquivalentTo(new[] { basePath, variantPath, nestedPath }));

        var replacement = RuntimeBoneActor("ReplacementCaster"); replacement.baseStats.chainAttackSkill = skill;
        EditorUtility.SetDirty(replacement.baseStats); AssetDatabase.SaveAssetIfDirty(replacement.baseStats);
        var newStats = replacement.baseStats; Object.DestroyImmediate(replacement.gameObject);
        var contents = PrefabUtility.LoadPrefabContents(basePath);
        try
        {
            contents.GetComponent<CharacteContext>().baseStats = newStats;
            PrefabUtility.SaveAsPrefabAsset(contents, basePath);
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
        Assert.That(Paths(otherSkill), Is.Empty);
        Assert.That(Paths(skill), Is.EquivalentTo(new[] { basePath, variantPath, nestedPath }), "Reimporting a base must update inherited dependencies too.");
        string movedPath = folder + "/MovedCaster.prefab";
        Assert.That(AssetDatabase.MoveAsset(basePath, movedPath), Is.Empty);
        Assert.That(Paths(skill), Is.EquivalentTo(new[] { movedPath, variantPath, nestedPath }));
        Assert.That(AssetDatabase.DeleteAsset(nestedPath), Is.True);
        Assert.That(AssetDatabase.DeleteAsset(variantPath), Is.True);
        Assert.That(Paths(skill), Is.EquivalentTo(new[] { movedPath }), "Deleted owners cannot linger in the cache.");
    }

    [Test]
    public void RuntimeBoneDependencyCacheStillRejectsAChangedRuntimeModel()
    {
        var skill = WorkspaceSkill();
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        payload.HitboxLayout.Groups[0].Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot;
        payload.HitboxLayout.Groups[0].AnchorPath = "root/c_traj";
        EditorUtility.SetDirty(payload); AssetDatabase.SaveAssetIfDirty(payload);
        var actor = RuntimeBoneActor("CachedModelCaster"); actor.baseStats.chainAttackSkill = skill;
        EditorUtility.SetDirty(actor.baseStats); AssetDatabase.SaveAssetIfDirty(actor.baseStats);
        string modelPath = AssetDatabase.GetAssetPath(actor.baseStats.CharacterPrefab);
        var casterPrefab = PrefabUtility.SaveAsPrefabAsset(actor.gameObject, folder + "/Caster.prefab"); Object.DestroyImmediate(actor.gameObject);
        var window = Window(skill, out _);
        Field(window, "runtimeBoneCharacter", casterPrefab);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        var contents = PrefabUtility.LoadPrefabContents(modelPath);
        try
        {
            Object.DestroyImmediate(contents.transform.Find("root/c_traj").gameObject);
            PrefabUtility.SaveAsPrefabAsset(contents, modelPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
        var draft = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var hit = draft.Windows(draft.payloads[0])[0]; draft.MoveMarker(hit.Start.id, .11f);
        string before = EditorJsonUtility.ToJson(skill);
        Assert.That(window.TrySaveAllChanges(out error), Is.False, "Cached discovery must still revalidate the model on every Save.");
        StringAssert.Contains("c_traj", error); StringAssert.Contains("Caster.prefab", error);
        Assert.That(draft.IsDirty, Is.True); Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
    }

    [Test]
    public void SaveAllRuntimeBonesRequireActualCharacterBinding()
    {
        var window = Window(WorkspaceSkill(), out var preview); AddPreviewBone(preview);
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        hitbox.payloads[0].hitboxLayout.Groups[0].AnchorPath = "root/c_traj";
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        StringAssert.Contains("Assign Runtime Character", error);
    }
    [Test]
    public void SaveAllRuntimeBonesChecksTestRoomOverrideAndEveryBoundPrefab()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var preview); AddPreviewBone(preview);
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        hitbox.payloads[0].hitboxLayout.Groups[0].AnchorPath = "root/c_traj";
        var actor = RuntimeBoneActor("LoadoutCaster"); actor.baseStats.chainAttackSkill = skill;
        EditorUtility.SetDirty(actor.baseStats); AssetDatabase.SaveAssetIfDirty(actor.baseStats);
        var prefab = PrefabUtility.SaveAsPrefabAsset(actor.gameObject, folder + "/LoadoutCaster.prefab");
        Object.DestroyImmediate(actor.gameObject); // Discovery must load the asset, not rely on a scene actor.
        var testActor = RuntimeBoneActor("TestRoomCaster");
        var roomObject = Track(new GameObject("RuntimeBoneRoom")); roomObject.SetActive(false);
        var room = roomObject.AddComponent<DefensiveParryTestHarness>();
        room.chargeSkill = skill; room.rectorPrefab = testActor.gameObject;
        // Runtime-owner validation is explicitly selected; the default scope is
        // the Timeline Character and intentionally does not scan other loadouts.
        Field(window, "runtimeBoneCharacter", testActor.gameObject);
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        StringAssert.Contains("LoadoutCaster.prefab", error); StringAssert.Contains("TestRoomCaster", error);
        Assert.That(Field<GameObject>(window, "runtimeBoneCharacter"), Is.SameAs(testActor.gameObject));
    }
    [Test]
    public void SaveAllRuntimeBonesChecksRushStartBeforeHitboxSessionOpens()
    {
        var skill = RushWorkspaceSkill(); var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        payload.HitboxLayout.Groups[0].AnchorPath = "root/c_traj";
        EditorUtility.SetDirty(payload); AssetDatabase.SaveAssetIfDirty(payload);
        var window = Window(skill, out var preview); AddPreviewBone(preview);
        Call(window, "TrySwitchTimelineMode", skill, SkillTargetRushSettings.StartEntry);
        Call(window, "ReleaseHitboxSession"); Call(window, "GetSource");
        Assert.That(Field<SkillHitboxAuthoringSession>(window, "hitboxSession"), Is.Null);
        Field(window, "runtimeBoneCharacter", RuntimeBoneActor("RushCaster").gameObject);
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        StringAssert.Contains("RushCaster", error); StringAssert.Contains("CasterRoot 'root/c_traj'", error);
    }
    [Test]
    public void RuntimeBonePickerUsesActualPrefabModelAndChangesAnchorOnlyOnConfirm()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var preview); AddPreviewBone(preview);
        new GameObject("PreviewOnly").transform.SetParent(preview.transform, false);
        var actor = RuntimeBoneActor("PickerCaster");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var draft = hitbox.payloads[0]; var group = draft.hitboxLayout.Groups[0];
        group.AnchorPath = "root/c_traj"; // The preview-only CasterRoot bug.
        string before = JsonUtility.ToJson(hitbox), saved = JsonUtility.ToJson(draft.source);
        var bone = actor.baseStats.CharacterPrefab.transform.Find("root/c_traj");
        var picker = SkillHitboxBonePickerWindow.Open(hitbox, preview, draft, group, null, actor.gameObject);
        try
        {
            Assert.That(Field<Transform>(picker, "root"), Is.SameAs(actor.baseStats.CharacterPrefab.transform));
            Assert.That(EditorUtility.IsPersistent(Field<Transform>(picker, "root")), Is.True);
            Assert.That(Field<Transform[]>(picker, "bones").Any(t => t.name == "PreviewOnly"), Is.False);
            Field(picker, "selected", bone);
            Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(before));
            Assert.That(picker.ApplySelection(), Is.True);
            Assert.That(group.Anchor, Is.EqualTo(SkillHitboxLayoutData.AnchorSpace.AnimatorRoot));
            Assert.That(group.AnchorPath, Is.EqualTo("root/c_traj"));
            Assert.That(SkillHitboxRuntimeAnchorValidation.TryResolve(actor, group, out var error), Is.True, error);
            Assert.That(JsonUtility.ToJson(draft.source), Is.EqualTo(saved));
            Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(before));
        }
        finally { if (picker != null) picker.Close(); }
    }
    [Test]
    public void RuntimeBonePickerNeverFallsBackToPreviewAndRejectsChangedModel()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var preview); AddPreviewBone(preview);
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession"); var draft = hitbox.payloads[0]; var group = draft.hitboxLayout.Groups[0];
        var picker = SkillHitboxBonePickerWindow.Open(hitbox, preview, draft, group, null);
        try
        {
            Assert.That(Field<Transform>(picker, "root"), Is.SameAs(preview.PreviewAnimator.transform));
            picker.SelectCharacter(null); // Choose runtime character; no implicit preview fallback.
            Assert.That(Field<Transform>(picker, "root"), Is.Null);
            Field(picker, "selected", preview.transform.Find("root/c_traj"));
            Assert.That(picker.ApplySelection(), Is.False);
        }
        finally { if (picker != null) picker.Close(); }
        var actor = RuntimeBoneActor("ChangingCaster");
        picker = SkillHitboxBonePickerWindow.Open(hitbox, preview, draft, group, null, actor.gameObject);
        string before = JsonUtility.ToJson(hitbox);
        try
        {
            Field(picker, "selected", actor.baseStats.CharacterPrefab.transform.Find("root/c_traj"));
            actor.baseStats.CharacterPrefab = RuntimeBoneModel("ReplacementModel");
            Assert.That(picker.ApplySelection(), Is.False);
            Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(before));
        }
        finally { if (picker != null) picker.Close(); }
    }
    [Test]
    public void RuntimeBonePickerDropRejectsPreviewAndForeignBones()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var preview); AddPreviewBone(preview);
        var actor = RuntimeBoneActor("DropCaster"); var foreign = RuntimeBoneActor("ForeignCaster");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession"); var draft = hitbox.payloads[0]; var group = draft.hitboxLayout.Groups[0];
        string before = JsonUtility.ToJson(hitbox);
        foreach (var bone in new[] { preview.transform.Find("root/c_traj"), foreign.baseStats.CharacterPrefab.transform.Find("root/c_traj") })
            Assert.That(SkillHitboxTimelineAdapter.AssignDroppedBone(hitbox, preview, draft, group, new Object[] { bone }, actor.gameObject), Is.False);
        Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(before));
        var actual = actor.baseStats.CharacterPrefab.transform.Find("root/c_traj");
        Assert.That(SkillHitboxTimelineAdapter.AssignDroppedBone(hitbox, preview, draft, group, new Object[] { actual }, actor.gameObject), Is.True);
        Assert.That(group.Anchor, Is.EqualTo(SkillHitboxLayoutData.AnchorSpace.AnimatorRoot));
        Assert.That(group.AnchorPath, Is.EqualTo("root/c_traj"));
        Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(before));
    }
    [Test]
    public void RuntimeBonePickerAmbiguousCharactersRequireExplicitChoice()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var preview); AddPreviewBone(preview);
        var first = RuntimeBoneActor("FirstCaster"); var second = RuntimeBoneActor("SecondCaster");
        first.baseStats.chainAttackSkill = second.baseStats.chainAttackSkill = skill;
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession"); var draft = hitbox.payloads[0]; var group = draft.hitboxLayout.Groups[0];
        GameObject selectedActor = null;
        var picker = SkillHitboxBonePickerWindow.Open(hitbox, preview, draft, group, null, null, actor => selectedActor = actor);
        try
        {
            Assert.That(Field<Transform>(picker, "root"), Is.SameAs(preview.PreviewAnimator.transform));
            picker.SelectCharacter(null); // Runtime mode must not choose the first discovered actor.
            Assert.That(Field<Transform>(picker, "root"), Is.Null);
            picker.SelectCharacter(second);
            Field(picker, "selected", second.baseStats.CharacterPrefab.transform.Find("root/c_traj"));
            Assert.That(picker.ApplySelection(), Is.True);
            Assert.That(selectedActor, Is.SameAs(second.gameObject));
        }
        finally { if (picker != null) picker.Close(); }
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

    static GenericMenu.MenuFunction GroupMenuAction(GenericMenu menu, string label)
    {
        var items = (System.Collections.IEnumerable)typeof(GenericMenu).GetField("m_MenuItems", Hidden).GetValue(menu);
        var item = items.Cast<object>().SingleOrDefault(i => ((GUIContent)i.GetType().GetField("content").GetValue(i)).text == label);
        return item == null ? null : (GenericMenu.MenuFunction)item.GetType().GetField("func").GetValue(item);
    }

    [Test]
    public void GroupRemovalAffectsOnlyClickedHitAndSupportsUndoRedo()
    {
        var skill = WorkspaceSkill(); string source = EditorJsonUtility.ToJson(skill.payload);
        var session = Track(SkillHitboxAuthoringSession.Create(skill)); var draft = session.payloads[0];
        session.AddWindow(draft, .85f, .95f);
        using (var so = new SerializedObject(session))
        {
            var steps = so.FindProperty("payloads").GetArrayElementAtIndex(0).FindPropertyRelative("steps");
            var keys = steps.GetArrayElementAtIndex(2).FindPropertyRelative("groupKeys"); keys.arraySize = 1;
            keys.GetArrayElementAtIndex(0).stringValue = "Shared";
            steps.GetArrayElementAtIndex(1).FindPropertyRelative("groupKeys").GetArrayElementAtIndex(0).stringValue = "sHaReD";
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        draft = session.payloads[0];
        var adapter = new SkillHitboxTimelineAdapter(); var windows = session.Windows(draft);
        string hit = windows[1].Start.id, before = JsonUtility.ToJson(session), geometry = JsonUtility.ToJson(draft.hitboxLayout);
        var action = GroupMenuAction(adapter.CreateGroupMenu(session, draft, 0, hit), "Remove Group from This Hit");
        Assert.That(action, Is.Not.Null);
        // A menu callback must retain its clicked Hit, even if selection changes.
        adapter.SelectHit(session, windows[0].Start.id, false); action();
        draft = session.payloads[0];
        Assert.That(draft.steps[0].GroupKeys, Is.EqualTo(new[] { "Shared" }));
        Assert.That(draft.steps[1].GroupKeys, Is.Empty);
        Assert.That(draft.steps[2].GroupKeys, Is.EqualTo(new[] { "Shared" }));
        Assert.That(JsonUtility.ToJson(draft.hitboxLayout), Is.EqualTo(geometry));
        Assert.That(adapter.Workspace.hitId, Is.EqualTo(hit)); Assert.That(adapter.GroupIndex, Is.EqualTo(-1));
        Assert.That(session.Windows(draft).Select(w => (w.Start.time, w.End.time)), Is.EqualTo(windows.Select(w => (w.Start.time, w.End.time))));
        string after = JsonUtility.ToJson(session); action();
        Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after), "Repeated callback must not reassign the group.");
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(source));
        Assert.That(session.Validate().Any(i => i.Contains("has no group keys")), Is.True, "Empty Hit still requires an assignment before saving.");
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        Undo.PerformRedo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after));
    }

    [Test]
    public void GroupRemovalKeepsLastGeometryUntilUnusedDeletion()
    {
        var skill = WorkspaceSkill(); string source = EditorJsonUtility.ToJson(skill.payload);
        var session = Track(SkillHitboxAuthoringSession.Create(skill)); var adapter = new SkillHitboxTimelineAdapter();
        var ids = session.Windows(session.payloads[0]).Select(w => w.Start.id).ToArray();
        foreach (string id in ids)
            GroupMenuAction(adapter.CreateGroupMenu(session, session.payloads[0], 0, id), "Remove Group from This Hit")();
        Assert.That(session.payloads[0].steps.All(s => s.GroupKeys.Count == 0), Is.True);
        Assert.That(session.payloads[0].hitboxLayout.Groups.Count, Is.EqualTo(1));
        Assert.That(adapter.GroupUsers(session, session.payloads[0], "Shared"), Is.Empty);
        var menu = adapter.CreateGroupMenu(session, session.payloads[0], 0, null);
        Assert.That(GroupMenuAction(menu, "Remove Group from This Hit"), Is.Null);
        string before = JsonUtility.ToJson(session);
        GroupMenuAction(menu, "Delete Unused Group")();
        Assert.That(session.payloads[0].hitboxLayout.Groups, Is.Empty);
        Assert.That(session.Windows(session.payloads[0]).Count, Is.EqualTo(2), "Deleting unused geometry does not delete Hits.");
        string after = JsonUtility.ToJson(session);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        Undo.PerformRedo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(source));
    }

    [Test]
    public void GroupRemovalUnusedMenuCannotDeleteNewlyAssignedGeometry()
    {
        var session = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill())); var adapter = new SkillHitboxTimelineAdapter();
        var draft = session.payloads[0]; var groups = draft.hitboxLayout.Groups.ToList();
        groups.Add(JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(JsonUtility.ToJson(groups[0])));
        groups[1].GroupKey = "Unused"; draft.hitboxLayout.ReplaceGroups(groups);
        var delete = GroupMenuAction(adapter.CreateGroupMenu(session, draft, 1, null), "Delete Unused Group");
        using (var so = new SerializedObject(session))
        {
            var keys = so.FindProperty("payloads").GetArrayElementAtIndex(0).FindPropertyRelative("steps")
                .GetArrayElementAtIndex(0).FindPropertyRelative("groupKeys");
            keys.arraySize++; keys.GetArrayElementAtIndex(keys.arraySize - 1).stringValue = "Unused";
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        string before = JsonUtility.ToJson(session); delete();
        Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        Assert.That(GroupMenuAction(adapter.CreateGroupMenu(session, session.payloads[0], 1, null), "Delete Unused Group"), Is.Null);
    }

    [Test]
    public void GroupRemovalSavesOnlySelectedAssignmentAndCanBeReused()
    {
        var skill = WorkspaceSkill(); var session = Track(SkillHitboxAuthoringSession.Create(skill));
        var adapter = new SkillHitboxTimelineAdapter(); string hit = session.Windows(session.payloads[0])[1].Start.id;
        adapter.SelectHit(session, hit, false); adapter.CreateGroupForHit(session, SkillHitboxLayoutData.HitBoxType.Sphere);
        string other = session.payloads[0].hitboxLayout.Groups[1].GroupKey;
        var source = skill.Component<PrefabHitboxSkillPayloadDef>();
        string original = EditorJsonUtility.ToJson(source);
        GroupMenuAction(adapter.CreateGroupMenu(session, session.payloads[0], 0, hit), "Remove Group from This Hit")();
        Assert.That(EditorJsonUtility.ToJson(source), Is.EqualTo(original));
        Assert.That(session.Save(out string error), Is.True, error);
        session.Reload();
        Assert.That(source.Steps[0].GroupKeys, Is.EqualTo(new[] { "Shared" }));
        Assert.That(source.Steps[1].GroupKeys, Is.EqualTo(new[] { other }));
        Assert.That(source.HitboxLayout.Groups.Count, Is.EqualTo(2));
        hit = session.Windows(session.payloads[0])[1].Start.id;
        var assign = GroupMenuAction(adapter.CreateHitMenu(session, session.payloads[0], hit), "Assign Groups/Shared");
        Assert.That(assign, Is.Not.Null); assign();
        Assert.That(session.payloads[0].steps[1].GroupKeys, Does.Contain("Shared"));
        Assert.That(source.Steps[1].GroupKeys, Is.EqualTo(new[] { other }), "Reassignment remains a draft until Save.");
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
    [TestCase(false)] [TestCase(true)]
    public void HitboxPickerOffersEveryRushPhaseAndKeepsDraft(bool withStats)
    {
        var skill = WorkspaceSkill(); skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip() };
        var window = Window(skill, out var tool);
        Call(window, "SetSourceSelection", skill, "rush.start");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        Field(window, "hitboxMode", true);
        if (withStats)
        {
            var stats = Track(ScriptableObject.CreateInstance<CharacterStats>());
            stats.chainAttackSkill = skill;
            Field(window, "hitboxModelStats", stats);
        }
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        parry.timedApproachSeconds += .1f;
        string pending = EditorJsonUtility.ToJson(parry), saved = EditorJsonUtility.ToJson(skill);
        Call(window, "RefreshHitboxChoices"); Call(window, "RefreshHitboxChoices");
        var choices = Field<List<SkillHitboxCharacterSetup.Attack>>(window, "hitboxAttacks").Where(a => a.Source == skill).ToList();
        Assert.That(choices.Select(a => a.EntryId), Is.EquivalentTo(new[] { "rush.start", "rush.loop", "main" }));
        Assert.That(choices.Single(a => a.EntryId == "main").Label, Does.EndWith(" — Hit"));
        Assert.That(choices.All(a => !a.Label.Contains(" — Hit — Hit")), Is.True);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("rush.start"), "Refreshing choices must not change the selected phase.");
        var selected = choices.Single(a => a.EntryId == "main");
        Call(window, "SetSourceSelection", selected.Source, selected.EntryId);
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureHitboxChoices");
        Assert.That(source.EntryId, Is.EqualTo("main"));
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(Field<SkillHitboxAuthoringSession>(window, "hitboxSession"), Is.SameAs(hitbox));
        Assert.That(Field<DefensiveParryTimelineSession>(window, "parrySession"), Is.SameAs(parry));
        Assert.That(hitbox.payloads, Is.Not.Empty); Assert.That(hitbox.markers, Is.Not.Empty);
        Assert.That(EditorJsonUtility.ToJson(parry), Is.EqualTo(pending));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(saved));
        Assert.That(Field<List<SkillHitboxCharacterSetup.Attack>>(window, "hitboxAttacks").Count(a => a.Source == skill), Is.EqualTo(3));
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
    [Test] public void HitboxParryBindingAddUndoAndSaveShareTheTimelineDraft()
    {
        var skill = WorkspaceSkill();
        skill.defensiveParry = new SkillDefensiveParrySettings { enabled = true, mode = DefensiveParryMode.TimedApproach,
            windows = new[] { new DefensiveParryWindow { startNormalized = .03f, endNormalized = .08f, useImpactMarker = true, impactNormalized = .1f, hitboxSteps = new[] { 0 } } } };
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _); var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        string hits = JsonUtility.ToJson(hitbox), original = EditorJsonUtility.ToJson(skill);
        panel.SelectHit(hitbox, hitbox.payloads[0].startIds[1], false);
        Call(window, "SyncHitboxParrySelection"); Call(window, "AddHitboxParry");
        Assert.That(parry.WindowCount, Is.EqualTo(2));
        Assert.That(parry.windows[1].hitboxSteps, Is.EqualTo(new[] { 1 }));
        Assert.That(parry.ValidationError, Is.Null);
        Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(hits), "Adding Parry must not move any Hit or modify geometry.");
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(parry.WindowCount, Is.EqualTo(1));
        Call(window, "AddHitboxParry");
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(parry.IsDirty, Is.False); Assert.That(skill.ParrySettings.windows[1].hitboxSteps, Is.EqualTo(new[] { 1 }));
        Assert.That(skill.ParrySettings.windows[1].startNormalized, Is.EqualTo(parry.StartAt(1)));
        // A single window may bind several numbered Hit steps; selection must preserve that relationship.
        parry.RemoveWindow(1); parry.windows[0].hitboxSteps = new[] { 0, 1 };
        foreach (var id in hitbox.payloads[0].startIds)
        {
            panel.SelectHit(hitbox, id, false); Call(window, "SyncHitboxParrySelection");
            Assert.That(parry.selectedWindow, Is.Zero);
        }
        Field(window, "hitboxMode", false); Call(window, "GetSource"); Call(window, "EnsureParrySession", source);
        Assert.That(Field<DefensiveParryTimelineSession>(window, "parrySession"), Is.SameAs(parry));
        Assert.That(parry.windows[0].hitboxSteps, Is.EqualTo(new[] { 0, 1 }));
    }

    [Test] public void HitboxParryCrossPhaseImpactKeepsOwningRangeAndHitTimes()
    {
        var skill = RushWorkspaceSkill();
        skill.defensiveParry = new SkillDefensiveParrySettings { enabled = true, mode = DefensiveParryMode.TimedApproach,
            windows = new[] { new DefensiveParryWindow { phase = SkillAnimationPhase.Loop, startNormalized = .2f, endNormalized = .4f,
                useImpactMarker = true, impactPhase = DefensiveParryImpactPhase.Hit, impactNormalized = .65f, hitboxSteps = new[] { 1 } } } };
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _); Call(window, "EnsureParrySession", Call(window, "GetSource"));
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession"); string before = JsonUtility.ToJson(hits);
        Call(window, "SetHitboxParryTime", 0, 2, .7f);
        Assert.That(parry.StartAt(0), Is.EqualTo(.2f)); Assert.That(parry.EndAt(0), Is.EqualTo(.4f));
        Assert.That(parry.windows[0].phase, Is.EqualTo(SkillAnimationPhase.Loop));
        Assert.That(parry.windows[0].ImpactPhase, Is.EqualTo(SkillAnimationPhase.Hit));
        Assert.That(parry.windows[0].impactNormalized, Is.EqualTo(.7f));
        Assert.That(parry.ValidationError, Is.Null); Assert.That(JsonUtility.ToJson(hits), Is.EqualTo(before));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.ParrySettings.windows[0].ImpactPhase, Is.EqualTo(SkillAnimationPhase.Hit));
    }

    public System.Collections.IEnumerator HitboxParryLayoutDragAndFields()
    {
        var skill = WorkspaceSkill();
        skill.defensiveParry = new SkillDefensiveParrySettings { enabled = true, mode = DefensiveParryMode.TimedApproach,
            windows = new[] {
                new DefensiveParryWindow { startNormalized = .03f, endNormalized = .08f, useImpactMarker = true, impactNormalized = .1f, hitboxSteps = new[] { 0 } },
                new DefensiveParryWindow { startNormalized = .3f, endNormalized = .4f, useImpactMarker = true, impactNormalized = .6f, hitboxSteps = new[] { 1 } } } };
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _); Field(window, "hitboxMode", true); Field(window, "selectionLocked", true);
        Call(window, "EnsureParrySession", Call(window, "GetSource"));
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        var viewport = Field<AnimationTimelineViewport>(window, "viewport");
        var rects = Field<Dictionary<string, Rect>>(window, "hitboxParryRects");
        string hits = JsonUtility.ToJson(hitbox), original = EditorJsonUtility.ToJson(skill);
        panel.SelectHit(hitbox, hitbox.payloads[0].startIds[1], false); panel.Workspace.hitExpanded = false;
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("Hitbox Parry UI test"); window.Show();
        try
        {
            foreach (float width in new[] { 1920f, 850f })
            {
                window.position = new Rect(40, 40, width, 900); viewport.zoom = 2; viewport.start = .2f;
                window.Focus(); window.Repaint(); yield return null; yield return null;
                Assert.That(parry.selectedWindow, Is.EqualTo(1));
                var row = rects["track"];
                Assert.That(rects["open:1"].center.x, Is.EqualTo(viewport.ToPixel(row, .3f)).Within(1), "Allow screen-pixel rounding at display DPI.");
                Assert.That(rects["impact:1"].yMax, Is.LessThan(rects["close:1"].yMin), "Impact must remain draggable when it shares Close time.");
                foreach (string handle in new[] { "open", "close", "impact" })
                {
                    var start = rects[handle + ":1"].center - window.position.position;
                    var end = start + Vector2.right * (row.width / viewport.Span / 30f);
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = start });
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = end });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = end });
                    float expected = (handle == "open" ? .3f : handle == "close" ? .4f : .6f) + 1f / 30;
                    float actual = handle == "open" ? parry.StartAt(1) : handle == "close" ? parry.EndAt(1) : parry.windows[1].impactNormalized;
                    Assert.That(actual, Is.EqualTo(expected).Within(.001), handle + " at " + width);
                    Assert.That(JsonUtility.ToJson(hitbox), Is.EqualTo(hits));
                    Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                    window.Repaint(); yield return null; yield return null;
                }
                foreach (var input in new[] { (key: "Open:seconds", text: "0.334", expected: 10f / 30), (key: "Open:frame", text: "11", expected: 11f / 30) })
                {
                    var field = rects[input.key];
                    var click = new Vector2(field.xMax - 20, field.center.y) - window.position.position;
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
                    window.SendEvent(Event.KeyboardEvent("^a")); foreach (char c in input.text) window.SendEvent(new Event { type = EventType.KeyDown, character = c });
                    window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
                    Assert.That(parry.StartAt(1), Is.EqualTo(input.expected).Within(.001), input.key + " at " + width);
                    Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false;
                    window.Repaint(); yield return null; yield return null;
                }
            }
        }
        finally { if (previousFocus != null) previousFocus.Focus(); }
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
            panel.SelectHit(session, first, false);
            window.position = new Rect(40, 40, 1500, 1050); window.Focus(); window.Repaint();
            yield return null; yield return null;
            string initialDraft = JsonUtility.ToJson(session);
            var hitDetails = panel.Workspace.DetailsFor(session.payloads[0].source, first);
            foreach (var pair in new[] { ("timing", "hitTiming"), ("groups", "hitGroups"), ("damage", "hitDamage"),
                ("knockback", "hitKnockback"), ("impactVfx", "hitImpactVfx"), ("cameraShake", "hitCameraShake") })
            {
                var field = hitDetails.GetType().GetField(pair.Item1);
                bool wasOpen = (bool)field.GetValue(hitDetails);
                ClickHitDetailsFoldout(window, panel, pair.Item2); yield return null; yield return null;
                Assert.That((bool)field.GetValue(hitDetails), Is.EqualTo(!wasOpen), pair.Item1);
                ClickHitDetailsFoldout(window, panel, pair.Item2); yield return null; yield return null;
                Assert.That((bool)field.GetValue(hitDetails), Is.EqualTo(wasOpen), pair.Item1);
            }
            ClickHitDetailsFoldout(window, panel, "hitCameraShake"); yield return null; yield return null;
            panel.SelectHit(session, second, false); window.Repaint(); yield return null; yield return null;
            Assert.That(panel.CameraShakeToggleRect.height, Is.GreaterThan(0), "Switching Hits retains the lane's open categories.");
            panel.SelectHit(session, first, false); window.Repaint(); yield return null; yield return null;
            Assert.That(panel.CameraShakeToggleRect.height, Is.GreaterThan(0), "Returning to a Hit restores its open category.");
            Field(window, "hitboxMode", false); Field(window, "selectedEventId", "hit:" + first); Field(window, "selectedLaneIndex", -1);
            window.Repaint(); yield return null; yield return null;
            Assert.That(panel.CameraShakeToggleRect.height, Is.GreaterThan(0), "Animation / VFX shares the selected Hit's foldout preferences.");
            ClickHitDetailsFoldout(window, panel, "hitCameraShake"); yield return null; yield return null;
            Field(window, "hitboxMode", true); window.Repaint(); yield return null; yield return null;
            Assert.That(panel.CameraShakeToggleRect.height, Is.Zero);
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(initialDraft), "Folding categories must not create authoring changes.");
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
                click = new Vector2(timeline.x+100+(timeline.width-112)*.15f,timeline.y+62+SkillAnimationVfxEditorWindow.HitboxParryTrackHeight)-window.position.position;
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
            // Resize through the real end handle; multiple mouse events stay one Undo.
            var hitBeforeDrag = session.Windows(session.payloads[0])[0];
            float endBeforeDrag = hitBeforeDrag.End.time;
            var dragViewport = Field<AnimationTimelineViewport>(window, "viewport");
            bool snapBeforeDrag = dragViewport.snap;
            dragViewport.snap = false;
            var dragRect = panel.TimelineScreenRect;
            var edge = new Vector2(dragRect.x + 100 + (dragRect.width - 112) * endBeforeDrag + 4,
                dragRect.y + 62 + SkillAnimationVfxEditorWindow.HitboxParryTrackHeight) - window.position.position;
            var destination = edge + Vector2.right * ((dragRect.width - 112) * .1f);
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = edge });
            window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = edge + Vector2.right * 2 });
            Assert.That(session.markers.Find(m => m.id == hitBeforeDrag.End.id).time,
                Is.EqualTo(endBeforeDrag + 2f / (dragRect.width - 112)).Within(.00001), "Off-center edge grabs must not jump to the pointer.");
            window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = destination });
            window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = destination });
            Assert.That(session.markers.Find(m => m.id == hitBeforeDrag.End.id).time, Is.EqualTo(endBeforeDrag + .1f).Within(.00001));
            dragViewport.snap = true;
            destination += Vector2.right * ((dragRect.width - 112) * .1f);
            window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = destination, modifiers = EventModifiers.Shift });
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = destination });
            Assert.That(panel.IsDragging, Is.False);
            Assert.That(session.markers.Find(m => m.id == hitBeforeDrag.End.id).time, Is.EqualTo(endBeforeDrag + .11f).Within(.00001), "Shift changes sensitivity without a jump and bypasses frame snap.");
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Call(window, "HitboxUndoChanged");
            Assert.That(session.markers.Find(m => m.id == hitBeforeDrag.End.id).time, Is.EqualTo(endBeforeDrag).Within(.001));
            Undo.PerformRedo(); Call(window, "HitboxUndoChanged");
            Assert.That(session.markers.Find(m => m.id == hitBeforeDrag.End.id).time, Is.EqualTo(endBeforeDrag + .11f).Within(.00001));
            dragViewport.snap = snapBeforeDrag;
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));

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

    static void ClickHitDetailsFoldout(SkillAnimationVfxEditorWindow window, SkillHitboxTimelineAdapter panel, string key)
    {
        var rect = panel.WorkspaceRects[key];
        var point = new Vector2(rect.x + 8, rect.center.y) - window.position.position;
        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
        window.Repaint();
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
        AddPreviewBone(tool);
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
    [Test] public void DashFlareAtPlayheadSavesOneShotAboveCaster()
    {
        var skill = Skill();
        var window = Window(skill, out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var menu = new GenericMenu();
        Call(window, "AddTimelineEventContextItem", menu, source, CombatTimelineEventName.Vfx, .4f, false, 0f);
        var insert = GroupMenuAction(menu, "VFX/DashFlare");
        Assert.That(insert, Is.Not.Null);
        insert();
        string MarkerLabel(int index)
        {
            var marker = Call(window, "FindTimelineEvent", index);
            return (string)marker.GetType().GetField("DisplayName").GetValue(marker);
        }
        Assert.That(MarkerLabel(1), Is.EqualTo("DashFlare"), "The inserted marker must be named before Save All.");
        Assert.That(MarkerLabel(0), Is.EqualTo("Vfx 1 (Empty)"));
        Assert.That(source.MarkerCount, Is.EqualTo(3));
        Assert.That(skill.SkillVfxEvents, Is.Empty);
        Assert.That(tool.FindSlot(1).GetComponentsInChildren<SkillVfxAuthoringEntry>(true), Has.Length.EqualTo(1));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        var saved = skill.SkillVfxEvents.Single();
        Assert.That(saved.cueIndex, Is.EqualTo(1));
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[1], Is.EqualTo(.4f).Within(.001f));
        Assert.That(saved.prefab, Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Data/DefensiveParry/DashFlare.prefab")));
        Assert.That(saved.action, Is.EqualTo(SkillVfxAction.OneShot));
        Assert.That(saved.anchor, Is.EqualTo(SkillVfxAnchor.CasterRoot));
        Assert.That(saved.localPosition, Is.EqualTo(Vector3.up * 2.6f));
        Call(window, "BuildTimelineEvents", Call(window, "GetSource"));
        Assert.That(MarkerLabel(1), Is.EqualTo("DashFlare"));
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

    static void CompactEventArrays(AnimancerEvent.Sequence.Serializable events)
    {
        // The serializer subscription may be reset by a preceding Play Mode run.
        typeof(AnimancerEvent.Sequence.Serializable).GetMethod("CompactArrays", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(events, null);
    }

    [Test] public void SaveAllAfterEmptyCallbackCompactionKeepsPendingHitboxAndParry()
    {
        var skill = WorkspaceSkill();
        SkillAnimationVfxEditorWindow window;
        IAnimationVfxTimelineSource source;
        SkillHitboxAuthoringSession hitbox;
        var compact = typeof(AnimancerEvent.Sequence.Serializable).GetProperty("DisableCompactArrays", BindingFlags.Static | BindingFlags.NonPublic);
        bool previous = (bool)compact.GetValue(null);
        try
        {
            compact.SetValue(null, true);
            skill.skillClip.SerializedEvents.Callbacks = new IInvokable[skill.skillClip.SerializedEvents.NormalizedTimes.Length];
            // Both Timeline and Hitbox must capture the pre-compaction baseline.
            window = Window(skill, out _);
            source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
            hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
            compact.SetValue(null, false);
            CompactEventArrays(skill.skillClip.SerializedEvents);
        }
        finally { compact.SetValue(null, previous); }
        Assert.That(skill.skillClip.SerializedEvents.Callbacks, Is.Empty);
        string sourceBefore = EditorJsonUtility.ToJson(skill);
        hitbox.MoveMarker(hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart).id, .15f);
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        parry.AddParry(); parry.SetRange(0, .08f, .14f);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Record(source, "Edit Cast Point"); source.SetPointValue(.07f);
        string hitboxBefore = EditorJsonUtility.ToJson(hitbox), parryBefore = EditorJsonUtility.ToJson(parry);
        Assert.That(hitbox.HasConflict(), Is.False, "Empty callback padding is not an external edit.");
        Assert.That(draft.HasConflict, Is.False, "The whole-asset Timeline baseline must also tolerate compaction.");
        Assert.That(hitbox.ValidateSave(), Is.Empty);
        Assert.That(EditorJsonUtility.ToJson(hitbox), Is.EqualTo(hitboxBefore), "Conflict checks must not rewrite the draft or its baseline.");
        Assert.That(EditorJsonUtility.ToJson(parry), Is.EqualTo(parryBefore));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(sourceBefore));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.15f).Within(.0001f));
        Assert.That(skill.castPointNormalized, Is.EqualTo(.07f).Within(.0001f));
        Assert.That(skill.ParrySettings.windowStartNormalized, Is.EqualTo(.08f).Within(.0001f));
        Assert.That(hitbox.IsDirty, Is.False); Assert.That(parry.IsDirty, Is.False); Assert.That(draft.IsDirty, Is.False);
    }

    [Test] public void EmptyCallbackCompactionDoesNotDirtyTimelineOrRewriteSource()
    {
        var skill = Skill();
        var compact = typeof(AnimancerEvent.Sequence.Serializable).GetProperty("DisableCompactArrays", BindingFlags.Static | BindingFlags.NonPublic);
        bool previous = (bool)compact.GetValue(null);
        AnimationTimelineDraftSession draft;
        try
        {
            compact.SetValue(null, true);
            skill.skillClip.SerializedEvents.Callbacks = new IInvokable[3];
            draft = Session(skill);
            compact.SetValue(null, false);
            CompactEventArrays(skill.skillClip.SerializedEvents);
        }
        finally { compact.SetValue(null, previous); }
        string before = EditorJsonUtility.ToJson(skill), disk = System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill));
        string baseline = Field<List<AnimationTimelineDraftSession.Owner>>(draft, "owners")[0].baseline;
        Assert.That(draft.HasConflict, Is.False);
        Assert.That(draft.IsDirty, Is.False, "Padding alone must not show Unsaved or cause an asset write.");
        Assert.That(draft.Validate(), Is.Empty);
        Assert.That(Field<List<AnimationTimelineDraftSession.Owner>>(draft, "owners")[0].baseline, Is.EqualTo(baseline));
        Assert.That(draft.Commit(out string error), Is.True, error);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill)), Is.EqualTo(disk));
    }

    [Test] public void EmptyCallbackCompactionStillDetectsRealExternalEdits()
    {
        var skill = WorkspaceSkill();
        var events = skill.skillClip.SerializedEvents;
        var callback = new Callback { value = "saved callback" };
        var compact = typeof(AnimancerEvent.Sequence.Serializable).GetProperty("DisableCompactArrays", BindingFlags.Static | BindingFlags.NonPublic);
        bool previous = (bool)compact.GetValue(null);
        SkillHitboxAuthoringSession hitbox;
        AnimationTimelineDraftSession timeline;
        try
        {
            compact.SetValue(null, true);
            events.Callbacks = new IInvokable[events.NormalizedTimes.Length]; events.Callbacks[1] = callback;
            hitbox = Track(SkillHitboxAuthoringSession.Create(skill));
            timeline = Session(skill);
            compact.SetValue(null, false);
            CompactEventArrays(skill.skillClip.SerializedEvents);
        }
        finally { compact.SetValue(null, previous); }
        Assert.That(events.Callbacks.Length, Is.EqualTo(2));
        string draftBefore = EditorJsonUtility.ToJson(hitbox);
        void Check(bool expected, string reason = null)
        {
            Assert.That(hitbox.HasConflict(), Is.EqualTo(expected), reason);
            Assert.That(timeline.HasConflict, Is.EqualTo(expected), reason);
            Assert.That(timeline.Validate().Count > 0, Is.EqualTo(expected), reason);
        }
        Check(false);
        callback.value = "external edit"; Check(true); callback.value = "saved callback";
        Check(false);
        events.Callbacks[0] = callback; events.Callbacks[1] = null;
        Check(true, "Moving a real callback remains a conflict.");
        events.Callbacks = new IInvokable[] { null, callback };
        Check(false);
        float firstTime = events.NormalizedTimes[0];
        events.NormalizedTimes[0] = firstTime + .01f; Check(true); events.NormalizedTimes[0] = firstTime;
        Check(false);
        skill.skillClip.Speed = 2f; Check(true); skill.skillClip.Speed = 1f;
        Check(false);
        var clip = skill.skillClip.Clip; skill.skillClip.Clip = Clip(); Check(true); skill.skillClip.Clip = clip;
        Check(false);
        var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
        var originalRoot = skill.payload;
        skill.payload = null; Check(true, "Payload identity remains significant.");
        skill.payload = originalRoot; Check(false);
        payload.HitboxLayout.Groups[0].Shapes[0].Size = Vector3.one * 2;
        Check(true, "Payload changes still block Save All.");
        string external = EditorJsonUtility.ToJson(payload);
        Assert.That(timeline.Commit(out _), Is.False);
        Assert.That(EditorJsonUtility.ToJson(payload), Is.EqualTo(external));
        Assert.That(EditorJsonUtility.ToJson(hitbox), Is.EqualTo(draftBefore));
    }

    [TestCase("start")] [TestCase("loop")] [TestCase("cutscene")]
    public void EmptyCallbackCompactionHandlesNestedClipsWithoutIgnoringEdits(string entry)
    {
        var skill = Skill();
        var transition = new ClipTransition { Clip = Clip() };
        if (entry == "start") skill.TargetRush.startClip = transition;
        else if (entry == "loop") skill.TargetRush.loopClip = transition;
        else skill.CutsceneDef.characterCutsceneClip = transition;
        transition.SerializedEvents = new AnimancerEvent.Sequence.Serializable();
        transition.SerializedEvents.AddEvent(.2f, name: Name(CombatTimelineEventName.Vfx));
        var compact = typeof(AnimancerEvent.Sequence.Serializable).GetProperty("DisableCompactArrays", BindingFlags.Static | BindingFlags.NonPublic);
        bool previous = (bool)compact.GetValue(null);
        AnimationTimelineDraftSession draft;
        try
        {
            compact.SetValue(null, true); transition.SerializedEvents.Callbacks = new IInvokable[2];
            draft = Session(skill);
        }
        finally { compact.SetValue(null, previous); }
        EditorJsonUtility.ToJson(skill);
        Assert.That(draft.HasConflict, Is.False); Assert.That(draft.IsDirty, Is.False);
        transition.Speed = 2f; Assert.That(draft.HasConflict, Is.True);
        Assert.That(draft.Commit(out _), Is.False);
        transition.Speed = 1f; Assert.That(draft.HasConflict, Is.False);
        transition.SerializedEvents.Callbacks = new IInvokable[] { null, new Callback { value = "real end callback" } };
        Assert.That(draft.HasConflict, Is.True);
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
    [Test] public void InspectorEditsRefreshCleanTimelineWithoutChangingVfxSlotsOrUndoHistory()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "EnsureParrySession", source);
        var slots = tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true);
        string disk = System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill));
        for (int i = 0; i < 3; i++)
        {
            Undo.IncrementCurrentGroup();
            using var serialized = new SerializedObject(skill);
            serialized.FindProperty("baseDamage").floatValue = 41 + i;
            serialized.ApplyModifiedProperties();
            Undo.FlushUndoRecordObjects();
            int group = Undo.GetCurrentGroup();
            Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.False);
            Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group), "Refresh must not record scene Undo.");
            var refreshed = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            Assert.That(refreshed.Working(skill).baseDamage, Is.EqualTo(41 + i));
            Assert.That(refreshed.IsDirty || refreshed.HasConflict, Is.False);
            Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringSlot>(true), Is.EqualTo(slots));
        }
        Undo.PerformUndo();
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.False);
        Assert.That(skill.baseDamage, Is.EqualTo(42));
        Undo.PerformRedo();
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.False);
        Assert.That(skill.baseDamage, Is.EqualTo(43));
        Assert.That(System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(skill)), Is.EqualTo(disk), "Refresh does not save the source.");
    }

    [Test] public void CleanTimelineFollowsSourceTimingAndSaveUndoRedoWithoutInspector()
    {
        var skill = Skill(); var window = Window(skill, out _);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Move(draft.Source(), 0, .4f);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Undo.PerformUndo();
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.2f));
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.False);
        Undo.PerformRedo();
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.4f));
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.False);
        draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Move(source, 0, .5f);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.5f));
        draft.Move(draft.Source(), 0, .6f);
        window.DiscardChanges();
        Assert.That(((IAnimationVfxTimelineSource)Call(window, "GetSource")).Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.5f));
    }

    [TestCase("timing")] [TestCase("audio")] [TestCase("hitbox")] [TestCase("parry")] [TestCase("vfx")]
    public void InspectorSourceRefreshPreservesEveryPendingDraft(string section)
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        Call(window, "EnsureParrySession", source);
        switch (section)
        {
            case "timing": draft.Working(skill).skillClip.Speed = 1.5f; break;
            case "audio": ((IAnimationAudioTimelineSource)source).AudioTrack.cues.Add(new AnimationAudioCue { normalizedTime = .3f }); break;
            case "hitbox": Field<SkillHitboxAuthoringSession>(window, "hitboxSession").markers[0].time += .01f; break;
            case "parry": Field<DefensiveParryTimelineSession>(window, "parrySession").timedApproachSeconds += .1f; break;
            case "vfx": tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() }); break;
        }
        string working = EditorJsonUtility.ToJson(draft.Working(skill));
        var entries = tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
        skill.baseDamage += 1;
        string external = EditorJsonUtility.ToJson(skill);
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.True, section);
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(true), Is.EqualTo(entries));
        Assert.That(window.TrySaveAllChanges(out _), Is.False);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(external));
    }

    [Test] public void InspectorRefreshesComboChildAndKeepsOwnerBinding()
    {
        var child = WorkspaceSkill(); var combo = Skill(); combo.comboEnabled = true;
        typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo,
            new List<SkillComboStep> { new SkillComboStep(child, "child", Vector2.zero, false) });
        var window = Window(child, out var tool);
        Call(window, "SetSourceSelection", combo, "child"); Call(window, "GetSource");
        child.baseDamage = 47;
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(child), Is.False);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        Assert.That(draft.root, Is.SameAs(combo));
        Assert.That(draft.Working(child).baseDamage, Is.EqualTo(47));
        Assert.That(tool.TimelineSourceAsset, Is.SameAs(combo));
        Assert.That(tool.TimelineEntryId, Is.EqualTo("child"));
    }

    [Test] public void InspectorRefreshRetainsConflictingVfxHierarchyForExplicitResolution()
    {
        var skill = Skill(); var prefab = Prefab();
        var saved = AnimationVfxTimelineSourceFactory.Create(skill, "main");
        saved.ReplaceCues(new[] { new AnimationVfxCue { cueIndex = 0, prefab = prefab } });
        var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var entries = tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
        saved.ReplaceCues(new[] { new AnimationVfxCue { cueIndex = 0, prefab = prefab, localPosition = Vector3.right } });
        Assert.That(SkillAnimationVfxEditorWindow.HasInspectorDraft(skill), Is.True);
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(tool.GetComponentsInChildren<SkillVfxAuthoringEntry>(true), Is.EqualTo(entries));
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
    public void MeleeApproachDraft()
    {
        var child = Skill(); var combo = Skill(); combo.comboEnabled = true;
        Field(combo, "comboSteps", new List<SkillComboStep> {
            new(child, "first", Vector2.zero, false), new(child, "second", Vector2.zero, false) });
        EditorUtility.SetDirty(combo); AssetDatabase.SaveAssetIfDirty(combo);
        string childBefore = EditorJsonUtility.ToJson(child);
        var draft = Session(combo, "second");
        var source = draft.Source();
        var settings = AnimationTimelineDraftSession.GetComboSource(source);
        Undo.IncrementCurrentGroup();
        draft.Record(source, "Test approach distances");
        settings.SetApproach(new Vector2(.1f, .5f), .8f, 1.4f);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(AnimationTimelineDraftSession.GetComboSource(draft.Source()).ApproachMaxDistance, Is.Zero);
        Undo.PerformRedo(); source = draft.Source();
        var lane = source.Lanes.Single(l => l.Label == SkillComboVfxTimelineSource.ApproachLabel);
        lane.SetRangeValue(source, new Vector2(.2f, .6f));
        Assert.That(combo.ComboSteps[1].approachMaxDistance, Is.Zero);
        Assert.That(draft.Commit(out var error), Is.True, error);
        var reopened = Session(combo, "second").Source();
        settings = AnimationTimelineDraftSession.GetComboSource(reopened);
        Assert.That(settings.ApproachMaxDistance, Is.EqualTo(.8f));
        Assert.That(settings.ApproachStopDistance, Is.EqualTo(1.4f));
        Assert.That(reopened.Lanes.Single(l => l.Label == SkillComboVfxTimelineSource.ApproachLabel).GetRangeValue(reopened),
            Is.EqualTo(new Vector2(.2f, .6f)));
        Assert.That(combo.ComboSteps[0].approachWindowN, Is.EqualTo(Vector2.zero));
        Assert.That(combo.ComboSteps[0].approachMaxDistance, Is.Zero);
        Assert.That(EditorJsonUtility.ToJson(child), Is.EqualTo(childBefore));
    }

    public System.Collections.IEnumerator MeleeApproachFields()
    {
        var combo = PlayerParryCombo();
        var window = Window(combo, out var target);
        target.SetTimelineSource(combo, "guard-step");
        Call(window, "GetSource");
        Field(window, "selectionLocked", true);
        window.Show(); window.position = new Rect(40, 40, 1280, 900); window.Focus(); window.Repaint();
        yield return null; yield return null;
        var tracks = Field<System.Collections.IEnumerable>(window, "tracks").Cast<object>();
        int index = tracks.ToList().FindIndex(t => (string)t.GetType().GetField("Label").GetValue(t) == "Melee Approach");
        Assert.That(index, Is.GreaterThanOrEqualTo(0));
        Call(window, "SelectRange", index, 0);
        window.Repaint(); yield return null; yield return null;
        Rect rect = Field<Rect>(window, "meleeApproachFirstFieldRect");
        Assert.That(rect.width, Is.GreaterThan(0f));
        var point = new Vector2(rect.xMax - 16, rect.center.y) + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        foreach (var input in new[] { "0.75", "1.25", "3", "8" })
        {
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            window.SendEvent(Event.KeyboardEvent("^a"));
            foreach (char c in input) window.SendEvent(new Event { type = EventType.KeyDown, character = c });
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
            point.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            yield return null;
        }
        Assert.That(combo.ComboSteps[0].approachMaxDistance, Is.Zero, "Save All owns persistence.");
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        var step = combo.ComboSteps[0];
        float frames = step.executionSkill.skillClip.Clip.length * step.executionSkill.skillClip.Clip.frameRate;
        Assert.That(step.approachMaxDistance, Is.EqualTo(.75f));
        Assert.That(step.approachStopDistance, Is.EqualTo(1.25f));
        Assert.That(step.approachWindowN.x * frames, Is.EqualTo(3).Within(.001f));
        Assert.That(step.approachWindowN.y * frames, Is.EqualTo(8).Within(.001f));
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
        skill.payload = CompositeSkillFixture.Wrap(skill, payload); AssetDatabase.AddObjectToAsset(payload, skill);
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
    [TestCase(true, SkillHitPreblendMode.PlayHit, .5f)]
    [TestCase(true, SkillHitPreblendMode.HoldFirstPose, 0f)]
    [TestCase(false, SkillHitPreblendMode.PlayHit, 0f)]
    public void RushHitboxTimingGuideUsesSpeedAndTravelClamp(bool enabled, SkillHitPreblendMode mode, float arrival)
    {
        var skill = RushWorkspaceSkill(); skill.skillClip.Speed = 2f;
        skill.TargetRush.travelDuration = .25f; skill.TargetRush.hitBlendLeadTime = .5f;
        skill.TargetRush.hitPreBlend = enabled; skill.TargetRush.hitPreblendMode = mode;
        Assert.That(SkillHitboxTimingGuide.TryCreate(skill, out var guide), Is.True);
        Assert.That(guide.Arrival, Is.EqualTo(arrival));
        Assert.That(guide.AllowsStart(guide.MinimumStart), Is.True, "Coincident Cast Point arms the payload first.");
        Assert.That(guide.MinimumStart, Is.EqualTo(skill.GetCastPointNormalized()), "Arrival is informative, not a gameplay limit.");
        Assert.That(guide.AllowsStart(guide.MinimumStart + .001f), Is.True);
        skill.TargetRush.enabled = false;
        Assert.That(SkillHitboxTimingGuide.TryCreate(skill, out _), Is.False, "Do not apply Rush rules to shared melee skills.");
    }

    [Test] public void RushHitboxTimingGuideReadsUnsavedMarkersAndSupportsUndo()
    {
        var skill = RushWorkspaceSkill();
        skill.TargetRush.hitPreBlend = true; skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .025f;
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        string before = EditorJsonUtility.ToJson(skill), payloadBefore = EditorJsonUtility.ToJson(skill.payload);
        var marker = hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart);
        hitbox.MoveMarker(marker.id, .02f);
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "RefreshHitboxTimingGuide", source);
        Assert.That(Field<List<string>>(window, "hitboxTimingIssues"), Has.Some.Contains("after Cast Point"));
        hitbox.MoveMarker(marker.id, .1f); source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Undo.IncrementCurrentGroup();
        Call(window, "SetHitboxTiming", source, .15f, .025f);
        Call(window, "RefreshHitboxTimingGuide", source);
        Assert.That(Field<List<string>>(window, "hitboxTimingIssues"), Has.Some.Contains("after Cast Point"));
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        Assert.That(error, Does.Contain("after Cast Point"));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(payloadBefore));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Call(window, "RefreshHitboxTimingGuide", source);
        Assert.That(Field<List<string>>(window, "hitboxTimingIssues"), Is.Empty);
        Undo.PerformRedo();
        Assert.That(draft.Working(skill).castPointNormalized, Is.EqualTo(.15f));
        Call(window, "SetHitboxTiming", source, .075f, .025f);
        Call(window, "RefreshHitboxTimingGuide", source);
        Assert.That(Field<List<string>>(window, "hitboxTimingIssues"), Is.Empty);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.castPointNormalized, Is.EqualTo(.075f));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(payloadBefore));
    }

    public System.Collections.IEnumerator RushHitboxTimingGuideLayout()
    {
        var skill = RushWorkspaceSkill();
        skill.TargetRush.hitPreBlend = true; skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .15f;
        skill.castPointNormalized = .15f;
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _); Field(window, "hitboxMode", true); Field(window, "selectionLocked", true);
        string before = EditorJsonUtility.ToJson(skill);
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("Hitbox timing guide test"); window.Show();
        try
        {
            foreach (var size in new[] { new Vector2(850, 700), new Vector2(1280, 720), new Vector2(1920, 983) })
            {
                window.position = new Rect(40, 40, size.x, size.y); window.Focus(); window.Repaint();
                yield return null; yield return null;
                var notice = Field<Rect>(window, "hitboxTimingNoticeRect");
                var details = Field<Rect>(window, "hitboxDetailsRect");
                Assert.That(notice.height, Is.GreaterThan(20));
                Assert.That(notice.yMax, Is.LessThan(size.y));
                Assert.That(details.height, Is.GreaterThan(100), "Timing notice must leave usable workspace space.");
                Assert.That(details.width, Is.GreaterThan(300));
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
            }
            var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
            Call(window, "SetHitboxTiming", source, .05f, .025f);
            window.Repaint(); yield return null; yield return null;
            Assert.That(Field<Rect>(window, "hitboxTimingNoticeRect").height, Is.Zero);
            Assert.That(Field<List<string>>(window, "hitboxTimingIssues"), Is.Empty);
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        }
        finally
        {
            Call(window, "ReleaseHitboxSession"); Call(window, "ReleaseParrySession"); Call(window, "ReleaseTimelineDraft");
            Field(window, "authoringTarget", null); Call(window, "UpdateAuthoringDirtyState");
            window.Close(); if (previousFocus != null) previousFocus.Focus();
        }
    }

    [TestCase("main")]
    [TestCase("rush.start")]
    [TestCase("rush.loop")]
    public void RushHitboxSaveRejectsMarkersBeforeArrival(string entry)
    {
        var skill = RushWorkspaceSkill();
        skill.TargetRush.hitPreBlend = true;
        skill.TargetRush.hitPreblendMode = SkillHitPreblendMode.PlayHit;
        skill.TargetRush.hitBlendLeadTime = .05f;
        skill.castPointNormalized = .075f;
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out _);
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var marker = hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart);
        hitbox.MoveMarker(marker.id, .025f);
        hitbox.payloads[0].hitboxLayout.Groups[0].Shapes[0].Size = Vector3.one * 2f;
        if (entry != "main") Assert.That((bool)Call(window, "TrySwitchTimelineMode", skill, entry), Is.True);
        string before = EditorJsonUtility.ToJson(skill);
        string payloadBefore = EditorJsonUtility.ToJson(skill.payload);
        Assert.That(window.TrySaveAllChanges(out var error), Is.False);
        Assert.That(error, Does.Contain("HitStart").And.Contain("after Cast Point"));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(payloadBefore));
        Assert.That(hitbox.IsDirty, Is.True);
        hitbox.MoveMarker(marker.id, .09f);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.skillClip.Events.Any(e => Mathf.Approximately(e.normalizedTime, .09f)), Is.True);
        Assert.That((skill.Component<PrefabHitboxSkillPayloadDef>()).HitboxLayout.Groups[0].Shapes[0].Size, Is.EqualTo(Vector3.one * 2f));
    }

    [Test] public void RushPhasesSaveTogetherAndKeepHitboxMarkersInHit()
    {
        var skill = WorkspaceSkill();
        skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
        var loop = Clip(); var settings = AnimationUtility.GetAnimationClipSettings(loop);
        settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(loop, settings);
        skill.TargetRush.loopClip = new ClipTransition { Clip = loop };
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var window = Window(skill, out var tool);
        var main = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        Assert.That(hitbox, Is.Not.Null);
        var hitStart = hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart);
        hitbox.MoveMarker(hitStart.id, .15f);
        Assert.That((bool)Call(window, "TrySwitchTimelineMode", skill, "rush.start"), Is.True);
        var start = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        int hitCount = hitbox.markers.Count;
        Call(window, "AddEventAtPlayhead", start, CombatTimelineEventName.HitStart, false);
        Assert.That(hitbox.markers.Count, Is.EqualTo(hitCount));
        Assert.That(start.Transition.Events.Count, Is.Zero);
        Field(window, "normalizedTime", .3f);
        Call(window, "AddEventAtPlayhead", start, CombatTimelineEventName.Vfx, false);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Record(start, "Rush audio");
        ((IAnimationAudioTimelineSource)start).AudioTrack.cues.Add(new AnimationAudioCue { action = AnimationAudioCue.Action.StopLoop, loopKey = "travel" });
        Assert.That((bool)Call(window, "TrySwitchTimelineMode", skill, "rush.loop"), Is.True);
        var loopSource = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Call(window, "AddEventAtPlayhead", loopSource, CombatTimelineEventName.Vfx, false);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.TargetRush.startClip.Events.Count, Is.EqualTo(1));
        Assert.That(skill.TargetRush.loopClip.Events.Count, Is.EqualTo(1));
        Assert.That(skill.TargetRush.startAudio.cues.Count, Is.EqualTo(1));
        Assert.That(skill.TargetRush.loopAudio.cues, Is.Empty);
        Assert.That(skill.skillClip.Events.Any(e => Mathf.Approximately(e.normalizedTime, .15f)), Is.True);
        string saved = EditorJsonUtility.ToJson(skill);
        Call(window, "AddEventAtPlayhead", loopSource, CombatTimelineEventName.Vfx, false);
        window.DiscardChanges();
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(saved));
    }
    SkillDefinition RushWorkspaceSkill()
    {
        var skill = WorkspaceSkill(); skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip(), Speed = 2, SerializedEvents = new AnimancerEvent.Sequence.Serializable() };
        skill.TargetRush.startClip.SerializedEvents.AddEvent(.2f, name: Name(CombatTimelineEventName.Vfx));
        skill.TargetRush.startClip.SerializedEvents.AddEvent(.7f, name: Name(CombatTimelineEventName.Vfx));
        var loop = Clip(); var settings = AnimationUtility.GetAnimationClipSettings(loop);
        settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(loop, settings);
        skill.TargetRush.loopClip = new ClipTransition { Clip = loop };
        skill.TargetRush.loopAudio.cues.Add(new AnimationAudioCue { normalizedTime = .3f, action = AnimationAudioCue.Action.StopLoop, loopKey = "travel" });
        EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        return skill;
    }

    [Test] public void RushTravelEstimateUsesClipSpeedAndIgnoresPreviewCycleCount()
    {
        var skill = RushWorkspaceSkill(); skill.TargetRush.travelDuration = .25f;
        skill.TargetRush.loopClip.Speed = 2f;
        Assert.That(TargetRushTimelineTiming.TryCreate(skill, skill.TargetRush.loopClip, out var timing), Is.True);
        Assert.That(timing.CycleSeconds, Is.EqualTo(.5f));
        Assert.That(timing.ArrivalNormalized, Is.EqualTo(.5f));
        Assert.That(timing.Reaches(.49f), Is.True);
        Assert.That(timing.Reaches(.5f), Is.False, "Boundary events cannot be relied on after phase exit.");
        Assert.That(timing.WindowWarning(.6f, .9f), Does.Contain("will not open"));
        Assert.That(timing.WindowWarning(.2f, .9f), Does.Contain("highlighted portion"));
        Assert.That(timing.WindowWarning(0f, .5f), Is.Null);
        skill.TargetRush.travelDuration = 1.25f;
        TargetRushTimelineTiming.TryCreate(skill, skill.TargetRush.loopClip, out timing);
        Assert.That(timing.ArrivalNormalized, Is.EqualTo(2.5f));
        Assert.That(timing.CoverEnd, Is.EqualTo(1f), "A full window repeats over multiple cycles.");
        Assert.That(timing.WindowWarning(.6f, .9f), Is.Null);
        skill.TargetRush.enabled = false;
        Assert.That(TargetRushTimelineTiming.TryCreate(skill, skill.TargetRush.loopClip, out _), Is.False);
    }

    [Test] public void RushTravelWarningsFollowDraftMarkersWithoutChangingAssets()
    {
        var skill = RushWorkspaceSkill(); skill.TargetRush.travelDuration = .25f;
        var window = Window(skill, out _); Call(window, "SetAllEntriesView", true);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var loop = draft.Source("rush.loop");
        Call(window, "EnsureParrySession", loop);
        var session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        session.AddParry(); session.SetRange(0, .525f, .975f);
        session.SetImpactLocation(0, SkillAnimationPhase.Hit, .8f);
        draft.Add(loop, .7f, Name(CombatTimelineEventName.Vfx));
        string original = EditorJsonUtility.ToJson(skill);
        var warnings = (List<string>)Call(window, "RushTimingWarnings", loop);
        Assert.That(warnings.Count, Is.EqualTo(2));
        Assert.That(warnings[0], Does.Contain("will not open"));
        Assert.That(warnings[1], Does.Contain("1 VFX and 1 AudioCue"));
        loop.Transition.SerializedEvents.NormalizedTimes[0] = .1f;
        loop.Transition.SerializedEvents.Events = null;
        ((IAnimationAudioTimelineSource)loop).AudioTrack.cues[0].normalizedTime = .1f;
        session.SetRange(0, 0f, .25f);
        Assert.That((List<string>)Call(window, "RushTimingWarnings", loop), Is.Empty);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        window.DiscardChanges();
    }

    [Test] public void RushCoverTravelInAllSupportsUndoSaveDiscardAndConflict()
    {
        var skill = RushWorkspaceSkill(); skill.TargetRush.travelDuration = .25f;
        var window = Window(skill, out _); Call(window, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        Field(window, "allSeconds", sequence.Segments[1].MarkerTime(.6f)); Call(window, "AddAllParryAtPlayhead");
        var session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        session.SetRange(0, .525f, .975f); session.SetImpactLocation(0, SkillAnimationPhase.Hit, .8f);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        string original = EditorJsonUtility.ToJson(skill);
        var loop = Field<AnimationTimelineDraftSession>(window, "timelineDraft").Source("rush.loop");
        Undo.IncrementCurrentGroup();
        Assert.That((bool)Call(window, "CoverRushTravel", loop, 0), Is.True);
        Assert.That(session.StartAt(0), Is.Zero); Assert.That(session.EndAt(0), Is.EqualTo(.25f));
        Assert.That(session.windows[0].ImpactPhase, Is.EqualTo(SkillAnimationPhase.Hit));
        Assert.That(session.windows[0].impactNormalized, Is.EqualTo(.8f));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original), "Button edits the draft only.");
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(session.StartAt(0), Is.EqualTo(.525f));
        Undo.PerformRedo(); Assert.That(session.EndAt(0), Is.EqualTo(.25f));
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That(skill.defensiveParry.windows[0].endNormalized, Is.EqualTo(.25f));
        session.SetRange(0, .5f, .9f); window.DiscardChanges();
        session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        Assert.That(session.EndAt(0), Is.EqualTo(.25f));
        skill.defensiveParry.windows[0].endNormalized = .2f;
        Assert.That(session.CanCoverRushTravel(0, .25f, out _), Is.False);
        Assert.That(skill.TargetRush.loopClip.Events.Count, Is.Zero);
        window.DiscardChanges();
    }

    [Test] public void RushCoverTravelProtectsOtherWindowsAndSamePhaseImpact()
    {
        var skill = RushWorkspaceSkill();
        var session = Track(DefensiveParryTimelineSession.Create(skill));
        session.activePhase = SkillAnimationPhase.Loop; session.AddParry(); session.SetRange(0, .1f, .2f);
        session.SetImpact(0, true, .3f);
        Assert.That(session.CanCoverRushTravel(0, .5f, out var reason), Is.False);
        Assert.That(reason, Does.Contain("Impact"));
        session.SetImpactLocation(0, SkillAnimationPhase.Hit, .7f);
        Assert.That(session.CanCoverRushTravel(0, 1f, out _), Is.True);
        session.AddWindow(.7f);
        Assert.That(session.CanCoverRushTravel(0, .5f, out reason), Is.False);
        Assert.That(reason, Does.Contain("multiple windows"));
    }

    [Test] public void RushAllVfxDragKeepsCueIdentityAcrossReorderUndoAndPreviewPhase()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        tool.LoadAllTimelineVfxData(); tool.SetActiveAuthoringEntry("rush.start");
        var slot = tool.FindSlot(0); tool.AddEmptyEntryToSlot(slot);
        var effect = slot.GetComponentInChildren<SkillVfxAuthoringEntry>();
        Call(window, "SetAllEntriesView", true);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = draft.Source("rush.start"); string id = draft.IdAt(source, 0);
        string original = EditorJsonUtility.ToJson(skill);
        Call(window, "SelectAllMarker", "rush.start", 0, false);
        Field(window, "allSampleEntry", "main");
        Assert.That(((IAnimationVfxTimelineSource)Call(window, "SelectedSource")).EntryId, Is.EqualTo("rush.start"));
        Call(window, "BeginAllMarkerDrag"); Call(window, "MoveAllMarker", .45f); Call(window, "EndAllMarkerDrag");
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)], Is.EqualTo(.9f).Within(.001));
        Assert.That(effect.GetComponentInParent<SkillVfxAuthoringSlot>(), Is.SameAs(tool.FindSlot(1)));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); source = draft.Source("rush.start");
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)], Is.EqualTo(.2f));
        Undo.PerformRedo(); source = draft.Source("rush.start");
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)], Is.EqualTo(.9f).Within(.001));
        Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("main"));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
    }

    [Test] public void RushAllAudioDragClampsToFirstLoopCycleAndSupportsUndoDiscard()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Call(window, "SetAllEntriesView", true);
        Call(window, "SelectAllMarker", "rush.loop", 0, true);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        float Time() => ((IAnimationAudioTimelineSource)draft.Source("rush.loop")).AudioTrack.cues[0].normalizedTime;
        Call(window, "BeginAllMarkerDrag"); Call(window, "MoveAllMarker", 100f); Call(window, "EndAllMarkerDrag");
        Assert.That(Time(), Is.EqualTo(29f / 30).Within(.0001));
        Assert.That(Field<float>(window, "allSeconds"), Is.LessThan(1.5f), "The marker cannot migrate to a repeated cycle or Hit.");
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(Time(), Is.EqualTo(.3f));
        Undo.PerformRedo(); Assert.That(Time(), Is.EqualTo(29f / 30).Within(.0001));
        Call(window, "BeginAllMarkerDrag"); Call(window, "MoveAllMarker", -100f); Call(window, "EndAllMarkerDrag");
        Assert.That(Time(), Is.Zero);
        Assert.That(skill.TargetRush.loopAudio.cues[0].normalizedTime, Is.EqualTo(.3f));
        window.DiscardChanges();
        Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
        Assert.That(Field<string>(window, "allSelectedEntry"), Is.Null);
        Assert.That(((IAnimationAudioTimelineSource)Call(window, "GetSource")).AudioTrack.cues, Is.Empty);
    }

    [Test] public void RushAllHitboxDragSavesPayloadAndNeverWritesPrefixMarkers()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Call(window, "TrySwitchTimelineMode", skill, "rush.start");
        Call(window, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        var hit = sequence.Segments[2];
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var marker = session.markers.First(m => m.name == CombatTimelineEventName.HitStart);
        int index = draft.IndexOf(hit.Source, "hit:" + marker.id);
        Call(window, "SelectAllMarker", "main", index, false);
        Call(window, "BeginAllMarkerDrag"); Call(window, "MoveAllMarker", hit.MarkerTime(.17f)); Call(window, "EndAllMarkerDrag");
        Assert.That(session.markers.First(m => m.id == marker.id).time, Is.EqualTo(5f / 30).Within(.001));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        int savedIndex = Array.FindIndex(skill.skillClip.SerializedEvents.Names, n => n != null && n.name == "HitStart");
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes[savedIndex], Is.EqualTo(5f / 30).Within(.001));
        Assert.That(skill.TargetRush.startClip.Events.Count, Is.EqualTo(2));
        Assert.That(skill.TargetRush.loopClip.Events.Count, Is.Zero);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("rush.start"));
        Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
    }

    public System.Collections.IEnumerator RushAllWindowDragAndDetails()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Field(window, "selectionLocked", true); Call(window, "SetAllEntriesView", true);
        string original = EditorJsonUtility.ToJson(skill);
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("All marker UI test"); window.Show();
        try
        {
            foreach (float width in new[] { 1280f, 850f })
            {
                window.position = new Rect(40, 40, width, 850); window.Focus(); window.Repaint();
                yield return null; yield return null;
                foreach (var spec in new[] { ("rush.start", 1, false), ("rush.loop", 2, true), ("main", 5, false) })
                {
                    var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
                    var segment = sequence.Segments.First(s => s.Id == spec.Item1);
                    var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
                    int index = 0;
                    if (spec.Item1 == "main") index = Enumerable.Range(0, segment.Source.Transition.Events.Count)
                        .First(i => draft.IdAt(segment.Source, i).StartsWith("hit:"));
                    float time = spec.Item3 ? ((IAnimationAudioTimelineSource)segment.Source).AudioTrack.cues[0].normalizedTime : segment.Source.Transition.SerializedEvents.NormalizedTimes[index];
                    var timeline = Field<Rect>(window, "allTimelineRect");
                    var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                    Vector2 Point(float t) => offset + new Vector2(timeline.x + segment.MarkerTime(t) / sequence.Duration * timeline.width, timeline.y + 28 + spec.Item2 * 38 + 19);
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = Point(time) });
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = Point(time + .1f) });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = Point(time + .1f) });
                    window.Repaint(); yield return null; yield return null;
                    Assert.That(Field<string>(window, "allSelectedEntry"), Is.EqualTo(spec.Item1));
                    Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
                    Assert.That(((IAnimationVfxTimelineSource)Call(window, "SelectedSource")).EntryId, Is.EqualTo(spec.Item1));
                    var panel = Field<Rect>(window, "eventPanelRect"); var field = Field<Rect>(window, "eventTimeFieldRect");
                    Assert.That(panel.width, Is.GreaterThan(250));
                    Assert.That(panel.Contains(field.center), Is.True, $"Details field must be visible at width {width}: {panel} / {field}");
                    Assert.That(GUIUtility.hotControl, Is.Zero);
                    float changed = spec.Item3 ? ((IAnimationAudioTimelineSource)draft.Source(spec.Item1)).AudioTrack.cues[0].normalizedTime
                        : draft.Source(spec.Item1).Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(draft.Source(spec.Item1), Field<string>(window, "selectedEventId"))];
                    Assert.That(changed, Is.EqualTo(time + .1f).Within(.02f));
                    var click = new Vector2(field.xMax - 20, field.center.y) + offset;
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
                    window.SendEvent(Event.KeyboardEvent("^a"));
                    foreach (char c in "0.1") window.SendEvent(new Event { type = EventType.KeyDown, character = c });
                    window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
                    var edited = (IAnimationVfxTimelineSource)Call(window, "SelectedSource");
                    float editedTime = spec.Item3 ? ((IAnimationAudioTimelineSource)edited).AudioTrack.cues[0].normalizedTime
                        : edited.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(edited, Field<string>(window, "selectedEventId"))];
                    Assert.That(editedTime, Is.EqualTo(.1f).Within(.001f), "Visible details must edit the selected phase while staying in All.");
                    GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false;
                }
            }
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        }
        finally
        {
            Call(window, "ReleaseHitboxSession"); Call(window, "ReleaseTimelineDraft"); Field(window, "authoringTarget", null); Call(window, "UpdateAuthoringDirtyState");
            window.Close(); if (previousFocus != null) previousFocus.Focus();
        }
    }

    [Test] public void RushParryAllAuthorsThreePhasesAndSavesWithoutEventLeakage()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Call(window, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        foreach (var segment in sequence.Segments)
        {
            Field(window, "allSeconds", segment.MarkerTime(.25f));
            Call(window, "AddAllParryAtPlayhead");
        }
        var session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        Assert.That(session.WindowCount, Is.EqualTo(3));
        Assert.That(session.windows.Select(w => w.phase), Is.EqualTo(new[] { SkillAnimationPhase.Start, SkillAnimationPhase.Loop, SkillAnimationPhase.Hit }));
        Assert.That(session.ValidationError, Is.Null);
        string before = EditorJsonUtility.ToJson(skill);
        Call(window, "SelectAllParry", "rush.loop", 1, 0, 1f);
        Call(window, "BeginAllMarkerDrag");
        Call(window, "MoveAllMarker", sequence.Segments[1].MarkerTime(.3f) + 1f);
        Call(window, "EndAllMarkerDrag");
        Assert.That(session.StartAt(1), Is.EqualTo(.3f).Within(.001));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(session.StartAt(1), Is.EqualTo(.25f).Within(.02));
        Undo.PerformRedo(); Assert.That(session.StartAt(1), Is.EqualTo(.3f).Within(.001));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(before));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.defensiveParry.windows.Length, Is.EqualTo(3));
        Assert.That(skill.defensiveParry.windows[1].startNormalized, Is.EqualTo(.3f).Within(.001));
        Assert.That(skill.TargetRush.startClip.Events.Count, Is.EqualTo(2), "Parry windows are data, not stray payload events.");
        Assert.That(skill.TargetRush.loopClip.Events.Count, Is.Zero);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("main"));
        Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
        string savedStart = JsonUtility.ToJson(skill.defensiveParry.windows[0]);
        session.DisableParry();
        Field(window, "allSeconds", sequence.Segments[2].MarkerTime(.27f));
        Call(window, "AddAllParryAtPlayhead");
        Assert.That(session.selectedWindow, Is.EqualTo(2));
        Assert.That(session.WindowCount, Is.EqualTo(3));
        Assert.That(JsonUtility.ToJson(session.windows[0]), Is.EqualTo(savedStart), "Re-enabling from Hit must preserve Start.");
        session.SetRange(0, .1f, .2f);
        tool.SetTimelineSource(skill, "rush.loop");
        Call(window, "GuardExternalParrySourceChange");
        Assert.That(Field<DefensiveParryTimelineSession>(window, "parrySession"), Is.SameAs(session));
        Assert.That(session.StartAt(0), Is.EqualTo(.1f), "Switching Rush phases retains the shared draft.");
        session.SetRange(0, .1f, .2f); window.DiscardChanges();
        Assert.That(skill.defensiveParry.windows[0].startNormalized, Is.EqualTo(.25f).Within(.02));
    }

    [Test] public void RushParryAllWindowTimingSaveUndoDiscardAndConflict()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Call(window, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        foreach (var segment in sequence.Segments)
        { Field(window, "allSeconds", segment.MarkerTime(.25f)); Call(window, "AddAllParryAtPlayhead"); }
        var session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        Call(window, "SelectAllParry", "rush.start", 0, 0, 0f);
        session.SetWindowTiming(session.selectedWindow, DefensiveParryTimingMode.Custom, .4f);
        Undo.FlushUndoRecordObjects(); Undo.IncrementCurrentGroup();
        Call(window, "SelectAllParry", "rush.loop", 1, 0, 0f);
        session.SetWindowTiming(session.selectedWindow, DefensiveParryTimingMode.Custom, .2f);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(session.windows[1].timingMode, Is.EqualTo(DefensiveParryTimingMode.Inherit));
        Assert.That(session.windows[0].approachDuration, Is.EqualTo(.4f));
        Undo.PerformRedo(); Assert.That(session.windows[1].approachDuration, Is.EqualTo(.2f));
        Assert.That(session.windows[2].timingMode, Is.EqualTo(DefensiveParryTimingMode.Inherit));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.defensiveParry.windows[0].approachDuration, Is.EqualTo(.4f));
        Assert.That(skill.defensiveParry.windows[1].approachDuration, Is.EqualTo(.2f));
        Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
        session.SetWindowTiming(1, DefensiveParryTimingMode.Custom, 0f);
        Assert.That(window.TrySaveAllChanges(out _), Is.False);
        window.DiscardChanges(); session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        Assert.That(session.windows[1].approachDuration, Is.EqualTo(.2f));
        session.SetWindowTiming(1, DefensiveParryTimingMode.Custom, .3f);
        skill.defensiveParry.windows[1].approachDuration = .5f;
        Assert.That(session.HasConflict, Is.True); Assert.That(window.TrySaveAllChanges(out _), Is.False);
        window.DiscardChanges();
        Assert.That(skill.TargetRush.loopClip.Events.Count, Is.Zero);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("main"));
    }

    [TestCase(false)] [TestCase(true)] public void RushParryImpactCrossPhaseDragSaveUndoAndDiscard(bool loopToHit)
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Call(window, "SetAllEntriesView", true);
        var initialSequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        int fromIndex = loopToHit ? 1 : 0, toIndex = loopToHit ? 2 : 1;
        var fromPhase = loopToHit ? SkillAnimationPhase.Loop : SkillAnimationPhase.Start;
        var toPhase = loopToHit ? SkillAnimationPhase.Hit : SkillAnimationPhase.Loop;
        string fromEntry = loopToHit ? "rush.loop" : "rush.start";
        Field(window, "allSeconds", initialSequence.Segments[fromIndex].MarkerTime(.1f)); Call(window, "AddAllParryAtPlayhead");
        var session = Field<DefensiveParryTimelineSession>(window, "parrySession");
        session.SetRange(0, .1f, .7f); session.SetImpact(0, true, .8f);
        string original = EditorJsonUtility.ToJson(skill);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        Undo.FlushUndoRecordObjects();
        Call(window, "SelectAllParry", fromEntry, 0, 2, 0f);
        Call(window, "BeginAllMarkerDrag"); Call(window, "MoveAllMarker", sequence.Segments[toIndex].MarkerTime(.3f)); Call(window, "EndAllMarkerDrag");
        Assert.That(session.windows[0].ImpactPhase, Is.EqualTo(toPhase));
        Assert.That(session.windows[0].impactNormalized, Is.EqualTo(.3f).Within(.001));
        Assert.That(session.EndAt(0), Is.EqualTo(.7f));
        Assert.That(session.ValidationError, Is.Null);
        Assert.That(Field<string>(window, "allSelectedEntry"), Is.EqualTo(fromEntry));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(session.windows[0].ImpactPhase, Is.EqualTo(fromPhase));
        Assert.That(session.windows[0].impactNormalized, Is.EqualTo(.8f));
        Undo.PerformRedo();
        Assert.That(session.windows[0].ImpactPhase, Is.EqualTo(toPhase));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.defensiveParry.windows[0].HasCrossPhaseImpact, Is.True);
        Call(window, "SelectAllParry", fromEntry, 0, 2, 0f);
        Call(window, "BeginAllMarkerDrag"); Call(window, "MoveAllMarker", sequence.Segments[fromIndex].MarkerTime(.2f)); Call(window, "EndAllMarkerDrag");
        Assert.That(session.windows[0].ImpactPhase, Is.EqualTo(fromPhase));
        Assert.That(session.windows[0].impactNormalized, Is.EqualTo(.7f).Within(.001), "Moving back clamps at Start Close.");
        window.DiscardChanges();
        Assert.That(skill.defensiveParry.windows[0].HasCrossPhaseImpact, Is.True);
        Assert.That(skill.TargetRush.loopClip.Events.Count, Is.Zero, "Impact must not create payload events in Loop.");
        Assert.That(tool.TimelineEntryId, Is.EqualTo("main"));
    }

    [Test] public void RushParrySnapshotUpgradePreservesPendingChangesAndConflicts()
    {
        var skill = RushWorkspaceSkill(); var session = Track(DefensiveParryTimelineSession.Create(skill));
        session.activePhase = SkillAnimationPhase.Start; session.AddParry(); session.SetRange(0, .1f, .4f);
        Assert.That(session.Save(out var error), Is.True, error);
        session.SetRange(0, .2f, .5f);
        foreach (string field in new[] { "savedWindows", "sourceSnapshot" })
            Field(session, field, Field<string>(session, field).Replace("\"impactPhase\":0,", "")
                .Replace(",\"timingMode\":0,\"approachDuration\":0.25", ""));
        Call(session, "OnEnable");
        Assert.That(session.IsDirty, Is.True); Assert.That(session.HasConflict, Is.False);
        Assert.That(session.StartAt(0), Is.EqualTo(.2f));
        skill.defensiveParry.windows[0].endNormalized = .6f;
        Assert.That(session.HasConflict, Is.True, "An actual external change still conflicts.");
    }

    [Test] public void RushParryValidationOrdersWindowsWithinEachPhase()
    {
        var skill = RushWorkspaceSkill(); var session = Track(DefensiveParryTimelineSession.Create(skill));
        session.activePhase = SkillAnimationPhase.Start; session.AddParry(); session.SetRange(0, .1f, .4f);
        session.activePhase = SkillAnimationPhase.Hit; session.AddWindow(.2f);
        Assert.That(session.ValidationError, Is.Null, "Different phases may reuse the same normalized times.");
        session.activePhase = SkillAnimationPhase.Start; session.AddWindow(.2f);
        Assert.That(session.ValidationError, Is.Not.Null, "Overlapping windows in one phase remain invalid.");
        session.RemoveWindow(1); session.mode = DefensiveParryMode.Cooperative;
        StringAssert.Contains("Rush", session.ValidationError);
    }

    public System.Collections.IEnumerator RushParryAllWindowInput()
    {
        var window = Window(RushWorkspaceSkill(), out var tool);
        Field(window, "selectionLocked", true); Call(window, "SetAllEntriesView", true);
        Field(window, "allSeconds", .1f); Call(window, "AddAllParryAtPlayhead");
        var previousFocus = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("Rush Parry UI test"); window.Show();
        try
        {
            foreach (float width in new[] { 1280f, 850f })
            {
                window.position = new Rect(40, 40, width, 900); window.Focus(); window.Repaint();
                yield return null; yield return null;
                var timeline = Field<Rect>(window, "allTimelineRect");
                var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
                var session = Field<DefensiveParryTimelineSession>(window, "parrySession");
                var segment = sequence.Segments[0];
                Vector2 Point(float t) => offset + new Vector2(timeline.x + segment.MarkerTime(t) / sequence.Duration * timeline.width, timeline.y + 28 + 7 * 38 + 23);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = Point(session.StartAt(0)) });
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = Point(.1f) });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = Point(.1f) });
                window.Repaint(); yield return null;
                Assert.That(Field<bool>(window, "allParrySelected"), Is.True);
                Assert.That(session.StartAt(0), Is.EqualTo(.1f).Within(.02));
                Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
                Assert.That(Field<Rect>(window, "eventPanelRect").height, Is.GreaterThan(110));
                Assert.That(GUIUtility.hotControl, Is.Zero);
                session.SetImpactLocation(0, SkillAnimationPhase.Start, .8f);
                window.Repaint(); yield return null; yield return null;
                timeline = Field<Rect>(window, "allTimelineRect");
                offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
                Vector2 ImpactPoint(TargetRushTimelineSequence.Segment s, float t) => offset + new Vector2(
                    timeline.x + s.MarkerTime(t) / sequence.Duration * timeline.width, timeline.y + 28 + 7 * 38 + 5);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = ImpactPoint(segment, .8f) });
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = ImpactPoint(sequence.Segments[1], .35f) });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = ImpactPoint(sequence.Segments[1], .35f) });
                window.Repaint(); yield return null;
                Assert.That(session.windows[0].ImpactPhase, Is.EqualTo(SkillAnimationPhase.Loop));
                Assert.That(session.windows[0].impactNormalized, Is.EqualTo(.35f).Within(.02));
                Assert.That(Field<string>(window, "allSelectedEntry"), Is.EqualTo("rush.start"));
                Assert.That(Field<int>(window, "allParryHandle"), Is.EqualTo(2));
                Assert.That(GUIUtility.hotControl, Is.Zero);
                // Re-select the drawn foreign Impact and move it within Loop without changing its owning window.
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = ImpactPoint(sequence.Segments[1], .35f) });
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = ImpactPoint(sequence.Segments[1], .6f) });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = ImpactPoint(sequence.Segments[1], .6f) });
                Assert.That(session.windows[0].impactNormalized, Is.EqualTo(.6f).Within(.02));
            }
        }
        finally
        {
            Call(window, "ReleaseParrySession"); Call(window, "ReleaseHitboxSession"); Call(window, "ReleaseTimelineDraft");
            Field(window, "authoringTarget", null); Call(window, "UpdateAuthoringDirtyState");
            window.Close(); if (previousFocus != null) previousFocus.Focus();
        }
    }

    [Test] public void RushAllMapsSpeedCyclesAndBoundaryToOriginalEntries()
    {
        var skill = Skill(); skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip(), Speed = 2 };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip(), Speed = 2 };
        var draft = Session(skill);
        var sequence = TargetRushTimelineSequence.Create(id => draft.Source(id), 3);
        Assert.That(sequence.IsValid, Is.True);
        Assert.That(sequence.Duration, Is.EqualTo(2.95f).Within(.0001f));
        Assert.That(sequence.At(.5f).Id, Is.EqualTo("rush.loop"));
        Assert.That(sequence.At(2f).Id, Is.EqualTo("main"));
        Assert.That(sequence.At(1.1f).PoseTime(1.1f), Is.EqualTo(.2f).Within(.0001f));
        Assert.That(sequence.At(1.1f).MediaTime(1.1f), Is.EqualTo(1.2f).Within(.0001f));
        Assert.That(sequence.Segments[1].MarkerTime(.2f), Is.EqualTo(.6f).Within(.0001f));
        Assert.That(draft.IsDirty, Is.False);
        skill.TargetRush.loopClip.Clip = null;
        Assert.That(TargetRushTimelineSequence.Create(id => AnimationVfxTimelineSourceFactory.Create(skill, id), 2).IsValid, Is.False);
    }

    [Test] public void RushAllPreservesDraftSelectionAndMergesOnlyHitboxEntry()
    {
        var skill = WorkspaceSkill(); skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip() };
        var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        draft.Add(draft.Source("rush.start"), .25f, Name(CombatTimelineEventName.Vfx));
        var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        hitbox.MoveMarker(hitbox.markers.First(m => m.name == CombatTimelineEventName.HitStart).id, .17f);
        string original = EditorJsonUtility.ToJson(skill);
        Call(window, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        Assert.That(sequence.Segments[0].Source.Transition.Events.Count, Is.EqualTo(1));
        Assert.That(sequence.Segments[1].Source.Transition.Events.Count, Is.Zero);
        Assert.That(sequence.Segments[2].Source.Transition.Events.Any(e => Mathf.Approximately(e.normalizedTime, .17f)), Is.True);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("main"), "All is window-local, not a serialized source entry.");
        Call(window, "OpenAllEntry", sequence.Segments[0], .25f);
        Assert.That(tool.TimelineEntryId, Is.EqualTo("rush.start"));
        Assert.That(Field<AnimationTimelineDraftSession>(window, "timelineDraft"), Is.SameAs(draft));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
    }

    AudioCue SilentPreviewCue()
    {
        var clip = Track(AudioClip.Create("Silent Timeline regression", 441000, 1, 44100, false));
        var cue = Track(ScriptableObject.CreateInstance<AudioCue>());
        cue.variations.Add(new AudioCue.Variation { clip = clip, weight = 1, volumeMultiplier = 1, pitchMultiplier = 1 });
        return cue;
    }

    static int PreviewVoiceCount(SkillAnimationVfxEditorWindow window) =>
        Field<System.Collections.IList>(Field<AudioService>(window, "previewAudioService"), "_activePlaybacks").Count;

    static void AddPreviewAudioCues(AnimationAudioTrack track, AudioCue cue)
    {
        track.cues.Add(new AnimationAudioCue { normalizedTime = .05f, cue = cue });
        track.cues.Add(new AnimationAudioCue { normalizedTime = .2f, action = AnimationAudioCue.Action.StartLoop, loopKey = "travel", cue = cue });
        track.cues.Add(new AnimationAudioCue { normalizedTime = .7f, cue = cue });
        track.cues.Add(new AnimationAudioCue { normalizedTime = .8f, action = AnimationAudioCue.Action.StopLoop, loopKey = "travel" });
    }

    [TestCase(false, false)] [TestCase(true, false)]
    [TestCase(false, true)] [TestCase(true, true)]
    public void DeletedPreviewTargetCleansAnimationAndAudioAndKeepsDraft(bool deleteActor, bool paused)
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var animator = tool.gameObject.AddComponent<Animator>();
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        AddPreviewAudioCues(((IAnimationAudioTimelineSource)source).AudioTrack, SilentPreviewCue());
        Call(window, "EnsureParrySession", source);
        var parry = Field<DefensiveParryTimelineSession>(window, "parrySession");
        parry.timedApproachSeconds += .1f;
        string pending = EditorJsonUtility.ToJson(parry);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        string working = EditorJsonUtility.ToJson(draft.Working(skill));
        Field(window, "normalizedTime", .5f);
        Call(window, "PlayPreview", animator, skill.skillClip.Clip);
        Assert.That(AnimationMode.InAnimationMode(), Is.True);
        Assert.That(PreviewVoiceCount(window), Is.EqualTo(2));
        if (paused) Call(window, "PausePreview");
        Object.DestroyImmediate(deleteActor ? tool.gameObject : (Object)tool);
        Assert.DoesNotThrow(() => Call(window, paused ? "HierarchyChanged" : "OnEditorUpdate"));
        Assert.That(AnimationMode.InAnimationMode(), Is.False);
        Assert.That(Field<bool>(window, "isPlaying"), Is.False);
        Assert.That(Field<bool>(window, "editorUpdateSubscribed"), Is.False);
        Assert.That(Field<AnimationAudioSession>(window, "previewAudio"), Is.Null);
        Assert.That(Field<UnityEngine.SceneManagement.Scene>(window, "audioPreviewScene").IsValid(), Is.False);
        Assert.That(EditorJsonUtility.ToJson(parry), Is.EqualTo(pending));
        Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
        Assert.DoesNotThrow(() => Call(window, "StopPreview", true));
        Assert.DoesNotThrow(() => Call(window, "OnDisable"));
    }

    [Test] public void ExplicitStopAfterTargetDeletionReleasesOwnedAnimationMode()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        Call(window, "PlayPreview", tool.gameObject.AddComponent<Animator>(), skill.skillClip.Clip);
        Object.DestroyImmediate(tool);
        Assert.DoesNotThrow(() => Call(window, "StopPreview", true));
        Assert.That(AnimationMode.InAnimationMode(), Is.False);
        Assert.That(Field<bool>(window, "editorUpdateSubscribed"), Is.False);
        // This window must not stop a different tool's animation preview.
        AnimationMode.StartAnimationMode();
        try
        {
            Call(window, "StopPreview", true);
            Assert.That(AnimationMode.InAnimationMode(), Is.True);
        }
        finally { AnimationMode.StopAnimationMode(); }
    }

    [TestCase(false)] [TestCase(true)]
    public void AudioPauseResumeKeepsVoicesAndFiredCues(bool allEntries)
    {
        var skill = Skill();
        if (allEntries)
        {
            skill.TargetRush.enabled = true;
            skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
            skill.TargetRush.loopClip = new ClipTransition { Clip = Clip() };
        }
        var window = Window(skill, out var tool);
        var animator = tool.gameObject.AddComponent<Animator>();
        if (allEntries) Call(window, "SetAllEntriesView", true);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = draft.Source(allEntries ? "rush.start" : "main");
        AddPreviewAudioCues(((IAnimationAudioTimelineSource)source).AudioTrack, SilentPreviewCue());
        Call(window, "PlayPreview", animator, source.Transition.Clip);
        var audio = Field<AnimationAudioSession>(window, "previewAudio");
        if (allEntries) Call(window, "AdvanceAllPreview", .5f);
        else { audio.Sample(0, .5f); Field(window, "normalizedTime", .5f); }
        var service = Field<AudioService>(window, "previewAudioService");
        var voices = service.GetComponentsInChildren<AudioSource>(true).Where(s => s.clip != null).ToArray();
        Assert.That(PreviewVoiceCount(window), Is.EqualTo(2));
        var loop = voices.Single(s => s.loop);
        loop.timeSamples = 4410;
        for (int i = 0; i < 3; i++)
        {
            Call(window, "PausePreview");
            Assert.That(voices.All(s => !s.isPlaying), Is.True, "Pause silences the isolated voices.");
            Call(window, "PausePreview"); // Repeated Pause must retain the original paused voices.
            Call(window, "PlayPreview", animator, source.Transition.Clip);
            Assert.That(Field<AnimationAudioSession>(window, "previewAudio"), Is.SameAs(audio));
            Assert.That(Field<AudioService>(window, "previewAudioService"), Is.SameAs(service));
            Assert.That(PreviewVoiceCount(window), Is.EqualTo(2), "No old markers fire on Resume.");
            Assert.That(service.GetComponentsInChildren<AudioSource>(true).Where(s => s.clip != null), Is.EqualTo(voices));
            Assert.That(loop.timeSamples, Is.GreaterThanOrEqualTo(4410), "Resume retains the loop's playback position.");
        }
        if (allEntries) Call(window, "AdvanceAllPreview", .25f);
        else audio.Sample(.5f, .75f);
        Assert.That(PreviewVoiceCount(window), Is.EqualTo(3), "The next one-shot still fires.");
        if (allEntries) Call(window, "AdvanceAllPreview", .1f);
        else audio.Sample(.75f, .85f);
        Assert.That(PreviewVoiceCount(window), Is.EqualTo(2), "The future StopLoop still stops the resumed loop.");
        Call(window, "PausePreview");
        Call(window, allEntries ? "ScrubAll" : "ScrubTo", 0f);
        Assert.That(Field<AnimationAudioSession>(window, "previewAudio"), Is.Null, "Seeking discards paused audio silently.");
        Assert.That(Field<UnityEngine.SceneManagement.Scene>(window, "audioPreviewScene").IsValid(), Is.False);
        Call(window, "PlayPreview", animator, source.Transition.Clip);
        Assert.That(Field<AnimationAudioSession>(window, "previewAudio"), Is.Not.SameAs(audio));
        if (allEntries) Call(window, "AdvanceAllPreview", .1f);
        else Field<AnimationAudioSession>(window, "previewAudio").Sample(0, .1f);
        Assert.That(PreviewVoiceCount(window), Is.EqualTo(1), "A new traversal can play the cue again.");
        Call(window, "StopPreview", true);
    }

    [Test] public void ChangedAudioTrackWhilePausedStartsNewPreviewSession()
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        var animator = tool.gameObject.AddComponent<Animator>();
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var track = ((IAnimationAudioTimelineSource)source).AudioTrack;
        AddPreviewAudioCues(track, SilentPreviewCue());
        Call(window, "PlayPreview", animator, skill.skillClip.Clip);
        var previous = Field<AnimationAudioSession>(window, "previewAudio");
        Call(window, "PausePreview");
        track.cues[0].normalizedTime = .4f;
        Call(window, "PlayPreview", animator, skill.skillClip.Clip);
        Assert.That(Field<AnimationAudioSession>(window, "previewAudio"), Is.Not.SameAs(previous));
        Call(window, "StopPreview", true);
        Assert.That(Field<UnityEngine.SceneManagement.Scene>(window, "audioPreviewScene").IsValid(), Is.False);
    }

    [Test] public void RushAllPreviewCrossesPhasesScrubsSilentlyAndCleansUp()
    {
        var skill = Skill(); skill.TargetRush.enabled = true;
        skill.TargetRush.startClip = new ClipTransition { Clip = Clip() };
        skill.TargetRush.loopClip = new ClipTransition { Clip = Clip() };
        var window = Window(skill, out var tool);
        tool.gameObject.AddComponent<Animator>();
        Call(window, "SetAllEntriesView", true);
        Call(window, "PlayAllPreview");
        Assert.That(Field<bool>(window, "isPlaying"), Is.True);
        Assert.That(Field<string>(window, "allSampleEntry"), Is.EqualTo("rush.start"));
        Call(window, "AdvanceAllPreview", 1.25f);
        Assert.That(Field<string>(window, "allSampleEntry"), Is.EqualTo("rush.loop"));
        Call(window, "AdvanceAllPreview", 1f);
        Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.25f).Within(.0001f));
        Call(window, "AdvanceAllPreview", 1f);
        Assert.That(Field<string>(window, "allSampleEntry"), Is.EqualTo("main"));
        Call(window, "ScrubAll", .3f);
        Call(window, "PerformPendingScrubSample");
        Assert.That(Field<AnimationAudioSession>(window, "previewAudio"), Is.Null);
        Assert.That(Field<bool>(window, "isPlaying"), Is.False);
        Assert.That(Field<string>(window, "allSampleEntry"), Is.EqualTo("rush.start"));
        Call(window, "PlayAllPreview");
        Call(window, "AdvanceAllPreview", 10f);
        Assert.That(Field<bool>(window, "isPlaying"), Is.False);
        Assert.That(Field<string>(window, "allSampleEntry"), Is.EqualTo("main"));
        Call(window, "StopPreview", true);
        Assert.That(AnimationMode.InAnimationMode(), Is.False);
        Assert.That(Field<UnityEngine.SceneManagement.Scene>(window, "audioPreviewScene").IsValid(), Is.False);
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
