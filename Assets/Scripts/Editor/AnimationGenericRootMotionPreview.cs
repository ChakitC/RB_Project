#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// SampleAnimationClip leaves the imported motion bone's absolute translation in
// the pose. Generic Animator playback extracts it. Keep the same split in preview.
internal sealed class AnimationGenericRootMotionPreview
{
    readonly Transform bone;
    readonly Transform model;
    readonly Vector3 restPosition;
    readonly Quaternion restRotation;
    readonly AnimationCurve[] position = new AnimationCurve[3];
    readonly AnimationCurve[] rotation = new AnimationCurve[4];
    readonly Vector3 origin;
    readonly Quaternion originRotation;
    internal string BonePath { get; }

    internal static string FindBonePath(Animator animator, AnimationClip clip)
    {
        if (animator == null || animator.isHuman || clip == null || !clip.hasRootCurves) return null;
        var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as ModelImporter;
        if (importer == null) return null;
        using var serialized = new SerializedObject(importer);
        string name = serialized.FindProperty("m_MotionNodeName")?.stringValue;
        if (string.IsNullOrEmpty(name)) name = serialized.FindProperty("m_HumanDescription.m_RootMotionBoneName")?.stringValue;
        if (string.IsNullOrEmpty(name)) return null;
        var direct = animator.transform.Find(name);
        var candidates = direct != null ? new[] { direct } : animator.GetComponentsInChildren<Transform>(true).Where(t => t != animator.transform && t.name == name).ToArray();
        return candidates.Length == 1 ? AnimationUtility.CalculateTransformPath(candidates[0], animator.transform) : null;
    }

    internal static AnimationGenericRootMotionPreview Create(Animator animator, AnimationClip clip)
    {
        string path = FindBonePath(animator, clip);
        return path == null ? null : new AnimationGenericRootMotionPreview(animator.transform, animator.transform.Find(path), path, clip);
    }

    AnimationGenericRootMotionPreview(Transform modelRoot, Transform target, string path, AnimationClip clip)
    {
        model = modelRoot; bone = target; BonePath = path;
        var original = PrefabUtility.GetCorrespondingObjectFromSource(target);
        var originalModel = PrefabUtility.GetCorrespondingObjectFromSource(modelRoot);
        var referenceBone = original != null && originalModel != null ? original : target;
        var referenceModel = original != null && originalModel != null ? originalModel : modelRoot;
        // FBX axis conversion may be distributed differently between the motion
        // bone and its animated parents. Preserve the rest pose in MODEL space:
        // copying prefab local rotation beneath a sampled parent can tip it 90°.
        restPosition = referenceModel.InverseTransformPoint(referenceBone.position);
        restRotation = Quaternion.Inverse(referenceModel.rotation) * referenceBone.rotation;
        var bindings = AnimationUtility.GetCurveBindings(clip);
        for (int i = 0; i < 4; i++)
        {
            string axis = "xyzw"[i].ToString();
            var q = bindings.FirstOrDefault(b => b.path == "" && b.propertyName == "RootQ." + axis);
            if (q.propertyName != null) rotation[i] = AnimationUtility.GetEditorCurve(clip, q);
            if (i >= 3) continue;
            var p = bindings.FirstOrDefault(b => b.path == "" && b.propertyName == "RootT." + axis);
            if (p.propertyName != null) position[i] = AnimationUtility.GetEditorCurve(clip, p);
        }
        origin = Position(0); originRotation = Rotation(0);
    }

    Vector3 Position(float time) => new(position[0]?.Evaluate(time) ?? 0, position[1]?.Evaluate(time) ?? 0, position[2]?.Evaluate(time) ?? 0);
    Quaternion Rotation(float time) => new Quaternion(rotation[0]?.Evaluate(time) ?? 0, rotation[1]?.Evaluate(time) ?? 0,
        rotation[2]?.Evaluate(time) ?? 0, rotation[3]?.Evaluate(time) ?? 1).normalized;

    internal void Extract(float seconds, out Vector3 displacement, out Quaternion delta)
    {
        displacement = Quaternion.Inverse(originRotation) * (Position(seconds) - origin);
        delta = Quaternion.Inverse(originRotation) * Rotation(seconds);
        if (bone != null && model != null)
            bone.SetPositionAndRotation(model.TransformPoint(restPosition), model.rotation * restRotation);
    }
}
#endif
