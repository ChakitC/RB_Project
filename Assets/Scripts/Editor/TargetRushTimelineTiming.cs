#if UNITY_EDITOR
using Animancer;
using UnityEngine;

// Normal travel estimate in the actor's clock. Parry approaches can change phase earlier.
internal readonly struct TargetRushTimelineTiming
{
    public readonly float TravelSeconds, CycleSeconds;
    public float ArrivalNormalized => TravelSeconds / CycleSeconds;
    public float CoverEnd => Mathf.Min(1f, ArrivalNormalized);
    TargetRushTimelineTiming(float travel, float cycle) { TravelSeconds = travel; CycleSeconds = cycle; }

    public static bool TryCreate(SkillDefinition skill, ClipTransition loop, out TargetRushTimelineTiming timing)
    {
        timing = default;
        if (skill == null || !skill.UsesTargetRush || !SkillTargetRushSettings.ValidClip(loop) ||
            !float.IsFinite(skill.TargetRush.travelDuration) || skill.TargetRush.travelDuration <= 0f) return false;
        timing = new TargetRushTimelineTiming(skill.TargetRush.travelDuration, loop.Clip.length / loop.Speed);
        return true;
    }

    // Rush explicitly starts Loop at normalized zero; transition start offsets do not delay travel.
    public float Seconds(float normalized) => normalized * CycleSeconds;
    public bool Reaches(float normalized) => float.IsFinite(normalized) && normalized >= 0f &&
        Seconds(normalized) < TravelSeconds - .00001f;

    public string WindowWarning(float from, float to)
    {
        if (!Reaches(from))
            return $"Parry opens at Loop {Seconds(from):0.###}s, after Expected Hit at {TravelSeconds:0.###}s. This window will not open during normal travel.";
        if (Seconds(to) > TravelSeconds + .00001f)
            return $"Parry closes at Loop {Seconds(to):0.###}s, but normal travel ends at {TravelSeconds:0.###}s. Only the highlighted portion is available.";
        return null;
    }
}
#endif
