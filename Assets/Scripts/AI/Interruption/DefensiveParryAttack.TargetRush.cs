using UnityEngine;

public sealed partial class DefensiveParryAttack
{
    // Read the accepted cast's movement clock, not the wrapping animation cycle or live asset.
    // Start has the full duration; Loop has only its unspent travel time. Hit keeps Parry timing.
    bool TryGetApproachDuration(out float seconds)
    {
        seconds = profile != null ? profile.ApproachDuration : 0f;
        if (UsesCustomPosition)
        {
            seconds = CustomPosition.slideSeconds;
            return CustomPosition.IsValid;
        }
        if (profile != null && profile.mode == DefensiveParryMode.TimedApproach && profile.HasMultipleWindowData)
        {
            int index = WindowIndex;
            if (index >= 0 && index < profile.windows.Length)
            {
                var window = profile.windows[index];
                if (!window.TimingIsValid) return false;
                if (window.UsesCustomTiming) { seconds = window.approachDuration; return true; }
            }
        }
        if (skill == null || !skill.UsesTargetRush || profile == null || profile.mode != DefensiveParryMode.TimedApproach)
            return true;
        if (!TryGetParryTime(out var phase, out _)) return false;
        if (phase == SkillAnimationPhase.Hit) return true;
        seconds = 0f;
        return ctx.SkillManager != null && ctx.SkillManager.TryGetTargetRushRemainingTravelDuration(requestId, out seconds);
    }

    bool TryGetParryTime(out SkillAnimationPhase phase, out float time)
    {
        phase = SkillAnimationPhase.Hit; time = 0f;
        if (ctx == null || ctx.AnimBrain == null) return false;
        if (skill == null || !skill.UsesTargetRush)
            return ctx.AnimBrain.TryGetActiveSkillNormalizedTime(requestId, out time);
        if (!ctx.AnimBrain.TryGetSkillAnimationPhase(requestId, out phase, out time)) return false;
        if (phase == SkillAnimationPhase.Loop) time = Mathf.Repeat(time, 1f);
        return true;
    }

    float ApproachTimelineTime(float localTime)
    {
        if (skill != null && skill.UsesTargetRush && ctx.AnimBrain.TryGetSkillAnimationPhase(requestId, out var phase, out float time) &&
            phase == SkillAnimationPhase.Loop) return Mathf.Floor(time) + localTime;
        return localTime;
    }

    void ResumeRushAfterParry()
    {
        if (skill != null && skill.UsesTargetRush)
            ctx.SkillManager?.SetTargetRushParrySuspended(requestId, false);
    }

    // Prefixes have no damage payload. Contact Parry intercepts the caster's actual body instead.
    void TryInterceptRushBody()
    {
        if (IsTimedApproach || skill == null || !skill.UsesTargetRush || profile == null || profile.mode != DefensiveParryMode.Contact ||
            !TryGetParryTime(out var phase, out _) || phase == SkillAnimationPhase.Hit || !WindowOpen ||
            acceptedWindow != WindowIndex || defender == null || !defender.IsReadyFor(this, requestId) ||
            HasPassedTarget(protectedPlayer)) return;
        var guard = defender;
        var collider = ctx.cc != null && ctx.cc.enabled ? ctx.cc : ctx.ColliderRefs?.CharacterPositionCollider;
        if (collider == null || !collider.enabled) return;
        Vector3 forward = guard.transform.forward;
        if (Vector3.Dot(previousRoot - guard.ActorContext.transform.position, forward) < 0f ||
            Vector3.Dot(ctx.transform.forward, forward) > -.25f) return;
        Bounds bounds = collider.bounds;
        Vector3 previous = bounds.center + previousRoot - ctx.transform.position;
        if (!DefensiveParryGeometry.TrySweepGuard(previous, bounds.center, bounds.extents, guard.GuardCenter,
            forward, guard.guardHalfWidth, guard.guardHalfHeight, guard.guardHalfDepth, out float guardFraction)) return;
        var playerBody = protectedPlayer != null ? (protectedPlayer.cc != null && protectedPlayer.cc.enabled
            ? protectedPlayer.cc : protectedPlayer.ColliderRefs?.CharacterPositionCollider) : null;
        if (playerBody != null)
        {
            var playerBounds = playerBody.bounds;
            Vector3 movement = protectedPlayer.transform.position - previousPlayerRoot;
            if (DefensiveParryGeometry.TrySweepBounds(previous, bounds.center, bounds.extents,
                playerBounds.center - movement, playerBounds, out float playerFraction) && playerFraction < guardFraction)
            { RejectLateGuard(); return; }
        }
        CompleteParry(guard);
    }
}
