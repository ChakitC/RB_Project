using System.Collections.Generic;
using UnityEngine;

// Skill-authored opt-in. The issuing Player selects the defender from its own party.
[DisallowMultipleComponent]
public sealed partial class DefensiveParryAttack : MonoBehaviour
{
    public SkillDefinition skill;
    public AllyContext ally;
    [Tooltip("Legacy serialized value. Targeted Parry offers no longer use Command Range.")]
    [HideInInspector] public float commandRange = 8f;
    [Min(0.01f)] public float knockbackDistance = 2f;
    [Min(0.01f)] public float knockbackSeconds = 0.4f;
    public LayerMask worldLayers = 1;
    [Range(0f, 1f)] public float windowStartNormalized = 0f;
    [Range(0f, 1f)] public float windowEndNormalized = 0.62f;
    CharacteContext ctx;
    CharacterSkillManager subscribedManager;
    SkillDefensiveParrySettings profile;
    SkillHitboxSequenceRuntime execution;
    int requestId;
    int life;
    bool resolved;
    SkillPreCastHoldHandle windupHold;
    float windupRemaining;
    int windupStartFrame;
    Vector3 previousRoot;
    float observedChargeSpeed;
    readonly Dictionary<(CharacteContext target, int window), int> passedTargets = new();
    ProjectileParryVolley[] projectileVolleys;
    int[] releaseOrder;
    internal ProjectileParryVolley GetProjectileVolley(string releaseId)
    {
        if (projectileVolleys == null) return null;
        if (!skill.HasProjectileReleases) return string.IsNullOrEmpty(releaseId) ? projectileVolleys[0] : null;
        int index = System.Array.FindIndex(profile.windows, w => w.projectileReleaseId == releaseId);
        return index >= 0 ? projectileVolleys[index] : null;
    }
    internal ProjectileParryVolley AcceptedProjectileVolley =>
        projectileVolleys != null && acceptedWindow >= 0 ? projectileVolleys[acceptedWindow] : null;
    internal bool GuardsAgainstHitboxKnockback(SkillHitboxSequenceRuntime hitbox, int castId, IDamageable target) =>
        hitbox == execution && castId == requestId && ctx != null && ctx.LifeGeneration == life &&
        AcceptedProjectileVolley?.CanWait == true && defender != null && defender.IsExecuting &&
        ReferenceEquals(target, defender.ActorContext.HealthSystem);
    ProjectileParryVolley ProjectileVolley
    {
        get
        {
            int index = projectileVolleys == null ? -1 : WindowIndex;
            return index >= 0 ? projectileVolleys[index] : null;
        }
    }

    int SelectWindow(SkillAnimationPhase phase, float time)
    {
        if (projectileVolleys == null || projectileVolleys.Length == 1) return profile.FindWindow(phase, time);
        if (parryTarget == null || !parryTarget.TryResolveLiveContext(out var target)) return -1;
        int best = -1;
        float earliest = float.PositiveInfinity;
        Vector3 delta = target.transform.position - ctx.transform.position;
        delta.y = 0f;
        for (int i = 0; i < projectileVolleys.Length; i++)
        {
            var w = profile.windows[i];
            if (w.phase != phase || !w.Contains(time) || consumedWindows.Contains(i) || !projectileVolleys[i].CanAccept ||
                (w.maxCommandDistance > 0f && delta.sqrMagnitude > w.maxCommandDistance * w.maxCommandDistance)) continue;
            float arrival = projectileVolleys[i].EstimateArrivalSeconds(target.transform.position);
            if (best < 0 || arrival < earliest || (arrival == earliest && releaseOrder[i] < releaseOrder[best]))
            { earliest = arrival; best = i; }
        }
        return best;
    }
    int acceptedWindow = -1;
    float acceptedWindowEnd;
    readonly HashSet<int> consumedWindows = new();
    readonly HashSet<int> suppressedWindows = new();
    bool ContinueAfterParry => profile != null && profile.Outcome(acceptedWindow) == DefensiveParryOutcome.ContinueSkill;
    readonly List<Collider> playerColliders = new List<Collider>();
    PlayerContext protectedPlayer;
    DefensiveParryController defender;
    public DefensiveParryController Defender => defender;
    Vector3 previousPlayerRoot;
    public CharacteContext CasterContext => ctx;
    public int RequestId => requestId;
    public int WindowIndex => OwnsCurrentSkill && TryGetParryTime(out var phase, out float time)
        ? SelectWindow(phase, time) : -1;
    float CurrentWindowEnd => profile.HasMultipleWindowData ? profile.WindowEnd(WindowIndex) : windowEndNormalized;
    public string LastResult { get; private set; } = "Idle";
    public string LastProbe { get; private set; } = "No probe";
    public int SuccessCount { get; private set; }
    public bool IsPreparingCharge => windupHold.IsValid;
    public bool WindowOpen
    {
        get
        {
            int index = WindowIndex;
            return index >= 0 && !resolved && !IsTimedApproach && !HasCooperativeSession && profile.IsConfigured &&
                !consumedWindows.Contains(index) && (projectileVolleys == null || projectileVolleys[index].CanAccept);
        }
    }
    public bool OwnsCurrentSkill => isActiveAndEnabled && profile != null && ctx != null && ctx.LifeGeneration == life &&
        requestId > 0 && ctx.AnimBrain != null && ctx.AnimBrain.TryGetActiveSkillNormalizedTime(requestId, out _);

    internal bool CanChainRecovery(DefensiveParryController guard, PlayerContext issuer) =>
        guard != null && (defender == guard || customPlayerGuard == guard) && protectedPlayer == issuer && WindowOpen &&
        acceptedWindow >= 0 && (projectileVolleys != null ? WindowIndex != acceptedWindow : WindowIndex > acceptedWindow) && ContinueAfterParry &&
        consumedWindows.Contains(acceptedWindow);

    void Awake()
    {
        ctx = GetComponentInParent<CharacteContext>(); ctx?.ResolveReferences();
    }
    void OnEnable() { RefreshSubscription(); }
    void RefreshSubscription()
    {
        ctx?.ResolveReferences();
        var next = ctx != null ? ctx.SkillManager : null;
        if (next == subscribedManager) return;
        if (subscribedManager != null)
        {
            subscribedManager.CastStarted -= OnCastStarted;
            subscribedManager.CastCancelled -= OnOfferCastCancelled;
            subscribedManager.ProjectileReleased -= OnProjectileReleased;
            EndParryOffer();
        }
        subscribedManager = next;
        if (subscribedManager != null)
        {
            subscribedManager.CastStarted += OnCastStarted;
            subscribedManager.CastCancelled += OnOfferCastCancelled;
            subscribedManager.ProjectileReleased += OnProjectileReleased;
        }
    }
    void OnProjectileReleased(int id, string marker)
    {
        if (id == requestId) GetProjectileVolley(marker)?.FinishRelease();
    }

    void Update()
    {
        CooperativeSession?.Tick();
        if (ctx != null && ctx.SkillManager != subscribedManager) RefreshSubscription();
        RefreshParryOffer();
        if (!windupHold.IsValid) return;
        if (!OwnsCurrentSkill || ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive)
        { ReleaseWindup(); return; }
        if (Time.frameCount == windupStartFrame) return;
        windupRemaining -= ctx.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
        if (windupRemaining <= 0f) ReleaseWindup();
    }

    void ReleaseWindup()
    {
        if (windupHold.IsValid) ctx?.AnimDriver?.ReleasePreCastHold(windupHold);
        windupHold = default;
        windupRemaining = 0f;
    }
    void OnCastStarted(ActiveSkillCastInfo cast)
    {
        ResetExecution();
        profile = cast.SkillDef != null ? cast.SkillDef.defensiveParry : null;
        if (profile == null) return;
        skill = cast.SkillDef;
        worldLayers = profile.worldLayers;
        windowStartNormalized = profile.windowStartNormalized; windowEndNormalized = profile.windowEndNormalized;
        knockbackDistance = profile.knockbackDistance; knockbackSeconds = profile.knockbackSeconds;
        requestId = cast.RequestId; life = ctx.LifeGeneration; resolved = false;
        parryTarget = cast.PrimaryTarget ?? SkillTargetHandle.None;
        if (profile.mode == DefensiveParryMode.Projectile)
        {
            if (skill.UsesTargetRush || !skill.TryFindPayload(out ProjectileSkillPayloadDef _) ||
                ctx.TargetIdentity != AITargetIdentity.Enemy || !profile.IsConfigured)
            { profile = null; return; }
            projectileVolleys = new ProjectileParryVolley[profile.windows.Length];
            releaseOrder = new int[projectileVolleys.Length];
            var ordered = skill.HasProjectileReleases ? skill.OrderedProjectileReleases() : null;
            for (int i = 0; i < projectileVolleys.Length; i++)
            {
                int order = ordered == null ? -1 : System.Array.FindIndex(ordered, m => m.id == profile.windows[i].projectileReleaseId);
                releaseOrder[i] = order;
                projectileVolleys[i] = new ProjectileParryVolley(this, requestId, parryTarget,
                    order >= 0 ? ordered[order] : null, cast.CastPointNormalized);
            }
        }
        offerEnded = false;
        offerBrain = ctx.AnimBrain;
        int offerRequest = requestId, offerLife = life;
        var offerTarget = parryTarget;
        offerPlaybackHandler = signal => OnOfferPlayback(signal, offerRequest, offerLife, offerTarget);
        if (offerBrain != null) offerBrain.PlaybackEvent += offerPlaybackHandler;
        if (!SkillTargetHandle.IsAssigned(parryTarget)) LastResult = "Parry offer has no locked target";
        previousRoot = ctx.transform.position;
        observedChargeSpeed = 0f;
        // CastStarted is raised after playback accepts the request, before its first advance.
        // Holding at the initial pose delays the actual attack, including payload and hitboxes,
        // while its command/telegraph window remains open. This also applies without a defender.
        if (profile.windupSeconds > 0f && ctx.AnimDriver != null &&
            ctx.AnimDriver.TryAcquirePreCastHold(requestId, 0f, 0.005f, out windupHold))
        {
            windupRemaining = profile.windupSeconds;
            windupStartFrame = Time.frameCount;
        }
        RefreshParryOffer();
    }
    public void Bind(SkillHitboxSequenceRuntime runtime, SkillCastContext cast)
    {
        if (!isActiveAndEnabled || profile == null || cast.SkillDef != skill || cast.CasterContext != ctx ||
            cast.RequestId != requestId || ctx.LifeGeneration != life) return;
        if (suppressExecution) { runtime.StopExecution(requestId); return; }
        execution = runtime;
        foreach (int window in suppressedWindows) runtime.SuppressSteps(requestId, life, profile.Steps(window));
        requestId = cast.RequestId;
        life = ctx.LifeGeneration;
        previousRoot = ctx.transform.position;
    }
    public InterruptionCommandResult RequestParry(PlayerContext player)
    {
        var eligibility = EvaluateParryReadiness(player, out var selected, out _, out _, out string reason);
        if (eligibility != InterruptionCommandResult.Success) return Result(eligibility, reason);
        if (IsCooperative) return RequestCooperativeParry(player);
        if (UsesCustomPosition) return RequestCustomPosition(player, selected);
        if (!TryGetApproachDuration(out float duration))
            return Result(InterruptionCommandResult.SkillRejected, "Rush travel time is no longer available");
        Vector3 guardPosition = default, destination = default;
        Quaternion guardRotation = Quaternion.identity;
        CharacterPlacementFootprint footprint = default;
        if (duration > 0f && !TryPlanApproach(player, selected, out guardPosition, out guardRotation, out destination, out footprint))
            return Result(InterruptionCommandResult.TeleportFailed, "No safe timed approach");
        // Readiness never mutates recovery. Release its animation, recoil and reservation only
        // after the next window has a valid defender and approach, before binding the new guard.
        if (defender != null && defender.CanYieldRecoveryFor(player, this))
        {
            int previousRequest = requestId, previousLife = life, nextWindow = WindowIndex;
            defender.Cancel();
            if (requestId != previousRequest || life != previousLife || WindowIndex != nextWindow ||
                !HasParryOfferFor(player, requestId, life))
                return Result(InterruptionCommandResult.TargetWindowClosed, "Parry offer changed during recovery handoff");
        }
        protectedPlayer = player;
        previousPlayerRoot = player.transform.position;
        player.GetComponentsInChildren(true, playerColliders);
        defender = selected;
        acceptedWindow = WindowIndex;
        acceptedWindowEnd = CurrentWindowEnd;
        ally = selected.ActorContext as AllyContext; // Legacy/debug binding; selection is controller-owned.
        bool began = selected.ActorContext == player
            ? selected.TryBeginSelf(player, this, requestId) : selected.TryBegin(player, this, requestId);
        if (!began)
        {
            ally = null; defender = null; acceptedWindow = -1;
            return Result(InterruptionCommandResult.NoAvailableAlly, "Ally unavailable or unsafe placement");
        }
        previousRoot = ctx.transform.position;
        if (AcceptedProjectileVolley != null)
        {
            AcceptedProjectileVolley.Accept(selected);
            consumedWindows.Add(acceptedWindow);
        }
        if (duration > 0f && !StartApproach(duration, guardPosition, guardRotation, destination, footprint))
        {
            selected.CancelFor(this, requestId);
            return Result(InterruptionCommandResult.SkillRejected, "Approach playback unavailable");
        }
        if (skill.UsesTargetRush) ctx.AnimDriver?.CancelTargetRushHitPreblend(requestId);
        // Direct callers use the same accepted-command handoff as Player input.
        player.MeleeController?.InterruptMelee();
        if (selected.ActorContext != player)
        {
            Vector3 facing = ctx.transform.position - player.transform.position;
            facing.y = 0f;
            if (facing.sqrMagnitude > .0001f)
                player.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
            player.AnimDriver?.TryPlayCommanParry();
        }
        return Result(InterruptionCommandResult.Success, selected.ActorContext == player ? "Player guard requested" : "Guard requested");
    }

    // Presentation uses the same dry-run rules as input, without reserving or moving Aires.
    public bool CanRequestParry(PlayerContext player) =>
        player != null && player.interruptionCommand != null &&
        player.interruptionCommand.TrySelectDefensiveParryDefender(this, out _);

    public bool CanAcceptCommand(PlayerContext player) =>
        EvaluateParryCommand(player, out _) == InterruptionCommandResult.Success;

    public string DescribeParryCommand(PlayerContext player)
    {
        var result = EvaluateParryCommand(player, out string reason);
        float time = -1f;
        if (ctx != null && ctx.AnimBrain != null) ctx.AnimBrain.TryGetActiveSkillNormalizedTime(requestId, out time);
        string current = "none";
        if (ctx != null && ctx.SkillManager != null && ctx.SkillManager.TryGetActiveCast(out var cast))
            current = $"{cast.SkillDef?.SkillDefinitionDisplayName} request={cast.RequestId}";
        return $"attack={GetInstanceID()} request={requestId} skill='{skill?.SkillDefinitionDisplayName}' " +
            $"currentCast='{current}' profileConfigured={profile != null && profile.IsConfigured} " +
            $"mode={profile?.mode} ownsCast={OwnsCurrentSkill} window={WindowIndex} open={WindowOpen} timeN={time:F3} " +
            $"target={parryTarget?.OriginalInstanceId} targetLife={parryTarget?.OriginalLifeGeneration} result={result} reason='{reason}' " +
            $"incoming={TryGetIncomingThreat(player, out _, false)}";
    }

    internal void TraceParry(string message)
    {
        if (protectedPlayer != null && protectedPlayer.interruptionCommand != null && protectedPlayer.interruptionCommand.logDefensiveParry)
            protectedPlayer.interruptionCommand.LogDefensiveParry(
                $"attack={GetInstanceID()} caster='{ctx?.name}' request={requestId} window={acceptedWindow} " +
                $"skill='{skill?.SkillDefinitionDisplayName}' defender='{defender?.ActorContext?.name}' {message}");
    }

    public bool TryGetIncomingThreat(PlayerContext player, out float contactSeconds, bool requireReady = true)
    {
        contactSeconds = float.PositiveInfinity;
        if (!HasParryOfferFor(player, requestId, life) || !WindowOpen) return false;
        if (requireReady)
            return EvaluateParryReadiness(player, out _, out _, out contactSeconds, out _) == InterruptionCommandResult.Success;
        if (ProjectileVolley != null)
        {
            contactSeconds = ProjectileVolley.EstimateArrivalSeconds(player.transform.position);
            return true;
        }
        if (UsesCustomPosition || profile.mode != DefensiveParryMode.Contact)
        {
            float scale = ctx.UsesWorldSlow ? TimeSlowManager.Instance.WorldTimeScale : 1f;
            if (!TryGetApproachDuration(out float duration)) return false;
            contactSeconds = scale > 0f ? duration / scale : float.PositiveInfinity;
            return true;
        }
        return TryPredictContactThreat(player, out contactSeconds);
    }

    bool TryPredictContactThreat(PlayerContext player, out float contactSeconds)
    {
        contactSeconds = float.PositiveInfinity;
        Vector3 forward = ctx.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return false;
        forward.Normalize();
        Collider body = player.cc != null && player.cc.enabled ? player.cc : player.ColliderRefs?.CharacterPositionCollider;
        bool hasBody = body != null && body.enabled;
        float speed = observedChargeSpeed > 0.1f ? observedChargeSpeed : profile.estimatedChargeSpeed;
        bool Predict(Bounds? activeBounds, out float seconds) => DefensiveParryGeometry.TryPredictThreat(ctx.transform.position, forward,
            hasBody ? body.bounds.center : player.transform.position,
            profile.threatHalfWidth, profile.threatForwardReach, speed, activeBounds,
            hasBody ? body.bounds.extents : Vector3.zero, out seconds);
        bool hasBoundStep = false;
        for (int i = 0; execution != null && i < execution.ActiveStepCount; i++)
        {
            int index = execution.ActiveIndexAt(i);
            if (!profile.AllowsStep(WindowIndex, index) || !execution.TryGetStepBounds(index, out var bounds)) continue;
            hasBoundStep = true;
            if (Predict(bounds, out float seconds)) contactSeconds = Mathf.Min(contactSeconds, seconds);
        }
        return hasBoundStep ? float.IsFinite(contactSeconds) : Predict(null, out contactSeconds);
    }

    InterruptionCommandResult EvaluateParryCommand(PlayerContext player, out string reason)
    {
        reason = "No live Parry offer for this Player's locked target life";
        if (!HasParryOfferFor(player, requestId, life)) return InterruptionCommandResult.NoValidTarget;
        reason = "Charge window closed";
        if (!WindowOpen || ctx.LifeGeneration != life)
            return InterruptionCommandResult.TargetWindowClosed;
        // Window data is the sole range authority. Legacy profiles with no windows
        // retain unlimited range; neither component nor Skill commandRange is read.
        if (profile.HasMultipleWindowData)
        {
            var window = profile.windows[WindowIndex];
            Vector3 separation = ctx.transform.position - player.transform.position;
            separation.y = 0f;
            if (!window.CommandDistanceIsValid || (window.maxCommandDistance > 0f &&
                separation.sqrMagnitude > window.maxCommandDistance * window.maxCommandDistance))
            { reason = "Outside Parry window command distance"; return InterruptionCommandResult.NoValidTarget; }
        }
        if (defender != null && defender.IsExecuting && !defender.CanYieldRecoveryFor(player, this))
        { reason = "Defender already parrying this attack"; return InterruptionCommandResult.SkillRejected; }
        if (IsCooperative && !TryCaptureCooperativeDamage(out _, previewOnly: true))
        { reason = "Waiting for bound hitbox damage snapshot"; return InterruptionCommandResult.SkillRejected; }
        reason = "Actor unavailable";
        if (player == null || !player.isActiveAndEnabled || player.HealthSystem == null || !player.HealthSystem.IsAlive ||
            (player.stateHub != null && player.stateHub.LifeSM.CurrentId != LifeStateId.Alive) ||
            ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive)
            return InterruptionCommandResult.NoValidTarget;
        reason = "Player action admission rejected Parry";
        if (player.stateHub == null || !player.stateHub.GetAdmission(CharacterAction.Parry).Allowed)
            return InterruptionCommandResult.SkillRejected;
        reason = "Player interruption already executing";
        if (player.interruptionController != null && player.interruptionController.IsExecuting)
            return InterruptionCommandResult.SkillRejected;
        reason = "Player contacted before guard";
        if (HasPassedTarget(player)) return InterruptionCommandResult.TargetWindowClosed;
        if (player.DefensiveParry != null && player.DefensiveParry.IsExecuting &&
            !player.DefensiveParry.CanYieldRecoveryFor(player, this))
        { reason = "Player already parrying"; return InterruptionCommandResult.SkillRejected; }
        Vector3 delta = ctx.transform.position - player.transform.position;
        reason = "Different floor";
        if (Mathf.Abs(delta.y) > 1f) return InterruptionCommandResult.NoValidTarget;
        reason = "Player outside incoming contact lane";
        if (profile.mode == DefensiveParryMode.Contact && !UsesCustomPosition && !TryPredictContactThreat(player, out _))
            return InterruptionCommandResult.NoValidTarget;
        reason = "Obstructed";
        if (Physics.Linecast(player.transform.position + Vector3.up, ctx.transform.position + Vector3.up,
            worldLayers, QueryTriggerInteraction.Ignore)) return InterruptionCommandResult.TeleportFailed;
        if (player.interruptionCommand == null)
        { reason = "Player Parry command controller missing"; return InterruptionCommandResult.SkillRejected; }
        if (!player.interruptionCommand.isActiveAndEnabled || !player.interruptionCommand.defensiveParryEnabled)
        { reason = "Player Parry command disabled"; return InterruptionCommandResult.SkillRejected; }
        if (!GameplayCameraDirector.GameplayInputEnabled)
        { reason = "Gameplay input locked"; return InterruptionCommandResult.SkillRejected; }
        reason = "Ready";
        return InterruptionCommandResult.Success;
    }
    InterruptionCommandResult Result(InterruptionCommandResult result, string message)
    { LastResult = message; return result; }

    int DamageWindow => profile != null && profile.HasMultipleWindowData ? WindowIndex : 0;
    bool HasPassedTarget(CharacteContext target) => HasPassedWindow(target, DamageWindow);
    bool HasPassedWindow(CharacteContext target, int window) => target != null &&
        passedTargets.TryGetValue((target, window), out int generation) && generation == target.LifeGeneration;

    // Called only after this execution actually applies damage. Never listens to unrelated damage.
    public void NotifyDamageApplied(SkillHitboxSequenceRuntime runtime, int id, int casterLife, CharacteContext target, int stepIndex = -1)
    {
        if (runtime == null || runtime != execution || id != requestId || ctx == null ||
            casterLife != life || ctx.LifeGeneration != life || resolved || target == null) return;
        int window = profile != null ? profile.FindStepWindow(stepIndex >= 0 ? stepIndex : runtime.ActiveStepIndex) : 0;
        if (window < 0) return;
        passedTargets[(target, window)] = target.LifeGeneration;
        if (target == protectedPlayer && window == acceptedWindow) RejectLateGuard();
    }

    void RejectLateGuard()
    {
        TraceParry("Missed: Player contacted before guard; " + LastProbe);
        if (protectedPlayer != null) passedTargets[(protectedPlayer, DamageWindow)] = protectedPlayer.LifeGeneration;
        LastResult = "Missed: Player contacted before guard";
        // Release only the defender. The enemy's cast, remaining hitboxes and paid costs continue.
        defender?.CancelFor(this, requestId);
    }

    float PlayerContactFraction(SkillHitboxSequenceRuntime runtime, Vector3 previous, Bounds hitbox,
        Vector3 forward, out float playerFront)
    {
        float earliest = float.PositiveInfinity;
        playerFront = float.NegativeInfinity;
        if (protectedPlayer == null) return earliest;
        Vector3 movement = protectedPlayer.transform.position - previousPlayerRoot;
        foreach (var collider in playerColliders)
        {
            if (!runtime.CanDamageCollider(collider) ||
                DamageableResolver.ResolveFrom(collider) != protectedPlayer.HealthSystem) continue;
            Bounds target = collider.bounds;
            if (DefensiveParryGeometry.TrySweepBounds(previous, hitbox.center, hitbox.extents,
                target.center - movement, target, out float fraction) && fraction <= earliest)
            {
                float front = Vector3.Dot(target.center - movement, forward) +
                    Mathf.Abs(forward.x) * target.extents.x + Mathf.Abs(forward.z) * target.extents.z;
                playerFront = fraction < earliest ? front : Mathf.Max(playerFront, front);
                earliest = fraction;
            }
        }
        return earliest;
    }

    public Vector3 ConstrainContactRootMotion(Vector3 position, Vector3 delta)
    {
        if (profile == null || profile.mode != DefensiveParryMode.Contact || !WindowOpen ||
            acceptedWindow != WindowIndex || defender == null || !defender.IsReadyFor(this, requestId) ||
            HasPassedTarget(protectedPlayer) || Vector3.Dot(ctx.transform.forward, defender.transform.forward) > -.25f)
            return delta;
        return DefensiveParryGeometry.ConstrainMotionAtGuard(position, delta, defender.GuardCenter,
            defender.transform.forward, defender.guardHalfWidth, defender.guardHalfDepth);
    }

    public bool TryIntercept(SkillHitboxSequenceRuntime runtime)
    {
        for (int i = 0; runtime != null && i < runtime.ActiveStepCount; i++)
            if (TryInterceptStep(runtime, runtime.ActiveIndexAt(i), false)) return true;
        return false;
    }

    internal bool TryInterceptStep(SkillHitboxSequenceRuntime runtime, int stepIndex, bool openingStep)
    {
        if (projectileVolleys != null || !isActiveAndEnabled || resolved || runtime != execution || ctx == null || !WindowOpen ||
            ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive ||
            ctx.LifeGeneration != life || !profile.AllowsStep(WindowIndex, stepIndex) ||
            acceptedWindow != WindowIndex || defender == null ||
            !defender.IsReadyFor(this, requestId)) return false;
        if (!runtime.TryGetStepBounds(stepIndex, out Bounds bounds)) return false;
        var guard = defender;
        if (HasPassedTarget(guard.ProtectedPlayer)) { RejectLateGuard(); return false; }
        Vector3 forward = guard.transform.forward;
        if (Vector3.Dot(previousRoot - guard.ActorContext.transform.position, forward) < 0f) return false;
        if (Vector3.Dot(ctx.transform.forward, forward) > -0.25f) return false;
        Vector3 previous = bounds.center + previousRoot - ctx.transform.position;
        LastProbe = $"step={stepIndex} previous={previous:F2} current={bounds.center:F2} extents={bounds.extents:F2} guard={guard.GuardCenter:F2} forward={forward:F2}";
        if (!DefensiveParryGeometry.TrySweepGuard(previous, bounds.center, bounds.extents,
            guard.GuardCenter, forward, guard.guardHalfWidth, guard.guardHalfHeight, guard.guardHalfDepth,
            out float guardFraction)) return false;
        float playerFraction = PlayerContactFraction(runtime, previous, bounds, forward, out float playerFront);
        float guardLead = Vector3.Dot(guard.GuardCenter, forward) + guard.guardHalfDepth - playerFront;
        LastProbe += $" guardT={guardFraction:F3} playerT={playerFraction:F3} guardLead={guardLead:F3}";
        // At point-blank range the player's own hurtbox can extend past the raised guard.
        // If the hitbox opens on both, neither was hit before that self guard.
        bool simultaneousSelfContact = openingStep && guard.IsSelfGuard && guardFraction == 0f && playerFraction == 0f;
        if (!simultaneousSelfContact && !DefensiveParryGeometry.GuardContactWins(guardFraction, playerFraction, guardLead))
        {
            RejectLateGuard();
            return false;
        }
        CompleteParry(guard);
        return true;
    }

    void SuppressAcceptedWindow()
    {
        suppressedWindows.Add(acceptedWindow);
        consumedWindows.Add(acceptedWindow);
        execution?.SuppressSteps(requestId, life, profile.Steps(acceptedWindow));
    }

    void CompleteParry(DefensiveParryController guard)
    {
        bool continues = ContinueAfterParry;
        consumedWindows.Add(acceptedWindow);
        if (continues)
        {
            SuppressAcceptedWindow();
            ctx.AnimDriver?.TryEndSkillApproach(requestId);
            ResumeRushAfterParry();
        }
        else
        {
            resolved = true;
            execution?.StopExecution(requestId);
            StopOwnedSkill();
        }
        ApplyImpact(guard, !continues);
    }

    void ApplyImpact(DefensiveParryController guard, bool knockback)
    {
        var kb = KnockbackData.FromOrigin(guard.ActorContext.transform.position, ctx.transform.position,
            knockbackDistance, knockbackSeconds, ImpactReactionKind.MiniStun, true, null);
        bool pushed = knockback && ctx.KnockbackMotor != null && ctx.KnockbackMotor.ApplyKnockback(kb, forceReplace: true);
        guard.ConfirmImpact(this, requestId);
        SuccessCount++;
        LastResult = !knockback ? "Parried: combo continues" : pushed ? "Parried: Rector knocked back" : "Parried: knockback rejected";
        TraceParry("Impact confirmed; " + LastResult);
    }
    void LateUpdate()
    {
        if (ctx == null) return;
        RefreshParryOffer();
        if (IsTimedApproach) TickApproach();
        if (Time.deltaTime > 0f)
        {
            Vector3 movement = ctx.transform.position - previousRoot;
            movement.y = 0f;
            observedChargeSpeed = Mathf.Max(0f, Vector3.Dot(movement, ctx.transform.forward) / Time.deltaTime);
        }
        if (execution != null) TryIntercept(execution);
        TryInterceptRushBody();
        previousRoot = ctx.transform.position;
        if (protectedPlayer != null) previousPlayerRoot = protectedPlayer.transform.position;
    }
    public bool Matches(int request) => isActiveAndEnabled && !resolved && OwnsCurrentSkill &&
        request == requestId && ctx != null && ctx.LifeGeneration == life && ctx.HealthSystem != null && ctx.HealthSystem.IsAlive &&
        (acceptedWindow < 0 || IsTimedApproach || acceptedWindow == WindowIndex);
    internal void RecordProjectileImpact(int incomingRequest)
    {
        SuccessCount++;
        if (incomingRequest == requestId) LastResult = "Parried: projectile dispersed";
    }

    public void ResetExecution()
    {
        bool hadVolleys = projectileVolleys != null;
        EndParryOffer();
        projectileVolleys = null;
        if (offerBrain != null) offerBrain.PlaybackEvent -= offerPlaybackHandler;
        offerBrain = null;
        offerPlaybackHandler = null;
        CooperativeSession?.Cancel();
        CooperativeSession = null;
        TraceParry("Execution reset/ended");
        ReleaseWindup();
        if (IsTimedApproach) { ReleaseApproach(); StopOwnedSkill(); }
        CancelCustomGuards();
        if (ctx != null && ctx.LifeGeneration == life)
        {
            execution?.StopExecution(requestId);
            ctx.AnimDriver?.CancelSkillCastRequest(requestId);
        }
        resolved = true;
        execution = null;
        if (!hadVolleys) defender?.CancelFor(this, requestId);
        ally = null; defender = null;
        requestId = 0;
        acceptedWindow = -1;
        profile = null;
        suppressExecution = false;
        passedTargets.Clear();
        parryTarget = SkillTargetHandle.None;
        consumedWindows.Clear(); suppressedWindows.Clear();
        playerColliders.Clear();
        protectedPlayer = null;
    }
    public void ReleaseDefender(DefensiveParryController released, int id)
    {
        if (requestId == id && customPlayerGuard == released) customPlayerGuard = null;
        if (requestId == id && defender == released)
        {
            if (IsTimedApproach) CancelApproachPlayback();
            ally = null; defender = null; acceptedWindow = -1;
        }
    }
    void OnDisable()
    {
        ResetExecution();
        if (subscribedManager != null)
        {
            subscribedManager.CastStarted -= OnCastStarted;
            subscribedManager.CastCancelled -= OnOfferCastCancelled;
            subscribedManager.ProjectileReleased -= OnProjectileReleased;
        }
        subscribedManager = null;
    }
}
