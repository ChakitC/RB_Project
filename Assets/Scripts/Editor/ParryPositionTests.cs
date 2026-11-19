using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ParryPositionTests
{
    [Test] public void ApproachBodyQueryRetainsCollisionAndLayerRules()
    {
        var fixture = new PlanarCharacterCollisionTests();
        try { fixture.ApproachQueryTracksLiveBodiesWithoutMovingActors(); }
        finally { fixture.Cleanup(); }
    }

    [Test] public void SubstituteOrderingUsesThreatDirectionAndRejectsCrossingSlides()
    {
        var type = typeof(DefensiveParryAttack).Assembly.GetType("ParryPositionPlan");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var behind = type.GetMethod("IsBehindAlly", flags);
        bool IsBehind(Vector3 player, Vector3 ally, Vector3 threat, float gap) =>
            (bool)behind.Invoke(null, new object[] { player, ally, threat, gap });
        Assert.IsTrue(IsBehind(Vector3.back * 2, Vector3.zero, Vector3.forward, 1));
        Assert.IsFalse(IsBehind(Vector3.forward, Vector3.zero, Vector3.forward, 1));
        Assert.IsFalse(IsBehind(Vector3.back * .5f, Vector3.zero, Vector3.forward, 1));
        Assert.IsTrue(IsBehind(Vector3.left * 2, Vector3.zero, Vector3.right, 1));
        Assert.IsFalse(IsBehind(Vector3.left * 2, Vector3.zero, Vector3.zero, 1));
        var paths = type.GetMethod("PathsStaySeparated", flags);
        Assert.IsFalse((bool)paths.Invoke(null, new object[] { Vector3.left, Vector3.right, Vector3.right, Vector3.left, .7f }));
        Assert.IsTrue((bool)paths.Invoke(null, new object[] { Vector3.left, Vector3.right, Vector3.left + Vector3.back, Vector3.right + Vector3.back, .7f }));
    }

    [Test] public void MigratedDistanceFormattingPreservesDraftAndDetectsRealConflicts()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        skill.defensiveParry = new SkillDefensiveParrySettings { windows = new[] { new DefensiveParryWindow() } };
        var draft = AnimationTimelineDraftSession.Create(skill, "main");
        try
        {
            var owners = (System.Collections.Generic.List<AnimationTimelineDraftSession.Owner>)
                typeof(AnimationTimelineDraftSession).GetField("owners", hidden).GetValue(draft);
            owners[0].baseline = owners[0].baseline.Replace("\"maxCommandDistance\":0.0", "\"maxCommandDistance\":0");
            Assert.IsFalse(draft.HasConflict);
            Assert.IsFalse(draft.IsDirty);
            var working = draft.Working(skill);
            working.castPointNormalized = .23f;
            working.defensiveParry.windows[0].maxCommandDistance = 7f;
            working.defensiveParry.windows[0].customPosition.enabled = true;
            working.defensiveParry.windows[0].customPosition.localPosition = new Vector3(0, -.367053f, 8.841469f);
            Assert.IsTrue(draft.IsDirty); Assert.IsFalse(draft.HasConflict);
            skill.defensiveParry.windows[0].maxCommandDistance = 2f;
            Assert.IsTrue(draft.HasConflict, "Real distance edits must still conflict.");
            skill.defensiveParry.windows[0].maxCommandDistance = 0f;
            skill.defensiveParry.windows[0].customPosition.localPosition = Vector3.right;
            Assert.IsTrue(draft.HasConflict, "Real position edits must still conflict.");
            Assert.AreEqual(.23f, working.castPointNormalized);
            Assert.AreEqual(7f, working.defensiveParry.windows[0].maxCommandDistance);
            Assert.AreEqual(new Vector3(0, -.367053f, 8.841469f), working.defensiveParry.windows[0].customPosition.localPosition);
        }
        finally { Object.DestroyImmediate(draft); Object.DestroyImmediate(skill); }
    }

    [Test] public void SceneMarkerIsReusedAndDestroyedWithItsDraft()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var previous = Selection.activeObject;
        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        skill.defensiveParry = new SkillDefensiveParrySettings();
        var draft = DefensiveParryTimelineSession.Create(skill);
        var editor = ScriptableObject.CreateInstance<SkillAnimationVfxEditorWindow>();
        var type = typeof(SkillAnimationVfxEditorWindow);
        try
        {
            type.GetField("parrySession", hidden).SetValue(editor, draft);
            type.GetMethod("SelectParryPositionPreview", hidden).Invoke(editor, new object[] { 0 });
            var marker = Selection.activeObject;
            Assert.IsInstanceOf<ParryPositionPreview>(marker);
            Assert.AreEqual(HideFlags.HideAndDontSave, marker.hideFlags);
            type.GetMethod("SelectParryPositionPreview", hidden).Invoke(editor, new object[] { 0 });
            Assert.AreSame(marker, Selection.activeObject);
            Assert.IsFalse(draft.IsDirty);
            type.GetMethod("OnPlayModeStateChanged", hidden).Invoke(editor, new object[] { PlayModeStateChange.ExitingEditMode });
            Assert.IsTrue(marker == null);
            Assert.IsFalse(draft.IsDirty);
            type.GetMethod("SelectParryPositionPreview", hidden).Invoke(editor, new object[] { 0 });
            marker = Selection.activeObject;
            type.GetMethod("ReleaseParrySession", hidden).Invoke(editor, null);
            Assert.IsTrue(marker == null); Assert.IsTrue(draft == null);
        }
        finally
        {
            Object.DestroyImmediate(editor);
            if (draft != null) Object.DestroyImmediate(draft);
            Object.DestroyImmediate(skill); Selection.activeObject = previous;
        }
    }

    [Test] public void PositionUsesRootYawAndMetersWithoutScale()
    {
        var root = new GameObject("Parry position test");
        try
        {
            root.transform.SetPositionAndRotation(new Vector3(10, 2, 20), Quaternion.Euler(25, 90, 15));
            root.transform.localScale = Vector3.one * 4;
            var settings = new ParryPositionSettings { enabled = true, localPosition = new Vector3(1, 0, 3), localYaw = 180 };
            settings.Resolve(root.transform, out var position, out var rotation);
            Assert.That(Vector3.Distance(position, new Vector3(13, 2, 19)), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(rotation, Quaternion.Euler(0, 270, 0)), Is.LessThan(.001f));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test] public void DraftKeepsIndependentPositionsAndDisabledValuesThroughSaveUndoRevert()
    {
        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        skill.defensiveParry = new SkillDefensiveParrySettings();
        var draft = DefensiveParryTimelineSession.Create(skill);
        try
        {
            Assert.IsFalse(draft.windows[0].customPosition.enabled);
            Undo.RecordObject(draft, "Parry position test");
            draft.windows[0].customPosition.enabled = true;
            draft.windows[0].customPosition.localPosition = new Vector3(2, 0, 4);
            Undo.FlushUndoRecordObjects();
            Assert.IsTrue(draft.IsDirty);
            Undo.PerformUndo(); Assert.IsFalse(draft.IsDirty);
            Undo.PerformRedo(); Assert.AreEqual(new Vector3(2, 0, 4), draft.windows[0].customPosition.localPosition);
            var copy = draft.windows[0].Copy(); copy.customPosition.localPosition = Vector3.left;
            Assert.AreEqual(new Vector3(2, 0, 4), draft.windows[0].customPosition.localPosition);
            draft.windows[0].customPosition.enabled = false;
            draft.ApplyTo(skill); draft.Reload();
            Assert.IsFalse(draft.IsDirty); Assert.IsFalse(draft.HasConflict);
            Assert.IsFalse(draft.windows[0].customPosition.enabled);
            Assert.AreEqual(new Vector3(2, 0, 4), draft.windows[0].customPosition.localPosition);
            draft.windows[0].customPosition.localPosition = Vector3.zero;
            draft.Reload(); Assert.AreEqual(new Vector3(2, 0, 4), draft.windows[0].customPosition.localPosition);
        }
        finally { Undo.ClearUndo(draft); Object.DestroyImmediate(draft); Object.DestroyImmediate(skill); }
    }

    [Test] public void LegacySnapshotsAndInvalidPositionsAreHandled()
    {
        var window = new DefensiveParryWindow();
        string json = JsonUtility.ToJson(window);
        string old = json.Replace(",\"customPosition\":" + JsonUtility.ToJson(window.customPosition), "");
        Assert.AreEqual(json, DefensiveParryTimelineSession.UpgradeImpactPhaseSnapshot(old));
        window.customPosition.enabled = true;
        window.customPosition.slideSeconds = 0f; Assert.IsFalse(window.IsValid);
        window.customPosition.slideSeconds = .22f;
        window.customPosition.localPosition = new Vector3(float.NaN, 0, 0); Assert.IsFalse(window.IsValid);
        window.customPosition.enabled = false; Assert.IsTrue(window.IsValid);
    }

    [Test] public void DamageProtectionReleasesOnlyItsOwnTokens()
        => VerifyDamageProtection(false);

    [Test] public void CustomSubstituteAllyProtectsStationaryPlayerAndReleasesOnlyOwnTokens()
        => VerifyDamageProtection(true);

    static void VerifyDamageProtection(bool customPosition)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var root = new GameObject("Parry protection test");
        var playerRoot = new GameObject("Protected player test");
        DefensiveParryRangeTests castFixture = null;
        try
        {
            var actor = root.AddComponent<AllyContext>(); actor.HealthSystem = root.AddComponent<HealthSystem>();
            var player = playerRoot.AddComponent<PlayerContext>(); player.HealthSystem = playerRoot.AddComponent<HealthSystem>();
            var guard = root.AddComponent<DefensiveParryController>();
            typeof(DefensiveParryController).GetField("ctx", hidden).SetValue(guard, actor);
            typeof(DefensiveParryController).GetField("player", hidden).SetValue(guard, player);
            if (customPosition)
            {
                castFixture = new DefensiveParryRangeTests(); castFixture.SetUp();
                var attack = (DefensiveParryAttack)typeof(DefensiveParryRangeTests).GetField("attack", hidden).GetValue(castFixture);
                attack.skill.defensiveParry.windows[0].customPosition.enabled = true;
                Assert.AreEqual(0, attack.WindowIndex);
                Assert.IsTrue((bool)typeof(DefensiveParryAttack).GetProperty("UsesCustomPosition", hidden).GetValue(attack));
                typeof(DefensiveParryController).GetField("attack", hidden).SetValue(guard, attack);
            }
            int other = player.HealthSystem.AcquireInvincibilityToken();
            typeof(DefensiveParryController).GetMethod("BeginDamageProtection", hidden).Invoke(guard, null);
            Assert.IsTrue(actor.HealthSystem.IsInvincible); Assert.IsTrue(player.HealthSystem.IsInvincible);
            typeof(DefensiveParryController).GetMethod("EndDamageProtection", hidden).Invoke(guard, null);
            Assert.IsFalse(actor.HealthSystem.IsInvincible); Assert.IsTrue(player.HealthSystem.IsInvincible);
            player.HealthSystem.ReleaseInvincibilityToken(other); Assert.IsFalse(player.HealthSystem.IsInvincible);
            typeof(DefensiveParryController).GetMethod("BeginDamageProtection", hidden).Invoke(guard, null);
            Assert.IsTrue(player.HealthSystem.IsInvincible, "The Ally must independently protect the stationary Player.");
            typeof(DefensiveParryController).GetMethod("EndDamageProtection", hidden).Invoke(guard, null);
            Assert.IsFalse(actor.HealthSystem.IsInvincible); Assert.IsFalse(player.HealthSystem.IsInvincible);
        }
        finally { Object.DestroyImmediate(root); Object.DestroyImmediate(playerRoot); castFixture?.TearDown(); }
    }
}
