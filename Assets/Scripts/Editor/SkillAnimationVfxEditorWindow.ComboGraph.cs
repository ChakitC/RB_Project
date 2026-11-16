using UnityEditor;

public sealed partial class SkillAnimationVfxEditorWindow
{
    public static void OpenComboGraphNode(SkillDefinition graph, string nodeId, CharacterStats character)
    {
        if (graph == null || !graph.TryGetComboStep(nodeId, out var step, out _) || step.executionSkill == null ||
            character == null || character.CharacterPrefab == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var window = GetWindow<SkillAnimationVfxEditorWindow>(WindowTitle);
        if (!window.OpenCharacterPreview(character.CharacterPrefab, step.executionSkill)) return;
        // Open the actual execution Skill so all native phases / cast points remain editable.
        // Graph-specific input windows belong to the graph draft, not to the shared Skill asset.
        window.Show(); window.Repaint();
    }
}
