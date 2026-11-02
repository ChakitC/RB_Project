using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerScreenEffectLifetime : MonoBehaviour
{
    float lifetime;
    float elapsed;
    bool useUnscaledTime;
    Action<float> updateFade;

    internal void Initialize(float duration, bool unscaledTime, Action<float> fade)
    {
        lifetime = duration;
        useUnscaledTime = unscaledTime;
        updateFade = fade;
    }

    void Update()
    {
        elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        updateFade?.Invoke(Mathf.Min(elapsed, lifetime));
        if (elapsed >= lifetime)
            Destroy(gameObject);
    }
}
