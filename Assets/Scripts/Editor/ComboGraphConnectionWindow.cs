using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

internal sealed class ComboGraphConnectionWindow : EditorWindow
{
    ComboSettingGraphEditorWindow owner;
    SkillDefinition draftIdentity;
    string from, to, button;
    SkillDefinition skill;
    ComboNodeKind kind = ComboNodeKind.Skill;
    bool existing;
    Label binding, error;
    VisualElement fields;
    public static void Open(ComboSettingGraphEditorWindow owner, string from, string to)
    {
        var w = CreateInstance<ComboGraphConnectionWindow>(); w.owner = owner; w.draftIdentity = owner.DraftIdentity; w.from = from; w.to = to; w.existing = to != null;
        w.titleContent = new GUIContent("Add Next"); w.minSize = new Vector2(420, 310); w.Build(); w.ShowUtility();
    }
    void Build()
    {
        var root = rootVisualElement; root.Clear(); ComboSettingGraphEditorWindow.ApplyStyle(root); root.AddToClassList("popup");
        root.Add(new Label("ADD NEXT ACTION"));
        var mode = new DropdownField("Destination", new List<string> { "New Action", "Existing Action" }, existing ? 1 : 0);
        mode.RegisterValueChangedCallback(e => { existing = mode.index == 1; DrawFields(); }); root.Add(mode);
        fields = new VisualElement(); root.Add(fields); DrawFields();
        binding = new Label(ComboGraphBindingPicker.Label(button)); binding.AddToClassList("muted"); root.Add(binding);
        root.Add(new Button(() => ComboGraphBindingPicker.Open(p => { if(this == null) return; button = p; binding.text = ComboGraphBindingPicker.Label(p); })) { text = "Choose Button / Listen" });
        error = new Label(); error.AddToClassList("error"); error.AddToClassList("muted"); root.Add(error);
        var add = new Button(() =>
        {
            if (owner == null || owner.DraftIdentity != draftIdentity) { Close(); return; }
            if (owner.CreateConnection(from, existing ? to : null, existing ? null : skill, kind, button, out var reason)) Close();
            else error.text = reason;
        }) { text = "Add Connection" }; add.AddToClassList("primary"); root.Add(add);
        root.Add(new Button(Close) { text = "Cancel" });
    }
    void DrawFields()
    {
        fields.Clear();
        if (existing)
        {
            var ids = new List<string>(); var names = new List<string>();
            if(owner != null) foreach(var step in owner.DraftSteps) { ids.Add(step.EntryId); names.Add(ComboGraphCanvas.Name(step.executionSkill) + " · " + (ids.Count)); }
            if(ids.Count == 0) { fields.Add(new Label("Add an action first.")); to = null; return; }
            int index = Mathf.Max(0, ids.IndexOf(to)); to = ids[index];
            var picker = new DropdownField("Action", names, index); picker.RegisterValueChangedCallback(e => to = ids[picker.index]); fields.Add(picker);
        }
        else
        {
            var choices = owner != null ? owner.AvailableActions : new List<(SkillDefinition skill, ComboNodeKind kind, string category)>();
            var names = new List<string> { "Choose from character…" };
            foreach(var c in choices) names.Add(c.category + " · " + ComboGraphCanvas.Name(c.skill));
            var quick = new DropdownField("Library", names, 0);
            var asset = new ObjectField("Skill") { objectType = typeof(SkillDefinition), allowSceneObjects = false, value = skill };
            var type = new EnumField("Execution", kind);
            quick.RegisterValueChangedCallback(e => { if(quick.index <= 0) return; var c = choices[quick.index - 1]; skill = c.skill; kind = c.kind; asset.SetValueWithoutNotify(skill); type.SetValueWithoutNotify(kind); });
            asset.RegisterValueChangedCallback(e => { skill = e.newValue as SkillDefinition; if(skill?.UsesAerial == true) { kind = ComboNodeKind.Skill; type.SetValueWithoutNotify(kind); } });
            type.RegisterValueChangedCallback(e => kind = (ComboNodeKind)e.newValue);
            fields.Add(quick); fields.Add(asset); fields.Add(type);
        }
    }
}
