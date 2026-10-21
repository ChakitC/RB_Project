#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;

public sealed class AnimationVfxSourceSelectionTests
{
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

