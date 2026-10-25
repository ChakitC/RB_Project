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
    public int WindowCount => windows.Count;
    string WindowsSnapshot => string.Join("|", windows.Select(JsonUtility.ToJson));
    [SerializeField] float savedStart;
    [SerializeField] float savedEnd;
    [SerializeField] string sourceSnapshot;

    void OnEnable()
    {
        // Preserve an unsaved single-window draft across the editor code upgrade.
        if (windows != null && windows.Count > 0) return;
        windows = new List<DefensiveParryWindow> { new DefensiveParryWindow { startNormalized = start, endNormalized = end,
            hitboxSteps = skill != null && skill.ParrySettings != null && skill.ParrySettings.hitboxSteps != null ? (int[])skill.ParrySettings.hitboxSteps.Clone() : new[] { 0 } } };
        savedWindows = WindowsSnapshot;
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
    }

    public void DisableParry()
    {
        Undo.RecordObject(this, "Disable Parry");
        parryEnabled = false;
    }

    public void SetMode(DefensiveParryMode value)
    {
        Undo.RecordObject(this, "Edit Parry Mode");
        mode = value;
    }
    public float StartAt(int index) => index == 0 ? start : windows[index].startNormalized;
    public float EndAt(int index) => index == 0 ? end : windows[index].endNormalized;
    public float ImpactLimit(int index) => index + 1 < windows.Count ? StartAt(index + 1) - .001f : .999f;
    public void SetImpact(int index, bool enabled, float time)
    {
        Undo.RecordObject(this, "Edit Parry Impact");
        windows[index].useImpactMarker = enabled;
        windows[index].impactNormalized = time;
    }
    public void SetRange(int index, float from, float to)
    {
        Undo.RecordObject(this, "Edit Parry Window");
        if (index == 0) { start = from; end = to; }
        else { windows[index].startNormalized = from; windows[index].endNormalized = to; }
    }
    public void AddWindow(float time)
    {
        Undo.RecordObject(this, "Add Parry Window");
        int index = 0;
        while (index < windows.Count && StartAt(index) < time) index++;
        windows[0].startNormalized = start; windows[0].endNormalized = end;
        int nextStep = windows.SelectMany(w => w.hitboxSteps ?? System.Array.Empty<int>()).DefaultIfEmpty(-1).Max() + 1;
        float limit = index < windows.Count ? StartAt(index) - .001f : 1f;
        windows.Insert(index, new DefensiveParryWindow { startNormalized = time,
            endNormalized = Mathf.Max(time, Mathf.Min(time + .1f, limit)), hitboxSteps = new[] { nextStep } });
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
    public bool Contains(float time) => Enumerable.Range(0, windows.Count).Any(i => time >= StartAt(i) && time <= EndAt(i));

    public string ValidationError
    {
        get
        {
            if (!IsEnabled) return null;
            if (!System.Enum.IsDefined(typeof(DefensiveParryMode), mode)) return "Choose a valid Parry Mode.";
            if (mode != DefensiveParryMode.Contact && (!(timedApproachSeconds > 0f) || float.IsInfinity(timedApproachSeconds) ||
                !(approachStandOff > 0f) || float.IsInfinity(approachStandOff)))
                return "Timed Approach needs a finite duration and stand-off distance greater than zero.";
            if (windows == null || windows.Count == 0) return "Parry needs at least one window.";
            if (mode == DefensiveParryMode.Cooperative && (cooperative == null || !cooperative.IsValid))
                return "Cooperative Parry needs valid meter/time/scale, a finite non-negative struggle fade, and a non-Legacy struggle clip with positive length (or None).";
            if (mode == DefensiveParryMode.Cooperative && windows.Any(w => w.onSuccess != DefensiveParryOutcome.InterruptSkill))
                return "Cooperative Parry ends the entire request. Continue Skill is not supported.";
            var steps = new HashSet<int>();
            for (int i = 0; i < windows.Count; i++)
            {
                var window = windows[i].Copy(); window.startNormalized = StartAt(i); window.endNormalized = EndAt(i);
                if (window.useImpactMarker && (mode == DefensiveParryMode.Contact ||
                    !(window.impactNormalized >= EndAt(i) && window.impactNormalized < 1f) ||
                    (i + 1 < windows.Count && window.impactNormalized >= StartAt(i + 1))))
                    return "Parry Impact needs Timed Approach or Cooperative, Close <= Impact < clip end, and Impact before the next window.";
                float clipEnd = skill?.skillClip?.Events?.NormalizedEndTime ?? float.NaN;
                if (window.useImpactMarker && !float.IsNaN(clipEnd) && window.impactNormalized >= clipEnd)
                    return "Parry Impact must be before the animation's authored End event.";
                if (!window.IsValid) return "Parry windows need valid 0 <= Start <= End <= 1 and non-negative Hitbox Steps.";
                if (i > 0 && StartAt(i) <= EndAt(i - 1)) return "Parry windows must be ordered with a gap between them.";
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
        if (windows.Count > 1 || target.HasMultipleWindowData || windows[0].useImpactMarker || windows[0].onSuccess != DefensiveParryOutcome.InterruptSkill)
        {
            target.windows = windows.Select(w => w.Copy()).ToArray();
            target.windows[0].startNormalized = start; target.windows[0].endNormalized = end;
        }
        target.hitboxSteps = (int[])windows[0].hitboxSteps.Clone();
        destination.defensiveParry = target;
    }

}
#endif
