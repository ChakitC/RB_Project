using UnityEngine;

internal sealed class ParryPositionMovement : System.IDisposable
{
    readonly ParryPositionPlan plan;
    DefensiveParryApproachMotor player, partner;
    int protectedMovementToken;
    CharacterPlacementReservationService.Handle protectedReservation;
    float pairSpeed;
    bool disposed;
    public bool IsWaitingForWarp { get; private set; }
    public float Progress => (player ?? partner).Progress;
    public string FailureReason { get; private set; }
    public ParryPositionMovement(ParryPositionPlan plan)
    {
        this.plan = plan;
    }
    public bool TryBegin()
    {
        if (plan.ProtectedPlayer != null)
        {
            if (!plan.ProtectedPlayer.FieldAllyMember.TryReserve(this)) return false;
            if (!CharacterPlacementReservationRegistry.Shared.TryReserve(plan.ProtectedPlayerRequest, plan.ProtectedPlayerPose, out protectedReservation))
            { Dispose(); return false; }
            protectedMovementToken = plan.ProtectedPlayer.movement != null ? plan.ProtectedPlayer.movement.AcquireSuspensionToken() : 0;
            // Hold both actors at their original positions during the legacy fade-out.
            player = new DefensiveParryApproachMotor(plan.ProtectedPlayer, plan.ProtectedPlayerRequest.Footprint,
                plan.ProtectedPlayer.transform.position, plan.Seconds, ~0);
            partner = new DefensiveParryApproachMotor(plan.PartnerGuard.ActorContext, plan.PartnerRequest.Footprint,
                plan.PartnerGuard.ActorContext.transform.position, plan.Seconds, ~0);
            IsWaitingForWarp = true;
            return plan.PartnerGuard.BeginCustomWarp(CompleteWarp);
        }
        if (plan.PlayerGuard != null)
            player = new DefensiveParryApproachMotor(plan.PlayerGuard.ActorContext, plan.PlayerRequest.Footprint,
                plan.PlayerPose.StartPosition, plan.Seconds, ~0);
        if (plan.PartnerGuard != null)
            partner = new DefensiveParryApproachMotor(plan.PartnerGuard.ActorContext, plan.PartnerRequest.Footprint,
                plan.PartnerPose.StartPosition, plan.Seconds, ~0);
        if (player != null && partner != null)
        {
            var playerRoot = plan.ProtectedPlayer != null ? plan.ProtectedPlayer.transform : plan.PlayerGuard.ActorContext.transform;
            pairSpeed = Mathf.Max(Vector3.Distance(playerRoot.position, player.Destination),
                Vector3.Distance(plan.PartnerGuard.ActorContext.transform.position, partner.Destination)) / plan.Seconds;
        }
        return true;
    }

    bool CompleteWarp()
    {
        if (disposed || !DefensiveParryController.TryValidateCustomLanding(plan.ProtectedPlayerRequest, out var playerPose) ||
            !DefensiveParryController.TryValidateCustomLanding(plan.PartnerRequest, out var allyPose) ||
            Vector3.Distance(playerPose.StartPosition, plan.ProtectedPlayerPose.StartPosition) > .01f ||
            Vector3.Distance(allyPose.StartPosition, plan.PartnerPose.StartPosition) > .01f) return false;
        // Neither actor moves unless both reserved destinations are still safe.
        player.Release(); partner.Release();
        Place(plan.ProtectedPlayer, playerPose);
        Place(plan.PartnerGuard.ActorContext, allyPose);
        Physics.SyncTransforms();
        player = new DefensiveParryApproachMotor(plan.ProtectedPlayer, plan.ProtectedPlayerRequest.Footprint,
            playerPose.StartPosition, plan.Seconds, ~0);
        partner = new DefensiveParryApproachMotor(plan.PartnerGuard.ActorContext, plan.PartnerRequest.Footprint,
            allyPose.StartPosition, plan.Seconds, ~0);
        IsWaitingForWarp = false;
        return true;
    }

    static void Place(CharacteContext actor, CharacterPlacementResult pose)
    {
        actor.transform.SetPositionAndRotation(pose.StartPosition, pose.StartRotation);
        CharacterMovementMotor.SyncAgent(actor.NavigationAgent, actor.transform);
    }
    public bool Advance(float dt)
    {
        if ((plan.PlayerGuard != null && !plan.PlayerGuard.IsExecuting) || (plan.PartnerGuard != null && !plan.PartnerGuard.IsExecuting))
        { FailureReason = "Guard ended during custom slide"; return false; }
        // Planning checks the two paths on a shared clock. Advancing a whole frame
        // for one actor first can cross the other's temporary position at low FPS.
        // Interleave short swept steps, retaining all world/body collision checks.
        float advanceTime = Mathf.Min(Mathf.Max(0f, dt), plan.Seconds * Mathf.Max(0f, 1f - Progress));
        int steps = Mathf.Max(1, Mathf.CeilToInt(advanceTime * pairSpeed / .05f));
        float stepTime = advanceTime > 0f ? advanceTime / steps : dt;
        for (int i = 0; i < steps; i++)
        {
            if (player != null && !player.Advance(stepTime)) { FailureReason = player.FailureReason; return false; }
            if (partner != null && !partner.Advance(stepTime)) { FailureReason = partner.FailureReason; return false; }
        }
        if (Progress >= 1f)
        {
            plan.PlayerGuard?.FinishCustomSlide();
            plan.PartnerGuard?.FinishCustomSlide();
        }
        return true;
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (plan.WarpsSubstitute) plan.PartnerGuard.CancelPendingCustomWarp();
        player?.Release(); partner?.Release();
        if (plan.ProtectedPlayer != null)
        {
            plan.ProtectedPlayer.FieldAllyMember?.ReleaseReservation(this);
            CharacterPlacementReservationRegistry.Shared.Release(protectedReservation);
            protectedReservation = default;
            if (protectedMovementToken != 0) plan.ProtectedPlayer.movement?.ReleaseSuspensionToken(protectedMovementToken);
            protectedMovementToken = 0;
        }
    }
}
