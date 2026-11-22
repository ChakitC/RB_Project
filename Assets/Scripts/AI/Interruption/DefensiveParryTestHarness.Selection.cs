using System;
using UnityEngine;

public sealed partial class DefensiveParryTestHarness
{
    [Tooltip("Scene-local choices. Refresh from Tools/RB/Defensive Parry/Create or Upgrade Test Scene. Custom entries can be added here.")]
    public DefensiveParryTestEnemy[] testEnemies = Array.Empty<DefensiveParryTestEnemy>();
    enum Picker { None, Enemy, Skill, Player }
    Picker picker;
    string selectionSearch = "";
    Vector2 selectionScroll, panelScroll;
    int autoWindow = -1;

    public DefensiveParryTestEnemy SelectedEnemy => Array.Find(testEnemies ?? Array.Empty<DefensiveParryTestEnemy>(),
        entry => entry != null && entry.prefab == rectorPrefab);
    public bool IsResetting => resetting;
    public string SelectedEnemyName => SelectedEnemy?.DisplayName ?? (rectorPrefab != null ? rectorPrefab.name : "Select enemy");
    static string SkillLabel(SkillDefinition skill) => skill != null ? skill.SkillDefinitionDisplayName : "Select skill";

    public bool SelectEnemy(int index)
    {
        if (validation != null || testEnemies == null || index < 0 || index >= testEnemies.Length) return false;
        var entry = testEnemies[index];
        if (combatTabOpen)
        {
            if (entry == null || !entry.HasCombatAI) return false;
            combatEnemy = entry;
            ClosePicker();
            return true;
        }
        if (entry?.prefab == null || entry.prefab.GetComponentInChildren<EnemyContext>(true) == null) return false;
        ApplyEnemySelection(entry);
        SaveTestSelection("Enemy", entry.prefab);
        ClosePicker();
        if (Application.isPlaying) ResetTrial();
        return true;
    }

    void ApplyEnemySelection(DefensiveParryTestEnemy entry)
    {
        rectorPrefab = entry.prefab;
        var skills = entry.skills ?? Array.Empty<SkillDefinition>();
#if UNITY_EDITOR
        string key = EnemySkillPreferenceKey();
        if (key != null && UnityEditor.GlobalObjectId.TryParse(UnityEditor.EditorPrefs.GetString(key, ""), out var id))
        {
            var saved = UnityEditor.GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as SkillDefinition;
            if (saved != null && !saved.IsCombo && Array.IndexOf(skills, saved) >= 0)
                chargeSkill = saved;
        }
#endif
        if (chargeSkill == null || chargeSkill.IsCombo || Array.IndexOf(skills, chargeSkill) < 0)
            chargeSkill = Array.Find(skills, skill => skill != null && !skill.IsCombo && skill.defensiveParry != null)
                ?? Array.Find(skills, skill => skill != null && !skill.IsCombo);
    }

    // Editor-local test preferences; never change production save data or scene assets.
    string TestSelectionKey(string role) => "RB.TestSkill." + Application.dataPath + "." + gameObject.scene.path + "." + role;

#if UNITY_EDITOR
    string EnemySkillPreferenceKey()
    {
        if (!Application.isPlaying || gameObject.scene.name != "TestSkill" || rectorPrefab == null)
            return null;
        string guid = UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(rectorPrefab));
        return string.IsNullOrEmpty(guid) ? null : TestSelectionKey("Skill." + guid);
    }
#endif

    void SaveTestSelection(string role, UnityEngine.Object asset)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying || gameObject.scene.name != "TestSkill") return;
        string guid = asset == null ? "default" : UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(asset));
        if (!string.IsNullOrEmpty(guid)) UnityEditor.EditorPrefs.SetString(TestSelectionKey(role), guid);
#endif
    }

    void RestoreTestSelections()
    {
#if UNITY_EDITOR
        if (gameObject.scene.name != "TestSkill") return;
        string playerGuid = UnityEditor.EditorPrefs.GetString(TestSelectionKey("Player"), "");
        if (playerGuid == "default") playerDefinition = null;
        else if (!string.IsNullOrEmpty(playerGuid))
        {
            var definition = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterStats>(UnityEditor.AssetDatabase.GUIDToAssetPath(playerGuid));
            if (IsTestPlayer(definition) && Array.IndexOf(testPlayers ?? Array.Empty<CharacterStats>(), definition) >= 0)
                playerDefinition = definition;
        }
        string enemyGuid = UnityEditor.EditorPrefs.GetString(TestSelectionKey("Enemy"), "");
        if (!string.IsNullOrEmpty(enemyGuid))
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(enemyGuid));
            var entry = Array.Find(testEnemies ?? Array.Empty<DefensiveParryTestEnemy>(), candidate => candidate != null && candidate.prefab == prefab);
            if (prefab != null && entry != null && prefab.GetComponentInChildren<EnemyContext>(true) != null)
                rectorPrefab = prefab;
        }
        if (SelectedEnemy is DefensiveParryTestEnemy selected && selected.prefab != null)
            ApplyEnemySelection(selected);
#endif
    }

    public bool SelectSkill(SkillDefinition skill)
    {
        if (validation != null || skill == null || skill.IsCombo ||
            Array.IndexOf(SelectedEnemy?.skills ?? Array.Empty<SkillDefinition>(), skill) < 0) return false;
        chargeSkill = skill;
#if UNITY_EDITOR
        string key = EnemySkillPreferenceKey();
        if (key != null && UnityEditor.EditorUtility.IsPersistent(skill))
            UnityEditor.EditorPrefs.SetString(key, UnityEditor.GlobalObjectId.GetGlobalObjectIdSlow(skill).ToString());
#endif
        ClosePicker();
        if (Application.isPlaying) ResetTrial();
        return true;
    }

    void ClosePicker() { picker = Picker.None; selectionSearch = ""; selectionScroll = Vector2.zero; if (Event.current != null) GUI.FocusControl(null); }
    void TogglePicker(Picker next) { bool close = picker == next; ClosePicker(); if (!close) picker = next; }

    void DrawSelection()
    {
        DrawPlayerSelection();
        string enemyName = combatTabOpen ? combatEnemy?.DisplayName ?? "Select enemy" : SelectedEnemyName;
        if (DrawPickerRow("Enemy", enemyName)) TogglePicker(Picker.Enemy);
        if (!combatTabOpen && DrawPickerRow("Skill", SkillLabel(chargeSkill))) TogglePicker(Picker.Skill);
        if (picker == Picker.None || picker == Picker.Player) return;
        GUILayout.BeginVertical(GUI.skin.box);
        selectionSearch = GUILayout.TextField(selectionSearch);
        selectionScroll = GUILayout.BeginScrollView(selectionScroll, GUILayout.Height(145));
        if (picker == Picker.Enemy)
        {
            for (int i = 0; i < (testEnemies?.Length ?? 0); i++)
            {
                var entry = testEnemies[i];
                if (entry?.prefab == null || (combatTabOpen && !entry.HasCombatAI) || !MatchesSearch(entry.DisplayName)) continue;
                if (GUILayout.Button(entry.DisplayName)) { SelectEnemy(i); break; }
            }
        }
        else
        {
            foreach (var skill in SelectedEnemy?.skills ?? Array.Empty<SkillDefinition>())
            {
                if (skill == null || !MatchesSearch(SkillLabel(skill))) continue;
                string suffix = skill.defensiveParry == null ? " [Parry off]" : " [" + skill.defensiveParry.mode + "]";
                if (GUILayout.Button(SkillLabel(skill) + suffix)) { SelectSkill(skill); break; }
            }
        }
        GUILayout.EndScrollView();
        if (GUILayout.Button("Close")) ClosePicker();
        GUILayout.EndVertical();
    }

    bool MatchesSearch(string value) => string.IsNullOrWhiteSpace(selectionSearch) ||
        (value ?? "").IndexOf(selectionSearch, StringComparison.OrdinalIgnoreCase) >= 0;
}
