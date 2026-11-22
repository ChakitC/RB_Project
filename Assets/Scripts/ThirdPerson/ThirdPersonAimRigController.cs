using Animancer;
using UnityEngine;

[DefaultExecutionOrder(10100)]
[DisallowMultipleComponent]
public sealed class ThirdPersonAimRigController : MonoBehaviour, IUpdatable
{

    [SerializeField] private CharacteContext characterContext;
    [SerializeField, Min(0f)] private float blendSpeed = 12f;

    Animator animator;
    [SerializeField] Transform spine;
    [SerializeField] Transform chest;
    Transform upperChest;
    AIAimTargetDriver aiAimTargetDriver;
    readonly ThirdPersonCharacterProfile fallbackProfile =
        ThirdPersonCharacterProfile.CreateDefault();
    float currentWeight;
    float currentPitch;
    float currentAerialYaw;
    bool missingBoneMapWarningIssued;

    ThirdPersonAimBoneMap aimMap;
    ThirdPersonAimBoneMap boundMap;
    Transform rightBarrel, leftBarrel;
    WeaponAimIKChain rightChain, leftChain;
    Vector3 lastAimPoint;
    Vector3 lastLocalAimPoint;
    float targetBlend;
    bool warnedBinding;

    AnimancerGraph hookedGraph;
    int IUpdatable.UpdatableIndex { get; set; } = -1;

    CharacterAnimBrain observedBrain;

    private void Update()
    {
        var brain = characterContext ? characterContext.AnimBrain : null;
        if (!ReferenceEquals(brain, observedBrain))
        {
            if (observedBrain) observedBrain.AnimationBindingChanged -= OnAnimationBindingChanged;
            observedBrain = brain;
            if (observedBrain) observedBrain.AnimationBindingChanged += OnAnimationBindingChanged;
            OnAnimationBindingChanged();
        }
        if (hookedGraph == null) RestoreWeaponPose();
    }

    void OnAnimationBindingChanged()
    {
        ReleaseWeaponRig();
        var component = observedBrain && observedBrain.ActiveProfile && observedBrain.ActiveProfile.useWeaponAimIK
            ? observedBrain.BoundAnimancer : null;
        var graph = component && component.IsGraphInitialized ? component.Graph : null;
        if (!ReferenceEquals(graph, hookedGraph))
        {
            hookedGraph?.CancelPreUpdate(this);
            hookedGraph = graph;
            hookedGraph?.RequirePreUpdate(this);
        }
    }

    void IUpdatable.Update() => RestoreWeaponPose();

    void RestoreWeaponPose()
    {
        leftChain?.Restore();
        rightChain?.Restore();
    }

    void OnDisable()
    {
        if (observedBrain) observedBrain.AnimationBindingChanged -= OnAnimationBindingChanged;
        observedBrain = null;
        hookedGraph?.CancelPreUpdate(this);
        hookedGraph = null;
        ReleaseWeaponRig();
    }

    void ReleaseWeaponRig()
    {
        leftChain?.Release();
        rightChain?.Release();
        rightChain = leftChain = null;
        boundMap = null;
        rightBarrel = leftBarrel = null;
        targetBlend = 0f;
        warnedBinding = false;
    }

    void Awake()
    {
        ResolveReferences();
    }



    void LateUpdate()
    {
        ResolveReferences();
        if (characterContext == null) return;
        var brain = characterContext.AnimBrain;
        var profileAsset = brain != null ? brain.ActiveProfile : null;
        if (profileAsset != null && profileAsset.useWeaponAimIK)
        {
            var visual = characterContext.Visual;
            var source = characterContext.WeaponAim;
            var weapon = characterContext.WeaponSystem;
            bool aiming = brain.IsAerialSkillLoop || (characterContext is PlayerContext
                ? GameplayCameraDirector.HasCombatAlignment
                : weapon && (weapon.IsAiming || weapon.IsFiringHeld || weapon.IsFiringActivity));
            float weight = brain.GetWeaponAim(aiming, out var rightKick, out var leftKick, out var grip, out var gripWeight);
            var hub = characterContext.stateHub;
            if (hub && (!hub.IsAlive || hub.Isdown ||
                (!hub.CanRotate() && !brain.HasFullBodyAimTakeover && !brain.IsAerialSkillLoop)))
                weight = 0f;
            var right = visual ? visual.RightMuzzle : null;
            var left = visual ? visual.LeftMuzzle : null;
            BindWeaponRig(aimMap, right && right.IsValid ? right.FirePoint : null,
                left && left.IsValid ? left.FirePoint : null);
            if (!warnedBinding && visual && visual.isActiveAndEnabled && weapon && weapon.CurrentWeapon &&
                (!aimMap || (rightChain == null && leftChain == null) ||
                 (characterContext.baseStats && characterContext.baseStats.weaponHandMode ==
                    CharacterWeaponHandMode.BothHands && (rightChain == null || leftChain == null))))
            {
                warnedBinding = true;
                Debug.LogWarning($"Weapon aim binding incomplete for {name}: check the model's aim chains and mounted muzzle bindings.", this);
            }
            bool hasTarget = false;
            if (weight > 0f && brain.IsReleasingAimPose && targetBlend > 0f)
            {
                // The fading pose travels with the actor when free facing takes over from the reticle.
                lastAimPoint = characterContext.transform.TransformPoint(lastLocalAimPoint);
                hasTarget = source && source.isActiveAndEnabled && source.OwnerContext == characterContext;
            }
            else if (weight > 0f && source && source.OwnerContext == characterContext && source.TryGetAimSample(out var sample))
            {
                var origin = weapon ? weapon.FirePoint : null;
                lastAimPoint = origin ? WeaponAimResolver.ResolveAimPoint(origin.position, sample) : sample.Point;
                lastLocalAimPoint = characterContext.transform.InverseTransformPoint(lastAimPoint);
                hasTarget = true;
            }
            targetBlend = Mathf.MoveTowards(targetBlend, hasTarget ? 1f : 0f, blendSpeed * Time.deltaTime);
            ApplyWeaponAim(characterContext.transform, lastAimPoint, targetBlend * weight, rightKick, leftKick, grip, gripWeight);
            return;
        }
        if (!ReferenceEquals(boundMap, null)) ReleaseWeaponRig();
        if (animator == null || !HasAimBones())
        {
            return;
        }

        ThirdPersonCharacterProfile profile = characterContext != null &&
                                             characterContext.baseStats != null &&
                                             characterContext.baseStats.thirdPersonProfile != null
            ? characterContext.baseStats.thirdPersonProfile
            : fallbackProfile;

        float pitch = 0f;
        Vector3 aimPoint = default;
        bool active = CanApplyVisualAim() &&
                      TryResolveAimPoint(out aimPoint) &&
                      TryResolvePitch(aimPoint, profile, out pitch);
        if (active)
        {
            currentPitch = pitch;
            currentAerialYaw = 0f;
            if (characterContext.AnimBrain != null && characterContext.AnimBrain.IsAerialSkillLoop)
            {
                Vector3 direction = Vector3.ProjectOnPlane(aimPoint - characterContext.transform.position, Vector3.up);
                if (direction.sqrMagnitude > .0001f)
                    currentAerialYaw = Mathf.Clamp(Vector3.SignedAngle(characterContext.transform.forward, direction, Vector3.up),
                        -profile.maximumUpperBodyYaw, profile.maximumUpperBodyYaw);
            }
        }

        float targetWeight = active ? 1f : 0f;
        currentWeight = Mathf.MoveTowards(
            currentWeight,
            targetWeight,
            blendSpeed * Time.deltaTime);
        if (currentWeight <= 0.001f)
        {
            return;
        }

        float totalBoneWeight =
            GetActiveBoneWeight(spine, profile.spineAimWeight) +
            GetActiveBoneWeight(chest, profile.chestAimWeight) +
            GetActiveBoneWeight(upperChest, profile.upperChestAimWeight);
        if (totalBoneWeight <= 0.001f)
        {
            return;
        }

        float normalization = 1f / totalBoneWeight;
        Transform reference =
            characterContext != null ? characterContext.transform : transform;
        ApplyBonePitch(
            spine,
            currentPitch,
            profile.spineAimWeight * normalization * currentWeight,
            reference);
        ApplyBonePitch(
            chest,
            currentPitch,
            profile.chestAimWeight * normalization * currentWeight,
            reference);
        ApplyBonePitch(
            upperChest,
            currentPitch,
            profile.upperChestAimWeight * normalization * currentWeight,
            reference);
        ApplyAerialYaw(spine, profile.spineAimWeight * normalization * currentWeight);
        ApplyAerialYaw(chest, profile.chestAimWeight * normalization * currentWeight);
        ApplyAerialYaw(upperChest, profile.upperChestAimWeight * normalization * currentWeight);
    }

    internal void BindWeaponRig(ThirdPersonAimBoneMap map, Transform right, Transform left)
    {
        if (ReferenceEquals(boundMap, map) && ReferenceEquals(rightBarrel, right) &&
            ReferenceEquals(leftBarrel, left)) return;
        ReleaseWeaponRig();
        boundMap = map;
        rightBarrel = right;
        leftBarrel = left;
        if (!map) return;
        if (WeaponAimIKChain.CanBind(map.transform, map.primaryChain, map.rightMount, right))
            rightChain = new WeaponAimIKChain(map.transform, map.primaryChain, map.rightMount, right, map.rightFiringHand);
        var chain = map.secondaryChain != null && map.secondaryChain.Length > 0
            ? map.secondaryChain : (rightChain == null ? map.primaryChain : null);
        if (WeaponAimIKChain.CanBind(map.transform, chain, map.leftMount, left))
            leftChain = new WeaponAimIKChain(map.transform, chain, map.leftMount, left);
    }

    internal void ApplyWeaponAim(Transform facing, Vector3 point, float weight, Quaternion rightKick, Quaternion leftKick,
        WeaponRecoilSample.GripPose grip, float gripWeight)
    {
        RestoreWeaponPose();
        if (!boundMap || (weight <= 0f && gripWeight <= 0f)) return;
        var origin = boundMap.Chest ? boundMap.Chest.position : boundMap.transform.position;
        var direction = facing.InverseTransformDirection(point - origin);
        if (direction.sqrMagnitude < 0.0001f) weight = 0f;
        float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float pitch = Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        if (Mathf.Abs(yaw) > boundMap.yawLimit || Mathf.Abs(pitch) > boundMap.pitchLimit)
        {
            var clamped = Quaternion.Euler(-Mathf.Clamp(pitch, -boundMap.pitchLimit, boundMap.pitchLimit),
                Mathf.Clamp(yaw, -boundMap.yawLimit, boundMap.yawLimit), 0f) * Vector3.forward;
            point = origin + facing.TransformDirection(clamped) * direction.magnitude;
        }
        rightChain?.Solve(point, weight, rightKick, grip, gripWeight);
        leftChain?.Solve(point, weight, leftKick);
    }

    void ApplyAerialYaw(Transform bone, float weight)
    {
        if (bone != null && weight > 0f && Mathf.Abs(currentAerialYaw) > .001f)
            bone.rotation = Quaternion.AngleAxis(currentAerialYaw * weight, Vector3.up) * bone.rotation;
    }

    bool CanApplyVisualAim()
    {
        if (characterContext == null)
            return false;

        StateHub stateHub = characterContext.stateHub;
        if (stateHub != null &&
            (!stateHub.IsAlive || stateHub.Isdown || !stateHub.CanRotate()))
        {
            return false;
        }

        CharacterAnimBrain animBrain = characterContext.AnimBrain;
        return animBrain == null || animBrain.IsAerialSkillLoop || !animBrain.IsExclusiveLocomotionActive;
    }

    bool TryResolvePitch(
        Vector3 aimPoint,
        ThirdPersonCharacterProfile profile,
        out float pitch)
    {
        Transform reference =
            characterContext != null ? characterContext.transform : transform;
        Transform originBone = chest != null
            ? chest
            : upperChest != null
                ? upperChest
                : spine;
        Vector3 origin = originBone != null
            ? originBone.position
            : reference.position + Vector3.up;
        Vector3 direction = aimPoint - origin;
        if (direction.sqrMagnitude <= 0.0001f)
        {
            pitch = 0f;
            return false;
        }

        direction.Normalize();
        pitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) *
                Mathf.Rad2Deg;
        pitch = Mathf.Clamp(
            pitch,
            -profile.maximumUpperBodyPitch,
            profile.maximumUpperBodyPitch);
        return true;
    }

    bool TryResolveAimPoint(out Vector3 aimPoint)
    {
        aimPoint = Vector3.zero;
        if (characterContext == null)
            return false;

        if (characterContext is PlayerContext player)
        {
            ThirdPersonAimController aimController = player.thirdPersonAim;
            bool active = GameplayCameraDirector.HasCombatAlignment;
            if (aimController == null || !active)
                return false;

            aimPoint = aimController.AimPoint;
            return true;
        }

        WeaponSystem weapon = characterContext.WeaponSystem;
        bool weaponActive = weapon != null &&
                            (weapon.IsAiming || weapon.IsFiringActivity || weapon.IsFiringHeld);
        if (!weaponActive)
            return false;

        if (aiAimTargetDriver != null && aiAimTargetDriver.AimTarget != null)
        {
            aimPoint = aiAimTargetDriver.AimTarget.position;
            return true;
        }

        if (characterContext.EnegySystem != null &&
            characterContext.EnegySystem.AimTransform != null)
        {
            aimPoint = characterContext.EnegySystem.AimTransform.position;
            return true;
        }

        return false;
    }

    void ResolveReferences()
    {
        if (characterContext == null)
            characterContext = GetComponent<CharacteContext>();
        if (characterContext == null)
            characterContext = GetComponentInParent<CharacteContext>();

        Animator nextAnimator = characterContext != null &&
                                characterContext.Visual != null
            ? characterContext.Visual.animator
            : null;
        if (nextAnimator == null)
            nextAnimator = GetComponentInChildren<Animator>(true);

        if (animator != nextAnimator)
        {
            animator = nextAnimator;
            currentWeight = 0f;
            currentPitch = 0f;
            missingBoneMapWarningIssued = false;
            ResolveAimBones();
        }


        aiAimTargetDriver = characterContext != null ? characterContext.WeaponAim as AIAimTargetDriver : null;
    }

    void ResolveAimBones()
    {
        aimMap = null;
        spine = null;
        chest = null;
        upperChest = null;
        if (animator == null)
            return;

        ThirdPersonAimBoneMap boneMap = aimMap = animator.GetComponent<ThirdPersonAimBoneMap>();
        if (boneMap != null && boneMap.HasAnyBone)
        {
            spine = boneMap.Spine;
            chest = boneMap.Chest;
            upperChest = boneMap.UpperChest;
            return;
        }

        if (animator.isHuman)
        {
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            upperChest =
                animator.GetBoneTransform(HumanBodyBones.UpperChest);
            return;
        }

        if (!missingBoneMapWarningIssued)
        {
            Debug.LogWarning(
                $"[{nameof(ThirdPersonAimRigController)}] Generic Animator " +
                $"'{animator.name}' requires {nameof(ThirdPersonAimBoneMap)} " +
                "on the Animator GameObject. Visual upper-body aim is disabled.",
                animator);
            missingBoneMapWarningIssued = true;
        }
    }

    bool HasAimBones()
    {
        return spine != null || chest != null || upperChest != null;
    }

    static float GetActiveBoneWeight(Transform bone, float weight)
    {
        return bone != null ? Mathf.Max(0f, weight) : 0f;
    }

    static void ApplyBonePitch(
        Transform bone,
        float pitch,
        float weight,
        Transform reference)
    {
        if (bone == null || weight <= 0.001f)
            return;

        Quaternion pitchRotation = Quaternion.AngleAxis(
            -pitch * weight,
            reference.right);
        bone.rotation = pitchRotation * bone.rotation;
    }
}
