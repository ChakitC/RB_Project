using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DashSystem : MonoBehaviour
{
    [Header("Ref")]
    [SerializeField] private Transform actorRoot;
    [SerializeField] private CombatEventBus combatEventBus;

    [Header("Config")]
    [Tooltip("ค่าจูน dash ทั้งหมด จำเป็นต้องมี ไม่งั้น dash จะไม่ทำงาน")]
    [SerializeField] private DashSetting dashSetting;

    LayerMask _origCCExclude;
    LayerMask _origRBExclude;
    bool _collisionExcludeCaptured;
    bool _dashIframeActive;

    CharacteContext ctx;
    Vector3 lastMoveDir = Vector3.forward;
    bool isDashing;
    const int MaxConsecutiveDashes = 2;
    const float DashChainUnlockProgress = 0.6f;
    float dashProgress;
    int consecutiveDashes;
    float dashChainResetRemaining;
    int _dashInvincibilityToken;
    int _perfectDodgeSlowHandle;
    bool _perfectDodgeTriggeredThisDash;
    public ulong ExecutionId { get; private set; }
    readonly HashSet<string> _consumedPerfectDodgeAttackIds = new();
    Bounds _dashStartBody;
    Vector3 _dashStartPosition;
    internal Vector3 DashDisplacement => ActorRoot.position - _dashStartPosition;
    readonly Collider[] _perfectDodgeThreatHits = new Collider[24];
    Vector3 _lastDashDirection = Vector3.forward;
    Vector3 _planarVelocity;
    Vector3 _velocityPosition;
    int _velocityFrame = -10;

    Coroutine _dashRoutine;
    Coroutine _invincibleRoutine;
    readonly Dictionary<int, int> _externalCollisionIgnoreMasks = new();
    int _nextExternalCollisionIgnoreToken = 1;

    public bool IsDashing => isDashing;
    public bool IsDashChainBlocked =>
        (isDashing && dashProgress < DashChainUnlockProgress) ||
        (consecutiveDashes >= MaxConsecutiveDashes && (isDashing || dashChainResetRemaining > 0f));
    public bool TryGetPlanarVelocity(out Vector3 velocity)
    {
        velocity = _planarVelocity;
        return isDashing && Time.frameCount - _velocityFrame <= 1 &&
            Vector3.ProjectOnPlane(ActorRoot.position - _velocityPosition, Vector3.up).sqrMagnitude <= 0.01f;
    }
    public event Action ActivityChanged;
    public event Action<Vector3> DashCompleted;
    public event Action DashCanceled;
    void SetDashing(bool value)
    {
        if (isDashing == value) return;
        isDashing = value;
        if (!value) { dashProgress = 0f; _planarVelocity = Vector3.zero; _velocityFrame = -10; }
        ActivityChanged?.Invoke();
    }
    public bool IsPerfectDodgeWindowActive => _dashInvincibilityToken != 0;
    public Func<Vector3, float, float, bool> PerfectDodgeHandler;
    Transform ActorRoot => actorRoot ? actorRoot : transform;

    void Awake()
    {
        ResolveReferences();
    }

    void ResolveReferences()
    {
        if (!actorRoot)
        {
            CharacteContext parentContext = GetComponentInParent<CharacteContext>();
            actorRoot = parentContext ? parentContext.transform : transform;
        }

        ctx = actorRoot.GetComponent<CharacteContext>();
        if (ctx == null)
            ctx = GetComponentInParent<CharacteContext>();

        ctx?.ResolveReferences();
        ctx?.EnsureMovementMotor();

        if (!combatEventBus)
            combatEventBus = ctx != null ? ctx.CombatEventBus : null;
        if (!combatEventBus)
            combatEventBus = actorRoot.GetComponent<CombatEventBus>();
        if (!combatEventBus)
            combatEventBus = GetComponentInParent<CombatEventBus>();

        if (ctx != null)
        {
            if (ctx.DashSystem == null)
                ctx.DashSystem = this;

            lastMoveDir = ActorRoot.forward;
        }
    }

    void Start()
    {
        if (ctx == null || ctx.rb == null)
            return;
    }

    void Update()
    {
        if (isDashing || consecutiveDashes == 0) return;
        dashChainResetRemaining = Mathf.Max(0f, dashChainResetRemaining - ActorDeltaTime);
        if (dashChainResetRemaining <= 0f) consecutiveDashes = 0;
    }

    void BeginDashChainRecovery()
    {
        dashChainResetRemaining = Mathf.Max(0.01f, dashSetting != null ? dashSetting.dashChainResetDelay : 0.3f);
    }

    void OnDisable()
    {
        DashCanceled?.Invoke();
        if (_dashRoutine != null)
        {
            StopCoroutine(_dashRoutine);
            _dashRoutine = null;
        }

        if (_invincibleRoutine != null)
        {
            StopCoroutine(_invincibleRoutine);
            _invincibleRoutine = null;
        }

        StopPerfectDodgeSlow();
        ResetPerfectDodgeWindow();

        ClearCollisionIgnoreRequests();

        ReleaseDashInvincibility();

        consecutiveDashes = 0;
        dashChainResetRemaining = 0f;
        SetDashing(false);
    }

    public void StartDashIframe()
    {
        if (ctx == null || ctx.rb == null || _dashIframeActive)
            return;

        _dashIframeActive = true;
        RefreshCollisionIgnoreState();
    }

    public void EndDashIframe()
    {
        if (ctx == null || ctx.rb == null || !_dashIframeActive)
            return;

        _dashIframeActive = false;
        RefreshCollisionIgnoreState();
    }

    public int AcquireExternalCollisionIgnoreToken(LayerMask excludeMask)
    {
        if (ctx == null || ctx.rb == null || excludeMask.value == 0)
            return 0;

        int token = _nextExternalCollisionIgnoreToken++;
        _externalCollisionIgnoreMasks[token] = excludeMask.value;
        RefreshCollisionIgnoreState();
        return token;
    }

    public void ReleaseExternalCollisionIgnoreToken(int token)
    {
        if (token <= 0)
            return;

        if (_externalCollisionIgnoreMasks.Remove(token))
            RefreshCollisionIgnoreState();
    }

    public void CancelDash()
    {
        DashCanceled?.Invoke();
        if (_dashRoutine != null)
        {
            StopCoroutine(_dashRoutine);
            _dashRoutine = null;
        }

        if (_invincibleRoutine != null)
        {
            StopCoroutine(_invincibleRoutine);
            _invincibleRoutine = null;
        }

        EndDashIframe();
        StopPerfectDodgeSlow();
        ResetPerfectDodgeWindow();
        ReleaseDashInvincibility();

        // An interruption is not a fresh two-Dash budget. Repeated cancellation
        // while idle must not keep extending recovery either.
        if (isDashing) BeginDashChainRecovery();
        SetDashing(false);
    }

    bool startingDash;
    public bool TryDash()
    {
        if (startingDash) return false;
        startingDash = true;
        try { return TryDashCore(); }
        finally { startingDash = false; }
    }

    bool TryDashCore()
    {
        if (!isActiveAndEnabled || ctx == null || ctx.stateHub == null || ctx.cc == null ||
            ctx.StaminaSystem == null || IsDashChainBlocked)
            return false;

        var admission = ctx.stateHub.GetAdmission(CharacterAction.Dash);
        if (!admission.Allowed) return false;
        if (!ctx.CanStandForDash()) return false;

        if (dashSetting == null)
        {
            Debug.LogError($"[DashSystem] {name} ไม่ได้ assign DashSetting จึง dash ไม่ได้", this);
            return false;
        }

        if (!ctx.StaminaSystem.CanSpend(dashSetting.dashCost))
        {
            Debug.Log("Not enough staminaSystem");
            return false;
        }

        Vector2 input = ctx.moveInput;
        Transform cam = GameplayCameraDirector.OutputCamera ? GameplayCameraDirector.OutputCamera.transform : null;
        Transform root = ActorRoot;

        Vector3 camFwd = cam ? cam.forward : root.forward;
        Vector3 camRight = cam ? cam.right : root.right;
        camFwd.y = 0f;
        camRight.y = 0f;

        if (camFwd.sqrMagnitude > 0.0001f) camFwd.Normalize();
        else camFwd = root.forward;

        if (camRight.sqrMagnitude > 0.0001f) camRight.Normalize();
        else camRight = root.right;

        Vector3 inputDirWorld = camRight * input.x + camFwd * input.y;
        Vector3 dashDir = inputDirWorld.sqrMagnitude > 0.001f ? inputDirWorld : lastMoveDir;
        if (dashDir.sqrMagnitude < 0.001f)
            dashDir = root.forward;
        dashDir.Normalize();
        Vector3 dashDirLocalBeforeTurn = root.InverseTransformDirection(dashDir);

        float radius = ctx.cc.radius;
        float height = ctx.cc.height;

        Vector3 center = ctx.cc.transform.TransformPoint(ctx.cc.center);
        float capsuleHalfLine = Mathf.Max(0f, height * 0.5f - radius);
        Vector3 p1 = center + Vector3.up * capsuleHalfLine;
        Vector3 p2 = center - Vector3.up * capsuleHalfLine;

        float maxDist = dashSetting.dashDistance;
        if (Physics.CapsuleCast(p1, p2, radius, dashDir, out var hit, dashSetting.dashDistance, dashSetting.obstacleMask, QueryTriggerInteraction.Ignore))
            maxDist = Mathf.Max(0f, hit.distance - 0.05f);

        if (maxDist <= 0.01f)
            return false;

        if (!ctx.StaminaSystem.Spend(dashSetting.dashCost))
            return false;

        ctx.stateHub.ApplyAcceptedAction(admission);
        ctx.PrepareForAcceptedDash();

        // Commit the follow-up only after admission, clearance and stamina pass.
        // Keep collision ownership continuous and do not emit DashCompleted:
        // held Dash may enter Sprint only after the replacement actually ends.
        if (_dashRoutine != null)
        {
            StopCoroutine(_dashRoutine);
            _dashRoutine = null;
        }
        if (!isDashing && dashChainResetRemaining <= 0f) consecutiveDashes = 0;
        consecutiveDashes++;
        dashChainResetRemaining = 0f;
        _lastDashDirection = dashDir;
        if (inputDirWorld.sqrMagnitude > 0.001f) lastMoveDir = dashDir;

        if (!ShouldUseBackwardDashAnimation(dashDirLocalBeforeTurn))
            FaceDashDirection(dashDir);
        _dashStartBody = ctx.cc.bounds;
        _dashStartPosition = ActorRoot.position;
        StartDashIframe();
        _consumedPerfectDodgeAttackIds.Clear();
        _perfectDodgeTriggeredThisDash = false;
        ExecutionId = CombatEventBus.NextAttackExecutionId();

        dashProgress = 0f;
        isDashing = true;
        _planarVelocity = Vector3.zero;
        _velocityFrame = -10;
        _dashRoutine = StartCoroutine(DashRoutine(dashDir, maxDist));
        ActivityChanged?.Invoke();
        ctx.stateHub?.ReportDashStarted(dashSetting.dashDuration, dashDir);
        PublishDashEvent(PassiveEventType.DashStarted, dashSetting.dashDuration);

        return true;
    }

    public bool TryRegisterPerfectDodge(in PassiveEventContext preventedContext)
    {
        return preventedContext.Type == PassiveEventType.DamagePrevented && RegisterPerfectDodge(preventedContext);
    }

    // The player may already be clear of the shot, or ignoring its physics layer.
    // Test both the vacated capsule and the body moving through the shot.
    internal bool CrossesDashingBody(Vector3 from, Vector3 to, Vector3 previousDisplacement, float shotRadius)
    {
        if (!IsPerfectDodgeWindowActive) return false;
        return IntersectsDashCapsule(from, to, shotRadius) ||
            IntersectsDashCapsule(from - previousDisplacement, to - DashDisplacement, shotRadius);
    }

    bool IntersectsDashCapsule(Vector3 from, Vector3 to, float shotRadius)
    {
        Vector3 extents = _dashStartBody.extents;
        float bodyRadius = Mathf.Max(extents.x, extents.z);
        if (bodyRadius <= 0f) return false;
        Vector3 start = from - _dashStartBody.center;
        Vector3 travel = to - from;
        float lengthSq = travel.sqrMagnitude;
        if (lengthSq < 1e-10f) return false;
        float halfSpine = Mathf.Max(0f, extents.y - bodyRadius);
        float radiusSq = (bodyRadius + shotRadius) * (bodyRadius + shotRadius);

        // The closest pair is on the cylindrical side or one of the two end caps.
        Vector3 planarTravel = Vector3.ProjectOnPlane(travel, Vector3.up);
        if (planarTravel.sqrMagnitude > 0f)
        {
            float t = Mathf.Clamp01(-Vector3.Dot(start, planarTravel) / planarTravel.sqrMagnitude);
            Vector3 nearest = start + t * travel;
            if (Mathf.Abs(nearest.y) <= halfSpine && nearest.x * nearest.x + nearest.z * nearest.z <= radiusSq)
                return true;
        }
        else if (Mathf.Min(start.y, start.y + travel.y) <= halfSpine &&
                 Mathf.Max(start.y, start.y + travel.y) >= -halfSpine)
            return start.x * start.x + start.z * start.z <= radiusSq;

        bool HitsCap(float y)
        {
            Vector3 offset = start - Vector3.up * y;
            float t = Mathf.Clamp01(-Vector3.Dot(offset, travel) / lengthSq);
            return (offset + travel * t).sqrMagnitude <= radiusSq;
        }
        return HitsCap(halfSpine) || HitsCap(-halfSpine);
    }

    internal bool RegisterPerfectDodge(in PassiveEventContext preventedContext)
    {
        if (!IsPerfectDodgeWindowActive)
            return false;

        if (!string.IsNullOrWhiteSpace(preventedContext.AttackId) &&
            !_consumedPerfectDodgeAttackIds.Add(preventedContext.AttackId))
            return false;

        if (combatEventBus != null)
        {
            var dodgeContext = combatEventBus.CreateChildContext(
                preventedContext,
                PassiveEventType.PerfectDodge,
                preventedContext.Source,
                ResolveActorGameObject(),
                preventedContext.EventSourceId,
                preventedContext.AttackId,
                preventedContext.Value,
                preventedContext.Origin,
                preventedContext.OriginPassiveId,
                preventedContext.OriginRuleId,
                metadata: preventedContext.Metadata.WithDashExecution(ExecutionId));

            combatEventBus.Publish(dodgeContext);
        }

        TriggerPerfectDodgeSlow();
        return true;
    }

    IEnumerator DashRoutine(Vector3 dir, float dist)
    {
        float dashDuration = Mathf.Max(0.01f, dashSetting.dashDuration);
        float speed = dist <= 0f ? 0f : dist / dashDuration;
        // A previous dash's i-frames can outlast its movement. Replace their timer
        // so it cannot release the new dash's invincibility early.
        if (_invincibleRoutine != null)
            StopCoroutine(_invincibleRoutine);
        ReleaseDashInvincibility();
        _invincibleRoutine = StartCoroutine(InvincibleTimer(dashSetting.dashInvincibleTime));

        float t = 0f;
        while (t < dashDuration)
        {
            float dt = ActorDeltaTime;

            Vector3 applied = ctx.MovementMotor.Move(dir * speed * dt, CharacterMovementSettings.Default);
            _planarVelocity = dt > 0f ? Vector3.ProjectOnPlane(applied, Vector3.up) / dt : Vector3.zero;
            _velocityFrame = Time.frameCount;
            _velocityPosition = ActorRoot.position;
            t += dt;
            // Follow the movement's actor clock, including slow motion and pause.
            dashProgress = Mathf.Clamp01(t / dashDuration);
            yield return null;
        }

        EndDashIframe();
        _dashRoutine = null;
        BeginDashChainRecovery();
        SetDashing(false);
        PublishDashEvent(PassiveEventType.DashEnded, 0f);
        DashCompleted?.Invoke(dir);
    }

    IEnumerator InvincibleTimer(float time)
    {
        AcquireDashInvincibility();

        float remaining = time;
        while (remaining > 0f)
        {
            TryDetectPerfectDodgeThreat();
            yield return null;
            remaining -= ActorDeltaTime;
        }

        ReleaseDashInvincibility();
        _invincibleRoutine = null;
    }

    void TryDetectPerfectDodgeThreat()
    {
        if (_perfectDodgeTriggeredThisDash || !IsPerfectDodgeWindowActive || ctx == null || ctx.cc == null)
            return;

        if (dashSetting == null || dashSetting.perfectDodgeThreatLayers.value == 0)
            return;

        float radius = ctx.cc.radius + dashSetting.perfectDodgeThreatScanPadding;
        float height = ctx.cc.height;
        Vector3 center = ctx.cc.transform.TransformPoint(ctx.cc.center);
        float capsuleHalfLine = Mathf.Max(0f, height * 0.5f - ctx.cc.radius);
        Vector3 p1 = center + Vector3.up * capsuleHalfLine;
        Vector3 p2 = center - Vector3.up * capsuleHalfLine;

        int count = Physics.OverlapCapsuleNonAlloc(
            p1,
            p2,
            radius,
            _perfectDodgeThreatHits,
            dashSetting.perfectDodgeThreatLayers,
            QueryTriggerInteraction.Collide);

        Transform actorRootTransform = ActorRoot.root;
        for (int i = 0; i < count; i++)
        {
            Collider hit = _perfectDodgeThreatHits[i];
            _perfectDodgeThreatHits[i] = null;
            if (hit == null)
                continue;

            // Targeted skill shots resolve from their traveled path and damage attack ID.
            if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent(out Projectile shot) &&
                shot.TracksDodgeFor(this))
                continue;

            Transform hitRoot = hit.attachedRigidbody != null
                ? hit.attachedRigidbody.transform.root
                : hit.transform.root;

            if (hitRoot == null || hitRoot == actorRootTransform)
                continue;

            if (!IsValidPerfectDodgeThreat(hitRoot))
                continue;

            if (!TryPublishExternalPerfectDodge(hitRoot.gameObject))
                continue;

            TriggerPerfectDodgeSlow();
            return;
        }
    }

    static bool IsValidPerfectDodgeThreat(Transform threatRoot)
    {
        var threatContext = threatRoot.GetComponentInChildren<CharacteContext>(true);
        if (threatContext == null)
            return true;

        HealthSystem threatHealth = threatContext.HealthSystem;
        return threatHealth == null || threatHealth.IsAlive;
    }

    bool TryPublishExternalPerfectDodge(GameObject source)
    {
        string attackId = source != null ? $"dash-threat:{source.GetInstanceID()}" : null;
        if (!string.IsNullOrWhiteSpace(attackId) && !_consumedPerfectDodgeAttackIds.Add(attackId))
            return false;

        if (combatEventBus == null)
            return true;

        var dodgeContext = combatEventBus.CreateExternalContext(
            PassiveEventType.PerfectDodge,
            source,
            ResolveActorGameObject(),
            "dash:threat-scan",
            attackId,
            0f);

        combatEventBus.Publish(dodgeContext);
        return true;
    }

    void TriggerPerfectDodgeSlow()
    {
        if (_perfectDodgeTriggeredThisDash || dashSetting == null)
            return;

        _perfectDodgeTriggeredThisDash = true;

        // กระสุนฟรีเป็นรางวัลเฉพาะตัว ไม่ได้ไปยุ่งกับจอ ใครหลบได้ก็ได้ไป
        ctx?.WeaponSystem?.GrantFreeAmmo(dashSetting.perfectDashFreeAmmoDuration);

        // ส่วนที่เหลือกระทบจอของผู้เล่นทั้งจอ จึงเปิดเฉพาะตัวที่ตั้งใจให้เปิด
        if (!dashSetting.playsPerfectDodgeFeedback)
            return;

        if (dashSetting.perfectDashCue != null)
            AudioService.Instance.PlayAtPosition(dashSetting.perfectDashCue, ActorRoot.position);

        if (dashSetting.perfectDodgeBurstPrefab != null)
            VfxSpawner.Instance.SpawnVfx(dashSetting.perfectDodgeBurstPrefab,
                ActorRoot.position, Quaternion.identity, parent: ActorRoot, useWorldTimeScale: false);

        float slowScale = dashSetting.perfectDashSlowScale;
        float slowDuration = dashSetting.perfectDashSlowDuration;

        // ห้ามเรียก StartSlow ด้วย duration <= 0 เพราะมันจะไปสั่ง StopSlow ดับสโลว์ของคนอื่นทิ้ง
        if (slowDuration > 0f)
        {
            _perfectDodgeSlowHandle = TimeSlowManager.Instance.StartSlow(
                slowScale, slowDuration, dashSetting.perfectDashSlowShape, dashSetting.worldSlowVisual);
        }

        if (!dashSetting.playsPerfectDodgeFullscreenEffect)
            return;

        bool handled = PerfectDodgeHandler != null &&
            PerfectDodgeHandler(_lastDashDirection, slowDuration, slowScale);

        if (!handled)
            PerfectDashScreenFx.Instance?.Play(_lastDashDirection, slowDuration, slowScale);
    }

    void RefreshCollisionIgnoreState()
    {
        if (ctx == null || ctx.rb == null)
            return;

        int activeMaskBits = ResolveActiveCollisionIgnoreMaskBits();
        if (activeMaskBits == 0)
        {
            RestoreCapturedCollisionIgnoreState();
            return;
        }

        CaptureCollisionIgnoreState();

        ctx.rb.excludeLayers = _origRBExclude | (LayerMask)activeMaskBits;
        if (ctx.cc != null)
            ctx.cc.excludeLayers = _origCCExclude | (LayerMask)activeMaskBits;
    }

    void CaptureCollisionIgnoreState()
    {
        if (_collisionExcludeCaptured || ctx == null || ctx.rb == null)
            return;

        _origRBExclude = ctx.rb.excludeLayers;
        if (ctx.cc != null)
            _origCCExclude = ctx.cc.excludeLayers;

        _collisionExcludeCaptured = true;
    }

    void RestoreCapturedCollisionIgnoreState()
    {
        if (!_collisionExcludeCaptured || ctx == null || ctx.rb == null)
            return;

        ctx.rb.excludeLayers = _origRBExclude;
        if (ctx.cc != null)
            ctx.cc.excludeLayers = _origCCExclude;

        _collisionExcludeCaptured = false;
    }

    int ResolveActiveCollisionIgnoreMaskBits()
    {
        int bits = _dashIframeActive && dashSetting != null ? dashSetting.dashIFrameExclude.value : 0;

        foreach (var pair in _externalCollisionIgnoreMasks)
            bits |= pair.Value;

        return bits;
    }

    void ClearCollisionIgnoreRequests()
    {
        _dashIframeActive = false;
        _externalCollisionIgnoreMasks.Clear();
        RestoreCapturedCollisionIgnoreState();
    }

    void FaceDashDirection(Vector3 dashDir)
    {
        dashDir.y = 0f;
        if (dashDir.sqrMagnitude <= 0.0001f)
            return;

        ActorRoot.rotation = Quaternion.LookRotation(dashDir.normalized, Vector3.up);
    }

    bool ShouldUseBackwardDashAnimation(Vector3 dashDirLocal)
    {
        Vector2 localPlanar = new Vector2(dashDirLocal.x, dashDirLocal.z);
        if (localPlanar.sqrMagnitude <= 0.0001f)
            return false;

        return localPlanar.y < 0f && Mathf.Abs(localPlanar.y) >= Mathf.Abs(localPlanar.x);
    }

    void PublishDashEvent(PassiveEventType eventType, float value)
    {
        if (combatEventBus == null || eventType == PassiveEventType.None)
            return;

        var dashContext = combatEventBus.CreateExternalContext(
            eventType,
            ResolveActorGameObject(),
            null,
            "dash",
            null,
            value);

        combatEventBus.Publish(dashContext);
    }

    GameObject ResolveActorGameObject()
    {
        if (ctx != null)
            return ctx.gameObject;

        Transform root = ActorRoot;
        return root ? root.gameObject : gameObject;
    }

    void ResetPerfectDodgeWindow()
    {
        _perfectDodgeSlowHandle = 0;
        _perfectDodgeTriggeredThisDash = false;
        _consumedPerfectDodgeAttackIds.Clear();
    }

    float ActorDeltaTime =>
        ctx == null || ctx.UsesWorldSlow
            ? TimeSlowManager.Instance.WorldDeltaTime
            : Time.deltaTime;

    void AcquireDashInvincibility()
    {
        if (_dashInvincibilityToken != 0 || ctx == null || ctx.HealthSystem == null)
            return;

        _dashInvincibilityToken = ctx.HealthSystem.AcquireInvincibilityToken();
    }

    void ReleaseDashInvincibility()
    {
        if (_dashInvincibilityToken == 0)
            return;

        if (ctx != null && ctx.HealthSystem != null)
            ctx.HealthSystem.ReleaseInvincibilityToken(_dashInvincibilityToken);

        _dashInvincibilityToken = 0;
    }

    void StopPerfectDodgeSlow()
    {
        if (_perfectDodgeSlowHandle == 0)
            return;

        TimeSlowManager.Instance.StopSlow(_perfectDodgeSlowHandle);
        _perfectDodgeSlowHandle = 0;
    }
}
