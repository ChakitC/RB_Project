using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public class EnemyHealth : HealthSystem
{
    [Min(0)] public int xpReward = 25;

    [SerializeField] NavMeshAgent agent;
    [SerializeField] private EnemyContext EnemyContextCTX;
    [SerializeField] private StaggerMeter staggerMeter;

    GameObject _lastAttacker;
    bool _xpGranted;
    MapRunController _stageRun;
    int _stageXpReward;

    public void ConfigureStageXp(MapRunController run, int reward)
    {
        _stageRun = run;
        _stageXpReward = Mathf.Max(0, reward);
    }

    public override DamageResult TakeDamage(in DamageContext damageContext)
    {
        if (!IsAlive)
            return new DamageResult(this, damageContext.Attacker, damageContext.Damage, 0f, false, false, IsAlive);

        GameObject killCredit = ResolveKillCredit(damageContext);
        if (killCredit != null)
            _lastAttacker = killCredit;

        StaggerMeter meter = ResolveStaggerMeter();
        DamageContext resolvedContext = ResolveHitZoneDamage(damageContext);

        if (meter != null && meter.IsStaggered && resolvedContext.Damage > 0f)
            resolvedContext = resolvedContext.WithDamage(resolvedContext.Damage * meter.DamageTakenMultiplier);

        if (meter != null && meter.IsChainExecutionActive && resolvedContext.Damage > 0f)
        {
            float maxLethalSafe = Mathf.Max(0f, currentHealth - 1f);
            if (resolvedContext.Damage > maxLethalSafe)
                resolvedContext = resolvedContext.WithDamage(maxLethalSafe);
        }

        DamageResult result = ApplyDamage(in resolvedContext);

        if (meter != null && result.Applied && result.IsAliveAfter && damageContext.HasStagger)
        {
            float before = meter.CurrentStagger;
            bool wasChainReady = meter.IsChainReady;
            if (meter.ApplyStagger(damageContext.Stagger, damageContext.Attacker))
            {
                float applied = Mathf.Max(0f, meter.CurrentStagger - before);
                result = result.WithStagger(applied, !wasChainReady && meter.IsChainReady);
            }
        }

        return result;
    }

    public override void Die()
    {
        if (_xpGranted)
            return;

        _xpGranted = true;
        if (_stageRun != null)
            _stageRun.GrantStageEnemyXp(_stageXpReward);
        else
            GiveXpTo(_lastAttacker);

        base.Die();

        if (agent)
        {
            if (agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            agent.updateRotation = false;
            agent.updatePosition = false;
        }

        if (EnemyContextCTX != null)
        {
            EnemyContextCTX.ColliderRefs?.SetCollidersEnabled(false);

            if (EnemyContextCTX.dropper != null && !(_stageRun != null && _stageRun.RunConfig != null && _stageRun.RunConfig.IsTraining))
                EnemyContextCTX.dropper.DropItem();
        }
    }

    protected override GameObject GetDestroyTarget()
    {
        if (EnemyContextCTX != null)
            return EnemyContextCTX.gameObject;

        if (CTX != null)
            return CTX.gameObject;

        return base.GetDestroyTarget();
    }

    void GiveXpTo(GameObject attacker)
    {
        if (XpManager.Instance == null || attacker == null || xpReward <= 0)
            return;

        LevelSystem level = attacker.GetComponentInParent<LevelSystem>();
        if (level == null)
        {
            CharacteContext context = attacker.GetComponent<CharacteContext>() ??
                attacker.GetComponentInParent<CharacteContext>();
            if (context != null)
            {
                context.ResolveReferences();
                level = context.levelSystem;
            }
        }

        if (level != null)
            XpManager.Instance.GrantXp(level, xpReward);
    }

    public static GameObject ResolveKillCredit(in DamageContext damageContext)
    {
        return damageContext.Attribution.CreditedActor ?? damageContext.Attacker;
    }

    StaggerMeter ResolveStaggerMeter()
    {
        if (staggerMeter == null)
            staggerMeter = GetComponent<StaggerMeter>();
        if (staggerMeter == null)
            staggerMeter = gameObject.AddComponent<StaggerMeter>();

        return staggerMeter;
    }
}
