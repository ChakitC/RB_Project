using System;
using UnityEngine;

[Serializable]
public sealed class DefensiveParryTestEnemy
{
    public string label;
    public GameObject prefab;
    public SkillDefinition[] skills = Array.Empty<SkillDefinition>();
    public string DisplayName => string.IsNullOrWhiteSpace(label) ? prefab != null ? prefab.name : "Missing enemy" : label;
}
