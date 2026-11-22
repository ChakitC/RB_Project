using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Conditionals;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Combat")]
public sealed class CanBackstep : ConditionalNode
{
    public SharedVariable<CharacteContext> context;
    public SharedVariable<float> range = 2f;
    [Min(0)] public int cooldownSlot = 1;

    public override TaskStatus OnUpdate() =>
        FindThreat(AIContextBinding.Read(context), cooldownSlot, range.Value) != null
            ? TaskStatus.Success : TaskStatus.Failure;

    internal static CharacteContext FindThreat(CharacteContext actor, int slot, float radius)
    {
        if (actor == null || actor.SkillManager == null || radius <= 0f ||
            !actor.SkillManager.TryGetSlotChargeStatus(slot, out var charge) ||
            charge.HasCharge || charge.NextChargeRemaining <= 0f) return null;

        CharacteContext nearest = null;
        float best = radius * radius;
        foreach (var other in CharacterContextRegistry.ActiveContexts)
        {
            if (other == null || (other.TargetIdentity != AITargetIdentity.Player &&
                other.TargetIdentity != AITargetIdentity.Companion)) continue;
            float distance = (other.transform.position - actor.transform.position).sqrMagnitude;
            if (distance > best || !AICombatTaskUtility.IsEligible(actor, new AITargetHandle(other))) continue;
            best = distance;
            nearest = other;
        }
        return nearest;
    }
}
