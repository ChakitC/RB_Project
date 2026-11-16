using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Execution modes come from authoring bindings, not a skill's Inspector preview.</summary>
[InitializeOnLoad]
public static class SkillExecutionUsageIndex
{
    static Dictionary<SkillDefinition, HashSet<SkillExecutionKind>> usages;
    static readonly SkillExecutionKind[] Standard = { SkillExecutionKind.StandardSkill };
    static Dictionary<SkillDefinition, HashSet<SkillExecutionKind>> pendingUsages;
    static IEnumerator pendingBuild;
    const double UpdateBudgetSeconds = .004;

    static SkillExecutionUsageIndex()
    {
        EditorApplication.projectChanged += Invalidate;
        UnityEditor.SceneManagement.EditorSceneManager.sceneSaved += _ => Invalidate();
        Undo.undoRedoPerformed += Invalidate;
        Undo.postprocessModifications += OnPostprocessModifications;
    }

    public static void Invalidate()
    {
        CancelPendingBuild();
        usages = null;
    }

    static UndoPropertyModification[] OnPostprocessModifications(UndoPropertyModification[] modifications)
    {
        foreach (var modification in modifications)
            if (AffectsUsage(modification.previousValue) || AffectsUsage(modification.currentValue))
            {
                Invalidate();
                break;
            }
        return modifications;
    }

    static bool AffectsUsage(PropertyModification modification)
    {
        if (modification?.target == null) return false;
        string path = modification.propertyPath ?? "";
        if (modification.target is SkillDefinition)
            return path == "comboEnabled" || path == "comboFlowMode" || path == "comboSteps" || path.StartsWith("comboSteps.", StringComparison.Ordinal);
        if (modification.target is CharacterAnimProfileSO)
            return path == "meleeSkill" || path == "lightMeleeSkill" || path == "heavyMeleeSkill";
        if (modification.target is CharacterStats)
            return path == "playerComboSkill" || path == "chainAttackSkill" || path == "skillSlots" || path.StartsWith("skillSlots.", StringComparison.Ordinal);
        if (modification.target is SkillHelperDef || modification.target is SkillChainDef ||
            modification.target is PartyFollowUpSkillDef || modification.target is ChainAttackSequenceDef ||
            modification.target is HelperChainAttackSequenceDef) return true;
        // References removed from arrays may be reported only as a size change.
        return modification.objectReference is SkillDefinition ||
            (modification.target is Component && path.EndsWith(".Array.size", StringComparison.Ordinal));
    }

    /// <summary>Inspector lookup: queue a sliced rebuild without blocking the GUI or returning partial results.</summary>
    public static bool TryHasKnownUsage(SkillDefinition skill, out bool known)
    {
        known = false;
        if (usages != null)
        {
            known = skill != null && usages.ContainsKey(skill);
            return true;
        }
        if (pendingBuild == null)
        {
            pendingUsages = new Dictionary<SkillDefinition, HashSet<SkillExecutionKind>>();
            pendingBuild = BuildIndex(pendingUsages);
            EditorApplication.update += UpdatePendingBuild;
        }
        return false;
    }

    static void UpdatePendingBuild()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        double deadline = EditorApplication.timeSinceStartup + UpdateBudgetSeconds;
        try
        {
            while (pendingBuild != null)
            {
                if (!pendingBuild.MoveNext())
                {
                    usages = pendingUsages;
                    CancelPendingBuild();
                    return;
                }
                if (EditorApplication.timeSinceStartup >= deadline) return;
            }
        }
        catch
        {
            CancelPendingBuild();
            throw;
        }
    }

    static void CancelPendingBuild()
    {
        EditorApplication.update -= UpdatePendingBuild;
        (pendingBuild as IDisposable)?.Dispose();
        pendingBuild = null;
        pendingUsages = null;
    }

    public static bool HasKnownUsage(SkillDefinition skill)
    {
        if (usages == null) Rebuild();
        return skill != null && usages.ContainsKey(skill);
    }

    public static IReadOnlyList<SkillExecutionKind> GetKinds(SkillDefinition skill)
    {
        if (usages == null) Rebuild();
        if (skill == null || !usages.TryGetValue(skill, out var kinds) || kinds.Count == 0)
            return Standard;
        var result = new List<SkillExecutionKind>(kinds);
        result.Sort();
        return result;
    }

    public static void Rebuild()
    {
        CancelPendingBuild();
        var rebuilt = new Dictionary<SkillDefinition, HashSet<SkillExecutionKind>>();
        var build = BuildIndex(rebuilt);
        try { while (build.MoveNext()) { } }
        finally { (build as IDisposable)?.Dispose(); }
        usages = rebuilt;
    }

    static IEnumerator BuildIndex(Dictionary<SkillDefinition, HashSet<SkillExecutionKind>> result)
    {
        void Add(SkillDefinition skill, SkillExecutionKind kind)
        {
            if (skill == null) return;
            if (!result.TryGetValue(skill, out var kinds)) result.Add(skill, kinds = new HashSet<SkillExecutionKind>());
            kinds.Add(kind);
        }

        var skillPaths = new Dictionary<string, SkillDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (string guid in AssetDatabase.FindAssets("t:SkillDefinition", new[] { "Assets" }))
        {
            yield return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            if (skill == null) continue;
            skillPaths[path] = skill;
            if (!skill.TryGetCombo(out var steps)) continue;
            foreach (var step in steps) Add(step.executionSkill,
                skill.IsComboGraph && step.graphKind == ComboNodeKind.Skill ? SkillExecutionKind.StandardSkill : SkillExecutionKind.BasicMelee);
        }

        foreach (string guid in AssetDatabase.FindAssets("t:CharacterAnimProfileSO", new[] { "Assets" }))
        {
            yield return null;
            var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (profile == null) continue;
            Add(profile.meleeSkill, SkillExecutionKind.BasicMelee);
            Add(profile.lightMeleeSkill, SkillExecutionKind.BasicMelee);
            Add(profile.heavyMeleeSkill, SkillExecutionKind.BasicMelee);
        }

        // Only execution bindings count. Character voice/cosmetic matching references do not.
        foreach (string guid in AssetDatabase.FindAssets("t:CharacterStats", new[] { "Assets" }))
        {
            yield return null;
            var stats = AssetDatabase.LoadAssetAtPath<CharacterStats>(AssetDatabase.GUIDToAssetPath(guid));
            if (stats == null) continue;
            Add(stats.playerComboSkill, SkillExecutionKind.StandardSkill);
            Add(stats.chainAttackSkill, SkillExecutionKind.StandardSkill);
            if (stats.skillSlots == null) continue;
            foreach (var slot in stats.skillSlots)
                if (slot?.options != null)
                    foreach (var option in slot.options) Add(option?.ActiveSkillAsset, SkillExecutionKind.StandardSkill);
        }

        string[] ownerTypes = { "SkillHelperDef", "SkillChainDef", "PartyFollowUpSkillDef",
            "ChainAttackSequenceDef", "HelperChainAttackSequenceDef" };
        foreach (string ownerType in ownerTypes)
            foreach (string guid in AssetDatabase.FindAssets("t:" + ownerType, new[] { "Assets" }))
            {
                yield return null;
                var owner = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (owner == null) continue;
                using var serialized = new SerializedObject(owner);
                var property = serialized.GetIterator();
                while (property.Next(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue is SkillDefinition skill)
                        Add(skill, SkillExecutionKind.StandardSkill);
            }

        // Direct scene/prefab skill bindings are standard casts; melee references live in
        // profiles/Combo assets. Nonrecursive dependencies avoid classifying their children twice.
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab t:Scene", new[] { "Assets" }))
        {
            yield return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                if (skillPaths.TryGetValue(dependency, out var skill)) Add(skill, SkillExecutionKind.StandardSkill);
        }
    }

    public static void CollectIssues(SkillDefinition skill, List<SkillValidationIssue> issues)
    {
        if (skill == null || issues == null) return;
        // Combo containers validate children using the execution kind authored on each node.
        if (skill.IsCombo)
        {
            skill.CollectValidationIssues(issues, includeAuthoring: true);
            return;
        }
        foreach (var kind in GetKinds(skill))
        {
            var diagnostics = new List<SkillValidationIssue>();
            skill.CollectValidationIssues(diagnostics, kind, includeAuthoring: true);
            foreach (var issue in diagnostics)
                issues.Add(new SkillValidationIssue(issue.Code, issue.Severity, issue.Skill,
                    string.IsNullOrEmpty(issue.Location) ? kind.ToString() : $"{kind} / {issue.Location}",
                    issue.StepId, issue.Message, issue.Payload, issue.RequiredUpgradeId));
        }
    }
}
