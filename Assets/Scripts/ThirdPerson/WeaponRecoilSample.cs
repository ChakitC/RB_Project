using System;
using UnityEngine;

[Serializable]
public sealed class WeaponRecoilSample
{
    public AnimationClip clip;
    public Quaternion[] right;
    public Quaternion[] left;
    public GripPose[] rightGrip;

    [Serializable]
    public struct GripPose
    {
        public Quaternion spineInRig;
        public Vector3 positionInHand;
        public Quaternion rotationInHand;

        public static GripPose Blend(GripPose from, GripPose to, float t) => new GripPose
        {
            spineInRig = Quaternion.Slerp(from.spineInRig, to.spineInRig, t),
            positionInHand = Vector3.Lerp(from.positionInHand, to.positionInHand, t),
            rotationInHand = Quaternion.Slerp(from.rotationInHand, to.rotationInHand, t)
        };
    }

    public Quaternion Evaluate(bool leftHand, float normalizedTime)
    {
        var samples = leftHand ? left : right;
        if (samples == null || samples.Length == 0 || clip == null) return Quaternion.identity;
        float index = SampleIndex(normalizedTime, samples.Length);
        int first = Mathf.FloorToInt(index);
        return Quaternion.Slerp(samples[first], samples[Mathf.Min(first + 1, samples.Length - 1)], index - first);
    }

    internal GripPose EvaluateGrip(float time)
    {
        float index = SampleIndex(time, rightGrip.Length);
        int first = Mathf.FloorToInt(index);
        return GripPose.Blend(rightGrip[first], rightGrip[Mathf.Min(first + 1, rightGrip.Length - 1)], index - first);
    }

    float SampleIndex(float time, int count) =>
        (clip.isLooping ? Mathf.Repeat(time, 1f) : Mathf.Clamp01(time)) * (count - 1);
}
