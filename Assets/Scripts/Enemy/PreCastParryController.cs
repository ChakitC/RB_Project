using System;
using Animancer;
using Sirenix.OdinInspector;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PreCastParryController : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private Transform indicatorAnchor;

    [UnityEngine.Serialization.FormerlySerializedAs("blockWindowVfxPrefab")]
    [Header("Parry Window VFX")]
    [SerializeField, AssetsOnly, AssetSelector(Paths = "Assets", Filter = "t:Prefab", FlattenTreeView = true)]
    [LabelText("VFX Prefab"), PreviewField(60, ObjectFieldAlignment.Left)]
    private GameObject parryWindowVfxPrefab;
    [UnityEngine.Serialization.FormerlySerializedAs("blockWindowVfxAnchor")]
    [SerializeField] private Transform parryWindowVfxAnchor;
    [UnityEngine.Serialization.FormerlySerializedAs("blockWindowVfxLocalOffset")]
    [SerializeField] private Vector3 parryWindowVfxLocalOffset;
    [UnityEngine.Serialization.FormerlySerializedAs("blockWindowVfxRotationEuler")]
    [SerializeField] private Vector3 parryWindowVfxRotationEuler;
    [UnityEngine.Serialization.FormerlySerializedAs("blockWindowVfxScale")]
    [SerializeField, Min(0f)] private float parryWindowVfxScale = 1f;
    [UnityEngine.Serialization.FormerlySerializedAs("parentBlockWindowVfxToAnchor")]
    [SerializeField] private bool parentParryWindowVfxToAnchor = true;
    [UnityEngine.Serialization.FormerlySerializedAs("useAnchorRotationForBlockWindowVfx")]
    [SerializeField] private bool useAnchorRotationForParryWindowVfx = true;
    [UnityEngine.Serialization.FormerlySerializedAs("allowBlockWindowVfxParticlesToFinish")]
    [SerializeField] private bool allowParryWindowVfxParticlesToFinish = true;
    [UnityEngine.Serialization.FormerlySerializedAs("blockWindowVfxExtraLife")]
    [SerializeField, Min(0f)] private float parryWindowVfxExtraLife;

    [UnityEngine.Serialization.FormerlySerializedAs("logBlocks")]
    [Header("Debug")]
    [SerializeField] private bool logParries;
    [SerializeField] private bool logPreCastFlow;

    ActiveSkillCastInfo activeCast;
    SkillDefinition activeSkillDef;
    GameObject activeIndicator;
    VfxLease activeParryWindowVfx;
    bool hasActiveParryableCast;
    bool preCastWindowOpen;
    EnemyContext ctx;

    bool _hasReservation;
    ActiveSkillCastInfo _reservedCast;
    GameObject _reservationSource;
    SkillPreCastHoldHandle _holdHandle;
    int _reservationId;
    int _reservationCounter;
    bool _reservationWindowWasOpen;

    public bool HasActiveParryableCast => hasActiveParryableCast;
    public bool IsPreCastWindowOpen => preCastWindowOpen;
    public int ActiveRequestId => hasActiveParryableCast ? activeCast.RequestId : 0;
    public SkillDefinition ActiveSkillDef => activeSkillDef;
    public bool HasActiveReservation => _hasReservation;

    public event Action<ActiveSkillCastInfo> PreCastWindowOpened;
    public event Action<ActiveSkillCastInfo> PreCastWindowClosed;
    public event Action<ActiveSkillCastInfo, GameObject> CastParried;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();
        Subscribe();
    }

    void OnDisable()
    {
        Unsubscribe();
        if (_hasReservation)
        {
            LogFlow($"disabled with active reservation requestId={_reservedCast.RequestId} reservationId={_reservationId}", warning: true);
            ReleaseHoldInternal();
            ClearReservationState();
        }
        ClearActiveCast("Disabled");
    }

    public bool CanParryActiveCast()
    {
        if (!hasActiveParryableCast || !preCastWindowOpen)
            return false;

        CharacterSkillManager skillManager = ctx != null ? ctx.SkillManager : null;
        if (skillManager == null || activeSkillDef == null || !activeSkillDef.ParryablePreCast)
            return false;

        if (!skillManager.TryGetActiveCast(out ActiveSkillCastInfo currentCast))
            return false;

        return currentCast.RequestId == activeCast.RequestId && !currentCast.Released;
    }

    public bool TryParryCast(GameObject source = null)
    {
        if (!CanParryActiveCast())
            return false;

        return DoParryInternal(activeCast, source);
    }

    bool DoParryInternal(ActiveSkillCastInfo parriedCast, GameObject source)
    {
        CharacterSkillManager skillManager = ctx != null ? ctx.SkillManager : null;
        if (skillManager == null)
        {
            LogFlow($"parry failed requestId={parriedCast.RequestId} reason=MissingSkillManager", warning: true);
            return false;
        }

        bool cancelled = skillManager.TryCancelActiveCast(SkillCastCancelReason.Parried);
        if (!cancelled)
        {
            LogFlow($"parry failed requestId={parriedCast.RequestId} reason=CastAlreadyGone", warning: true);
            return false;
        }

        CastParried?.Invoke(parriedCast, source);

        string skillName = parriedCast.SkillDef != null ? parriedCast.SkillDef.name : "<unknown>";
        string sourceName = source != null ? source.name : "<none>";
        LogFlow(
            $"parried requestId={parriedCast.RequestId} skill='{skillName}' target='{name}' source='{sourceName}'",
            force: logParries);

        return true;
    }

    public bool TryReserveParry(GameObject source, float holdSpeedMultiplier, float holdSafetyMargin, out PreCastParryReservation reservation)
    {
        reservation = default;
        if (_hasReservation)
        {
            LogFlow($"reservation rejected reason=AlreadyReserved requestId={_reservedCast.RequestId} reservationId={_reservationId}");
            return false;
        }

        if (!CanParryActiveCast())
        {
            LogFlow($"reservation rejected reason=WindowClosed requestId={ActiveRequestId}");
            return false;
        }

        CharacterAnimDriver animDriver = ctx != null ? ctx.AnimDriver : null;
        if (animDriver == null)
        {
            LogFlow($"reservation rejected reason=MissingAnimDriver requestId={activeCast.RequestId}", warning: true);
            return false;
        }

        if (!animDriver.TryAcquirePreCastHold(activeCast.RequestId, holdSpeedMultiplier, holdSafetyMargin, out var hold))
        {
            LogFlow($"reservation rejected reason=HoldRejected requestId={activeCast.RequestId}", warning: true);
            return false;
        }

        _hasReservation = true;
        _reservedCast = activeCast;
        _reservationSource = source;
        _holdHandle = hold;
        _reservationId = ++_reservationCounter;
        _reservationWindowWasOpen = preCastWindowOpen;

        ClosePreCastWindow("Reservation");

        reservation = new PreCastParryReservation(this, _reservedCast.RequestId, _reservationId);
        LogFlow(
            $"reservation acquired requestId={reservation.RequestId} reservationId={reservation.ReservationId} source='{ResolveName(source)}' speedMultiplier={holdSpeedMultiplier:0.###} safetyMargin={holdSafetyMargin:0.###}");
        return true;
    }

    public ReservedParryResult CompleteReservedParry(PreCastParryReservation reservation)
    {
        if (!_hasReservation || reservation.ReservationId != _reservationId || reservation.RequestId != _reservedCast.RequestId)
        {
            LogFlow(
                $"reservation completion rejected result={ReservedParryResult.InvalidReservation} suppliedRequestId={reservation.RequestId} suppliedReservationId={reservation.ReservationId} activeRequestId={_reservedCast.RequestId} activeReservationId={_reservationId}",
                warning: true);
            return ReservedParryResult.InvalidReservation;
        }

        ActiveSkillCastInfo parriedCast = _reservedCast;
        GameObject source = _reservationSource;
        int reservationId = _reservationId;
        ReleaseHoldInternal();
        ClearReservationState();

        ReservedParryResult result = DoParryInternal(parriedCast, source)
            ? ReservedParryResult.Success
            : ReservedParryResult.CastAlreadyGone;
        LogFlow($"reservation completed requestId={parriedCast.RequestId} reservationId={reservationId} result={result}");
        return result;
    }

    public bool CancelReservedParry(PreCastParryReservation reservation)
    {
        if (!_hasReservation ||
            reservation.ReservationId != _reservationId ||
            reservation.RequestId != _reservedCast.RequestId)
        {
            LogFlow(
                $"reservation cancellation rejected suppliedRequestId={reservation.RequestId} " +
                $"suppliedReservationId={reservation.ReservationId} activeRequestId={_reservedCast.RequestId} " +
                $"activeReservationId={_reservationId}");
            return false;
        }

        ActiveSkillCastInfo reservedCast = _reservedCast;
        int reservationId = _reservationId;
        bool restoreWindow = _reservationWindowWasOpen && CanRestoreReservedWindow(reservedCast.RequestId);

        ReleaseHoldInternal();
        ClearReservationState();

        if (restoreWindow)
            OpenPreCastWindow("ReservationCancelled");

        LogFlow(
            $"reservation cancelled requestId={reservedCast.RequestId} reservationId={reservationId} " +
            $"windowRestored={restoreWindow}");
        return true;
    }

    bool CanRestoreReservedWindow(int requestId)
    {
        if (!MatchesActiveCast(requestId) || activeSkillDef == null || !activeSkillDef.ParryablePreCast)
            return false;

        CharacterSkillManager skillManager = ctx != null ? ctx.SkillManager : null;
        return skillManager != null &&
               skillManager.TryGetActiveCast(out ActiveSkillCastInfo currentCast) &&
               currentCast.RequestId == requestId &&
               !currentCast.Released;
    }

    void ReleaseHoldInternal()
    {
        CharacterAnimDriver animDriver = ctx != null ? ctx.AnimDriver : null;
        if (_holdHandle.IsValid && animDriver != null)
            animDriver.ReleasePreCastHold(_holdHandle);
        _holdHandle = default;
    }

    void ClearReservationState()
    {
        _hasReservation = false;
        _reservedCast = default;
        _reservationSource = null;
        _reservationId = 0;
        _reservationWindowWasOpen = false;
    }

    void CacheReferences()
    {
        if (!ctx)
        {
            TryGetComponent(out ctx);
            if (!ctx)
                ctx = GetComponentInParent<EnemyContext>();
        }

        ctx?.ResolveReferences();

        if (!indicatorAnchor)
            indicatorAnchor = transform;
    }

    void Subscribe()
    {
        CharacterSkillManager skillManager = ctx != null ? ctx.SkillManager : null;
        if (skillManager != null)
        {
            skillManager.CastStarted -= OnCastStarted;
            skillManager.CastReleased -= OnCastReleased;
            skillManager.CastCancelled -= OnCastCancelled;
            skillManager.CastStarted += OnCastStarted;
            skillManager.CastReleased += OnCastReleased;
            skillManager.CastCancelled += OnCastCancelled;
        }

        CharacterAnimBrain animBrain = ctx != null ? ctx.AnimBrain : null;
        if (animBrain != null)
        {
            animBrain.SkillTimelineEventRaised -= OnSkillTimelineEventRaised;
            animBrain.SkillTimelineEventRaised += OnSkillTimelineEventRaised;
        }

        StateHub stateHub = ctx != null ? ctx.stateHub : null;
        if (stateHub != null)
        {
            stateHub.StunStarted -= OnStunStarted;
            stateHub.StunStarted += OnStunStarted;
        }

        StaggerMeter staggerMeter = ctx != null ? ctx.StaggerMeter : null;
        if (staggerMeter != null)
        {
            staggerMeter.StaggerStarted -= OnStaggerStarted;
            staggerMeter.StaggerStarted += OnStaggerStarted;
        }
    }

    void Unsubscribe()
    {
        CharacterSkillManager skillManager = ctx != null ? ctx.SkillManager : null;
        if (skillManager != null)
        {
            skillManager.CastStarted -= OnCastStarted;
            skillManager.CastReleased -= OnCastReleased;
            skillManager.CastCancelled -= OnCastCancelled;
        }

        CharacterAnimBrain animBrain = ctx != null ? ctx.AnimBrain : null;
        if (animBrain != null)
            animBrain.SkillTimelineEventRaised -= OnSkillTimelineEventRaised;

        StateHub stateHub = ctx != null ? ctx.stateHub : null;
        if (stateHub != null)
            stateHub.StunStarted -= OnStunStarted;

        StaggerMeter staggerMeter = ctx != null ? ctx.StaggerMeter : null;
        if (staggerMeter != null)
            staggerMeter.StaggerStarted -= OnStaggerStarted;
    }

    void OnCastStarted(ActiveSkillCastInfo castInfo)
    {
        SkillDefinition skillDef = castInfo.SkillDef;
        if (castInfo.ExecutionKind == SkillExecutionKind.BasicMelee || !castInfo.IsValid || skillDef == null || !skillDef.ParryablePreCast)
        {
            ClearActiveCast("NonParryableCast");
            return;
        }

        activeCast = castInfo;
        activeSkillDef = skillDef;
        hasActiveParryableCast = true;
        preCastWindowOpen = false;

        LogFlow(
            $"cast tracked requestId={castInfo.RequestId} skill='{skillDef.name}' fallbackEnabled={skillDef.UseFallbackPreCastWindow} fallbackOpenNormalized={skillDef.FallbackPreCastOpenNormalized:0.###}");

        if (skillDef.UseFallbackPreCastWindow && skillDef.FallbackPreCastOpenNormalized <= 0.0001f)
            OpenPreCastWindow("FallbackStart");
    }

    void OnCastReleased(ActiveSkillCastInfo castInfo)
    {
        if (_hasReservation && _reservedCast.RequestId == castInfo.RequestId)
        {
            Debug.LogError(
                $"[PreCast.Target] invariant=SafetyHoldFailed requestId={castInfo.RequestId} reservationId={_reservationId} cast released while reserved",
                this);
            ReleaseHoldInternal();
            ClearReservationState();
        }

        if (!MatchesActiveCast(castInfo.RequestId))
            return;

        ClearActiveCast("CastReleased");
    }

    void OnCastCancelled(ActiveSkillCastInfo castInfo, SkillCastCancelReason reason)
    {
        LogFlow($"cast cancelled requestId={castInfo.RequestId} reason={reason}");

        if (_hasReservation && _reservedCast.RequestId == castInfo.RequestId)
        {
            ReleaseHoldInternal();
            ClearReservationState();
        }

        if (!MatchesActiveCast(castInfo.RequestId))
            return;

        ClearActiveCast($"CastCancelled:{reason}");
    }

    void OnSkillTimelineEventRaised(int requestId, CombatTimelineEventName eventName)
    {
        if (!MatchesActiveCast(requestId) || activeSkillDef == null)
            return;

        if (activeSkillDef.IsPreCastOpenEvent(eventName))
        {
            OpenPreCastWindow($"Timeline:{eventName}");
            return;
        }

        if (activeSkillDef.IsPreCastCloseEvent(eventName))
            ClosePreCastWindow($"Timeline:{eventName}");
    }

    void OnStunStarted()
    {
        if (!hasActiveParryableCast || activeSkillDef == null || !activeSkillDef.CancelPreCastOnStun)
            return;

        ctx?.SkillManager?.TryCancelActiveCast(SkillCastCancelReason.Stunned);
    }

    void OnStaggerStarted()
    {
        if (!hasActiveParryableCast || activeSkillDef == null || !activeSkillDef.CancelPreCastOnStagger)
            return;

        ctx?.SkillManager?.TryCancelActiveCast(SkillCastCancelReason.Staggered);
    }

    void OpenPreCastWindow(string source)
    {
        if (!hasActiveParryableCast || preCastWindowOpen)
            return;

        preCastWindowOpen = true;
        SpawnIndicator();
        SpawnParryWindowVfx();
        PreCastWindowOpened?.Invoke(activeCast);
        LogFlow($"window opened requestId={activeCast.RequestId} source={source}");
    }

    void ClosePreCastWindow(string source)
    {
        if (!preCastWindowOpen)
            return;

        preCastWindowOpen = false;
        DespawnIndicator();
        DespawnParryWindowVfx();
        PreCastWindowClosed?.Invoke(activeCast);
        LogFlow($"window closed requestId={activeCast.RequestId} source={source}");
    }

    void ClearActiveCast(string source)
    {
        if (hasActiveParryableCast)
            LogFlow($"cast cleared requestId={activeCast.RequestId} source={source}");

        ClosePreCastWindow(source);
        activeCast = default;
        activeSkillDef = null;
        hasActiveParryableCast = false;
    }

    bool MatchesActiveCast(int requestId)
    {
        return hasActiveParryableCast && requestId > 0 && activeCast.RequestId == requestId;
    }

    void SpawnIndicator()
    {
        if (activeIndicator != null || activeSkillDef == null || activeSkillDef.PreCastIndicatorPrefab == null)
            return;

        Transform anchor = indicatorAnchor != null ? indicatorAnchor : transform;
        activeIndicator = Instantiate(
            activeSkillDef.PreCastIndicatorPrefab,
            anchor.position,
            anchor.rotation,
            anchor);
    }

    void DespawnIndicator()
    {
        if (activeIndicator == null)
            return;

        Destroy(activeIndicator);
        activeIndicator = null;
    }

    void SpawnParryWindowVfx()
    {
        if (activeParryWindowVfx.IsValid || parryWindowVfxPrefab == null)
            return;

        Transform anchor = ResolveParryWindowVfxAnchor();
        Vector3 position = anchor.TransformPoint(parryWindowVfxLocalOffset);
        Quaternion rotation = ResolveParryWindowVfxRotation(anchor);
        Transform parent = parentParryWindowVfxToAnchor ? anchor : null;
        VfxSpawner spawner = VfxSpawner.Instance;

        activeParryWindowVfx = new VfxLease(spawner?.SpawnLoopingVfx(
            parryWindowVfxPrefab, position, rotation, parent, parryWindowVfxScale,
            followWithoutParent: allowParryWindowVfxParticlesToFinish));
    }

    void DespawnParryWindowVfx()
    {
        activeParryWindowVfx.Stop(allowParryWindowVfxParticlesToFinish, parryWindowVfxExtraLife);
        activeParryWindowVfx = default;
    }

    Transform ResolveParryWindowVfxAnchor()
    {
        if (parryWindowVfxAnchor != null)
            return parryWindowVfxAnchor;

        if (indicatorAnchor != null)
            return indicatorAnchor;

        return transform;
    }

    Quaternion ResolveParryWindowVfxRotation(Transform anchor)
    {
        Quaternion baseRotation = useAnchorRotationForParryWindowVfx && anchor != null
            ? anchor.rotation
            : Quaternion.identity;

        return baseRotation * Quaternion.Euler(parryWindowVfxRotationEuler);
    }

    void LogFlow(string message, bool warning = false, bool force = false)
    {
        if (!logPreCastFlow && !force)
            return;

        string formatted = $"[PreCast.Target] {message}";
        if (warning)
            Debug.LogWarning(formatted, this);
        else
            Debug.Log(formatted, this);
    }

    static string ResolveName(GameObject source)
    {
        return source != null ? source.name : "<none>";
    }
}
