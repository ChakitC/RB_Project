using UnityEngine;

[DisallowMultipleComponent]
public sealed class ThirdPersonAimBoneMap : MonoBehaviour
{
    [SerializeField] private Transform spine;
    [SerializeField] private Transform chest;
    [SerializeField] private Transform upperChest;

    [Header("Final IK")]
    public Transform rightMount;
    public Transform leftMount;
    [Tooltip("For a separate weapon mount whose firing clip animates the gun under this hand.")]
    public Transform rightFiringHand;
    public RootMotion.FinalIK.IKSolver.Bone[] primaryChain;
    public RootMotion.FinalIK.IKSolver.Bone[] secondaryChain;
    [Range(0, 180)] public float yawLimit = 65f;
    [Range(0, 89)] public float pitchLimit = 55f;

    public Transform Spine => spine;
    public Transform Chest => chest;
    public Transform UpperChest => upperChest;
    public bool HasAnyBone => spine != null || chest != null || upperChest != null;
}
