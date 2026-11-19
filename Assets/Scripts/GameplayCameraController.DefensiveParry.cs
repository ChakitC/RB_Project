using UnityEngine;
using Unity.Cinemachine;

public partial class GameplayCameraController
{
    // Retain serialized fields/API for existing scenes and legacy callers.
    // Guard-driven shots overwrite these runtime copies from the actor's SO at entry.
    [UnityEngine.Serialization.FormerlySerializedAs("blockLocalPosition")]
    [HideInInspector] public Vector3 parryLocalPosition = new Vector3(2.65f, 1.55f, -1.91f);
    [UnityEngine.Serialization.FormerlySerializedAs("blockLocalEulerAngles")]
    [HideInInspector] public Vector3 parryLocalEulerAngles = new Vector3(-0.35f, -35.39f, 10.49f);
    [UnityEngine.Serialization.FormerlySerializedAs("blockFieldOfView")]
    [HideInInspector] public float parryFieldOfView = 60f;
    [UnityEngine.Serialization.FormerlySerializedAs("blockBlendInSeconds")]
    [HideInInspector] public float parryBlendInSeconds = 0.16f;
    [UnityEngine.Serialization.FormerlySerializedAs("blockHoldSeconds")]
    [HideInInspector] public float parryHoldSeconds = 0.12f;
    [UnityEngine.Serialization.FormerlySerializedAs("blockBlendOutSeconds")]
    [HideInInspector] public float parryBlendOutSeconds = 0.4f;
    object parryShotOwner;
    Transform parryShotActor;
    Transform cooperativeShotAlly, cooperativeShotCaster;
    Vector3 cooperativeShotBasePosition;
    Vector3 cooperativeApproachEuler, cooperativeStrugglePosition, cooperativeStruggleEuler;
    float cooperativeApproachFov, cooperativeStruggleFov, cooperativeFramingBlendSeconds, cooperativeFramingWeight;
    Vector3 parryShotOrigin;
    Quaternion parryShotHeading;
    bool parryShotMirrored;
    float parryShotWeight, parryShotHold;
    readonly RaycastHit[] parryShotObstacleHits = new RaycastHit[16];
    public bool IsDefensiveParryShotActive => parryShotOwner != null || parryShotWeight > 0f;
    public bool IsCooperativeParryShotMirrored(object owner) => owner != null &&
        ReferenceEquals(owner, parryShotOwner) && cooperativeShotAlly != null && parryShotMirrored;
    public bool IsDefensiveParryParticipant(CharacteContext actor) => actor != null && parryShotOwner != null &&
        (actor.transform == parryShotActor || actor.transform == cooperativeShotAlly || actor.transform == cooperativeShotCaster);

    public bool BeginCooperativeParryShot(object owner, PlayerContext player, Transform helper, Transform caster,
        DefensiveParryActorProfile settings)
    {
        if (!TryBeginDefensiveParryShot(owner, player, player != null ? player.transform : null,
            settings, helper, caster)) return false;
        cooperativeShotBasePosition = parryLocalPosition;
        cooperativeApproachEuler = parryLocalEulerAngles;
        cooperativeApproachFov = parryFieldOfView;
        cooperativeStrugglePosition = settings != null ? settings.cooperativeCameraLocalPosition : new Vector3(1.9f, 2.2f, -3.4f);
        cooperativeStruggleEuler = settings != null ? settings.cooperativeCameraLocalEulerAngles : new Vector3(10f, -12f, 8f);
        if (parryShotMirrored) MirrorDefensiveParryPose(ref cooperativeStrugglePosition, ref cooperativeStruggleEuler);
        cooperativeStruggleFov = Mathf.Clamp(settings != null ? settings.cooperativeCameraFieldOfView : 55f, 20f, 100f);
        cooperativeFramingBlendSeconds = Mathf.Max(.01f, settings != null ? settings.cooperativeCameraBlendSeconds : .2f);
        cooperativeFramingWeight = 0f;
        ConfigureCooperativeShake(settings);
        return true;
    }

    public bool BeginDefensiveParryShot(object owner, PlayerContext player, Transform guard)
        => BeginDefensiveParryShot(owner, player, guard, null);

    public bool BeginDefensiveParryShot(object owner, PlayerContext player, Transform guard, DefensiveParryActorProfile settings)
        => TryBeginDefensiveParryShot(owner, player, guard, settings, null, null);

    bool TryBeginDefensiveParryShot(object owner, PlayerContext player, Transform guard,
        DefensiveParryActorProfile settings, Transform helper, Transform caster)
    {
        if (settings != null && !settings.cameraEnabled) return false;
        if (owner == null || player == null || guard == null || !GameplayInputEnabled ||
            player != playerContext || virtualCamera == null ||
            (brain != null && brain.ActiveVirtualCamera != null && !ReferenceEquals(brain.ActiveVirtualCamera, virtualCamera))) return false;
        if (!GameplayCameraDirector.TryBeginCombatShot(owner, GameplayCameraShot.Parry, out var handle)) return false;
        parryShot = handle;
        // Snapshot all shot settings, including the return blend, so editing/replacing a
        // shared profile cannot change an in-flight shot or another guard's cleanup.
        if (settings != null)
        {
            parryLocalPosition = settings.cameraLocalPosition;
            parryLocalEulerAngles = settings.cameraLocalEulerAngles;
            parryFieldOfView = Mathf.Clamp(settings.cameraFieldOfView, 20f, 100f);
            parryBlendInSeconds = Mathf.Max(.01f, settings.cameraBlendInSeconds);
            parryHoldSeconds = Mathf.Max(0f, settings.cameraHoldSeconds);
            parryBlendOutSeconds = Mathf.Max(.01f, settings.cameraBlendOutSeconds);
        }
        parryShotOwner = owner;
        ResetCooperativeShake();
        ConfigureNormalParryShake(settings);
        // Set participants before Auto's obstruction queries so their colliders do not
        // masquerade as walls when selecting the side of a Cooperative shot.
        cooperativeShotAlly = helper; cooperativeShotCaster = caster;
        parryShotActor = guard;
        parryShotOrigin = player.transform.position;
        parryShotHeading = Quaternion.Euler(0, guard.eulerAngles.y, 0);
        ConfigureDefensiveParrySide(settings != null ? settings.cameraSide : DefensiveParryCameraSide.Right);
        parryShotHold = 0f;
        return true;
    }

    void ConfigureDefensiveParrySide(DefensiveParryCameraSide side)
    {
        parryShotMirrored = side == DefensiveParryCameraSide.Left ||
            (side == DefensiveParryCameraSide.Auto && PreferLeftDefensiveParrySide());
        if (parryShotMirrored) MirrorDefensiveParryPose(ref parryLocalPosition, ref parryLocalEulerAngles);
    }

    static void MirrorDefensiveParryPose(ref Vector3 position, ref Vector3 euler)
    {
        position.x = -position.x;
        euler.y = -euler.y;
        euler.z = -euler.z;
    }

    bool PreferLeftDefensiveParrySide()
    {
        Vector3 right = parryShotOrigin + parryShotHeading * parryLocalPosition;
        Vector3 leftLocal = parryLocalPosition;
        leftLocal.x = -leftLocal.x;
        Vector3 left = parryShotOrigin + parryShotHeading * leftLocal;
        Vector3 origin = parryShotOrigin + Vector3.up * 1.2f;
        float rightClearance = DefensiveParryCameraClearance(origin, right);
        float leftClearance = DefensiveParryCameraClearance(origin, left);
        // Prefer a fully clear shot, then a materially less obstructed one. Tiny
        // clearance differences retain the shorter transition from the live camera.
        if ((leftClearance >= 1f) != (rightClearance >= 1f)) return leftClearance >= 1f;
        if (Mathf.Abs(leftClearance - rightClearance) > .05f) return leftClearance > rightClearance;
        if (gameplayCamera == null) return false;
        Vector3 current = gameplayCamera.transform.position;
        return (current - left).sqrMagnitude + .001f < (current - right).sqrMagnitude;
    }

    float DefensiveParryCameraClearance(Vector3 origin, Vector3 desired)
    {
        Vector3 delta = desired - origin;
        return TryGetDefensiveParryObstacle(origin, delta, out var hit)
            ? Mathf.Clamp01(Mathf.Max(0f, hit.distance - .03f) / delta.magnitude) : 1f;
    }

    public void EndDefensiveParryShot(object owner, bool hold)
    {
        if (!ReferenceEquals(owner, parryShotOwner)) return;
        ResetCooperativeShake();
        ResetNormalParryShake();
        parryShotOwner = null;
        parryShotActor = null;
        cooperativeShotAlly = cooperativeShotCaster = null;
        parryShotHold = hold ? parryHoldSeconds : 0f;
        if (parryShotWeight <= 0f) ClearDefensiveParryShot();
    }

    void ClearDefensiveParryShot()
    {
        GameplayCameraDirector.Finish(parryShot);
        parryShot = null;
        ResetCooperativeShake();
        ResetNormalParryShake();
        parryShotOwner = null; parryShotActor = null;
        cooperativeShotAlly = cooperativeShotCaster = null;
        parryShotWeight = parryShotHold = 0f;
    }

    void TickDefensiveParryShot()
    {
        if (!IsDefensiveParryShotActive) return;
        if (!GameplayInputEnabled || playerContext == null ||
            playerContext.HealthSystem == null || !playerContext.HealthSystem.IsAlive ||
            (brain != null && brain.ActiveVirtualCamera != null && !ReferenceEquals(brain.ActiveVirtualCamera, virtualCamera)))
        { ClearDefensiveParryShot(); return; }
        if (parryShotOwner != null && (parryShotActor == null || !parryShotActor.gameObject.activeInHierarchy))
            EndDefensiveParryShot(parryShotOwner, false);
        if (parryShotOwner != null && cooperativeShotAlly != null && cooperativeShotCaster != null)
        {
            TickCooperativeFraming(GlobalTimeScaleManager.Instance.IsPaused ? 0f : Time.unscaledDeltaTime);
        }
        float delta = Time.unscaledDeltaTime;
        AdvanceNormalParryShake(delta, GlobalTimeScaleManager.Instance.IsPaused);
        if (parryShotOwner == null && parryShotHold > 0f)
        { parryShotHold = Mathf.Max(0f, parryShotHold - delta); return; }
        bool active = parryShotOwner != null;
        parryShotWeight = Mathf.MoveTowards(parryShotWeight, active ? 1f : 0f,
            delta / Mathf.Max(0.01f, active ? parryBlendInSeconds : parryBlendOutSeconds));
        if (!active && parryShotWeight <= 0f) ClearDefensiveParryShot();
    }

    void TickCooperativeFraming(float deltaTime)
    {
        // Begin the closer composition at contact, retaining the side chosen at entry.
        cooperativeFramingWeight = Mathf.MoveTowards(cooperativeFramingWeight, cooperativeShakeStarted ? 1f : 0f,
            deltaTime / Mathf.Max(.01f, cooperativeFramingBlendSeconds));
        float t = Mathf.SmoothStep(0f, 1f, cooperativeFramingWeight);
        Vector3 position = Vector3.Lerp(cooperativeShotBasePosition, cooperativeStrugglePosition, t);
        Quaternion localRotation = Quaternion.Slerp(Quaternion.Euler(cooperativeApproachEuler),
            Quaternion.Euler(cooperativeStruggleEuler), t);
        parryLocalEulerAngles = localRotation.eulerAngles;
        parryFieldOfView = Mathf.Lerp(cooperativeApproachFov, cooperativeStruggleFov, t);
        parryShotOrigin = playerContext.transform.position;
        var bounds = new Bounds(parryShotActor.position + Vector3.up * 1.1f, new Vector3(1.3f, 2.4f, 1.3f));
        bounds.Encapsulate(new Bounds(cooperativeShotAlly.position + Vector3.up * 1.1f, new Vector3(1.3f, 2.4f, 1.3f)));
        float retreat = CooperativeFramingRetreat(bounds, parryShotOrigin + parryShotHeading * position,
            parryShotHeading * localRotation, parryFieldOfView, gameplayCamera != null ? gameplayCamera.aspect : 16f / 9f);
        parryLocalPosition = position - localRotation * Vector3.forward * retreat;
    }

    static float CooperativeFramingRetreat(Bounds bounds, Vector3 position, Quaternion rotation, float fov, float aspect)
    {
        // Fit padded body bounds inside the central 85% of the frame. Only dolly
        // backwards: repeated updates cannot accumulate distance or change the angle.
        float vertical = Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * .85f;
        float horizontal = vertical * Mathf.Max(.1f, aspect);
        Quaternion inverse = Quaternion.Inverse(rotation);
        float retreat = 0f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
            Vector3 view = inverse * (point - position);
            retreat = Mathf.Max(retreat, Mathf.Max(Mathf.Abs(view.x) / horizontal - view.z,
                Mathf.Abs(view.y) / vertical - view.z));
        }
        return retreat;
    }

    internal void ApplyDefensiveParryShot(ref CameraState state)
    {
        if (parryShotWeight <= 0f) return;
        // Read the live Player position at camera evaluation, after movement/recoil.
        // Keep the accepted heading so turning does not swing the Parry shot around.
        if (playerContext != null) parryShotOrigin = playerContext.transform.position;
        float weight = Mathf.SmoothStep(0f, 1f, parryShotWeight);
        Vector3 desired = parryShotOrigin + parryShotHeading * parryLocalPosition;
        Vector3 origin = parryShotOrigin + Vector3.up * 1.2f;
        Vector3 delta = desired - origin;
        if (TryGetDefensiveParryObstacle(origin, delta, out var hit))
            desired = origin + delta.normalized * Mathf.Max(0f, hit.distance - 0.03f);
        state.RawPosition = Vector3.Lerp(state.RawPosition, desired - state.PositionCorrection, weight);
        Quaternion rotation = parryShotHeading * Quaternion.Euler(parryLocalEulerAngles) *
            Quaternion.Euler(SampleCooperativeShake() + SampleNormalParryShake());
        state.RawOrientation = Quaternion.Slerp(state.RawOrientation,
            rotation * Quaternion.Inverse(state.OrientationCorrection), weight);
        var lens = state.Lens;
        lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, parryFieldOfView, weight);
        state.Lens = lens;
    }

    bool TryGetDefensiveParryObstacle(Vector3 origin, Vector3 delta, out RaycastHit nearest)
    {
        nearest = default;
        if (delta.sqrMagnitude <= 0.001f) return false;
        int count = Physics.SphereCastNonAlloc(origin, 0.15f, delta.normalized, parryShotObstacleHits,
            delta.magnitude, ResolveCameraObstacleMask(), QueryTriggerInteraction.Ignore);
        var hits = parryShotObstacleHits;
        // NonAlloc results are unordered and may omit a wall when the buffer is full.
        // Only dense casts allocate, so ignoring Player can never hide a wall behind it.
        if (count == hits.Length)
        {
            hits = Physics.SphereCastAll(origin, 0.15f, delta.normalized, delta.magnitude,
                ResolveCameraObstacleMask(), QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }
        float distance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var collider = hits[i].collider;
            if (collider == null || (playerContext != null && (collider == playerContext.cc ||
                collider.transform.IsChildOf(playerContext.transform)))) continue;
            if (parryShotActor != null && collider.transform.IsChildOf(parryShotActor)) continue;
            if ((cooperativeShotAlly != null && collider.transform.IsChildOf(cooperativeShotAlly)) ||
                (cooperativeShotCaster != null && collider.transform.IsChildOf(cooperativeShotCaster))) continue;
            if (hits[i].distance >= distance) continue;
            nearest = hits[i];
            distance = nearest.distance;
        }
        return distance < float.PositiveInfinity;
    }
}
