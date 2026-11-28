using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[HideMonoScript]
public class ProjectileSkillPayloadDef : SkillPayloadDef
{
    [PropertyOrder(-30)]
    [ShowInInspector, ReadOnly, BoxGroup("Payload Summary"), LabelText("Payload")]
    private string PayloadSummary => "Projectile Payload";

    [PropertyOrder(-29)]
    [ShowInInspector, ReadOnly, BoxGroup("Payload Summary"), LabelText("Ownership")]
    private string OwnershipSummary => projectilePrefab != null
        ? "Projectile prefab is owned here."
        : "Projectile prefab is missing on this payload.";

    [PropertyOrder(-28)]
    [ShowInInspector, ReadOnly, BoxGroup("Payload Summary"), LabelText("Config Status")]
    private string ConfigStatusLabel => projectilePrefab != null ? "Valid" : "Error";

    [PropertyOrder(-27)]
    [ShowInInspector, ReadOnly, BoxGroup("Payload Summary"), LabelText("Legacy Fallback")]
    private string FallbackBehaviorLabel => "Disabled";

    [PropertyOrder(-20)]
    [InfoBox("Projectile execution is self-contained. Assign the projectile prefab here; root-level fallback is no longer used.", InfoMessageType.Info)]
    [SerializeField, BoxGroup("Execution"), AssetsOnly, PreviewField(70, ObjectFieldAlignment.Left)]
    [LabelText("Projectile Type (Prefab)")]
    private Projectile projectilePrefab;

    [PropertyOrder(-19)]
    [SerializeField, BoxGroup("Execution"), AssetsOnly]
    [LabelText("Projectile Config Override")]
    private ProjectileConfig projectileConfigOverride;
    [SerializeField, BoxGroup("Execution")] public ShotPattern shotPattern;

    [PropertyOrder(-18)]
    [SerializeField, BoxGroup("Execution"), LabelText("Spread Angle"), MinValue(0f), SuffixLabel("deg")]
    private float spreadAngle = 10f;

    [SerializeField, BoxGroup("Execution"), Tooltip("Local offset in metres from the cast origin, rotated with the origin.")]
    private Vector3 launchOffset;

    public Vector3 LaunchOffset => launchOffset;
    public Vector3 ResolveLaunchOffset(ProjectileReleaseMarker marker) =>
        marker != null && marker.overrideLaunchOffset ? marker.launchOffset : launchOffset;
    public Vector3 ResolveLaunchPosition(Transform castOrigin) => ResolveLaunchPosition(castOrigin, null);
    public Vector3 ResolveLaunchPosition(Transform castOrigin, ProjectileReleaseMarker marker) =>
        ResolveLaunchPosition(new Pose(castOrigin.position, castOrigin.rotation), marker);
    public Vector3 ResolveLaunchPosition(Pose castOrigin, ProjectileReleaseMarker marker) =>
        castOrigin.position + castOrigin.rotation * ResolveLaunchOffset(marker);
    public ProjectileConfig DefaultProjectileConfig => projectileConfigOverride != null
        ? projectileConfigOverride : projectilePrefab != null ? projectilePrefab.config : null;

    public ShotPattern ResolvePattern(ProjectileReleaseMarker marker) =>
        marker?.shotPattern ? marker.shotPattern : shotPattern;
    public ProjectileConfig ResolveConfig(ProjectileReleaseMarker marker) =>
        marker?.projectileConfig ? marker.projectileConfig : DefaultProjectileConfig;
    public float ResolveSpeed(ProjectileReleaseMarker marker, SkillDefinition skill) =>
        marker?.SpeedOverride ?? (skill ? skill.projectileSpeed : 20f);

    public static Quaternion LaunchRotation(ProjectileReleaseMarker marker, Quaternion castRotation,
        Quaternion characterRotation, Vector3 aim)
    {
        if (marker?.launchFacing == ProjectileReleaseMarker.Facing.CharacterForwardOnGround)
        {
            var flat = Vector3.ProjectOnPlane(characterRotation * Vector3.forward, Vector3.up);
            if (flat.sqrMagnitude < .0001f) flat = Vector3.Cross(characterRotation * Vector3.right, Vector3.up);
            return Quaternion.LookRotation(flat, Vector3.up);
        }
        return Quaternion.LookRotation(aim.sqrMagnitude > .0001f ? aim : castRotation * Vector3.forward,
            castRotation * Vector3.up);
    }

    [PropertyOrder(-17)]
    [ShowInInspector, ReadOnly, BoxGroup("Execution"), LabelText("Resolution Rule")]
    private string ResolutionRuleLabel =>
        "Explicit payload prefab only";

    [PropertyOrder(-17)]
    [SerializeField, BoxGroup("Presentation"), AssetsOnly, DrawWithUnity, LabelText("Flash")]
    private GameObject projectileSpawnFlashPrefab;

    [PropertyOrder(-16)]
    [SerializeField, BoxGroup("Presentation"), AssetsOnly, DrawWithUnity, LabelText("Trail")]
    private GameObject projectileTrailVfxPrefab;

    [SerializeField, BoxGroup("Presentation"), PropertyOrder(-16), LabelText("Fade Trail After Impact")]
    private bool fadeTrailAfterImpact;

    [PropertyOrder(-15)]
    [SerializeField, BoxGroup("Presentation"), AssetsOnly, DrawWithUnity, LabelText("Hit")]
    private GameObject projectileHitVfxPrefab;

    [PropertyOrder(-14)]
    [SerializeField, BoxGroup("Presentation"), MinValue(0.01f)]
    [LabelText("Hit VFX Scale")]
    private float projectileHitVfxScale = 1f;

    public bool HasExplicitProjectilePrefab => projectilePrefab != null;
    public float SpreadAngle => spreadAngle;
    public override bool HasExecutionPresentationAssets => projectileSpawnFlashPrefab != null || projectileTrailVfxPrefab != null || projectileHitVfxPrefab != null;
    public bool HasProjectilePresentationAssets => HasExecutionPresentationAssets;
    public bool HasHitVfxScaleWithoutHitVfx => projectileHitVfxPrefab == null && !Mathf.Approximately(projectileHitVfxScale, 1f);
    public GameObject ProjectileTrailVfxPrefab => projectileTrailVfxPrefab;
    public bool FadeTrailAfterImpact => fadeTrailAfterImpact;
    public GameObject ProjectileSpawnFlashPrefab => projectileSpawnFlashPrefab;
    public GameObject ProjectileHitVfxPrefab => projectileHitVfxPrefab;
    public float ProjectileHitVfxScale => Mathf.Max(0.01f, projectileHitVfxScale);

    public bool HasResolvableProjectilePrefab()
    {
        return projectilePrefab != null;
    }

    public Projectile GetResolvedProjectilePrefab()
    {
        return projectilePrefab;
    }

    public override void CollectValidationIssues(List<string> issues)
    {
        if (issues == null)
            return;

        if (projectilePrefab == null)
            issues.Add("Projectile payload has no projectile prefab configured.");
        if (shotPattern && shotPattern.shots.Count == 0) issues.Add($"Shot pattern {shotPattern.name} is empty.");
    }

    /// <summary>
    /// Succeeds once at least one projectile is live. Whether it goes on to hit anything is not
    /// this payload's business - a valid shot that misses still costs the player.
    /// </summary>
    public override SkillExecutionResult ExecuteWithResult(SkillCastContext context)
    {
        if (context == null || context.User == null || context.CastOrigin == null)
        {
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingRuntimeContext,
                "Projectile payload executed without a caster or cast origin.");
        }

        Projectile prefab = GetResolvedProjectilePrefab();
        if (prefab == null)
        {
            Debug.LogError(
                $"Skill '{context.SkillDef?.name ?? name}' has no projectile prefab configured on its payload.",
                this);
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingAuthoringData,
                "Projectile payload has no projectile prefab configured.");
        }

        var pool = ProjectilePool.Instance;
        if (pool == null)
        {
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingRuntimeContext,
                "No ProjectilePool in the scene to spawn from.");
        }

        int projectileCount = context.SkillStats != null
            ? Mathf.Max(1, context.SkillStats.projectileCount)
            : 1;

        var volley = context.CasterContext?.DefensiveParryAttack?.GetProjectileVolley(context.ProjectileReleaseId);
        if (volley != null && !volley.Matches(context)) volley = null;
        var marker = context.ProjectileRelease;
        var config = ResolveConfig(marker);
        Vector3 origin = ResolveLaunchPosition(context.CastOrigin, marker);
        Vector3 aim = context.AimDirection;
        var target = context.PrimaryTargetContext;
        var dodge = context.CasterContext?.TargetIdentity == AITargetIdentity.Enemy &&
            target != null && target.TargetIdentity == AITargetIdentity.Player ? target.DashSystem : null;
        if ((context.ProjectileReleaseId != null || context.SkillDef?.defensiveParry?.mode == DefensiveParryMode.Projectile) &&
            target != null)
        {
            var body = target.ColliderRefs?.CharacterPositionCollider;
            if (body == null || !body.enabled) body = target.cc;
            Vector3 toTarget = (body != null && body.enabled ? body.bounds.center : target.transform.position) - origin;
            if (toTarget.sqrMagnitude > .0001f) aim = toTarget.normalized;
        }
        int spawned = 0;
        var pattern = ResolvePattern(marker);
        if (pattern) projectileCount = pattern.shots.Count;
        var muzzle = new Pose(origin, LaunchRotation(marker, context.CastOrigin.rotation,
            (context.CasterRoot ? context.CasterRoot : context.CastOrigin).rotation, aim));
        if (marker?.launchFacing == ProjectileReleaseMarker.Facing.CharacterForwardOnGround) aim = muzzle.forward;
        ProjectileFlightTarget flightTarget = default;
        if (config && config.motion)
        {
            Vector3 point = origin + muzzle.forward * Mathf.Max(1f, config.baseSpeed);
            if (context.AimTransform && context.AimTransform != context.CastOrigin)
                point = context.AimTransform.position;
            if (context.PrimaryTarget.TryResolveLiveTarget(out var locked, out _))
            {
                var body = target != null ? target.ColliderRefs?.CharacterPositionCollider : null;
                point = body ? body.bounds.center : locked.position;
            }
            else if (context.PrimaryTarget.WasAssigned) point = context.PrimaryTarget.LastKnownDeliveryPoint;
            flightTarget = new ProjectileFlightTarget(point, context.PrimaryTarget);
        }

        for (int i = 0; i < projectileCount; i++)
        {
            var pose = ResolveShotPose(pattern, muzzle, aim, i, projectileCount);
            Vector3 dir = pose.forward;
            // Atomic spawn: AcquireInactive hands back a reset-but-inactive instance, so the
            // skill's context, stats, layer, and VFX are all in place before anything runs.
            Projectile projectileInstance = pool.AcquireInactive(
                prefab,
                pose.position,
                pose.rotation);
            if (projectileInstance == null) continue;
            ProjectileLayerUtility.ApplyForSkillUser(projectileInstance.gameObject, context.User);

            projectileInstance.InitFromSkillExecution(
                config,
                context.User,
                context.SkillDef,
                this,
                context.SkillStats,
                dir,
                prefab,
                context.CombatChainId,
                context.CombatDepth,
                context.FollowUpProvenance,
                ResolveSpeed(marker, context.SkillDef), flightTarget);

            projectileInstance.BindDodgeTarget(context.PrimaryTarget, dodge);
            projectileInstance.BindParryVolley(volley);
            pool.ActivateForSpawn(projectileInstance);
            spawned++;
        }

        if (spawned > 0)
        {
            context.CasterContext?.SkillManager?.NotifyProjectileReleased(context.RequestId, context.ProjectileReleaseId);
            return SkillExecutionResult.Succeeded;
        }

        volley?.FinishRelease();
        return SkillExecutionResult.Failed(
            SkillExecutionFailureReason.NoEffect,
            "Projectile payload could not spawn a single projectile.");
    }

    public Pose ResolveShotPose(ShotPattern pattern, Pose muzzle, Vector3 aim, int index, int count) =>
        pattern ? pattern.Resolve(index, muzzle) :
            new Pose(muzzle.position, Quaternion.LookRotation(ComputeDirection(aim, index, count), Vector3.up));

    private Vector3 ComputeDirection(Vector3 baseDirection, int projectileIndex, int projectileCount)
    {
        Vector3 dir = baseDirection.sqrMagnitude > 0.0001f
            ? baseDirection.normalized
            : Vector3.forward;

        if (projectileCount <= 1)
            return dir;

        float t = (float)projectileIndex / (projectileCount - 1) - 0.5f;
        float angle = t * spreadAngle;
        return (Quaternion.AngleAxis(angle, Vector3.up) * dir).normalized;
    }

    private static void MarkDirty(Object target)
    {
#if UNITY_EDITOR
        if (target != null)
            EditorUtility.SetDirty(target);
#endif
    }
}
