using UnityEngine;

public sealed class SkillCastContext
{
    public SkillExecutionKind ExecutionKind { get; }
    public MeleeType MeleeType { get; }
    public bool IsBasicMelee => ExecutionKind == SkillExecutionKind.BasicMelee;
    internal PrefabHitboxSkillPayloadDef WindupHitbox { get; set; }
    internal ProjectileReleaseMarker ProjectileRelease { get; set; }
    internal string ProjectileReleaseId => ProjectileRelease?.id;
    internal bool ScheduledCastPoint { get; set; }
    public ISkillUser User { get; }
    public SkillDefinition SkillDef { get; }
    public SkillPayloadDef Execution { get; }
    public FinalSkillStats SkillStats { get; }
    public SkillUpgradeStatSnapshot Upgrades { get; }
    public CharacterAnimBrain AnimBrain { get; }
    public int RequestId { get; }
    public Transform CastOrigin { get; }
    public Transform AimTransform { get; }
    public Vector3 AimDirection { get; }
    public GameObject CasterObject { get; }
    public Transform CasterRoot { get; }
    public ulong CombatChainId { get; }
    public int CombatDepth { get; }
    public FollowUpExecutionProvenance FollowUpProvenance { get; }
    public SkillFacingSnapshot FacingSnapshot { get; }

    /// <summary>
    /// The caster's reference hub, resolved and bound exactly once for this cast. Payloads and the
    /// runtimes they spawn read peer modules from here instead of running their own hierarchy
    /// search, because a character prefab may host a module on the root, a parent, or a child.
    /// Null only when the cast has no character behind it (tests, tooling).
    /// </summary>
    public CharacteContext CasterContext { get; }

    /// <summary>
    /// The character this cast was aimed at, locked when the cast started. Never null - a cast
    /// with no target carries <see cref="SkillTargetHandle.None"/>, so a payload can tell
    /// "nobody supplied a target" (broken authoring, refund) apart from "the target died"
    /// (a gameplay outcome, still costs).
    /// </summary>
    public SkillTargetHandle PrimaryTarget { get; }

    /// <summary>
    /// Convenience read of the locked target while it is still alive. Resolved on every access
    /// and never cached by callers, because the target can be destroyed mid-cast.
    /// </summary>
    public CharacteContext PrimaryTargetContext =>
        PrimaryTarget != null && PrimaryTarget.TryResolveLiveContext(out CharacteContext target)
            ? target
            : null;

    /// <summary>True when a caller locked a target onto this cast.</summary>
    public bool HasPrimaryTarget => SkillTargetHandle.IsAssigned(PrimaryTarget);

    /// <summary>Caster's combat event bus, resolved through <see cref="CasterContext"/>.</summary>
    public CombatEventBus CasterEventBus { get; }

    /// <summary>Caster's status controller, resolved through <see cref="CasterContext"/>.</summary>
    public StatusEffectController CasterStatusEffects { get; }

    /// <summary>
    /// Scratch space shared by every payload in this one cast. Later steps read what earlier
    /// steps produced from here instead of searching the scene.
    /// </summary>
    public SkillCastExecutionState ExecutionState { get; } = new SkillCastExecutionState();

    public Vector3 CastPosition => CastOrigin != null ? CastOrigin.position : Vector3.zero;

    public bool HasUpgrade(string id) => Upgrades != null && Upgrades.HasUpgrade(id);

    public SkillCastContext(
        ISkillUser user,
        SkillDefinition skillDef,
        FinalSkillStats skillStats,
        CharacterAnimBrain animBrain = null,
        int requestId = 0,
        SkillUpgradeStatSnapshot upgrades = null,
        SkillTargetHandle primaryTarget = null,
        ulong combatChainId = 0,
        int combatDepth = 0,
        FollowUpExecutionProvenance followUpProvenance = default,
        SkillFacingSnapshot facingSnapshot = default,
        SkillExecutionKind executionKind = SkillExecutionKind.StandardSkill,
        MeleeType meleeType = MeleeType.Light)
    {
        ExecutionKind = executionKind;
        MeleeType = meleeType;
        User = user;
        PrimaryTarget = primaryTarget ?? SkillTargetHandle.None;
        SkillDef = skillDef;
        Execution = skillDef != null ? skillDef.payload : null;
        SkillStats = skillStats;
        Upgrades = upgrades;
        AnimBrain = animBrain;
        RequestId = requestId;
        CombatChainId = combatChainId;
        CombatDepth = Mathf.Max(0, combatDepth);
        FollowUpProvenance = followUpProvenance;
        FacingSnapshot = facingSnapshot;
        CastOrigin = user != null ? user.CastOrigin : null;
        AimTransform = user != null ? user.AimTransform : null;
        AimDirection = ResolveAimDirection(user);
        if (skillDef != null && skillDef.UsesTargetRush && facingSnapshot.TryResolveDirection(Vector3.zero, out var rushDirection))
            AimDirection = rushDirection;

        if (user is Component component)
        {
            CasterObject = component.gameObject;

            // One resolve for the whole cast: every payload and every runtime it spawns reuses
            // this instead of repeating the self/parent/child search per hit or per frame.
            CasterContext = CharacterContextModuleLookup.ResolveContext(component.gameObject);
            CasterContext?.ResolveReferences();

            CasterRoot = CasterContext != null ? CasterContext.transform : component.transform;
            CasterEventBus = CharacterContextModuleLookup.ResolveCombatEventBus(
                component.gameObject, CasterContext);
            CasterStatusEffects = CharacterContextModuleLookup.ResolveStatusEffects(
                component.gameObject, CasterContext);
        }
    }

    static Vector3 ResolveAimDirection(ISkillUser user)
    {
        if (user == null)
            return Vector3.forward;

        Vector3 dir = user.AimDirection;
        if (dir.sqrMagnitude > 0.0001f)
            return dir.normalized;

        if (user.AimTransform != null && user.AimTransform.forward.sqrMagnitude > 0.0001f)
            return user.AimTransform.forward.normalized;

        if (user.CastOrigin != null && user.CastOrigin.forward.sqrMagnitude > 0.0001f)
            return user.CastOrigin.forward.normalized;

        return Vector3.forward;
    }
}
