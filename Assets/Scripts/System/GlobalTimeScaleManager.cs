using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-10000)]
public sealed class GlobalTimeScaleManager : MonoBehaviour
{
    static GlobalTimeScaleManager _instance;
    public static bool IsCurrentlyPaused => _instance != null && _instance.IsPaused;
    // Read-only query for editor controls; never creates a manager just to inspect ownership.
    public static bool HasActiveTimeScaleOverride => _instance != null &&
        (_instance.IsPaused || _instance._requests.Count > 0);

    [SerializeField] AnimationCurve _defaultHitLagShape;

    readonly List<HitLagRequest> _requests = new List<HitLagRequest>();

    // Pause is reference-counted by token so two systems can hold the world frozen at once and
    // neither one's release can thaw the world while the other is still holding it.
    readonly HashSet<int> _pauseTokens = new HashSet<int>();
    int _nextPauseToken = 1;

    // Backing token for the legacy boolean SetPaused(bool) API. Kept separate from the token pool so
    // an old caller flipping it off cannot clear a scoped hold, and vice versa.
    int _legacyPauseToken;

    public static GlobalTimeScaleManager Instance
    {
        get
        {
            if (_instance != null)
                return _instance;

            _instance = FindAnyObjectByType<GlobalTimeScaleManager>();
            if (_instance != null)
                return _instance;

            GameObject managerObject = new GameObject(nameof(GlobalTimeScaleManager));
            _instance = managerObject.AddComponent<GlobalTimeScaleManager>();
            return _instance;
        }
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneUnloaded += OnSceneUnloaded;

        if (_defaultHitLagShape == null || _defaultHitLagShape.length == 0)
            _defaultHitLagShape = BuildDefaultShape();
    }

    void OnDestroy()
    {
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        if (_instance == this)
            _instance = null;
    }

    void Update()
    {
        float unscaledDt = Time.unscaledDeltaTime;
        bool anyExpired = false;

        for (int i = _requests.Count - 1; i >= 0; i--)
        {
            HitLagRequest req = _requests[i];
            req.Remaining -= unscaledDt;
            if (req.Remaining <= 0f)
            {
                _requests.RemoveAt(i);
                anyExpired = true;
            }
            else
            {
                _requests[i] = req;
            }
        }

        if (anyExpired || _requests.Count > 0)
            ApplyComposedScale();
    }

    public void RequestHitLag(float duration, float timeScale)
        => RequestHitLag(duration, timeScale, null);

    public void RequestHitLag(float duration, float timeScale, AnimationCurve shape)
    {
        duration = Mathf.Max(0f, duration);
        timeScale = Mathf.Clamp(timeScale, 0.01f, 1f);

        if (duration <= 0f)
            return;

        _requests.Add(new HitLagRequest(duration, timeScale, shape ?? _defaultHitLagShape));
        ApplyComposedScale();
    }

    /// <summary>
    /// Freezes the world until the returned token is released. Reference-counted: the world stays
    /// frozen while any token is outstanding, so overlapping holders never thaw each other.
    /// </summary>
    public int AcquirePauseToken()
    {
        bool wasPaused = IsPaused;
        int token = _nextPauseToken++;
        _pauseTokens.Add(token);
        ApplyComposedScale();
        if (!wasPaused) PauseChanged?.Invoke(true);
        return token;
    }

    /// <summary>Releases a hold taken with <see cref="AcquirePauseToken"/>. Safe to call twice.</summary>
    public void ReleasePauseToken(int token)
    {
        if (token == 0 || !_pauseTokens.Remove(token))
            return;

        ApplyComposedScale();
        if (!IsPaused) PauseChanged?.Invoke(false);
    }

    public bool IsPaused => _pauseTokens.Count > 0;
    public event System.Action<bool> PauseChanged;

    /// <summary>
    /// Legacy single-slot pause. Backed by its own token, so it composes with
    /// <see cref="AcquirePauseToken"/> instead of overriding it.
    /// </summary>
    public void SetPaused(bool paused)
    {
        if (paused)
        {
            if (_legacyPauseToken == 0)
                _legacyPauseToken = AcquirePauseToken();
            return;
        }

        if (_legacyPauseToken == 0)
            return;

        int token = _legacyPauseToken;
        _legacyPauseToken = 0;
        ReleasePauseToken(token);
    }

    public void ForceReset()
    {
        bool wasPaused = IsPaused;
        _requests.Clear();
        _pauseTokens.Clear();
        _legacyPauseToken = 0;
        Time.timeScale = 1f;
        if (wasPaused) PauseChanged?.Invoke(false);
    }

    void ApplyComposedScale()
    {
        if (_pauseTokens.Count > 0)
        {
            Time.timeScale = 0f;
            return;
        }

        float scale = 1f;
        for (int i = 0; i < _requests.Count; i++)
        {
            HitLagRequest req = _requests[i];
            float progress = req.Duration > 0f ? 1f - (req.Remaining / req.Duration) : 1f;
            float blend = req.Shape != null ? req.Shape.Evaluate(progress) : 1f;
            blend = Mathf.Clamp01(blend);
            float reqScale = Mathf.Lerp(1f, req.TimeScale, blend);
            reqScale = Mathf.Clamp(reqScale, 0.01f, 1f);
            if (reqScale < scale)
                scale = reqScale;
        }

        Time.timeScale = scale;
    }

    void OnSceneUnloaded(Scene scene)
    {
        ForceReset();
    }

    static AnimationCurve BuildDefaultShape()
    {
        return AnimationCurve.Constant(0f, 1f, 1f);
    }

    struct HitLagRequest
    {
        public float Remaining;
        public readonly float Duration;
        public readonly float TimeScale;
        public readonly AnimationCurve Shape;

        public HitLagRequest(float duration, float timeScale, AnimationCurve shape)
        {
            Remaining = duration;
            Duration = duration;
            TimeScale = timeScale;
            Shape = shape;
        }
    }
}
