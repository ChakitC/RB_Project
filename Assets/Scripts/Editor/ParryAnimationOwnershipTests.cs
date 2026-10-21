#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ParryAnimationOwnershipTests
{
    [Test]
    public void MigrationPreservesAllFieldsSupportsUndoAndDoesNotOverwriteAuthoredData()
    {
        var legacy = AssetDatabase.LoadAssetAtPath<ParryAnimationProfile>("Assets/Data/DefensiveParry/AiresParryAnimation.asset");
        var profile = ScriptableObject.CreateInstance<CharacterAnimProfileSO>();
        try
        {
            Assert.That(ParryAnimationProfileMigration.TryMigrate(profile, legacy), Is.True);
            Undo.FlushUndoRecordObjects();
            Assert.That(JsonUtility.ToJson(profile.parry), Is.EqualTo(JsonUtility.ToJson(ParryAnimationSettings.FromLegacy(legacy))));
            Undo.PerformUndo(); Assert.That(profile.parry.HasClips, Is.False);
            Undo.PerformRedo(); Assert.That(profile.parry.IsConfigured, Is.True);
            profile.parry.beginSeconds = .9f;
            Assert.That(ParryAnimationProfileMigration.TryMigrate(profile, legacy), Is.False);
            Assert.That(profile.parry.beginSeconds, Is.EqualTo(.9f));
        }
        finally { Undo.ClearUndo(profile); Object.DestroyImmediate(profile); }
    }

    [Test]
    public void CharacterAndOverrideProfilesOwnParryEvenWhenGuardSettingsAreShared()
    {
        var root = new GameObject("Parry animation ownership"); root.SetActive(false);
        var character = ScriptableObject.CreateInstance<CharacterStats>();
        var profile = ScriptableObject.CreateInstance<CharacterAnimProfileSO>();
        var other = ScriptableObject.CreateInstance<CharacterAnimProfileSO>();
        var guard = ScriptableObject.CreateInstance<DefensiveParryActorProfile>();
        try
        {
            var context = root.AddComponent<EnemyContext>();
            var brain = root.AddComponent<CharacterAnimBrain>();
            var controller = root.AddComponent<DefensiveParryController>();
            context.baseStats = character;
            character.animProfile = profile; character.defensiveParry = guard;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(CharacterAnimBrain).GetField("ctx", flags).SetValue(brain, context);
            typeof(DefensiveParryController).GetField("ctx", flags).SetValue(controller, context);
            context.ResolveReferences();
            Assert.That(brain.ParryAnimation, Is.SameAs(profile.parry));
            Assert.That(controller.AnimationSettings, Is.SameAs(profile.parry));
            brain.SetAnimProfileOverride(other);
            Assert.That(controller.AnimationSettings, Is.SameAs(other.parry));
            brain.ClearAnimProfileOverride();
            character.animProfile = other;
            Assert.That(controller.AnimationSettings, Is.SameAs(other.parry));
            Assert.That(controller.Settings, Is.SameAs(guard));
            var resolve = typeof(DefensiveParryController).GetMethod("ResolveProfile", flags);
            Assert.That(resolve.Invoke(controller, null), Is.False, "Missing character Parry clips must fail readiness.");
        }
        finally
        {
            Object.DestroyImmediate(root); Object.DestroyImmediate(character);
            Object.DestroyImmediate(profile); Object.DestroyImmediate(other); Object.DestroyImmediate(guard);
        }
    }

    [Test]
    public void ProductionProfilesHaveIndependentParrySettings()
    {
        var aires = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>("Assets/Data/Animation/Aires/Aires_AnimProfile.asset");
        foreach (string name in new[] { "Aires", "Roma", "Feno", "Milano" })
        {
            var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>($"Assets/Data/Animation/{name}/{name}_AnimProfile.asset");
            Assert.That(profile.parry.IsConfigured, Is.True, name);
            if (profile != aires) Assert.That(profile.parry, Is.Not.SameAs(aires.parry));
        }
        var snapshot = aires.parry.Copy();
        snapshot.beginSeconds += 1f;
        Assert.That(snapshot.beginSeconds, Is.Not.EqualTo(aires.parry.beginSeconds));
    }
}
#endif
