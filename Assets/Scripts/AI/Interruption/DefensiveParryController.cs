using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public sealed partial class DefensiveParryController : MonoBehaviour
{
    const float PlacementContactTolerance = 0.005f;
    public ParryAnimationSettings AnimationSettings => ctx != null && ctx.AnimBrain != null ? ctx.AnimBrain.ParryAnimation : null;
    public FieldAllyMember member;
    [Tooltip("Used when the current character has no guard profile. Assigned on the Player prefab for self guard.")]
    public DefensiveParryActorProfile defaultSettings;
    [HideInInspector] public LayerMask worldLayers = 1;
    [HideInInspector] public float standAhead = 2.5f;
    [HideInInspector] public float minimumStandAhead = 0.8f;
    [HideInInspector] public float approachClearance = 4.2f;
    [HideInInspector] public float guardHalfWidth = 0.65f;
    [HideInInspector] public float guardHalfHeight = 1.2f;
    [HideInInspector] public float guardHalfDepth = 0.05f;
    [HideInInspector] public float guardForwardOffset = 1.4f;
    [HideInInspector] public float timeoutSeconds = 2f;
    [HideInInspector] public float slideDistance = 1.5f;
    [HideInInspector] public float slideSeconds = 0.35f;
    [HideInInspector] public GameObject impactVfx;
    [HideInInspector] public float warpFadeOutSeconds = 0.04f;
    [HideInInspector] public float warpFadeInSeconds = 0.08f;
    float guardCenterHeight = 1.2f;
    float activeGuardForwardOffset;
    float impactVfxLifetime = 2f;
    float hitLagDuration = 0.06f, hitLagTimeScale = 0.1f;
    AnimationCurve hitLagShape;
    CharacteContext ctx;
    DefensiveParryAttack attack;
    PlayerContext player;
    int request;
    int life;
    bool active, impact, restoring;
    float elapsed, slideElapsed, slideApplied;
    Vector3 slideDirection;
    CharacterVisibilityController warpVisibility;
    CharacterPlacementRequest pendingPlacement;
    CharacterPlacementFootprint slideFootprint;
    readonly RaycastHit[] landingGroundHits = new RaycastHit[16];
    bool arrived;
    DefensiveParryActorProfile loadedProfile;
    CharacterStats sessionDefinition;
    ProjectileParryVolley projectileVolley;
    bool HasGuardSource => attack != null && (projectileVolley != null
        ? projectileVolley.CanWait : attack.Matches(request));
    int playerLife;
    CameraShotHandle shotCamera;
    int selfControlToken;
    PlayerMovementCC selfMovement;
    bool selfMovementWasEnabled;
    public CharacteContext ActorContext => ctx;
    public bool IsSelfGuard => active && ctx == player;
    public int RequestId => request;
    public PlayerContext ProtectedPlayer => player;
    public event System.Action<DefensiveParryController> Accepted;
    public event System.Action<DefensiveParryController> Arrived;
    public event System.Action<DefensiveParryController> Impacted;
    public event System.Action<DefensiveParryController, bool> Finished;
    public DefensiveParryActorProfile Settings => ctx != null && ctx.baseStats != null && ctx.baseStats.defensiveParry != null
        ? ctx.baseStats.defensiveParry : defaultSettings;
    Transform ActorTransform => ctx != null ? ctx.transform : transform;
    public Vector3 GuardCenter => ActorTransform.position + Vector3.up * guardCenterHeight +
        ActorTransform.forward * (active && arrived ? activeGuardForwardOffset : guardForwardOffset);
    public bool IsExecuting => active;
    public bool HasArrived => active && arrived;
    internal bool CanYieldRecoveryFor(PlayerContext issuer, DefensiveParryAttack source) =>
        active && impact && !restoring && cooperativeSession == null && attack == source && player == issuer &&
        source != null && request == source.RequestId && source.CanChainRecovery(this, issuer) &&
        ctx != null && ctx.LifeGeneration == life && ctx.baseStats == sessionDefinition &&
        issuer != null && issuer.LifeGeneration == playerLife && member != null && member.OwnsReservation(this) &&
        ctx.AnimBrain != null && !ctx.AnimBrain.IsDowned &&
        ctx.AnimBrain.CurrentAnimationMode == CharacterAnimationMode.Parry;
    float ActorDeltaTime => ctx == null || ctx.UsesWorldSlow
        ? TimeSlowManager.Instance.WorldDeltaTime
        : Time.deltaTime;
    public void CancelFor(DefensiveParryAttack source, int id)
    {
        if (active && attack == source && request == id) Cancel();
    }

    void Awake()
    {
        ctx = CharacterContextModuleLookup.ResolveContext(this);
        ctx?.ResolveReferences();
        if (member == null && ctx != null) member = ctx.FieldAllyMember;
        ResolveProfile();
    }
    public bool IsReadyFor(DefensiveParryAttack source, int id) => active && arrived && !impact && attack == source &&
        request == id && ctx != null && ctx.LifeGeneration == life && ctx.HealthSystem != null && ctx.HealthSystem.IsAlive &&
        ctx.baseStats == sessionDefinition && player != null && player.LifeGeneration == playerLife &&
        player.isActiveAndEnabled && player.HealthSystem != null && player.HealthSystem.IsAlive &&
        ctx.AnimBrain != null && (ctx.AnimBrain.ParryPhase == ParryAnimationPhase.Begin ||
            ctx.AnimBrain.ParryPhase == ParryAnimationPhase.Loop);

    public bool CanBegin(PlayerContext protectedPlayer, DefensiveParryAttack source) =>
        TryResolveBeginPose(protectedPlayer, source, out _, out _);

    public string DescribeParryReadiness(PlayerContext issuer, DefensiveParryAttack source)
    {
        if (!ResolveProfile()) return "Missing/invalid actor profile or Parry animation";
        if (!CanStartGuard(issuer, source))
            return $"Actor not ready: enabled={isActiveAndEnabled} activeGuard={active} " +
                $"alive={ctx?.HealthSystem?.IsAlive} life={ctx?.stateHub?.LifeSM.CurrentId} " +
                $"animation={ctx?.AnimBrain?.CurrentAnimationMode} downed={ctx?.AnimBrain?.IsDowned} " +
                $"driver={ctx?.AnimDriver != null} member={member != null}";
        if (!source.CanAcceptCommand(issuer)) return "Attack currently rejects the command (see enemy reason above)";
        var placementDetails = new System.Text.StringBuilder();
        if (ctx == issuer)
        {
            if (!CanBeginSelf(issuer, source))
                return "Self guard blocked by movement/skill state or missing body footprint";
        }
        else if (!TryResolveBeginPose(issuer, source, out _, out _, placementDetails))
            return "No safe guard placement:\n" + placementDetails;
        return (source.CanApproachGuard(issuer, this) ? "Ready" :
            "Timed approach rejected: window nearly closed, facing/passed guard, unsafe path/ground or missing footprint") +
            (placementDetails.Length > 0 ? "\n" + placementDetails : "");
    }

    void TraceGuard(string message)
    {
        if (player != null && player.interruptionCommand != null && player.interruptionCommand.logDefensiveParry)
            player.interruptionCommand.LogDefensiveParry($"guard='{ctx?.name}' attack={attack?.GetInstanceID()} " +
                $"request={request} phase={ctx?.AnimBrain?.ParryPhase} position={ctx?.transform.position} {message}");
    }

    internal bool TryPreviewGuardPose(PlayerContext issuer, DefensiveParryAttack source, out Vector3 position, out Quaternion rotation)
    {
        position = default; rotation = Quaternion.identity;
        if (ctx == issuer)
        {
            if (!CanBeginSelf(issuer, source)) return false;
            Vector3 direction = source.transform.position - ctx.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < .01f) return false;
            position = ctx.transform.position; rotation = Quaternion.LookRotation(direction);
            return true;
        }
        if (!TryResolveBeginPose(issuer, source, out _, out var pose)) return false;
        position = pose.StartPosition; rotation = pose.StartRotation;
        return true;
    }

    // Player-only entry point. Shared presentation, contact and reactions still belong here.
    public bool CanBeginSelf(PlayerContext issuer, DefensiveParryAttack source)
    {
        if (ctx != issuer || !CanStartGuard(issuer, source)) return false;
        if (ctx.stateHub != null)
        {
            if (CanYieldRecoveryFor(issuer, source) || CanYieldMeleeFor(issuer))
            {
                // Only the old guard's own locks are replaceable; roots, silence and other
                // owners' locks still prevent self guard. This query does not release them.
                if ((ctx.stateHub.ControlFlagsExcept(active ? selfControlToken : 0) &
                    (ControlBlockFlags.Move | ControlBlockFlags.Skill)) != 0) return false;
            }
            else if (!ctx.stateHub.CanUseSkill() || !ctx.stateHub.CanMove()) return false;
        }
        return TryGetFootprint(out _);
    }

    bool CanStartGuard(PlayerContext issuer, DefensiveParryAttack source)
    {
        if (ctx != null && ctx.stateHub != null && !ctx.stateHub.GetAdmission(CharacterAction.Parry).Allowed) return false;
        if (!ResolveProfile()) return false;
        if (member == null && ctx != null) member = ctx.FieldAllyMember;
        bool recovery = CanYieldRecoveryFor(issuer, source);
        bool melee = CanYieldMeleeFor(issuer);
        return isActiveAndEnabled && (!active || recovery) && issuer != null && source != null && ctx != null &&
            ctx.isActiveAndEnabled && ctx.HealthSystem != null && ctx.HealthSystem.IsAlive &&
            (ctx.stateHub == null || ctx.stateHub.LifeSM.CurrentId == LifeStateId.Alive) &&
            member != null && (recovery || ((!member.IsBusy || melee) && !member.IsReserved)) && !member.IsInKnockback &&
            ctx.AnimDriver != null && ctx.AnimBrain != null && AnimationSettings != null && AnimationSettings.IsConfigured &&
            (recovery || melee || CharacterAnimationTransitionPolicy.CanStart(ctx.AnimBrain.CurrentAnimationMode, CharacterAnimationMode.Parry,
                CharacterAnimationTransitionReason.NormalCommand, ctx.AnimBrain.IsDowned));
    }

    // Readiness may inspect a cancellable melee without changing its playback or hitboxes.
    bool CanYieldMeleeFor(PlayerContext issuer) => ctx == issuer && ctx != null &&
        ctx.MeleeController != null && ctx.MeleeController.IsPlayerParryWindowOpen &&
        ctx.AnimBrain != null && ctx.AnimBrain.CanPrepareMeleeParry;

    Collider ResolvePlacementBody()
    {
        // Guard placement and recoil use the locomotion body, including companions.
        // The model's Position collider can move below the floor with root.x animation.
        return ctx != null && ctx.cc != null && ctx.cc.enabled ? ctx.cc :
            ctx != null && ctx.ColliderRefs != null ? ctx.ColliderRefs.CharacterPositionCollider : null;
    }

    bool TryGetFootprint(out CharacterPlacementFootprint footprint)
    {
        return CharacterPlacementFootprintUtility.TryGetColliderFootprint(ResolvePlacementBody(),
            ctx != null ? ctx.transform : transform, out footprint, out _);
    }

    public bool TryBeginSelf(PlayerContext issuer, DefensiveParryAttack source, int id)
    {
        ctx?.ResolveReferences();
        if (!CanBeginSelf(issuer, source) || !source.CanAcceptCommand(issuer)) return false;
        Vector3 direction = source.transform.position - ctx.transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < .01f || !TryGetFootprint(out var footprint)) return false;
        bool movementWasEnabled = issuer.movement != null && issuer.movement.enabled;
        if (!member.TryBeginTransientExecution(this, protectActor: false, allowCollisionOverride: false)) return false;
        // Preflight and reservation succeeded. End melee before entering the normal Parry state.
        issuer.MeleeController?.InterruptMelee();
        attack = source; player = issuer; request = id; life = ctx.LifeGeneration;
        CaptureRecoil(source);
        playerLife = player.LifeGeneration; sessionDefinition = ctx.baseStats;
        active = true; impact = false; elapsed = slideElapsed = slideApplied = 0f;
        arrived = true; pendingPlacement = null; slideFootprint = footprint;
        selfControlToken = ctx.stateHub != null ? ctx.stateHub.AcquireExternalControlBlockToken(
            ControlBlockFlags.Move | ControlBlockFlags.Rotate | ControlBlockFlags.Shoot | ControlBlockFlags.Skill, nameof(DefensiveParryController)) : 0;
        // The Player movement module also performs overlap separation, outside CanMove().
        selfMovement = issuer.movement;
        selfMovementWasEnabled = movementWasEnabled;
        if (selfMovement != null) selfMovement.enabled = false;
        ctx.transform.rotation = Quaternion.LookRotation(direction);
        ResolveActiveGuardOffset();
        ctx.AnimBrain.PlaybackEvent += OnPlayback;
        if (!ctx.AnimDriver.TryBeginParry(id)) { Cancel(); return false; }
        BeginDamageProtection();
        player?.interruptionCommand?.AcceptParryCommand();
        Accepted?.Invoke(this);
        TraceGuard("Accepted self guard");
        shotCamera = GameplayCameraDirector.BeginParry(this, player, ctx.transform, loadedProfile);
        Arrived?.Invoke(this);
        return active;
    }

    bool ResolveProfile()
    {
        var next = Settings;
        if (next == null || !next.IsConfigured || AnimationSettings == null || !AnimationSettings.IsConfigured) return false;
        if (next == loadedProfile) return true;
        loadedProfile = next;
        worldLayers = next.worldLayers;
        standAhead = next.standAhead; minimumStandAhead = next.minimumStandAhead;
        approachClearance = next.approachClearance;
        guardHalfWidth = next.guardHalfWidth; guardHalfHeight = next.guardHalfHeight;
        guardHalfDepth = next.guardHalfDepth;
        guardCenterHeight = next.guardCenterHeight;
        guardForwardOffset = next.guardForwardOffset; timeoutSeconds = next.timeoutSeconds;
        activeGuardForwardOffset = guardForwardOffset;
        warpFadeOutSeconds = next.warpFadeOutSeconds; warpFadeInSeconds = next.warpFadeInSeconds;
        impactVfx = next.impactVfx;
        impactVfxLifetime = next.impactVfxLifetime;
        hitLagDuration = next.hitLagDuration; hitLagTimeScale = next.hitLagTimeScale;
        hitLagShape = next.hitLagShape != null && next.hitLagShape.length > 0 ? next.hitLagShape : null;
        return true;
    }

    void CaptureRecoil(DefensiveParryAttack source)
    {
        // Freeze the accepted skill's values for this guard, including cooperative recovery.
        projectileVolley = source.AcceptedProjectileVolley;
        var settings = source.skill.defensiveParry;
        slideDistance = settings.slideDistance;
        slideSeconds = settings.slideSeconds;
    }

    bool TryResolveBeginPose(PlayerContext protectedPlayer, DefensiveParryAttack source,
        out CharacterPlacementRequest placement, out CharacterPlacementResult pose,
        System.Text.StringBuilder diagnostics = null)
    {
        placement = null;
        pose = default;
        if (ctx == protectedPlayer || !CanStartGuard(protectedPlayer, source))
        { diagnostics?.AppendLine("  Rejected: companion guard state is not ready."); return false; }
        if (source.UsesCustomPosition)
        {
            if (!source.TryPlanCustomPosition(protectedPlayer, this, out var custom))
            { diagnostics?.AppendLine("  Rejected: custom Parry position or slide path is unsafe."); return false; }
            placement = custom.PartnerRequest; pose = custom.PartnerPose;
            return true;
        }
        Vector3 direction = source.transform.position - protectedPlayer.transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.01f)
        { diagnostics?.AppendLine("  Rejected: Player/caster planar separation is below 0.1 m."); return false; }
        float sourceDistance = direction.magnitude;
        direction.Normalize();
        Collider body = ResolvePlacementBody();
        if (!CharacterPlacementFootprintUtility.TryGetColliderFootprint(body, ctx.transform, out var footprint, out var footprintError))
        { diagnostics?.AppendLine("  Rejected: " + footprintError); return false; }
        float ahead = Mathf.Clamp(sourceDistance - approachClearance, minimumStandAhead, standAhead);
        Vector3 desired = protectedPlayer.transform.position + direction * ahead;
        Vector3 sideways = Vector3.Cross(Vector3.up, direction) * Mathf.Max(0f, loadedProfile.standSideways);
        Quaternion heading = Quaternion.LookRotation(direction);
        var candidates = sideways.sqrMagnitude > 0f
            ? new[]
            {
                new CharacterPlacementRequest.Candidate(desired + sideways, heading, 0, 0),
                new CharacterPlacementRequest.Candidate(desired - sideways, heading, 1, 0)
            }
            : new[] { new CharacterPlacementRequest.Candidate(desired, heading, 0, 0) };
        diagnostics?.AppendLine($"  Guard profile='{Settings?.name}' actor={ctx.transform.position:F3} player={protectedPlayer.transform.position:F3} caster={source.transform.position:F3} distance={sourceDistance:F3} ahead={ahead:F3} min={minimumStandAhead:F3} max={standAhead:F3} clearance={approachClearance:F3} worldMask={worldLayers.value}");
        diagnostics?.AppendLine($"  Body='{body.name}' id={body.GetInstanceID()} enabled={body.enabled} shape={footprint.Shape} center={footprint.CenterOffset:F3} radius={footprint.Radius:F3} height={footprint.Height:F3} extents={footprint.HalfExtents:F3} scale={body.transform.lossyScale:F3}");
        placement = new CharacterPlacementRequest(ctx.transform, body, footprint, ctx.TargetIdentity,
            source.transform, CharacterPlacementRequest.AnchorSnapshot.Capture(source.transform),
            candidates,
            null, 0f, null, worldLayers, ~0, null, this, false, false, true,
            // A static warp uses the exact body shape; inflated padding can touch the floor
            // and score a false world obstruction while the guard pose is being raised.
            runtimePolicy: CharacterPlacementRuntimePolicy.CreateDefault(true, 0.75f,
                QueryTriggerInteraction.Ignore, collisionPadding: 0f),
            poseValidator: diagnostics == null ? HasLandingGround :
                (position, rotation) => HasLandingGround(position, rotation, diagnostics));
        return TryResolveGuardPlacement(placement, out pose, diagnostics);
    }

    bool TryResolveGuardPlacement(CharacterPlacementRequest placement, out CharacterPlacementResult pose,
        System.Text.StringBuilder diagnostics = null)
    {
        if (!CharacterPlacementResolver.TryResolve(placement, CharacterPlacementReservationRegistry.Shared, out pose, diagnostics))
        { diagnostics?.AppendLine("  Resolver failed: " + pose.FailureReason); return false; }
        bool accepted = pose.Score.MaxWorldPenetration <= PlacementContactTolerance;
        diagnostics?.AppendLine($"  {(accepted ? "Accepted" : "Rejected: world penetration exceeds tolerance")}: resolved={pose.StartPosition:F3} worldPenetration={pose.Score.MaxWorldPenetration:F5} tolerance={PlacementContactTolerance:F5} actorPenetration={pose.Score.MaxActorPenetration:F5} (actor/reservation overlap is scored, not a Parry rejection gate)");
        return accepted;
    }

    bool HasLandingGround(Vector3 position, Quaternion rotation) => HasLandingGround(position, rotation, null);

    bool HasLandingGround(Vector3 position, Quaternion rotation, System.Text.StringBuilder diagnostics)
    {
        // A baked NavMesh can remain above a removed/moved floor. Require nearby physical
        // support as well, both when accepting the command and when fade-out completes.
        const float tolerance = 0.2f;
        int count = Physics.RaycastNonAlloc(position + Vector3.up * tolerance, Vector3.down,
            landingGroundHits, tolerance * 2f, worldLayers, QueryTriggerInteraction.Ignore);
        diagnostics?.AppendLine($"  Landing ground: position={position:F3} tolerance={tolerance:F3} mask={worldLayers.value} hits={count}/{landingGroundHits.Length}");
        if (count == landingGroundHits.Length)
        { diagnostics?.AppendLine("  Rejected: landing ground query buffer full."); return false; }
        for (int i = 0; i < count; i++)
        {
            var hit = landingGroundHits[i];
            diagnostics?.AppendLine($"   Ground collider='{hit.collider.name}' id={hit.collider.GetInstanceID()} layer={hit.collider.gameObject.layer} point={hit.point:F3} normalY={hit.normal.y:F3} character={hit.collider.GetComponentInParent<CharacteContext>() != null}");
            if (hit.normal.y < 0.5f || hit.collider.GetComponentInParent<CharacteContext>() != null) continue;
            return true;
        }
        diagnostics?.AppendLine("  Rejected: no nearby physical floor with normalY >= 0.5 (character colliders excluded).");
        return false;
    }

    public bool TryBegin(PlayerContext protectedPlayer, DefensiveParryAttack source, int id)
    {
        ctx?.ResolveReferences();
        if (!TryResolveBeginPose(protectedPlayer, source, out var placement, out var pose)) return false;
        if (!member.TryBeginTransientExecution(this, protectActor: false, allowCollisionOverride: false)) return false;
        if (!CharacterPlacementReservationRegistry.Shared.TryReserve(placement, pose, out _))
        {
            member.EndTransientExecution(this);
            return false;
        }
        attack = source; player = protectedPlayer; request = id; life = ctx.LifeGeneration;
        CaptureRecoil(source);
        playerLife = player.LifeGeneration; sessionDefinition = ctx.baseStats;
        active = true; impact = false; elapsed = slideElapsed = slideApplied = 0f;
        arrived = false;
        pendingPlacement = placement;
        slideFootprint = placement.Footprint;
        ctx.AnimBrain.PlaybackEvent += OnPlayback;
        if (!ctx.AnimDriver.TryBeginParry(id)) { Cancel(); return false; }
        BeginDamageProtection();
        player?.interruptionCommand?.AcceptParryCommand();
        Accepted?.Invoke(this);
        TraceGuard("Accepted companion; waiting for warp arrival");
        // Raise the guard while fading out, so the visual transition does not add another
        // startup delay. No interception is allowed until the actor has actually arrived.
        BeginWarpVisibility();
        return active;
    }

    void BeginWarpVisibility()
    {
        warpVisibility = ctx.Visibility;
        if (warpVisibility != null && warpVisibility.isActiveAndEnabled)
        {
            warpVisibility.Disappeared += OnWarpHidden;
            warpVisibility.Disappear(warpFadeOutSeconds);
        }
        else OnWarpHidden();
    }

    void OnWarpHidden()
    {
        if (warpVisibility != null) warpVisibility.Disappeared -= OnWarpHidden;
        if (!active || arrived) return;
        if (ctx == null || !ctx.isActiveAndEnabled || ctx.LifeGeneration != life ||
            ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive || !HasGuardSource)
        { TraceGuard("Warp arrival rejected: actor/request changed or reserved landing no longer safe"); Cancel(); return; }
        if (customWarpPlacement != null)
        {
            var place = customWarpPlacement; customWarpPlacement = null;
            if (!place()) { TraceGuard("Custom warp landing became unavailable"); Cancel(); return; }
        }
        else
        {
            // Recheck the originally reserved point; never chase a moving player during fade-out.
            if (pendingPlacement == null ||
                !CharacterPlacementResolver.TryResolve(pendingPlacement, CharacterPlacementReservationRegistry.Shared, out var pose) ||
                pose.Score.MaxWorldPenetration > PlacementContactTolerance)
            { TraceGuard("Warp arrival rejected: reserved landing no longer safe"); Cancel(); return; }
            ctx.transform.SetPositionAndRotation(pose.StartPosition, pose.StartRotation);
            if (ctx is AllyContext companion && companion.agent != null && companion.agent.enabled && companion.agent.isOnNavMesh)
                companion.agent.nextPosition = pose.StartPosition;
        }
        Physics.SyncTransforms();
        arrived = true;
        ResolveActiveGuardOffset();
        pendingPlacement = null;
        if (warpVisibility != null) warpVisibility.Appear(warpFadeInSeconds);
        shotCamera = GameplayCameraDirector.BeginParry(this, player, ActorTransform, loadedProfile);
        Arrived?.Invoke(this);
        TraceGuard("Arrived at reserved guard position");
    }

    void ResolveActiveGuardOffset()
    {
        activeGuardForwardOffset = attack != null && attack.skill != null &&
            attack.skill.defensiveParry?.mode == DefensiveParryMode.Contact
            ? DefensiveParryGeometry.ContactGuardOffset(ActorTransform.position, ActorTransform.forward,
                attack.CasterContext.transform.position, guardForwardOffset, guardHalfDepth)
            : guardForwardOffset;
    }

    public void ConfirmImpact(DefensiveParryAttack source, int id, bool feedback = true)
        => TryConfirmImpact(source, id, GuardCenter, feedback);

    internal bool TryConfirmImpact(DefensiveParryAttack source, int id, Vector3 point, bool feedback = true)
    {
        if (!IsReadyFor(source, id) || !ctx.AnimDriver.TryParryImpact(id, slideSeconds)) return false;
        impact = true;
        if (feedback && cooperativeSession == null) GameplayCameraDirector.PlayNormalParryImpact(shotCamera);
        if (feedback) PlayImpactCue(point);
        Impacted?.Invoke(this);
        slideDirection = -ctx.transform.forward;
        BeginPlayerRecoil();
        if (feedback && hitLagDuration > 0f)
            GlobalTimeScaleManager.Instance.RequestHitLag(hitLagDuration, hitLagTimeScale, hitLagShape);
        if (feedback) SpawnImpactVfx(point);
        return true;
    }

    internal void PlayImpactCue(Vector3 position)
    {
        if (loadedProfile != null && loadedProfile.impactCue != null)
            AudioService.Instance.PlayAtPosition(loadedProfile.impactCue, position);
    }

    internal GameObject SpawnImpactVfx(Vector3 position)
    {
        if (impactVfx == null || ctx == null) return null;
        return VfxSpawner.Instance?.SpawnVfx(impactVfx, position, ctx.transform.rotation,
            lifetimeMode: VfxLifetimeMode.Explicit, explicitLifetime: impactVfxLifetime,
            useWorldTimeScale: false);
    }
    void Update()
    {
        if (!active) return;
        if (ctx == null || ctx.LifeGeneration != life || ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive ||
            ctx.baseStats != sessionDefinition || player == null || !player.isActiveAndEnabled ||
            player.LifeGeneration != playerLife || player.HealthSystem == null || !player.HealthSystem.IsAlive ||
            (player.interruptionCommand == null || !player.interruptionCommand.defensiveParryEnabled) ||
            GameplayCameraDirector.PresentationActive ||
            (!impact && cooperativeSession == null && !HasGuardSource))
        { TraceGuard("Cancelled: actor/player/request invalid, profile changed or cinematic active"); Cancel(); return; }
        elapsed += ActorDeltaTime;
        if (!impact && cooperativeSession == null && projectileVolley == null && !attack.IsTimedApproach && elapsed >= timeoutSeconds && ctx.AnimBrain.ParryPhase != ParryAnimationPhase.Exit)
        {
            TraceGuard("Timed out without hitbox interception");
            ctx.AnimDriver.EndParry(request);
        }
        if (shotCamera != null && (ctx.AnimBrain.ParryImpactProgress >= .8f ||
            ctx.AnimBrain.ParryPhase == ParryAnimationPhase.Exit))
        {
            GameplayCameraDirector.Release(shotCamera);
            shotCamera = null;
        }
    }
    void LateUpdate()
    {
        if (!active || !impact || slideElapsed >= slideSeconds) return;
        float dt = ActorDeltaTime;
        if (dt <= 0f) return;
        slideElapsed += dt;
        float next = slideDistance * Mathf.Clamp01(slideElapsed / slideSeconds);
        float distance = next - slideApplied;
        slideApplied = next;
        // Production companion position colliders are animated triggers. Sweep their accepted
        // placement footprint, rather than requiring a solid collider or following recoil bones.
        Vector3 before = ctx.transform.position;
        var shape = DefensiveParrySlideMotor.ResolveShape(slideFootprint, ctx.transform);
        distance = CharacterBodySweepUtility.ResolveAllowedDistance(shape, slideDirection, distance,
            0.03f, ~0, QueryTriggerInteraction.Ignore, ctx.transform);
        Vector3 desired = ctx.transform.position + slideDirection * distance;
        if (NavMesh.Raycast(ctx.transform.position, desired, out var edge, NavMesh.AllAreas)) desired = edge.position;
        if (NavMesh.SamplePosition(desired, out var sample, 0.2f, NavMesh.AllAreas) && Mathf.Abs(sample.position.y - desired.y) < 0.2f)
        {
            // Self guard shares the Player vertical motor's controller. Companions are
            // positioned by the reserved footprint sweep while autonomy is suspended;
            // a second CC.Move can depenetrate an adjacent actor upward after the warp.
            if (ctx == player && ctx.cc != null && ctx.cc.enabled) ctx.cc.Move(sample.position - ctx.transform.position);
            else ctx.transform.position = sample.position;
        }
        if (ctx is AllyContext companion && companion.agent != null && companion.agent.enabled && companion.agent.isOnNavMesh)
            companion.agent.nextPosition = ctx.transform.position;
        MovePlayerRecoil(ctx.transform.position - before);
        if (slideElapsed >= slideSeconds) EndPlayerRecoil();
    }
    void OnPlayback(CharacterAnimBrain.PlaybackSignal signal)
    {
        if (signal.Kind == CharacterAnimBrain.PlaybackKind.Parry && signal.RequestId == request &&
            (signal.Phase == CharacterAnimBrain.PlaybackPhase.Completed || signal.Phase == CharacterAnimBrain.PlaybackPhase.Interrupted))
        {
            TraceGuard("Parry animation " + signal.Phase);
            Cancel();
        }
    }
    public void Cancel()
    {
        if (!active || restoring) return;
        TraceGuard($"Finished impact={impact} arrived={arrived} attackResult='{attack?.LastResult}' probe='{attack?.LastProbe}'");
        restoring = true;
        active = false;
        EndDamageProtection();
        EndPlayerRecoil();
        customWarpPlacement = null;
        if (warpVisibility != null)
        {
            warpVisibility.Disappeared -= OnWarpHidden;
            warpVisibility.SetVisibleImmediate();
            warpVisibility = null;
        }
        pendingPlacement = null;
        arrived = false;
        if (ctx != null)
        {
            if (ctx.AnimBrain != null) ctx.AnimBrain.PlaybackEvent -= OnPlayback;
            ctx.AnimDriver?.EndParry(request, true);
        }
        if (cooperativePlayerReservation) member?.ReleaseReservation(this);
        else member?.EndTransientExecution(this);
        cooperativePlayerReservation = false;
        if (selfControlToken != 0) ctx?.stateHub?.ReleaseExternalControlBlockToken(selfControlToken);
        selfControlToken = 0;
        if (selfMovement != null)
        {
            if (cooperativeMovementToken != 0) selfMovement.ReleaseSuspensionToken(cooperativeMovementToken);
            else selfMovement.enabled = selfMovementWasEnabled;
        }
        cooperativeMovementToken = 0;
        selfMovement = null;
        CharacterPlacementReservationRegistry.Shared.ReleaseOwner(this);
        GameplayCameraDirector.Release(shotCamera, impact ? CameraShotEnd.HoldAndBlend : CameraShotEnd.BlendOut);
        shotCamera = null;
        var coordinated = cooperativeSession;
        cooperativeSession = null;
        if (coordinated == null) attack?.ReleaseDefender(this, request);
        projectileVolley?.Release(this);
        projectileVolley = null;
        attack = null; player = null; request = 0;
        restoring = false;
        coordinated?.OnGuardEnded(this, impact);
        Finished?.Invoke(this, impact);
    }
    void OnDisable() { Cancel(); }
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.matrix = Matrix4x4.TRS(GuardCenter, ActorTransform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(guardHalfWidth * 2f, guardHalfHeight * 2f, guardHalfDepth * 2f));
    }
}
