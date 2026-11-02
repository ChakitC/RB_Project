using UnityEngine;
using UnityEngine.AI;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Runtime.Variables;

public class AiFaceTarget : Action
{
    public SharedVariable<CharacteContext> context;
    [Header("Target")]
    public SharedVariable<GameObject> target;
    [Tooltip("Optional model/pivot to rotate. Defaults to the task transform.")]
    public SharedVariable<GameObject> rotateRoot;

    [Header("Rotate Settings")]
    [Min(0f)] public float rotateSpeed = 720f;
    [Tooltip("Return Success when the remaining angle is within this many degrees.")]
    [Range(0f, 180f)] public float angleTolerance = 3f;
    public bool ignoreYAxis = true;

    [Header("NavMeshAgent")]
    public bool stopAgentWhileAiming = true;
    public bool disableAgentAutoRotation = true;

    private CharacteContext _ctx;
    int executionGeneration;
    CharacterMovementMotor executionMotor;
    int rotationToken;
    private NavMeshAgent _agent;
    private Transform _rotateTransform;
    private bool _cachedUpdateRotation;
    private bool _cachedIsStopped;
    private bool _changedUpdateRotation;
    private bool _changedIsStopped;

    public override void OnStart()
    {
        _ctx = AIContextBinding.Read(context);
        executionGeneration = _ctx != null ? _ctx.LifeGeneration : 0;
        executionMotor = _ctx != null ? _ctx.MovementMotor : null;
        rotationToken = 0;

        _rotateTransform = rotateRoot != null && rotateRoot.Value != null
            ? rotateRoot.Value.transform : transform;

        _agent = _ctx != null ? _ctx.NavigationAgent : null;

        _changedUpdateRotation = false;
        _changedIsStopped = false;
        if (_agent == null || _ctx == null || _ctx.stateHub == null)
            return;

        if (disableAgentAutoRotation && executionMotor != null)
            rotationToken = executionMotor.AcquireAgentSuspension(_agent, false, true);
        else if (disableAgentAutoRotation)
        {
            _cachedUpdateRotation = _agent.updateRotation;
            _agent.updateRotation = false;
            _changedUpdateRotation = true;
        }

        if (stopAgentWhileAiming && _agent.isActiveAndEnabled && _agent.isOnNavMesh)
        {
            _cachedIsStopped = _agent.isStopped;
            _agent.isStopped = true;
            _changedIsStopped = true;
        }
    }

    public override TaskStatus OnUpdate()
    {
        if (!AIContextBinding.IsCurrent(context, _ctx, executionGeneration) || target == null || target.Value == null || _rotateTransform == null)
            return TaskStatus.Failure;

        float tolerance = Mathf.Clamp(angleTolerance, 0f, 180f);
        if (!AITargetFacing.TryRotate(_ctx, _rotateTransform, target.Value.transform.position,
            Mathf.Max(0f, rotateSpeed), ignoreYAxis, out float remaining, tolerance))
            return TaskStatus.Failure;
        if (remaining <= tolerance) return TaskStatus.Success;
        return rotateSpeed <= 0f ? TaskStatus.Failure : TaskStatus.Running;
    }

    public override void OnEnd()
    {
        if (_ctx == null || _ctx.LifeGeneration != executionGeneration) return;
        if (rotationToken != 0 && executionMotor != null) executionMotor.ReleaseAgentSuspension(rotationToken);
        rotationToken = 0;
        if (_agent != null)
        {
            if (_changedUpdateRotation)
                _agent.updateRotation = _cachedUpdateRotation;
            if (_changedIsStopped && _agent.isActiveAndEnabled && _agent.isOnNavMesh)
                _agent.isStopped = _cachedIsStopped;
        }
        _changedUpdateRotation = false;
        _changedIsStopped = false;
    }

    public override void OnBehaviorTreeStopped(bool paused) { if (!paused) OnEnd(); }
    public override void OnDestroy() => OnEnd();

    public override void Reset()
    {
        target = null;
        rotateRoot = null;
        rotateSpeed = 720f;
        angleTolerance = 3f;
        ignoreYAxis = true;
        stopAgentWhileAiming = true;
        disableAgentAutoRotation = true;
    }
}
