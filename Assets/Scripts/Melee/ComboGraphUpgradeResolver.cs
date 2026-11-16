using System;

public static class ComboGraphUpgradeResolver
{
    public static bool TryResolve(CharacterStats character, SkillComboStep step,
        out CharacterSkillLoadoutOption option, out string reason)
    {
        option = null;
        reason = null;
        bool bound = !string.IsNullOrWhiteSpace(step.upgradeSlotId) || !string.IsNullOrWhiteSpace(step.upgradeOptionId);
        bool needsSource = step.executionSkill != null && step.executionSkill.UpgradeTree != null;
        if (!bound && character?.skillSlots != null)
            foreach (var slot in character.skillSlots)
                if (slot?.options != null)
                    foreach (var candidate in slot.options)
                        if (candidate != null && candidate.ActiveSkillAsset == step.executionSkill && candidate.ResolvedUpgradeTree != null)
                            needsSource = true;
        if (!bound && step.executionSkill != null && !needsSource) return true;
        if (character?.skillSlots == null || !bound)
        { reason = $"{step.executionSkill?.name}: select the saved upgrade source (slot / option)."; return false; }
        foreach (var slot in character.skillSlots)
        {
            if (slot == null || slot.ResolvedSlotId != step.upgradeSlotId || slot.options == null) continue;
            foreach (var candidate in slot.options)
            {
                if (candidate == null || candidate.ResolvedOptionId != step.upgradeOptionId) continue;
                if (option != null) { reason = "Upgrade source IDs are ambiguous."; return false; }
                option = candidate;
            }
        }
        if (option == null || option.ActiveSkillAsset != step.executionSkill)
        { reason = "Upgrade source is missing or now refers to another Skill."; option = null; return false; }
        return true;
    }

    public static bool TryCreateSnapshot(CharacteContext context, SkillComboStep step,
        out SkillUpgradeStatSnapshot snapshot, out string reason)
    {
        snapshot = null;
        if (!TryResolve(context != null ? context.baseStats : null, step, out var option, out reason)) return false;
        if (option?.ResolvedUpgradeTree == null) return true;
        if (context.ActiveSkillProgress == null) { reason = "Character has no Active Skill Progress module."; return false; }
        snapshot = context.ActiveSkillProgress.BuildSnapshot(step.upgradeSlotId, step.upgradeOptionId, option.ResolvedUpgradeTree);
        return true;
    }
}
