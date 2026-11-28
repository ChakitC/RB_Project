#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;

public sealed class AnimationVfxSourceSelectionTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void DuplicateAndRenamePreservesSourceAndSelectsCopy(bool customDisplayName)
    {
        string key = System.Guid.NewGuid().ToString("N");
        string folder = "Assets/SkillCopyTest_" + key;
        UnityEditor.AssetDatabase.CreateFolder("Assets", "SkillCopyTest_" + key);
        try
        {
            string from = folder + "/Action05.asset", copy = folder + "/Action05 1.asset", to = folder + "/Action07.asset";
            var original = ScriptableObject.CreateInstance<SkillDefinition>();
            original.displayName = customDisplayName ? "Stomp" : "Action05";
            original.skillId = key;
            UnityEditor.AssetDatabase.CreateAsset(original, from);
            var reserved = ScriptableObject.CreateInstance<SkillDefinition>();
            reserved.skillId = "action05_1";
            UnityEditor.AssetDatabase.CreateAsset(reserved, folder + "/Reserved.asset");
            var step = ScriptableObject.CreateInstance<SkillDefinition>();
            step.name = "Step";
            step.skillId = key + "_step";
            UnityEditor.AssetDatabase.AddObjectToAsset(step, original);
            UnityEditor.EditorUtility.SetDirty(original);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(original);

            Assert.IsTrue(UnityEditor.AssetDatabase.CopyAsset(from, copy));
            var duplicate = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(copy);
            string id = duplicate.skillId;
            Assert.That(id, Is.Not.Empty.And.Not.EqualTo(key).And.Not.EqualTo(reserved.skillId));
            Assert.AreEqual(customDisplayName ? "Stomp" : "Action05 1", duplicate.displayName);
            Assert.IsEmpty(UnityEditor.AssetDatabase.RenameAsset(copy, "Action07"));
            UnityEditor.AssetDatabase.ImportAsset(to, UnityEditor.ImportAssetOptions.ForceUpdate);
            duplicate = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(to);
            Assert.AreEqual(id, duplicate.skillId);
            Assert.AreEqual(customDisplayName ? "Stomp" : "Action07", duplicate.displayName);
            Assert.AreEqual(customDisplayName ? "Action07 (Stomp)" : "Action07", AnimationVfxSourceAssetDropdown.SourceLabel(duplicate));
            CollectionAssert.Contains(AnimationVfxSourceAssetDropdown.FindSources(false), duplicate);
            var copiedStep = System.Array.Find(UnityEditor.AssetDatabase.LoadAllAssetsAtPath(to), o => o is SkillDefinition && o.name == "Step") as SkillDefinition;
            Assert.NotNull(copiedStep);
            Assert.That(copiedStep.skillId, Is.Not.EqualTo(step.skillId).And.Not.EqualTo(id));
            Assert.AreEqual(key, original.skillId);
            Assert.AreEqual(key + "_step", step.skillId);
            Assert.AreEqual(customDisplayName ? "Stomp" : "Action05", original.displayName);
        }
        finally { UnityEditor.AssetDatabase.DeleteAsset(folder); }
    }

    [Test]
    public void PickerMapsFinalHierarchyIdsToAssets()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var dropdown = new AnimationVfxSourceAssetDropdown(false, _ => { });
        var root = (UnityEditor.IMGUI.Controls.AdvancedDropdownItem)typeof(AnimationVfxSourceAssetDropdown).GetMethod("BuildRoot", flags).Invoke(dropdown, null);
        var map = (System.Collections.Generic.Dictionary<int, ScriptableObject>)typeof(AnimationVfxSourceAssetDropdown).GetField("assets", flags).GetValue(dropdown);
        foreach (var category in root.children)
        {
            if (category.name == "None (clear source)") Assert.That(map.ContainsKey(category.id), Is.True);
            foreach (var item in category.children)
                Assert.That(map.ContainsKey(item.id), Is.True, item.name);
        }
    }

    [Test]
    public void PreviewTransformRoundOffDoesNotDirtyCue()
    {
        var saved = new AnimationVfxCue { localPosition = new Vector3(1.68f, 1.96f, 2.24f), localEulerAngles = new Vector3(13.89813f, 152.0659f, 305.9455f) };
        var draft = JsonUtility.FromJson<AnimationVfxCue>(JsonUtility.ToJson(saved));
        draft.localPosition.z += 0.0000005f;
        draft.localEulerAngles.x += 0.000003f;
        draft.localScale.x += 0.0000003f;
        Assert.That(SkillAnimationVfxEditorWindow.CuesMatch(saved, draft), Is.True);
        Assert.That(draft.localPosition.z, Is.Not.EqualTo(saved.localPosition.z));
    }

    [Test]
    public void ActualTransformAndSettingsEditsRemainDirty()
    {
        var saved = new AnimationVfxCue();
        var draft = JsonUtility.FromJson<AnimationVfxCue>(JsonUtility.ToJson(saved));
        draft.localPosition.x = .001f;
        Assert.That(SkillAnimationVfxEditorWindow.CuesMatch(saved, draft), Is.False);
        draft.localPosition = saved.localPosition;
        draft.extraLife = .000001f;
        Assert.That(SkillAnimationVfxEditorWindow.CuesMatch(saved, draft), Is.False);
        draft.extraLife = saved.extraLife;
        draft.anchorMode = AnimationVfxAnchorMode.FollowAnchor;
        saved.anchorMode = AnimationVfxAnchorMode.WorldSpace;
        Assert.That(SkillAnimationVfxEditorWindow.CuesMatch(saved, draft), Is.False);
    }
}
#endif

