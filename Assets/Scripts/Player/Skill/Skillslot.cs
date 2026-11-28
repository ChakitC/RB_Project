using UnityEngine;

[System.Serializable]
public class CharacterSkillEntry
{
    [Header("Active Gems")]
    public SkillDefinition skillAsset;

    [HideInInspector]
    public SkillInstance runtimeSkill;

    public bool IsConfigured => skillAsset != null;
}

[System.Serializable]
public class SkillSlot
{
    public KeyCode hotkey;

    internal string InspectorLabel => skillAsset ? skillAsset.name : "Empty";

    [Header("Active Gems")]
    public SkillDefinition skillAsset;

    [HideInInspector]
    public SkillInstance runtimeSkill;
}
