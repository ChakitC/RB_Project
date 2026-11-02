using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(-110)]
public class HealthSystem : MonoBehaviour, IDamageable, IHasArmor, IInteractable, IHoldInteractable
{
    [Header("References")]
    public CharacteContext CTX;
    [SerializeField] private StatsHub statsHub;
    [SerializeField] private StatusEffectController statusEffectController;
    [SerializeField] private CombatEventBus combatEventBus;
    [SerializeField] private HitZoneDamageProfileSO hitZoneDamageProfile;

    [Header("Runtime")]
    [SerializeField] private float reviveTime = 2.0f;

    [Header("Runtime")]
    public float maximumHealth;
    public float currentHealth;
    public float DownTime = 15f;
    Coroutine downRoutine;
    float downTimeDefault;

    [SerializeField] private float cachedArmor;
    bool invincible;
    readonly HashSet<int> _invincibilityTokens = new();
    int _nextInvincibilityToken = 1;

    Coroutine dieRoutine;
    float IHasArmor.Armor => GetFinalArmor();

    Slider healthBarSlider;

    [Header("Hub Sync")]
    [SerializeField] private bool autoRefreshFromHub = true;
    [SerializeField] private bool keepHealthPercentWhenMaxChanges = true;
    [SerializeField] private float refreshIntervalSeconds = 0.2f;
    float refreshTimer;

    public event Action CharacterDead;
    public event Action CharacterDown;
    public event Action CharacterRevive;
    public event Action ReturnbaseUI;
    public event Action<float, GameObject> DamageTaken;
    public event Action<float, GameObject> HeadshotTaken;
    public event Action<float, float, float> Healed;
    public event Action<float, float> HealthChanged;

    public LifeStateId LifeState { get; private set; } = LifeStateId.Alive;
    public event Action<LifeStateId, LifeStateId> LifeStateChanged;
    public bool IsAlive => LifeState == LifeStateId.Alive;
    public bool IsDown => LifeState == LifeStateId.Down;
    public bool IsDead => LifeState == LifeStateId.Dead;

    void Awake() { downTimeDefault = DownTime; }
    void ChangeLifeState(LifeStateId next)
    {
        if (LifeState == next) return;
        var previous = LifeState;
        LifeState = next;
        CharacterStateNotifications.Publish(LifeStateChanged, previous, next);
    }

    void OnDisable()
    {
        StopAllCoroutines();
        downRoutine = null;
        dieRoutine = null;
    }

    void OnEnable()
    {
        if (!Application.isPlaying) return;
        if (IsDown) downRoutine = StartCoroutine(DownCoroutine());
        else if (IsDead) dieRoutine = StartCoroutine(DieCoroutine());
    }
    // Query animation-owned protection at damage time; an Update-driven token
    // can lag behind a sampled animation frame or outlive an interrupted action.
    public bool IsInvincible => invincible || _invincibilityTokens.Count > 0 ||
        (CTX != null && CTX.MeleeController != null && CTX.MeleeController.IsIFrameWindowOpen);

    void Start()
    {
        ResolveReferences();

        if (!CTX)
        {
            Debug.LogError("HealthSystem: missing CharacteContext", this);
            return;
        }

        InitializeFromHub(resetCurrentToMax: IsAlive);
        RaiseHealthChanged();
    }

    void ResolveReferences()
    {
        if (!CTX)
        {
            TryGetComponent(out CTX);
            if (!CTX)
                CTX = GetComponentInParent<CharacteContext>();
        }

        CTX?.ResolveReferences();

        if (CTX != null && CTX.HealthSystem != this)
            CTX.HealthSystem = this;

        if (!statsHub && CTX != null)
            statsHub = CTX.StatsHub;
        if (!statsHub)
            TryGetComponent(out statsHub);
        if (!statsHub && CTX != null)
            statsHub = CTX.GetComponentInChildren<StatsHub>(true);

        if (!statusEffectController && CTX != null)
            statusEffectController = CTX.GetComponentInChildren<StatusEffectController>(true);
        if (!statusEffectController)
            TryGetComponent(out statusEffectController);

        if (!combatEventBus && CTX != null)
            combatEventBus = CTX.CombatEventBus;
        if (!combatEventBus)
            TryGetComponent(out combatEventBus);
        if (!combatEventBus && CTX != null)
            combatEventBus = CTX.GetComponentInChildren<CombatEventBus>(true);
    }

    void Update()
    {
        if (!autoRefreshFromHub || !statsHub)
            return;

        refreshTimer += Time.deltaTime;
        if (refreshTimer >= refreshIntervalSeconds)
        {
            refreshTimer = 0f;
            RefreshFromHub();
        }
    }

    public int Priority => 100;
    public float HoldDuration => reviveTime;
    public string GetPrompt(Interactor i) => CanInteract(i) ? "Revive" : "Can't revive";

    public bool CanInteract(Interactor i)
    {
        if (i == null || CTX == null)
            return false;

        if (!IsDown)
            return false;

        return i.OwnerContext != CTX;
    }

    public void Interact(Interactor i)
    {
        Revive();
    }

    public void BeginHold(Interactor i) { }
    public void CancelHold(Interactor i) { }
    public void CompleteHold(Interactor i) { }

    public void SetHealthBarSlider(Slider slider)
    {
        healthBarSlider = slider;
        ApplyHealthBarValues();
    }

    public void ClearHealthBarSlider(Slider slider)
    {
        if (healthBarSlider == slider)
            healthBarSlider = null;
    }

    void ApplyHealthBarValues()
    {
        if (!healthBarSlider)
            return;

        healthBarSlider.maxValue = maximumHealth;
        healthBarSlider.value = currentHealth;
    }

    void RaiseHealthChanged()
    {
        ApplyHealthBarValues();
        HealthChanged?.Invoke(currentHealth, maximumHealth);
    }

    void InitializeFromHub(bool resetCurrentToMax)
    {
        float newMaximumHealth = statsHub ? statsHub.GetMaximumHealth() : CTX.basemaxHealth;
        float newArmor = statsHub ? statsHub.GetArmor() : CTX.basearmor;

        maximumHealth = Mathf.Max(1f, newMaximumHealth);
        cachedArmor = Mathf.Max(0f, newArmor);

        if (resetCurrentToMax)
            currentHealth = maximumHealth;
        else
            currentHealth = Mathf.Clamp(currentHealth, 0f, maximumHealth);
    }

    void RefreshFromHub()
    {
        float oldMaximumHealth = maximumHealth;
        float oldArmor = cachedArmor;

        float newMaximumHealth = Mathf.Max(1f, statsHub.GetMaximumHealth());
        float newArmor = Mathf.Max(0f, statsHub.GetArmor());

        bool maximumHealthChanged = !Mathf.Approximately(oldMaximumHealth, newMaximumHealth);
        bool armorChanged = !Mathf.Approximately(oldArmor, newArmor);

        if (!maximumHealthChanged && !armorChanged)
            return;

        if (maximumHealthChanged)
        {
            float healthPercent = oldMaximumHealth > 0f ? currentHealth / oldMaximumHealth : 1f;
            maximumHealth = newMaximumHealth;

            if (keepHealthPercentWhenMaxChanges)
                currentHealth = Mathf.Clamp(healthPercent * maximumHealth, 0f, maximumHealth);
            else
                currentHealth = Mathf.Clamp(currentHealth, 0f, maximumHealth);
        }

        if (armorChanged)
            cachedArmor = newArmor;

        RaiseHealthChanged();
    }

    float GetFinalArmor()
    {
        if (statsHub)
            return Mathf.Max(0f, statsHub.GetArmor());

        return Mathf.Max(0f, cachedArmor);
    }

    public void SetInvincible(bool value) => invincible = value;

    public int AcquireInvincibilityToken()
    {
        int token = _nextInvincibilityToken++;
        _invincibilityTokens.Add(token);
        return token;
    }

    public void ReleaseInvincibilityToken(int token)
    {
        if (token <= 0)
            return;

        _invincibilityTokens.Remove(token);
    }

    public bool CanHeal(float amount)
    {
        if (!float.IsFinite(amount) || amount <= 0f)
            return false;

        if (!IsAlive)
            return false;

        return currentHealth < maximumHealth;
    }

    public bool Heal(float amount) => HealActual(amount) > 0f;

    /// <summary>Returns the amount applied by this operation before notification callbacks run.</summary>
    public float HealActual(float amount)
    {
        if (!CanHeal(amount))
            return 0f;

        float previous = currentHealth;
        currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maximumHealth);
        if (currentHealth <= previous)
            return 0f;

        float healedAmount = currentHealth - previous;
        RaiseHealthChanged();
        Healed?.Invoke(healedAmount, currentHealth, maximumHealth);
        return healedAmount;
    }

    public virtual DamageResult TakeDamage(in DamageContext damageContext)
    {
        DamageContext resolvedContext = ResolveHitZoneDamage(damageContext);
        return ApplyDamageInternal(
            Mathf.Max(0f, resolvedContext.Damage),
            resolvedContext.Attacker,
            true,
            resolvedContext);
    }

    protected DamageResult ApplyDamage(float damage, GameObject attacker)
    {
        return ApplyDamageInternal(Mathf.Max(0f, damage), attacker, false, default);
    }

    protected DamageResult ApplyDamage(in DamageContext damageContext)
    {
        return ApplyDamageInternal(Mathf.Max(0f, damageContext.Damage), damageContext.Attacker, true, damageContext);
    }

    protected DamageContext ResolveHitZoneDamage(in DamageContext damageContext)
    {
        if (damageContext.HitZone == CharacterHitZone.None || hitZoneDamageProfile == null)
            return damageContext;

        float multiplier = hitZoneDamageProfile.GetMultiplier(damageContext.HitZone);
        if (Mathf.Approximately(multiplier, 1f))
            return damageContext;

        return damageContext.WithDamage(damageContext.Damage * multiplier);
    }

    DamageResult ApplyDamageInternal(float damage, GameObject attacker, bool hasContext, in DamageContext damageContext)
    {
        bool wasAliveBefore = IsAlive;

        if (damage <= 0f)
            return BuildDamageResult(attacker, damage, 0f, false, wasAliveBefore);

        if (CTX == null)
            return BuildDamageResult(attacker, damage, 0f, false, wasAliveBefore);

        if (!IsAlive)
            return BuildDamageResult(attacker, damage, 0f, false, wasAliveBefore);

        if (IsInvincible)
        {
            var preventedContext = PublishDamageEvent(PassiveEventType.DamagePrevented, damage, attacker, hasContext, damageContext);
            CTX.DashSystem?.TryRegisterPerfectDodge(in preventedContext);
            return BuildDamageResult(attacker, damage, 0f, true, wasAliveBefore);
        }

        if (hasContext && damageContext.HasKnockback)
            ResolveKnockbackMotor()?.ApplyKnockback(damageContext.Knockback);

        float healthBefore = currentHealth;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        float appliedDamage = Mathf.Max(0f, healthBefore - currentHealth);

        statusEffectController?.NotifyTrigger(EffectTriggerType.OnTakeDamage, attacker);
        PublishDamageEvent(PassiveEventType.TakeDamage, appliedDamage, attacker, hasContext, damageContext);
        DamageTaken?.Invoke(appliedDamage, attacker);
        if (hasContext && damageContext.HitZone == CharacterHitZone.Head && appliedDamage > 0f)
            HeadshotTaken?.Invoke(appliedDamage, attacker);

        RaiseHealthChanged();

        if (currentHealth <= 0f)
            HandleHealthDepleted();

        return BuildDamageResult(attacker, damage, appliedDamage, false, wasAliveBefore, healthBefore);
    }

    DamageResult BuildDamageResult(
        GameObject attacker,
        float requestedDamage,
        float appliedDamage,
        bool wasPrevented,
        bool wasAliveBefore,
        float healthBeforeHit = -1f)
    {
        float healthBefore = healthBeforeHit >= 0f ? healthBeforeHit : currentHealth;
        return new DamageResult(
            this,
            attacker,
            requestedDamage,
            requestedDamage,
            appliedDamage,
            wasPrevented,
            wasAliveBefore,
            IsAlive,
            healthBefore,
            maximumHealth,
            0f,
            false);
    }

    CharacterKnockbackMotor ResolveKnockbackMotor()
    {
        if (CTX == null)
        {
            CTX = GetComponent<CharacteContext>();
            if (CTX == null)
                CTX = GetComponentInParent<CharacteContext>();
        }

        if (CTX == null)
            return null;

        if (CTX.KnockbackMotor == null)
            CTX.KnockbackMotor = CTX.GetComponent<CharacterKnockbackMotor>();

        if (CTX.KnockbackMotor == null)
            CTX.KnockbackMotor = CTX.GetComponentInChildren<CharacterKnockbackMotor>(true);

        return CTX.KnockbackMotor;
    }

    PassiveEventContext PublishDamageEvent(
        PassiveEventType eventType,
        float value,
        GameObject attacker,
        bool hasContext,
        in DamageContext damageContext)
    {
        if (combatEventBus == null || eventType == PassiveEventType.None)
            return default;

        GameObject actorObject = gameObject;

        if (hasContext)
        {
            if (damageContext.ChainId != 0)
            {
                var parent = new PassiveEventContext(
                    PassiveEventType.None,
                    actorObject,
                    attacker,
                    actorObject,
                    damageContext.DamageSourceId,
                    damageContext.AttackId,
                    value,
                    Time.timeAsDouble,
                    damageContext.ChainId,
                    damageContext.Depth,
                    damageContext.Origin,
                    damageContext.OriginPassiveId,
                    damageContext.OriginRuleId);

                var child = combatEventBus.CreateChildContext(
                    parent,
                    eventType,
                    attacker,
                    actorObject,
                    damageContext.DamageSourceId,
                    damageContext.AttackId,
                    value,
                    damageContext.Origin,
                    damageContext.OriginPassiveId,
                    damageContext.OriginRuleId);

                combatEventBus.Publish(child);
                return child;
            }

            var external = combatEventBus.CreateExternalContext(
                eventType,
                attacker,
                actorObject,
                damageContext.DamageSourceId,
                damageContext.AttackId,
                value,
                damageContext.Origin,
                damageContext.OriginPassiveId,
                damageContext.OriginRuleId);

            combatEventBus.Publish(external);
            return external;
        }

        string fallbackEventSourceId = attacker != null ? $"attacker:{attacker.name}" : "damage";
        var context = combatEventBus.CreateExternalContext(
            eventType,
            attacker,
            actorObject,
            fallbackEventSourceId,
            null,
            value,
            PassiveEventOrigin.External);

        combatEventBus.Publish(context);
        return context;
    }

    public void Revive()
    {
        if (!IsDown)
            return;

        if (downRoutine != null)
        {
            StopCoroutine(downRoutine);
            downRoutine = null;
        }

        if (dieRoutine != null)
        {
            StopCoroutine(dieRoutine);
            dieRoutine = null;
        }

        DownTime = downTimeDefault;
        currentHealth = Mathf.Clamp(maximumHealth * 0.25f, 1f, maximumHealth);

        if (CTX != null && CTX.cc)
            CTX.cc.enabled = true;

        RaiseHealthChanged();

        ChangeLifeState(LifeStateId.Alive);
        CharacterStateNotifications.Publish(CharacterRevive);
    }

    public void Down()
    {
        if (!IsAlive) return;
        currentHealth = 0f;
        DownTime = downTimeDefault > 0f ? downTimeDefault : DownTime;
        CTX?.WeaponSystem?.CancelReload();
        ChangeLifeState(LifeStateId.Down);
        RaiseHealthChanged();
        CharacterStateNotifications.Publish(CharacterDown);
        if (Application.isPlaying && isActiveAndEnabled && IsDown)
            downRoutine = StartCoroutine(DownCoroutine());
    }

    public virtual void Die()
    {
        if (IsDead) return;
        if (downRoutine != null) { StopCoroutine(downRoutine); downRoutine = null; }
        currentHealth = 0f;
        DownTime = 0f;
        CTX?.WeaponSystem?.CancelReload();
        if (CTX != null && CTX.cc) CTX.cc.enabled = false;
        ChangeLifeState(LifeStateId.Dead);
        RaiseHealthChanged();
        CharacterStateNotifications.Publish(CharacterDead);
        if (Application.isPlaying && isActiveAndEnabled)
            dieRoutine = StartCoroutine(DieCoroutine());
    }

    protected virtual void HandleHealthDepleted()
    {
        Down();
    }

    IEnumerator DieCoroutine()
    {
        yield return new WaitForSeconds(5.0f);
        ReturnbaseUI?.Invoke();

        GameObject destroyTarget = GetDestroyTarget();
        if (destroyTarget != null)
            Destroy(destroyTarget);
    }

    protected virtual GameObject GetDestroyTarget()
    {
        return gameObject;
    }

    IEnumerator DownCoroutine()
    {
        while (DownTime > 0f)
        {
            DownTime = Mathf.Max(0f, DownTime - Time.deltaTime);
            yield return null;
        }

        Die();
    }
}
