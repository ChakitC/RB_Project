#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class SkillPayloadValidationTool
{
    // ไม่ใช้ EditorUtility.DisplayDialog — modal dialog บล็อก editor ทั้งตัวจน automation/MCP เรียก menu item
    // นี้แล้วค้างรอจนกว่าจะมีคนกด OK. ValidateAllSkills log ผลลัพธ์เต็มลง Console อยู่แล้ว.
    [MenuItem("Tools/RB/Skills/Validate Embedded Payloads")]
    private static void ValidateMenu()
    {
        ValidateAllSkills(logResult: true);
    }

    public static int ValidateAllSkills(bool logResult)
    {
        int issueCount = 0;
        var report = new StringBuilder();
        SkillExecutionUsageIndex.Rebuild();

        foreach (SkillDefinition skill in FindAllSkills())
        {
            var issues = new List<string>();
            var diagnostics = new List<SkillValidationIssue>();
            SkillExecutionUsageIndex.CollectIssues(skill, diagnostics);
            foreach (var diagnostic in diagnostics)
                if (diagnostic.Severity == SkillValidationSeverity.Error) issues.Add(diagnostic.ToString());
            if (issues.Count == 0)
                continue;

            issueCount += issues.Count;
            report.AppendLine($"{AssetDatabase.GetAssetPath(skill)}:");
            for (int i = 0; i < issues.Count; i++)
                report.AppendLine($"- {issues[i]}");
        }

        if (logResult)
        {
            if (issueCount == 0)
                Debug.Log("All SkillDefinition assets have valid embedded payload ownership graphs.");
            else
                Debug.LogError($"Skill payload validation found {issueCount} issues.\n{report}");
        }

        return issueCount;
    }

    internal static void ValidateSkill(SkillDefinition skill, List<string> issues)
        => ValidateSkillForExecution(skill, SkillExecutionKind.StandardSkill, issues);

    internal static void ValidateSkillForExecution(SkillDefinition skill, SkillExecutionKind kind, List<string> issues)
    {
        if (skill == null)
        {
            issues.Add("Skill asset could not be loaded.");
            return;
        }
        var diagnostics = new List<SkillValidationIssue>();
        skill.CollectValidationIssues(diagnostics, kind, includeAuthoring: true);
        foreach (var diagnostic in diagnostics)
            if (diagnostic.Severity == SkillValidationSeverity.Error)
                issues.Add(diagnostic.ToString());
    }
    [MenuItem("Tools/RB/Skills/Preview Composite Migration")]
    static void PreviewMigration() => MigrateLegacySkills(false);

    [MenuItem("Tools/RB/Skills/Convert Legacy Executions To Composite")]
    static void ApplyMigration() => MigrateLegacySkills(true);

    internal static int MigrateLegacySkills(bool apply)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Exit Play Mode before migrating skill assets.");
        int count = 0;
        var report = new StringBuilder();
        foreach (var skill in FindAllSkills())
        {
            string path = AssetDatabase.GetAssetPath(skill);
            if (skill.IsCombo || skill.payload is CompositeSkillPayloadDef ||
                path.StartsWith("Assets/_TimelineAuthoringTests_", System.StringComparison.Ordinal)) continue;
            if (skill.payload == null || !SkillPayloadAssetUtility.IsEmbedded(skill, skill.payload))
            {
                Debug.LogError($"Cannot migrate {path}: missing or external execution.", skill);
                continue;
            }
            if (SkillAnimationVfxEditorWindow.HasInspectorDraft(skill))
            {
                Debug.LogWarning($"Resolve Timeline edits before migrating {path}.", skill);
                continue;
            }
            if (apply)
            {
                var issues = new List<PayloadAuthoringIssue>();
                if (!NodeAbilityAuthoringService.ConvertToCompositePreservingExecution(skill, out _, issues))
                {
                    Debug.LogError($"{path}: {string.Join(", ", issues)}", skill);
                    continue;
                }
                AssetDatabase.SaveAssetIfDirty(skill);
            }
            report.AppendLine(path);
            count++;
        }
        Debug.Log($"Composite migration ({(apply ? "apply" : "preview")}): {count} skills.\n{report}");
        return count;
    }

    private static List<SkillDefinition> FindAllSkills()
    {
        string[] guids = AssetDatabase.FindAssets("t:SkillDefinition");
        var skills = new List<SkillDefinition>(guids.Length);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            SkillDefinition skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            if (skill != null)
                skills.Add(skill);
        }

        return skills;
    }
}
#endif
