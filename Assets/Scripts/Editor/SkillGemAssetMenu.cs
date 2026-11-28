#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

internal static class SkillGemAssetMenu
{
    [MenuItem("Assets/Create/Game/Skill", priority = 120)]
    private static void CreateSkillGem()
    {
        string folderPath = GetSelectedFolderPath();
        string assetPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(folderPath, "NewSkill.asset"));

        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        AssetDatabase.CreateAsset(skill, assetPath);
        SkillPayloadAssetUtility.ReplaceWithEmbedded(skill, typeof(CompositeSkillPayloadDef));
        AssetDatabase.SaveAssetIfDirty(skill);

        Selection.activeObject = skill;
        EditorGUIUtility.PingObject(skill);
    }

    private static string GetSelectedFolderPath()
    {
        string selectedPath = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (string.IsNullOrEmpty(selectedPath))
            return "Assets";

        if (Directory.Exists(selectedPath))
            return selectedPath;

        string directory = Path.GetDirectoryName(selectedPath);
        return string.IsNullOrEmpty(directory) ? "Assets" : directory.Replace('\\', '/');
    }
}
#endif
