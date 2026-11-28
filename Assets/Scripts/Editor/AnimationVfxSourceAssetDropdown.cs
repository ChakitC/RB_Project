#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

// Build the asset inventory only when opening the picker, never on every repaint.
public sealed class AnimationVfxSourceAssetDropdown : AdvancedDropdown
{
    // Unity 6 keeps the editable query on the popup, outside AdvancedDropdownState.
    static readonly FieldInfo PopupField = typeof(AdvancedDropdown).GetField("m_WindowInstance",
        BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly PropertyInfo QueryProperty = PopupField?.FieldType.GetProperty("searchString",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    static readonly MethodInfo SubscribeToCancel = PopupField?.FieldType.GetEvent("selectionCanceled",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetAddMethod(true);
    static string QueryKey => $"RB.AnimationVfx.SourceAsset.Search.{PlayerSettings.productGUID}";
    readonly bool hitboxesOnly;
    readonly Action<ScriptableObject> selected;
    readonly Dictionary<int, ScriptableObject> assets = new();

    public AnimationVfxSourceAssetDropdown(bool hitboxesOnly, Action<ScriptableObject> selected)
        : base(new AdvancedDropdownState())
    {
        this.hitboxesOnly = hitboxesOnly;
        this.selected = selected;
        minimumSize = new Vector2(560, 360);
    }

    public static bool Supports(UnityEngine.Object asset, bool hitboxesOnly)
    {
        return asset is SkillDefinition ||
            (!hitboxesOnly && (asset is CharacterAnimProfileSO || asset is CutsceneDefSO));
    }

    public static string SourceLabel(ScriptableObject asset) =>
        asset is SkillDefinition skill && !string.IsNullOrWhiteSpace(skill.displayName) && skill.displayName != asset.name
            ? $"{asset.name} ({skill.displayName})" : asset.name;

    public void ShowPicker(Rect rect)
    {
        Show(rect);
        if (QueryProperty == null || PopupField.GetValue(this) is not EditorWindow popup) return;

        var previous = EditorPrefs.GetString(QueryKey, string.Empty);
        if (previous.Length > 0) QueryProperty.SetValue(popup, previous);
        SubscribeToCancel?.Invoke(popup, new object[] { (Action)RememberQuery });
    }

    void RememberQuery()
    {
        if (QueryProperty == null || PopupField.GetValue(this) is not EditorWindow popup) return;
        EditorPrefs.SetString(QueryKey, (string)QueryProperty.GetValue(popup) ?? string.Empty);
    }

    public static List<ScriptableObject> FindSources(bool hitboxesOnly)
    {
        string filter = "t:SkillDefinition";
        if (!hitboxesOnly) filter += " t:CharacterAnimProfileSO t:CutsceneDefSO";
        // Load subassets as well: execution skills can be embedded in a combo asset.
        var sources = AssetDatabase.FindAssets(filter).Select(AssetDatabase.GUIDToAssetPath).Distinct()
            .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<ScriptableObject>()
            .Where(asset => Supports(asset, hitboxesOnly)).Distinct().ToList();
        // Combo steps are reached through Entry. Keep skills with no selectable
        // owning step visible, and compare references rather than names or folders.
        var comboSkills = new HashSet<SkillDefinition>(sources.OfType<SkillDefinition>()
            .Where(combo => combo.IsCombo && combo.ComboSteps != null).SelectMany(combo => combo.ComboSteps)
            .Where(step => step.executionSkill != null && !string.IsNullOrWhiteSpace(step.EntryId))
            .Select(step => step.executionSkill));
        return sources.Where(asset => !(asset is SkillDefinition skill) || !comboSkills.Contains(skill))
            .OrderBy(asset => asset.name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    protected override AdvancedDropdownItem BuildRoot()
    {
        assets.Clear();
        int id = 0;
        var root = new AdvancedDropdownItem("Source Asset") { id = id++ };
        var none = new AdvancedDropdownItem("None (clear source)") { id = id++ };
        root.AddChild(none);
        assets.Add(none.id, null);
        foreach (var category in FindSources(hitboxesOnly).GroupBy(Category))
        {
            var group = new AdvancedDropdownItem(category.Key) { id = id++ };
            root.AddChild(group);
            foreach (var asset in category)
            {
                string path = AssetDatabase.GetAssetPath(asset);
                string name = SourceLabel(asset);
                var item = new AdvancedDropdownItem($"{name} — {path}") { id = id++,
                    icon = AssetDatabase.GetCachedIcon(path) as Texture2D };
                group.AddChild(item);
                // AddChild assigns the hierarchy-derived ID in Unity 6.
                assets.Add(item.id, asset);
            }
        }
        return root;
    }

    static string Category(ScriptableObject asset)
    {
        if (asset is SkillDefinition skill) return skill.IsCombo ? "Combo Skills" : "Skills";
        if (asset is CharacterAnimProfileSO) return "Animation Profiles";
        return "Cutscenes";
    }

    protected override void ItemSelected(AdvancedDropdownItem item)
    {
        RememberQuery();
        if (assets.TryGetValue(item.id, out var asset) && (asset == null || Supports(asset, hitboxesOnly)))
            selected(asset);
    }
}
#endif
