using System;
using UnityEngine;

// One owner for the request and all three participants. Local guard scopes never resolve outcomes.
public sealed class CooperativeParrySession
{
    readonly DefensiveParryAttack source;
    readonly DefensiveParryController playerGuard, allyGuard;
    readonly CooperativeParryDamageSnapshot damage;
    readonly CooperativeParrySettings settings;
    readonly CharacteContext caster;
    readonly int request, playerLife, allyLife, casterLife;
    readonly CharacterStats playerDefinition, allyDefinition, casterDefinition;
    CooperativeParryProtection playerProtection, allyProtection, casterProtection;
    DefensiveParryApproachMotor motor;
    ParryPositionMovement customMovement;
    CooperativeParryMeter meter;
    CameraShotHandle cameraShot;
    VfxLease contactVfx;
    PlayerScreenEffectHandle struggleWind;
    GlobalTimeScaleManager clock;
    TimeSlowManager slow;
    int slowHandle;
    double lastTime, preparingElapsed, finishingElapsed;
    float finishingTimeout;
    float preparingTimeout;
    bool committed, resolving, cleaned, paused;
    Vector3 playerPosition, allyPosition;
    public PlayerContext Player { get; }
    public CharacteContext Ally => allyGuard != null ? allyGuard.ActorContext : null;
    public CharacteContext Caster => caster;
    public int RequestId => request;
    public CooperativeParryState State { get; private set; } = CooperativeParryState.Preparing;
    public CooperativeParryState? Outcome { get; private set; }
    public bool IsActive => State != CooperativeParryState.Finished;
    public float Meter => meter != null ? meter.Value : settings.initialMeter;
    public float Remaining => meter != null ? meter.Remaining : settings.duration;
    public event Action<CooperativeParrySession> Changed;
    public event Action<CooperativeParrySession> PressAccepted;
    public event Action<CooperativeParrySession, CooperativeParryState> Ended;

    internal CooperativeParrySession(DefensiveParryAttack source, PlayerContext player,
        DefensiveParryController helper, CooperativeParryDamageSnapshot snapshot, CooperativeParrySettings settings)
    {
        this.source = source; Player = player; playerGuard = player.DefensiveParry; allyGuard = helper;
        caster = source.CasterContext; request = source.RequestId; damage = snapshot; this.settings = settings.Copy();
        playerLife = player.LifeGeneration; allyLife = Ally.LifeGeneration; casterLife = caster.LifeGeneration;
        playerDefinition = player.baseStats; allyDefinition = Ally.baseStats; casterDefinition = caster.baseStats;
    }

    internal bool Begin(CharacterPlacementRequest playerPose, CharacterPlacementRequest allyPose,
        Vector3 destination, CharacterPlacementFootprint footprint, float approachSeconds, ParryPositionPlan custom = null)
    {
        lastTime = Time.realtimeSinceStartupAsDouble;
        preparingTimeout = Mathf.Max(2f, approachSeconds + 1f);
        clock = GlobalTimeScaleManager.Instance; paused = clock.IsPaused;
        clock.PauseChanged += OnPauseChanged;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
        bool began = custom != null
            ? playerGuard.TryBeginCustomSlide(this, Player, source, playerPose) &&
                allyGuard.TryBeginCustomSlide(this, Player, source, allyPose)
            : playerGuard.TryBeginCooperative(this, Player, source, playerPose) &&
                allyGuard.TryBeginCooperative(this, Player, source, allyPose);
        if (!began || !IsActive) return false;
        playerPosition = Player.transform.position; allyPosition = Ally.transform.position;
        if (!source.BeginCooperativeApproach(request, approachSeconds)) return false;
        committed = true;
        playerProtection = new CooperativeParryProtection(Player);
        allyProtection = new CooperativeParryProtection(Ally);
        casterProtection = new CooperativeParryProtection(caster);
        motor = new DefensiveParryApproachMotor(caster, footprint, destination, approachSeconds, source.worldLayers);
        if (custom != null)
        {
            customMovement = new ParryPositionMovement(custom);
            if (!customMovement.TryBegin()) return false;
        }
        cameraShot = GameplayCameraDirector.BeginCooperativeParry(this, Player, Ally.transform, caster.transform, playerGuard.Settings);
        slow = TimeSlowManager.Instance; slowHandle = slow.BeginPresentationSlow(settings.worldScale);
        return true;
    }

    static bool ValidActor(CharacteContext actor, int generation, CharacterStats definition) =>
        actor != null && actor.isActiveAndEnabled && actor.LifeGeneration == generation && actor.baseStats == definition &&
        actor.HealthSystem != null && actor.HealthSystem.IsAlive &&
        (actor.stateHub == null || actor.stateHub.LifeSM.CurrentId == LifeStateId.Alive);

    bool IsValid => source != null && source.isActiveAndEnabled && source.RequestId == request &&
        ValidActor(Player, playerLife, playerDefinition) && ValidActor(Ally, allyLife, allyDefinition) &&
        ValidActor(caster, casterLife, casterDefinition) && Player.interruptionCommand != null &&
        Player.interruptionCommand.isActiveAndEnabled && Player.interruptionCommand.defensiveParryEnabled &&
        !GameplayCameraDirector.PresentationActive;

    void OnPauseChanged(bool value)
    {
        AdvanceClock();
        paused = value;
    }

    void OnSceneChanged(UnityEngine.SceneManagement.Scene previous, UnityEngine.SceneManagement.Scene next) => Cancel();

    double AdvanceClock() => AdvanceClock(Time.realtimeSinceStartupAsDouble);

    double AdvanceClock(double now)
    {
        double delta = Math.Max(0d, now - lastTime); lastTime = Math.Max(lastTime, now);
        if (paused) return 0d;
        if (State == CooperativeParryState.Struggling)
        {
            meter.Advance(delta);
            GameplayCameraDirector.AdvanceCooperativeParryShake(cameraShot, (float)delta);
            struggleWind?.Advance((float)delta);
        }
        return delta;
    }

    public void Tick()
    {
        if (!IsActive || resolving) return;
        if (!IsValid) { Cancel(); return; }
        double delta = AdvanceClock();
        if (State == CooperativeParryState.Success)
        {
            if (paused) return;
            GameplayCameraDirector.AdvanceCooperativeParryShake(cameraShot, (float)delta);
            if (!playerGuard.IsExecuting || Player.AnimBrain.ParryImpactProgress >= .8f ||
                Player.AnimBrain.ParryPhase == ParryAnimationPhase.Exit) ReleasePresentation();
            // Active guards are World Slow exempt. Match their animation clock so HitLag
            // and global slow motion cannot consume the recovery watchdog early.
            finishingElapsed += Time.deltaTime;
            if (!playerGuard.IsExecuting && !allyGuard.IsExecuting) Finish();
            else if (finishingElapsed >= finishingTimeout)
            {
                source.TraceParry("Cooperative recovery watchdog expired before guard completion");
                Finish();
            }
            return;
        }
        if (!source.OwnsCurrentSkill || !playerGuard.IsExecuting || !allyGuard.IsExecuting)
        { Cancel(); return; }
        if (paused) return;
        if (State == CooperativeParryState.Preparing)
        {
            preparingElapsed += delta;
            bool guardsValid = customMovement != null ? customMovement.Advance((float)delta) :
                Vector3.Distance(playerPosition, Player.transform.position) <= .15f &&
                Vector3.Distance(allyPosition, Ally.transform.position) <= .15f;
            if (preparingElapsed > preparingTimeout ||
                !guardsValid || !motor.Advance((float)delta))
            { Cancel(); return; }
            if (!source.AdvanceApproachPlayback(motor.Progress, out bool impactReady)) { Cancel(); return; }
            if (motor.Progress >= 1f && impactReady)
            {
                if (!caster.AnimDriver.TryHoldSkillApproach(request)) { Cancel(); return; }
                if (playerGuard.IsReadyFor(source, request) && allyGuard.IsReadyFor(source, request))
                {
                    if (!caster.AnimDriver.TryBeginEnemyCooperativeStruggle(request, settings.enemyStruggleClip, settings.enemyStruggleFadeSeconds))
                    { Cancel(); return; }
                    meter = new CooperativeParryMeter(settings); State = CooperativeParryState.Struggling;
                    GameplayCameraDirector.BeginCooperativeParryStruggle(cameraShot);
                    Vector3 windDirection = caster.transform.position - Player.transform.position;
                    struggleWind = Player.UIManager?.BeginScreenWindFullscreenEffect(windDirection, settings.duration);
                    Vector3 contactPoint = (playerGuard.GuardCenter + allyGuard.GuardCenter) * .5f;
                    contactVfx = new VfxLease(playerGuard.SpawnImpactVfx(contactPoint));
                    playerGuard.PlayImpactCue(contactPoint);
                    Player.AnimDriver.BeginCooperativeStruggle(request); Ally.AnimDriver.BeginCooperativeStruggle(request);
                }
            }
        }
        if (State == CooperativeParryState.Struggling && meter.State != CooperativeParryState.Struggling)
            Resolve(meter.State);
        Changed?.Invoke(this);
    }

    public bool Press() => PressAt(Time.realtimeSinceStartupAsDouble);

    public bool PressAt(double eventTime)
    {
        // Input System timestamps share realtimeSinceStartup's epoch. Process event time before
        // this frame's Update, so queued edges are independent of render frame rate. Never rewind.
        if (!IsActive || paused || State != CooperativeParryState.Struggling || double.IsNaN(eventTime) ||
            double.IsInfinity(eventTime) || eventTime < lastTime) return false;
        if (!IsValid || !source.OwnsCurrentSkill) { Cancel(); return false; }
        AdvanceClock(Math.Min(eventTime, Time.realtimeSinceStartupAsDouble));
        if (meter.State == CooperativeParryState.Failure) { Resolve(CooperativeParryState.Failure); return false; }
        if (!meter.Press()) return false;
        PressAccepted?.Invoke(this);
        if (meter.State == CooperativeParryState.Success) Resolve(CooperativeParryState.Success);
        Changed?.Invoke(this);
        return true;
    }

    void Resolve(CooperativeParryState result)
    {
        if (resolving || Outcome.HasValue || !IsActive) return;
        if (!IsValid || !source.OwnsCurrentSkill) { Cancel(); return; }
        resolving = true;
        Outcome = result; State = result;
        struggleWind?.Dispose(); struggleWind = null;
        GameplayCameraDirector.EndCooperativeParryStruggle(cameraShot);
        source.ResolveCooperative(request, result);
        if (!IsValid)
        {
            Outcome = null; resolving = false; Cancel(); return;
        }
        motor?.Release(); motor = null;
        customMovement?.Dispose(); customMovement = null;
        casterProtection?.Dispose(); casterProtection = null;
        if (result == CooperativeParryState.Success)
        {
            GameplayCameraDirector.PlayCooperativeParrySuccess(cameraShot);
            var kb = KnockbackData.FromOrigin((Player.transform.position + Ally.transform.position) * .5f,
                caster.transform.position, source.knockbackDistance, source.knockbackSeconds, ImpactReactionKind.MiniStun, true, null);
            caster.KnockbackMotor?.ApplyKnockback(kb, forceReplace: true);
            playerGuard.ConfirmImpact(source, request);
            allyGuard.ConfirmImpact(source, request, false);
            finishingTimeout = Mathf.Max(Player.AnimBrain.ParryRecoveryDuration,
                Ally.AnimBrain.ParryRecoveryDuration) + 1f;
        }
        else
        {
            playerGuard.Cancel(); allyGuard.Cancel();
            ReleaseProtection();
            // Callbacks from the first hit can reset/despawn actors. Check generation before each result.
            if (IsValid) damage.Apply(Player);
            if (source != null && source.RequestId == request && ValidActor(caster, casterLife, casterDefinition) &&
                ValidActor(Ally, allyLife, allyDefinition)) damage.Apply(Ally);
        }
        resolving = false;
        Ended?.Invoke(this, result);
        if (result == CooperativeParryState.Failure) Finish();
    }

    internal void OnGuardEnded(DefensiveParryController guard, bool impacted)
    {
        if (guard == playerGuard)
        {
            playerProtection?.Dispose(); playerProtection = null;
            if (State == CooperativeParryState.Success) ReleasePresentation();
        }
        if (guard == allyGuard) { allyProtection?.Dispose(); allyProtection = null; }
        if (!resolving && IsActive && State != CooperativeParryState.Success) Cancel();
    }

    void ReleasePresentation()
    {
        GameplayCameraDirector.Release(cameraShot);
        cameraShot = null;
        // The boss resumes normal speed as the shot returns, even while the Ally recovers.
        // Release only this session's handle; other slow effects retain their ownership.
        if (slow != null) slow.EndPresentationSlow(slowHandle);
        slowHandle = 0;
        slow = null;
    }

    public void Cancel()
    {
        if (cleaned || resolving) return;
        resolving = true;
        bool notify = !Outcome.HasValue;
        if (notify) { State = CooperativeParryState.Cancelled; Outcome = State; }
        if (committed && source != null) source.ResolveCooperative(request, CooperativeParryState.Cancelled);
        Cleanup();
        resolving = false;
        if (notify) Ended?.Invoke(this, CooperativeParryState.Cancelled);
        State = CooperativeParryState.Finished;
        Changed?.Invoke(this);
    }

    void Finish()
    {
        if (cleaned) return;
        resolving = true; Cleanup(); State = CooperativeParryState.Finished; resolving = false;
        Changed?.Invoke(this);
    }

    void ReleaseProtection()
    {
        playerProtection?.Dispose(); playerProtection = null;
        allyProtection?.Dispose(); allyProtection = null;
        casterProtection?.Dispose(); casterProtection = null;
    }

    void Cleanup()
    {
        if (cleaned) return;
        cleaned = true;
        struggleWind?.Dispose(); struggleWind = null;
        contactVfx.Stop();
        contactVfx = default;
        playerGuard?.Cancel(); allyGuard?.Cancel();
        motor?.Release(); motor = null;
        customMovement?.Dispose(); customMovement = null;
        ReleaseProtection();
        if (clock != null) clock.PauseChanged -= OnPauseChanged;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;
        ReleasePresentation();
        Player?.interruptionCommand?.ClearCooperativeSession(this);
    }
}
