using RootMotion.FinalIK;
using UnityEngine;

// Owns one mounted weapon. The support hand on a single gun follows the animated chest.
internal sealed class WeaponAimIKChain
{
    readonly IKSolverAim solver = new IKSolverAim();
    readonly Transform muzzle;
    readonly Transform mount;
    readonly Transform proxy;
    readonly Transform rigRoot;
    readonly Transform firingHand;
    readonly Quaternion[] sampledRotations;
    readonly Quaternion[] solvedRotations;
    Vector3 sampledPosition, solvedPosition;
    Quaternion sampledMount, solvedMount;
    bool applied;

    public WeaponAimIKChain(Transform root, IKSolver.Bone[] chain, Transform mount, Transform muzzle, Transform firingHand = null)
    {
        this.mount = mount;
        this.muzzle = muzzle;
        this.rigRoot = root;
        this.firingHand = firingHand;
        var last = chain[chain.Length - 1].transform;
        if (!muzzle.IsChildOf(last))
        {
            // Some Generic rigs animate a gun mount beside the torso, independently of the hand.
            proxy = new GameObject("Weapon aim reference").transform;
            proxy.SetParent(last, false);
            proxy.SetPositionAndRotation(muzzle.position, muzzle.rotation);
        }
        solver.bones = new IKSolver.Bone[chain.Length];
        for (int i = 0; i < chain.Length; i++)
            solver.bones[i] = new IKSolver.Bone(chain[i].transform, chain[i].weight);
        solver.transform = proxy ? proxy : muzzle;
        solver.axis = Vector3.forward;
        solver.maxIterations = 12;
        solver.tolerance = .05f;
        solver.clampWeight = 0f;
        solver.useRotationLimits = false;
        solver.Initiate(root);
        sampledRotations = new Quaternion[chain.Length];
        solvedRotations = new Quaternion[chain.Length];
    }

    public static bool CanBind(Transform root, IKSolver.Bone[] chain, Transform mount, Transform muzzle)
    {
        if (!root || !mount || !muzzle || !muzzle.IsChildOf(mount) || !mount.IsChildOf(root) ||
            chain == null || chain.Length == 0) return false;
        Transform parent = root;
        foreach (var bone in chain)
        {
            if (bone == null || !bone.transform || !bone.transform.IsChildOf(parent) || bone.transform == parent)
                return false;
            parent = bone.transform;
        }
        return true;
    }

    public void Solve(Vector3 point, float weight, Quaternion recoil, WeaponRecoilSample.GripPose grip = default, float gripWeight = 0f)
    {
        if (!muzzle || (weight <= 0f && !(proxy && firingHand && gripWeight > 0f))) return;
        for (int i = 0; i < solver.bones.Length; i++)
            sampledRotations[i] = solver.bones[i].transform.localRotation;
        if (proxy)
        {
            sampledMount = mount.localRotation;
            sampledPosition = mount.localPosition;
            if (firingHand && gripWeight > 0f)
            {
                // The upper-body mask excludes the pelvis, and the gun's firing track uses a separate parent.
                var spine = solver.bones[0].transform;
                spine.rotation = Quaternion.Slerp(spine.rotation, rigRoot.rotation * grip.spineInRig, gripWeight);
                mount.SetPositionAndRotation(Vector3.Lerp(mount.position, firingHand.TransformPoint(grip.positionInHand), gripWeight),
                    Quaternion.Slerp(mount.rotation, firingHand.rotation * grip.rotationInHand, gripWeight));
            }
            proxy.SetPositionAndRotation(muzzle.position, muzzle.rotation);
        }

        // Aim the neutral barrel axis. The animated axis keeps the recoil sampled from the firing clip.
        Quaternion barrelInMount = Quaternion.Inverse(mount.rotation) * muzzle.rotation;
        solver.axis = Quaternion.Inverse(barrelInMount) * Quaternion.Inverse(recoil) * barrelInMount * Vector3.forward;
        solver.IKPosition = point;
        solver.IKPositionWeight = weight;
        if (weight > 0f) SolveBarrel(point);
        if (proxy)
        {
            var correction = proxy.rotation * Quaternion.Inverse(muzzle.rotation);
            var position = proxy.position + correction * (mount.position - muzzle.position);
            mount.SetPositionAndRotation(position, correction * mount.rotation);
            solvedMount = mount.localRotation;
            solvedPosition = mount.localPosition;
        }
        for (int i = 0; i < solver.bones.Length; i++)
            solvedRotations[i] = solver.bones[i].transform.localRotation;
        applied = true;
    }

    void SolveBarrel(Vector3 point)
    {
        var barrel = solver.transform;
        var pivot = solver.bones[solver.bones.Length - 1].transform;
        Vector3 offset = barrel.position - pivot.position;
        float radiusSquared = (point - pivot.position).sqrMagnitude;
        if (radiusSquared >= 4f * offset.sqrMagnitude)
        {
            solver.Update();
            return;
        }

        // Close to the muzzle its direction to the target can reverse during a single iteration.
        // Aim from the joint at the point along the bore that will rotate onto the target.
        Vector3 axis = barrel.TransformDirection(solver.axis).normalized;
        float along = Vector3.Dot(offset, axis);
        float perpendicularSquared = Vector3.Cross(offset, axis).sqrMagnitude;
        float travel = Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, radiusSquared - perpendicularSquared)) - along);
        Vector3 ray = offset + travel * axis;
        if (ray.sqrMagnitude < 1e-8f) return;
        var localAxis = solver.axis;
        solver.transform = pivot;
        solver.axis = pivot.InverseTransformDirection(ray.normalized);
        solver.Update();
        solver.transform = barrel;
        solver.axis = localAxis;
    }

    public void Restore()
    {
        if (!applied) return;
        applied = false;
        for (int i = 0; i < solver.bones.Length; i++)
        {
            var bone = solver.bones[i].transform;
            if (bone && bone.localRotation == solvedRotations[i]) bone.localRotation = sampledRotations[i];
        }
        if (proxy && mount)
        {
            if (mount.localPosition == solvedPosition) mount.localPosition = sampledPosition;
            if (mount.localRotation == solvedMount) mount.localRotation = sampledMount;
        }
    }

    public void Release()
    {
        Restore();
        if (proxy)
        {
            if (Application.isPlaying) Object.Destroy(proxy.gameObject);
            else Object.DestroyImmediate(proxy.gameObject);
        }
    }
}
