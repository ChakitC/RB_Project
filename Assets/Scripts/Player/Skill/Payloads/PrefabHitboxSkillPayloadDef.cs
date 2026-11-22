using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class PrefabHitboxSkillPayloadDef : SkillPayloadDef
{
    public enum HitboxAnchorMode
    {
        CastOrigin = 0,
        CasterRoot = 1,
        CasterChildPath = 2,
    }

    public enum HitPolicy
    {
        OncePerSkill = 0,
        OncePerStep = 1,
    }

    public enum ImpactSpawnPolicy
    {
        Disabled = 0,
        FirstHitPerStep = 1,
        EveryHit = 2,
    }

    [Serializable]
    public sealed class StepStartVfxSettings
    {
        [SerializeField] private GameObject prefab;
        [SerializeField, Min(0.01f)] private float scale = 1f;

        public GameObject Prefab => prefab;
        public float Scale => Mathf.Max(0.01f, scale);
        public bool IsEnabled => prefab != null;
    }

    [Serializable]
    public sealed class ImpactVfxSettings
    {
        [SerializeField] private GameObject prefab;
        [SerializeField, Min(0.01f)] private float scale = 1f;
        [SerializeField] private ImpactSpawnPolicy spawnPolicy = ImpactSpawnPolicy.FirstHitPerStep;

        public GameObject Prefab => prefab;
        public float Scale => Mathf.Max(0.01f, scale);
        public ImpactSpawnPolicy SpawnPolicy => prefab == null ? ImpactSpawnPolicy.Disabled : spawnPolicy;
        public bool IsEnabled => prefab != null && SpawnPolicy != ImpactSpawnPolicy.Disabled;
    }

    [Serializable]
    public sealed class HitboxStep
    {
        [SerializeField] private string[] groupKeys = Array.Empty<string>();
        [SerializeField] private float damageMultiplier = 1f;
        [SerializeField] private HitPolicy hitPolicy = HitPolicy.OncePerStep;
        [SerializeField] private bool clearHitCacheOnEnter = true;
        [Header("Hit Lag")]
        [SerializeField] private bool hitLagEnabled;
        [SerializeField, Min(0f)] private float hitLagDuration = .06f;
        [SerializeField, Range(.01f, 1f)] private float hitLagTimeScale = .05f;
        [SerializeField] private bool hitLagUseCurve;
        [SerializeField, Tooltip("X: normalized real time. Y: slowdown blend (0 = normal speed, 1 = Time Scale). Empty uses constant slowdown.")]
        private AnimationCurve hitLagCurve = new AnimationCurve();

        [SerializeField] private bool overrideKnockback;
        [SerializeField] private float knockbackDistance;
        [SerializeField] private float knockbackDuration = 0.12f;
        [SerializeField] private AnimationCurve knockbackProgressCurve;
        [SerializeField] private ImpactReactionKind knockbackReaction = ImpactReactionKind.MiniStun;
        [SerializeField] private bool knockbackInterruptsActions = true;
        [Header("VFX")]
        [SerializeField] private StepStartVfxSettings stepStartVfx = new StepStartVfxSettings();
        [SerializeField] private ImpactVfxSettings impactVfx = new ImpactVfxSettings();
        [SerializeField, Min(0f), Tooltip("Camera impulse strength on the first successful damage application of this Hit. 0 disables shake.")]
        private float cameraShakeStrength;
        [SerializeField, Min(0f), Tooltip("Shake duration in seconds. 0 uses the default 0.2 seconds.")]
        private float cameraShakeDuration;
        // Negative flag preserves existing assets: missing/false retains strength-based behavior.
        [SerializeField, HideInInspector] private bool cameraShakeDisabled;
        [SerializeField, Min(0f), Tooltip("Shake cycles per second. 0 keeps the original single pulse.")]
        private float cameraShakeFrequency;
        [SerializeField] private CameraShakeStrengthMode cameraShakeStrengthMode;
        [SerializeField, Tooltip("X: normalized shake time (0–1). Y: strength multiplier. Empty uses a 1-to-0 fade.")]
        private AnimationCurve cameraShakeStrengthCurve = new AnimationCurve();


        public string StepLabel => "Sequential";

        public IReadOnlyList<string> GroupKeys => groupKeys ?? Array.Empty<string>();
        public float DamageMultiplier => damageMultiplier;
        public HitPolicy HitPolicy => hitPolicy;
        public bool ClearHitCacheOnEnter => clearHitCacheOnEnter;
        public bool OverrideKnockback => overrideKnockback;
        public float KnockbackDistance => knockbackDistance;
        public float KnockbackDuration => knockbackDuration;
        public AnimationCurve KnockbackProgressCurve => knockbackProgressCurve;
        public ImpactReactionKind KnockbackReaction => knockbackReaction;
        public bool KnockbackInterruptsActions => knockbackInterruptsActions;
        public StepStartVfxSettings StepStartVfx => stepStartVfx ?? (stepStartVfx = new StepStartVfxSettings());
        public ImpactVfxSettings ImpactVfx => impactVfx ?? (impactVfx = new ImpactVfxSettings());
        public float CameraShakeStrength => float.IsFinite(cameraShakeStrength) ? Mathf.Max(0f, cameraShakeStrength) : 0f;
        public float CameraShakeDuration => float.IsFinite(cameraShakeDuration) && cameraShakeDuration > 0f ? cameraShakeDuration : 0.2f;
        public float CameraShakeFrequency => float.IsFinite(cameraShakeFrequency) ? Mathf.Max(0f, cameraShakeFrequency) : 0f;
        public CameraShakeStrengthMode CameraShakeStrengthMode => cameraShakeStrengthMode;
        public AnimationCurve CameraShakeStrengthCurve => cameraShakeStrengthCurve;
        public bool CameraShakeEnabled => !cameraShakeDisabled && CameraShakeStrength > 0f;
        public bool HitLagEnabled => hitLagEnabled && HitLagDuration > 0f;
        public float HitLagDuration => float.IsFinite(hitLagDuration) ? Mathf.Max(0f, hitLagDuration) : 0f;
        public float HitLagTimeScale => float.IsFinite(hitLagTimeScale) ? Mathf.Clamp(hitLagTimeScale, .01f, 1f) : 1f;
        public AnimationCurve HitLagCurve => hitLagUseCurve && hitLagCurve != null && hitLagCurve.length > 0 ? hitLagCurve : null;

        public KnockbackSettings ToKnockbackSettings()
        {
            return new KnockbackSettings(
                knockbackDistance,
                knockbackDuration,
                knockbackProgressCurve,
                knockbackReaction,
                knockbackInterruptsActions);
        }
    }

    [Header("Hitbox Layout")]
    [SerializeField] private SkillHitboxLayoutData hitboxLayout = new SkillHitboxLayoutData();

    [Header("Runtime")]
    [SerializeField] private HitboxAnchorMode anchorMode = HitboxAnchorMode.CastOrigin;
    [SerializeField] private string anchorChildPath;
    [SerializeField] private bool followAnchor = true;
    [SerializeField] private Vector3 localPositionOffset;
    [SerializeField] private Vector3 localEulerOffset;
    [SerializeField, Min(0.1f)] private float maxSequenceLifetime = 4f;

    [Header("Timeline")]
    [SerializeField] private CombatTimelineEventName hitboxStartEventName = CombatTimelineEventName.HitStart;
    [SerializeField] private CombatTimelineEventName hitboxEndEventName = CombatTimelineEventName.HitEnd;

    [Header("Targeting")]
    [SerializeField] private LayerMask targetMask = ~0;
    [SerializeField] private QueryTriggerInteraction queryTriggers = QueryTriggerInteraction.Collide;
    [SerializeField] private bool showDamageNumbers = true;

    [Header("Steps")]
    [SerializeField] private List<HitboxStep> steps = new List<HitboxStep>();

    public override bool RequiresSkillTimelineEvents => true;

    // Empty for legacy clips, where an End closes the single open step.
    [SerializeField, HideInInspector] private List<int> endEventSteps = new();
    internal IReadOnlyList<int> EndEventSteps => endEventSteps;

    public IReadOnlyList<HitboxStep> Steps => steps;
    public LayerMask TargetMask => targetMask;
    public QueryTriggerInteraction QueryTriggers => queryTriggers;
    public bool FollowAnchor => followAnchor;
    public Vector3 LocalPositionOffset => localPositionOffset;
    public Vector3 LocalEulerOffset => localEulerOffset;
    public float MaxSequenceLifetime => Mathf.Max(0.1f, maxSequenceLifetime);
    public bool ShowDamageNumbers => showDamageNumbers;
    public CombatTimelineEventName HitboxStartEventName => hitboxStartEventName;
    public CombatTimelineEventName HitboxEndEventName => hitboxEndEventName;
    public SkillHitboxLayoutData HitboxLayout => hitboxLayout ?? (hitboxLayout = new SkillHitboxLayoutData());
    public bool HasInlineHitboxLayout => HitboxLayout.HasGroups;
    public bool HasHitboxTimelineEvents =>
        IsValidTimelineEvent(HitboxStartEventName) &&
        IsValidTimelineEvent(HitboxEndEventName);

    public override void CollectTimelineEventNames(List<CombatTimelineEventName> eventNames)
    {
        if (eventNames == null || steps == null)
            return;

        if (steps.Count == 0)
            return;

        CombatTimelineEventNames.AddUnique(eventNames, HitboxStartEventName);
        CombatTimelineEventNames.AddUnique(eventNames, HitboxEndEventName);
    }

    /// <summary>
    /// Succeeds once the hitbox sequence is built and armed on its timeline events. Whether those
    /// boxes then overlap anything is a gameplay outcome, not a refusal.
    /// </summary>
    public override SkillExecutionResult ExecuteWithResult(SkillCastContext context)
        => context?.WindupHitbox == this ? SkillExecutionResult.Succeeded : Arm(context, out _);

    internal SkillExecutionResult Arm(SkillCastContext context, out SkillHitboxSequenceRuntime runtime)
    {
        runtime = null;
        if (context == null)
        {
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingRuntimeContext,
                "Prefab hitbox payload executed without a cast context.");
        }

        if (!HasInlineHitboxLayout)
        {
            Debug.LogError(
                $"Skill payload '{name}' requires an inline hitbox layout.",
                this);
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingAuthoringData,
                "Prefab hitbox payload has no inline hitbox layout.");
        }

        if (context.AnimBrain == null || context.RequestId <= 0)
        {
            Debug.LogError(
                $"Skill '{context.SkillDef?.name ?? name}' requires a valid Animancer skill request to drive prefab hitbox events.",
                this);
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingRuntimeContext,
                "Prefab hitbox payload has no active skill animation request to drive its events.");
        }

        if (!TryValidateRuntimeConfiguration(out string validationError))
        {
            Debug.LogError(validationError, this);
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingAuthoringData,
                validationError);
        }

        if (!context.IsBasicMelee && context.FacingSnapshot.TryResolveDirection(
                context.CasterRoot != null ? context.CasterRoot.position : context.CastPosition,
                out Vector3 facingDirection))
        {
            Transform facingRoot = context.CasterRoot;
            facingDirection.y = 0f;
            if (facingRoot != null && facingDirection.sqrMagnitude > 0.0001f)
                facingRoot.rotation = Quaternion.LookRotation(facingDirection.normalized, Vector3.up);
        }

        ResolveSpawnPose(context, out _, out Vector3 spawnPosition, out Quaternion spawnRotation);
        var controller = context.IsBasicMelee ? context.CasterContext?.MeleeController : null;
        if (controller != null) runtime = controller.GetHitboxRuntime(this);
        else
        {
            var host = new GameObject($"{name}_HitboxRuntime");
            if (context.CasterRoot != null) host.transform.SetParent(context.CasterRoot, false);
            runtime = host.AddComponent<SkillHitboxSequenceRuntime>();
        }
        runtime.gameObject.layer = context.CasterObject != null ? context.CasterObject.layer : 0;
        runtime.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        if (!runtime.TryPrepare(context, this, out string buildError))
        {
            if (controller == null)
            {
                if (Application.isPlaying) Destroy(runtime.gameObject);
                else DestroyImmediate(runtime.gameObject);
            }
            return SkillExecutionResult.Failed(SkillExecutionFailureReason.MissingAuthoringData, buildError);
        }
        runtime.Initialize(context, this);
        return SkillExecutionResult.Succeeded;
    }

    public override void CollectValidationIssues(List<string> issues)
    {
        if (issues == null)
            return;

        if (!TryValidateRuntimeConfiguration(out string validationError))
            issues.Add(validationError);
    }

    public void ReplaceHitboxLayoutGroups(List<SkillHitboxLayoutData.HitBoxGroupData> groups)
    {
        HitboxLayout.ReplaceGroups(groups);
    }

    internal void ResolveSpawnPose(
        SkillCastContext context,
        out Transform anchor,
        out Vector3 worldPosition,
        out Quaternion worldRotation)
    {
        anchor = ResolveAnchor(context);

        Transform fallback = context != null
            ? (context.CastOrigin != null ? context.CastOrigin : context.CasterRoot)
            : null;

        Transform basis = anchor != null ? anchor : fallback;
        Vector3 basisPosition = basis != null ? basis.position : (context != null ? context.CastPosition : Vector3.zero);
        Quaternion basisRotation = basis != null ? basis.rotation : Quaternion.identity;

        Quaternion localRotation = Quaternion.Euler(localEulerOffset);
        worldPosition = basisPosition + basisRotation * localPositionOffset;
        worldRotation = basisRotation * localRotation;
    }

    internal Transform ResolveAnchor(SkillCastContext context)
    {
        if (context == null)
            return null;

        switch (anchorMode)
        {
            case HitboxAnchorMode.CasterRoot:
                return context.CasterRoot;

            case HitboxAnchorMode.CasterChildPath:
                if (context.CasterRoot == null || string.IsNullOrWhiteSpace(anchorChildPath))
                    return context.CastOrigin != null ? context.CastOrigin : context.CasterRoot;

                Transform resolved = context.CasterRoot.Find(anchorChildPath.Trim());
                return resolved != null ? resolved : (context.CastOrigin != null ? context.CastOrigin : context.CasterRoot);

            case HitboxAnchorMode.CastOrigin:
            default:
                return context.CastOrigin != null ? context.CastOrigin : context.CasterRoot;
        }
    }

    internal static bool IsValidTimelineEvent(CombatTimelineEventName eventName)
    {
        return CombatTimelineEventNames.IsValid(eventName);
    }

    internal static string DescribeTimelineEvent(CombatTimelineEventName eventName)
    {
        return CombatTimelineEventNames.IsValid(eventName) ? eventName.ToString() : "<none>";
    }

    bool TryValidateRuntimeConfiguration(out string errorMessage)
    {
        errorMessage = null;

        if (!HasInlineHitboxLayout)
        {
            errorMessage = $"Skill payload '{name}' is missing its inline hitbox layout.";
            return false;
        }

        List<string> issues = new List<string>();
        HitboxLayout.CollectValidationIssues(issues);

        HashSet<string> availableGroupKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<SkillHitboxLayoutData.HitBoxGroupData> dataGroups = HitboxLayout.Groups;
        for (int i = 0; i < dataGroups.Count; i++)
        {
            SkillHitboxLayoutData.HitBoxGroupData group = dataGroups[i];
            if (group == null)
                continue;

            string groupKey = group.GroupKey;
            if (!string.IsNullOrWhiteSpace(groupKey))
                availableGroupKeys.Add(groupKey);
        }

        if (steps == null || steps.Count == 0)
            issues.Add($"Skill payload '{name}' has no hitbox steps configured.");

        if (!HasHitboxTimelineEvents)
            issues.Add($"Skill payload '{name}' must define valid hitbox start and end timeline events.");

        if (HitboxStartEventName == HitboxEndEventName)
            issues.Add($"Skill payload '{name}' cannot use the same timeline event for hitbox start and end.");

        for (int stepIndex = 0; steps != null && stepIndex < steps.Count; stepIndex++)
        {
            HitboxStep step = steps[stepIndex];
            if (step == null)
            {
                issues.Add($"Skill payload '{name}' has a null hitbox step at index {stepIndex}.");
                continue;
            }

            IReadOnlyList<string> groupKeys = step.GroupKeys;
            if (groupKeys == null || groupKeys.Count == 0)
            {
                issues.Add($"Skill payload '{name}' step '{step.StepLabel}' has no group keys.");
                continue;
            }

            for (int groupIndex = 0; groupIndex < groupKeys.Count; groupIndex++)
            {
                string groupKey = groupKeys[groupIndex];
                if (string.IsNullOrWhiteSpace(groupKey))
                {
                    issues.Add($"Skill payload '{name}' step '{step.StepLabel}' has an empty group key.");
                    continue;
                }

                if (!availableGroupKeys.Contains(groupKey.Trim()))
                    issues.Add($"Skill payload '{name}' step '{step.StepLabel}' references missing group '{groupKey}'.");
            }
        }

        if (issues.Count == 0)
            return true;

        errorMessage = $"Skill payload '{name}' failed hitbox validation:\n- {string.Join("\n- ", issues)}";
        return false;
    }
}
