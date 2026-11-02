using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class SkillUsageIndexTests
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type Index => Type.GetType("SkillExecutionUsageIndex, Assembly-CSharp-Editor", true);
    readonly List<Object> temporary = new();
    string folder;
    static object Call(string method, params object[] args) => Index.GetMethod(method, Flags).Invoke(null, args);
    static object State(string field) => Index.GetField(field, Flags).GetValue(null);
    static Type Runtime(string name) => Type.GetType(name + ", Assembly-CSharp", true);

    ScriptableObject Make(string type, string name = null)
    {
        var value = ScriptableObject.CreateInstance(Runtime(type));
        temporary.Add(value);
        if (name != null)
        {
            if (folder == null)
            {
                string suffix = "UsageIndex_" + Guid.NewGuid().ToString("N");
                AssetDatabase.CreateFolder("Assets/Tests/SkillDefinition", suffix);
                folder = "Assets/Tests/SkillDefinition/" + suffix;
            }
            AssetDatabase.CreateAsset(value, folder + "/" + name + ".asset");
        }
        return value;
    }

    static void Bind(Object owner, string field, Object value)
    {
        using var serialized = new SerializedObject(owner);
        serialized.FindProperty(field).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(owner);
    }

    static bool TryKnown(Object skill, out bool known)
    {
        object[] args = { skill, false };
        bool ready = (bool)Call("TryHasKnownUsage", args);
        known = (bool)args[1];
        return ready;
    }

    static string Kinds(Object skill)
    {
        var names = new List<string>();
        foreach (var kind in (IEnumerable)Call("GetKinds", skill)) names.Add(kind.ToString());
        names.Sort(StringComparer.Ordinal);
        return string.Join(",", names);
    }

    static IEnumerator WaitUntilReady(Object skill)
    {
        double deadline = EditorApplication.timeSinceStartup + 60;
        while (!TryKnown(skill, out _))
        {
            Assert.That(EditorApplication.timeSinceStartup, Is.LessThan(deadline), "Incremental usage rebuild did not finish.");
            yield return null;
        }
    }

    [TearDown]
    public void Cleanup()
    {
        Call("Invalidate");
        if (folder != null) AssetDatabase.DeleteAsset(folder);
        for (int i = temporary.Count - 1; i >= 0; i--)
            if (temporary[i] != null && !EditorUtility.IsPersistent(temporary[i])) Object.DestroyImmediate(temporary[i]);
        temporary.Clear();
        folder = null;
    }

    [Test]
    public void ColdInspectorLookupQueuesOneBuildWithoutPublishingPartialResults()
    {
        var skill = Make("SkillDefinition");
        Call("Invalidate");
        Assert.That(TryKnown(skill, out var known), Is.False);
        Assert.That(known, Is.False);
        Assert.That(State("usages"), Is.Null);
        object pending = State("pendingBuild");
        Assert.That(pending, Is.Not.Null);
        Assert.That(TryKnown(skill, out _), Is.False);
        Assert.That(State("pendingBuild"), Is.SameAs(pending));
        Assert.That(State("usages"), Is.Null);
        Call("Invalidate");
        Assert.That(State("pendingBuild"), Is.Null);
    }

    [UnityTest]
    public IEnumerator IncrementalResultsPreserveMeleeDualPrefabAndUnknownBindings()
    {
        var melee = Make("SkillDefinition", "Melee");
        var dual = Make("SkillDefinition", "Dual");
        var standard = Make("SkillDefinition", "Standard");
        var unknown = Make("SkillDefinition", "Unknown");
        var profile = Make("CharacterAnimProfileSO", "Profile");
        Bind(profile, "lightMeleeSkill", melee);
        Bind(profile, "heavyMeleeSkill", dual);
        var actor = new GameObject("Usage binding");
        temporary.Add(actor);
        var component = actor.AddComponent(Runtime("SetAnimationVfxData"));
        Bind(component, "sourceAsset", standard);
        PrefabUtility.SaveAsPrefabAsset(actor, folder + "/Standard.prefab");
        Bind(component, "sourceAsset", dual);
        PrefabUtility.SaveAsPrefabAsset(actor, folder + "/Dual.prefab");
        Object.DestroyImmediate(actor);
        yield return null; // Flush project-change notifications before requesting a snapshot.
        Call("Invalidate");
        Assert.That(TryKnown(melee, out _), Is.False);
        yield return WaitUntilReady(melee);
        Assert.That(Kinds(melee), Is.EqualTo("BasicMelee"));
        Assert.That(Kinds(dual), Is.EqualTo("BasicMelee,StandardSkill"));
        Assert.That(Kinds(standard), Is.EqualTo("StandardSkill"));
        Assert.That(TryKnown(standard, out var known), Is.True);
        Assert.That(known, Is.True);
        Assert.That(TryKnown(unknown, out known), Is.True);
        Assert.That(known, Is.False);
        Assert.That(Kinds(unknown), Is.EqualTo("StandardSkill"));
        string before = Kinds(melee) + Kinds(dual) + Kinds(standard);
        Call("Rebuild");
        Assert.That(Kinds(melee) + Kinds(dual) + Kinds(standard), Is.EqualTo(before));
    }

    [UnityTest]
    public IEnumerator InvalidatingPendingBuildUsesTheReplacementBinding()
    {
        var oldSkill = Make("SkillDefinition", "Old");
        var newSkill = Make("SkillDefinition", "New");
        var profile = Make("CharacterAnimProfileSO", "Profile");
        Bind(profile, "meleeSkill", oldSkill);
        yield return null;
        Call("Invalidate");
        TryKnown(oldSkill, out _);
        object pending = State("pendingBuild");
        Call("UpdatePendingBuild");
        Bind(profile, "meleeSkill", newSkill);
        Call("Invalidate");
        Assert.That(State("pendingBuild"), Is.Null);
        Assert.That(State("usages"), Is.Null);
        TryKnown(newSkill, out _);
        Assert.That(State("pendingBuild"), Is.Not.SameAs(pending));
        yield return WaitUntilReady(newSkill);
        Assert.That(Kinds(newSkill), Is.EqualTo("BasicMelee"));
        TryKnown(oldSkill, out var oldKnown);
        Assert.That(oldKnown, Is.False);
    }

    [Test]
    public void BlockingValidationCompletesAndCancelsPendingInspectorBuild()
    {
        var skill = Make("SkillDefinition", "Melee");
        Bind(Make("CharacterAnimProfileSO", "Profile"), "meleeSkill", skill);
        Call("Invalidate");
        TryKnown(skill, out _);
        Assert.That(Kinds(skill), Is.EqualTo("BasicMelee"));
        Assert.That(State("pendingBuild"), Is.Null);
        Assert.That(TryKnown(skill, out var known), Is.True);
        Assert.That(known, Is.True);
    }

    [TestCase("SkillDefinition", "baseDamage", false)]
    [TestCase("SkillDefinition", "skillClip._FadeDuration", false)]
    [TestCase("SkillDefinition", "comboEnabled", true)]
    [TestCase("SkillDefinition", "comboSteps.Array.size", true)]
    [TestCase("SkillDefinition", "comboSteps.Array.data[0].executionSkill", true)]
    [TestCase("CharacterAnimProfileSO", "lightMeleeSkill", true)]
    [TestCase("CharacterAnimProfileSO", "idleClip", false)]
    [TestCase("CharacterStats", "chainAttackSkill", true)]
    [TestCase("CharacterStats", "skillSlots.Array.size", true)]
    [TestCase("CharacterStats", "maxHealth", false)]
    [TestCase("SkillHelperDef", "skill", true)]
    public void UndoEditsInvalidateOnlyPossibleUsageBindings(string type, string path, bool invalidates)
    {
        var owner = Make(type);
        var field = Index.GetField("usages", Flags);
        var cached = Activator.CreateInstance(field.FieldType);
        field.SetValue(null, cached);
        var changes = new[] { new UndoPropertyModification { currentValue = new PropertyModification { target = owner, propertyPath = path } } };
        Assert.That(Call("OnPostprocessModifications", (object)changes), Is.SameAs(changes));
        Assert.That(State("usages"), invalidates ? Is.Null : Is.SameAs(cached));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ComponentReferenceAdditionAndRemovalInvalidateButTransformEditDoesNot(bool removing)
    {
        var actor = new GameObject("Usage undo");
        temporary.Add(actor);
        var field = Index.GetField("usages", Flags);
        var cached = Activator.CreateInstance(field.FieldType);
        field.SetValue(null, cached);
        Call("OnPostprocessModifications", (object)new[] { new UndoPropertyModification { currentValue = new PropertyModification { target = actor.transform, propertyPath = "m_LocalPosition.x", value = "1" } } });
        Assert.That(State("usages"), Is.SameAs(cached));
        var component = actor.AddComponent(Runtime("SetAnimationVfxData"));
        var reference = new PropertyModification { target = component, propertyPath = "sourceAsset", objectReference = Make("SkillDefinition") };
        var change = removing ? new UndoPropertyModification { previousValue = reference } : new UndoPropertyModification { currentValue = reference };
        Call("OnPostprocessModifications", (object)new[] { change });
        Assert.That(State("usages"), Is.Null);
    }
}
