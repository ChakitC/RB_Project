using UnityEngine;

internal sealed class ParryPositionPlan
{
    public DefensiveParryController PlayerGuard, PartnerGuard;
    public CharacterPlacementRequest PlayerRequest, PartnerRequest;
    public CharacterPlacementResult PlayerPose, PartnerPose;
    public PlayerContext ProtectedPlayer;
    public CharacterPlacementRequest ProtectedPlayerRequest;
    public CharacterPlacementResult ProtectedPlayerPose;
    public bool WarpsSubstitute => ProtectedPlayer != null;
    public float Seconds;
    public CharacterPlacementFootprint CasterFootprint;

    public static bool TryCreate(PlayerContext player, DefensiveParryController selected, DefensiveParryAttack attack,
        ParryPositionSettings settings, out ParryPositionPlan plan)
    {
        plan = null;
        if (player == null || selected == null || attack == null || settings == null || !settings.enabled || !settings.IsValid) return false;
        // Only Cooperative uses two guards. A substitute Ally owns the authored
        // point; the protected Player may reposition behind it without guarding.
        bool movesPlayer = attack.IsCooperative || selected.ActorContext == player;
        var guard = movesPlayer ? player.DefensiveParry : null;
        if (movesPlayer && (guard == null || !guard.CanBeginSelf(player, attack))) return false;
        var partner = selected == guard ? null : selected;
        settings.Resolve(attack.CasterContext.transform, out var center, out var rotation);
        bool pair = guard != null && partner != null;
        float separation = pair ? guard.CooperativeRadius + partner.CooperativeRadius + .15f : 0f;
        var right = rotation * Vector3.right;
        float side = pair && Vector3.Dot(guard.ActorContext.transform.position - partner.ActorContext.transform.position, right) >= 0f ? 1f : -1f;
        var result = new ParryPositionPlan { PlayerGuard = guard, PartnerGuard = partner, Seconds = settings.slideSeconds };
        if (guard != null && !guard.TryCustomPose(player, attack, center + right * (side * separation * .5f), rotation,
                out result.PlayerRequest, out result.PlayerPose)) return false;
        if (partner != null && !partner.TryCustomPose(player, attack, center - right * (side * separation * .5f), rotation,
                out result.PartnerRequest, out result.PartnerPose, requireTravel: movesPlayer)) return false;
        if (!movesPlayer && !TryPlaceProtectedPlayer(player, partner, attack, result)) return false;
        if (!DefensiveParryApproachMotor.TryPlanStationary(attack.CasterContext, attack.worldLayers, out result.CasterFootprint)) return false;
        if (pair)
        {
            // Both actors use the same interpolation clock. Check their closest
            // planar separation along the complete relative segment, not just endpoints.
            float minimum = guard.CooperativeRadius + partner.CooperativeRadius;
            if (!PathsStaySeparated(guard.ActorContext.transform.position, partner.ActorContext.transform.position,
                    result.PlayerPose.StartPosition, result.PartnerPose.StartPosition, minimum)) return false;
        }
        plan = result;
        return true;
    }

    static bool TryPlaceProtectedPlayer(PlayerContext player, DefensiveParryController ally,
        DefensiveParryAttack attack, ParryPositionPlan plan)
    {
        var guard = player.DefensiveParry;
        if (guard == null || player.FieldAllyMember == null || player.FieldAllyMember.IsBusy || player.FieldAllyMember.IsReserved) return false;
        Vector3 allyPoint = plan.PartnerPose.StartPosition;
        Vector3 forward = attack.CasterContext.transform.position - allyPoint; forward.y = 0f;
        if (forward.sqrMagnitude < .0001f) return false;
        forward.Normalize();
        float minimum = guard.CooperativeRadius + ally.CooperativeRadius;
        float gap = minimum + .15f;
        Vector3 start = player.transform.position;
        bool alreadyBehind = IsBehindAlly(start, allyPoint, forward, gap);
        Vector3 behind = allyPoint - forward * gap;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float side = Vector3.Dot(start - ally.ActorContext.transform.position, right) >= 0f ? 1f : -1f;
        foreach (float offset in new[] { 0f, side * gap, -side * gap, side * gap * 2f, -side * gap * 2f })
        {
            Vector3 desired = alreadyBehind ? start : behind + right * offset;
            if (guard.TryCustomPose(player, attack, desired, player.transform.rotation, out var request, out var pose, requireTravel: false) &&
                IsBehindAlly(pose.StartPosition, allyPoint, forward, gap - .01f))
            {
                plan.ProtectedPlayer = player; plan.ProtectedPlayerRequest = request; plan.ProtectedPlayerPose = pose;
                return true;
            }
            if (alreadyBehind) break;
        }
        return false;
    }

    internal static bool IsBehindAlly(Vector3 player, Vector3 ally, Vector3 towardAttacker, float gap)
    {
        towardAttacker.y = 0f;
        return towardAttacker.sqrMagnitude > .0001f && Vector3.Dot(ally - player, towardAttacker.normalized) >= gap;
    }

    internal static bool PathsStaySeparated(Vector3 playerStart, Vector3 allyStart, Vector3 playerEnd, Vector3 allyEnd, float minimum)
    {
        Vector3 start = playerStart - allyStart, end = playerEnd - allyEnd;
        start.y = end.y = 0f;
        Vector3 delta = end - start;
        float t = delta.sqrMagnitude > .000001f ? Mathf.Clamp01(-Vector3.Dot(start, delta) / delta.sqrMagnitude) : 0f;
        return (start + delta * t).sqrMagnitude >= minimum * minimum;
    }
}
