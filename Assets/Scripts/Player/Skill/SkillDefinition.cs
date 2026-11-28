using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Animancer;
using Sirenix.OdinInspector;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[UnityEngine.Scripting.APIUpdating.MovedFrom(true, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "SkillGemDefinition")]
[HideMonoScript]
public partial class SkillDefinition : SkillDefinitionBase
{
    [SerializeField, FoldoutGroup("Gameplay/AI Activation Zone")]
    SkillActivationZone activationZone = SkillActivationZone.Default;
    public SkillActivationZone ActivationZone => activationZone;
    [Tooltip("Remove this status from the caster when this skill's animation completes successfully.")]
    public StatusEffectDef removeSelfStatusOnCompletion;
#if UNITY_EDITOR
    public void SetActivationZoneForAuthoring(SkillActivationZone zone) => activationZone = zone;
#endif

    [UnityEngine.Serialization.FormerlySerializedAs("blockSettings")]
    [SerializeField, FoldoutGroup("Defensive Parry"), InlineProperty, HideLabel]
    SkillDefensiveParrySettings parrySettings = new SkillDefensiveParrySettings { enabled = false };
    // Runtime opt-in stays nullable; serialized authoring data belongs to this Skill.
    public SkillDefensiveParrySettings defensiveParry
    {
        get => parrySettings != null && parrySettings.enabled ? parrySettings : null;
        set => parrySettings = value != null ? value.Copy() : new SkillDefensiveParrySettings { enabled = false };
    }
    public SkillDefensiveParrySettings ParrySettings => parrySettings;
    public override SkillUpgradeTreeDefinition UpgradeTree => upgradeTree;
    public override string SkillDefinitionId => NormalizeSkillId(skillId);
    public override string SkillDefinitionDisplayName => displayName;
    public override Sprite SkillDefinitionIcon => icon;

    private const float DefaultCastPointNormalized = 0.35f;
    private const float WarningCastPointMin = 0.05f;
    private const float WarningCastPointMax = 0.95f;

    private enum SkillConfigStatus
    {
        Valid,
        Warning,
        Error,
    }

    private ProjectileSkillPayloadDef ProjectilePayload => TryFindPayload(out ProjectileSkillPayloadDef found) ? found : null;
    private bool HasProjectilePayload => ProjectilePayload != null;
    private bool HasProjectileExecutionIntent => HasProjectilePayload;
    private bool HasAnyRadiusConfigured => baseRadius > 0f;
    private bool HasProjectilePresentationAssets => ProjectilePayload != null && ProjectilePayload.HasProjectilePresentationAssets;
    private bool HasAnimationPresentationAssets => castCue != null || skillClip != null || HasSkillVfxEvents;
    private bool HasAnyPresentationAssets => HasProjectilePresentationAssets || HasAnimationPresentationAssets;
    private bool HasBlockingError => GetConfigStatus() == SkillConfigStatus.Error;
    private bool HasWarning => !HasBlockingError && !string.IsNullOrEmpty(WarningSummary);
    private bool HasInfo => !string.IsNullOrEmpty(InfoSummary);

    [PropertyOrder(-131), ShowInInspector, HideIf(nameof(IsCombo))]
    [FoldoutGroup("Authoring Summary", Expanded = true), LabelText("Preview As")]
    [Tooltip("Inspector preview only. The caller chooses the execution kind at runtime; Combo steps always use Basic Melee.")]
    public SkillExecutionKind ValidationExecutionKind { get; set; }

    [PropertyOrder(-130)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Authoring Summary", Expanded = true), LabelText("Skill")]
    private string SummarySkillName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;

    [PropertyOrder(-129)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Authoring Summary", Expanded = true), LabelText("Identity")]
    private string SummaryIdentity => $"ID: {FormatSkillId(skillId)} / Tags: {FormatTags(tags)}";

    [PropertyOrder(-128)]
    [InfoBox("$BlockingErrorSummary", InfoMessageType.Error, VisibleIf = nameof(HasBlockingError))]
    [InfoBox("$WarningSummary", InfoMessageType.Warning, VisibleIf = nameof(HasWarning))]
    [InfoBox("$InfoSummary", InfoMessageType.Info, VisibleIf = nameof(HasInfo))]
    [ShowInInspector, ReadOnly, FoldoutGroup("Authoring Summary", Expanded = true), LabelText("Runtime Summary")]
    private string RuntimeSummaryLine => BuildRuntimeSummaryLine();

    [PropertyOrder(-127)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Authoring Summary", Expanded = true), HorizontalGroup("Authoring Summary/StatusStrip")]
    [LabelText("Preview Status")]
    private string ConfigStatusLabel => GetConfigStatus().ToString();

    [PropertyOrder(-126)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Authoring Summary", Expanded = true), HorizontalGroup("Authoring Summary/StatusStrip")]
    [LabelText("Execution Mode")]
    private string ExecutionStatusLabel => GetResolvedRuntimeModeLabel();

    [PropertyOrder(-124)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Authoring Summary", Expanded = true), HorizontalGroup("Authoring Summary/StatusStrip")]
    [LabelText("Presentation")]
    private string PresentationStatusLabel => GetPresentationStatusLabel();

    [PropertyOrder(-100)]
    [FoldoutGroup("Identity", Expanded = true), AssetsOnly, PreviewField(80, ObjectFieldAlignment.Left), LabelText("Icon")]
    public Sprite icon;

    [PropertyOrder(-99)]
    [FoldoutGroup("Identity", Expanded = true), LabelText("Display Name")]
    public string displayName;

    [PropertyOrder(-98)]
    [FoldoutGroup("Identity", Expanded = true), LabelText("Skill ID")]
    [ValidateInput(nameof(HasSkillId), "Skill ID is required for runtime lookup.")]
    public string skillId;

    [PropertyOrder(-97)]
    [FoldoutGroup("Identity", Expanded = true), LabelText("Tags")]
    public SkillTag tags;

    [PropertyOrder(-96)]
    [FoldoutGroup("Identity", Expanded = true), LabelText("Description"), TextArea(3, 5)]
    public string description;

    [PropertyOrder(-80)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Damage"), MinValue(0f)]
    public float baseDamage = 10f;

    [PropertyOrder(-79)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Damage Coefficient"), MinValue(0f)]
    public float damageCoefficient;

    [PropertyOrder(-79)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Stagger Power"), MinValue(0f)]
    public float baseStaggerPower = 10f;

    [PropertyOrder(-79)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Mana Cost"), MinValue(0f)]
    public float baseManaCost = 10f;

    [PropertyOrder(-78)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Cast Time"), MinValue(0f), SuffixLabel("s")]
    public float baseCastTime = 0.5f;

    [PropertyOrder(-77)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Cooldown"), MinValue(0f), SuffixLabel("s")]
    public float baseCooldown = 0f;

    [PropertyOrder(-77)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Max Charges"), MinValue(1)]
    [Tooltip("How many casts can be banked. Charges recharge one after another, each taking Cooldown seconds.")]
    public int baseMaxCharges = 1;

    [PropertyOrder(-76)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Crit Chance"), MinValue(0f), SuffixLabel("%")]
    public float baseCritChance = 5f;

    [PropertyOrder(-75)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Projectile Count"), MinValue(1)]
    public int baseProjectilesCount = 1;

    [PropertyOrder(-74)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Projectile Speed"), MinValue(0f), SuffixLabel("m/s")]
    public float projectileSpeed = 5f;

    [PropertyOrder(-73)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Area Of Effect"), ToggleLeft]
    public bool AreaofEffec = false;

    [PropertyOrder(-72)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Radius"), MinValue(0f), SuffixLabel("m")]
    public float baseRadius = 0f;

    [FoldoutGroup("Gameplay/Party Command Placement"), LabelText("Placement Mode")]
    [Tooltip("Where a player-commanded Ally or Helper uses this skill. Player-relative modes ignore the player's selected enemy.")]
    public PartyCommandPlacementMode partyCommandPlacementMode = PartyCommandPlacementMode.PlayerTarget;

    [FoldoutGroup("Gameplay/Party Command Placement"), LabelText("No Target Placement")]
    [ShowIf("@partyCommandPlacementMode == PartyCommandPlacementMode.PlayerTarget")]
    public PartyCommandNoTargetPlacement partyCommandNoTargetPlacement = PartyCommandNoTargetPlacement.InFrontOfPlayer;

    [FoldoutGroup("Gameplay/Party Command Placement"), LabelText("Target Distance"), MinValue(0.1f), SuffixLabel("m")]
    [ShowIf("@partyCommandPlacementMode == PartyCommandPlacementMode.PlayerTarget")]
    [Tooltip("Caster distance from the player's target at the Placement Point of a party command. Payload-specific placement takes priority.")]
    public float partyCommandTargetDistance = 1.5f;

    [FoldoutGroup("Gameplay/Party Command Placement"), LabelText("Player Distance"), MinValue(0.1f), SuffixLabel("m")]
    [Tooltip("Maximum radius around the player, or forward distance from the player. Also used by No Target Placement.")]
    public float partyCommandPlayerDistance = 3f;

    [PropertyOrder(-70)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Effect Duration"), MinValue(0f), SuffixLabel("s")]
    public float baseEffectDuration = 0f;

    [PropertyOrder(-70)]
    [FoldoutGroup("Gameplay", Expanded = true), LabelText("Heal Power"), MinValue(0f)]
    public float baseHealPower = 0f;

    [PropertyOrder(-65)]
    [FoldoutGroup("Active Skill Tree", Expanded = false), AssetsOnly, LabelText("Upgrade Tree")]
    [Tooltip("Default Active Skill Tree used by loadout variants that do not provide an override.")]
    public SkillUpgradeTreeDefinition upgradeTree;

    [PropertyOrder(-60)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Execution", Expanded = true), LabelText("Primary Source")]
    private string PrimaryExecutionSourceLabel => IsCombo ? $"Combo ({MeleeStepCount} steps)" : payload != null
        ? $"Payload ({payload.name})"
        : "None";

    [PropertyOrder(-58)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Execution", Expanded = true), LabelText("Resolved Runtime Mode")]
    private string ResolvedRuntimeModeLabel => GetResolvedRuntimeModeLabel();

    [PropertyOrder(-57)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Execution", Expanded = true), LabelText("Projectile Ownership")]
    private string ProjectileOwnershipLabel => GetProjectileOwnershipLabel();

    [PropertyOrder(-56)]
    [SerializeField, HideInInspector]
    public SkillPayloadDef payload;

    [PropertyOrder(-37)]
    [FoldoutGroup("Presentation", Expanded = true), AssetsOnly, LabelText("Cast Cue")]
    [HideIf(nameof(IsCombo))]
    public AudioCue castCue;

    [PropertyOrder(-36)]
    [FoldoutGroup("Presentation", Expanded = true), LabelText("Skill Clip")]
    [HideIf(nameof(IsCombo))]
    [Tooltip("Per-skill Animancer transition. Set the clip plus Fade, Speed, Start Time, and optional transition events here.")]
    public ClipTransition skillClip;

    [SerializeField, FoldoutGroup("Presentation"), LabelText("Target Rush")]
    private SkillTargetRushSettings targetRush = new();
    [SerializeField, HideInInspector] private AnimationAudioTrack skillAudio = new();
    public SkillTargetRushSettings TargetRush => targetRush;
    public bool UsesTargetRush => targetRush != null && targetRush.enabled;
    [SerializeField, FoldoutGroup("Presentation"), LabelText("Aerial Shoot / Dive")]
    private SkillAerialSettings aerial = new();
    public SkillAerialSettings Aerial => aerial;
    public bool UsesAerial => aerial != null && aerial.enabled;
    public AnimationAudioTrack SkillAudio => skillAudio;

    [PropertyOrder(-35)]
    [FoldoutGroup("Presentation", Expanded = true), LabelText("Ignore Character Collision During Root Motion"), ToggleLeft]
    [Tooltip("Keeps root motion collision against the world while preventing Player, Enemy, and Ally bodies from acting as ground or steps.")]
    [SerializeField] private bool ignoreCharacterCollisionDuringRootMotion = true;

    [PropertyOrder(-35)]
    [FoldoutGroup("Presentation", Expanded = true), LabelText("Preserve Vertical Root Motion"), ToggleLeft]
    [Tooltip("Keep the clip's jump height when Party Command or a helper requests planar root motion. Other skills retain their existing planar policy.")]
    [SerializeField] private bool preserveVerticalRootMotion;

    [PropertyOrder(-35)]
    [FoldoutGroup("Presentation", Expanded = true), LabelText("Apply Clip Root Yaw"), ToggleLeft]
    [Tooltip("Rotate the caster around its up axis using this skill clip's root motion.")]
    [SerializeField] private bool applyClipRootYaw;

    [PropertyOrder(-35)]
    [FoldoutGroup("Presentation", Expanded = true), LabelText("Cast Point"), Range(0f, 1f), SuffixLabel("normalized")]
    [HideIf(nameof(IsCombo))]
    public float castPointNormalized = DefaultCastPointNormalized;
    [HideInInspector] public List<ProjectileReleaseMarker> projectileReleases = new();
    public bool HasProjectileReleases => projectileReleases != null && projectileReleases.Count > 0;
    internal ProjectileReleaseMarker[] OrderedProjectileReleases() =>
        projectileReleases.OrderBy(marker => marker.normalizedTime).ToArray();
    public bool SupportsProjectileReleases => !IsCombo && !UsesAerial && !UsesTargetRush && !IsCutsceneSkill &&
        HasProjectilePayload && skillClip?.Clip != null;


    [SerializeField, HideInInspector]
    private List<SkillVfxEvent> skillVfxEvents = new List<SkillVfxEvent>();

    [PropertyOrder(-26)]
    [FoldoutGroup("Feedback", Expanded = false), LabelText("HitLag Duration"), MinValue(0f), SuffixLabel("s")]
    [SerializeField] private float hitLagDuration = 0.06f;

    [PropertyOrder(-26)]
    [FoldoutGroup("Feedback", Expanded = false), LabelText("HitLag Time Scale"), Range(0.01f, 1f)]
    [SerializeField] private float hitLagTimeScale = 0.05f;

    [PropertyOrder(-26)]
    [FoldoutGroup("Feedback", Expanded = false), LabelText("HitLag Shape (optional)")]
    [SerializeField] private AnimationCurve hitLagShape = null;

    public float HitLagDuration => hitLagDuration;
    public float HitLagTimeScale => hitLagTimeScale;
    public AnimationCurve HitLagShape => hitLagShape;
    public bool HasHitLag => HasHitLagMarker();
    public bool IgnoreCharacterCollisionDuringRootMotion => ignoreCharacterCollisionDuringRootMotion;
    public bool PreserveVerticalRootMotion => preserveVerticalRootMotion;
    public bool ApplyClipRootYaw => applyClipRootYaw;

    [PropertyOrder(-25)]
    [FoldoutGroup("Cutscene Skill", Expanded = false), LabelText("Is Cutscene Skill"), ToggleLeft]
    [SerializeField] private bool isCutsceneSkill;

    [PropertyOrder(-24)]
    [FoldoutGroup("Cutscene Skill", Expanded = false), ShowIf(nameof(isCutsceneSkill)), HideLabel]
    [SerializeField] private CutsceneDef cutsceneDef = new CutsceneDef();

    public bool IsCutsceneSkill => isCutsceneSkill;
    public CutsceneDef CutsceneDef => cutsceneDef;

    [UnityEngine.Serialization.FormerlySerializedAs("blockablePreCast")]
    [PropertyOrder(-34)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Parryable"), ToggleLeft]
    [SerializeField] private bool parryablePreCast;

    [PropertyOrder(-33)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Open Event")]
    [SerializeField] private CombatTimelineEventName preCastOpenTimelineEvent = CombatTimelineEventName.PreCastOpen;

    [PropertyOrder(-32)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Close Event")]
    [SerializeField] private CombatTimelineEventName preCastCloseTimelineEvent = CombatTimelineEventName.PreCastClose;

    [PropertyOrder(-31)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Fallback Window"), ToggleLeft]
    [SerializeField] private bool useFallbackPreCastWindow = true;

    [PropertyOrder(-30)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Fallback Open"), Range(0f, 1f), SuffixLabel("normalized")]
    [SerializeField] private float fallbackPreCastOpenNormalized = 0f;

    [PropertyOrder(-29)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Fallback Close"), Range(0f, 1f), SuffixLabel("normalized")]
    [SerializeField] private float fallbackPreCastCloseNormalized = DefaultCastPointNormalized;

    [PropertyOrder(-28)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), AssetsOnly, LabelText("Indicator Prefab")]
    [SerializeField] private GameObject preCastIndicatorPrefab;

    [PropertyOrder(-27)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Cancel On Stun"), ToggleLeft]
    [SerializeField] private bool cancelPreCastOnStun = true;

    [PropertyOrder(-26)]
    [FoldoutGroup("Pre-Cast Parry", Expanded = false), LabelText("Cancel On Stagger"), ToggleLeft]
    [SerializeField] private bool cancelPreCastOnStagger = true;

    public IReadOnlyList<SkillVfxEvent> SkillVfxEvents => skillVfxEvents ?? (skillVfxEvents = new List<SkillVfxEvent>());
    public bool HasSkillVfxEvents => skillVfxEvents != null && skillVfxEvents.Count > 0;
    public bool RequiresSkillTimelineEvents =>
        HasProjectileReleases || (payload != null && payload.RequiresSkillTimelineEvents) || HasSkillVfxEvents;

    public void ReplaceSkillVfxEvents(List<SkillVfxEvent> events)
    {
        skillVfxEvents = events ?? new List<SkillVfxEvent>();
    }

    public void MoveSkillVfxCue(int oldCueIndex, int newCueIndex)
    {
        if (skillVfxEvents == null || oldCueIndex < 0 || newCueIndex < 0 || oldCueIndex == newCueIndex)
            return;

        for (int i = 0; i < skillVfxEvents.Count; i++)
        {
            SkillVfxEvent cue = skillVfxEvents[i];
            if (cue == null)
                continue;

            cue.cueIndex = AnimationVfxCueIndexUtility.AfterMove(cue.cueIndex, oldCueIndex, newCueIndex);
        }
    }

    public void RemoveSkillVfxCue(int cueIndex)
    {
        if (skillVfxEvents == null || cueIndex < 0)
            return;

        skillVfxEvents.RemoveAll(cue => cue != null && cue.cueIndex == cueIndex);
        for (int i = 0; i < skillVfxEvents.Count; i++)
        {
            SkillVfxEvent cue = skillVfxEvents[i];
            if (cue != null)
                cue.cueIndex = AnimationVfxCueIndexUtility.AfterRemoval(cue.cueIndex, cueIndex);
        }
    }

    public int GetSkillVfxMarkerCount()
    {
        AnimancerEvent.Sequence events = skillClip?.Events;
        if (events == null)
            return 0;

        StringReference vfxEventName = CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx);
        int count = 0;
        for (int i = 0; i < events.Count; i++)
        {
            if (events.GetName(i) == vfxEventName)
                count++;
        }

        return count;
    }

    public void CollectTimelineEventNames(List<CombatTimelineEventName> eventNames)
    {
        if (eventNames == null)
            return;

        payload?.CollectTimelineEventNames(eventNames);

        if (HasSkillVfxEvents)
            CombatTimelineEventNames.AddUnique(eventNames, CombatTimelineEventName.Vfx);

        if (HasShakeCameraMarker())
            CombatTimelineEventNames.AddUnique(eventNames, CombatTimelineEventName.ShakeCamera);

        if (HasHitLagMarker())
            CombatTimelineEventNames.AddUnique(eventNames, CombatTimelineEventName.HitLag);
    }

    public void CollectRequiredTimelineValidationIssues(List<string> issues)
        => CollectTimelineValidationIssues(SkillExecutionKind.StandardSkill, issues);

    public void CollectTimelineValidationIssues(SkillExecutionKind kind, List<string> issues)
    {
        if (issues == null || !TryGetExecution(out var execution))
            return;

        var requiredEventNames = new List<CombatTimelineEventName>();
        execution.CollectTimelineEventNames(requiredEventNames);
        if (requiredEventNames.Count == 0)
            return;

        AnimancerEvent.Sequence events = skillClip?.Events;
        if (events == null || events.Count == 0)
        {
            issues.Add(
                $"Execution payload requires timeline event(s) [{string.Join(", ", requiredEventNames)}], but Skill Clip has no authored events.");
            return;
        }

        for (int requiredIndex = 0; requiredIndex < requiredEventNames.Count; requiredIndex++)
        {
            CombatTimelineEventName requiredEventName = requiredEventNames[requiredIndex];
            StringReference markerName = CombatTimelineEventNames.ToStringReference(requiredEventName);
            bool found = false;

            for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
            {
                if (events.GetName(eventIndex) != markerName)
                    continue;

                if (found && requiredEventName == CombatTimelineEventName.OpenSpecialShootPoints)
                    issues.Add("Skill Clip must contain exactly one OpenSpecialShootPoints marker.");
                found = true;
                if (execution.RequiresTimelineEventAfterCastPoint(requiredEventName))
                {
                    float time = events[eventIndex].normalizedTime;
                    float castPoint = GetExecutionCastPointNormalized(kind);
                    if (!IsTimelineListenerReadyAt(kind, time))
                        issues.Add(kind == SkillExecutionKind.BasicMelee
                            ? $"Skill Clip event '{requiredEventName}' ({time:0.###}) must have a finite time at or after 0; Basic Melee arms its listener before playback."
                            : $"Skill Clip event '{requiredEventName}' ({time:0.###}) must occur after Cast Point ({castPoint:0.###}); its listener is armed when the payload executes.");
                }
            }

            if (!found)
                issues.Add($"Skill Clip is missing required timeline event '{requiredEventName}'.");
        }
    }

    // Compatibility entry point for callers expecting standard-skill errors as strings.
    public void CollectExecutionValidationIssues(List<string> issues)
    {
        if (issues == null)
            return;

        var diagnostics = new List<SkillValidationIssue>();
        CollectValidationIssues(diagnostics);
        foreach (var diagnostic in diagnostics)
            if (diagnostic.Severity == SkillValidationSeverity.Error) issues.Add(diagnostic.ToString());
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        skillId = NormalizeSkillId(skillId);
        // Transient editor working copies share their source identity. Only assets
        // participate in the project-wide uniqueness constraint.
        if (string.IsNullOrEmpty(skillId) || !AssetDatabase.Contains(this))
            return;

        string[] guids = AssetDatabase.FindAssets("t:SkillDefinition");
        string ownPath = AssetDatabase.GetAssetPath(this);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.Equals(path, ownPath, StringComparison.OrdinalIgnoreCase))
                continue;

            SkillDefinition other = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            if (other != null && NormalizeSkillId(other.skillId) == skillId)
            {
                // A newly duplicated asset still has the source ID until its import callback finishes.
                EditorApplication.delayCall += () =>
                {
                    if (this != null && other != null && !string.IsNullOrEmpty(SkillDefinitionId) &&
                        SkillDefinitionId == other.SkillDefinitionId && AssetDatabase.Contains(this) && AssetDatabase.Contains(other))
                        Debug.LogError($"Skill ID '{skillId}' is duplicated by '{AssetDatabase.GetAssetPath(other)}'.", this);
                };
                break;
            }
        }
    }
#endif

    public override void CollectUpgradeIds(List<string> ids)
    {
        payload?.CollectUpgradeIds(ids);
    }

    bool HasShakeCameraMarker()
    {
        AnimancerEvent.Sequence events = skillClip?.Events;
        if (events == null)
            return false;

        StringReference shakeName =
            CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.ShakeCamera);
        for (int i = 0; i < events.Count; i++)
        {
            if (events.GetName(i) == shakeName)
                return true;
        }

        return false;
    }

    bool HasHitLagMarker()
    {
        AnimancerEvent.Sequence events = skillClip?.Events;
        if (events == null)
            return false;

        StringReference hitLagName =
            CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.HitLag);
        for (int i = 0; i < events.Count; i++)
        {
            if (events.GetName(i) == hitLagName)
                return true;
        }

        return false;
    }

    public void CollectSkillVfxValidationIssues(List<string> issues)
    {
        CollectSkillVfxValidationIssues(skillVfxEvents, GetSkillVfxMarkerCount(), issues);
    }

    public static void CollectSkillVfxValidationIssues(
        IReadOnlyList<SkillVfxEvent> events,
        List<string> issues)
    {
        CollectSkillVfxValidationIssues(events, -1, issues);
    }

    private static void CollectSkillVfxValidationIssues(
        IReadOnlyList<SkillVfxEvent> events,
        int markerCount,
        List<string> issues)
    {
        AnimationVfxValidation.CollectIssues(
            new SkillVfxCueSource(events),
            markerCount,
            "Skill Clip",
            issues);
    }

    [PropertyOrder(200)]
    [ShowInInspector, ReadOnly, FoldoutGroup("Tools", Expanded = true), LabelText("Authoring")]
    private string ToolingSummary =>
        "Use these helpers to normalize cast timing. Execution data is owned by the embedded payload.";

    [PropertyOrder(203)]
    [FoldoutGroup("Tools", Expanded = true), Button("Normalize Cast Point")]
    private void NormalizeCastPoint()
    {
        castPointNormalized = GetCastPointNormalized();
        MarkDirty(this);
    }

    private bool HasSkillId()
    {
        return !string.IsNullOrWhiteSpace(NormalizeSkillId(skillId));
    }

    public static string NormalizeSkillId(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim().ToLowerInvariant();
    }

    private string BlockingErrorSummary => GetValidationSummary(SkillValidationSeverity.Error);
    private string WarningSummary => GetValidationSummary(SkillValidationSeverity.Warning);

    private void CollectAuthoringWarnings(List<string> warnings)
    {
        if (AreaofEffec && !HasAnyRadiusConfigured)
            warnings.Add("Area Of Effect is enabled, but base radius currently resolves to 0.");

        if (skillClip != null && (castPointNormalized < WarningCastPointMin || castPointNormalized > WarningCastPointMax))
            warnings.Add("Cast Point is technically valid, but sits in an extreme range that is easy to mistime in animation-driven skills.");

        if (ProjectilePayload != null && ProjectilePayload.HasHitVfxScaleWithoutHitVfx)
            warnings.Add("Hit VFX Scale is set, but there is no projectile hit VFX assigned.");
    }

    private string InfoSummary
    {
        get
        {
            var notes = new List<string>();

#if UNITY_EDITOR
            if (payload != null && IsPayloadEmbedded())
                notes.Add("Execution payload is embedded and owned by this skill asset.");
#endif

            return string.Join("\n", notes);
        }
    }

    private SkillConfigStatus GetConfigStatus()
    {
        if (!string.IsNullOrEmpty(BlockingErrorSummary))
            return SkillConfigStatus.Error;
        if (!string.IsNullOrEmpty(WarningSummary))
            return SkillConfigStatus.Warning;
        return SkillConfigStatus.Valid;
    }

    private string BuildRuntimeSummaryLine()
    {
        if (IsCombo)
            return GetResolvedRuntimeModeLabel();

        string projectileLabel = HasProjectileExecutionIntent ? "Projectile" : "Non-Projectile";
        string aoeLabel = AreaofEffec && HasAnyRadiusConfigured ? "AoE" : "Single Target";
        string execLabel = GetResolvedRuntimeModeLabel();
        string presentationLabel = GetPresentationStatusLabel();

        return $"{projectileLabel} / {aoeLabel} / Exec: {execLabel} / Presentation: {presentationLabel}";
    }

    private string GetResolvedRuntimeModeLabel()
    {
        if (IsCombo)
            return $"Combo ({MeleeStepCount} steps)";

        if (payload == null)
            return "Invalid";

        if (HasProjectilePayload)
        {
            if (ProjectilePayload.HasExplicitProjectilePrefab)
                return "Payload -> Projectile";

            return "Payload -> Projectile (Invalid)";
        }

        return $"Payload -> {FormatPayloadTypeName(payload)}";
    }

    private string GetProjectileOwnershipLabel()
    {
        if (!HasProjectileExecutionIntent)
            return "Not a projectile execution path";

        if (HasProjectilePayload)
        {
            if (ProjectilePayload.HasExplicitProjectilePrefab)
                return "Payload owns projectile prefab";

            return "Projectile owner missing";
        }

        return "Projectile owner missing";
    }

    private string GetPresentationStatusLabel()
    {
        if (!HasAnyPresentationAssets)
            return "Minimal";

        if (HasAnimationPresentationAssets && (!HasProjectileExecutionIntent || HasProjectilePresentationAssets))
            return "Configured";

        return "Partial";
    }

    private static string FormatSkillId(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Missing" : value.Trim();
    }

    private static string FormatTags(SkillTag value)
    {
        return value == SkillTag.None ? "None" : value.ToString();
    }

    private static string FormatPayloadTypeName(SkillPayloadDef value)
    {
        if (value == null)
            return "None";

        string name = value.GetType().Name;
        string[] suffixes = { "SkillPayloadDef", "PayloadDef", "Definition", "Def" };
        for (int i = 0; i < suffixes.Length; i++)
        {
            string suffix = suffixes[i];
            if (name.EndsWith(suffix, StringComparison.Ordinal))
            {
                name = name.Substring(0, name.Length - suffix.Length);
                break;
            }
        }

        if (string.IsNullOrEmpty(name))
            return value.name;

        var builder = new StringBuilder(name.Length + 8);
        for (int i = 0; i < name.Length; i++)
        {
            char current = name[i];
            if (i > 0 && char.IsUpper(current) && !char.IsWhiteSpace(name[i - 1]))
                builder.Append(' ');

            builder.Append(current);
        }

        return builder.ToString();
    }

#if UNITY_EDITOR
    private bool IsPayloadEmbedded()
    {
        if (payload == null || !AssetDatabase.IsSubAsset(payload))
            return false;

        string skillPath = AssetDatabase.GetAssetPath(this);
        return !string.IsNullOrEmpty(skillPath) &&
               string.Equals(skillPath, AssetDatabase.GetAssetPath(payload), StringComparison.OrdinalIgnoreCase);
    }

    static void CollectReferencedPayloads(SkillPayloadDef candidate, HashSet<SkillPayloadDef> referenced)
    {
        if (candidate == null || !referenced.Add(candidate))
            return;

        if (candidate is CompositeSkillPayloadDef composite)
        {
            IReadOnlyList<SkillEffectStep> steps = composite.Steps;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i] is PayloadStep payloadStep)
                    CollectReferencedPayloads(payloadStep.Payload, referenced);
            }
        }
    }
#endif

    private static void MarkDirty(UnityEngine.Object target)
    {
#if UNITY_EDITOR
        if (target != null)
            EditorUtility.SetDirty(target);
#endif
    }

    public float GetCastPointNormalized()
    {
        if (!float.IsFinite(castPointNormalized))
            return DefaultCastPointNormalized;

        return Mathf.Clamp(castPointNormalized, 0f, 0.999f);
    }

    public bool ParryablePreCast => parryablePreCast;
    public bool UseFallbackPreCastWindow => parryablePreCast && useFallbackPreCastWindow;
    public CombatTimelineEventName PreCastOpenEventName => preCastOpenTimelineEvent;
    public CombatTimelineEventName PreCastCloseEventName => preCastCloseTimelineEvent;
    public GameObject PreCastIndicatorPrefab => preCastIndicatorPrefab;
    public bool CancelPreCastOnStun => cancelPreCastOnStun;
    public bool CancelPreCastOnStagger => cancelPreCastOnStagger;

    public float FallbackPreCastOpenNormalized
    {
        get
        {
            if (!float.IsFinite(fallbackPreCastOpenNormalized))
                return 0f;

            return Mathf.Clamp(fallbackPreCastOpenNormalized, 0f, 0.999f);
        }
    }

    public float FallbackPreCastCloseNormalized
    {
        get
        {
            float close = float.IsFinite(fallbackPreCastCloseNormalized)
                ? Mathf.Clamp(fallbackPreCastCloseNormalized, 0f, 0.999f)
                : GetCastPointNormalized();

            float open = FallbackPreCastOpenNormalized;
            if (close <= open)
                close = Mathf.Max(open, GetCastPointNormalized());

            return Mathf.Clamp(close, 0f, 0.999f);
        }
    }

    public bool IsPreCastOpenEvent(CombatTimelineEventName eventName)
    {
        return eventName == PreCastOpenEventName;
    }

    public bool IsPreCastCloseEvent(CombatTimelineEventName eventName)
    {
        return eventName == PreCastCloseEventName;
    }

    public void CollectPreCastTimelineEventNames(List<CombatTimelineEventName> eventNames)
    {
        if (!parryablePreCast)
            return;

        CombatTimelineEventNames.AddUnique(eventNames, PreCastOpenEventName);
        CombatTimelineEventNames.AddUnique(eventNames, PreCastCloseEventName);
    }

    public ChainStepContinueMode GetChainContinueMode()
    {
        return TryGetExecution(out var execution)
            ? execution.GetChainContinueMode()
            : ChainStepContinueMode.OnStepComplete;
    }

    public float GetChainContinueNormalizedTime()
    {
        return TryGetExecution(out var execution)
            ? execution.GetChainContinueNormalizedTime()
            : 1f;
    }

    public bool TryFindPayload<T>(out T found) where T : SkillPayloadDef
    {
        found = TryGetExecution(out var execution) ? FindPayloadRecursive<T>(execution) : null;
        return found != null;
    }

    static T FindPayloadRecursive<T>(SkillPayloadDef candidate) where T : SkillPayloadDef
    {
        if (candidate == null)
            return null;

        if (candidate is T match)
            return match;

        if (candidate is CompositeSkillPayloadDef composite)
        {
            IReadOnlyList<SkillEffectStep> steps = composite.Steps;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i] is PayloadStep payloadStep && payloadStep.Payload is not CompositeSkillPayloadDef)
                {
                    T nested = FindPayloadRecursive<T>(payloadStep.Payload);
                    if (nested != null)
                        return nested;
                }
            }
        }

        return null;
    }

}
