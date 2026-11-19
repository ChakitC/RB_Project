using UnityEngine;

// Arbitrates the single "cinematic stage" so at most one cutscene cinematic plays at a time,
// with an unscaled-time cooldown afterward to prevent back-to-back cinematic whiplash.
[DisallowMultipleComponent]
public sealed class CutsceneDirector : MonoBehaviour
{
    static CutsceneDirector _instance;
    public static CutsceneDirector Instance
    {
        get
        {
            if (_instance != null)
                return _instance;
            _instance = FindFirstObjectByType<CutsceneDirector>(FindObjectsInactive.Include);
            if (_instance == null)
            {
                var go = new GameObject(nameof(CutsceneDirector));
                _instance = go.AddComponent<CutsceneDirector>();
            }
            return _instance;
        }
    }

    [SerializeField, Min(0f),
     Tooltip("Real-time (unscaled) seconds after a cinematic ends during which new cutscene " +
             "cinematics are rejected, to prevent back-to-back whiplash.")]
    float cinematicCooldownSeconds = 0.35f;

    CameraShotHandle legacyShot;
    internal static float CooldownSeconds => _instance != null ? _instance.cinematicCooldownSeconds : .35f;

    void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(this); return; }
        _instance = this;
    }

    void OnDisable() => GameplayCameraDirector.Release(legacyShot, CameraShotEnd.Immediate);
    void OnDestroy() { if (_instance == this) _instance = null; }

    public bool TryBegin(object owner)
    {
        if (!GameplayCameraDirector.TryBeginShot(owner, GameplayCameraShot.SkillCutscene, out var shot)) return false;
        legacyShot = shot;
        return true;
    }

    public void End(object owner)
    {
        if (legacyShot == null || !ReferenceEquals(legacyShot.Owner, owner)) return;
        GameplayCameraDirector.Release(legacyShot);
        legacyShot = null;
    }

    public static bool IsCinematicPlaying => GameplayCameraDirector.IsCinematicPlaying;
    public bool IsOwner(object owner) => GameplayCameraDirector.OwnsCinematic(owner);
}
