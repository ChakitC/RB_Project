using UnityEngine;

public sealed partial class DefensiveParryController
{
    System.Func<bool> customWarpPlacement;

    internal bool BeginCustomWarp(System.Func<bool> place)
    {
        if (!active || arrived || place == null) return false;
        customWarpPlacement = place;
        BeginWarpVisibility();
        return active;
    }

    internal void CancelPendingCustomWarp()
    {
        if (customWarpPlacement == null) return;
        customWarpPlacement = null;
        if (warpVisibility == null) return;
        warpVisibility.Disappeared -= OnWarpHidden;
        warpVisibility.SetVisibleImmediate();
        warpVisibility = null;
    }

    internal bool TryCustomPose(PlayerContext issuer, DefensiveParryAttack source, Vector3 desired, Quaternion rotation,
        out CharacterPlacementRequest placement, out CharacterPlacementResult pose, bool requireTravel = true)
    {
        placement = null; pose = default;
        if (!CanStartGuard(issuer, source) || !TryGetFootprint(out var shape)) return false;
        placement = new CharacterPlacementRequest(ctx.transform, ResolvePlacementBody(), shape, ctx.TargetIdentity,
            source.transform, CharacterPlacementRequest.AnchorSnapshot.Capture(source.transform),
            new[] { new CharacterPlacementRequest.Candidate(desired, rotation, 0, 0) },
            null, 0f, null, worldLayers, ~0, null, this, false, false, true,
            runtimePolicy: CharacterPlacementRuntimePolicy.CreateDefault(true, .2f,
                QueryTriggerInteraction.Ignore, collisionPadding: 0f), poseValidator: HasLandingGround);
        return ResolveCooperativePose(placement, out pose) && Vector3.Distance(desired, pose.StartPosition) < .2f &&
            (!requireTravel || DefensiveParryApproachMotor.CanTravel(ctx, shape, pose.StartPosition, ~0));
    }

    internal static bool TryValidateCustomLanding(CharacterPlacementRequest placement, out CharacterPlacementResult pose)
        => ResolveCooperativePose(placement, out pose);

    internal bool TryBeginCustomSlide(CooperativeParrySession owner, PlayerContext issuer, DefensiveParryAttack source,
        CharacterPlacementRequest placement)
    {
        if (!CanStartGuard(issuer, source) || !ResolveCooperativePose(placement, out var pose)) return false;
        bool self = ctx == issuer;
        if (!(self ? member.TryReserve(this) : member.TryBeginTransientExecution(this, protectActor: false, allowCollisionOverride: false))) return false;
        if (!CharacterPlacementReservationRegistry.Shared.TryReserve(placement, pose, out _))
        { if (self) member.ReleaseReservation(this); else member.EndTransientExecution(this); return false; }
        cooperativePlayerReservation = self; cooperativeSession = owner;
        attack = source; player = issuer; request = source.RequestId; life = ctx.LifeGeneration;
        CaptureRecoil(source); playerLife = issuer.LifeGeneration; sessionDefinition = ctx.baseStats;
        active = true; arrived = false; impact = false; elapsed = slideElapsed = slideApplied = 0f;
        slideFootprint = placement.Footprint;
        selfControlToken = ctx.stateHub != null ? ctx.stateHub.AcquireExternalControlBlockToken(
            ControlBlockFlags.Move | ControlBlockFlags.Rotate | ControlBlockFlags.Shoot | ControlBlockFlags.Skill, nameof(DefensiveParryController)) : 0;
        if (self)
        {
            selfMovement = issuer.movement;
            if (selfMovement != null) cooperativeMovementToken = selfMovement.AcquireSuspensionToken();
            issuer.MeleeController?.InterruptMelee();
        }
        ctx.transform.rotation = pose.StartRotation;
        ResolveActiveGuardOffset(); ctx.AnimBrain.PlaybackEvent += OnPlayback;
        if (!ctx.AnimDriver.TryBeginParry(request)) { Cancel(); return false; }
        BeginDamageProtection();
        Accepted?.Invoke(this);
        return active;
    }

    internal void FinishCustomSlide()
    {
        if (!active || arrived) return;
        arrived = true; ResolveActiveGuardOffset(); Arrived?.Invoke(this);
    }

    internal void BeginCustomShot()
    {
        shotCamera = GameplayCameraDirector.BeginParry(this, player, ctx.transform, loadedProfile);
    }
}
