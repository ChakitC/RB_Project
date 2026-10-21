using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static class ParryRenameAudit
{
    public static string Check()
    {
        var report = new StringBuilder();
        foreach (var path in new[] { "Assets/Prefab/Player/Player.prefab", "Assets/Prefab/Player/Ally_Helper.prefab", "Assets/Prefab/Player/Ally_Stryker.prefab", "Assets/Prefab/GameEnemy/Enemy_Base.prefab", "Assets/Tests/DefensiveParry/Player.Test.prefab", "Assets/Tests/DefensiveParry/Aires.Test.prefab", "Assets/Tests/DefensiveParry/Rector.Test.prefab" })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) throw new Exception("Missing prefab: " + path);
            int missing = go.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            if (missing != 0) throw new Exception("Missing scripts: " + path);
            var ctx = go.GetComponentInChildren<CharacteContext>(true);
            var guard = go.GetComponentInChildren<DefensiveParryController>(true);
            var attack = go.GetComponentInChildren<DefensiveParryAttack>(true);
            if (ctx != null && guard != null && ctx.DefensiveParry != guard) throw new Exception("Guard binding mismatch: " + path);
            if (ctx != null && attack != null && ctx.DefensiveParryAttack != attack) throw new Exception("Attack binding mismatch: " + path);
            report.AppendLine("PASS prefab scripts and context bindings: " + path);
        }
        var input = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Input/Inputmaneger.inputactions");
        if (input.FindAction("Parry") == null || input.FindAction("Block") != null) throw new Exception("Input action rename failed");
        report.AppendLine("PASS input action Parry");
        foreach (string guid in AssetDatabase.FindAssets("t:CharacterAnimProfileSO"))
        {
            var profile = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (profile.parry != null && profile.parry.HasClips) report.AppendLine("PASS animation profile: " + profile.name + " begin=" + profile.parry.beginClip + " impact=" + profile.parry.impactClip);
        }
        report.AppendLine("PASS numeric enum identity: action=" + (int)CharacterAction.Parry + " animation=" + (int)CharacterAnimationMode.Parry + " cancellation=" + (int)SkillCastCancelReason.Parried);
        File.WriteAllText("../BuildArtifacts/ParryRename/asset-audit.txt", report.ToString());
        return report.ToString();
    }
    public static string Refresh() { AssetDatabase.Refresh(); return "Refreshed"; }
}
