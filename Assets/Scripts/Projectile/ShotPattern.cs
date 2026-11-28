using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Combat/Shot Pattern")]
public sealed class ShotPattern : ScriptableObject
{
    public enum Template { Single, Fan, Ring }

    [Serializable]
    public struct Shot
    {
        public Vector3 offset;
        public Vector3 angles;
    }

    public Vector3 orientation;
    public List<Shot> shots = new() { new Shot() };
    [SerializeField, HideInInspector] bool inheritedFan;
    [SerializeField, HideInInspector] float inheritedArc;

    public void Generate(Template template, int count, float arc, float start)
    {
        inheritedFan = false;
        inheritedArc = 0;
        count = template == Template.Single ? 1 : Mathf.Clamp(count, 1, 256);
        shots.Clear();
        for (int i = 0; i < count; i++)
        {
            float angle = start;
            if (template == Template.Ring) angle += 360f * i / count;
            if (template == Template.Fan && count > 1) angle += arc * (i / (count - 1f) - 0.5f);
            shots.Add(new Shot { angles = new Vector3(0, angle, 0) });
        }
    }

    public void GenerateInheritedFan(int count, float spread)
    {
        Generate(Template.Fan, count, spread, 0);
        inheritedFan = true;
        inheritedArc = spread;
        orientation = Vector3.zero;
    }

    public Pose Resolve(int index, Pose muzzle)
    {
        Shot shot = shots[index];
        Quaternion frame = muzzle.rotation * Quaternion.Euler(orientation);
        Quaternion basis = frame;
        if (inheritedFan)
        {
            // Payload spread turns around world up even when the muzzle pitches or rolls.
            float yaw = shots.Count > 1 ? inheritedArc * ((float)index / (shots.Count - 1) - .5f) : 0;
            var spread = Quaternion.AngleAxis(yaw, Vector3.up);
            basis = Quaternion.LookRotation(spread * (frame * Vector3.forward), Vector3.up) * Quaternion.Inverse(spread);
        }
        return new Pose(muzzle.position + frame * shot.offset, basis * Quaternion.Euler(shot.angles));
    }
}
