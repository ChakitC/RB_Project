using UnityEngine;

// Player-local presentation of the selected attack's real command eligibility.
// Two reusable billboards; querying readiness never spends/reserves anything.
[DisallowMultipleComponent]
public sealed class DefensiveParryReadyCue : MonoBehaviour
{
    public GameObject cuePrefab;
    [Tooltip("Legacy serialized value. Targeted Parry displays only the ready cue.")]
    public GameObject unavailableCuePrefab;
    [Range(0.02f, 1f)] public float unavailableScreenSize = 0.55f;
    public Vector3 targetOffset = new Vector3(0f, 2.6f, 0f);
    [Range(0.1f, 2f)] public float screenWidth = 1.2f;
    [Range(0.1f, 2f)] public float screenHeight = 0.85f;
    [Min(0f)] public float brightness = 1.3f;
    [Range(0.05f, 1f)] public float unavailableBrightness = 0.25f;
    [Min(0.01f)] public float appearSeconds = 0.18f;
    [Min(0.01f)] public float disappearSeconds = 0.12f;
    [Tooltip("Log readiness/presentation changes, including why a ready cue is hidden.")]
    public bool logPresentation;
    public string PresentationStatus { get; private set; }
    bool reportedReady;
    PlayerContext ctx;
    Camera viewCamera;
    Transform cue;
    Transform readyCue, unavailableCue;
    bool displayedReady;
    Renderer cueRenderer;
    MaterialPropertyBlock properties;
    float readyWeight;
    DefensiveParryAttack announcedAttack;
    int announcedRequest, announcedLife, announcedWindow;
    DefensiveParryAttack displayedAttack;
    int displayedRequest, displayedLife, displayedWindow;
    enum Phase { Hidden, Appearing, Holding, Disappearing }
    Phase phase;
    CharacteContext displayedTarget;
    float phaseTime, width, heightScale, intensity;
    float startWidth, startHeight, startIntensity;
    static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    static readonly int CooperativeAspectId = Shader.PropertyToID("_CooperativeAspect");
    public bool IsVisible => cue != null && cue.gameObject.activeSelf;
    // Eligibility ends immediately; the disappearing tail is presentation only.
    public bool IsReady { get; private set; }
    public DefensiveParryAttack ReadyAttack { get; private set; }
    public DefensiveParryAttack ThreatAttack { get; private set; }
    // Retained for callers; readiness is presented only through the flare.
    public bool IsPromptVisible => false;

    void OnEnable()
    {
        ctx = GetComponentInParent<PlayerContext>();
        ctx?.ResolveReferences();
        properties = new MaterialPropertyBlock();
        viewCamera = null;
        readyWeight = 0f;
        HideImmediately();
        ReportPresentation("Enabled");
    }

    void LateUpdate()
    {
        ResolveViewCamera();
        if (ctx == null || ctx.interruptionCommand == null ||
            ctx.HealthSystem == null || !ctx.HealthSystem.IsAlive)
        { HideImmediately(); ReportPresentation("ActorUnavailable"); return; }

        bool eligible = ctx.interruptionCommand.TrySelectDefensiveParryAttack(out var attack);
        var threat = attack;
        bool hasThreat = eligible;
        CharacteContext target = hasThreat ? threat.CasterContext : null;
        ReadyAttack = eligible ? attack : null;
        ThreatAttack = hasThreat ? threat : null;
        IsReady = eligible;
        if (viewCamera == null || cuePrefab == null)
        { HideImmediately(false); ReportPresentation(viewCamera == null ? "MissingCamera" : "MissingPrefab"); return; }
        if (hasThreat)
        {
            if (displayedTarget != target || displayedAttack != threat || displayedRequest != threat.RequestId ||
                displayedLife != target.LifeGeneration || displayedWindow != threat.WindowIndex)
            {
                HideImmediately();
                displayedTarget = target;
                displayedAttack = threat; displayedRequest = threat.RequestId;
                displayedLife = target.LifeGeneration; displayedWindow = threat.WindowIndex;
                IsReady = eligible;
                ReadyAttack = eligible ? attack : null;
                ThreatAttack = threat;
            }
            if (phase == Phase.Hidden || phase == Phase.Disappearing) BeginPhase(Phase.Appearing);
        }
        else if (phase == Phase.Appearing || phase == Phase.Holding) BeginPhase(Phase.Disappearing);

        if (phase == Phase.Hidden) { ReportPresentation("NoThreat"); return; }
        if (displayedTarget == null || !displayedTarget.isActiveAndEnabled ||
            displayedTarget.HealthSystem == null || !displayedTarget.HealthSystem.IsAlive)
        { HideImmediately(); ReportPresentation("TargetUnavailable"); return; }

        Vector3 position = displayedTarget.transform.position + targetOffset;
        Vector3 viewport = viewCamera.WorldToViewportPoint(position);
        if (viewport.z <= viewCamera.nearClipPlane || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
        { HideImmediately(false); ReportPresentation("Offscreen"); return; }
        if (hasThreat)
        {
            SetPresentationReady(eligible);
            properties.SetFloat(CooperativeAspectId, threat.IsCooperative ? viewCamera.aspect * screenWidth / screenHeight : 0f);
        }
        if (!PrepareCue()) { HideImmediately(false); ReportPresentation("MissingRendererOrMaterial"); return; }
        if ((viewCamera.cullingMask & (1 << cueRenderer.gameObject.layer)) == 0)
        { HideImmediately(false); ReportPresentation("CameraExcludesLayer"); return; }
        AdvanceAnimation(Time.unscaledDeltaTime);
        if (phase == Phase.Hidden) { ReportPresentation("NoThreat"); return; }
        TryPlayReadySound(eligible ? attack : null, position);
        float height = viewCamera.orthographic ? 2f * viewCamera.orthographicSize :
            2f * viewport.z * Mathf.Tan(viewCamera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        cue.SetPositionAndRotation(position, viewCamera.transform.rotation);
        cue.localScale = displayedReady
            ? new Vector3(height * viewCamera.aspect * screenWidth * width, height * screenHeight * heightScale, 1f)
            : new Vector3(height * unavailableScreenSize * viewCamera.aspect * screenWidth / Mathf.Max(0.1f, screenHeight),
                height * unavailableScreenSize, 1f);
        readyWeight = Mathf.MoveTowards(readyWeight, eligible ? 1f : unavailableBrightness, Time.unscaledDeltaTime * 8f);
        properties.SetFloat(IntensityId, brightness * intensity * readyWeight);
        if (cueRenderer != null) cueRenderer.SetPropertyBlock(properties);
        ReportPresentation(brightness <= 0f ? "ZeroBrightness" : "Visible");
    }

    void ResolveViewCamera()
    {
        // Re-evaluate even while the previously selected camera is still enabled.
        viewCamera = GameplayCameraDirector.OutputCamera;
        if (viewCamera != null && !viewCamera.isActiveAndEnabled) viewCamera = null;
    }

    bool PrepareCue()
    {
        var source = displayedReady ? cuePrefab : unavailableCuePrefab;
        if (source == null) return false;
        var selected = displayedReady ? readyCue : unavailableCue;
        if (selected == null)
        {
            selected = Instantiate(source).transform;
            selected.name = displayedReady ? "Defensive Parry Ready (local cue)" : "Defensive Parry Unavailable (local cue)";
            if (displayedReady) readyCue = selected;
            else unavailableCue = selected;
        }
        if (cue != selected)
        {
            if (cue != null) cue.gameObject.SetActive(false);
            cue = selected;
            cueRenderer = null;
        }
        if (cueRenderer == null) cueRenderer = cue.GetComponent<Renderer>();
        if (cueRenderer == null) return false;
        if (cueRenderer.sharedMaterial == null)
        {
            var sourceRenderer = source.GetComponent<Renderer>();
            if (sourceRenderer != null) cueRenderer.sharedMaterial = sourceRenderer.sharedMaterial;
        }
        if (cueRenderer.sharedMaterial == null) return false;
        cueRenderer.enabled = true;
        cueRenderer.forceRenderingOff = false;
        cue.gameObject.SetActive(true);
        return true;
    }

    void SetPresentationReady(bool ready)
    {
        if (ready && !displayedReady)
        {
            // A newly actionable threat flashes even if its warning was already visible.
            width = 0.025f; heightScale = 0.06f; intensity = 0f;
            readyWeight = 1f;
            BeginPhase(Phase.Appearing);
        }
        else if (!ready)
        {
            // Unavailable is a stable symbol, without the ready flare's expansion or flash.
            phase = Phase.Holding;
            width = heightScale = intensity = 1f;
            readyWeight = unavailableBrightness;
        }
        displayedReady = ready;
    }

    void ReportPresentation(string status)
    {
        if (PresentationStatus == status && reportedReady == IsReady) return;
        PresentationStatus = status;
        reportedReady = IsReady;
        if (logPresentation)
            Debug.Log($"[Parry.ReadyCue] ready={IsReady} status={status} camera='{viewCamera?.name}' target='{ThreatAttack?.name}'", this);
    }

    void TryPlayReadySound(DefensiveParryAttack attack, Vector3 position)
    {
        if (attack == null || attack.CasterContext == null) return;
        int life = attack.CasterContext.LifeGeneration;
        if (announcedAttack == attack && announcedRequest == attack.RequestId && announcedLife == life &&
            announcedWindow == attack.WindowIndex) return;
        var settings = ctx.DefensiveParry != null ? ctx.DefensiveParry.Settings : null;
        if (settings == null || settings.readyCue == null) return;
        // Keep this stamp when the flare hides, so camera/range flicker cannot replay it.
        announcedAttack = attack;
        announcedRequest = attack.RequestId;
        announcedLife = life;
        announcedWindow = attack.WindowIndex;
        AudioService.Instance.PlayAtPosition(settings.readyCue, position);
    }

    void BeginPhase(Phase next)
    {
        phase = next;
        phaseTime = 0f;
        startWidth = Mathf.Max(0.025f, width);
        startHeight = Mathf.Max(0.06f, heightScale);
        startIntensity = intensity;
    }

    void AdvanceAnimation(float dt)
    {
        phaseTime += dt;
        if (phase == Phase.Appearing)
        {
            float t = Mathf.Clamp01(phaseTime / Mathf.Max(0.01f, appearSeconds));
            float spread = 1f - Mathf.Pow(1f - t, 3f);
            width = Mathf.Lerp(startWidth, 1f, spread);
            heightScale = Mathf.Lerp(startHeight, 1f, Mathf.SmoothStep(0f, 1f, t));
            intensity = Mathf.Lerp(startIntensity, 1f, spread) + Mathf.Sin(t * Mathf.PI) * 0.45f;
            if (t >= 1f) phase = Phase.Holding;
        }
        else if (phase == Phase.Disappearing)
        {
            float t = Mathf.Clamp01(phaseTime / Mathf.Max(0.01f, disappearSeconds));
            width = Mathf.Lerp(startWidth, 0.025f, Mathf.SmoothStep(0f, 1f, t));
            heightScale = Mathf.Lerp(startHeight, 0.06f, t);
            intensity = startIntensity * (1f - t) * (1f - t);
            if (t >= 1f) HideImmediately();
        }
    }

    void HideImmediately(bool clearReady = true)
    {
        if (clearReady) { IsReady = false; ReadyAttack = null; ThreatAttack = null; }
        phase = Phase.Hidden;
        phaseTime = width = heightScale = intensity = 0f;
        displayedTarget = null;
        displayedReady = false;
        if (cue != null) cue.gameObject.SetActive(false);
    }
    void OnDisable() { HideImmediately(); viewCamera = null; ReportPresentation("Disabled"); }
    void OnDestroy()
    {
        if (readyCue != null) Destroy(readyCue.gameObject);
        if (unavailableCue != null) Destroy(unavailableCue.gameObject);
    }
}
