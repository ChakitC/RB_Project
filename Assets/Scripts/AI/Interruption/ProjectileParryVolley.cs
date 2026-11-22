using System.Collections.Generic;
using UnityEngine;

// Shared only by the original projectiles of one release. The guard and shots retain
// this object independently of the caster switching to another animation or request.
internal sealed class ProjectileParryVolley
{
    readonly DefensiveParryAttack source;
    readonly int request;
    readonly SkillTargetHandle target;
    DefensiveParryController guard;
    readonly List<Projectile> liveShots = new();
    readonly float releaseTime;
    readonly ProjectileReleaseMarker releaseMarker;
    bool released;
    bool castEnded;
    bool consumed;

    internal ProjectileParryVolley(DefensiveParryAttack source, int request, SkillTargetHandle target,
        ProjectileReleaseMarker releaseMarker, float castPoint)
    {
        this.releaseMarker = releaseMarker;
        releaseTime = releaseMarker?.normalizedTime ?? castPoint;
        this.source = source;
        this.request = request;
        this.target = target;
    }

    internal bool CanWait => !consumed && (liveShots.Count > 0 || (!released && !castEnded));
    internal bool CanAccept => guard == null && CanWait;
    internal bool Matches(SkillCastContext cast) => !released && !castEnded &&
        source != null && source.CasterContext == cast.CasterContext && request == cast.RequestId &&
        ReferenceEquals(target, cast.PrimaryTarget);

    internal void Accept(DefensiveParryController defender) => guard = defender;
    internal void Release(DefensiveParryController defender)
    {
        if (guard == defender) guard = null;
    }

    // Used only to rank simultaneous command offers. Physics decides the actual impact.
    internal float EstimateArrivalSeconds(Vector3 targetPosition)
    {
        float scale = TimeSlowManager.Instance.WorldTimeScale;
        if (scale <= 0f) return float.PositiveInfinity;
        if (liveShots.Count > 0)
        {
            float earliest = float.PositiveInfinity;
            foreach (var shot in liveShots)
            {
                Vector3 delta = targetPosition - shot.transform.position;
                if (Vector3.Dot(shot.Direction, delta) >= 0f && shot.FlightSpeed > 0f)
                    earliest = Mathf.Min(earliest, delta.magnitude / (shot.FlightSpeed * scale));
            }
            return earliest;
        }
        float speed = releaseMarker?.SpeedOverride ?? source.skill.projectileSpeed;
        if (speed <= 0f) return float.PositiveInfinity;
        var castOrigin = source.CasterContext.EnegySystem?.CastOrigin;
        var origin = castOrigin != null && source.skill.TryFindPayload(out ProjectileSkillPayloadDef payload)
            ? payload.ResolveLaunchPosition(castOrigin, releaseMarker) : source.transform.position;
        float seconds = Vector3.Distance(origin, targetPosition) / (speed * scale);
        var clip = source.skill.skillClip;
        if (!released && clip?.Clip != null && source.CasterContext.AnimBrain.TryGetActiveSkillNormalizedTime(request, out float time))
            seconds += Mathf.Max(0f, releaseTime - time) * clip.Clip.length /
                Mathf.Max(.0001f, clip.Speed * TimeSlowManager.Instance.WorldTimeScale);
        return seconds;
    }

    internal void AddShot(Projectile shot) => liveShots.Add(shot);
    internal void FinishRelease()
    {
        released = true;
        CancelIfFinished();
    }

    internal void EndCasting()
    {
        castEnded = true;
        CancelIfFinished();
    }

    internal void RemoveShot(Projectile shot)
    {
        liveShots.Remove(shot);
        CancelIfFinished();
    }

    void CancelIfFinished()
    {
        if (!consumed && !CanWait && guard != null) guard.CancelFor(source, request);
    }

    internal bool TryIntercept(IDamageable hit, Vector3 point)
    {
        if (guard == null || consumed || !guard.IsReadyFor(source, request) ||
            !target.TryResolveLiveContext(out var player) ||
            (hit != (IDamageable)player.HealthSystem && hit != (IDamageable)guard.ActorContext.HealthSystem))
            return false;

        consumed = true;
        if (!guard.TryConfirmImpact(source, request, point))
        {
            consumed = false;
            return false;
        }
        source.RecordProjectileImpact(request);
        return true;
    }
}
