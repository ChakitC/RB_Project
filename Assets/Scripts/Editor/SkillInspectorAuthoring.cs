#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

internal static class SkillInspectorAuthoring
{
    internal static List<string> FindBlockingReferences(SkillDefinition owner, SkillPayloadDef root, UnityEngine.Object allowedOwner = null, string allowedProperty = null)
    {
        EditorUtility.DisplayProgressBar("Change Skill Execution", "Checking asset and scene references...", .5f);
        try { return CollectBlockingReferences(owner, root, allowedOwner, allowedProperty); }
        finally { EditorUtility.ClearProgressBar(); }
    }

    static List<string> CollectBlockingReferences(SkillDefinition owner, SkillPayloadDef root,
        UnityEngine.Object allowedOwner, string allowedProperty)
    {
        var removed = SkillPayloadAssetUtility.GetReachablePayloads(root)
            .Where(p => SkillPayloadAssetUtility.IsEmbedded(owner, p)).ToHashSet();
        var issues = new List<string>();
        if (removed.Count == 0) return issues;
        string ownerPath = AssetDatabase.GetAssetPath(owner);
        string guid = AssetDatabase.AssetPathToGUID(ownerPath);
        var ids = new HashSet<string>();
        foreach (var p in removed)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(p, out string _, out long id);
            ids.Add(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        // Same-file references omit the GUID. Inspect surviving objects by property.
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(ownerPath))
        {
            if (obj == null || (obj is SkillPayloadDef payload && removed.Contains(payload))) continue;
            using var so = new SerializedObject(obj);
            var it = so.GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ObjectReference &&
                    it.objectReferenceValue is SkillPayloadDef target && removed.Contains(target) &&
                    !(obj == owner && it.propertyPath == "payload") &&
                    !(obj == allowedOwner && it.propertyPath == allowedProperty))
                    issues.Add(ownerPath + " / " + obj.name + "." + it.propertyPath);
        }
        // Disk scan is only performed for an explicit destructive authoring action,
        // never during repaint. YAML also covers unopened scenes without loading them.
        foreach (string path in AssetDatabase.GetAllAssetPaths())
        {
            if (path == ownerPath || !File.Exists(path) ||
                !(path.EndsWith(".asset") || path.EndsWith(".prefab") || path.EndsWith(".unity"))) continue;
            if (!AssetDatabase.GetDependencies(path, false).Contains(ownerPath)) continue;
            string text = File.ReadAllText(path);
            if (!text.StartsWith("%YAML"))
            {
                if (AssetDatabase.GetDependencies(path, false).Contains(ownerPath))
                    issues.Add(path + " (binary asset depends on this skill; cannot verify sub-asset references)");
                continue;
            }
            if (!text.Contains(guid)) continue;
            foreach (Match match in Regex.Matches(text, @"\{[^{}]*\bfileID:\s*(-?\d+)[^{}]*\}"))
                if (ids.Contains(match.Groups[1].Value) && match.Value.Contains(guid))
                    issues.Add(path + " : " + match.Value);
        }
        // Include unsaved in-memory references as well as the saved YAML.
        foreach (var obj in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
        {
            if (obj is not MonoBehaviour && obj is not ScriptableObject) continue;
            if (obj is UnityEditor.Editor || obj is EditorWindow) continue;
            if (obj == owner || (obj is SkillPayloadDef p && removed.Contains(p))) continue;
            using var so = new SerializedObject(obj);
            var it = so.GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ObjectReference &&
                    it.objectReferenceValue is SkillPayloadDef target && removed.Contains(target) &&
                    !(obj == allowedOwner && it.propertyPath == allowedProperty))
                    issues.Add(obj.name + " / " + it.propertyPath + " (loaded object)");
        }
        return issues.Distinct().ToList();
    }

    internal static bool ChangeType(SkillDefinition skill, bool combo, Type executionType,
        Func<string, bool> confirm, out string error)
    {
        error = null;
        if (!combo && executionType == null) executionType = typeof(CompositeSkillPayloadDef);
        if (!combo && executionType != typeof(CompositeSkillPayloadDef))
        { error = "Select a payload on a Composite step."; return false; }
        if (skill.IsCombo == combo && (combo ? skill.payload == null : skill.payload?.GetType() == executionType)) return true;
        if (executionType != null && (executionType.IsAbstract || !typeof(SkillPayloadDef).IsAssignableFrom(executionType)))
        { error = "Choose a concrete execution type."; return false; }
        if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(skill)))
        { error = "Save the skill as an asset first."; return false; }
        if (skill.payload != null)
        {
            var graph = SkillPayloadAssetUtility.GetReachablePayloads(skill.payload);
            if (!confirm("Replace execution on '" + skill.name + "'?\n\nRemoved embedded execution: " +
                string.Join(", ", graph.Where(p => SkillPayloadAssetUtility.IsEmbedded(skill, p)).Select(p => p.name)) +
                "\n\nOther skill values and combo step assets are preserved. This action supports Undo.")) return false;
            var blockers = FindBlockingReferences(skill, skill.payload);
            if (blockers.Count > 0) { error = "Execution is referenced elsewhere:\n" + string.Join("\n", blockers); return false; }
        }
        if (!SkillAnimationVfxEditorWindow.PrepareInspectorEdit(skill)) return false;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Change Skill Type");
        try
        {
            if (combo || executionType == null) SkillPayloadAssetUtility.RemoveExecution(skill);
            else SkillPayloadAssetUtility.ReplaceWithEmbedded(skill, executionType);
            Undo.RecordObject(skill, "Change Skill Mode");
            skill.comboEnabled = combo;
            EditorUtility.SetDirty(skill);
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
            Undo.IncrementCurrentGroup();
            return true;
        }
        catch (Exception ex)
        {
            Undo.RevertAllDownToGroup(group);
            error = ex.Message;
            return false;
        }
    }
}
#endif
