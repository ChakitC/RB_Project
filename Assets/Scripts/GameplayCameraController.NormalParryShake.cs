using UnityEngine;

public partial class GameplayCameraController
{
    bool normalParryShakeStarted;
    float normalParryShakeTime;
    float normalParryShakeDegrees, normalParryShakeSeconds, normalParryShakeFrequency;

    void ConfigureNormalParryShake(DefensiveParryActorProfile settings)
    {
        ResetNormalParryShake();
        normalParryShakeDegrees = ShakeValue(settings != null ? settings.normalImpactShakeDegrees : 1.2f);
        normalParryShakeSeconds = ShakeValue(settings != null ? settings.normalImpactShakeSeconds : .15f);
        normalParryShakeFrequency = ShakeValue(settings != null ? settings.normalImpactShakeFrequency : 20f);
    }

    public void PlayNormalParryImpact(object owner)
    {
        if (owner == null || !ReferenceEquals(owner, parryShotOwner) ||
            cooperativeShotAlly != null || normalParryShakeStarted) return;
        normalParryShakeStarted = true;
        normalParryShakeTime = 0f;
    }

    void AdvanceNormalParryShake(float delta, bool paused)
    {
        if (normalParryShakeStarted && !paused)
            normalParryShakeTime = Mathf.Min(normalParryShakeSeconds, normalParryShakeTime + ShakeValue(delta));
    }

    void ResetNormalParryShake()
    {
        normalParryShakeStarted = false;
        normalParryShakeTime = 0f;
    }

    Vector3 SampleNormalParryShake()
    {
        if (!normalParryShakeStarted || normalParryShakeSeconds <= 0f) return Vector3.zero;
        float envelope = Mathf.Clamp01(1f - normalParryShakeTime / normalParryShakeSeconds);
        float phase = normalParryShakeTime * normalParryShakeFrequency * Mathf.PI * 2f;
        // Apply to the clean camera state each frame; never accumulate rotation.
        return new Vector3(-Mathf.Cos(phase), Mathf.Sin(phase * .83f) * .45f,
            Mathf.Sin(phase * 1.13f) * .3f) * (normalParryShakeDegrees * envelope * envelope);
    }
}
