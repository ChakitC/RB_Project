using System.Collections.Generic;
using UnityEngine;

public sealed class OpenSpecialShootPointsSkillPayloadDef : SkillPayloadDef
{
    [SerializeField, Min(0), Tooltip("Zero uses the enemy profile's default count.")] int pointCount;
    [SerializeField] bool useSelectedAnchors;
    [SerializeField] List<string> selectedAnchorIds = new();
    [SerializeField, Min(0f), Tooltip("Seconds after telegraph. Zero uses the enemy profile.")] float activeDuration;
    [SerializeField, Tooltip("Applied to the caster when the accepted round times out.")] StatusEffectDef timeoutStatus;

    public int PointCount => pointCount;
    public bool UseSelectedAnchors => useSelectedAnchors;
    public IReadOnlyList<string> SelectedAnchorIds => selectedAnchorIds;
    public float ActiveDuration => activeDuration;
    public StatusEffectDef TimeoutStatus => timeoutStatus;
    public override bool RequiresSkillTimelineEvents => true;
    public override bool RequiresTimelineEventAfterCastPoint(CombatTimelineEventName marker) =>
        marker == CombatTimelineEventName.OpenSpecialShootPoints;
    public override void CollectTimelineEventNames(List<CombatTimelineEventName> names) =>
        CombatTimelineEventNames.AddUnique(names, CombatTimelineEventName.OpenSpecialShootPoints);

    public override void CollectValidationIssues(List<string> issues)
    {
        if (timeoutStatus == null) issues?.Add("Open Special Shoot Points requires a timeout status.");
        if (pointCount < 0 || activeDuration < 0f || !float.IsFinite(activeDuration))
            issues?.Add("Point Count and Active Duration must be finite and non-negative.");
        if (SelectionIssue(null, null) is string issue) issues?.Add(issue);
    }

    // The editor and the cast validate the same IDs against the current model, including after rebuilds.
    public string SelectionIssue(IReadOnlyList<SpecialShootPointAnchor> anchors, SpecialShootPointProfileSO profile,
        List<int> resolved = null)
    {
        resolved?.Clear();
        if (!useSelectedAnchors) return null;
        int count = pointCount > 0 ? pointCount : (profile != null ? Mathf.Max(1, profile.defaultPointCount) : 1);
        if (profile != null && count > Mathf.Max(1, profile.maxPointCount))
            return $"Point Count {count} exceeds this profile's maximum of {profile.maxPointCount}.";
        if (selectedAnchorIds.Count < count)
            return $"Select {count - selectedAnchorIds.Count} more anchor(s) for Point Count {count}.";
        for (int i = 0; i < selectedAnchorIds.Count; i++)
        {
            string id = selectedAnchorIds[i];
            if (string.IsNullOrWhiteSpace(id) || selectedAnchorIds.IndexOf(id) != i)
                return "Selected Anchors must have distinct, non-empty IDs.";
            if (anchors == null) continue;
            int index = -1;
            for (int j = 0; j < anchors.Count; j++)
            {
                if (anchors[j]?.Id != id) continue;
                if (index >= 0) return $"Anchor ID '{id}' is ambiguous on this model.";
                index = j;
            }
            if (index < 0 || !anchors[index].IsUsable) return $"Anchor '{id}' is missing or disabled on this model.";
            resolved?.Add(index);
        }
        return null;
    }

    public override SkillExecutionResult ExecuteWithResult(SkillCastContext cast)
    {
        if (timeoutStatus == null)
            return SkillExecutionResult.Failed(SkillExecutionFailureReason.MissingAuthoringData, "Missing timeout status.");
        if (cast?.CasterContext is EnemyContext enemy && enemy.SpecialShootPoints != null &&
            enemy.SpecialShootPoints.ArmSkillRound(cast, this)) return SkillExecutionResult.Succeeded;
        return SkillExecutionResult.Failed(SkillExecutionFailureReason.MissingRuntimeContext,
            "The enemy needs an active Special Shoot Point controller, animation request and status controller.");
    }
}
