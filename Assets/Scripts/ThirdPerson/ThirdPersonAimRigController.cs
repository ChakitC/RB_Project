using UnityEngine;

[DefaultExecutionOrder(10100)]
[DisallowMultipleComponent]
public sealed class ThirdPersonAimRigController : MonoBehaviour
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

    void Awake()
    {
        ResolveReferences();
    }



    void LateUpdate()
    {
        ResolveReferences();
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
            bool active = GameplayCameraController.Instance != null &&
                          GameplayCameraController.Instance.HasCombatAlignment;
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
        spine = null;
        chest = null;
        upperChest = null;
        if (animator == null)
            return;

        ThirdPersonAimBoneMap boneMap =
            animator.GetComponent<ThirdPersonAimBoneMap>();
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
