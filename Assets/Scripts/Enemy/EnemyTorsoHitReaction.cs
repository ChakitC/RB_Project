using RootMotion.FinalIK;
using UnityEngine;

[RequireComponent(typeof(HitReaction))]
public sealed class EnemyTorsoHitReaction : MonoBehaviour
{
    [SerializeField] Collider torso;

    HitReaction reaction;
    HealthSystem health;

    void OnEnable()
    {
        reaction = GetComponent<HitReaction>();
        var context = GetComponentInParent<EnemyContext>();
        if (context != null)
        {
            context.ResolveReferences();
            health = context.HealthSystem;
        }

        if (health == null || torso == null || reaction.ik == null)
        {
            Debug.LogError("Assign the torso hit zone, enemy health and Final IK rig.", this);
            return;
        }

        health.DamageTaken += OnDamageTaken;
        health.CharacterDead += OnDeath;
    }

    void OnDisable()
    {
        if (health == null) return;
        health.DamageTaken -= OnDamageTaken;
        health.CharacterDead -= OnDeath;
    }

    void OnDamageTaken(float amount, GameObject attacker)
    {
        if (amount <= 0f || health.currentHealth <= 0f || attacker == null) return;
        Vector3 direction = Vector3.ProjectOnPlane(torso.bounds.center - attacker.transform.position, Vector3.up);
        reaction.Hit(torso, direction.normalized, torso.bounds.center);
    }

    void OnDeath() => reaction.ik.enabled = false;
}
