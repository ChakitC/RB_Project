public sealed partial class DefensiveParryController
{
    HealthSystem guardedHealth, protectedPlayerHealth;
    int guardedHealthToken, protectedPlayerHealthToken;

    void BeginDamageProtection()
    {
        EndDamageProtection();
        if (projectileVolley != null) return;
        guardedHealth = ctx != null ? ctx.HealthSystem : null;
        // Cooperative gives the Player its own guard scope. A substitute Ally
        // protects the stationary Player through the Ally's guard/recovery scope.
        protectedPlayerHealth = cooperativeSession == null && player != null && player != ctx ? player.HealthSystem : null;
        guardedHealthToken = guardedHealth != null ? guardedHealth.AcquireInvincibilityToken() : 0;
        protectedPlayerHealthToken = protectedPlayerHealth != null ? protectedPlayerHealth.AcquireInvincibilityToken() : 0;
    }

    void EndDamageProtection()
    {
        if (guardedHealth != null) guardedHealth.ReleaseInvincibilityToken(guardedHealthToken);
        if (protectedPlayerHealth != null) protectedPlayerHealth.ReleaseInvincibilityToken(protectedPlayerHealthToken);
        guardedHealth = protectedPlayerHealth = null;
        guardedHealthToken = protectedPlayerHealthToken = 0;
    }
}
