using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

internal sealed class SkillAssetIdentityPostprocessor : AssetPostprocessor
{
    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        foreach (string path in deleted) SkillAssetCreationTracker.Take(path);
        foreach (string path in imported)
        {
            if (!SkillAssetCreationTracker.Take(path)) continue;
            if (IsSkillFile(path)) AssignCopyIds(path, AssetDatabase.LoadAssetAtPath<SkillDefinition>(path));
        }

        for (int i = 0; i < moved.Length; i++)
        {
            string oldName = Path.GetFileNameWithoutExtension(movedFrom[i]);
            string newName = Path.GetFileNameWithoutExtension(moved[i]);
            if (oldName == newName || !moved[i].EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
            if (!IsSkillFile(moved[i])) continue;
            var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(moved[i]);
            if (skill.displayName == oldName)
            {
                skill.displayName = newName;
                EditorUtility.SetDirty(skill);
                AssetDatabase.SaveAssetIfDirty(skill);
            }
        }
    }

    static bool IsSkillFile(string path) => typeof(SkillDefinition).IsAssignableFrom(AssetDatabase.GetMainAssetTypeAtPath(path));

    static void AssignCopyIds(string path, SkillDefinition root)
    {
        var skills = AssetDatabase.LoadAllAssetsAtPath(path).OfType<SkillDefinition>().ToArray();
        if (skills.All(skill => string.IsNullOrEmpty(skill.SkillDefinitionId))) return;
        var others = AssetDatabase.FindAssets("t:SkillDefinition").Select(AssetDatabase.GUIDToAssetPath)
            .Where(otherPath => otherPath != path).SelectMany(AssetDatabase.LoadAllAssetsAtPath)
            .OfType<SkillDefinition>().ToLookup(skill => skill.SkillDefinitionId);
        var used = new HashSet<string>(others.Select(group => group.Key));
        used.UnionWith(skills.Select(skill => skill.SkillDefinitionId));
        string fileName = Path.GetFileNameWithoutExtension(path);
        bool changed = false;
        foreach (var skill in skills)
        {
            var id = skill.SkillDefinitionId;
            if (string.IsNullOrEmpty(id) || !others.Contains(id)) continue;
            if (skill == root && others[id].Any(source => source.name == skill.displayName && source.displayName == skill.displayName))
                skill.displayName = fileName;
            string prefix = SkillDefinition.NormalizeSkillId(skill == root ? fileName : fileName + "_" + skill.name).Replace(' ', '_');
            string candidate = prefix;
            for (int suffix = 2; !used.Add(candidate); suffix++) candidate = prefix + "_" + suffix;
            skill.skillId = candidate;
            EditorUtility.SetDirty(skill);
            changed = true;
        }
        if (changed) AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path));
    }
}
