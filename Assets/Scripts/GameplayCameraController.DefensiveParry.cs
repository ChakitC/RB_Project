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
    float parryShotWeight, parryShotHold;
    readonly RaycastHit[] parryShotObstacleHits = new RaycastHit[16];
    public bool IsDefensiveParryShotActive => parryShotOwner != null || parryShotWeight > 0f;

    public bool BeginCooperativeParryShot(object owner, PlayerContext player, Transform helper, Transform caster,
        DefensiveParryActorProfile settings)
    {
        if (!BeginDefensiveParryShot(owner, player, player.transform, settings)) return false;
        cooperativeShotAlly = helper; cooperativeShotCaster = caster;
        cooperativeShotBasePosition = parryLocalPosition;
        cooperativeApproachEuler = parryLocalEulerAngles;
        cooperativeApproachFov = parryFieldOfView;
        cooperativeStrugglePosition = settings != null ? settings.cooperativeCameraLocalPosition : new Vector3(1.9f, 2.2f, -3.4f);
        cooperativeStruggleEuler = settings != null ? settings.cooperativeCameraLocalEulerAngles : new Vector3(10f, -12f, 8f);
        cooperativeStruggleFov = Mathf.Clamp(settings != null ? settings.cooperativeCameraFieldOfView : 55f, 20f, 100f);
        cooperativeFramingBlendSeconds = Mathf.Max(.01f, settings != null ? settings.cooperativeCameraBlendSeconds : .2f);
        cooperativeFramingWeight = 0f;
        ConfigureCooperativeShake(settings);
        return true;
    }

    public bool BeginDefensiveParryShot(object owner, PlayerContext player, Transform guard)
        => BeginDefensiveParryShot(owner, player, guard, null);

    public bool BeginDefensiveParryShot(object owner, PlayerContext player, Transform guard, DefensiveParryActorProfile settings)
    {
        if (settings != null && !settings.cameraEnabled) return false;
        if (owner == null || player == null || guard == null || !GameplayInputEnabled ||
            player != playerContext || followUpProfile != null || virtualCamera == null ||
            (brain != null && brain.ActiveVirtualCamera != null && !ReferenceEquals(brain.ActiveVirtualCamera, virtualCamera))) return false;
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
        cooperativeShotAlly = cooperativeShotCaster = null;
        parryShotActor = guard;
        parryShotOrigin = player.transform.position;
        parryShotHeading = Quaternion.Euler(0, guard.eulerAngles.y, 0);
        parryShotHold = 0f;
        return true;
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
    }

    void ClearDefensiveParryShot()
    {
        ResetCooperativeShake();
        ResetNormalParryShake();
        parryShotOwner = null; parryShotActor = null;
        cooperativeShotAlly = cooperativeShotCaster = null;
        parryShotWeight = parryShotHold = 0f;
    }

    void TickDefensiveParryShot()
    {
        if (!IsDefensiveParryShotActive) return;
        if (!GameplayInputEnabled || followUpProfile != null || playerContext == null ||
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
    }

    void TickCooperativeFraming(float deltaTime)
    {
        // Begin the closer, left-weighted composition at contact, not during approach.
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
            if ((cooperativeShotAlly != null && collider.transform.IsChildOf(cooperativeShotAlly)) ||
                (cooperativeShotCaster != null && collider.transform.IsChildOf(cooperativeShotCaster))) continue;
            if (hits[i].distance >= distance) continue;
            nearest = hits[i];
            distance = nearest.distance;
        }
        return distance < float.PositiveInfinity;
    }
}
