using Opsive.BehaviorDesigner.Runtime;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.GraphDesigner.Runtime;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;
using UnityEngine.AI;

internal sealed class PartyFormationFollowRuntime
{
    NavMeshAgent _agent;
    AllyContext _allyContext;
    CharacterContextPartyLoader _partyLoader;
    FieldAllyMember _fieldMember;
    AllyInterruptionController _interruptionController;
    PartyFormationController _formation;
    int _generation;
    CharacterAnimBrain _executionBrain;
    CharacterAnimDriver _executionDriver;
    CharacterVisibilityController _executionVisibility;
    bool SameLife => _allyContext != null && _allyContext.LifeGeneration == _generation;
    SharedVariable<bool> _inCombat;

    readonly PartyFormationWarpRuntime compatibilityWarp = new();
    FormationFollowState data;
    float delta;

    bool _ownsAgent;
    bool _movingToSlot;
    bool _savedStoppingDistance;
    float _previousStoppingDistance;
    float _nextDestinationUpdateTime;
    Vector3 _lastDestination;

    public bool IsAvailable => _formation != null;

    public bool TryBegin(CharacteContext context, GameObject playerObject, SharedVariable<bool> inCombat)
    {
        CacheReferences(context, playerObject, inCombat);
        return _allyContext != null && IsAvailable;
    }

    public bool TryTick(CharacteContext context, GameObject playerObject, SharedVariable<bool> inCombat, out TaskStatus status, FormationFollowState state = null, bool splitWarp = false)
    {
        CacheReferences(context, playerObject, inCombat);
        if (state != null) data = state;
        if (_allyContext != null && (data == null || data.Owner != new AITargetHandle(_allyContext)))
            data = new FormationFollowState { Owner = new AITargetHandle(_allyContext) };
        delta = data != null ? data.Tick(_allyContext) : 0f;
        if (compatibilityWarp.IsRunning)
        {
            compatibilityWarp.Tick();
            status = TaskStatus.Running;
            return true;
        }
        if (_allyContext == null) { status = TaskStatus.Failure; return false; }
        if (!_allyContext.isActiveAndEnabled || _inCombat == null)
        {
            status = TaskStatus.Failure;
            return true;
        }
        if (_formation == null)
        {
            status = TaskStatus.Failure;
            return false;
        }

        if (_agent == null || !_agent.isActiveAndEnabled || _partyLoader == null || _allyContext.stateHub == null)
        {
            status = TaskStatus.Failure;
            return true;
        }

        if (ReadInCombat() || HasLiveSensorTarget())
        {
            ReleaseControl(stopAgent: true);
            status = TaskStatus.Failure;
            return true;
        }

        if (IsExternallyControlled())
        {
            ReleaseControl(stopAgent: false);
            status = TaskStatus.Running;
            return true;
        }

        if (!_agent.isOnNavMesh && !TryRecoverAgentOnNavMesh())
        {
            ReleaseControl(stopAgent: false);
            status = TaskStatus.Failure;
            return true;
        }

        int partyIndex = _partyLoader.PartyIndex;
        if (!PartyFormationController.IsCompanionPartyIndex(partyIndex) ||
            !_formation.TryGetSlotDestination(partyIndex, _agent, out Vector3 destination))
        {
            StopOwnedAgent();
            status = TaskStatus.Running;
            return true;
        }

        Vector3 actorPosition = _allyContext != null
            ? _allyContext.transform.position
            : _agent.transform.position;
        float distance = PlanarDistance(actorPosition, destination);

        if (data.RetryRemaining <= 0f && ShouldTeleport(distance))
        {
            data.Request(distance > _formation.TeleportDistance ? "Distance" : "InvalidPath");
            StopOwnedAgent();
            if (splitWarp) { status = TaskStatus.Failure; return true; }
            compatibilityWarp.Begin(_allyContext, _formation, _inCombat, data);
            status = TaskStatus.Running;
            return true;
        }

        if (_movingToSlot && distance <= _formation.StopDistance)
        {
            _movingToSlot = false;
            if (data != null && !data.WarpRequested) data.InvalidPathElapsed = 0f;
            StopOwnedAgent();
            RotateTowardFormation();
            status = TaskStatus.Running;
            return true;
        }

        if (!_movingToSlot)
        {
            if (distance <= _formation.StartMoveDistance)
            {
                StopOwnedAgent();
                RotateTowardFormation();
                status = TaskStatus.Running;
                return true;
            }

            _movingToSlot = true;
            _nextDestinationUpdateTime = 0f;
        }

        if (ShouldUpdateDestination(destination))
            UpdateDestination(destination);

        UpdateInvalidPathWatchdog();
        status = TaskStatus.Running;
        return true;
    }

    public void End()
    {
        compatibilityWarp.End();
        if (!SameLife)
        {
            _ownsAgent = _savedStoppingDistance = _movingToSlot = false;
            return;
        }
        if (!IsExternallyControlled())
        {
            StopOwnedAgent();
            RestoreStoppingDistance();
        }
        else ReleaseControl(stopAgent: false);
        _movingToSlot = false;
        if (data != null && !data.WarpRequested) data.InvalidPathElapsed = 0f;
    }

    public void Reset()
    {
        End();
        _agent = null; _allyContext = null; _formation = null; _inCombat = null;
        data = null;
    }

    void CacheReferences(CharacteContext context, GameObject playerObject, SharedVariable<bool> inCombat)
    {
        var ally = context as AllyContext;
        if (_allyContext != ally || (_allyContext != null && _generation != _allyContext.LifeGeneration) ||
            (ally != null && (_agent != ally.NavigationAgent || _fieldMember != ally.FieldAllyMember ||
             _partyLoader != ally.CharacterLoad || _interruptionController != ally.InterruptionController ||
             _executionBrain != ally.AnimBrain || _executionDriver != ally.AnimDriver || _executionVisibility != ally.Visibility)))
        {
            End();
            _formation = null;
            _allyContext = ally;
            _generation = ally != null ? ally.LifeGeneration : 0;
            _agent = ally != null ? ally.NavigationAgent : null;
            _partyLoader = ally != null ? ally.CharacterLoad : null;
            _fieldMember = ally != null ? ally.FieldAllyMember : null;
            _interruptionController = ally != null ? ally.InterruptionController : null;
            _executionBrain = ally != null ? ally.AnimBrain : null;
            _executionDriver = ally != null ? ally.AnimDriver : null;
            _executionVisibility = ally != null ? ally.Visibility : null;
        }
        _inCombat = inCombat;
        if (_formation == null && ally != null && playerObject != null)
        {
            // Player discovery is target lookup; owner references are supplied by the Task.
            PlayerContext playerContext = playerObject.GetComponentInParent<PlayerContext>();
            if (playerContext == null) playerContext = playerObject.GetComponentInChildren<PlayerContext>(true);
            _formation = playerContext != null ? playerContext.partyFormation : null;
        }
    }

    bool ReadInCombat()
    {
        return _inCombat != null && _inCombat.Value;
    }

    bool HasLiveSensorTarget()
    {
        AITargetSensor sensor = _allyContext != null ? _allyContext.AITargetSensor : null;
        return sensor != null && sensor.HasLiveTarget;
    }

    bool IsExternallyControlled() => !PartyFormationWarpRuntime.CanStart(_allyContext, _inCombat);

    bool ShouldTeleport(float distance) => !IsExternallyControlled() &&
        (distance > _formation.TeleportDistance || data.InvalidPathElapsed >= _formation.InvalidPathTimeout);

    bool ShouldUpdateDestination(Vector3 destination)
    {
        if (Time.time < _nextDestinationUpdateTime)
            return false;

        float threshold = _formation.DestinationChangeThreshold;
        return !_ownsAgent ||
               (_lastDestination - destination).sqrMagnitude >= threshold * threshold ||
               !_agent.hasPath;
    }

    void UpdateDestination(Vector3 destination)
    {
        CaptureStoppingDistance();
        _agent.stoppingDistance = _formation.StopDistance;
        _agent.isStopped = false;

        _ownsAgent = _agent.SetDestination(destination);
        _lastDestination = destination;
        _nextDestinationUpdateTime = Time.time + _formation.DestinationUpdateInterval;

    }

    void UpdateInvalidPathWatchdog()
    {
        if (_agent.pathPending) return;
        if (_ownsAgent && _agent.hasPath && _agent.pathStatus == NavMeshPathStatus.PathComplete)
            data.InvalidPathElapsed = 0f;
        else data.InvalidPathElapsed += delta;
    }

    void StopOwnedAgent()
    {
        if (_ownsAgent && _agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh)
            _agent.isStopped = true;

        _ownsAgent = false;
    }

    void ReleaseControl(bool stopAgent)
    {
        if (stopAgent)
        {
            StopOwnedAgent();
            RestoreStoppingDistance();
        }
        else
        {
            _ownsAgent = false;
            _savedStoppingDistance = false;
        }

        _movingToSlot = false;
        if (data != null && !data.WarpRequested) data.InvalidPathElapsed = 0f;
    }

    void CaptureStoppingDistance()
    {
        if (_savedStoppingDistance || _agent == null)
            return;

        _previousStoppingDistance = _agent.stoppingDistance;
        _savedStoppingDistance = true;
    }

    void RestoreStoppingDistance()
    {
        if (!_savedStoppingDistance || _agent == null || !_agent.isActiveAndEnabled)
            return;

        _agent.stoppingDistance = _previousStoppingDistance;
        _savedStoppingDistance = false;
    }

    bool TryRecoverAgentOnNavMesh()
    {
        if (_agent == null || !_agent.isActiveAndEnabled)
            return false;

        if (!NavMesh.SamplePosition(_agent.transform.position, out NavMeshHit hit, 2f, _agent.areaMask))
            return false;

        return _agent.Warp(hit.position);
    }

    void RotateTowardFormation()
    {
        if (_allyContext == null ||
            _allyContext.stateHub == null ||
            !_allyContext.stateHub.CanRotate() ||
            (_allyContext.AimTargetDriver != null && _allyContext.AimTargetDriver.HasOverride))
        {
            return;
        }

        Vector3 forward = _formation.FormationForward;
        if (forward.sqrMagnitude <= 0.0001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(forward, Vector3.up);
        float deltaTime = _allyContext.UsesWorldSlow && TimeSlowManager.Instance != null
            ? TimeSlowManager.Instance.WorldDeltaTime
            : Time.deltaTime;
        _allyContext.transform.rotation = Quaternion.RotateTowards(
            _allyContext.transform.rotation,
            targetRotation,
            _formation.HeadingTurnSpeed * deltaTime);
    }

    static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
