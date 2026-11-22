using System;
using System.Linq;
using Opsive.BehaviorDesigner.Runtime;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

[DefaultExecutionOrder(112)]
[DisallowMultipleComponent]
public sealed class StaggerMeter : MonoBehaviour
{
    [Header("Profile")]
    [Tooltip("Used when the actor's Character Stats has no Stagger Profile.")]
    [SerializeField] private StaggerProfileSO profile;

    [SerializeField, FoldoutGroup("Fallback Values"), Min(1f)] private float maxStagger = 100f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0f)] private float staggerGainMultiplier = 1f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0.01f)] private float staggerDuration = 1.5f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(1f)] private float damageTakenMultiplierWhileStaggered = 1.25f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0f)] private float postStaggerImmunity = 1f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0.01f)] private float chainReadyDuration = 3f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0.1f)] private float chainExecutionTimeoutSeconds = 15f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0f)] private float decayDelay = 1.5f;
    [SerializeField, FoldoutGroup("Fallback Values"), Min(0f)] private float decayPerSecond = 20f;

    [Header("Behavior")]
    [SerializeField] private bool resetMeterOnStagger = true;
    [SerializeField] private bool ignoreStaggerGainWhileStaggered = true;

    [Header("Refs")]
    [SerializeField] private StateHub stateHub;
    // TODO(deprecate): Keep serialized Brain compatibility until prefabs are audited.
    [SerializeField] private CharacterAnimBrain animBrain;
    private CharacterAnimDriver animDriver;
    private CharacteContext ctx;
    private bool reportedAmbiguousTree;
    [SerializeField] private HealthSystem healthSystem;
    [SerializeField] private NavMeshAgent navMeshAgent;
    [SerializeField] private BehaviorTree behaviorTree;

    [Header("Stagger Bar")]
    [SerializeField] private GameObject staggerBarPrefab;
    [SerializeField] private float staggerBarHeight = 2.25f;

    [Header("Debug")]
    [SerializeField] private float currentStagger;
    [SerializeField] private bool isStaggered;
    [SerializeField] private float staggerTimeRemaining;
    [SerializeField] private float immunityTimeRemaining;
    [SerializeField] private bool isChainReady;
    [SerializeField] private bool isChainExecutionActive;
    [SerializeField] private float chainReadyTimeRemaining;
    // Watchdog for an executing chain. The ChainReady countdown is deliberately frozen while a chain
    // runs, so without this the meter has exactly one way out — the owner's completion callback. Any
    // owner that dies, is disabled, or loses its subscription mid-chain would otherwise leave this
    // actor ChainReady forever with its Behavior Tree off and its agent suspended.
    [SerializeField] private float chainExecutionTimeRemaining;
    GameObject chainReadySource;

    Slider staggerBarSlider;
    float timeSinceLastGain;

    // ----- Special Shoot Point transaction -----
    // A direct player hit that lands on a Special Shoot Point has to resolve as one atomic result:
    // HP damage, that hit's ordinary stagger, the point damage, and — if the hit destroyed the last
    // point — the Special Point reward, before anything is allowed to look at whether the meter is
    // full. Without the deferral the outcome would depend on whether EnemyHealth, the projectile, or
    // the point callback happened to run first.
    int directHitDeferralDepth;
    bool hasDeferredChainReady;
    GameObject deferredChainReadySource;
    bool pendingSpecialPointBreak;
    bool specialPointReactionHold;
    bool agentOverrideActive;
    bool resumeAgentStopped;
    bool resumeAgentUpdatePosition;
    bool resumeAgentUpdateRotation;
    bool resumeAgentHadPath;
    Vector3 resumeAgentDestination;
    bool behaviorTreeWasEnabled;
    bool behaviorTreeSuspended;

    public event Action StaggerStarted;
    public event Action StaggerEnded;
    public event Action<float, float> MeterChanged;
    public event Action ChainReadyStarted;
    public event Action ChainReadyEnded;
    public event Action<float, float> ChainReadyTimeChanged;

    public float CurrentStagger => currentStagger;
    public float MaxStagger => ResolveMaxStagger();
    public bool IsStaggered => isStaggered;
    public bool IsChainReady => isChainReady;
    public bool IsChainExecutionActive => isChainExecutionActive;
    public float ChainReadyTimeRemaining => chainReadyTimeRemaining;
    public float ChainReadyDuration => ResolveChainReadyDuration();
    public float DamageTakenMultiplier => isStaggered ? ResolveDamageTakenMultiplier() : 1f;

    void Awake()
    {
        ResolveRefs();
        CreateStaggerBarIfNeeded();
        ApplyStaggerBarValues();
    }

    void OnEnable()
    {
        ResolveRefs();

        if (healthSystem != null)
        {
            healthSystem.CharacterDown += OnCharacterInactive;
            healthSystem.CharacterDead += OnCharacterInactive;
        }

        ApplyStaggerBarValues();
    }

    void OnDisable()
    {
        if (healthSystem != null)
        {
            healthSystem.CharacterDown -= OnCharacterInactive;
            healthSystem.CharacterDead -= OnCharacterInactive;
        }

        ClearStaggerState();
    }

    void Update()
    {
        // Every clock the chain system compares against (sequence duration, internal cooldowns,
        // step delays) runs on TimeSlowManager's world clock. The meter has to share it, or a world
        // slow stretches the ChainReady window against the sequence timeout it is racing.
        float dt = TimeSlowManager.Instance.WorldDeltaTime;

        // Re-asserted every frame for the same reason stagger and ChainReady do it: another system
        // can hand the agent back underneath us, and the Special Point reaction owns the actor for
        // its whole playback plus the ChainReady it may hand off to.
        if (specialPointReactionHold)
            SuspendAgent();

        TickImmunity(dt);
        TickChainReady(dt);
        TickStagger(dt);
        TickDecay(dt);
    }

    public bool ApplyStagger(in StaggerPayload payload, GameObject source = null)
    {
        if (!payload.HasValue)
            return false;

        return ApplyStagger(payload.ResolvedAmount, source);
    }

    public bool ApplyStagger(float amount, GameObject source = null)
    {
        if (!CanGainStagger(amount))
            return false;

        float applied = Mathf.Max(0f, amount) * Mathf.Max(0f, ResolveGainMultiplier());
        if (applied <= 0f)
            return false;

        currentStagger = Mathf.Clamp(currentStagger + applied, 0f, ResolveMaxStagger());
        timeSinceLastGain = 0f;
        NotifyMeterChanged();

        if (currentStagger >= ResolveMaxStagger() && !isChainReady)
            RequestChainReady(source);

        return true;
    }

    /// <summary>
    /// Routes a full meter either straight into ChainReady or into the open direct-hit transaction.
    /// Every path that fills the meter goes through here so the deferral cannot be bypassed.
    /// </summary>
    void RequestChainReady(GameObject source)
    {
        if (directHitDeferralDepth > 0 || pendingSpecialPointBreak)
        {
            hasDeferredChainReady = true;
            deferredChainReadySource = source;
            return;
        }

        EnterChainReady(source);
    }

    internal void ResetRuntimeState()
    {
        currentStagger = 0f;
        timeSinceLastGain = 0f;
        ClearStaggerState();
        NotifyMeterChanged();
    }

    void ResolveRefs()
    {
        if (ctx == null)
            ctx = CharacterContextModuleLookup.ResolveContext(this);
        if (ctx != null)
        {
            ctx.ResolveReferences();
            if (!stateHub) stateHub = ctx.stateHub;
            if (!animBrain) animBrain = ctx.AnimBrain;
            if (!animDriver) animDriver = ctx.AnimDriver;
            if (!healthSystem) healthSystem = ctx.HealthSystem;
            if (!navMeshAgent) navMeshAgent = ctx.NavigationAgent;
            if (!behaviorTree)
            {
                var trees = ctx.GetComponentsInChildren<BehaviorTree>(true)
                    .Where(tree => CharacterContextModuleLookup.ResolveContext(tree) == ctx).ToArray();
                if (trees.Length == 1) behaviorTree = trees[0];
                else if (trees.Length > 1 && !reportedAmbiguousTree)
                {
                    reportedAmbiguousTree = true;
                    Debug.LogError("[StaggerMeter] Multiple owner BehaviorTrees need an explicit binding.", this);
                }
            }
            return;
        }
        Transform actorRoot = ResolveActorRoot();

        if (!stateHub)
            stateHub = ResolveActorComponent<StateHub>(actorRoot);
        if (!animBrain)
            animBrain = ResolveActorComponent<CharacterAnimBrain>(actorRoot);
        if (!animDriver)
            animDriver = ResolveActorComponent<CharacterAnimDriver>(actorRoot);
        if (!healthSystem)
            healthSystem = ResolveActorComponent<HealthSystem>(actorRoot);
        if (!navMeshAgent)
            navMeshAgent = ResolveActorComponent<NavMeshAgent>(actorRoot);
        if (!behaviorTree)
            behaviorTree = ResolveActorComponent<BehaviorTree>(actorRoot);
    }

    Transform ResolveActorRoot()
    {
        if (ctx != null)
            return ctx.transform;
        CharacteContext owner = CharacterContextModuleLookup.ResolveContext(this);
        if (owner != null)
            return owner.transform;
        if (stateHub != null)
            return stateHub.transform;

        if (TryGetComponent(out CharacteContext localContext))
            return localContext.transform;

        CharacteContext parentContext = GetComponentInParent<CharacteContext>();
        if (parentContext != null)
            return parentContext.transform;

        StateHub parentStateHub = GetComponentInParent<StateHub>();
        if (parentStateHub != null)
            return parentStateHub.transform;

        return transform.root;
    }

    T ResolveActorComponent<T>(Transform actorRoot) where T : Component
    {
        if (actorRoot != null && actorRoot.TryGetComponent(out T rootComponent))
            return rootComponent;

        if (TryGetComponent(out T localComponent))
            return localComponent;

        T parentComponent = GetComponentInParent<T>();
        if (parentComponent != null)
            return parentComponent;

        return actorRoot != null
            ? actorRoot.GetComponentInChildren<T>(true)
            : GetComponentInChildren<T>(true);
    }

    bool CanGainStagger(float amount)
    {
        if (!isActiveAndEnabled || amount <= 0f)
            return false;

        if (healthSystem != null && !healthSystem.IsAlive)
            return false;

        if (immunityTimeRemaining > 0f)
            return false;

        if (isChainReady)
            return false;

        // The meter is pinned at max for a completed Special Point round. Further gain is rejected
        // until the Mini Stun hands off to ChainReady.
        if (pendingSpecialPointBreak)
            return false;

        return !isStaggered || !ignoreStaggerGainWhileStaggered;
    }

    void EnterStagger(GameObject source)
    {
        if (isStaggered)
        {
            staggerTimeRemaining = Mathf.Max(staggerTimeRemaining, ResolveStaggerDuration());
            return;
        }

        isStaggered = true;
        staggerTimeRemaining = ResolveStaggerDuration();

        if (resetMeterOnStagger)
            currentStagger = 0f;

        ApplyControlState();
        SuspendAgent();
        NotifyMeterChanged();
        StaggerStarted?.Invoke();
    }

    void ExitStagger()
    {
        if (!isStaggered)
            return;

        isStaggered = false;
        staggerTimeRemaining = 0f;
        immunityTimeRemaining = ResolvePostStaggerImmunity();

        ClearControlState();
        RestoreAgent();
        NotifyMeterChanged();
        StaggerEnded?.Invoke();
    }

    void ClearStaggerState()
    {
        CancelChainReady();

        // A teardown must not leave the meter deferred or pinned: the Special Point controller may
        // never get its completion callback once the actor is gone.
        directHitDeferralDepth = 0;
        pendingSpecialPointBreak = false;
        hasDeferredChainReady = false;
        deferredChainReadySource = null;
        specialPointReactionHold = false;

        bool wasStaggered = isStaggered;
        isStaggered = false;
        staggerTimeRemaining = 0f;
        immunityTimeRemaining = 0f;

        ClearControlState();
        RestoreAgent();

        if (wasStaggered)
            StaggerEnded?.Invoke();
    }

    void TickStagger(float dt)
    {
        if (!isStaggered || dt <= 0f)
            return;

        SuspendAgent();

        staggerTimeRemaining = Mathf.Max(0f, staggerTimeRemaining - dt);
        if (staggerTimeRemaining <= 0f)
            ExitStagger();
    }

    void TickImmunity(float dt)
    {
        if (immunityTimeRemaining <= 0f || dt <= 0f)
            return;

        immunityTimeRemaining = Mathf.Max(0f, immunityTimeRemaining - dt);
    }

    void TickDecay(float dt)
    {
        if (isStaggered || isChainReady || pendingSpecialPointBreak || currentStagger <= 0f || dt <= 0f)
            return;

        timeSinceLastGain += dt;
        if (timeSinceLastGain < ResolveDecayDelay())
            return;

        float decay = ResolveDecayPerSecond() * dt;
        if (decay <= 0f)
            return;

        currentStagger = Mathf.Max(0f, currentStagger - decay);
        NotifyMeterChanged();
    }

    void ApplyControlState()
    {
        stateHub?.SetStaggerControlState(
            ControlBlockFlags.Move | ControlBlockFlags.Shoot | ControlBlockFlags.Skill,
            true);

        animDriver?.SetStaggerStatusLocomotion(ImpactReactionKind.Stun);
    }

    void ClearControlState()
    {
        stateHub?.SetStaggerControlState(ControlBlockFlags.None, false);
        animDriver?.SetStaggerStatusLocomotion(ImpactReactionKind.None);
    }

    void SuspendAgent()
    {
        if (behaviorTree != null && !behaviorTreeSuspended)
        {
            behaviorTreeWasEnabled = behaviorTree.enabled;
            if (behaviorTreeWasEnabled)
            {
                behaviorTree.enabled = false;
                behaviorTreeSuspended = true;
            }
        }

        if (navMeshAgent == null || !navMeshAgent.enabled)
            return;

        if (!agentOverrideActive)
        {
            resumeAgentStopped = navMeshAgent.isStopped;
            resumeAgentUpdatePosition = navMeshAgent.updatePosition;
            resumeAgentUpdateRotation = navMeshAgent.updateRotation;
            resumeAgentHadPath = navMeshAgent.hasPath || navMeshAgent.pathPending;
            resumeAgentDestination = navMeshAgent.isOnNavMesh ? navMeshAgent.destination : ResolveActorRoot().position;
            agentOverrideActive = true;
        }

        navMeshAgent.isStopped = true;
        navMeshAgent.updateRotation = false;

        if (navMeshAgent.isOnNavMesh)
        {
            navMeshAgent.velocity = Vector3.zero;
            navMeshAgent.ResetPath();
        }
    }

    void RestoreAgent()
    {
        if (agentOverrideActive)
        {
            agentOverrideActive = false;

            if (navMeshAgent != null && navMeshAgent.enabled)
            {
                navMeshAgent.updatePosition = resumeAgentUpdatePosition;
                navMeshAgent.updateRotation = resumeAgentUpdateRotation;
                navMeshAgent.isStopped = resumeAgentStopped;

                if (resumeAgentHadPath &&
                    !resumeAgentStopped &&
                    navMeshAgent.isOnNavMesh &&
                    !navMeshAgent.pathPending &&
                    !navMeshAgent.hasPath)
                {
                    navMeshAgent.SetDestination(resumeAgentDestination);
                }
            }
        }

        if (!behaviorTreeSuspended)
            return;

        if (behaviorTreeWasEnabled && behaviorTree != null)
            behaviorTree.enabled = true;

        behaviorTreeSuspended = false;
        behaviorTreeWasEnabled = false;
    }

    void OnCharacterInactive()
    {
        currentStagger = 0f;
        NotifyMeterChanged();
        CancelChainReady();
        ClearStaggerState();
    }

    void CreateStaggerBarIfNeeded()
    {
        if (!staggerBarPrefab || staggerBarSlider)
            return;

        var instance = Instantiate(
            staggerBarPrefab,
            ResolveActorRoot().position + Vector3.up * staggerBarHeight,
            Quaternion.identity,
            ResolveActorRoot());

        staggerBarSlider = instance.GetComponentInChildren<Slider>();
    }

    void ApplyStaggerBarValues()
    {
        if (!staggerBarSlider)
            return;

        staggerBarSlider.maxValue = ResolveMaxStagger();
        staggerBarSlider.value = currentStagger;
    }

    void NotifyMeterChanged()
    {
        ApplyStaggerBarValues();
        MeterChanged?.Invoke(currentStagger, ResolveMaxStagger());
    }

    void EnterChainReady(GameObject source)
    {
        if (isChainReady)
            return;

        isChainReady = true;
        isChainExecutionActive = false;
        chainExecutionTimeRemaining = 0f;
        chainReadySource = source;
        chainReadyTimeRemaining = ResolveChainReadyDuration();

        ApplyChainReadyControlState();
        SuspendAgent();
        NotifyMeterChanged();
        ChainReadyStarted?.Invoke();
        ChainReadyTimeChanged?.Invoke(chainReadyTimeRemaining, ResolveChainReadyDuration());
    }

    void TickChainReady(float dt)
    {
        if (!isChainReady || dt <= 0f)
            return;

        SuspendAgent();

        if (isChainExecutionActive)
        {
            chainExecutionTimeRemaining = Mathf.Max(0f, chainExecutionTimeRemaining - dt);
            if (chainExecutionTimeRemaining <= 0f)
            {
                Debug.LogWarning(
                    $"[StaggerMeter] Chain execution on '{name}' exceeded " +
                    $"{ResolveChainExecutionTimeout():0.##}s without a completion callback. " +
                    "Releasing ChainReady into Stagger so the actor cannot stay frozen.",
                    this);
                CompleteChainReadyAndEnterStagger();
            }

            return;
        }

        chainReadyTimeRemaining = Mathf.Max(0f, chainReadyTimeRemaining - dt);
        ChainReadyTimeChanged?.Invoke(chainReadyTimeRemaining, ResolveChainReadyDuration());

        if (chainReadyTimeRemaining <= 0f)
            CompleteChainReadyAndEnterStagger();
    }

    void ApplyChainReadyControlState()
    {
        stateHub?.SetStaggerControlState(
            ControlBlockFlags.Move | ControlBlockFlags.Shoot | ControlBlockFlags.Skill,
            true);

        animDriver?.SetStaggerStatusLocomotionPose(StatusLocomotionPose.ChainReady);
        animDriver?.InterruptActivePlaybackForExternalControlLoss();
    }

    public void BeginChainExecution()
    {
        if (!isChainReady)
            return;

        isChainExecutionActive = true;
        chainExecutionTimeRemaining = ResolveChainExecutionTimeout();
    }

    public bool CompleteChainReadyAndEnterStagger()
    {
        if (!isChainReady)
            return false;

        isChainReady = false;
        isChainExecutionActive = false;
        chainExecutionTimeRemaining = 0f;
        chainReadyTimeRemaining = 0f;
        ChainReadyEnded?.Invoke();

        EnterStagger(chainReadySource);
        chainReadySource = null;
        return true;
    }

    void CancelChainReady()
    {
        if (!isChainReady)
            return;

        isChainReady = false;
        isChainExecutionActive = false;
        chainExecutionTimeRemaining = 0f;
        chainReadyTimeRemaining = 0f;
        chainReadySource = null;

        ClearControlState();
        RestoreAgent();
        ChainReadyEnded?.Invoke();
    }

    // ----- Special Shoot Point: deferred ChainReady transaction -----

    /// <summary>True while the meter is pinned at max waiting for Special Point Mini Stun to finish.</summary>
    public bool HasPendingSpecialPointBreak => pendingSpecialPointBreak;

    /// <summary>True while a direct-hit transaction is open.</summary>
    public bool IsDirectHitStaggerDeferred => directHitDeferralDepth > 0;

    /// <summary>
    /// True while the post-Stagger immunity window is open. Exposed so a system that would earn
    /// stagger can decline to start rather than run and have its reward silently rejected.
    /// </summary>
    public bool IsInPostStaggerImmunity => immunityTimeRemaining > 0f;

    /// <summary>
    /// Opens a synchronous deferral around one direct hit. Must be called <em>before</em>
    /// <see cref="EnemyHealth.TakeDamage"/> so the hit's own stagger cannot enter ChainReady before
    /// the point damage and the Special Point reward have been applied.
    ///
    /// Always pair with <see cref="EndDirectHitStaggerDeferral"/> in a <c>finally</c> (or use
    /// <see cref="SpecialShootPointHitScope"/>, which does it for you): an exception or early return
    /// must never leave the meter permanently deferred.
    /// </summary>
    public void BeginDirectHitStaggerDeferral()
    {
        directHitDeferralDepth++;
    }

    /// <summary>
    /// Closes the deferral opened by <see cref="BeginDirectHitStaggerDeferral"/> and commits.
    ///
    /// If the meter filled while deferred, this is where ChainReady finally happens — unless the
    /// round completed, in which case <see cref="BeginPendingSpecialPointBreak"/> has pinned the
    /// meter and ChainReady waits for the Mini Stun to finish instead.
    /// </summary>
    public void EndDirectHitStaggerDeferral()
    {
        if (directHitDeferralDepth <= 0)
            return;

        directHitDeferralDepth--;

        if (directHitDeferralDepth > 0)
            return;

        if (!hasDeferredChainReady || pendingSpecialPointBreak || isChainReady)
            return;

        GameObject source = deferredChainReadySource;
        hasDeferredChainReady = false;
        deferredChainReadySource = null;
        EnterChainReady(source);
    }

    /// <summary>
    /// Adds the Special Point round reward. Deliberately routed through the ordinary
    /// <see cref="CanGainStagger"/> gate: the reward does not bypass post-Stagger immunity, an
    /// existing ChainReady, or death.
    /// </summary>
    /// <returns>True when the meter accepted the reward.</returns>
    public bool ApplySpecialPointReward(float amount, GameObject source = null)
    {
        return ApplyStagger(amount, source);
    }

    /// <summary>
    /// Pins a full meter for the Special Point break. Decay and further gain stop, and ChainReady is
    /// held back until <see cref="ReleaseSpecialPointBreakAndEnterChainReady"/> runs on the Mini
    /// Stun completion callback.
    /// </summary>
    /// <returns>False when the meter is not actually full, so the caller plays Mini Stun only.</returns>
    public bool BeginPendingSpecialPointBreak(GameObject source = null)
    {
        if (pendingSpecialPointBreak)
            return true;

        if (isChainReady || isStaggered)
            return false;

        if (currentStagger < ResolveMaxStagger())
            return false;

        pendingSpecialPointBreak = true;
        hasDeferredChainReady = true;
        deferredChainReadySource = source ?? deferredChainReadySource;
        return true;
    }

    /// <summary>
    /// Hands ownership of the actor's Behavior Tree and NavMesh suspension to the Special Point
    /// reaction. One owner for those flags is the point: the reaction and the ChainReady that may
    /// follow it must never see a frame in which the AI resumes between them.
    /// </summary>
    public void BeginSpecialPointReactionHold()
    {
        specialPointReactionHold = true;
        SuspendAgent();
    }

    /// <summary>
    /// Ends the reaction hold. When the meter is pinned this enters ChainReady in the same call
    /// stack — the suspension is never released and re-acquired, so no frame of AI movement can slip
    /// between Mini Stun and ChainReady.
    /// </summary>
    /// <returns>True when the actor entered ChainReady.</returns>
    public bool EndSpecialPointReactionHold()
    {
        specialPointReactionHold = false;

        if (ReleaseSpecialPointBreakAndEnterChainReady())
            return true;

        RestoreAgent();
        return false;
    }

    /// <summary>
    /// Releases the pinned meter and enters ChainReady. Safe to call when nothing is pinned.
    /// </summary>
    /// <returns>True when this call entered ChainReady.</returns>
    public bool ReleaseSpecialPointBreakAndEnterChainReady()
    {
        if (!pendingSpecialPointBreak)
            return false;

        pendingSpecialPointBreak = false;

        if (isChainReady || isStaggered)
        {
            hasDeferredChainReady = false;
            deferredChainReadySource = null;
            return false;
        }

        if (healthSystem != null && !healthSystem.IsAlive)
        {
            hasDeferredChainReady = false;
            deferredChainReadySource = null;
            return false;
        }

        GameObject source = deferredChainReadySource;
        hasDeferredChainReady = false;
        deferredChainReadySource = null;

        EnterChainReady(source);
        return true;
    }

    /// <summary>
    /// Drops a pending break without entering ChainReady, for death, down, a cinematic, or a disable.
    /// Restores the reaction hold's suspension only if this component still owns it.
    /// </summary>
    public void CancelPendingSpecialPointBreak()
    {
        bool hadHold = specialPointReactionHold;

        pendingSpecialPointBreak = false;
        hasDeferredChainReady = false;
        deferredChainReadySource = null;
        specialPointReactionHold = false;

        if (hadHold && !isStaggered && !isChainReady)
            RestoreAgent();
    }

    StaggerProfileSO ActiveProfile
    {
        get
        {
            if (ctx != null && ctx.baseStats != null && ctx.baseStats.staggerProfile != null)
                return ctx.baseStats.staggerProfile;
            return profile != null ? profile : null;
        }
    }

    float ResolveMaxStagger() => Mathf.Max(1f, ActiveProfile?.maxStagger ?? maxStagger);
    float ResolveGainMultiplier() => Mathf.Max(0f, ActiveProfile?.staggerGainMultiplier ?? staggerGainMultiplier);
    float ResolveStaggerDuration() => Mathf.Max(0.01f, ActiveProfile?.staggerDuration ?? staggerDuration);
    float ResolveDamageTakenMultiplier() => Mathf.Max(1f, ActiveProfile?.damageTakenMultiplierWhileStaggered ?? damageTakenMultiplierWhileStaggered);
    float ResolvePostStaggerImmunity() => Mathf.Max(0f, ActiveProfile?.postStaggerImmunity ?? postStaggerImmunity);
    float ResolveChainReadyDuration() => Mathf.Max(0.01f, ActiveProfile?.chainReadyDuration ?? chainReadyDuration);
    float ResolveChainExecutionTimeout() => Mathf.Max(0.1f, ActiveProfile?.chainExecutionTimeoutSeconds ?? chainExecutionTimeoutSeconds);
    float ResolveDecayDelay() => Mathf.Max(0f, ActiveProfile?.decayDelay ?? decayDelay);
    float ResolveDecayPerSecond() => Mathf.Max(0f, ActiveProfile?.decayPerSecond ?? decayPerSecond);
}
