using System;
using System.Collections.Generic;

public partial class SkillDefinition
{
    /// <summary>Runtime rules are always checked. Authoring also checks IDs, warnings and, in Editor, ownership.</summary>
    public void CollectValidationIssues(List<SkillValidationIssue> issues,
        SkillExecutionKind kind = SkillExecutionKind.StandardSkill, bool includeAuthoring = false)
    {
        if (issues != null)
            CollectDefinitionIssues(issues, kind, includeAuthoring, string.Empty, null);
    }

    private void CollectDefinitionIssues(List<SkillValidationIssue> issues, SkillExecutionKind kind,
        bool includeAuthoring, string location, string stepId)
    {
        void Add(string code, string message, SkillValidationSeverity severity = SkillValidationSeverity.Error) =>
            issues.Add(new SkillValidationIssue(code, severity, this, location, stepId, message));

        if (includeAuthoring && !HasSkillId())
            Add("skill.id", "Skill ID is required.");

        if (defensiveParry?.mode == DefensiveParryMode.Projectile &&
            (UsesTargetRush || !HasProjectilePayload || !defensiveParry.IsConfigured))
            Add("parry.projectile", "Projectile Parry needs a projectile payload and valid main-clip windows.");

        if (ProjectileReleaseValidationError(kind) is string releaseError) Add("projectile.release", releaseError);

        var messages = new List<string>();
        if (UsesAerial)
        {
            aerial.CollectValidationIssues(this, messages);
            if (kind != SkillExecutionKind.StandardSkill) messages.Add("Aerial skills require Standard Skill execution.");
            foreach (string message in messages) Add("animation.aerial", message);
            messages.Clear();
        }
        if (UsesTargetRush)
        {
            targetRush.CollectValidationIssues(messages);
            targetRush.CollectHitPreblendIssues(this, messages);
            targetRush.CollectHitboxTimingIssues(this, messages);
            if (!SkillTargetRushSettings.ValidClip(skillClip)) messages.Add("Target Rush needs a valid Hit clip in Skill Clip.");
            if (IsCombo || kind != SkillExecutionKind.StandardSkill || IsCutsceneSkill || ParryablePreCast)
                messages.Add("Target Rush supports ordinary Single skills only, without Cutscene or legacy Pre-Cast Interruption.");
            if (defensiveParry != null)
            {
                if (!defensiveParry.IsConfigured) messages.Add("Target Rush needs valid Parry windows.");
                if (defensiveParry.UsesCooperative) messages.Add("Target Rush supports Contact and Timed Approach Parry; Cooperative requires a released damage snapshot.");
                if (defensiveParry.windupSeconds > 0f) messages.Add("Use the Rush Start timeline for preparation instead of Parry Windup Seconds.");
                if (defensiveParry.HasMultipleWindowData)
                    foreach (var window in defensiveParry.windows)
                    {
                        if (window == null) continue;
                        var clip = window.phase == SkillAnimationPhase.Start ? targetRush.startClip :
                            window.phase == SkillAnimationPhase.Loop ? targetRush.loopClip : skillClip;
                        if (!SkillTargetRushSettings.ValidClip(clip)) continue;
                        float start = float.IsFinite(clip.NormalizedStartTime) ? clip.NormalizedStartTime : 0f;
                        float end = clip.Events.NormalizedEndTime;
                        if (!float.IsFinite(end) || window.phase == SkillAnimationPhase.Loop) end = 1f;
                        var impactClip = window.DefersImpactToLoop ? targetRush.loopClip : window.DefersImpactToHit ? skillClip : clip;
                        if (!SkillTargetRushSettings.ValidClip(impactClip)) continue;
                        float impactStart = float.IsFinite(impactClip.NormalizedStartTime) ? impactClip.NormalizedStartTime : 0f;
                        if (window.DefersImpactToHit && targetRush.hitPreBlend && targetRush.hitPreblendMode == SkillHitPreblendMode.PlayHit)
                            impactStart = UnityEngine.Mathf.Max(impactStart, UnityEngine.Mathf.Min(targetRush.hitBlendLeadTime, targetRush.travelDuration) * skillClip.Speed / skillClip.Clip.length);
                        float impactEnd = impactClip.Events.NormalizedEndTime;
                        if (!float.IsFinite(impactEnd) || window.ImpactPhase == SkillAnimationPhase.Loop) impactEnd = 1f;
                        if (window.startNormalized < start || window.endNormalized > end ||
                            (window.useImpactMarker && (window.impactNormalized < impactStart || window.impactNormalized >= impactEnd ||
                                (window.HasCrossPhaseImpact && window.impactNormalized <= impactStart + .001f))))
                            messages.Add("Parry markers must stay inside their owning Rush phase's animation range.");
                    }
            }
            foreach (string message in messages) Add("animation.target-rush", message);
            messages.Clear();
        }
        else if (defensiveParry != null && defensiveParry.HasMultipleWindowData &&
            Array.Exists(defensiveParry.windows, window => window != null && window.phase != SkillAnimationPhase.Hit))
            Add("parry.phase", "Start/Loop Parry windows require Target Rush.");
        skillAudio?.CollectValidationIssues(messages);
        foreach (string message in messages) Add("animation.audio", message);
        messages.Clear();
        if (TryGetCombo(out var steps))
        {
            if (payload != null)
                Add("combo.root-payload", "Combo execution belongs to its steps; remove the root payload.");
            if (steps.Count == 0)
                Add("combo.empty", "Combo has no steps.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                string childLocation = $"Step {i + 1} ({step.EntryId})";
                void StepError(string code, string message) => issues.Add(new SkillValidationIssue(
                    code, SkillValidationSeverity.Error, this, childLocation, step.EntryId, message));
                if (string.IsNullOrWhiteSpace(step.EntryId) || !ids.Add(step.EntryId))
                    StepError("combo.step-id", "Step has a missing or duplicate ID.");
                if (!float.IsFinite(step.chainWindowN.x) || !float.IsFinite(step.chainWindowN.y) ||
                    step.chainWindowN.x < 0f || step.chainWindowN.y > 1f || step.chainWindowN.x > step.chainWindowN.y)
                    StepError("combo.window", "Step has an invalid Chain Window.");
                for (int kindIndex = 0; kindIndex < 2; kindIndex++)
                {
                    bool iFrame = kindIndex == 1;
                    for (int w = 0; w < step.ActionWindowCount(iFrame); w++)
                    {
                        var range = step.GetActionWindow(iFrame, w);
                        if (!float.IsFinite(range.x) || !float.IsFinite(range.y) || range.x < 0f || range.y > 1f || range.x > range.y)
                            StepError(iFrame ? "combo.iframe-window" : "combo.dash-window",
                                $"Step has an invalid {(iFrame ? "I-frame" : "Dash")} Window {w + 1}.");
                    }
                }
                var child = step.executionSkill;
                if (step.playerParryWindowsN != null)
                    foreach (var range in step.playerParryWindowsN)
                        if (!float.IsFinite(range.x) || !float.IsFinite(range.y) || range.x < 0 || range.y > 1 || range.y < range.x)
                            StepError("combo.player-parry-window", "Step has an invalid Player Parry Window.");
                if (child == null || child.IsCombo)
                {
                    StepError("combo.execution", "Step needs a non-combo Skill with animation and payload.");
                    continue; // No recursion through invalid nested/cyclic combos.
                }
                child.CollectDefinitionIssues(issues, IsComboGraph && step.graphKind == ComboNodeKind.Skill
                    ? SkillExecutionKind.StandardSkill : SkillExecutionKind.BasicMelee, includeAuthoring, childLocation, step.EntryId);
            }
        }
        else
        {
            if (kind == SkillExecutionKind.BasicMelee && (skillClip == null || !skillClip.IsValid))
                Add("execution.animation", "Basic Melee needs a Skill with animation and payload.");
            if (!TryGetExecution(out var execution))
                Add("execution.payload", payload == null ? "Execution payload is required." :
                    payload is CompositeSkillPayloadDef ? "Add at least one Composite payload step." :
                    "Convert the legacy execution to Composite in the Skill Inspector.");
            else
            {
                CollectPayloadIssues(execution, issues, location, stepId);
                CollectTimelineValidationIssues(kind, messages);
                foreach (string message in messages) Add("execution.timeline", message);
            }
            messages.Clear();
            CollectSkillVfxValidationIssues(messages);
            foreach (string message in messages) Add("execution.vfx", message);
        }

        if (!includeAuthoring)
            return;
        messages.Clear();
        if (!IsCombo) CollectAuthoringWarnings(messages);
        foreach (string message in messages) Add("skill.authoring", message, SkillValidationSeverity.Warning);
#if UNITY_EDITOR
        CollectOwnershipIssues(issues, location, stepId);
#endif
    }

    private void CollectPayloadIssues(SkillPayloadDef execution, List<SkillValidationIssue> issues,
        string location, string comboStepId)
    {
        var messages = new List<string>();
        void AddPayload(SkillPayloadDef source, string payloadLocation, string gate)
        {
            messages.Clear();
            source.CollectValidationIssues(messages);
            foreach (string message in messages)
                issues.Add(new SkillValidationIssue("execution.payload", SkillValidationSeverity.Error,
                    this, payloadLocation, comboStepId, message, source, gate));
        }
        if (execution is not CompositeSkillPayloadDef composite)
        {
            AddPayload(execution, location, null);
            return;
        }
        composite.CollectStructureValidationIssues(messages);
        foreach (string message in messages)
            issues.Add(new SkillValidationIssue("execution.structure", SkillValidationSeverity.Error,
                this, location, comboStepId, message, composite));
        var visited = new HashSet<SkillPayloadDef>();
        for (int i = 0; i < composite.Steps.Count; i++)
        {
            if (composite.Steps[i] is not PayloadStep step || step.Payload == null ||
                step.Payload is CompositeSkillPayloadDef || !visited.Add(step.Payload)) continue;
            string childLocation = string.IsNullOrEmpty(location)
                ? $"Payload step {i + 1}" : $"{location} / Payload step {i + 1}";
            AddPayload(step.Payload, childLocation, step.RequiredUpgradeId);
        }
    }

    public string ProjectileReleaseValidationError(SkillExecutionKind kind = SkillExecutionKind.StandardSkill)
    {
        if (HasProjectileReleases)
        {
            if (!SupportsProjectileReleases || kind != SkillExecutionKind.StandardSkill)
                return "ProjectileRelease needs a StandardSkill main clip and projectile payload.";
            var ids = new HashSet<string>();
            float start = skillClip?.NormalizedStartTime ?? float.NaN;
            float end = skillClip?.Events?.NormalizedEndTime ?? float.NaN;
            foreach (var marker in projectileReleases)
            {
                if (marker == null || string.IsNullOrWhiteSpace(marker.id) || !ids.Add(marker.id) ||
                    !float.IsFinite(marker.normalizedTime) || marker.normalizedTime < (float.IsFinite(start) ? start : 0f) ||
                    marker.normalizedTime >= (float.IsFinite(end) ? Math.Min(1f, end) : 1f))
                    return "Each release needs a unique ID and a time inside the playable clip.";
                if (marker.overrideLaunchOffset && (!float.IsFinite(marker.launchOffset.x) ||
                    !float.IsFinite(marker.launchOffset.y) || !float.IsFinite(marker.launchOffset.z)))
                    return "The release Launch Offset must be finite.";
                if (marker.shotPattern && marker.shotPattern.shots.Count == 0)
                    return "The release Shot Pattern needs at least one shot.";
                if (marker.projectileConfig && marker.projectileConfig.motion && marker.projectileConfig.motion.phases.Count == 0)
                    return $"Release {marker.id}: Projectile Motion needs at least one flight phase.";
                if (marker.projectileConfig && marker.projectileConfig.ConflictingMovement() is ProjectileModule conflict)
                    return $"Release {marker.id}: {conflict.name} conflicts with Projectile Motion.";
            }
            if (defensiveParry?.mode == DefensiveParryMode.Projectile && defensiveParry.windows != null)
                foreach (var window in defensiveParry.windows)
                    if (window == null || !ids.Contains(window.projectileReleaseId))
                        return "Assign each Projectile Parry window to an existing release.";
        }
        else if (defensiveParry?.mode == DefensiveParryMode.Projectile && defensiveParry.windows?.Length != 1)
            return "Cast Point supports one Projectile Parry window.";

        return null;
    }

    public bool ValidateExecution(SkillExecutionKind kind, out string reason)
    {
        if (!TryGetExecution(out _))
        {
            reason = IsCombo ? "A Combo must execute through its steps." : "Execution payload is required.";
            return false;
        }
        var issues = new List<SkillValidationIssue>();
        CollectValidationIssues(issues, kind);
        return TryGetValidationError(issues, out reason);
    }

    private static bool TryGetValidationError(List<SkillValidationIssue> issues, out string reason)
    {
        var errors = new List<string>();
        foreach (var issue in issues)
            if (issue.Severity == SkillValidationSeverity.Error)
                errors.Add(issue.ToString());
        reason = errors.Count == 0 ? null : string.Join("; ", errors);
        return errors.Count == 0;
    }

    private string GetValidationSummary(SkillValidationSeverity severity)
    {
        var issues = new List<SkillValidationIssue>();
        CollectValidationIssues(issues, ValidationExecutionKind, includeAuthoring: true);
        var messages = new List<string>();
        foreach (var issue in issues)
            if (issue.Severity == severity) messages.Add(issue.ToString());
        return string.Join("\n", messages);
    }

#if UNITY_EDITOR
    private void CollectOwnershipIssues(List<SkillValidationIssue> issues, string location, string stepId)
    {
        string path = UnityEditor.AssetDatabase.GetAssetPath(this);
        // In-memory definitions have no asset ownership yet (runtime-created skills and test rigs).
        if (string.IsNullOrEmpty(path)) return;
        void Add(string message) => issues.Add(new SkillValidationIssue("asset.ownership",
            SkillValidationSeverity.Error, this, location, stepId, message));
        var reachable = new HashSet<SkillPayloadDef>();
        CollectReferencedPayloads(IsCombo ? null : payload, reachable);
        foreach (var referenced in reachable)
            if (!UnityEditor.AssetDatabase.IsSubAsset(referenced) ||
                !string.Equals(path, UnityEditor.AssetDatabase.GetAssetPath(referenced), StringComparison.OrdinalIgnoreCase))
                Add($"Referenced payload '{referenced.name}' is not embedded in the same asset as this skill.");
        foreach (var asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is SkillPayloadDef embedded && !reachable.Contains(embedded))
                Add($"Embedded payload '{embedded.name}' is not referenced by the root payload or any composite step.");
    }
#endif
}
