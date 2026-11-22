using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Combat")]
[Opsive.Shared.Utility.Description("Checks the current target's standing point against the skill in the selected cast slot.")]
public sealed class IsTargetInSkillZone : AICombatConditional
{
    [SerializeField, Min(0)] int SlotIndex;

    protected override bool Evaluate()
    {
        if (sensor == null || ctx.SkillManager == null || ctx.ColliderRefs == null) return false;
        var targetHandle = sensor.ReadSnapshot.Target;
        if (!AICombatTaskUtility.IsEligible(ctx, targetHandle) ||
            !ctx.SkillManager.TryGetSlotSkillDefinition(SlotIndex, out var skill)) return false;
        return skill.ActivationZone.Contains(ctx.transform, ctx.ColliderRefs.CharacterPositionCollider,
            targetHandle.Context.transform.position);
    }
}
