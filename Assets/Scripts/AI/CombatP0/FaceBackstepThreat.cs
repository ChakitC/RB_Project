using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Combat")]
public sealed class FaceBackstepThreat : ActionNode
{
    public SharedVariable<CharacteContext> context;
    public SharedVariable<CharacteContext> threat;
    public SharedVariable<float> range = 2f;
    public SharedVariable<float> turnSpeed = 180f;
    [Min(0)] public int cooldownSlot = 1;

    public override TaskStatus OnUpdate()
    {
        var actor = AIContextBinding.Read(context);
        var nearest = CanBackstep.FindThreat(actor, cooldownSlot, range.Value);
        if (nearest == null || threat == null || !AICombatTaskUtility.CanAct(actor)) return TaskStatus.Failure;
        if (!AITargetFacing.TryRotate(actor, actor.transform, nearest.transform.position, turnSpeed.Value,
                true, out float remaining, 1f)) return TaskStatus.Failure;
        if (remaining > 1f) return TaskStatus.Running;
        threat.Value = nearest;
        return TaskStatus.Success;
    }
}
