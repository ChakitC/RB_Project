using System;
using UnityEngine;

[Serializable]
public sealed class DefensiveParryTestEnemy
{
    public string label;
    public GameObject prefab;
    [Tooltip("Optional encounter prefab when the manual skill fixture has no AI.")]
    public GameObject combatPrefab;
    public GameObject CombatPrefab => combatPrefab != null ? combatPrefab : prefab;
    public bool HasCombatAI => CombatPrefab != null &&
        CombatPrefab.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.BehaviorTree>() is { enabled: true };
    public SkillDefinition[] skills = Array.Empty<SkillDefinition>();
    public string DisplayName => string.IsNullOrWhiteSpace(label) ? prefab != null ? prefab.name : "Missing enemy" : label;
}
