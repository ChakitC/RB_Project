using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed partial class InterruptionCommandController : MonoBehaviour
{
    readonly struct AllyCandidate
    {
        public readonly AllyInterruptionController Controller;
        public readonly FieldAllyMember Member;
        public readonly TargetedSkillPlacementResult Placement;

        public AllyCandidate(
            AllyInterruptionController controller,
            FieldAllyMember member,
            TargetedSkillPlacementResult placement)
        {
            Controller = controller;
            Member = member;
            Placement = placement;
        }

        public bool IsValid => Controller != null && Member != null && Placement.IsValid;
    }

    [Header("Refs")]
    [SerializeField] private PlayerContext playerContext;
    [SerializeField] private PlayerInterruptionController playerInterruptionController;

    [Header("Player Interrupt")]
    [SerializeField, Min(0.5f)] private float playerInterruptRange = 4f;

    [Header("No-Warp")]
    [SerializeField, Min(0f)] private float noWarpStartDistance = 0.5f;
    [SerializeField, Min(0f)] private float noWarpTargetDistance = 1.5f;

    [Header("Hold Tuning")]
    [SerializeField, Range(0f, 1f)] private float holdSpeedMultiplier = 0.1f;
    [SerializeField, Range(0f, 0.5f)] private float holdSafetyMargin = 0.08f;

    [Header("Debug")]
    [SerializeField] private bool logInterruptionFlow;

    int _attemptCounter;
    [UnityEngine.Serialization.FormerlySerializedAs("defensiveBlockEnabled")]
    [Header("Defensive Parry")]
    public bool defensiveParryEnabled;
    [UnityEngine.Serialization.FormerlySerializedAs("allyBlockMinimumDistance")]
    [Tooltip("Normal Ally Parry is unavailable at or inside this planar gap between the Player and attacker body colliders and falls back to the Player. Cooperative Parry is exempt. Zero disables the distance restriction.")]
    [SerializeField, Min(0f)] private float allyParryMinimumDistance = 1.5f;

    bool IsTooCloseForAllyParry(DefensiveParryAttack attack)
    {
        if (playerContext == null || attack == null || attack.IsCooperative || allyParryMinimumDistance <= 0f) return false;
        return GetParryBodyGap(playerContext, attack.CasterContext) <= allyParryMinimumDistance;
    }

    internal static float GetParryBodyGap(CharacteContext player, CharacteContext attacker)
    {
        if (player == null || attacker == null) return float.PositiveInfinity;
        Collider playerBody = player.cc != null && player.cc.enabled ? player.cc : player.ColliderRefs?.CharacterPositionCollider;
        Collider attackerBody = attacker.cc != null && attacker.cc.enabled ? attacker.cc : attacker.ColliderRefs?.CharacterPositionCollider;
        Vector3 playerCenter = playerBody != null && playerBody.enabled ? playerBody.bounds.center : player.transform.position;
        Vector3 attackerCenter = attackerBody != null && attackerBody.enabled ? attackerBody.bounds.center : attacker.transform.position;
        Vector3 delta = attackerCenter - playerCenter;
        delta.y = 0f;
        if (delta.sqrMagnitude < .000001f) return 0f;
        Vector3 direction = delta.normalized;
        return Mathf.Max(0f, delta.magnitude - ParryBodyExtent(player, playerBody, direction) -
            ParryBodyExtent(attacker, attackerBody, direction));
    }

    static float ParryBodyExtent(CharacteContext actor, Collider body, Vector3 direction)
    {
        if (body == null || !body.enabled || !CharacterPlacementFootprintUtility.TryGetColliderFootprint(
            body, actor.transform, out var shape, out _)) return 0f;
        // Use authored dimensions: CharacterController.ClosestPoint uses a shrunken query shape.
        if (shape.Shape == CharacterPlacementShape.Circle)
            return shape.Radius + Mathf.Abs(Vector3.Dot(actor.transform.rotation * shape.Axis, direction)) *
                Mathf.Max(0f, shape.Height * .5f - shape.Radius);
        Quaternion rotation = actor.transform.rotation * shape.Rotation;
        return Mathf.Abs(Vector3.Dot(rotation * Vector3.right, direction)) * shape.HalfExtents.x +
            Mathf.Abs(Vector3.Dot(rotation * Vector3.up, direction)) * shape.HalfExtents.y +
            Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, direction)) * shape.HalfExtents.z;
    }

    // Shared by the command and ready cue. No camera, aim target, overlap query or reservation.
    public bool TrySelectDefensiveParryAttack(out DefensiveParryAttack selected)
        => TrySelectDefensiveParryThreat(out selected, true);

    public bool TrySelectDefensiveParryThreat(out DefensiveParryAttack selected, bool requireReady = false)
    {
        selected = null;
        if (!defensiveParryEnabled || playerContext == null) return false;
        float bestTime = float.PositiveInfinity, bestDistance = float.PositiveInfinity;
        int bestId = int.MaxValue;
        var contexts = CharacterContextRegistry.ActiveContexts;
        for (int i = 0; i < contexts.Count; i++)
        {
            var actor = contexts[i];
            if (actor == null || !actor.isActiveAndEnabled || actor.TargetIdentity != AITargetIdentity.Enemy) continue;
            var attack = actor.DefensiveParryAttack;
            if (attack == null || !attack.TryGetIncomingThreat(playerContext, out float time, requireReady)) continue;
            Vector3 delta = actor.transform.position - playerContext.transform.position;
            delta.y = 0f;
            float distance = delta.sqrMagnitude;
            int id = actor.GetInstanceID();
            if (!DefensiveParryGeometry.PreferThreat(time, distance, id, bestTime, bestDistance, bestId) ||
                (requireReady && !TrySelectDefensiveParryDefender(attack, out _))) continue;
            selected = attack; bestTime = time; bestDistance = distance; bestId = id;
        }
        return selected != null;
    }

    public bool TrySelectDefensiveParryDefender(DefensiveParryAttack attack, out DefensiveParryController selected)
    {
        selected = null;
        if (!defensiveParryEnabled || playerContext == null || attack == null || !attack.CanAcceptCommand(playerContext)) return false;
        if (attack.IsCooperative) return TrySelectCooperativeAlly(attack, out selected);
        if (TrySelectDefensiveParryAlly(attack, out var companion)) selected = companion.DefensiveParry;
        else if (playerContext.DefensiveParry != null && playerContext.DefensiveParry.CanBeginSelf(playerContext, attack) &&
            attack.CanApproachGuard(playerContext, playerContext.DefensiveParry))
            selected = playerContext.DefensiveParry;
        return selected != null;
    }

    public bool TrySelectDefensiveParryAlly(DefensiveParryAttack attack, out AllyContext selected)
    {
        selected = null;
        if (IsTooCloseForAllyParry(attack)) return false;
        if (!defensiveParryEnabled || playerContext == null || playerContext.fieldAllyManager == null ||
            attack == null || !attack.CanAcceptCommand(playerContext)) return false;
        int bestRole = int.MaxValue;
        foreach (var member in playerContext.fieldAllyManager.RegisteredMembers)
        {
            if (member == null || member.ActorRole == ChainActorRole.Player || member.IsBusy || member.IsReserved ||
                member.IsInKnockback || !(member.ActorContext is AllyContext actor) ||
                !actor.isActiveAndEnabled || actor.DefensiveParry == null ||
                !actor.DefensiveParry.CanBegin(playerContext, attack) ||
                !attack.CanApproachGuard(playerContext, actor.DefensiveParry)) continue;
            int role = (int)member.ActorRole;
            if (role >= bestRole) continue;
            selected = actor;
            bestRole = role;
        }
        return selected != null;
    }

    public event Action<InterruptionCommandExecution> CommandStarted;
    public event Action<InterruptionCommandResult> CommandFinished;

    void Awake()
    {
        if (playerContext == null)
            playerContext = CharacterContextModuleLookup.ResolveContext(this) as PlayerContext;
        playerContext?.ResolveReferences();
        if (playerInterruptionController == null && playerContext != null)
            playerInterruptionController = playerContext.interruptionController;
        if (playerInterruptionController == null)
            TryGetComponent(out playerInterruptionController);
        if (playerInterruptionController == null)
            playerInterruptionController = GetComponentInParent<PlayerInterruptionController>();
        if (playerInterruptionController == null)
            playerInterruptionController = GetComponentInChildren<PlayerInterruptionController>();
    }

    public InterruptionCommandResult TryExecuteInterruptionCommand()
    {
        if (parryCommandActive || playerContext == null || playerContext.stateHub == null)
            return InterruptionCommandResult.SkillRejected;
        parryAdmission = playerContext.stateHub.GetAdmission(CharacterAction.Parry);
        if (!parryAdmission.Allowed) return InterruptionCommandResult.SkillRejected;
        parryCommandActive = true;
        parryCommandAccepted = false;
        try { return ExecuteInterruptionCommand(); }
        finally { parryCommandActive = false; }
    }

    bool parryCommandActive, parryCommandAccepted;
    ActionAdmissionResult parryAdmission;
    internal void AcceptParryCommand()
    {
        if (!parryCommandActive || parryCommandAccepted) return;
        parryCommandAccepted = true;
        playerContext.stateHub.ApplyAcceptedAction(parryAdmission);
    }

    InterruptionCommandResult ExecuteInterruptionCommand()
    {
        if (ActiveCooperativeParry != null)
        {
            return ActiveCooperativeParry.Press() ? InterruptionCommandResult.Success : InterruptionCommandResult.SkillRejected;
        }
        int attemptId = ++_attemptCounter;
        LogDefensiveParryAttempt(attemptId);

        if (playerContext == null)
            return Finish(attemptId, InterruptionCommandResult.MissingConfiguration, "player context is missing");

        if (playerInterruptionController != null && playerInterruptionController.IsExecuting)
            return Finish(attemptId, InterruptionCommandResult.SkillRejected, "player interruption already executing");

        if (TrySelectDefensiveParryAttack(out var incoming))
            return Finish(attemptId, incoming.RequestParry(playerContext), incoming.LastResult);

        if (playerContext.Targeting == null)
            return Finish(attemptId, InterruptionCommandResult.NoValidTarget, "no incoming defensive attack");

        LogCommand(attemptId, "no ready defensive threat; checking legacy committed target");

        if (playerContext.Targeting.TryGetTarget(out CharacteContext defensiveTarget))
        {
            defensiveTarget.ResolveReferences();
            var defensive = defensiveTarget.DefensiveParryAttack;
            if (defensive != null && defensive.OwnsCurrentSkill)
                return Finish(attemptId, InterruptionCommandResult.NoValidTarget, "no ready defensive receiver; legacy interruption is not used for this cast");
        }

        if (!TryFindTarget(out var targetCtx, out bool windowExistButClosed, out string targetDiagnostics))
        {
            return Finish(attemptId, windowExistButClosed
                ? InterruptionCommandResult.TargetWindowClosed
                : InterruptionCommandResult.NoValidTarget,
                targetDiagnostics);
        }

        Transform targetAnchor = targetCtx.Anchor != null
            ? targetCtx.Anchor
            : ResolveTargetAnchor(targetCtx.Transform);
        LogCommand(attemptId,
            $"target selected name='{ResolveName(targetCtx.Transform)}' requestId={targetCtx.Parry.ActiveRequestId}; {targetDiagnostics}");

        bool playerReady = playerInterruptionController != null && playerInterruptionController.IsReadyForInterruption();
        float playerDist = playerReady ? XZDistance(playerContext.transform, targetAnchor) : float.MaxValue;
        bool playerClose = playerReady && playerDist <= playerInterruptRange;

        LogCommand(attemptId,
            $"playerReady={playerReady} playerDist={playerDist:0.##} playerClose={playerClose} playerInterruptRange={playerInterruptRange}");

        if (playerClose)
        {
            if (playerInterruptionController.TryResolvePlacement(targetAnchor, targetCtx.Transform, noWarpStartDistance, noWarpTargetDistance, out var playerPlacement))
                return ExecutePlayer(attemptId, targetCtx, targetAnchor, playerPlacement);

            LogCommand(attemptId, "player close but placement failed; falling back to ally");
            if (TrySelectAlly(targetAnchor, targetCtx.Transform, out AllyCandidate allyFallback, out _, out string allyFallbackDiag)
                && TryExecuteAlly(attemptId, targetCtx, allyFallback, out var allyResult, allyFallbackDiag))
                return allyResult;

            return Finish(attemptId, InterruptionCommandResult.TeleportFailed,
                "player placement failed and no ally available");
        }

        if (TrySelectAlly(targetAnchor, targetCtx.Transform, out AllyCandidate allyCandidate, out bool placementFailed, out string allyDiagnostics)
            && TryExecuteAlly(attemptId, targetCtx, allyCandidate, out var allyExecResult, allyDiagnostics))
            return allyExecResult;

        if (!playerReady)
            return Finish(attemptId,
                placementFailed ? InterruptionCommandResult.TeleportFailed : InterruptionCommandResult.NoAvailableInterrupter,
                $"no ally available and player not ready; {allyDiagnostics}");

        LogCommand(attemptId, "no ally available; attempting player warp");
        if (playerInterruptionController.TryResolvePlacement(targetAnchor, targetCtx.Transform, noWarpStartDistance, noWarpTargetDistance, out var warpPlacement))
            return ExecutePlayer(attemptId, targetCtx, targetAnchor, warpPlacement);

        return Finish(attemptId, InterruptionCommandResult.TeleportFailed,
            "player warp placement failed");
    }

    InterruptionCommandResult ExecutePlayer(
        int attemptId,
        InterruptionTargetContext targetCtx,
        Transform targetAnchor,
        TargetedSkillPlacementResult placement)
    {
        if (!targetCtx.IsCurrentLife)
            return Finish(attemptId, InterruptionCommandResult.NoValidTarget,
                "target life changed before player reservation");

        if (!targetCtx.Parry.TryReserveParry(gameObject, holdSpeedMultiplier, holdSafetyMargin, out PreCastParryReservation reservation))
            return Finish(attemptId, InterruptionCommandResult.TargetWindowClosed,
                $"target='{ResolveName(targetCtx.Transform)}' parry reservation was rejected");

        LogCommand(attemptId,
            $"parry reserved requestId={reservation.RequestId} reservationId={reservation.ReservationId}");

        if (!playerInterruptionController.BeginInterruption(targetCtx, reservation, placement))
        {
            if (targetCtx.IsCurrentLife)
                targetCtx.Parry.CancelReservedParry(reservation);
            return Finish(attemptId, InterruptionCommandResult.SkillRejected,
                "player rejected interruption start");
        }

        string playerName = playerContext != null ? playerContext.transform.name : name;
        string targetName = targetCtx.Transform != null ? targetCtx.Transform.name : "<unknown>";
        AcceptParryCommand();
        CommandStarted?.Invoke(new InterruptionCommandExecution
        {
            AllyName = playerName,
            TargetName = targetName,
            ExecutorKind = InterruptionExecutorKind.Player,
            ExecutorName = playerName
        });

        return Finish(attemptId, InterruptionCommandResult.Success,
            $"player='{playerName}' target='{targetName}' requestId={reservation.RequestId} reservationId={reservation.ReservationId}");
    }

    bool TryExecuteAlly(
        int attemptId,
        InterruptionTargetContext targetCtx,
        AllyCandidate allyCandidate,
        out InterruptionCommandResult result,
        string allyDiagnostics)
    {
        result = default;
        AllyInterruptionController allyCtrl = allyCandidate.Controller;
        FieldAllyMember allyMember = allyCandidate.Member;
        TargetedSkillPlacementResult placement = allyCandidate.Placement;

        if (!allyMember.TryReserve(allyCtrl))
        {
            result = Finish(attemptId, InterruptionCommandResult.NoAvailableAlly,
                $"ally='{ResolveName(allyMember.TransformRef)}' reservation was rejected");
            return true;
        }

        if (!targetCtx.IsCurrentLife)
        {
            allyMember.ReleaseReservation(allyCtrl);
            result = Finish(attemptId, InterruptionCommandResult.NoValidTarget,
                "target life changed before ally reservation");
            return true;
        }

        LogCommand(attemptId,
            $"ally selected name='{ResolveName(allyMember.TransformRef)}' mode={placement.Mode} " +
            $"startPosition={placement.StartPosition}; {allyDiagnostics}");

        if (!targetCtx.Parry.TryReserveParry(gameObject, holdSpeedMultiplier, holdSafetyMargin, out PreCastParryReservation reservation))
        {
            allyMember.ReleaseReservation(allyCtrl);
            result = Finish(attemptId, InterruptionCommandResult.TargetWindowClosed,
                $"target='{ResolveName(targetCtx.Transform)}' parry reservation was rejected");
            return true;
        }

        LogCommand(attemptId,
            $"parry reserved requestId={reservation.RequestId} reservationId={reservation.ReservationId}");

        if (!allyCtrl.BeginInterruption(targetCtx, reservation, placement))
        {
            if (targetCtx.IsCurrentLife)
                targetCtx.Parry.CancelReservedParry(reservation);
            allyMember.ReleaseReservation(allyCtrl);
            result = Finish(attemptId, InterruptionCommandResult.SkillRejected,
                $"ally='{ResolveName(allyMember.TransformRef)}' rejected interruption start");
            return true;
        }

        string allyName = allyMember.TransformRef != null ? allyMember.TransformRef.name : allyMember.name;
        string targetName = targetCtx.Transform != null ? targetCtx.Transform.name : "<unknown>";
        AcceptParryCommand();
        CommandStarted?.Invoke(new InterruptionCommandExecution
        {
            AllyName = allyName,
            TargetName = targetName,
            ExecutorKind = InterruptionExecutorKind.Ally,
            ExecutorName = allyName
        });

        result = Finish(attemptId, InterruptionCommandResult.Success,
            $"ally='{ResolveName(allyMember.TransformRef)}' target='{ResolveName(targetCtx.Transform)}' requestId={reservation.RequestId} reservationId={reservation.ReservationId}");
        return true;
    }

    bool TryFindTarget(out InterruptionTargetContext ctx, out bool windowExistButClosed, out string diagnostics)
    {
        ctx = default;
        windowExistButClosed = false;
        diagnostics = null;

        if (!playerContext.Targeting.TryGetTarget(out CharacteContext targetContext))
        {
            diagnostics = "committed target is missing or invalid";
            return false;
        }

        targetContext.ResolveReferences();
        PreCastParryController parry = targetContext.GetComponent<PreCastParryController>();
        if (parry == null)
            parry = targetContext.GetComponentInChildren<PreCastParryController>(true);
        if (parry == null)
            parry = targetContext.GetComponentInParent<PreCastParryController>();

        if (parry == null)
        {
            diagnostics = $"target '{targetContext.name}' has no pre-cast parry controller";
            return false;
        }

        if (!parry.CanParryActiveCast())
        {
            windowExistButClosed = true;
            diagnostics = $"target '{targetContext.name}' has no open interruption window";
            return false;
        }

        if (parry.HasActiveReservation)
        {
            diagnostics = $"target '{targetContext.name}' interruption window is already reserved";
            return false;
        }

        HealthSystem health = targetContext.HealthSystem;
        CharacterKnockbackMotor knockback = targetContext.KnockbackMotor;
        if (health == null || !health.IsAlive || knockback == null)
        {
            diagnostics = $"target '{targetContext.name}' is missing live health or knockback";
            return false;
        }

        ctx = new InterruptionTargetContext
        {
            Context = targetContext,
            LifeHandle = SkillTargetHandle.For(targetContext),
            Transform = targetContext.transform,
            Anchor = ResolveTargetAnchor(targetContext.transform),
            Parry = parry,
            Knockback = knockback,
            Health = health
        };
        diagnostics = $"committed target='{targetContext.name}' life={targetContext.LifeGeneration}";
        return true;
    }

    bool TrySelectAlly(
        Transform targetAnchor,
        Transform targetRoot,
        out AllyCandidate bestCandidate,
        out bool placementFailed,
        out string diagnostics)
    {
        bestCandidate = default;
        placementFailed = false;
        diagnostics = null;

        FieldAllyManager allyManager = playerContext.fieldAllyManager;
        if (allyManager == null)
        {
            diagnostics = "fieldAllyManager is missing";
            return false;
        }

        float bestDist = float.MaxValue;
        bool bestNoWarp = false;
        Vector3 targetPos = targetAnchor != null ? targetAnchor.position : Vector3.zero;
        int registeredCount = 0;
        int missingControllerCount = 0;
        int notReadyCount = 0;
        int noSafePoseCount = 0;
        int candidateCount = 0;
        List<string> safePoseFailureReasons = new List<string>(4);

        foreach (FieldAllyMember member in allyManager.RegisteredMembers)
        {
            if (member == null) continue;
            registeredCount++;

            var ctrl = member.GetComponent<AllyInterruptionController>();
            if (ctrl == null)
            {
                missingControllerCount++;
                continue;
            }

            if (!ctrl.IsReadyForInterruption())
            {
                notReadyCount++;
                continue;
            }

            if (!ctrl.TryResolvePlacement(
                    targetAnchor,
                    targetRoot,
                    noWarpStartDistance,
                    noWarpTargetDistance,
                    out TargetedSkillPlacementResult placement))
            {
                noSafePoseCount++;
                if (safePoseFailureReasons.Count < 4)
                {
                    string reason = string.IsNullOrEmpty(placement.FailureReason)
                        ? "unknown"
                        : placement.FailureReason;
                    safePoseFailureReasons.Add($"{ResolveName(member.TransformRef)}: {reason}");
                }
                continue;
            }

            candidateCount++;
            Transform allyTransform = member.TransformRef;
            float dist = allyTransform != null ? Vector3.Distance(targetPos, allyTransform.position) : float.MaxValue;
            bool candidateNoWarp = !placement.RequiresPositionSnap;

            bool better;
            if (!bestCandidate.IsValid)
                better = true;
            else if (candidateNoWarp != bestNoWarp)
                better = candidateNoWarp;
            else
                better = dist < bestDist;

            if (better)
            {
                bestDist = dist;
                bestNoWarp = candidateNoWarp;
                bestCandidate = new AllyCandidate(ctrl, member, placement);
            }
        }

        diagnostics =
            $"allyScan registered={registeredCount} missingController={missingControllerCount} notReady={notReadyCount} noSafePose={noSafePoseCount} candidates={candidateCount}";
        if (safePoseFailureReasons.Count > 0)
            diagnostics += $"; safePoseFailures=[{string.Join(" | ", safePoseFailureReasons)}]";

        placementFailed = candidateCount == 0 && noSafePoseCount > 0;
        return bestCandidate.IsValid;
    }

    Transform ResolveTargetAnchor(Transform targetTransform)
    {
        return ChainAttackTargetingUtility.TryResolveTargetAnchor(targetTransform, out Transform anchor)
            ? anchor
            : targetTransform;
    }

    static float XZDistance(Transform a, Transform b)
    {
        if (a == null || b == null) return float.MaxValue;
        Vector3 pa = a.position;
        Vector3 pb = b.position;
        pa.y = 0f;
        pb.y = 0f;
        return Vector3.Distance(pa, pb);
    }

    InterruptionCommandResult Finish(int attemptId, InterruptionCommandResult result, string details)
    {
        if (result == InterruptionCommandResult.Success) AcceptParryCommand();
        LogDefensiveParry($"Attempt {attemptId} result={result}; {details}");
        CommandFinished?.Invoke(result);
        bool warning = result == InterruptionCommandResult.MissingConfiguration
            || result == InterruptionCommandResult.NoAvailableAlly
            || result == InterruptionCommandResult.NoAvailableInterrupter
            || result == InterruptionCommandResult.TeleportFailed
            || result == InterruptionCommandResult.SkillRejected;
        LogCommand(attemptId, $"finished result={result}; {details}", warning);
        return result;
    }

    void LogCommand(int attemptId, string message, bool warning = false)
    {
        if (!logInterruptionFlow && !warning)
            return;

        string formatted = $"[PreCast.Command] attemptId={attemptId} {message}";
        if (warning)
            Debug.LogWarning(formatted, this);
        else
            Debug.Log(formatted, this);
    }

    static string ResolveName(Transform target)
    {
        return target != null ? target.name : "<none>";
    }
}
