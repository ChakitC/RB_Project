using UnityEngine;
using UnityEngine.AI;

// Owns only timed approach displacement. Skill playback, damage and outcome remain attack-owned.
internal sealed class DefensiveParryApproachMotor
{
    static readonly RaycastHit[] GroundHits = new RaycastHit[16];
    readonly CharacteContext ctx;
    readonly CharacterPlacementFootprint footprint;
    readonly Vector3 origin;
    readonly float duration;
    readonly LayerMask worldLayers;
    readonly NavMeshAgent agent;
    readonly AgentMoveDriver move;
    readonly bool moveEnabled, kinematic, ownsAgent;
    readonly CharacterMovementMotor movementMotor;
    readonly int agentSuspendToken;
    readonly int controlToken;
    Vector3 previous;
    float elapsed;
    bool released;
    public Vector3 Destination { get; }
    public string FailureReason { get; private set; }
    public float Progress => Mathf.Clamp01(elapsed / duration);

    internal static bool TryPlanStationary(CharacteContext actor, LayerMask world, out CharacterPlacementFootprint shape)
    {
        shape = default;
        if (actor == null) return false;
        var body = actor.cc != null && actor.cc.enabled ? actor.cc : actor.ColliderRefs?.CharacterPositionCollider;
        return CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, actor.transform, out shape, out _) &&
            CanTravel(actor, shape, actor.transform.position, world);
    }

    internal static bool CanTravel(CharacteContext actor, CharacterPlacementFootprint shape, Vector3 destination, LayerMask world) =>
        NavMesh.SamplePosition(actor.transform.position, out var start, .25f, NavMesh.AllAreas) &&
        NavMesh.SamplePosition(destination, out var end, .25f, NavMesh.AllAreas) &&
        Mathf.Abs(end.position.y - destination.y) <= .2f &&
        !NavMesh.Raycast(start.position, end.position, out _, NavMesh.AllAreas) &&
        HasGround(destination, world) && PathClear(actor, shape, destination, world);

    public static bool TryPlan(CharacteContext actor, Vector3 guardPosition, Quaternion guardRotation,
        float standOff, LayerMask world, out Vector3 destination, out CharacterPlacementFootprint shape)
    {
        destination = guardPosition + guardRotation * Vector3.forward * standOff;
        shape = default;
        if (actor == null) return false;
        Collider body = actor.cc != null && actor.cc.enabled ? actor.cc : actor.ColliderRefs?.CharacterPositionCollider;
        if (!CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, actor.transform, out shape, out _)) return false;
        Vector3 delta = destination - actor.transform.position;
        delta.y = 0f;
        Vector3 guardForward = guardRotation * Vector3.forward;
        // Close frontal attacks keep their current position for the full authored
        // duration. Never pull them back to stand-off or catch an actor past the guard.
        if (Vector3.Dot(actor.transform.forward, guardForward) > -.25f ||
            Vector3.Dot(actor.transform.position - guardPosition, guardForward) <= 0f) return false;
        if (Vector3.Dot(delta, actor.transform.forward) < .05f)
            destination = actor.transform.position;
        if (!NavMesh.SamplePosition(destination, out var end, .25f, NavMesh.AllAreas) ||
            Mathf.Abs(end.position.y - destination.y) > .2f ||
            NavMesh.Raycast(actor.transform.position, end.position, out _, NavMesh.AllAreas)) return false;
        destination = end.position;
        return HasGround(destination, world) && PathClear(actor, shape, destination, world);
    }

    static bool HasGround(Vector3 position, LayerMask world)
    {
        int count = Physics.RaycastNonAlloc(position + Vector3.up * .2f, Vector3.down, GroundHits,
            .4f, world, QueryTriggerInteraction.Ignore);
        if (count == GroundHits.Length) return false;
        for (int i = 0; i < count; i++)
            if (GroundHits[i].normal.y >= .5f && GroundHits[i].collider.GetComponentInParent<CharacteContext>() == null) return true;
        return false;
    }

    static bool PathClear(CharacteContext actor, CharacterPlacementFootprint shape, Vector3 target, LayerMask world)
        => PathClear(actor, shape, target, world, out _);

    static bool PathClear(CharacteContext actor, CharacterPlacementFootprint shape, Vector3 target, LayerMask world, out Collider blocker)
    {
        blocker = null;
        Vector3 delta = target - actor.transform.position;
        delta.y = 0f;
        if (delta.sqrMagnitude < .000001f) return true;
        // A nested controller can move its context root after CC.Move. The next
        // actor's cast must observe that pose, not the preceding physics tick.
        Physics.SyncTransforms();
        // Grounded approach uses the same live body geometry for characters in
        // planning and movement, including companions with native CC locomotion.
        // Native CC contacts can retain a different pose during a coordinated slide.
        var motor = actor.MovementMotor;
        if (motor != null && (motor.UsesPlanarCharacterCollision || actor.cc != null && actor.cc.enabled))
        {
            if (!motor.CanTranslateWithoutCharacterContact(delta, world, .02f, out blocker)) return false;
            world &= ~LayerMask.GetMask("Player", "Enemy", "Ally");
        }
        var sweep = DefensiveParrySlideMotor.ResolveShape(shape, actor.transform);
        // A controller initially touching the floor produces a zero-distance capsule hit.
        // Inset the probe by its padding; the actual controller still resolves the full body.
        if (actor.cc != null && actor.cc.enabled)
            sweep = new CharacterBodySweepShape(sweep.Kind, sweep.Point0, sweep.Point1,
                Mathf.Max(.001f, sweep.Radius - .02f), sweep.HalfExtents, sweep.Rotation);
        float allowed = CharacterBodySweepUtility.ResolveAllowedDistance(sweep, delta.normalized,
            delta.magnitude, .02f, world, QueryTriggerInteraction.Ignore, actor.transform, out var blockingHit);
        blocker = blockingHit.collider;
        return allowed + .005f >= delta.magnitude;
    }

    public DefensiveParryApproachMotor(CharacteContext actor, CharacterPlacementFootprint shape,
        Vector3 destination, float seconds, LayerMask world)
    {
        ctx = actor; footprint = shape; Destination = destination; duration = seconds; worldLayers = world;
        origin = previous = ctx.transform.position;
        // Do not block Skill: a cast accepted before release must still commit its existing
        // reservation. Its exclusive Skill animation already rejects new ordinary skills.
        controlToken = ctx.stateHub != null ? ctx.stateHub.AcquireExternalControlBlockToken(
            ControlBlockFlags.Move | ControlBlockFlags.Rotate | ControlBlockFlags.Shoot, nameof(DefensiveParryApproachMotor)) : 0;
        if (ctx is EnemyContext enemy) { agent = enemy.Agent; move = enemy.AgentMoveDriver; }
        if (ctx.NavigationAgent) agent = ctx.NavigationAgent;
        movementMotor = ctx.EnsureMovementMotor();
        if (move != null) { moveEnabled = move.enabled; move.enabled = false; }
        ownsAgent = agent != null && agent.enabled && agent.isOnNavMesh;
        if (ownsAgent)
        {
            agentSuspendToken = movementMotor.AcquireAgentSuspension(agent);
            CharacterMovementMotor.SyncAgent(agent, ctx.transform);
        }
        if (ctx.rb != null) { kinematic = ctx.rb.isKinematic; ctx.rb.isKinematic = true; }
    }

    public bool Advance(float dt)
    {
        if (released || ctx == null) return Fail("Movement scope ended");
        if (Vector3.Distance(ctx.transform.position, previous) > .15f) return Fail($"Actor moved externally from {previous:F3} to {ctx.transform.position:F3}");
        if (dt <= 0f) return true;
        elapsed = Mathf.Min(duration, elapsed + dt);
        Vector3 desired = Vector3.Lerp(origin, Destination, Progress);
        if (!PathClear(ctx, footprint, desired, worldLayers, out var blocker))
            return Fail($"Slide path blocked by '{blocker?.name}' at {ctx.transform.position:F3} toward {desired:F3}");
        if (NavMesh.Raycast(ctx.transform.position, desired, out _, NavMesh.AllAreas)) return Fail("Slide crosses NavMesh edge");
        if (!NavMesh.SamplePosition(desired, out var floor, .2f, NavMesh.AllAreas) ||
            Mathf.Abs(floor.position.y - desired.y) > .2f) return Fail("Slide has no nearby NavMesh floor");
        // A stale NavMesh alone does not prove that a floor still exists.
        if (!HasGround(floor.position, worldLayers)) return Fail("Slide has no physical floor");
        var settings = CharacterMovementSettings.Default;
        settings.CollisionMask = worldLayers;
        // Character motion was swept above. Let CC resolve world contacts only,
        // avoiding a second character sweep with different geometry/pose data.
        if (movementMotor.UsesPlanarCharacterCollision || ctx.cc != null && ctx.cc.enabled)
            settings.IgnoreLayers |= LayerMask.GetMask("Player", "Enemy", "Ally");
        settings.Slide = true;
        movementMotor.Move(floor.position - ctx.transform.position, settings);
        previous = ctx.transform.position;
        Vector3 error = previous - floor.position;
        float supportTolerance = ctx.cc != null ? Mathf.Max(.005f, ctx.cc.skinWidth + .02f) : .005f;
        if (Vector3.ProjectOnPlane(error, Vector3.up).magnitude > .005f || Mathf.Abs(error.y) > supportTolerance)
            return Fail($"Movement did not reach requested point: error={error:F4} desired={floor.position:F3} actual={previous:F3}");
        if (ownsAgent && agent != null && agent.enabled && agent.isOnNavMesh) agent.nextPosition = previous;
        return true;
    }

    bool Fail(string reason) { FailureReason = (ctx != null ? ctx.name + ": " : "") + reason; return false; }

    public void Release()
    {
        if (released) return;
        released = true;
        if (movementMotor) movementMotor.ReleaseAgentSuspension(agentSuspendToken);
        if (ctx == null) return;
        if (move != null) move.enabled = moveEnabled;
        if (ctx.rb != null) ctx.rb.isKinematic = kinematic;
        if (controlToken != 0) ctx.stateHub?.ReleaseExternalControlBlockToken(controlToken);
    }
}
