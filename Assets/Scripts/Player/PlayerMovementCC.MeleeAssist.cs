using UnityEngine;

public partial class PlayerMovementCC
{
    int approachRequest;
    Vector2 approachWindow;
    Vector3 approachDirection, approachDestination;
    float approachBudget, approachMaxDistance, approachProgress, approachStopDistance;
    TargetedSkillRootMotionTrajectory approachPath;
    Vector3 approachClipEnd;
    bool meleeFacingHeld;

    // Stop distance belongs to the whole accepted Action, independently of its extra-slide window.
    // Use the live step so a buffered Action cannot inherit the preceding Action's distance.
    bool TryGetMeleeStopOffset(out Vector3 offset, out float stopDistance)
    {
        offset = Vector3.zero;
        stopDistance = 0f;
        if (!_brain || !_brain.IsMeleePlaybackActive || !actorRoot || !_characterController ||
            !TryGetMeleeFacingTarget(out var target)) return false;
        stopDistance = _brain.CurrentMeleeStep.approachStopDistance;
        return float.IsFinite(stopDistance) && stopDistance >= 0f &&
            TryGetMeleeTargetOffset(target, out offset, requireHeightOverlap: false);
    }

    internal Vector3 ConstrainMeleeRootMotion(Vector3 delta)
    {
        if (!TryGetMeleeStopOffset(out var offset, out float stopDistance)) return delta;
        float gap = offset.magnitude;
        Vector3 direction = offset;
        // ClosestPoint returns the probe itself when already inside the target body.
        // Never push the player back out to Stop Distance; only remove further inward travel.
        if (direction.sqrMagnitude < .000001f && TryGetMeleeFacingTarget(out var target))
            direction = Vector3.ProjectOnPlane(target.transform.position - actorRoot.position, Vector3.up);
        if (direction.sqrMagnitude < .000001f) return new Vector3(0f, delta.y, 0f);
        direction.Normalize();
        float inward = Vector3.Dot(delta, direction);
        float allowed = Mathf.Max(0f, gap - stopDistance);
        if (inward > allowed)
        {
            // Shorten the planar path instead of projecting it onto the target's side.
            // Projection turns a blocked forward burst into a large sideways orbit.
            float fraction = allowed / inward;
            delta.x *= fraction;
            delta.z *= fraction;
        }
        return delta;
    }

    bool HoldMeleeFacingAtCloseRange()
    {
        if (!TryGetMeleeStopOffset(out var offset, out float stopDistance))
        {
            meleeFacingHeld = false;
            return false;
        }
        // Hysteresis avoids switching between tracking and holding at the stopping boundary.
        float radius = Mathf.Max(stopDistance, _characterController.bounds.extents.x);
        meleeFacingHeld = offset.magnitude <= radius + (meleeFacingHeld ? .2f : .05f);
        return meleeFacingHeld;
    }

    internal void BeginMeleeStepAssist(int requestId, SkillComboStep step)
    {
        approachRequest = 0;
        var window = step.approachWindowN;
        if (!isActiveAndEnabled || !_brain || !actorRoot || !_characterController ||
            !(step.approachMaxDistance > 0 && step.approachStopDistance >= 0 &&
              window.x >= 0 && window.y > window.x && window.y <= 1) ||
            !TryGetMeleeFacingTarget(out var target) || !TryGetMeleeTargetOffset(target, out var offset))
            return;

        float gap = offset.magnitude - step.approachStopDistance;
        if (gap <= 0f) return;
        Vector3 direction = offset.normalized;
        approachPath = null;
        var animator = _brain.BoundAnimator;
        if (_brain.RootMotionActive && animator &&
            TargetedSkillRootMotionTrajectoryCache.TryGet(step.executionSkill.skillClip.Clip, animator, out var path, out _) &&
            path.TrySample(window.y, out var end))
        {
            approachPath = path;
            approachClipEnd = end.localPosition;
        }

        approachRequest = requestId;
        approachWindow = window;
        approachDirection = direction;
        approachDestination = actorRoot.position + direction * gap;
        approachBudget = approachMaxDistance = step.approachMaxDistance;
        approachStopDistance = step.approachStopDistance;
        approachProgress = 0f;
    }

    void LateUpdate()
    {
        if (approachRequest == 0) return;
        if (suspensionTokens.Count != 0 || !_brain.IsMeleePlaybackActive ||
            !_brain.TryGetActiveSkillNormalizedTime(approachRequest, out float time) ||
            (_characteContext.DefensiveParryAttack && _characteContext.DefensiveParryAttack.IsTimedApproach) ||
            !TryGetMeleeFacingTarget(out var target) || !TryGetMeleeTargetOffset(target, out var offset))
        {
            approachRequest = 0;
            return;
        }

        // Sample after the Animator has moved the actor. Neither a receding target nor
        // blocked travel can increase the distance committed to this particular Action.
        float progress = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(approachWindow.x, approachWindow.y, time));
        if (progress <= approachProgress) return;
        float weight = progress - approachProgress;
        float fraction = weight / (1f - approachProgress);
        approachProgress = progress;
        float remaining = Vector3.Dot(approachDestination - actorRoot.position, approachDirection);
        if (progress >= 1f) approachRequest = 0;
        // Raw clips can start several metres from their import origin. Credit actual movement
        // already applied by the blended Animator and only predict the still-unplayed segment.
        if (approachPath != null && _brain.RootMotionActive && time < approachWindow.y &&
            approachPath.TrySample(time, out var current))
        {
            Vector3 future = _brain.BoundAnimator.transform.rotation * (approachClipEnd - current.localPosition);
            remaining -= Mathf.Max(0f, Vector3.Dot(future, approachDirection));
        }
        if (!(remaining > 0f && remaining <= approachBudget + .001f)) return;
        float liveGap = Vector3.Dot(offset, approachDirection) - approachStopDistance;
        float distance = Mathf.Min(Mathf.Min(remaining, approachBudget) * fraction,
            Mathf.Min(liveGap, approachMaxDistance * weight));
        if (distance <= 0f) { approachRequest = 0; return; }
        approachBudget -= distance;

        // Other bodies still block the extra assist even when the clip's collision policy ignores them.
        int excludedBodies = _characterController.excludeLayers.value & characterSeparationLayers.value;
        if (excludedBodies != 0)
        {
            var bounds = _characterController.bounds;
            float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            Vector3 half = Vector3.up * Mathf.Max(0f, bounds.extents.y - radius);
            var shape = new CharacterBodySweepShape(CharacterBodySweepKind.Capsule, bounds.center + half,
                bounds.center - half, radius, Vector3.zero, Quaternion.identity);
            distance = CharacterBodySweepUtility.ResolveAllowedDistance(shape, approachDirection, distance,
                .02f, excludedBodies, QueryTriggerInteraction.Ignore, actorRoot);
        }
        ApplyMovement(approachDirection * distance);
        AnimationVfxFollowAnchor.RefreshAfterActorMovement(actorRoot);
    }

    bool TryGetMeleeTargetOffset(CharacteContext target, out Vector3 offset, bool requireHeightOverlap = true)
    {
        Vector3 origin = actorRoot.position;
        offset = target.transform.position - origin;
        Collider body = target.cc && target.cc.enabled ? target.cc : target.ColliderRefs?.CharacterPositionCollider;
        if (body && body.enabled && body.gameObject.activeInHierarchy)
        {
            Bounds bounds = body.bounds;
            var player = _characterController.bounds;
            if (requireHeightOverlap && (player.min.y > bounds.max.y || player.max.y < bounds.min.y)) return false;
            Vector3 probe = new Vector3(origin.x, bounds.center.y, origin.z);
            if (body is CharacterController)
            {
                Vector3 toCenter = bounds.center - probe;
                offset = toCenter.normalized * Mathf.Max(0f, toCenter.magnitude - bounds.extents.x);
            }
            else
            {
                Vector3 edge = body is MeshCollider mesh && !mesh.convex
                    ? bounds.ClosestPoint(probe) : body.ClosestPoint(probe);
                offset = edge - probe;
            }
        }
        else if (requireHeightOverlap && Mathf.Abs(offset.y) > .75f) return false;
        offset.y = 0f;
        return true;
    }
}
