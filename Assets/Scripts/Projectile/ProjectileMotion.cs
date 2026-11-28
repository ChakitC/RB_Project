using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Combat/Projectile Motion")]
public sealed class ProjectileMotion : ScriptableObject
{
    public enum Kind { Straight, Curve, Seek }
    public enum Destination { LockedAim, LocalPoint }

    [Serializable]
    public struct Knot
    {
        [Range(0, 1)] public float fraction;
        public Vector3 offset, incoming, outgoing;
    }

    [Serializable]
    public sealed class Phase
    {
        public Kind kind;
        [Min(0.001f)] public float distance = 2f;
        [Min(0.001f)] public float speedMultiplier = 1f;
        [Min(0.001f)] public float duration = 1.6f;
        [Min(0)] public float degreesPerSecond = 360f;
        public Destination destination;
        public Vector3 localEnd = Vector3.forward * 4f;
        public Vector3 departure = Vector3.forward * 2f;
        public Vector3 arrival = Vector3.back;
        public List<Knot> knots = new();

        public Vector3 End(Pose start, Vector3 locked) => destination == Destination.LockedAim
            ? locked : start.position + start.rotation * localEnd;

        public Vector3 Anchor(Pose start, Vector3 end, Knot knot) =>
            Vector3.Lerp(start.position, end, knot.fraction) + start.rotation * knot.offset;

        void Controls(Pose start, Vector3 end, int i, out Vector3 a, out Vector3 b, out Vector3 c, out Vector3 d)
        {
            int count = knots.Count;
            a = i == 0 ? start.position : Anchor(start, end, knots[i - 1]);
            d = i == count ? end : Anchor(start, end, knots[i]);
            b = a + start.rotation * (i == 0 ? departure : knots[i - 1].outgoing);
            c = d + start.rotation * (i == count ? arrival : knots[i].incoming);
        }

        public float CurveStepLimit(Pose start, Vector3 locked, float time, float duration)
        {
            float interval = duration / (knots.Count + 1);
            int segment = Mathf.Min(Mathf.FloorToInt(time / interval), knots.Count);
            float boundary = segment == knots.Count ? duration : (segment + 1) * interval;
            if (boundary <= time && segment < knots.Count)
            {
                segment++;
                boundary = Mathf.Min(duration, (segment + 1) * interval);
            }
            Controls(start, End(start, locked), segment, out var a, out var b, out var c, out var d);
            // Cubic second-derivative bound limits the deviation from a swept chord to 1 cm.
            float curvature = Mathf.Max((a - 2f*b + c).magnitude, (b - 2f*c + d).magnitude);
            return Mathf.Min(boundary - time, interval * Mathf.Sqrt(0.01f / Mathf.Max(1e-8f, 0.75f * curvature)));
        }

        public Vector3 Sample(Pose start, Vector3 locked, float t)
        {
            int count = knots.Count;
            float scaled = Mathf.Clamp01(t) * (count + 1);
            int i = Mathf.Min((int)scaled, count);
            float u = scaled - i;
            Controls(start, End(start, locked), i, out var a, out var b, out var c, out var d);
            float v = 1f - u;
            return v*v*v*a + 3f*v*v*u*b + 3f*v*u*u*c + u*u*u*d;
        }
    }

    public List<Phase> phases = new() { new Phase(), new Phase { kind = Kind.Curve } };

    // One call advances at most one collision chord. Both physics and preview consume the remainder.
    public struct Flight
    {
        public Pose pose, phaseStart;
        public int phaseIndex;
        public float phaseTime;
        public readonly Vector3 locked;
        readonly float baseSpeed;
        readonly ProjectileMotion motion;
        public bool Finished => phaseIndex >= motion.phases.Count;

        public Flight(ProjectileMotion motion, Pose launch, Vector3 locked, float speed)
        {
            this.motion = motion;
            pose = phaseStart = launch;
            this.locked = locked;
            baseSpeed = Mathf.Max(0.001f, speed);
            phaseIndex = 0;
            phaseTime = 0;
        }

        public void Step(ref float remaining, Vector3? liveAim)
        {
            Phase phase = motion.phases[phaseIndex];
            float speed = baseSpeed * Mathf.Max(0.001f, phase.speedMultiplier);
            float duration = Mathf.Max(0.001f, phase.kind == Kind.Straight ? phase.distance / speed : phase.duration);
            if (phase.kind == Kind.Seek && phaseIndex == motion.phases.Count - 1) duration = float.PositiveInfinity;
            float limit = phase.kind == Kind.Curve ? phase.CurveStepLimit(phaseStart, locked, phaseTime, duration) : duration - phaseTime;
            float dt = Mathf.Min(remaining, Mathf.Min(1f / 120f, limit));
            remaining -= dt;
            phaseTime += dt;
            Vector3 forward = pose.rotation * Vector3.forward;
            Vector3 next = pose.position;
            switch (phase.kind)
            {
                case Kind.Curve:
                    next = phase.Sample(phaseStart, locked, phaseTime / duration);
                    break;
                case Kind.Seek:
                    if (liveAim.HasValue)
                    {
                        Vector3 toward = liveAim.Value - next;
                        if (toward.sqrMagnitude > 1e-10f)
                            forward = Vector3.RotateTowards(forward, toward.normalized,
                                Mathf.Max(0, phase.degreesPerSecond) * Mathf.Deg2Rad * dt, 0f);
                    }
                    next += forward * (speed * dt);
                    break;
                default:
                    next += forward * (speed * dt);
                    break;
            }
            Vector3 travel = next - pose.position;
            if (travel.sqrMagnitude > 1e-14f)
                pose.rotation = Quaternion.FromToRotation(pose.rotation * Vector3.forward, travel.normalized) * pose.rotation;
            pose.position = next;
            if (phaseTime >= duration - 0.000001f)
            {
                phaseIndex++;
                phaseTime = 0;
                phaseStart = pose;
            }
        }
    }
}
