using System.Collections;
using FIMSpace.FProceduralAnimation;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyDeathRagdoll : MonoBehaviour
{
    [SerializeField] private RagdollAnimator ragdoll;
    [SerializeField, Min(0f)] private float deathPoseSeconds = 0.25f;
    [SerializeField, Min(0.01f)] private float blendSeconds = 0.2f;

    private HealthSystem health;
    private Coroutine handoff;

    private void OnEnable()
    {
        var owner = GetComponent<EnemyContext>();
        if (!owner || !ragdoll) return;
        if (!owner.HealthSystem) owner.ResolveReferences();
        health = owner.HealthSystem;
        if (!health) return;
        health.CharacterDead += OnDeath;
        if (health.IsDead) OnDeath();
    }

    private void OnDisable()
    {
        if (health) health.CharacterDead -= OnDeath;
        if (handoff != null) StopCoroutine(handoff);
        handoff = null;
    }

    private void OnDeath()
    {
        if (handoff != null || ragdoll.Parameters.FreeFallRagdoll) return;
        ragdoll.enabled = true;
        handoff = StartCoroutine(ReleaseAfterDeathPose());
    }

    private IEnumerator ReleaseAfterDeathPose()
    {
        yield return new WaitForSeconds(deathPoseSeconds);
        while (!ragdoll.Parameters.Initialized) yield return null;
        ragdoll.User_SwitchFreeFallRagdoll(true);
        ragdoll.User_FadeRagdolledBlend(1f, blendSeconds);
        ragdoll.User_FadeMuscles(0f, blendSeconds);
        handoff = null;
    }
}
