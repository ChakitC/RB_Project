using System;
using UnityEngine;

/// <summary>One playback's hover/aim/warp lifetime. The animation adapter remains the only root-motion mover.</summary>
internal sealed class SkillAerialRuntime : IDisposable
{
    readonly CharacteContext ctx;
    readonly SkillAerialSettings settings;
    readonly TargetedSkillRootMotionTrajectory trajectory;
    readonly RaycastHit[] groundHits = new RaycastHit[32];
    readonly Collider[] clearance = new Collider[32];
    readonly int gravityToken;
    Vector3 castStart, targetRoot, impact, end;
    Quaternion facing, castStartFacing;
    float loopYawVelocity;
    public Vector3 CastForward => facing * Vector3.forward;
    Vector3 groundNormal = Vector3.up;
    float endY;
    bool disposed, blocked;
    LineRenderer marker;
    Material markerMaterial;

    public SkillAnimationPhase Phase { get; private set; } = SkillAnimationPhase.Start;
    public float LoopElapsed { get; private set; }
    public bool CastQueued { get; private set; }
    public Vector3 AimPoint { get; private set; }
    public bool HasAim { get; private set; }
    public float MovementMultiplier => settings.movementMultiplier;
    public bool Expired => LoopElapsed >= settings.loopDuration;

    public static bool CanPrepare(CharacteContext actor, SkillDefinition definition, Animator animator)
    {
        return actor is PlayerContext && actor.cc != null && actor.VerticalMotor != null && actor.MovementMotor != null &&
            actor.WeaponAim != null && animator != null &&
            TargetedSkillRootMotionTrajectoryCache.TryGetWithVerticalMotion(definition.skillClip.Clip, animator, out var path, out _) &&
            path.TrySample(definition.Aerial.impactNormalized, out var hit) &&
            Vector3.ProjectOnPlane(hit.localPosition, Vector3.up).sqrMagnitude > .0001f;
    }

    public SkillAerialRuntime(CharacteContext actor, SkillDefinition definition, Animator animator)
    {
        ctx = actor;
        settings = definition.Aerial;
        if (!TargetedSkillRootMotionTrajectoryCache.TryGetWithVerticalMotion(definition.skillClip.Clip, animator, out trajectory, out var failure))
            throw new InvalidOperationException(failure);
        trajectory.TrySample(settings.impactNormalized, out var hit);
        trajectory.TrySample(1f, out var finish);
        impact = hit.localPosition;
        end = finish.localPosition;
        gravityToken = ctx.VerticalMotor.AcquireGravitySuspendToken();
    }

    public void QueueCast() => CastQueued = true;

    public void BeginLoop()
    {
        Phase = SkillAnimationPhase.Loop;
        LoopElapsed = 0f;
        RefreshAim();
    }

    public void Tick(float deltaTime)
    {
        if (disposed || Phase == SkillAnimationPhase.Hit || deltaTime <= 0f) return;
        // Start and Loop share yaw velocity so the transition cannot restart the turn.
        // Only Loop consumes hover time or presents the ground aim marker.
        if (Phase == SkillAnimationPhase.Loop)
        {
            LoopElapsed += deltaTime;
            RefreshAim();
        }
        if (ctx.WeaponAim.TryGetAimSample(out var sample))
        {
            Vector3 forward = Vector3.ProjectOnPlane(sample.ReferenceDirection, Vector3.up);
            if (forward.sqrMagnitude > .0001f && ctx.stateHub != null && ctx.stateHub.CanRotate())
            {
                float yaw = Mathf.SmoothDampAngle(ctx.transform.eulerAngles.y,
                    Quaternion.LookRotation(forward, Vector3.up).eulerAngles.y, ref loopYawVelocity,
                    settings.loopTurnSmoothTime, settings.loopTurnMaxSpeed, deltaTime);
                ctx.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            else loopYawVelocity = 0f;
        }
    }

    public bool TryBeginCast()
    {
        if (disposed || Phase != SkillAnimationPhase.Loop) return false;
        RefreshAim();
        // One rejected press is consumed; holding an invalid aim does not schedule a later surprise dive.
        CastQueued = false;
        if (!HasAim) return false;
        castStart = ctx.transform.position;
        targetRoot = AimPoint + Vector3.up * settings.impactRootHeight;
        Vector3 direction = Vector3.ProjectOnPlane(AimPoint - castStart, Vector3.up);
        facing = direction.sqrMagnitude > .0001f ? Quaternion.LookRotation(direction) : ctx.transform.rotation;
        castStartFacing = ctx.transform.rotation;
        loopYawVelocity = 0f;
        endY = castStart.y + end.y;
        Vector3 projectedEnd = SkillAerialTrajectory.Map(end, impact, end, 1f, settings.impactNormalized,
            castStart, targetRoot, endY, facing);
        if (TryFindGround(projectedEnd, out var ground)) endY = ground.point.y + StandingRootOffset;
        Phase = SkillAnimationPhase.Hit;
        DestroyMarker();
        return true;
    }

    public Vector3 ConstrainRootMotion(Vector3 delta, float normalizedTime)
    {
        if (disposed || Phase != SkillAnimationPhase.Hit) return delta;
        if (blocked) return Vector3.zero;
        float turnProgress = Mathf.SmoothStep(0f, 1f,
            Mathf.Clamp01(normalizedTime / settings.castTurnEndNormalized));
        ctx.transform.rotation = Quaternion.Slerp(castStartFacing, facing, turnProgress);
        if (!trajectory.TrySample(normalizedTime, out var sample)) return Vector3.zero;
        Vector3 desired = SkillAerialTrajectory.Map(sample.localPosition, impact, end, normalizedTime,
            settings.impactNormalized, castStart, targetRoot, endY, facing);
        return desired - ctx.transform.position;
    }

    public void ReportMovement(Vector3 requested, Vector3 actual)
    {
        if (Phase == SkillAnimationPhase.Hit && !blocked && (requested - actual).sqrMagnitude > .01f)
        {
            blocked = true;
            // Do not keep accumulating a warp correction through a wall. End the request in the next update.
        }
    }

    public bool IsBlocked => blocked;

    float StandingRootOffset => ctx.cc != null
        ? Mathf.Max(0f, (ctx.cc.height * .5f - ctx.cc.center.y) * ctx.transform.lossyScale.y) + .02f : .02f;

    void RefreshAim()
    {
        HasAim = false;
        if (ctx.WeaponAim == null || !ctx.WeaponAim.TryGetAimSample(out var sample)) { UpdateMarker(); return; }
        Vector3 planar = Vector3.ProjectOnPlane(sample.Point - ctx.transform.position, Vector3.up);
        planar = Vector3.ClampMagnitude(planar, settings.maxAimDistance);
        Vector3 candidate = ctx.transform.position + planar;
        if (TryFindGround(candidate, out var hit) && HasBodyClearance(hit.point + Vector3.up * settings.impactRootHeight) &&
            HasClearApproach(hit.point))
        {
            AimPoint = hit.point;
            groundNormal = hit.normal;
            HasAim = true;
        }
        UpdateMarker();
    }

    bool TryFindGround(Vector3 position, out RaycastHit ground)
    {
        ground = default;
        float height = Mathf.Max(position.y, ctx.transform.position.y) + settings.groundProbeHeight;
        Vector3 origin = new(position.x, height, position.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits,
            settings.groundProbeHeight * 2f + Mathf.Abs(position.y - ctx.transform.position.y),
            settings.groundMask, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        if (count == groundHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider == null || hit.collider.transform.IsChildOf(ctx.transform) ||
                CharacterContextModuleLookup.ResolveContext(hit.collider.gameObject) != null ||
                Vector3.Angle(hit.normal, Vector3.up) > settings.maxGroundSlope || hit.distance >= nearest) continue;
            nearest = hit.distance;
            ground = hit;
        }
        return nearest < float.PositiveInfinity;
    }

    bool HasBodyClearance(Vector3 root)
    {
        var cc = ctx.cc;
        float scale = Mathf.Max(Mathf.Abs(ctx.transform.lossyScale.x), Mathf.Abs(ctx.transform.lossyScale.z));
        float radius = Mathf.Max(.01f, cc.radius * scale - cc.skinWidth);
        float half = Mathf.Max(0f, cc.height * Mathf.Abs(ctx.transform.lossyScale.y) * .5f - radius);
        Vector3 center = root + ctx.transform.TransformVector(cc.center);
        int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half,
            radius, clearance, settings.groundMask, QueryTriggerInteraction.Ignore);
        if (count == clearance.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var collider = clearance[i];
            if (collider == null || collider.transform.IsChildOf(ctx.transform) ||
                CharacterContextModuleLookup.ResolveContext(collider.gameObject) != null) continue;
            return false;
        }
        return true;
    }

    bool HasClearApproach(Vector3 groundPoint)
    {
        Vector3 start = ctx.transform.position;
        Vector3 target = groundPoint + Vector3.up * settings.impactRootHeight;
        var cc = ctx.cc;
        float radius = Mathf.Max(.01f, cc.radius * Mathf.Max(Mathf.Abs(ctx.transform.lossyScale.x), Mathf.Abs(ctx.transform.lossyScale.z)) - cc.skinWidth);
        float half = Mathf.Max(0f, cc.height * Mathf.Abs(ctx.transform.lossyScale.y) * .5f - radius);
        Vector3 centerOffset = ctx.transform.TransformVector(cc.center);
        Vector3 previous = start;
        // Sweep the curved approach, not a ground corridor. Dynamic obstructions are still checked by the movement motor.
        for (int step = 1; step <= 12; step++)
        {
            float t = settings.impactNormalized * step / 12f;
            if (!trajectory.TrySample(t, out var sample)) return false;
            Vector3 next = SkillAerialTrajectory.Map(sample.localPosition, impact, end, t, settings.impactNormalized,
                start, target, start.y + end.y, ctx.transform.rotation);
            Vector3 delta = next - previous;
            float distance = delta.magnitude;
            if (distance > .001f)
            {
                Vector3 center = previous + centerOffset;
                int count = Physics.CapsuleCastNonAlloc(center + Vector3.up * half, center - Vector3.up * half,
                    radius, delta / distance, groundHits, distance, settings.groundMask, QueryTriggerInteraction.Ignore);
                if (count == groundHits.Length) return false;
                for (int i = 0; i < count; i++)
                {
                    var collider = groundHits[i].collider;
                    if (collider != null && !collider.transform.IsChildOf(ctx.transform) &&
                        CharacterContextModuleLookup.ResolveContext(collider.gameObject) == null) return false;
                }
            }
            previous = next;
        }
        return true;
    }

    void UpdateMarker()
    {
        if (!settings.showAimMarker || !HasAim) { if (marker) marker.enabled = false; return; }
        if (!marker)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            var go = new GameObject("Aires Skill Ground Aim") { hideFlags = HideFlags.DontSave };
            marker = go.AddComponent<LineRenderer>();
            markerMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            markerMaterial.SetColor("_BaseColor", new Color(.2f, 1f, .65f, 1f));
            marker.sharedMaterial = markerMaterial;
            marker.useWorldSpace = true;
            marker.loop = true;
            marker.positionCount = 40;
            marker.widthMultiplier = .035f;
            marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker.receiveShadows = false;
        }
        marker.enabled = true;
        for (int i = 0; i < marker.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / marker.positionCount;
            marker.SetPosition(i, AimPoint + groundNormal * .04f +
                Quaternion.FromToRotation(Vector3.up, groundNormal) * new Vector3(Mathf.Cos(angle) * .45f, 0f, Mathf.Sin(angle) * .45f));
        }
    }

    void DestroyMarker()
    {
        if (marker) UnityEngine.Object.Destroy(marker.gameObject);
        if (markerMaterial) UnityEngine.Object.Destroy(markerMaterial);
        marker = null;
        markerMaterial = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (ctx != null && ctx.VerticalMotor != null) ctx.VerticalMotor.ReleaseGravitySuspendToken(gravityToken);
        DestroyMarker();
    }
}
