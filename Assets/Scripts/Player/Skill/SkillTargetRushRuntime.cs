using UnityEngine;
using UnityEngine.AI;

/// <summary>Per-cast pursuit and movement ownership, driven by SkillCastOrchestrator.</summary>
internal sealed class SkillTargetRushRuntime
{
    internal enum Result { Moving, Arrived, Cancelled }
    static readonly RaycastHit[] GroundHits = new RaycastHit[32];
    readonly CharacteContext actor;
    readonly SkillTargetHandle target;
    readonly int life;
    readonly SkillTargetRushMode mode;
    readonly float travelDuration, stopDistance, maxDistance, maxDuration, maxHeight;
    readonly float hitBlendLeadTime;
    readonly CharacterPlacementFootprint footprint;
    readonly NavMeshAgent agent;
    readonly float groundOffset;
    CharacterMovementMotor motor;
    StateHub stateHub;
    Rigidbody body;
    bool wasKinematic, acquired, released, travelling, arrived;
    int controlToken, navigationToken, lastFrame = -1;
    float elapsed, travelled;
    Vector3 lockedPoint, lastPosition, forward;
    public Vector3 AimPoint { get; private set; }
    public Vector3 HitForward => forward;
    public bool IsParrySuspended { get; private set; }
    public float RemainingTravelDuration => Mathf.Max(0f, travelDuration - elapsed);
    public float HitBlendProgress => hitBlendLeadTime > 0f && travelling
        ? Mathf.Clamp01(1f - RemainingTravelDuration / hitBlendLeadTime) : 0f;
    public bool IsValid => actor != null && actor.isActiveAndEnabled && actor.LifeGeneration == life &&
        (actor.HealthSystem == null || actor.HealthSystem.IsAlive) && target.TryResolveEffectTarget(out _);

    SkillTargetRushRuntime(CharacteContext actor, SkillTargetHandle target, SkillTargetRushSettings settings,
        CharacterPlacementFootprint footprint, float groundOffset)
    {
        this.actor = actor; this.target = target; this.footprint = footprint; this.groundOffset = groundOffset;
        life = actor.LifeGeneration; agent = actor.NavigationAgent;
        mode = settings.mode; travelDuration = settings.travelDuration; stopDistance = settings.stoppingDistance;
        maxDistance = settings.maxDistance; maxDuration = settings.maxDuration; maxHeight = settings.maxHeightDifference;
        hitBlendLeadTime = settings.hitPreBlend ? Mathf.Min(settings.hitBlendLeadTime, travelDuration) : 0f;
        forward = actor.transform.forward;
        lastPosition = actor.transform.position;
    }

    public static bool TryPrepare(CharacteContext actor, SkillTargetHandle target, SkillTargetRushSettings settings,
        out SkillTargetRushRuntime runtime)
    {
        runtime = null;
        if (actor == null || !actor.isActiveAndEnabled || settings == null || !settings.enabled ||
            !float.IsFinite(settings.travelDuration) || settings.travelDuration <= 0f || settings.travelDuration > settings.maxDuration ||
            target == null || !target.TryResolveEffectTarget(out var recipient) || recipient == actor) return false;
        actor.ResolveReferences();
        if (actor.cc != null && !actor.cc.enabled) return false;
        Collider collider = actor.cc != null && actor.cc.enabled ? actor.cc : actor.ColliderRefs?.CharacterPositionCollider;
        if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger ||
            !CharacterPlacementFootprintUtility.TryGetColliderFootprint(collider, actor.transform, out var shape, out _) ||
            !TryGround(actor.transform.position, actor.transform, out var ground)) return false;
        var candidate = new SkillTargetRushRuntime(actor, target, settings, shape, actor.transform.position.y - ground.y);
        if (!candidate.TryDestination(out var destination) ||
            Vector3.ProjectOnPlane(destination - actor.transform.position, Vector3.up).magnitude > settings.maxDistance ||
            !candidate.PathClear(destination)) return false;
        runtime = candidate;
        return true;
    }

    public void Acquire()
    {
        if (acquired || released) return;
        acquired = true;
        motor = actor.EnsureMovementMotor();
        stateHub = actor.stateHub;
        controlToken = stateHub != null ? stateHub.AcquireExternalControlBlockToken(
            ControlBlockFlags.Move | ControlBlockFlags.Rotate | ControlBlockFlags.Shoot, nameof(SkillTargetRushRuntime)) : 0;
        navigationToken = motor.AcquireAgentSuspension(agent);
        body = actor.rb;
        if (body != null) { wasKinematic = body.isKinematic; body.isKinematic = true; }
        lastPosition = actor.transform.position;
        Face();
    }

    public Result BeginTravel(bool checkRoute = true)
    {
        if (!IsValid || !TryDestination(out lockedPoint) || (checkRoute && !PathClear(lockedPoint))) return Result.Cancelled;
        travelling = true;
        lastFrame = Time.frameCount;
        Face();
        return CheckArrival(lockedPoint);
    }

    public Result Tick()
    {
        if (!IsValid) return Result.Cancelled;
        if (IsParrySuspended) return Result.Moving;
        if (lastFrame == Time.frameCount || GlobalTimeScaleManager.IsCurrentlyPaused) return arrived ? Result.Arrived : Result.Moving;
        lastFrame = Time.frameCount;
        if (arrived) return Result.Arrived;
        if (!travelling) { Face(); return Result.Moving; }
        if ((actor.transform.position - lastPosition).sqrMagnitude > .04f) return Result.Cancelled;
        Vector3 destination = lockedPoint;
        if (mode == SkillTargetRushMode.FollowTarget && !TryDestination(out destination)) return Result.Cancelled;
        if (CheckArrival(destination) == Result.Arrived) return Result.Arrived;
        float dt = actor.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
        if (dt <= 0f) return Result.Moving;
        if (!float.IsFinite(dt) || elapsed >= travelDuration || elapsed >= maxDuration || travelled >= maxDistance) return Result.Cancelled;
        Vector3 delta = destination - actor.transform.position;
        delta.y = 0f;
        // FollowTarget can change the endpoint, but not the remaining travel budget.
        // The final frame consumes the remaining distance through the same collision checks.
        float remainingTime = travelDuration - elapsed;
        float stepTime = Mathf.Min(dt, remainingTime, maxDuration - elapsed);
        float step = Mathf.Min(delta.magnitude * (stepTime / remainingTime), maxDistance - travelled);
        Vector3 desired = actor.transform.position + delta.normalized * step;
        if (!PathClear(desired) || !TryGround(desired, actor.transform, out var ground)) return Result.Cancelled;
        desired.y = ground.y + groundOffset;
        if (agent != null && agent.isActiveAndEnabled)
        {
            if (!NavMesh.SamplePosition(desired, out var floor, .25f, agent.areaMask)) return Result.Cancelled;
            desired.y = floor.position.y;
        }
        forward = delta.normalized;
        actor.transform.rotation = Quaternion.LookRotation(forward);
        Vector3 requested = desired - actor.transform.position;
        if (actor.DefensiveParryAttack != null)
            requested = actor.DefensiveParryAttack.ConstrainContactRootMotion(actor.transform.position, requested);
        var movement = CharacterMovementSettings.Default;
        // The shared sweep can distinguish tangential floor contact using the actual body.
        movement.Slide = true;
        Vector3 moved = motor.Move(requested, movement);
        elapsed += stepTime;
        travelled += Vector3.ProjectOnPlane(moved, Vector3.up).magnitude;
        lastPosition = actor.transform.position;
        Vector3 error = moved - requested;
        // CharacterController maintains its skin above the support surface on the first Move.
        // That vertical separation is valid grounding, while lost horizontal travel is obstruction.
        float supportTolerance = actor.cc != null ? Mathf.Max(.05f, actor.cc.skinWidth + .02f) : .05f;
        if (Vector3.ProjectOnPlane(error, Vector3.up).sqrMagnitude > .0025f || Mathf.Abs(error.y) > supportTolerance)
            return Result.Cancelled;
        AimPoint = mode == SkillTargetRushMode.LockedPosition ? actor.transform.position + forward * 6f : AimPoint;
        return CheckArrival(destination);
    }

    Result CheckArrival(Vector3 destination)
    {
        if (Vector3.ProjectOnPlane(destination - actor.transform.position, Vector3.up).sqrMagnitude > .0001f) return Result.Moving;
        arrived = true;
        if (forward.sqrMagnitude > .0001f) actor.transform.rotation = Quaternion.LookRotation(forward);
        AimPoint = actor.transform.position + forward * 6f;
        return Result.Arrived;
    }

    void Face()
    {
        if (!target.TryResolveEffectTarget(out var recipient)) return;
        AimPoint = recipient.transform.position;
        Vector3 delta = Vector3.ProjectOnPlane(AimPoint - actor.transform.position, Vector3.up);
        if (delta.sqrMagnitude < .0001f) return;
        forward = delta.normalized;
        actor.transform.rotation = Quaternion.LookRotation(forward);
    }

    bool TryDestination(out Vector3 destination)
    {
        destination = default;
        if (!IsValid || !target.TryResolveEffectTarget(out var recipient)) return false;
        Vector3 delta = recipient.transform.position - actor.transform.position;
        if (Mathf.Abs(delta.y) > maxHeight) return false;
        delta.y = 0f;
        AimPoint = recipient.transform.position;
        float distance = Mathf.Max(stopDistance, Radius(footprint) + TargetRadius(recipient) + .1f);
        destination = actor.transform.position + delta.normalized * Mathf.Max(0f, delta.magnitude - distance);
        return true;
    }

    bool PathClear(Vector3 destination)
    {
        Vector3 origin = actor.transform.position;
        Vector3 delta = Vector3.ProjectOnPlane(destination - origin, Vector3.up);
        if (agent != null && agent.isActiveAndEnabled && (!agent.isOnNavMesh ||
            !NavMesh.SamplePosition(destination, out var end, .25f, agent.areaMask) ||
            Mathf.Abs(end.position.y - destination.y) > maxHeight ||
            NavMesh.Raycast(origin, end.position, out _, agent.areaMask))) return false;
        Vector3 center = actor.transform.TransformPoint(footprint.CenterOffset);
        Quaternion rotation = actor.transform.rotation * footprint.Rotation;
        Vector3 half = rotation * footprint.Axis * Mathf.Max(0f, footprint.Height * .5f - footprint.Radius);
        // Inset only the vertical contact envelope; floor contact must not be mistaken
        // for a wall by a sweep starting exactly on the support surface.
        const float skin = .02f;
        var shape = footprint.Shape == CharacterPlacementShape.Box
            ? new CharacterBodySweepShape(CharacterBodySweepKind.Box, center, center, footprint.Radius,
                new Vector3(footprint.HalfExtents.x, Mathf.Max(.001f, footprint.HalfExtents.y - skin), footprint.HalfExtents.z), rotation)
            : new CharacterBodySweepShape(CharacterBodySweepKind.Capsule, center + half, center - half,
                Mathf.Max(.001f, footprint.Radius - skin), Vector3.zero, rotation);
        if (delta.sqrMagnitude > .000001f && CharacterBodySweepUtility.ResolveAllowedDistance(shape, delta.normalized,
                delta.magnitude, skin, ~0, QueryTriggerInteraction.Ignore, actor.transform) + .01f < delta.magnitude) return false;
        int segments = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / .2f));
        float previousY = origin.y - groundOffset;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 point = Vector3.Lerp(origin, destination, (float)i / segments);
            point.y = previousY + groundOffset;
            if (!TryGround(point, actor.transform, out var ground) || Mathf.Abs(ground.y - previousY) > .25f) return false;
            previousY = ground.y;
        }
        return true;
    }

    static bool TryGround(Vector3 point, Transform owner, out Vector3 ground)
    {
        ground = default;
        int count = Physics.RaycastNonAlloc(point + Vector3.up, Vector3.down, GroundHits, 2f, ~0, QueryTriggerInteraction.Ignore);
        if (count == GroundHits.Length) return false;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = GroundHits[i];
            if (hit.normal.y < .5f || hit.collider.transform.IsChildOf(owner) ||
                hit.collider.GetComponentInParent<CharacteContext>() != null || hit.distance >= distance) continue;
            distance = hit.distance; ground = hit.point;
        }
        return float.IsFinite(distance);
    }

    static float Radius(CharacterPlacementFootprint shape) =>
        (shape.Shape == CharacterPlacementShape.Box ? new Vector2(shape.HalfExtents.x, shape.HalfExtents.z).magnitude : shape.Radius) +
        new Vector2(shape.CenterOffset.x, shape.CenterOffset.z).magnitude;

    static float TargetRadius(CharacteContext target)
    {
        Collider body = target.cc != null && target.cc.enabled ? target.cc : target.ColliderRefs?.CharacterPositionCollider;
        return body != null && CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, target.transform, out var shape, out _) ? Radius(shape) : 0f;
    }

    public void ReleaseMovement()
    {
        if (released) return;
        released = true;
        IsParrySuspended = false;
        if (acquired) ReleaseOwnership();
    }

    void ReleaseOwnership()
    {
        if (motor != null) motor.ReleaseAgentSuspension(navigationToken);
        if (stateHub != null && controlToken != 0) stateHub.ReleaseExternalControlBlockToken(controlToken);
        if (actor != null && actor.LifeGeneration == life && body != null) body.isKinematic = wasKinematic;
        acquired = false; navigationToken = controlToken = 0;
    }

    public void SetParrySuspended(bool suspended)
    {
        if (released || IsParrySuspended == suspended) return;
        IsParrySuspended = suspended;
        if (suspended) { if (acquired) ReleaseOwnership(); }
        else if (IsValid) { Acquire(); lastFrame = Time.frameCount; }
    }
}
