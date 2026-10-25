using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.GraphDesigner.Runtime.Variables;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Owns one catch-up transition. Never uses movement admission to continue its own playback.</summary>
internal sealed class PartyFormationWarpRuntime
{
    enum Phase { None, WarpOutCast, WarpOutEnd, StartWarpIn, WarpInEnd }
    static int nextRequest = 1;
    AllyContext ctx;
    int generation;
    NavMeshAgent agent;
    CharacterMovementMotor motor;
    FieldAllyMember member;
    CharacterAnimBrain brain;
    CharacterAnimDriver driver;
    CharacterVisibilityController visibility;
    SharedVariable<bool> inCombat;
    FormationFollowState data;
    Vector3 destination;
    Phase phase;
    int requestId, stopToken;
    bool reserved;
    readonly AnimationPlaybackWatchdog watchdog = new();
    readonly CharacterPlaybackAutoHideSchedule autoHide = new();
    TaskStatus result = TaskStatus.Failure;

    public bool IsRunning => phase != Phase.None;
    bool SameLife => ctx != null && ctx.LifeGeneration == generation;
    bool SameModules => SameLife && ctx.NavigationAgent == agent && ctx.MovementMotor == motor &&
        ctx.FieldAllyMember == member && ctx.AnimBrain == brain && ctx.AnimDriver == driver && ctx.Visibility == visibility;
    bool OwnsPlayback => brain != null && brain.IsChainUtilityPlaybackActive && brain.ActiveChainRequestId == requestId;

    internal static bool CanStart(AllyContext owner, SharedVariable<bool> combat)
    {
        if (owner == null || !owner.isActiveAndEnabled || combat == null || combat.Value ||
            (owner.AITargetSensor != null && owner.AITargetSensor.HasLiveTarget) || owner.stateHub == null ||
            !owner.stateHub.IsAlive || owner.stateHub.Isdown || !owner.stateHub.CanMove()) return false;
        return (owner.MovementMotor == null || !owner.MovementMotor.IsAgentTransformSuspended) &&
            (owner.AnimBrain == null || (!owner.AnimBrain.RootMotionActive && !owner.AnimBrain.IsSkillPlaybackActive)) &&
            (owner.SkillManager == null || !owner.SkillManager.TryGetActiveCast(out _)) &&
            (owner.FieldAllyMember == null || (!owner.FieldAllyMember.IsBusy && !owner.FieldAllyMember.IsReserved && !owner.FieldAllyMember.IsInKnockback)) &&
            (owner.InterruptionController == null || !owner.InterruptionController.IsExecuting);
    }

    public TaskStatus Begin(AllyContext owner, PartyFormationController formation,
        SharedVariable<bool> combat, FormationFollowState state)
    {
        End();
        result = TaskStatus.Failure;
        if (state == null || state.RetryRemaining > 0f || !CanStart(owner, combat) || formation == null ||
            owner.CharacterLoad == null || owner.MovementMotor == null || owner.NavigationAgent == null || !owner.NavigationAgent.isActiveAndEnabled)
            return result;
        ctx = owner; generation = owner.LifeGeneration; data = state; inCombat = combat;
        agent = owner.NavigationAgent; motor = owner.MovementMotor; member = owner.FieldAllyMember;
        brain = owner.AnimBrain; driver = owner.AnimDriver; visibility = owner.Visibility;
        if (!formation.TryGetTeleportDestination(owner.CharacterLoad.PartyIndex, agent, out destination))
        { data.Complete(false); return result; }
        if (member != null)
        {
            if (!member.TryReserve(this)) { data.Complete(false); return result; }
            reserved = true;
        }
        if (motor != null) stopToken = motor.AcquireAgentSuspension(agent, position: false, rotation: false);
        result = TaskStatus.Running;
        if (brain != null && driver != null && brain.TryResolveChainUtilityWarpOutAnimationClip(out _, out _))
        {
            brain.ChainCastMomentReached += OnCast;
            brain.ChainPlaybackCompleted += OnCompleted;
            brain.ChainPlaybackInterrupted += OnInterrupted;
            phase = Phase.WarpOutCast;
            requestId = NextRequest();
            if (driver.TryPlayChainUtilityWarpOut(requestId))
            {
                StartWatchdog();
                visibility?.Appear();
                autoHide.Start(requestId);
                return result;
            }
        }
        // No usable utility animation: retain the existing admitted instant catch-up fallback.
        bool moved = MoveToDestination();
        Finish(moved, false, true);
        return result;
    }

    public TaskStatus Tick()
    {
        if (!IsRunning) return result;
        if (!SameModules || !ctx.isActiveAndEnabled || agent == null || !agent.isActiveAndEnabled || Blocked())
        { Finish(false, true, true, "External control or binding changed"); return result; }
        if (GlobalTimeScaleManager.IsCurrentlyPaused) return TaskStatus.Running;
        if (phase == Phase.StartWarpIn)
        {
            requestId = NextRequest();
            phase = Phase.WarpInEnd;
            if (driver == null || brain == null || !brain.TryResolveChainUtilityWarpInAnimationClip(out _, out _) ||
                !driver.TryPlayChainUtilityWarpIn(requestId))
            { Finish(true, false, true); return result; }
            StartWatchdog();
            visibility?.Appear();
        }
        if (!OwnsPlayback) { Finish(false, false, true, "Playback ownership lost"); return result; }
        if (watchdog.HasExpired(brain.AnimationDeltaTime)) { Finish(false, true, true, "Playback timeout"); return result; }
        TickAutoHide();
        return result;
    }

    bool Blocked()
    {
        if (inCombat == null || inCombat.Value || (ctx.AITargetSensor != null && ctx.AITargetSensor.HasLiveTarget) ||
            ctx.stateHub == null || CutsceneDirector.IsCinematicPlaying) return true;
        if (brain != null && brain.IsChainPlaybackActive && !OwnsPlayback) return true;
        CharacterActionFacts f = ctx.stateHub.GetActionFacts();
        if (!f.Initialized || f.Life != LifeStateId.Alive || f.Stunned || f.Knockback || f.Dashing ||
            f.Blocks != ControlBlockFlags.None || f.SkillPlayback || f.Melee || f.FullBodyReload) return true;
        if (ctx.SkillManager != null && ctx.SkillManager.TryGetActiveCast(out _)) return true;
        if (ctx.InterruptionController != null && ctx.InterruptionController.IsExecuting) return true;
        if (member != null && (member.IsInKnockback || !member.OwnsReservation(this) ||
            member.HasActiveSequenceExecution || member.HasDeferredSequenceCleanup)) return true;
        return motor != null && motor.IsAgentTransformSuspended && (brain == null || !OwnsPlayback || !brain.RootMotionActive);
    }

    void StartWatchdog()
    {
        float duration = .01f + brain.ChainPlaybackWatchdogGraceSeconds;
        if (brain.TryGetActiveChainPlaybackTiming(requestId, out _, out float total))
            duration += total;
        watchdog.Start(duration);
    }

    void TickAutoHide()
    {
        if (phase != Phase.WarpOutCast || !autoHide.IsPending || visibility == null) return;
        autoHide.Advance(visibility);
        if (!brain.TryGetActiveChainPlaybackTiming(requestId, out float left, out float total)) return;
        float fade = -1f;
        if (brain.TryGetActiveChainCastPointNormalized(requestId, out float cast))
        {
            left = Mathf.Max(0f, left - (1f - cast) * total);
            float window = Mathf.Max(0f, cast * total);
            fade = Mathf.Clamp(window * .7f, .06f, Mathf.Max(.06f, window));
        }
        autoHide.TryBeginHide(visibility, left, total, fade);
    }

    bool MoveToDestination()
    {
        if (!SameModules || agent == null || !agent.isActiveAndEnabled ||
            !NavMesh.SamplePosition(destination, out NavMeshHit hit, .1f, agent.areaMask)) return false;
        if (motor != null ? !motor.PlaceOnNavMesh(hit.position) : !agent.Warp(hit.position)) return false;
        agent.nextPosition = hit.position;
        agent.ResetPath();
        agent.isStopped = true;
        return true;
    }

    void OnCast(int id)
    {
        if (id != requestId || phase != Phase.WarpOutCast) return;
        // Cast and completion can be queued in the same animation frame. The channel may already
        // be closed when this ordered callback arrives; reject a replacement, not our queued cast.
        if (!SameModules || !ctx.isActiveAndEnabled || Blocked())
        { Finish(false, true, true); return; }
        autoHide.Cancel();
        visibility?.ConcealForTeleport();
        if (!MoveToDestination()) { Finish(false, true, true, "Destination unavailable"); return; }
        phase = Phase.WarpOutEnd;
    }

    void OnCompleted(int id)
    {
        if (id != requestId || !IsRunning) return;
        if (!SameModules || !ctx.isActiveAndEnabled || Blocked()) { Finish(false, false, true); return; }
        if (phase == Phase.WarpOutEnd) phase = Phase.StartWarpIn;
        else Finish(phase == Phase.WarpInEnd, false, true);
    }

    void OnInterrupted(int id)
    {
        if (id == requestId && IsRunning) Finish(false, false, true, "Playback interrupted");
    }

    public void End()
    {
        if (IsRunning || reserved || stopToken != 0) Finish(false, true, true);
    }

    void Finish(bool success, bool cancel, bool reveal, string failure = null)
    {
        bool sameLife = SameLife;
        int oldRequest = requestId;
        bool cancelOwned = sameLife && OwnsPlayback;
        phase = Phase.None; requestId = 0;
        watchdog.Stop();
        if (brain != null)
        {
            brain.ChainCastMomentReached -= OnCast;
            brain.ChainPlaybackCompleted -= OnCompleted;
            brain.ChainPlaybackInterrupted -= OnInterrupted;
        }
        autoHide.Cancel();
        if (sameLife)
        {
            if (reserved && member != null) member.ReleaseReservation(this);
            if (stopToken != 0 && motor != null) motor.ReleaseAgentSuspension(stopToken);
            if (data != null)
            {
                data.LastFailure = success ? null : failure ?? "Cancelled";
                data.Complete(success);
            }
        }
        reserved = false; stopToken = 0;
        result = success ? TaskStatus.Success : TaskStatus.Failure;
        // Release our leases before cancellation publishes callbacks which can acquire new ones.
        if (cancel && cancelOwned && driver != null) driver.CancelChainPlaybackRequest(oldRequest);
        if (sameLife)
        {
            // Cancellation callbacks may already have started another job. Check after
            // dispatching them and releasing our lease, immediately before touching visuals.
            if (reveal && SameModules && visibility != null &&
                (brain == null || (!brain.IsChainPlaybackActive && !brain.IsSkillPlaybackActive)) &&
                (member == null || !member.IsReserved) &&
                (ctx.InterruptionController == null || !ctx.InterruptionController.IsExecuting) &&
                !CutsceneDirector.IsCinematicPlaying)
                visibility.Appear();
        }
    }

    static int NextRequest()
    {
        if (nextRequest == int.MaxValue) nextRequest = 1;
        return nextRequest++;
    }
}
