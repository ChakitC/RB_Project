using System;
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(WeaponAffixRuntimeController))]
[RequireComponent(typeof(WeaponUpgradeRuntimeController))]
public class WeaponSystem : MonoBehaviour
{
    const float StatsHubProbeIntervalSeconds = 0.2f;

    [Header("Refs")]
    public CharacteContext ctx;
    [SerializeField] private StatsHub statsHub;
    [SerializeField] private StatusEffectController statusEffectController;
    [SerializeField] private CombatEventBus combatEventBus;
    [SerializeField] private WeaponAffixRuntimeController affixRuntimeController;

    public ProjectileConfig projectileConfig;
    public GameObject projectilePrefab;

    [SerializeField] private GunConfig currentWeapon;
    [SerializeField] private WeaponInstanceData currentWeaponInstance;

    public GunConfig CurrentWeapon => currentWeapon;
    public WeaponInstanceData CurrentWeaponInstance => currentWeaponInstance;

    [Header("WeaponStats (debug/inspector)")]
    private Transform firePoint;
    private WeaponMuzzleBinding muzzleBinding;
    public WeaponType gunType;
    public float damage = 0f;
    public float fireRate = 0f;
    public int magazine = 0;
    public int maxMagazine = 0;
    public int reserveAmmo = 0;
    public int maxReserveAmmo = 0;
    public bool infiniteReserveAmmo = false;
    public float reloadTime = 0f;
    public float critRate = 0f;
    public float critMultiplier = 1f;
    public bool magazineRelode = false;
    [InspectorName("Stability (%)")]
    public float stability = 0f;
    public bool autoloader;
    public float bulletSpeed = 20f;
    public float staggerPower = 0f;

    public bool isAiming = false;

    public bool IsReloading => isReloading;
    public bool CanInterruptReloadWithFire =>
        isReloading && currentWeapon != null && shootInterruptsReload && magazine > 0;
    public bool IsFiringHeld => _isFiringHeld;
    public FiringMode CurrentFiringMode => firingMode;
    public bool CanFire => !isReloading && magazine > 0 && GetWeaponTime() >= nextFireTime;
    public bool IsAiming => isAiming;
    public Transform FirePoint => firePoint;
    public float Damage => damage;
    public int CurrentAmmo => magazine;
    public int MagazineSize => MaxMagazine;
    public int CurrentReserveAmmo => HasInfiniteReserveAmmo ? -1 : reserveAmmo;
    public int ReserveAmmoSize => HasInfiniteReserveAmmo ? -1 : MaxReserveAmmo;
    public bool HasInfiniteReserveAmmo =>
        currentWeapon != null &&
        (currentWeapon.infiniteReserveAmmo || (ctx != null && ctx.ForceInfiniteReserveAmmo));
    public bool HasReserveAmmo => HasInfiniteReserveAmmo || reserveAmmo > 0;
    public bool IsMagazineEmpty => magazine <= 0;
    public bool IsOutOfAmmo => magazine <= 0 && !HasReserveAmmo;
    public bool CanReload => !isReloading && currentWeapon != null && magazine < MaxMagazine && HasReserveAmmo;
    public bool IsFreeAmmoActive => ammoState.IsFreeAmmoActive;
    public float FreeAmmoRemaining => ammoState.FreeAmmoRemaining;
    public float CurrentSpreadDegrees => ResolveCurrentSpreadDegrees();

    public event Action<int, int, int, bool> AmmoChanged;
    public event Action<WeaponRuntimeState> RuntimeStateChanged;
    public WeaponRuntimeState RuntimeState => new(currentWeapon, isReloading, _isFiringHeld, IsFiringActivity, magazine, reserveAmmo, CanInterruptReloadWithFire, firingMode);
    WeaponRuntimeState publishedRuntimeState;
    int stateChangeDepth;
    bool publishingRuntimeState;

    readonly struct StateChangeScope : IDisposable
    {
        readonly WeaponSystem owner;
        public StateChangeScope(WeaponSystem owner) { this.owner = owner; owner.stateChangeDepth++; }
        public void Dispose() { owner.stateChangeDepth--; owner.PublishRuntimeState(); }
    }

    StateChangeScope BeginStateChange() => new(this);

    void PublishRuntimeState()
    {
        if (stateChangeDepth != 0 || publishingRuntimeState) return;
        publishingRuntimeState = true;
        try
        {
            // A subscriber may stop firing. Publish its committed result after the current notification.
            while (!publishedRuntimeState.Equals(RuntimeState))
            {
                publishedRuntimeState = RuntimeState;
                CharacterStateNotifications.Publish(RuntimeStateChanged, publishedRuntimeState);
            }
        }
        finally { publishingRuntimeState = false; }
    }

    IEnumerator RunStatefulRoutine(IEnumerator routine)
    {
        try
        {
            while (true)
            {
                bool more;
                using (BeginStateChange()) more = routine.MoveNext();
                if (!more) yield break;
                yield return routine.Current;
            }
        }
        finally { (routine as IDisposable)?.Dispose(); }
    }

    public bool RestoreMagazineFromAffix(int amount) => RestoreMagazineFromPassive(amount) > 0;

    public int RestoreMagazineFromPassive(int amount)
    {
        using (BeginStateChange())
        {
            SyncAmmoStateFromMirrors();
            int before = magazine;
            if (!ammoState.RestoreMagazine(Mathf.Max(0, amount), false)) return 0;
            SyncAmmoMirrorsFromState();
            int restored = Mathf.Max(0, magazine - before);
            SyncWeaponInstanceState();
            UpdateAmmoUI();
            return restored;
        }
    }

    public int TransferReserveToMagazine(int amount)
    {
        using (BeginStateChange())
        {
            if (currentWeapon == null || amount <= 0) return 0;
            RefreshDerivedStatsIfDirty(forceStatsHubProbe: true);
            SyncAmmoStateFromMirrors();
            int requested = Mathf.Min(amount, Mathf.Max(0, MaxMagazine - magazine));
            int actual = ammoState.ConsumeReserveAmmo(requested);
            if (actual <= 0) return 0;
            ammoState.AddMagazineAmmo(actual);
            SyncAmmoMirrorsFromState();
            SyncWeaponInstanceState();
            UpdateAmmoUI();
            return actual;
        }
    }

    bool _isFiringHeld;
    readonly WeaponAmmoState ammoState = new();
    readonly WeaponProjectileSpawner projectileSpawner = new();

    float spreadBloom;


    bool reloadPerBullet = true;
    float startInsertDelay = 0f;
    float reloadSpeedSnapshot = 1f;
    float perBulletInsertTime = 0f;
    float endInsertDelay = 0f;
    bool shootInterruptsReload = true;
    Coroutine reloadRoutine;
    AudioHandle reloadAudioHandle;
    readonly WeaponReloadController reloadController = new();

    [Header("Burst Settings")]
    public int burstCount = 0;
    public float burstInterval = 0f;

    Coroutine burstCo;

    public bool IsBursting => isBursting;
    public bool IsFiringActivity =>
        (firingMode == FiringMode.Auto && isFiring) ||
        (firingMode == FiringMode.Burst && isBursting);

    public bool isFiring;

    float nextFireTime;
    bool isReloading;
    bool isBursting;
    bool derivedStatsDirty = true;
    GunConfig derivedStatsWeapon;
    WeaponStatSnapshot statSnapshot;
    StatsHub subscribedStatsHub;
    int observedStatsHubRevision = -1;
    float nextStatsHubProbeTime;

    FiringMode firingMode = FiringMode.Auto;
    readonly WeaponFireController fireController = new();
    readonly WeaponRuntimeEffectDispatcher runtimeEffectDispatcher = new();

    void Awake()
    {
        ResolveReferences();

        if (!currentWeapon && ctx) currentWeapon = ctx.currentWeapon;


    }

    void OnEnable()
    {
        ResolveReferences();
        nextStatsHubProbeTime = 0f;
        MarkDerivedStatsDirty();
        ctx?.Visual?.RebindWeaponFirePoint();
    }

    void ResolveReferences()
    {
        if (!ctx)
            ctx = GetComponent<CharacteContext>();

        if (!ctx)
            ctx = GetComponentInParent<CharacteContext>();

        ctx?.ResolveReferences();

        Transform ownerRoot = ctx ? ctx.transform : transform.root;

        if (!statsHub)
            statsHub = ctx != null ? ctx.StatsHub : null;

        if (!statsHub)
            statsHub = GetComponent<StatsHub>();

        if (!statsHub && ctx)
            statsHub = ctx.StatsHub;

        if (!statsHub && ownerRoot)
            statsHub = ownerRoot.GetComponentInChildren<StatsHub>(true);

        if (!statusEffectController)
            statusEffectController = GetComponent<StatusEffectController>();

        if (!statusEffectController && ownerRoot)
            statusEffectController = ownerRoot.GetComponentInChildren<StatusEffectController>(true);

        if (!combatEventBus)
            combatEventBus = GetComponent<CombatEventBus>();

        if (!combatEventBus && ctx)
            combatEventBus = ctx.CombatEventBus;

        if (!combatEventBus && ownerRoot)
            combatEventBus = ownerRoot.GetComponentInChildren<CombatEventBus>(true);

        SubscribeToStatsHub(statsHub);

        if (!affixRuntimeController)
            affixRuntimeController = GetComponent<WeaponAffixRuntimeController>();

        if (Application.isPlaying && GetComponentInChildren<WeaponUpgradeRuntimeController>(true) == null)
            gameObject.AddComponent<WeaponUpgradeRuntimeController>();

        if (ctx != null && ctx.WeaponSystem != this)
            ctx.WeaponSystem = this;

        RebuildRuntimeEffectHandlers();
    }

    // Equipment may install the shared event module lazily on older actor prefabs.
    public void RefreshPassiveEventReference() => combatEventBus = ctx != null ? ctx.CombatEventBus : null;

    bool warnedMissingLaunchBinding;

    public bool BindFirePoint(Transform value)
    {
        firePoint = null;
        muzzleBinding = null;
        warnedMissingLaunchBinding = false;
        if (value == null) return false;
        WeaponMuzzleBinding binding = value.GetComponentInParent<WeaponMuzzleBinding>(true);
        if (binding == null || !binding.IsValid || binding.FirePoint != value ||
            (ctx != null && !value.IsChildOf(ctx.transform)))
        {
            Debug.LogError("WeaponSystem: muzzle must be explicitly bound on this actor's weapon model.", this);
            return false;
        }
        firePoint = value;
        muzzleBinding = binding;
        return true;
    }

    void Start()
    {
        Equip(currentWeapon, currentWeaponInstance);
        UpdateAmmoUI();
    }

    public void Equip(GunConfig weapon)
    {
        Equip(weapon, currentWeaponInstance);
    }

    public void Equip(GunConfig weapon, WeaponInstanceData instance)
    {
        using (BeginStateChange())
        {
            var previousWeapon = currentWeapon;

            if (weapon != null && instance == null && TryGetEquipmentInstanceForWeapon(weapon, out WeaponInstanceData equipmentInstance))
                instance = equipmentInstance;

            SyncWeaponInstanceState();
            StopWeaponActivity(clearHeld: true, stopReloadAnim: true, syncInstance: false);

            BindFirePoint(null);
            currentWeapon = weapon;
            currentWeaponInstance = instance;
            MarkDerivedStatsDirty();

            if (ctx != null)
                ctx.currentWeapon = currentWeapon;

            if (!currentWeapon)
            {
                ClearWeaponState();
                return;
            }

            gunType = currentWeapon.WeaponType;
            firingMode = currentWeapon.firingModes;

            reloadTime = currentWeapon.reloadTime;
            magazineRelode = currentWeapon.magazineReload;
            autoloader = currentWeapon.autoloader;

            reloadPerBullet = currentWeapon.reloadPerBullet;
            startInsertDelay = currentWeapon.startInsertDelay;
            perBulletInsertTime = currentWeapon.perBulletInsertTime;
            endInsertDelay = currentWeapon.endInsertDelay;
            shootInterruptsReload = currentWeapon.shootInterruptsReload;


            burstCount = currentWeapon.burstCount;
            burstInterval = currentWeapon.burstInterval;

            projectilePrefab = currentWeapon.BulletPrefab;
            TryResolveProjectilePrefab(projectilePrefab, out _);

            NotifyRuntimeEffectHandlersWeaponEquipped();
            statsHub?.MarkDirty();
            RefreshDerivedStats();
            ammoState.Equip(currentWeapon, currentWeaponInstance, MaxMagazine, MaxReserveAmmo, HasInfiniteReserveAmmo);
            SyncAmmoMirrorsFromState();
            SyncWeaponInstanceState();
            UpdateAmmoUI();

            RefreshWeaponVisual();

            if (currentWeapon != null && currentWeapon != previousWeapon)
                PlayWeaponCue(currentWeapon.equipCue, true);
        }
    }

    bool TryGetEquipmentInstanceForWeapon(GunConfig weapon, out WeaponInstanceData instance)
    {
        instance = null;

        if (ctx == null || ctx.Equipment == null)
            ResolveReferences();

        CharacterEquipment equipment = ctx != null ? ctx.Equipment : null;
        if (equipment == null || equipment.CurrentWeaponInstance == null)
            return false;

        if (!IsInstanceForWeapon(equipment.CurrentWeaponInstance, weapon))
            return false;

        instance = equipment.CurrentWeaponInstance;
        return true;
    }

    static bool IsInstanceForWeapon(WeaponInstanceData instance, GunConfig weapon)
    {
        if (instance == null || weapon == null)
            return false;

        string weaponId = WeaponInstanceFactory.ResolveBaseWeaponId(weapon);
        return string.Equals(instance.baseWeaponId, weaponId, System.StringComparison.Ordinal);
    }

    void RefreshWeaponVisual()
    {
        ResolveReferences();

        CharacterVisualController visual = ctx != null ? ctx.Visual : null;

        if (!visual && ctx != null)
        {
            visual = ctx.GetComponentInChildren<CharacterVisualController>(true);
            if (visual != null)
                ctx.Visual = visual;
        }

        if (!visual)
            visual = GetComponent<CharacterVisualController>();

        if (!visual)
            visual = GetComponentInParent<CharacterVisualController>();

        if (!visual)
        {
            Transform ownerRoot = ctx ? ctx.transform : transform.root;
            if (ownerRoot)
                visual = ownerRoot.GetComponentInChildren<CharacterVisualController>(true);
        }

        if (ctx != null && visual != null && ctx.Visual != visual)
            ctx.Visual = visual;

        visual?.BuildModelFromWeaponDef();
    }

    void OnDisable()
    {
        BindFirePoint(null);
        using (BeginStateChange())
        {
            StopAllCoroutines();
            isFiring = false;
            isBursting = false;
            isReloading = false;
            _isFiringHeld = false;
            burstCo = null;
            reloadRoutine = null;
            StopReloadCue();
            SyncWeaponInstanceState();
            UnsubscribeFromStatsHub();
        }
    }

    void OnDestroy()
    {
        UnsubscribeFromStatsHub();
    }

    int MaxMagazine =>
        statsHub ? statsHub.GetMaxMagazine(currentWeapon) :
        (currentWeapon ? currentWeapon.maxMagazine : 0);

    int MaxReserveAmmo =>
        HasInfiniteReserveAmmo
            ? 0
            : statsHub
                ? statsHub.GetMaxReserveAmmo(currentWeapon)
                : WeaponInstanceFactory.ResolveMaxReserveAmmo(currentWeapon, MaxMagazine);

    public float GetReloadAnimDuration()
    {
        return reloadController.GetAnimationDuration(
            reloadPerBullet,
            MaxMagazine,
            magazine,
            HasInfiniteReserveAmmo,
            reserveAmmo,
            startInsertDelay,
            perBulletInsertTime,
            endInsertDelay,
            reloadTime) / (isReloading ? reloadSpeedSnapshot : (statsHub != null ? statsHub.GetReloadSpeedMultiplier() : 1f));
    }

    void RefreshDerivedStats()
    {
        if (!currentWeapon)
        {
            ClearDerivedStats();
            statSnapshot = default;
            derivedStatsDirty = false;
            derivedStatsWeapon = null;
            observedStatsHubRevision = ResolveStatsHubRevision();
            return;
        }

        statSnapshot = WeaponStatSnapshotBuilder.Build(currentWeapon, statsHub, ctx);

        damage = statSnapshot.Damage;
        fireRate = statSnapshot.FireInterval;
        critRate = statSnapshot.CritRate;
        critMultiplier = statSnapshot.CritMultiplier;
        stability = statSnapshot.Stability;
        bulletSpeed = statSnapshot.BulletSpeed;
        staggerPower = statSnapshot.StaggerPower;
        reloadTime = statSnapshot.ReloadTime;
        maxMagazine = statSnapshot.MaxMagazine;
        infiniteReserveAmmo = statSnapshot.InfiniteReserveAmmo;
        maxReserveAmmo = statSnapshot.MaxReserveAmmo;

        SyncAmmoStateFromMirrors();
        ammoState.RefreshLimits(maxMagazine, maxReserveAmmo, infiniteReserveAmmo, clampMagazine: false, resetInfiniteReserve: false);
        SyncAmmoMirrorsFromState();

        derivedStatsDirty = false;
        derivedStatsWeapon = currentWeapon;
        observedStatsHubRevision = ResolveStatsHubRevision();
    }

    void RefreshDerivedStatsIfDirty(bool forceStatsHubProbe = false)
    {
        int statsHubRevision = ResolveStatsHubRevision();
        bool shouldRefresh =
            derivedStatsDirty ||
            derivedStatsWeapon != currentWeapon ||
            observedStatsHubRevision != statsHubRevision;

        if (!shouldRefresh && ShouldProbeStatsHubInputs(forceStatsHubProbe))
        {
            if (statsHub.RefreshCacheIfInputsChanged(logSilentChange: true))
                statsHubRevision = ResolveStatsHubRevision();

            shouldRefresh = observedStatsHubRevision != statsHubRevision;
        }

        if (!shouldRefresh)
            return;

        RefreshDerivedStats();
    }

    bool ShouldProbeStatsHubInputs(bool forceProbe)
    {
        if (statsHub == null)
            return false;

        if (forceProbe)
        {
            ScheduleNextStatsHubProbe();
            return true;
        }

        if (!Application.isPlaying)
            return true;

        float now = Time.unscaledTime;
        if (now < nextStatsHubProbeTime)
            return false;

        nextStatsHubProbeTime = now + StatsHubProbeIntervalSeconds;
        return true;
    }

    void ScheduleNextStatsHubProbe()
    {
        if (Application.isPlaying)
            nextStatsHubProbeTime = Time.unscaledTime + StatsHubProbeIntervalSeconds;
    }

    int ResolveStatsHubRevision()
    {
        return statsHub != null ? statsHub.Revision : -1;
    }

    void MarkDerivedStatsDirty()
    {
        derivedStatsDirty = true;
    }

    void SubscribeToStatsHub(StatsHub nextStatsHub)
    {
        if (subscribedStatsHub == nextStatsHub)
            return;

        UnsubscribeFromStatsHub();
        subscribedStatsHub = nextStatsHub;
        observedStatsHubRevision = -1;

        if (subscribedStatsHub != null)
            subscribedStatsHub.StatsDirty += MarkDerivedStatsDirty;
    }

    void UnsubscribeFromStatsHub()
    {
        if (subscribedStatsHub == null)
            return;

        subscribedStatsHub.StatsDirty -= MarkDerivedStatsDirty;
        subscribedStatsHub = null;
        observedStatsHubRevision = -1;
    }

    void ClearDerivedStats()
    {
        ammoState.ClearAmmo();

        gunType = default;
        damage = 0f;
        fireRate = 0f;
        magazine = 0;
        maxMagazine = 0;
        reserveAmmo = 0;
        maxReserveAmmo = 0;
        infiniteReserveAmmo = false;
        reloadTime = 0f;
        critRate = 0f;
        critMultiplier = 1f;
        magazineRelode = false;
        stability = 0f;
        autoloader = false;
        bulletSpeed = 20f;
        staggerPower = 0f;
        burstCount = 0;
        burstInterval = 0f;

        reloadPerBullet = true;
        startInsertDelay = 0f;
        perBulletInsertTime = 0f;
        endInsertDelay = 0f;
        shootInterruptsReload = true;

        spreadBloom = 0f;
    }

    public void SetFiring(bool value)
    {
        if (value) { TryStartFiring(true); return; }
        using (BeginStateChange())
        {
            _isFiringHeld = false;
            StopFiringState(clearHeld: false);
        }
    }

    internal bool TryStartFiring(bool fresh)
    {
        using (BeginStateChange())
        {
            var hub = ctx != null ? ctx.stateHub : null;
            if (hub == null) return false;
            var decision = hub.GetAdmission(fresh ? CharacterAction.FireRequest : CharacterAction.Shoot);
            if (!decision.Allowed || currentWeapon == null || !TryGetShotAim(out _, out _) ||
                GetWeaponTime() < nextFireTime) return false;
            hub.ApplyAcceptedAction(decision);
            _isFiringHeld = true;

            switch (fireController.ResolveStartAction(firingMode, isReloading, isBursting, burstCo != null))
            {
                case WeaponFireStartAction.Burst:
                    isBursting = true;
                    isFiring = true;
                    burstCo = StartCoroutine(RunStatefulRoutine(FireBurst()));
                    break;

                case WeaponFireStartAction.Semi:
                    TryShoot();
                    isFiring = false;
                    break;

                case WeaponFireStartAction.Auto:
                    isFiring = true;
                    break;
            }
            return true;
        }
    }

    void Update()
    {
        using (BeginStateChange())
        {
            RefreshDerivedStatsIfDirty();

            if (currentWeapon != null)
            {
                spreadBloom = Mathf.MoveTowards(
                    spreadBloom,
                    0f,
                    currentWeapon.spreadRecoveryDegreesPerSecond * GetWeaponDeltaTime());
            }

            if (firingMode == FiringMode.Auto && isFiring && GetWeaponTime() >= nextFireTime)
                TryShoot();

        }
    }

    public bool TryShoot()
    {
        using (BeginStateChange())
        {
            RefreshDerivedStatsIfDirty(forceStatsHubProbe: true);

            if (!CanBeginShotAttempt())
                return false;

            if (TryHandleEmptyMagazineShot())
                return false;

            if (currentWeapon.shotPattern && currentWeapon.shotPattern.shots.Count == 0) return false;
            if (!TryResolveProjectileDirection(CurrentSpreadDegrees, out Vector3 shotDirection, out var shotAim))
                return false;

            var shotAdmission = ctx != null && ctx.stateHub != null
                ? ctx.stateHub.GetAdmission(CharacterAction.Shoot)
                : new ActionAdmissionResult(ActionBlockReason.MissingModule);
            nextFireTime = GetWeaponTime() + fireRate;
            int ammoBefore = magazine;
            bool ammoConsumed = !IsFreeAmmoActive;
            ConsumeAmmoForShotIfNeeded();

            string passiveAttackId = combatEventBus != null ? combatEventBus.CreateAttackId(GetWeaponSourceId()) : "attack:" + CombatEventBus.NextAttackExecutionId();
            using var passiveReservation = ctx?.PassiveController?.ReserveNextAttack(passiveAttackId);
            var build = BuildWeaponShot(ammoBefore, magazine, ammoConsumed, passiveAttackId, shotDirection);
            using var weaponPhase = ctx?.PassiveController?.PrepareWeaponShot(ref build);
            build.Damage *= passiveReservation?.Multiplier ?? 1f;
            WeaponShotContext shot = SnapshotShot(build);
            if (!SpawnProjectile(shot, shotAim)) return false;
            if (ctx != null && ctx.stateHub != null)
                ctx.stateHub.ApplyAcceptedAction(shotAdmission);
            passiveReservation?.Commit();
            weaponPhase?.Commit();
            ApplyThirdPersonShotFeedback();

            PlayWeaponCue(currentWeapon != null ? currentWeapon.fireCue : null, false);
            DispatchShotNotifications(shot);
            TryStartAutoloadReloadAfterShot();

            return true;
        }
    }

    bool CanBeginShotAttempt()
    {
        return currentWeapon && !isReloading && GetWeaponTime() >= nextFireTime && CanShootNow();
    }

    bool TryHandleEmptyMagazineShot()
    {
        if (magazine > 0)
            return false;

        if (autoloader && HasReserveAmmo)
            TryReload();
        else
            PlayWeaponCue(currentWeapon != null ? currentWeapon.emptyCue : null, false);

        return true;
    }

    bool HasProjectileLaunchRefs()
    {
        bool valid = projectilePrefab != null && firePoint != null && firePoint.gameObject.activeInHierarchy &&
                     muzzleBinding != null && muzzleBinding.IsValid && muzzleBinding.FirePoint == firePoint;
        if (!valid && !warnedMissingLaunchBinding)
        {
            Debug.LogWarning("WeaponSystem: shot rejected; projectile or weapon-model muzzle is not configured.", this);
            warnedMissingLaunchBinding = true;
        }
        return valid;
    }

    bool TryGetShotAim(out WeaponAimSample sample, out WeaponAimSource source)
    {
        sample = default;
        source = ctx != null ? ctx.WeaponAim : null;
        return HasProjectileLaunchRefs() && source != null && source.isActiveAndEnabled &&
               source.TryGetAimSample(out sample) && sample.IsValid;
    }

    void ConsumeAmmoForShotIfNeeded()
    {
        if (IsFreeAmmoActive)
            return;

        SyncAmmoStateFromMirrors();
        ammoState.ConsumeMagazineAmmo();
        SyncAmmoMirrorsFromState();
        SyncWeaponInstanceState();
        UpdateAmmoUI();
    }

    WeaponShotContext CreateWeaponShotContext(int ammoBefore, int ammoAfter, bool ammoConsumed, string reservedAttackId = null, float passiveDamageMultiplier = 1f)
    {
        TryResolveProjectileDirection(CurrentSpreadDegrees, out Vector3 direction);
        var build = BuildWeaponShot(ammoBefore, ammoAfter, ammoConsumed, reservedAttackId, direction);
        build.Damage *= passiveDamageMultiplier;
        return SnapshotShot(build);
    }

    WeaponShotBuildContext BuildWeaponShot(int ammoBefore, int ammoAfter, bool ammoConsumed, string reservedAttackId, Vector3 direction)
    {
        string weaponSourceId = GetWeaponSourceId();
        string attackId = reservedAttackId ?? (combatEventBus != null ? combatEventBus.CreateAttackId(weaponSourceId) : null);
        string weaponInstanceId = currentWeaponInstance != null ? currentWeaponInstance.instanceId : null;
        bool isLastRound = ammoConsumed && ammoBefore == 1 && ammoAfter == 0;
        var metadata = new CombatEventMetadata(
            weaponInstanceId: weaponInstanceId,
            ammoBefore: ammoBefore,
            ammoAfter: ammoAfter,
            maxMagazine: MaxMagazine,
            ammoConsumed: ammoConsumed,
            isLastRound: isLastRound,
            sourceKind: CombatSourceKind.Weapon);
        PassiveEventContext passiveContext = CreateShotContext(weaponSourceId, attackId, metadata);


        var build = new WeaponShotBuildContext
        {
            ProjectileConfig = currentWeapon != null && currentWeapon.primaryProjectileConfig
                ? currentWeapon.primaryProjectileConfig : projectileConfig,
            ProjectilePrefab = projectilePrefab, FirePoint = firePoint,
            Damage = damage, UnmodifiedDamage = damage, Speed = bulletSpeed, CritRate = critRate, CritMultiplier = critMultiplier,
            StaggerPower = staggerPower, Direction = direction, WeaponSourceId = weaponSourceId,
            WeaponInstanceId = weaponInstanceId, AttackId = attackId, AmmoBefore = ammoBefore,
            AmmoAfter = ammoAfter, MaxMagazine = MaxMagazine, AmmoConsumed = ammoConsumed,
            IsLastRound = isLastRound, PassiveContext = passiveContext
        };
        return build;
    }
    static WeaponShotContext SnapshotShot(in WeaponShotBuildContext build)
    {
        return new WeaponShotContext(build.ProjectileConfig, build.ProjectilePrefab, build.FirePoint,
            build.Damage, build.Speed, build.Direction, build.WeaponSourceId, build.AttackId,
            build.PassiveContext, build.CritRate, build.CritMultiplier, build.StaggerPower,
            build.WeaponInstanceId, build.AmmoBefore, build.AmmoAfter, build.MaxMagazine,
            build.AmmoConsumed, build.IsLastRound, build.ImpactPayload);
    }

    void DispatchShotNotifications(WeaponShotContext shot)
    {
        ctx?.stateHub?.ReportShotFired();
        if (combatEventBus != null)
            combatEventBus.Publish(shot.PassiveContext);
        statusEffectController?.NotifyTrigger(EffectTriggerType.OnShotFired, gameObject);
        NotifyRuntimeEffectHandlersShotFired();
    }

    void TryStartAutoloadReloadAfterShot()
    {
        if (magazine <= 0 && autoloader && HasReserveAmmo)
            TryReload();
    }

    float ResolveCurrentSpreadDegrees()
    {
        if (currentWeapon == null)
            return 0f;

        float baseSpread = isAiming
            ? currentWeapon.aimSpreadDegrees
            : currentWeapon.hipSpreadDegrees;
        float movementPenalty = ctx != null && ctx.WeaponAim != null
            ? currentWeapon.moveSpreadPenaltyDegrees * ctx.WeaponAim.MovementSpreadFactor
            : 0f;
        float stabilityMultiplier = 1f - Mathf.Clamp01(stability * 0.01f);
        return Mathf.Max(0f, (baseSpread + movementPenalty + spreadBloom) * stabilityMultiplier);
    }

    bool TryResolveProjectileDirection(float spreadDegrees, out Vector3 direction) =>
        TryResolveProjectileDirection(spreadDegrees, out direction, out _);

    bool TryResolveProjectileDirection(float spreadDegrees, out Vector3 direction, out WeaponAimSample sample)
    {
        direction = Vector3.zero;
        if (!TryGetShotAim(out sample, out WeaponAimSource source))
            return false;
        Vector3 origin = firePoint.position;
        source.ProbeMuzzle(origin, sample);
        return WeaponAimResolver.TryResolveDirection(origin, sample, spreadDegrees, out direction);
    }

    void ApplyThirdPersonShotFeedback()
    {
        if (currentWeapon == null)
            return;

        spreadBloom = Mathf.Min(
            spreadBloom + currentWeapon.spreadPerShotDegrees,
            currentWeapon.maximumSpreadBloomDegrees);

        if (ctx is PlayerContext)
        {
            GameplayCameraDirector.NotifyShotFired(
                currentWeapon.cameraRecoilPitch,
                currentWeapon.cameraRecoilYaw);
        }
    }

    public bool SpawnAffixProjectile(
        ProjectileConfig configOverride,
        GameObject prefabOverride,
        float damageMultiplier = 1f,
        float speedMultiplier = 1f)
    {
        if (!currentWeapon || !firePoint)
            return false;

        var projectileToSpawn = prefabOverride ? prefabOverride : projectilePrefab;
        var configToUse = configOverride ? configOverride : projectileConfig;

        if (!projectileToSpawn || !configToUse ||
            !TryResolveProjectileDirection(CurrentSpreadDegrees, out Vector3 direction))
            return false;

        string weaponSourceId = GetWeaponSourceId();
        string attackId = combatEventBus != null ? combatEventBus.CreateAttackId($"{weaponSourceId}:affix") : null;

        return SpawnProjectile(
            configToUse,
            projectileToSpawn,
            damage * Mathf.Max(0f, damageMultiplier),
            bulletSpeed * Mathf.Max(0f, speedMultiplier),
            direction,
            weaponSourceId,
            attackId,
            default);

    }

    public bool SpawnPassiveProjectile(in WeaponShotBuildContext primary, ProjectileConfig config, GameObject prefab,
        float damageMultiplier, float speedMultiplier, string passiveId)
    {
        if (ctx == null || primary.FirePoint == null || primary.WeaponInstanceId != currentWeaponInstance?.instanceId) return false;
        var metadata = new CombatEventMetadata(weaponInstanceId: primary.WeaponInstanceId,
            sourceKind: CombatSourceKind.WeaponAffix, weaponAffixId: passiveId);
        string attackId = combatEventBus != null ? combatEventBus.CreateAttackId(primary.WeaponSourceId + ":passive") : "passive:" + CombatEventBus.NextAttackExecutionId();
        var parent = primary.PassiveContext;
        var fact = new PassiveEventContext(PassiveEventType.ShotFired, gameObject, gameObject, null, primary.WeaponSourceId,
            attackId, primary.UnmodifiedDamage * damageMultiplier, Time.timeAsDouble, parent.ChainId, parent.Depth + 1,
            PassiveEventOrigin.Passive, passiveId, null, metadata);
        return SpawnProjectile(config != null ? config : primary.ProjectileConfig, prefab != null ? prefab : primary.ProjectilePrefab,
            primary.UnmodifiedDamage * Mathf.Max(0, damageMultiplier), primary.Speed * Mathf.Max(0, speedMultiplier), primary.Direction,
            primary.WeaponSourceId, attackId, fact, combatMetadata: metadata);
    }

    public void CancelReload()
    {
        using (BeginStateChange())
        {
            if (!isReloading && reloadRoutine == null)
                return;

            StopReloadState(stopRoutine: true, stopAnim: true, syncInstance: true);
            StopBurstRoutine();
        }
    }

    bool IsReloadBlockedByActorState()
    {
        return ctx != null &&
            ((ctx.HealthSystem != null && !ctx.HealthSystem.IsAlive) ||
             (ctx.KnockbackMotor != null && ctx.KnockbackMotor.IsActive));
    }

    void AbortReloadRoutine()
    {
        StopReloadState(stopRoutine: false, stopAnim: false, syncInstance: false);
        StopBurstRoutine();
        SyncWeaponInstanceState();
    }

    public void TryReload()
    {
        using (BeginStateChange())
        {
            RefreshDerivedStatsIfDirty(forceStatsHubProbe: true);

            var hub = ctx != null ? ctx.stateHub : null;
            if (hub == null) return;
            var decision = hub.GetAdmission(CharacterAction.Reload);
            if (!decision.Allowed || IsReloadBlockedByActorState() || currentWeapon == null)
                return;

            if (isReloading || magazine >= MaxMagazine)
                return;

            if (!HasReserveAmmo)
            {
                PlayWeaponCue(currentWeapon != null ? currentWeapon.emptyCue : null, false);
                return;
            }

            if (!reloadPerBullet && !magazineRelode) return;
            reloadSpeedSnapshot = statsHub != null ? statsHub.GetReloadSpeedMultiplier() : 1f;
            hub.ApplyAcceptedAction(decision);
            StopFiringState(clearHeld: false);

            if (reloadRoutine != null)
                StopCoroutine(reloadRoutine);

            switch (reloadController.ResolveReloadMode(reloadPerBullet, magazineRelode))
            {
                case WeaponReloadMode.PerBullet:
                    reloadRoutine = StartCoroutine(RunStatefulRoutine(ReloadPerBulletRoutine()));
                    PlayReloadCue();
                    break;

                case WeaponReloadMode.FullMagazine:
                    reloadRoutine = StartCoroutine(RunStatefulRoutine(ReloadFullMagRoutine()));
                    PlayReloadCue();
                    break;

                default:
                    Debug.LogWarning("[WeaponSystem] TryReload called but no reload mode is enabled.", this);
                    break;
            }
        }
    }

    public bool CanRestoreMagazine(int amount, bool fillToMax = false)
    {
        RefreshDerivedStatsIfDirty(forceStatsHubProbe: true);
        SyncAmmoStateFromMirrors();

        if (!currentWeapon)
            return false;

        return ammoState.CanRestoreMagazine(amount, fillToMax);
    }

    public bool CanRestoreReserveAmmo(int amount, bool fillToMax = false)
    {
        RefreshDerivedStatsIfDirty(forceStatsHubProbe: true);
        SyncAmmoStateFromMirrors();

        if (!currentWeapon)
            return false;

        return ammoState.CanRestoreReserveAmmo(amount, fillToMax);
    }

    public bool RestoreReserveAmmo(int amount, bool fillToMax = false)
    {
        using (BeginStateChange())
        {
            if (!CanRestoreReserveAmmo(amount, fillToMax))
                return false;

            if (!ammoState.RestoreReserveAmmo(amount, fillToMax))
                return false;

            SyncAmmoMirrorsFromState();
            SyncWeaponInstanceState();
            UpdateAmmoUI();
            return true;
        }
    }

    public bool RestoreMagazine(int amount, bool fillToMax = false) => RestoreMagazineActual(amount, fillToMax) > 0;

    public int RestoreMagazineActual(int amount, bool fillToMax = false)
    {
        using (BeginStateChange())
        {
            if (!CanRestoreMagazine(amount, fillToMax))
                return 0;

            if (isReloading)
                CancelReload();

            SyncAmmoStateFromMirrors();
            int previous = magazine;
            if (!ammoState.RestoreMagazine(amount, fillToMax))
                return 0;

            SyncAmmoMirrorsFromState();
            int restored = Mathf.Max(0, magazine - previous);
            SyncWeaponInstanceState();
            UpdateAmmoUI();
            return restored;
        }
    }

    public void GrantFreeAmmo(float duration)
    {
        ammoState.GrantFreeAmmo(duration);
    }

    IEnumerator ReloadPerBulletRoutine()
    {
        isReloading = true;
        bool reloadedAny = false;

        if (IsReloadBlockedByActorState())
        {
            AbortReloadRoutine();
            yield break;
        }

        if (startInsertDelay > 0f)
            yield return WaitForWeaponSeconds(startInsertDelay / reloadSpeedSnapshot);

        if (IsReloadBlockedByActorState())
        {
            AbortReloadRoutine();
            yield break;
        }

        while (magazine < MaxMagazine)
        {
            if (IsReloadBlockedByActorState())
            {
                AbortReloadRoutine();
                yield break;
            }

            if (shootInterruptsReload && (isFiring || isBursting))
                break;

            int restored = ConsumeReserveAmmo(1);
            if (restored <= 0)
                break;

            AddMagazineAmmo(restored);
            reloadedAny = true;
            SyncWeaponInstanceState();
            UpdateAmmoUI();

            if (perBulletInsertTime > 0f)
                yield return WaitForWeaponSeconds(perBulletInsertTime / reloadSpeedSnapshot);
            else
                yield return null;
        }

        if (endInsertDelay > 0f)
            yield return WaitForWeaponSeconds(endInsertDelay / reloadSpeedSnapshot);

        if (IsReloadBlockedByActorState())
        {
            AbortReloadRoutine();
            yield break;
        }

        isReloading = false;
        reloadRoutine = null;
        StopReloadCue();
        SyncWeaponInstanceState();
        if (reloadedAny)
        {
            statusEffectController?.NotifyTrigger(EffectTriggerType.OnReload, gameObject);
            NotifyRuntimeEffectHandlersReloadCompleted();
            PublishReloadEvent();
        }
    }

    IEnumerator ReloadFullMagRoutine()
    {
        isReloading = true;
        yield return WaitForWeaponSeconds(reloadTime / reloadSpeedSnapshot);

        if (IsReloadBlockedByActorState())
        {
            AbortReloadRoutine();
            yield break;
        }

        int missing = Mathf.Max(0, MaxMagazine - magazine);
        int restored = ConsumeReserveAmmo(missing);
        if (restored <= 0)
        {
            isReloading = false;
            reloadRoutine = null;
            StopReloadCue();
            SyncWeaponInstanceState();
            UpdateAmmoUI();
            yield break;
        }

        AddMagazineAmmo(restored);
        SyncWeaponInstanceState();
        UpdateAmmoUI();
        isReloading = false;
        reloadRoutine = null;
        StopReloadCue();
        statusEffectController?.NotifyTrigger(EffectTriggerType.OnReload, gameObject);
        NotifyRuntimeEffectHandlersReloadCompleted();
        PublishReloadEvent();
    }

    IEnumerator FireBurst()
    {
        if (isReloading)
        {
            burstCo = null;
            isBursting = false;
            isFiring = false;
            yield break;
        }

        int shots = burstCount;

        while (shots > 0 && isBursting && isFiring && isActiveAndEnabled)
        {
            if (GetWeaponTime() < nextFireTime)
            {
                yield return null;
                continue;
            }

            if (TryShoot())
            {
                shots--;
            }
            else
            {
                if (isReloading || magazine <= 0 || !projectilePrefab || !firePoint || !CanShootNow())
                    break;

                yield return null;
                continue;
            }

            if (shots > 0)
                yield return WaitForWeaponSeconds(burstInterval);
        }

        isFiring = false;
        isBursting = false;
        burstCo = null;
    }

    public void OnAim(bool value)
    {
        if (!value) { isAiming = false; return; }
        var hub = ctx != null ? ctx.stateHub : null;
        if (hub == null || currentWeapon == null) return;
        var decision = hub.GetAdmission(CharacterAction.Aim);
        if (!decision.Allowed) return;
        hub.ApplyAcceptedAction(decision);
        isAiming = true;
    }

    bool UsesWorldSlow()
    {
        return ctx == null || ctx.UsesWorldSlow;
    }

    float GetWeaponTime()
    {
        var timeSlow = TimeSlowManager.Instance;
        return UsesWorldSlow() && timeSlow != null ? timeSlow.WorldTime : Time.time;
    }

    float GetWeaponDeltaTime()
    {
        var timeSlow = TimeSlowManager.Instance;
        return UsesWorldSlow() && timeSlow != null ? timeSlow.WorldDeltaTime : Time.deltaTime;
    }

    IEnumerator WaitForWeaponSeconds(float seconds)
    {
        float remaining = Mathf.Max(0f, seconds);
        while (remaining > 0f)
        {
            remaining -= GetWeaponDeltaTime();
            yield return null;
        }
    }

    void PublishReloadEvent()
    {
        if (combatEventBus == null)
            return;

        var metadata = new CombatEventMetadata(
            weaponInstanceId: currentWeaponInstance != null ? currentWeaponInstance.instanceId : null,
            ammoBefore: magazine,
            ammoAfter: magazine,
            maxMagazine: MaxMagazine,
            sourceKind: CombatSourceKind.Weapon);
        var reloadContext = combatEventBus.CreateExternalContext(
            PassiveEventType.Reload,
            gameObject,
            null,
            GetWeaponSourceId(),
            null,
            magazine,
            metadata: metadata);

        combatEventBus.Publish(reloadContext);
    }

    PassiveEventContext CreateShotContext(string weaponSourceId, string attackId, CombatEventMetadata metadata)
    {
        if (combatEventBus == null)
            return default;

        return combatEventBus.CreateExternalContext(
            PassiveEventType.ShotFired,
            gameObject,
            null,
            weaponSourceId,
            attackId,
            damage,
            metadata: metadata);
    }

    bool SpawnProjectile(
        WeaponShotContext shot, WeaponAimSample aim)
    {
        ProjectileFlightTarget target = default;
        if (shot.ProjectileConfig && shot.ProjectileConfig.motion)
        {
            var actor = aim.Target ? CharacterContextModuleLookup.ResolveContext(aim.Target.gameObject) : null;
            target = new ProjectileFlightTarget(aim.Point, SkillTargetHandle.For(actor));
        }
        return SpawnProjectile(
            shot.ProjectileConfig,
            shot.ProjectilePrefab,
            shot.Damage,
            shot.Speed,
            shot.Direction,
            shot.WeaponSourceId,
            shot.AttackId,
            shot.PassiveContext,
            shot.CritRate,
            shot.CritMultiplier,
            shot.StaggerPower,
            shot.PassiveContext.Metadata,
            affixRuntimeController?.PreDamageRuntime,
            shot.ImpactPayload, currentWeapon.shotPattern, target);
    }

    bool SpawnProjectile(
        ProjectileConfig config,
        GameObject projectileToSpawn,
        float projectileDamage,
        float projectileSpeed,
        Vector3 projectileDirection,
        string weaponSourceId,
        string attackId,
        PassiveEventContext shotContext,
        float projectileCritRate = -1f,
        float projectileCritMultiplier = -1f,
        float projectileStaggerPower = -1f,
        CombatEventMetadata combatMetadata = default,
        IWeaponAffixPreDamageRuntime preDamageRuntime = null,
        WeaponAffixImpactPayload impactPayload = default,
        ShotPattern pattern = null, ProjectileFlightTarget target = default)
    {
        return projectileSpawner.TrySpawn(new WeaponProjectileSpawnContext(
            config,
            projectileToSpawn,
            firePoint,
            transform,
            transform.root,
            ctx,
            combatEventBus,
            statusEffectController,
            gunType,
            projectileCritRate >= 0f ? projectileCritRate : critRate,
            projectileCritMultiplier >= 0f ? projectileCritMultiplier : critMultiplier,
            projectileDamage,
            projectileSpeed,
            projectileDirection,
            projectileStaggerPower >= 0f ? projectileStaggerPower : staggerPower,
            currentWeapon != null ? currentWeapon.hitCue : null,
            weaponSourceId,
            attackId,
            shotContext,
            combatMetadata,
            preDamageRuntime,
            impactPayload), pattern, target);
    }

    bool TryResolveProjectilePrefab(GameObject prefab, out Projectile projectileComponent)
    {
        return projectileSpawner.TryResolveProjectilePrefab(prefab, out projectileComponent);
    }

    public void NotifyWeaponInstanceChanged()
    {
        using (BeginStateChange())
        {
            ResolveReferences();

            NotifyRuntimeEffectHandlersWeaponEquipped();
            statsHub?.MarkDirty();
            MarkDerivedStatsDirty();
            RefreshDerivedStats();
            SyncAmmoStateFromMirrors();
            ammoState.RefreshLimits(MaxMagazine, MaxReserveAmmo, HasInfiniteReserveAmmo, clampMagazine: true, resetInfiniteReserve: true);
            SyncAmmoMirrorsFromState();
            ClampReserveAmmoToMax();
            SyncWeaponInstanceState();
            UpdateAmmoUI();
        }
    }

    bool CanShootNow()
    {
        var stateHub = ctx != null ? ctx.stateHub : null;
        return stateHub != null && stateHub.CanShoot();
    }

    void ClearWeaponState()
    {
        projectilePrefab = null;
        nextFireTime = 0f;
        ammoState.ClearFreeAmmo();
        firingMode = FiringMode.Auto;

        ClearDerivedStats();
        statSnapshot = default;
        derivedStatsDirty = false;
        derivedStatsWeapon = null;

        NotifyRuntimeEffectHandlersWeaponEquipped();
        statsHub?.MarkDirty();
        UpdateAmmoUI();
        RefreshWeaponVisual();
    }

    void StopWeaponActivity(bool clearHeld, bool stopReloadAnim, bool syncInstance)
    {
        StopFiringState(clearHeld);
        StopReloadState(stopRoutine: true, stopAnim: stopReloadAnim, syncInstance: syncInstance);
    }

    void StopFiringState(bool clearHeld)
    {
        if (clearHeld)
            _isFiringHeld = false;

        isFiring = false;
        StopBurstRoutine();
    }

    void StopBurstRoutine()
    {
        if (burstCo != null)
        {
            StopCoroutine(burstCo);
            burstCo = null;
        }

        isBursting = false;
    }

    void StopReloadState(bool stopRoutine, bool stopAnim, bool syncInstance)
    {
        if (stopRoutine && reloadRoutine != null)
        {
            StopCoroutine(reloadRoutine);
        }

        reloadRoutine = null;
        isReloading = false;
        StopReloadCue();

        if (stopAnim)
            ctx?.AnimDriver?.StopReloadAction();

        if (syncInstance)
            SyncWeaponInstanceState();
    }

    void RebuildRuntimeEffectHandlers()
    {
        runtimeEffectDispatcher.Rebuild(ctx, transform, affixRuntimeController);
    }

    void NotifyRuntimeEffectHandlersWeaponEquipped()
    {
        runtimeEffectDispatcher.NotifyWeaponEquipped(ctx, transform, affixRuntimeController);
    }

    void NotifyRuntimeEffectHandlersShotFired()
    {
        runtimeEffectDispatcher.NotifyShotFired(ctx, transform, affixRuntimeController);
    }

    void NotifyRuntimeEffectHandlersReloadCompleted()
    {
        runtimeEffectDispatcher.NotifyReloadCompleted(ctx, transform, affixRuntimeController);
    }

    void SyncAmmoStateFromMirrors()
    {
        ammoState.SetCurrent(magazine, reserveAmmo);
        ammoState.RefreshLimits(maxMagazine, maxReserveAmmo, infiniteReserveAmmo, clampMagazine: false, resetInfiniteReserve: false);
    }

    void SyncAmmoMirrorsFromState()
    {
        magazine = ammoState.Magazine;
        reserveAmmo = ammoState.ReserveAmmo;
        maxMagazine = ammoState.MaxMagazine;
        maxReserveAmmo = ammoState.MaxReserveAmmo;
        infiniteReserveAmmo = ammoState.HasInfiniteReserveAmmo;
    }

    void SyncWeaponInstanceState()
    {
        if (currentWeaponInstance == null)
            return;

        SyncAmmoStateFromMirrors();
        ammoState.SyncInstance(currentWeaponInstance);
    }

    int ConsumeReserveAmmo(int amount)
    {
        SyncAmmoStateFromMirrors();
        int consumed = ammoState.ConsumeReserveAmmo(amount);
        SyncAmmoMirrorsFromState();
        return consumed;
    }

    void AddMagazineAmmo(int amount)
    {
        SyncAmmoStateFromMirrors();
        ammoState.AddMagazineAmmo(amount);
        SyncAmmoMirrorsFromState();
    }

    void ClampReserveAmmoToMax()
    {
        SyncAmmoStateFromMirrors();
        ammoState.RefreshLimits(MaxMagazine, MaxReserveAmmo, HasInfiniteReserveAmmo, clampMagazine: false, resetInfiniteReserve: true);
        SyncAmmoMirrorsFromState();
    }

    void UpdateAmmoUI()
    {
        AmmoChanged?.Invoke(magazine, MaxMagazine, reserveAmmo, HasInfiniteReserveAmmo);
    }

    string GetWeaponSourceId()
    {
        if (currentWeaponInstance != null && !string.IsNullOrWhiteSpace(currentWeaponInstance.instanceId))
            return $"weapon:{currentWeaponInstance.instanceId}";

        string weaponName = currentWeapon ? currentWeapon.name : "weapon";
        return $"weapon:{weaponName}";
    }

    void PlayWeaponCue(AudioCue cue, bool followOwner)
    {
        if (cue == null)
            return;

        if (followOwner)
        {
            Transform followTarget = firePoint ? firePoint : transform;
            AudioService.Instance.PlayAttached(cue, followTarget, Vector3.zero);
            return;
        }

        Vector3 position = firePoint ? firePoint.position : transform.position;
        AudioService.Instance.PlayAtPosition(cue, position);
    }

    void PlayReloadCue()
    {
        StopReloadCue();

        if (currentWeapon == null || currentWeapon.reloadCue == null)
            return;

        Transform followTarget = firePoint ? firePoint : transform;
        reloadAudioHandle = AudioService.Instance.PlayAttached(currentWeapon.reloadCue, followTarget, Vector3.zero);
    }

    void StopReloadCue()
    {
        reloadAudioHandle.Stop();
        reloadAudioHandle = default;
    }
}
