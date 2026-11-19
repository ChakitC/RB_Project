#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;

public sealed class GameplayCameraImpulseTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    public IEnumerator RuntimeRigMovesOutputCamera(float strength) => RuntimeRigDuration(strength, 0f, false);

    public IEnumerator RuntimeRigDuration(float strength, float duration, bool overlap)
        => RuntimeRig(strength, duration, overlap, false, false);

    public IEnumerator RuntimeRigModulation(bool zeroCurve) => RuntimeRig(1f, .6f, true, true, zeroCurve);

    public IEnumerator DuringHitLag() => RuntimeRig(1f, .4f, false, false, false, true);

    IEnumerator RuntimeRig(float strength, float duration, bool overlap, bool modulated, bool zeroCurve, bool hitLag = false)
    {
        var previousCamera = GameplayCameraController.Instance;
        var previousReticle = Object.FindAnyObjectByType<ThirdPersonReticleView>();
        var previousIndicator = Object.FindAnyObjectByType<PlayerTargetIndicatorView>();
        var manager = CinemachineImpulseManager.Instance;
        var eventsField = manager.GetType().GetField("m_ActiveEvents", Hidden);
        var previousEvents = eventsField.GetValue(manager);
        var events = new List<CinemachineImpulseManager.ImpulseEvent>();
        var root = new GameObject("Gameplay camera impulse test");
        root.SetActive(false);
        var output = root.AddComponent<Camera>();
        var controller = root.AddComponent<GameplayCameraController>();
        float peakCorrection = 0f, peakOutputOffset = 0f, latePeak = 0f, signalStart = 0f;
        int observedFrames = 0;
        bool recording = false;
        CinemachineBrain brain = null;
        CinemachineCamera vcam = null;
        void Observe(CinemachineBrain updated)
        {
            if (!recording || updated != brain || vcam == null) return;
            observedFrames++;
            peakCorrection = Mathf.Max(peakCorrection, vcam.State.PositionCorrection.magnitude);
            if (Time.time - signalStart > .25f) latePeak = Mathf.Max(latePeak, vcam.State.PositionCorrection.magnitude);
            peakOutputOffset = Mathf.Max(peakOutputOffset,
                Vector3.Distance(output.transform.position, vcam.State.RawPosition));
        }
        CinemachineCore.CameraUpdatedEvent.AddListener(Observe);
        eventsField.SetValue(manager, events);
        try
        {
            // Exercise Awake/EnsureRuntimeRig in PlayMode. In particular, never
            // configure the impulse definition or listener on behalf of production.
            root.SetActive(true);
            controller.enabled = false; // Keep input/cursor/player binding out of this camera-only fixture.
            typeof(GameplayCameraController).GetMethod("SetRigEnabled", Hidden).Invoke(controller, new object[] { true });
            brain = output.GetComponent<CinemachineBrain>();
            vcam = root.GetComponentInChildren<CinemachineCamera>();
            yield return null;
            yield return null;
            Assert.That(brain.ActiveVirtualCamera, Is.SameAs(vcam));
            Assert.That(vcam.State.PositionCorrection.magnitude, Is.LessThan(.0001f));

            if (hitLag)
            {
                GlobalTimeScaleManager.Instance.RequestHitLag(.5f, .02f);
                Assert.That(Time.timeScale, Is.LessThan(.1f));
            }
            recording = true;
            signalStart = Time.time;
            if (modulated)
            {
                var curve = zeroCurve ? AnimationCurve.Linear(0, 0, 1, 0) : AnimationCurve.Linear(0, 1, 1, 0);
                GameplayCameraDirector.AddImpulse(strength, duration, 10f, CameraShakeStrengthMode.Curve, curve);
                var signal = events[0].SignalSource;
                signal.GetSignal(.015f, out var early, out _);
                signal.GetSignal(.115f, out var later, out _);
                Assert.That(later.magnitude, Is.EqualTo(early.magnitude * (1f - .115f / duration) / (1f - .015f / duration)).Within(.00001f),
                    "The waveform repeats at 10 Hz while the curve follows total duration.");
                if (!zeroCurve) Assert.That(early.magnitude, Is.GreaterThan(.001f));
                curve.MoveKey(0, new Keyframe(0, 99));
                signal.GetSignal(.015f, out var unchanged, out _);
                Assert.That(unchanged, Is.EqualTo(early), "An in-flight signal owns a copy of its curve.");
                GameplayCameraDirector.AddImpulse(strength, duration, 20f, CameraShakeStrengthMode.Constant, null);
                events[1].SignalSource.GetSignal(.0075f, out var faster, out _);
                if (!zeroCurve) Assert.That(early.magnitude, Is.EqualTo(faster.magnitude * (1f - .015f / duration)).Within(.00001f),
                    "Doubling frequency reaches the same waveform phase in half the time.");
                events.RemoveAt(1); // Deterministic probe must not affect the output-camera assertion.
            }
            else if (duration == 0f) GameplayCameraDirector.AddImpulse(strength);
            else GameplayCameraDirector.AddImpulse(strength, duration);
            Assert.That(events.Count, Is.EqualTo(1), "Runtime rig must generate a signal without Inspector Reset.");
            if (overlap)
            {
                var first = events[0].SignalSource;
                if (modulated) GameplayCameraDirector.AddImpulse(strength, .1f, 4f, CameraShakeStrengthMode.Curve, AnimationCurve.Linear(0, 0, 1, 0));
                else GameplayCameraDirector.AddImpulse(strength, .1f);
                Assert.That(first.SignalDuration, Is.EqualTo(duration), "A later shake must not retime the existing signal.");
                Assert.That(events[1].SignalSource.SignalDuration, Is.EqualTo(.1f));
            }
            float deadline = Time.realtimeSinceStartup + Mathf.Max(.2f, duration) + .2f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            recording = false;
            Assert.That(observedFrames, Is.GreaterThan(1));
            if (zeroCurve)
            {
                Assert.That(peakCorrection, Is.LessThan(.0001f));
                Assert.That(peakOutputOffset, Is.LessThan(.0001f), "A zero strength curve must suppress rendered movement.");
            }
            else
            {
                Assert.That(peakCorrection, Is.GreaterThan(.01f * strength));
                Assert.That(peakOutputOffset, Is.GreaterThan(.01f * strength),
                    "The rendered camera must receive the impulse, not merely the impulse manager.");
            }
            Assert.That(peakOutputOffset, Is.EqualTo(peakCorrection).Within(.0001f));
            if (duration >= .5f && !zeroCurve) Assert.That(latePeak, Is.GreaterThan(.001f), "A long shake must remain visible after the old 0.2s default.");
            Assert.That(vcam.State.PositionCorrection.magnitude, Is.LessThan(.0001f), "Shake must settle.");
            Assert.That(Vector3.Distance(output.transform.position, vcam.State.RawPosition), Is.LessThan(.0001f));
        }
        finally
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(Observe);
            eventsField.SetValue(manager, previousEvents);
            var targetField = typeof(GameplayCameraController).GetField("cameraTarget", Hidden);
            var target = targetField.GetValue(controller) as Transform;
            if (target != null) Object.DestroyImmediate(target.gameObject);
            targetField.SetValue(controller, null);
            Object.DestroyImmediate(root);
            typeof(GameplayCameraController).GetProperty("Instance").SetValue(null, previousCamera);
            if (previousReticle == null)
            {
                var reticle = Object.FindAnyObjectByType<ThirdPersonReticleView>();
                if (reticle != null) Object.DestroyImmediate(reticle.gameObject);
            }
            if (previousIndicator == null)
            {
                var indicator = Object.FindAnyObjectByType<PlayerTargetIndicatorView>();
                if (indicator != null) Object.DestroyImmediate(indicator.gameObject);
            }
        }
    }
}
#endif
