using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;

[Opsive.Shared.Utility.Category("AI/Movement")]
[Opsive.Shared.Utility.Description("Approach the sensor's current target and stop at the configured planar distance.")]
public sealed class ApproachTarget : AICombatAction
{
    public SharedVariable<float> stoppingDistance = 1.55f;
    [Tooltip("If the target gets closer than this distance, back up to Stopping Distance. Zero disables retreat.")]
    public SharedVariable<float> minimumDistance = 0f;
    public SharedVariable<float> turnSpeed = 104f;

    const float ArrivalTolerance = .12f;
    bool commanded;
    bool retreating;
    AITargetHandle owner;
    Vector3 destination;
    float originalAgentStop;

    public override void OnStart()
    {
        base.OnStart();
        owner = new AITargetHandle(ctx);
        commanded = false;
        retreating = false;
    }

    public override TaskStatus OnUpdate()
    {
        if (!owner.IsLive || AIContextBinding.Read(context) != ctx || sensor == null || sensor.ReadSnapshot.Target != targetHandle ||
            !AICombatTaskUtility.IsEligible(ctx, targetHandle) || !navigation.CanUse ||
            !AICombatTaskUtility.CanMove(ctx)) return TaskStatus.Failure;
        if (AICombatTaskUtility.IsPaused) return TaskStatus.Running;

        float stop = Mathf.Max(0f, stoppingDistance.Value);
        Vector3 point = targetHandle.Context.transform.position;
        Vector3 delta = Vector3.ProjectOnPlane(point - ctx.transform.position, Vector3.up);
        float distance = delta.magnitude;
        float minimum = Mathf.Clamp(minimumDistance?.Value ?? 0f, 0f, stop);
        bool beginRetreat = !retreating && distance < minimum;
        if (beginRetreat)
        {
            retreating = true;
            if (commanded)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }
        AITargetFacing.TryRotate(ctx, ctx.transform, point, turnSpeed.Value, true, out _);
        if (distance <= stop + ArrivalTolerance &&
            (!retreating || distance >= Mathf.Max(minimum, stop - ArrivalTolerance)))
        {
            if (!commanded && agent.hasPath)
            {
                agent.ResetPath();
                agent.velocity = Vector3.zero;
            }
            return TaskStatus.Success;
        }

        if (!commanded || navigation.MayRepath)
        {
            Vector3 toward = distance > .001f ? delta / distance : ctx.transform.forward;
            destination = point - toward * stop;
            if (!navigation.Command(destination)) return TaskStatus.Failure;
            if (!commanded)
            {
                originalAgentStop = agent.stoppingDistance;
                agent.stoppingDistance = 0f;
                commanded = true;
            }
        }
        // Reaching an old waypoint while the target moves still requires a fresh distance check.
        var status = navigation.Tick(destination, ArrivalTolerance, false);
        return status == TaskStatus.Failure ? status : TaskStatus.Running;
    }

    public override void OnEnd()
    {
        base.OnEnd();
        if (commanded && owner.IsLive && agent != null && agent.stoppingDistance == 0f)
            agent.stoppingDistance = originalAgentStop;
        commanded = false;
    }
}
