using NUnit.Framework;
using UnityEditor;
using UnityEngine;

internal static class CompositeSkillFixture
{
    internal static CompositeSkillPayloadDef Wrap(SkillDefinition owner, SkillPayloadDef payload)
    {
        if (payload is CompositeSkillPayloadDef existing) return existing;
        var root = ScriptableObject.CreateInstance<CompositeSkillPayloadDef>();
        var step = new PayloadStep();
        step.SetPayload(payload);
        root.AddStep(step);
        if (EditorUtility.IsPersistent(owner)) AssetDatabase.AddObjectToAsset(root, owner);
        return root;
    }

    internal static T Component<T>(this SkillDefinition skill) where T : SkillPayloadDef
    {
        Assert.That(skill.TryFindPayload(out T component), Is.True, typeof(T).Name);
        return component;
    }
}
