#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Edit Mode coverage for the pure parts of the Special Shoot Point contract: anchor rotation,
/// profile clamping, and the runtime point registry.
///
/// The damage routing, the stagger transaction, and the animation priority table have their own
/// fixtures. Anything that needs live prefabs, an Animancer graph, or a NavMesh — points riding
/// animated bones, root-motion safety, the HUD — stays Play Mode work.
/// </summary>
public sealed class SpecialShootPointSmokeTests
{
    readonly List<Object> createdObjects = new();

    [Test]
    public void TrainingStompAuthorsOneOpeningAtFirstImpact()
    {
        const string dir = "Assets/Data/Map/XGRH01Training/";
        var stomp = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(dir + "XGRH01_TrainingStomp.asset");
        var counter = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(dir + "XGRH01_TrainingCounter.asset");
        Assert.IsTrue(stomp.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef payload));
        Assert.IsTrue(PayloadDesignerDescriptorRegistry.TryGetDescriptor(payload, out _));
        Assert.AreEqual(2, payload.PointCount);
        Assert.AreEqual(4f, payload.ActiveDuration);
        Assert.AreSame(counter.removeSelfStatusOnCompletion, payload.TimeoutStatus);
        Assert.IsTrue(payload.TimeoutStatus.IsPermanent);
        var opening = SkillTimelineMarkerAudit.ReadMarkers(stomp, CombatTimelineEventName.OpenSpecialShootPoints);
        Assert.AreEqual(1, opening.Count);
        Assert.AreEqual(SkillTimelineMarkerAudit.ReadMarkers(stomp, CombatTimelineEventName.HitStart)[0].NormalizedTime,
            opening[0].NormalizedTime);
        var source = new SkillVfxTimelineSource(stomp);
        Assert.That(source.Lanes, Has.Some.Matches<AnimationVfxTimelineLane>(lane => lane.Label == "Special Shoot Points" &&
            !lane.AllowDuplicateEvents && lane.EventNames[0] == CombatTimelineEventName.OpenSpecialShootPoints));
        var issues = new List<string>();
        stomp.CollectRequiredTimelineValidationIssues(issues);
        Assert.IsEmpty(issues);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = createdObjects.Count - 1; i >= 0; i--)
        {
            if (createdObjects[i] != null)
                Object.DestroyImmediate(createdObjects[i]);
        }

        createdObjects.Clear();
    }

    // ---- Shuffle bag --------------------------------------------------------------------------

    [Test]
    public void OpeningMarkerValidatesAndSurvivesTimelineSave()
    {
        const string original = "Assets/Data/Map/XGRH01Training/XGRH01_TrainingStomp.asset";
        string copyPath = UnityEditor.AssetDatabase.GenerateUniqueAssetPath("Assets/TrainingOpeningMarkerTest.asset");
        try
        {
            // Assign a fresh ID before the importer validates the copied composite and its subassets.
            var originalSkill = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(original);
            string yaml = System.IO.File.ReadAllText(original);
            string copyYaml = yaml.Replace("  skillId: " + originalSkill.skillId, "  skillId: " + System.Guid.NewGuid().ToString("N"));
            Assert.AreNotEqual(yaml, copyYaml);
            System.IO.File.WriteAllText(copyPath, copyYaml);
            UnityEditor.AssetDatabase.ImportAsset(copyPath);
            var copy = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(copyPath);
            var draft = AnimationTimelineDraftSession.Create(copy, "main");
            createdObjects.Add(draft);
            var source = draft.Source();
            var working = draft.Working(copy);
            var marker = UnityEditor.AssetDatabase.LoadAssetAtPath<Animancer.StringAsset>(
                "Assets/Data/CombatTimelineEvents/OpenSpecialShootPoints.asset");
            int originalIndex = System.Array.IndexOf(source.Transition.SerializedEvents.Names, marker);
            Assert.GreaterOrEqual(originalIndex, 0);
            draft.Remove(source, originalIndex);
            var issues = new List<string>();
            working.CollectRequiredTimelineValidationIssues(issues);
            Assert.IsTrue(issues.Exists(s => s.Contains("missing") && s.Contains(marker.name)));
            int added = draft.Add(source, 0f, marker);
            issues.Clear();
            working.CollectRequiredTimelineValidationIssues(issues);
            Assert.IsTrue(issues.Exists(s => s.Contains("after Cast Point")));
            draft.Move(source, added, .28f);
            int duplicate = draft.Add(source, .29f, marker);
            issues.Clear();
            working.CollectRequiredTimelineValidationIssues(issues);
            Assert.IsTrue(issues.Exists(s => s.Contains("exactly one")));
            draft.Remove(source, duplicate);
            Assert.IsTrue(copy.TryFindPayload(out OpenSpecialShootPointsSkillPayloadDef originalPoints));
            var points = draft.EditablePayload(originalPoints);
            Assert.AreNotSame(originalPoints, points);
            using (var so = new UnityEditor.SerializedObject(points))
            {
                so.FindProperty("pointCount").intValue = 3;
                so.FindProperty("useSelectedAnchors").boolValue = true;
                var ids = so.FindProperty("selectedAnchorIds");
                ids.arraySize = 2;
                ids.GetArrayElementAtIndex(0).stringValue = "head.x";
                ids.GetArrayElementAtIndex(1).stringValue = "forearm_twist.l";
                so.ApplyModifiedProperties();
                Assert.IsFalse(draft.Commit(out var deficit));
                StringAssert.Contains("Select 1 more", deficit);
                ids.arraySize = 3;
                ids.GetArrayElementAtIndex(2).stringValue = "thigh_stretch.r";
                so.ApplyModifiedProperties();
            }
            Assert.IsFalse(originalPoints.UseSelectedAnchors);
            Assert.AreEqual(2, originalPoints.PointCount);
            Assert.IsTrue(draft.Commit(out var error), error);
            var reopened = AnimationTimelineDraftSession.Create(copy, "main");
            createdObjects.Add(reopened);
            var saved = SkillTimelineMarkerAudit.ReadMarkers(reopened.Working(copy), CombatTimelineEventName.OpenSpecialShootPoints);
            Assert.AreEqual(1, saved.Count);
            Assert.AreEqual(.28f, saved[0].NormalizedTime);
            var restored = reopened.Working(originalPoints);
            Assert.AreEqual(3, restored.PointCount);
            UnityEditor.Undo.IncrementCurrentGroup();
            using (var changes = new UnityEditor.SerializedObject(restored))
            {
                changes.FindProperty("pointCount").intValue = 2;
                changes.ApplyModifiedProperties();
            }
            UnityEditor.Undo.FlushUndoRecordObjects();
            Assert.AreEqual(2, restored.PointCount);
            UnityEditor.Undo.PerformUndo();
            Assert.AreEqual(3, restored.PointCount);
            UnityEditor.Undo.PerformRedo();
            Assert.AreEqual(2, restored.PointCount);
            Assert.AreEqual(3, originalPoints.PointCount);
            // Revert All discards the working session and reloads the same saved payload.
            Object.DestroyImmediate(reopened);
            reopened = AnimationTimelineDraftSession.Create(copy, "main");
            createdObjects.Add(reopened);
            restored = reopened.Working(originalPoints);
            Assert.AreEqual(3, restored.PointCount);
            var model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tests/XGRH01/XGRH01_TestModel.prefab");
            var anchors = new List<SpecialShootPointAnchor>(model.GetComponentInChildren<SpecialShootPointAnchorSet>().Anchors);
            anchors.Reverse();
            var indices = new List<int>();
            Assert.IsNull(restored.SelectionIssue(anchors, null, indices));
            CollectionAssert.AreEqual(new[] { "head.x", "forearm_twist.l", "thigh_stretch.r" }, indices.ConvertAll(i => anchors[i].Id));
            anchors.RemoveAt(indices[0]);
            StringAssert.Contains("missing", restored.SelectionIssue(anchors, null));
            anchors.Add(anchors.Find(a => a.Id == "forearm_twist.l"));
            anchors.Add(new SpecialShootPointAnchor { anchor = model.transform, anchorId = "head.x" });
            StringAssert.Contains("ambiguous", restored.SelectionIssue(anchors, null));
        }
        finally { UnityEditor.AssetDatabase.DeleteAsset(copyPath); }
    }

    [Test]
    public void DrawnAnchorsAreUniqueWithinOneRound()
    {
        var bag = new SpecialShootPointShuffleBag();
        var results = new List<int>();

        Assert.That(bag.TryDraw(5, 3, AlwaysEligible, results), Is.True);
        Assert.That(results.Count, Is.EqualTo(3));
        CollectionAssert.AllItemsAreUnique(results);
    }

    [Test]
    public void EveryEnabledAnchorIsConsumedBeforeAnyRepeats()
    {
        const int anchorCount = 4;
        var bag = new SpecialShootPointShuffleBag();
        var results = new List<int>();
        var seen = new HashSet<int>();

        // Two draws of two out of four must cover the whole set exactly once.
        for (int round = 0; round < 2; round++)
        {
            Assert.That(bag.TryDraw(anchorCount, 2, AlwaysEligible, results), Is.True);
            for (int i = 0; i < results.Count; i++)
                Assert.That(seen.Add(results[i]), Is.True, $"Anchor {results[i]} repeated before the bag was exhausted.");
        }

        Assert.That(seen.Count, Is.EqualTo(anchorCount));
    }

    [Test]
    public void InsufficientEligibleAnchorsFailsCleanly()
    {
        var bag = new SpecialShootPointShuffleBag();
        var results = new List<int>();

        // Only index 0 is eligible, but three are asked for.
        Assert.That(bag.TryDraw(5, 3, index => index == 0, results), Is.False);
        Assert.That(results, Is.Empty);
    }

    [Test]
    public void IneligibleAnchorsAreNeverDrawn()
    {
        var bag = new SpecialShootPointShuffleBag();
        var results = new List<int>();

        for (int round = 0; round < 6; round++)
        {
            Assert.That(bag.TryDraw(6, 2, index => index % 2 == 0, results), Is.True);
            for (int i = 0; i < results.Count; i++)
                Assert.That(results[i] % 2, Is.EqualTo(0));
        }
    }

    // ---- Profile ------------------------------------------------------------------------------

    [Test]
    public void CountOverrideIsClampedToProfileMaximumAndAnchorCount()
    {
        SpecialShootPointProfileSO profile = CreateProfile();
        profile.defaultPointCount = 2;
        profile.maxPointCount = 3;

        Assert.That(profile.ResolvePointCount(99, 10), Is.EqualTo(3), "Profile maximum must win.");
        Assert.That(profile.ResolvePointCount(3, 2), Is.EqualTo(2), "Usable anchor count must win.");
        Assert.That(profile.ResolvePointCount(0, 10), Is.EqualTo(2), "Zero must fall back to the default.");
        Assert.That(profile.ResolvePointCount(2, 0), Is.EqualTo(0), "No anchors means no round.");
    }

    [Test]
    public void PointHealthIsAPercentageOfMaxHpInsideTheProfileClamps()
    {
        SpecialShootPointProfileSO profile = CreateProfile();
        profile.pointHealthPercentOfMaxHp = 3f;
        profile.pointHealthMin = 10f;
        profile.pointHealthMax = 500f;

        Assert.That(profile.ResolvePointHealth(1000f), Is.EqualTo(30f).Within(0.001f));
        Assert.That(profile.ResolvePointHealth(100f), Is.EqualTo(10f).Within(0.001f), "Lower clamp.");
        Assert.That(profile.ResolvePointHealth(100000f), Is.EqualTo(500f).Within(0.001f), "Upper clamp.");
    }

    [Test]
    public void StaggerRewardIsAPercentageOfMaxStagger()
    {
        SpecialShootPointProfileSO profile = CreateProfile();
        profile.staggerRewardPercentOfMaxStagger = 25f;

        Assert.That(profile.ResolveStaggerReward(200f), Is.EqualTo(50f).Within(0.001f));
        Assert.That(profile.ResolveStaggerReward(0f), Is.EqualTo(0f).Within(0.001f));
    }

    // ---- Registry -----------------------------------------------------------------------------

    [Test]
    public void RegistryResolvesOnlyRegisteredColliders()
    {
        var go = new GameObject("point");
        createdObjects.Add(go);

        SphereCollider collider = go.AddComponent<SphereCollider>();
        SpecialShootPointInstance instance = go.AddComponent<SpecialShootPointInstance>();

        Assert.That(SpecialShootPointRegistry.TryResolve(collider, out _), Is.False);

        SpecialShootPointRegistry.Register(collider, instance);
        Assert.That(SpecialShootPointRegistry.TryResolve(collider, out SpecialShootPointInstance resolved), Is.True);
        Assert.That(resolved, Is.SameAs(instance));

        SpecialShootPointRegistry.Unregister(collider);
        Assert.That(SpecialShootPointRegistry.TryResolve(collider, out _), Is.False);
    }

    [Test]
    public void RegistryResolveIsSafeForNullAndDestroyedEntries()
    {
        Assert.That(SpecialShootPointRegistry.TryResolve(null, out _), Is.False);

        var go = new GameObject("point");
        SphereCollider collider = go.AddComponent<SphereCollider>();
        SpecialShootPointInstance instance = go.AddComponent<SpecialShootPointInstance>();
        SpecialShootPointRegistry.Register(collider, instance);

        // The collider object outlives the component: a stale entry must never absorb a shot.
        Object.DestroyImmediate(instance);
        Assert.That(SpecialShootPointRegistry.TryResolve(collider, out _), Is.False);

        Object.DestroyImmediate(go);
    }

    // ---- Anchors ------------------------------------------------------------------------------

    [Test]
    public void AnchorIsUnusableWhenDisabledOrUnbound()
    {
        var go = new GameObject("anchor");
        createdObjects.Add(go);

        var anchor = new SpecialShootPointAnchor { anchor = go.transform, enabled = true };
        Assert.That(anchor.IsUsable, Is.True);

        anchor.enabled = false;
        Assert.That(anchor.IsUsable, Is.False);

        anchor.enabled = true;
        anchor.anchor = null;
        Assert.That(anchor.IsUsable, Is.False);
    }

    // ---- Helpers ------------------------------------------------------------------------------

    static bool AlwaysEligible(int index) => true;

    SpecialShootPointProfileSO CreateProfile()
    {
        SpecialShootPointProfileSO profile = ScriptableObject.CreateInstance<SpecialShootPointProfileSO>();
        createdObjects.Add(profile);
        return profile;
    }
}
#endif
