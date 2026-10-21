using UnityEngine;

// Driven by one pause-aware real-time clock. Input first advances to its event time.
public sealed class CooperativeParryMeter
{
    readonly CooperativeParrySettings settings;
    public float Value { get; private set; }
    public double Elapsed { get; private set; }
    public float Remaining => Mathf.Max(0f, settings.duration - (float)Elapsed);
    public CooperativeParryState State { get; private set; } = CooperativeParryState.Struggling;
    public CooperativeParryMeter(CooperativeParrySettings settings)
    {
        if (settings == null || !settings.IsValid) throw new System.ArgumentException("Invalid cooperative meter settings.");
        this.settings = settings.Copy(); Value = settings.initialMeter;
    }
    public void Advance(double seconds)
    {
        if (State != CooperativeParryState.Struggling || seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
        Elapsed += seconds;
        Value = Mathf.Max(0f, settings.initialMeter + totalGain - (float)(Elapsed * settings.drainPerSecond));
        if (Value <= 0f || Elapsed >= settings.duration) State = CooperativeParryState.Failure;
    }
    float totalGain;
    public bool Press()
    {
        if (State != CooperativeParryState.Struggling) return false;
        totalGain += settings.gainPerPress;
        Value = Mathf.Min(1f, settings.initialMeter + totalGain - (float)(Elapsed * settings.drainPerSecond));
        if (Value >= 1f - .000001f) State = CooperativeParryState.Success;
        return true;
    }
}
