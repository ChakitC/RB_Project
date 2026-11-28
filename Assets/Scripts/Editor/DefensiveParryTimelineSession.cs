#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

// A transient draft: VFX saves and animation preview never write these values to the profile.
public sealed class DefensiveParryTimelineSession : ScriptableObject
{
    public SkillDefinition skill;
    public SkillDefensiveParrySettings profile => skill != null ? skill.defensiveParry : null;
    public DefensiveParryMode mode;
    public float timedApproachSeconds;
    public float approachStandOff;
    public CooperativeParrySettings cooperative = new();
    [SerializeField] string savedCooperative;
    public bool parryEnabled;
    [SerializeField] bool savedEnabled;
    [SerializeField] DefensiveParryMode savedMode;
    [SerializeField] float savedDuration;
    [SerializeField] float savedStandOff;
    public float start;
    public float end;
    public List<DefensiveParryWindow> windows = new();
    [SerializeField] string savedWindows;
    public int selectedWindow;
    [System.NonSerialized] public SkillAnimationPhase activePhase = SkillAnimationPhase.Hit;
    public bool MatchesPhase(int index) => skill == null || !skill.UsesTargetRush || windows[index].phase == activePhase;
    public int WindowCount => windows.Count;
    string WindowsSnapshot => string.Join("|", windows.Select(JsonUtility.ToJson));
    [SerializeField] float savedStart;
    [SerializeField] float savedEnd;
    [SerializeField] string sourceSnapshot;

    void OnEnable()
    {
        savedWindows = UpgradeImpactPhaseSnapshot(savedWindows);
        sourceSnapshot = UpgradeImpactPhaseSnapshot(sourceSnapshot);
        // Preserve an unsaved single-window draft across the editor code upgrade.
        if (windows != null && windows.Count > 0) return;
        windows = new List<DefensiveParryWindow> { new DefensiveParryWindow { startNormalized = start, endNormalized = end,
            hitboxSteps = skill != null && skill.ParrySettings != null && skill.ParrySettings.hitboxSteps != null ? (int[])skill.ParrySettings.hitboxSteps.Clone() : new[] { 0 } } };
        savedWindows = WindowsSnapshot;
    }

    // Keep pre-upgrade dirty drafts/conflict baselines intact when the new field defaults to SamePhase.
    internal static string UpgradeImpactPhaseSnapshot(string json)
    {
        if (json == null) return null;
        json = System.Text.RegularExpressions.Regex.Replace(json,
            @"(""phase"":-?[0-9]+),(""startNormalized"")", @"$1,""projectileReleaseId"":"""",$2");
        json = json.Replace("\"useImpactMarker\":true,\"impactNormalized\"", "\"useImpactMarker\":true,\"impactPhase\":0,\"impactNormalized\"")
            .Replace("\"useImpactMarker\":false,\"impactNormalized\"", "\"useImpactMarker\":false,\"impactPhase\":0,\"impactNormalized\"");
        // Old window snapshots ended at onSuccess. Add only the new default fields,
        // retaining dirty draft edits and real external conflicts through a domain reload.
        json = System.Text.RegularExpressions.Regex.Replace(json, "(\\\"onSuccess\\\":-?\\d+)(?=})",
            "$1,\"timingMode\":0,\"approachDuration\":0.25");
        json = System.Text.RegularExpressions.Regex.Replace(json, "(\\\"approachDuration\\\":[^,}]+)(?=})",
            "$1,\"maxCommandDistance\":0.0");
        return System.Text.RegularExpressions.Regex.Replace(json, "(\\\"maxCommandDistance\\\":[^,}]+)(?=})",
            match => match.Value + ",\"customPosition\":" + JsonUtility.ToJson(new ParryPositionSettings()));
    }

    public bool IsEnabled => parryEnabled;
    public bool IsDirty => parryEnabled != savedEnabled || mode != savedMode ||
        JsonUtility.ToJson(cooperative) != savedCooperative ||
        !timedApproachSeconds.Equals(savedDuration) || !approachStandOff.Equals(savedStandOff) ||
        !start.Equals(savedStart) || !end.Equals(savedEnd) || WindowsSnapshot != savedWindows;
    string SourceSnapshot => skill != null && skill.ParrySettings != null ? JsonUtility.ToJson(skill.ParrySettings) : null;
    public bool HasConflict => skill == null || SourceSnapshot != sourceSnapshot;
    public static DefensiveParryTimelineSession Create(SkillDefinition skill)
    {
        var draft = CreateInstance<DefensiveParryTimelineSession>();
        draft.hideFlags = HideFlags.HideAndDontSave;
        draft.skill = skill;
        draft.Reload();
        return draft;
    }

    public void Reload()
    {
        Undo.ClearUndo(this);
        parryEnabled = savedEnabled = profile != null;
        var settings = skill != null ? skill.ParrySettings : null;
        mode = savedMode = settings != null ? settings.mode : DefensiveParryMode.Contact;
        timedApproachSeconds = savedDuration = settings != null ? settings.timedApproachSeconds : .22f;
        approachStandOff = savedStandOff = settings != null ? settings.approachStandOff : 1.6f;
        cooperative = settings?.cooperative?.Copy() ?? new CooperativeParrySettings();
        savedCooperative = JsonUtility.ToJson(cooperative);
        start = savedStart = settings != null ? settings.windowStartNormalized : 0f;
        end = savedEnd = settings != null ? settings.windowEndNormalized : 0.62f;
        windows = settings != null && settings.HasMultipleWindowData
            ? settings.windows.Select(w => w != null ? w.Copy() : new DefensiveParryWindow()).ToList()
            : new List<DefensiveParryWindow> { new DefensiveParryWindow { startNormalized = start, endNormalized = end,
                hitboxSteps = skill != null && skill.ParrySettings != null && skill.ParrySettings.hitboxSteps != null ? (int[])skill.ParrySettings.hitboxSteps.Clone() : new[] { 0 } } };
        start = savedStart = windows[0].startNormalized;
        end = savedEnd = windows[0].endNormalized;
        savedWindows = WindowsSnapshot;
        selectedWindow = Mathf.Clamp(selectedWindow, 0, windows.Count - 1);
        sourceSnapshot = SourceSnapshot;
    }

    public void AddParry()
    {
        if (IsEnabled) return;
        Undo.RecordObject(this, "Add Parry Window");
        parryEnabled = true;
        if (skill != null && skill.UsesTargetRush && windows.Count == 1 && !skill.ParrySettings.HasMultipleWindowData)
        {
            windows[0].phase = activePhase;
            if (activePhase != SkillAnimationPhase.Hit) windows[0].hitboxSteps = System.Array.Empty<int>();
            mode = DefensiveParryMode.TimedApproach;
        }
    }

    public void DisableParry()
    {
        Undo.RecordObject(this, "Disable Parry");
        parryEnabled = false;
    }

    internal void DuplicateReleaseWindow(ProjectileReleaseMarker source, ProjectileReleaseMarker copy)
    {
        if (!IsEnabled || mode != DefensiveParryMode.Projectile) return;
        int index = windows.FindIndex(w => w.projectileReleaseId == source.id);
        if (index < 0) return;
        Undo.RegisterCompleteObjectUndo(this, "Duplicate ProjectileRelease");
        var window = windows[index].Copy();
        window.projectileReleaseId = copy.id;
        float delta = copy.normalizedTime - source.normalizedTime;
        window.startNormalized = Mathf.Clamp01(StartAt(index) + delta);
        window.endNormalized = Mathf.Clamp01(EndAt(index) + delta);
        window.hitboxSteps = System.Array.Empty<int>();
        windows.Add(window);
        selectedWindow = windows.Count - 1;
    }

    internal void ToggleReleaseWindow(ProjectileReleaseMarker marker, bool enable)
    {
        Undo.RegisterCompleteObjectUndo(this, "Edit Projectile Parry Window");
        int index = windows.FindIndex(w => w.projectileReleaseId == marker.id);
        if (!enable)
        {
            if (index < 0) return;
            if (windows.Count > 1) RemoveWindow(index);
            else
            {
                windows[0] = new DefensiveParryWindow();
                start = windows[0].startNormalized;
                end = windows[0].endNormalized;
                parryEnabled = false;
            }
            return;
        }
        if (index >= 0 && parryEnabled) return;
        var window = new DefensiveParryWindow { projectileReleaseId = marker.id,
            startNormalized = Mathf.Max(0f, marker.normalizedTime - .06f),
            endNormalized = Mathf.Min(1f, marker.normalizedTime + .08f),
            onSuccess = DefensiveParryOutcome.ContinueSkill, hitboxSteps = System.Array.Empty<int>() };
        if (!parryEnabled)
        {
            windows.Clear();
            start = window.startNormalized;
            end = window.endNormalized;
        }
        windows.Add(window);
        selectedWindow = windows.Count - 1;
        parryEnabled = true;
        mode = DefensiveParryMode.Projectile;
    }

    public void SetMode(DefensiveParryMode value)
    {
        Undo.RecordObject(this, "Edit Parry Mode");
        mode = value;
        if (mode == DefensiveParryMode.Projectile && windows.Count == 1)
        {
            var window = windows[0];
            window.hitboxSteps = System.Array.Empty<int>();
            window.useImpactMarker = false;
            window.onSuccess = DefensiveParryOutcome.ContinueSkill;
            window.customPosition = new ParryPositionSettings();
        }
    }
    public float StartAt(int index) => index == 0 ? start : windows[index].startNormalized;
    public float EndAt(int index) => index == 0 ? end : windows[index].endNormalized;
    public bool CanSetImpactPhase(int index, SkillAnimationPhase phase) => phase == windows[index].phase ||
        (skill != null && skill.UsesTargetRush && mode == DefensiveParryMode.TimedApproach &&
            ((windows[index].phase == SkillAnimationPhase.Start && phase == SkillAnimationPhase.Loop) ||
             (windows[index].phase == SkillAnimationPhase.Loop && phase == SkillAnimationPhase.Hit)));
    Animancer.ClipTransition Transition(SkillAnimationPhase phase) => phase == SkillAnimationPhase.Start ? skill?.TargetRush.startClip :
        phase == SkillAnimationPhase.Loop ? skill?.TargetRush.loopClip : skill?.skillClip;
    public float ImpactMinimum(int index, SkillAnimationPhase? phase = null)
    {
        var target = phase ?? windows[index].ImpactPhase;
        if (target == windows[index].phase) return EndAt(index);
        float start = Transition(target)?.NormalizedStartTime ?? 0f;
        if (target == SkillAnimationPhase.Hit && skill != null && skill.UsesTargetRush && skill.TargetRush.hitPreBlend &&
            skill.TargetRush.hitPreblendMode == SkillHitPreblendMode.PlayHit && SkillTargetRushSettings.ValidClip(skill.skillClip))
            start = Mathf.Max(float.IsFinite(start) ? start : 0f,
                Mathf.Min(skill.TargetRush.hitBlendLeadTime, skill.TargetRush.travelDuration) * skill.skillClip.Speed / skill.skillClip.Clip.length);
        return (float.IsFinite(start) ? start : 0f) + .002f;
    }
    public float ImpactLimit(int index, SkillAnimationPhase? phase = null)
    {
        var target = phase ?? windows[index].ImpactPhase;
        float end = Transition(target)?.Events?.NormalizedEndTime ?? float.NaN;
        float limit = target == SkillAnimationPhase.Loop || !float.IsFinite(end) ? .999f : Mathf.Min(.999f, end - .001f);
        return target == windows[index].phase && index + 1 < windows.Count && windows[index].phase == windows[index + 1].phase
            ? Mathf.Min(StartAt(index + 1) - .001f, limit) : limit;
    }
    public void SetImpactLocation(int index, SkillAnimationPhase phase, float time)
    {
        if (!CanSetImpactPhase(index, phase)) return;
        Undo.RecordObject(this, "Edit Parry Impact Phase");
        windows[index].impactPhase = phase == windows[index].phase ? DefensiveParryImpactPhase.SamePhase :
            phase == SkillAnimationPhase.Hit ? DefensiveParryImpactPhase.Hit : DefensiveParryImpactPhase.Loop;
        windows[index].useImpactMarker = true;
        windows[index].impactNormalized = Mathf.Clamp(time, ImpactMinimum(index), ImpactLimit(index));
    }
    public void SetImpact(int index, bool enabled, float time)
    {
        Undo.RecordObject(this, "Edit Parry Impact");
        windows[index].useImpactMarker = enabled;
        windows[index].impactNormalized = time;
    }
    public string ImpactValidationError(int index)
    {
        var window = windows[index];
        if (!window.useImpactMarker) return null;
        string prefix = $"Parry Window {index + 1}: ";
        if (mode == DefensiveParryMode.Contact) return prefix + "Impact markers require Timed Approach or Cooperative mode.";
        if (!CanSetImpactPhase(index, window.ImpactPhase)) return prefix + "Choose the same Impact phase, or Rush Timed Approach Start to Loop / Loop to Hit.";
        if (!float.IsFinite(window.impactNormalized)) return prefix + "Impact time must be finite.";
        if (window.impactNormalized < ImpactMinimum(index))
            return prefix + (window.ImpactPhase == window.phase ? "Impact must be at or after Close." :
                "Impact must be after the destination clip start / Play Hit pre-blend time.");
        if (window.impactNormalized > ImpactLimit(index))
        {
            bool nextWindow = window.ImpactPhase == window.phase && index + 1 < windows.Count && windows[index + 1].phase == window.phase;
            return prefix + (nextWindow ? $"Impact must be before Window {index + 2} Open and the clip End." : "Impact must be before the clip End.");
        }
        return null;
    }
    public void SetWindowTiming(int index, DefensiveParryTimingMode timing, float duration)
    {
        Undo.RecordObject(this, "Edit Parry Window Timing");
        windows[index].timingMode = timing;
        windows[index].approachDuration = duration;
    }
    public void SetCommandDistance(int index, float distance)
    {
        Undo.RecordObject(this, "Edit Parry Command Distance");
        windows[index].maxCommandDistance = distance;
    }
    public void SetRange(int index, float from, float to)
    {
        Undo.RecordObject(this, "Edit Parry Window");
        if (index == 0) { start = from; end = to; }
        else { windows[index].startNormalized = from; windows[index].endNormalized = to; }
    }
    public bool CanCoverRushTravel(int index, float close, out string reason)
    {
        reason = null;
        if (!IsEnabled || skill == null || !skill.UsesTargetRush || index < 0 || index >= windows.Count ||
            windows[index].phase != SkillAnimationPhase.Loop || !SkillTargetRushSettings.ValidClip(skill.TargetRush.loopClip) ||
            !float.IsFinite(close) || close <= 0f || close > 1f)
            reason = "Select an enabled Loop Parry window with a valid Travel Duration.";
        else if (HasConflict) reason = "Parry settings changed elsewhere. Revert to reload before editing.";
        else if (windows.Where((w, i) => i != index).Any(w => w.phase == SkillAnimationPhase.Loop))
            reason = "Cover Rush Travel requires a single Loop window; adjust multiple windows individually to preserve their gaps.";
        else if (windows[index].useImpactMarker && windows[index].ImpactPhase == SkillAnimationPhase.Loop &&
            windows[index].impactNormalized < close)
            reason = "Close would pass the Loop Impact. Move Impact later or choose Impact Phase Hit first.";
        else if (float.IsFinite(skill.TargetRush.loopClip.NormalizedStartTime) && skill.TargetRush.loopClip.NormalizedStartTime > 0f)
            reason = "Set the Loop clip start to zero before covering the full travel range.";
        return reason == null;
    }
    public void AddWindow(float time)
    {
        Undo.RecordObject(this, "Add Parry Window");
        int index = 0;
        var added = new DefensiveParryWindow { phase = activePhase };
        while (index < windows.Count && (windows[index].PhaseOrder < added.PhaseOrder ||
            (windows[index].phase == activePhase && StartAt(index) < time))) index++;
        windows[0].startNormalized = start; windows[0].endNormalized = end;
        int nextStep = windows.SelectMany(w => w.hitboxSteps ?? System.Array.Empty<int>()).DefaultIfEmpty(-1).Max() + 1;
        float limit = index < windows.Count && windows[index].phase == activePhase ? StartAt(index) - .001f : 1f;
        added.startNormalized = time; added.endNormalized = Mathf.Max(time, Mathf.Min(time + .1f, limit));
        added.hitboxSteps = activePhase == SkillAnimationPhase.Hit ? new[] { nextStep } : System.Array.Empty<int>();
        windows.Insert(index, added);
        start = windows[0].startNormalized; end = windows[0].endNormalized; selectedWindow = index;
    }
    public void RemoveWindow(int index)
    {
        if (windows.Count <= 1) return;
        Undo.RecordObject(this, "Remove Parry Window");
        windows[0].startNormalized = start; windows[0].endNormalized = end;
        windows.RemoveAt(index);
        start = windows[0].startNormalized; end = windows[0].endNormalized;
        selectedWindow = Mathf.Clamp(index, 0, windows.Count - 1);
    }
    public bool Contains(float time) => Enumerable.Range(0, windows.Count).Any(i => MatchesPhase(i) && time >= StartAt(i) && time <= EndAt(i));

    public string ValidationError
    {
        get
        {
            if (!IsEnabled) return null;
            if (!System.Enum.IsDefined(typeof(DefensiveParryMode), mode)) return "Choose a valid Parry Mode.";
            if (mode == DefensiveParryMode.Projectile && (skill == null || skill.UsesTargetRush ||
                !skill.TryFindPayload(out ProjectileSkillPayloadDef _) || windows == null || windows.Count == 0 ||
                (windows.Count > 1 && (windows.Any(w => string.IsNullOrEmpty(w.projectileReleaseId)) ||
                 windows.Select(w => w.projectileReleaseId).Distinct().Count() != windows.Count))))
                return "Projectile Parry needs a projectile payload and one main window per release.";
            if (mode == DefensiveParryMode.Projectile && windows.Any(w => w.useImpactMarker || w.customPosition?.enabled == true))
                return "Projectile impact comes from contact. Disable impact markers and custom positioning.";
            if ((mode == DefensiveParryMode.TimedApproach || mode == DefensiveParryMode.Cooperative) && (!(timedApproachSeconds > 0f) || float.IsInfinity(timedApproachSeconds) ||
                !(approachStandOff > 0f) || float.IsInfinity(approachStandOff)))
                return "Timed Approach needs a finite duration and stand-off distance greater than zero.";
            if (windows == null || windows.Count == 0) return "Parry needs at least one window.";
            if (skill != null && skill.UsesTargetRush && mode == DefensiveParryMode.Cooperative)
                return "Rush supports Contact and Timed Approach Parry. Cooperative needs a released damage snapshot.";
            if (mode == DefensiveParryMode.Cooperative && (cooperative == null || !cooperative.IsValid))
                return "Cooperative Parry needs valid meter/time/scale, a finite non-negative struggle fade, and a non-Legacy struggle clip with positive length (or None).";
            if (mode == DefensiveParryMode.Cooperative && windows.Any(w => w.onSuccess != DefensiveParryOutcome.InterruptSkill))
                return "Cooperative Parry ends the entire request. Continue Skill is not supported.";
            var steps = new HashSet<int>();
            for (int i = 0; i < windows.Count; i++)
            {
                var window = windows[i].Copy(); window.startNormalized = StartAt(i); window.endNormalized = EndAt(i);
                if (!window.CommandDistanceIsValid)
                    return "Max Parry Distance must be finite and non-negative. Zero means unlimited.";
                if (window.customPosition != null && !window.customPosition.IsValid)
                    return "Custom Parry Position needs finite coordinates/yaw and a positive slide duration.";
                if (!window.TimingIsValid)
                    return "Choose Inherit or Custom timing. Custom Approach Duration must be finite and greater than zero.";
                string impactError = ImpactValidationError(i);
                if (impactError != null) return impactError;
                if (window.DefersImpactToHit && window.onSuccess == DefensiveParryOutcome.ContinueSkill && window.hitboxSteps.Length == 0)
                    return "Loop to Hit with Continue Skill needs Hitbox Steps to suppress the parried strike.";
                var transition = window.phase == SkillAnimationPhase.Hit ? skill?.skillClip :
                    window.phase == SkillAnimationPhase.Start ? skill?.TargetRush.startClip : skill?.TargetRush.loopClip;
                float clipEnd = transition?.Events?.NormalizedEndTime ?? float.NaN;
                if (window.phase != SkillAnimationPhase.Hit && (skill == null || !skill.UsesTargetRush))
                    return "Start/Loop Parry windows require Target Rush.";
                if (skill != null && skill.UsesTargetRush)
                {
                    if (transition == null) return "Parry needs a valid animation in its owning phase.";
                    float from = float.IsFinite(transition.NormalizedStartTime) ? transition.NormalizedStartTime : 0f;
                    float to = window.phase == SkillAnimationPhase.Loop || !float.IsFinite(clipEnd) ? 1f : clipEnd;
                    if (StartAt(i) < from || EndAt(i) > to) return "Parry Open/Close must stay inside the owning phase's animation range.";
                }
                if (window.useImpactMarker && window.ImpactPhase == window.phase && window.phase != SkillAnimationPhase.Loop && !float.IsNaN(clipEnd) && window.impactNormalized >= clipEnd)
                    return "Parry Impact must be before the animation's authored End event.";
                if (!window.IsValidForHitbox(mode != DefensiveParryMode.Projectile)) return "Parry windows need valid 0 <= Start <= End <= 1 and non-negative Hitbox Steps.";
                if (mode != DefensiveParryMode.Projectile && i > 0 && (window.PhaseOrder < windows[i - 1].PhaseOrder ||
                    (window.phase == windows[i - 1].phase && StartAt(i) <= EndAt(i - 1)))) return "Parry windows must be ordered with a gap between them.";
                foreach (int step in window.hitboxSteps.Distinct())
                    if (!steps.Add(step)) return "Each Hitbox Step must belong to only one Parry window.";
            }
            return null;
        }
    }

    public bool ValidateSave(out string error)
    {
        error = null;
        if (!IsDirty) return true;
        if (HasConflict) error = "Skill Parry settings changed elsewhere. Revert to reload before saving.";
        else if (ValidationError != null) error = ValidationError;
        else if (!AssetDatabase.IsMainAsset(skill)) error = "Save the Skill as its own asset before adding Parry.";
        return error == null;
    }

    public bool Save(out string error)
    {
        if (!ValidateSave(out error)) return false;
        if (!IsDirty) return true;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Save Skill Parry Window");
        Undo.RecordObject(skill, "Save Parry Settings");
        ApplyTo(skill);
        EditorUtility.SetDirty(skill);
        AssetDatabase.SaveAssetIfDirty(skill);
        Undo.CollapseUndoOperations(group);
        Reload();
        return true;
    }
    internal void ApplyTo(SkillDefinition destination)
    {
        var target = destination.ParrySettings != null ? destination.ParrySettings.Copy() : new SkillDefensiveParrySettings();
        target.enabled = parryEnabled;
        target.mode = mode;
        target.timedApproachSeconds = timedApproachSeconds;
        target.approachStandOff = approachStandOff;
        target.cooperative = cooperative?.Copy() ?? new CooperativeParrySettings();
        target.windowStartNormalized = start;
        target.windowEndNormalized = end;
        if (mode == DefensiveParryMode.Projectile || destination.UsesTargetRush || windows.Count > 1 || target.HasMultipleWindowData || windows[0].useImpactMarker ||
            (windows[0].customPosition != null && JsonUtility.ToJson(windows[0].customPosition) != JsonUtility.ToJson(new ParryPositionSettings())) ||
            windows[0].maxCommandDistance > 0f || windows[0].UsesCustomTiming || windows[0].onSuccess != DefensiveParryOutcome.InterruptSkill)
        {
            target.windows = windows.Select(w => w.Copy()).ToArray();
            target.windows[0].startNormalized = start; target.windows[0].endNormalized = end;
        }
        target.hitboxSteps = (int[])windows[0].hitboxSteps.Clone();
        if (!parryEnabled && mode == DefensiveParryMode.Projectile)
            target.windows = System.Array.Empty<DefensiveParryWindow>();
        destination.defensiveParry = target;
    }

}
#endif
