using Unity.Cinemachine;
using UnityEngine;

// Each event owns its settings and curve so overlapping shakes stay independent.
public sealed class CameraShakeImpulseSignal : ISignalSource6D
{
    readonly ISignalSource6D source;
    readonly float frequency;
    readonly AnimationCurve strengthCurve;

    public CameraShakeImpulseSignal(ISignalSource6D source, float frequency,
        CameraShakeStrengthMode mode, AnimationCurve curve)
    {
        this.source = source;
        this.frequency = float.IsFinite(frequency) ? Mathf.Max(0f, frequency) : 0f;
        if (mode == CameraShakeStrengthMode.Curve)
            strengthCurve = curve != null && curve.length > 0 ? CloneCurve(curve) : AnimationCurve.Linear(0f, 1f, 1f, 0f);
    }

    public float SignalDuration => source.SignalDuration;

    public void GetSignal(float timeSinceSignalStart, out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero; rot = Quaternion.identity;
        if (!float.IsFinite(timeSinceSignalStart) || timeSinceSignalStart < 0f || timeSinceSignalStart >= SignalDuration)
            return;
        // 0 retains the original single Bump over the whole duration.
        // Positive Hz repeats that waveform independently of the total duration.
        float sampleTime = frequency > 0f
            ? (float)((double)timeSinceSignalStart * frequency % 1d) * SignalDuration
            : timeSinceSignalStart;
        source.GetSignal(sampleTime, out pos, out rot);
        float gain = strengthCurve != null ? strengthCurve.Evaluate(timeSinceSignalStart / SignalDuration) : 1f;
        gain = float.IsFinite(gain) ? Mathf.Max(0f, gain) : 0f;
        pos *= gain;
        rot = Quaternion.SlerpUnclamped(Quaternion.identity, rot, gain);
    }

    public static AnimationCurve CloneCurve(AnimationCurve curve) => curve == null ? null :
        new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
}
