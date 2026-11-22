using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Combat")]
public sealed class FaceSkillTarget : ActionNode
{
    public SharedVariable<CharacteContext> context;
    public SharedVariable<AISkillAim> aim;
    [Tooltip("Run alongside the cast and track its locked target until release.")]
    public bool trackUntilRelease;
    public SharedVariable<float> minCastRange = 0f;
    public SharedVariable<float> maxCastRange = 0f;
    public bool usePlanarActorDistance;
    public SharedVariable<bool> requireLineOfSight = true;
    [Tooltip("Horizontal angle of the strike relative to the actor. Positive is to its right.")]
    public float strikeYaw;
    public SharedVariable<float> turnSpeed = 180f;
    [Range(0f, 10f)] public float angleTolerance = 1f;

    AITargetHandle owner;
    AITargetHandle intendedTarget;

    public override void OnStart()
    {
        var actor = AIContextBinding.Read(context);
        owner = new AITargetHandle(actor);
        if (trackUntilRelease) return;

        if (aim != null) aim.Value = null;
        intendedTarget = actor != null && actor.AITargetSensor != null
            ? actor.AITargetSensor.Snapshot.Target : default;
        var agent = actor != null ? actor.NavigationAgent : null;
        if (intendedTarget.IsLive && AICombatTaskUtility.CanMove(actor) &&
            agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.velocity = Vector3.zero;
        }
    }

    public override TaskStatus OnUpdate()
    {
        var actor = AIContextBinding.Read(context);
        if (!owner.IsLive || owner.Context != actor) return TaskStatus.Failure;
        if (trackUntilRelease) return TrackWindup(actor);
        if (!intendedTarget.IsLive || actor.AITargetSensor == null || !AICombatTaskUtility.CanAct(actor))
            return TaskStatus.Failure;

        var snapshot = actor.AITargetSensor.Snapshot;
        if (snapshot.Target != intendedTarget || (requireLineOfSight.Value && !snapshot.HasLineOfSight) ||
            !Castinrange.ContainsDistance(Castinrange.MeasureDistance(actor, snapshot, usePlanarActorDistance),
                minCastRange.Value, maxCastRange.Value))
            return TaskStatus.Failure;

        if (!Turn(actor, intendedTarget.Context, out float remaining)) return TaskStatus.Failure;
        if (remaining > angleTolerance) return TaskStatus.Running;
        if (aim != null) aim.Value = new AISkillAim(intendedTarget.Context);
        return TaskStatus.Success;
    }

    TaskStatus TrackWindup(CharacteContext actor)
    {
        var aligned = aim?.Value;
        if (aligned == null) return TaskStatus.Failure;
        // Parallel children can start in either order.
        if (!aligned.RequestId.HasValue) return TaskStatus.Running;
        if (actor.SkillManager == null || !actor.SkillManager.ShouldTrackSkillTarget(aligned.RequestId.Value) ||
            !aligned.Target.TryResolveLiveContext(out var target))
            return TaskStatus.Success;
        Turn(actor, target, out _);
        return TaskStatus.Running;
    }

    bool Turn(CharacteContext actor, CharacteContext target, out float remaining)
    {
        var root = actor.transform;
        var bearing = Vector3.ProjectOnPlane(target.transform.position - root.position, Vector3.up);
        var aimPoint = root.position + Quaternion.AngleAxis(-strikeYaw, Vector3.up) * bearing;
        return AITargetFacing.TryRotate(actor, root, aimPoint, turnSpeed.Value, true, out remaining, angleTolerance);
    }
}
