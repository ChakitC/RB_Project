#if UNITY_EDITOR
using System.Collections.Generic;
using Animancer;
using UnityEditor;
using UnityEngine;

public sealed class SkillComboVfxTimelineSource : IAnimationVfxTimelineSource, IPlayerParryTimelineSource
{
    public const string ApproachLabel = "Melee Approach";
    readonly SkillDefinition owner;
    readonly string entryId;
    readonly List<AnimationVfxTimelineLane> lanes = new();
    readonly SkillVfxTimelineSource source;
    SkillComboStep step;
    int index;
    string ownerSnapshot;
    bool chainWindowChanged;
    bool writeRejected;
    public SkillComboVfxTimelineSource(SkillDefinition owner, string entryId)
    {
        this.owner = owner; this.entryId = entryId;
        ownerSnapshot = owner != null ? EditorJsonUtility.ToJson(owner) : null;
        if (owner != null && owner.TryGetComboStep(entryId, out step, out index) &&
            step.executionSkill != null && !step.executionSkill.IsCombo)
        {
            source = new SkillVfxTimelineSource(step.executionSkill);
            foreach (var lane in source.Lanes)
                if (lane.Kind != AnimationVfxTimelineLaneKind.Point && lane.Label != "Pre-Cast") lanes.Add(lane);
            lanes.Add(new AnimationVfxTimelineLane("Chain Window", AnimationVfxTimelineLaneKind.Range));
            lanes.Add(new AnimationVfxTimelineLane(ApproachLabel, AnimationVfxTimelineLaneKind.Range,
                rangeValue: () => step.approachWindowN,
                setRangeValue: window => SetApproach(window, ApproachMaxDistance, ApproachStopDistance)));
            AddActionWindowLanes(false);
            AddActionWindowLanes(true);
            lanes.Add(new AnimationVfxTimelineLane("Player Parry Window", AnimationVfxTimelineLaneKind.Range,
                rangeCount: () => owner.TryGetComboStep(entryId, out var current, out _) ? Mathf.Max(1, current.playerParryWindowsN?.Length ?? 0) : 1,
                indexedRangeValue: i => owner.TryGetComboStep(entryId, out var current, out _) && current.playerParryWindowsN != null && i < current.playerParryWindowsN.Length
                    ? current.playerParryWindowsN[i] : Vector2.zero,
                setIndexedRangeValue: (i, value) => EditActionWindows("Move Player Parry Window", () => owner.EditComboPlayerParryWindow(entryId, i, value)),
                addRange: value => EditActionWindows("Add Player Parry Window", () => owner.EditComboPlayerParryWindow(entryId, 0, value, add: true)),
                removeIndexedRange: i => EditActionWindows("Delete Player Parry Window", () => owner.EditComboPlayerParryWindow(entryId, i, Vector2.zero, remove: true))));
        }
        else index = -1;
    }
    public ScriptableObject SourceAsset => source?.SourceAsset;
    public float ApproachMaxDistance => step.approachMaxDistance;
    public float ApproachStopDistance => step.approachStopDistance;
    public void SetApproach(Vector2 window, float maxDistance, float stopDistance) =>
        EditActionWindows("Edit Melee Approach", () => owner.SetComboApproach(entryId, window, maxDistance, stopDistance));
    public bool PlayerParryEnabled => owner != null && owner.TryGetComboStep(entryId, out var current, out _) && current.playerParryEnabled;
    public void SetPlayerParryEnabled(bool enabled) => EditActionWindows("Toggle Player Parry Window", () => owner.SetComboPlayerParryEnabled(entryId, enabled));
    public string EntryId => entryId;
    public string DisplayName => $"{owner?.SkillDefinitionDisplayName} / Step {index + 1}: {Transition?.Clip?.name}";
    public ClipTransition Transition => source?.Transition;
    public int MarkerCount => source?.MarkerCount ?? 0;
    public IReadOnlyList<AnimationVfxTimelineLane> Lanes => lanes;
    public float PointValue => 0f;
    public Vector2 RangeValue => step.chainWindowN;
    public int CueCount => source?.CueCount ?? 0;
    public IAnimationVfxCue GetCue(int i) => source?.GetCue(i);
    public void SetPointValue(float value) { }
    public void SetRangeValue(Vector2 value) =>
        EditActionWindows("Move Combo Chain Window", () => owner.SetComboChainWindow(entryId, value));
    public void ReplaceCues(IReadOnlyList<AnimationVfxCue> cues) => source?.ReplaceCues(cues);
    void AddActionWindowLanes(bool iFrame)
    {
        string label = iFrame ? "I-frame Window" : "Dash Window";
        lanes.Add(new AnimationVfxTimelineLane(label, AnimationVfxTimelineLaneKind.Range,
                rangeCount: () => owner.TryGetComboStep(entryId, out var current, out _) ? current.ActionWindowCount(iFrame) : 1,
                indexedRangeValue: windowIndex => owner.TryGetComboStep(entryId, out var current, out _) && windowIndex < current.ActionWindowCount(iFrame)
                    ? current.GetActionWindow(iFrame, windowIndex) : Vector2.zero,
                setIndexedRangeValue: (windowIndex, value) => EditActionWindows("Move " + label,
                    () => owner.SetComboActionWindow(entryId, iFrame, windowIndex, value)),
                addRange: value => EditActionWindows("Add " + label,
                    () => owner.AddComboActionWindow(entryId, iFrame, value)),
                removeIndexedRange: windowIndex => EditActionWindows("Delete " + label,
                    () => owner.RemoveComboActionWindow(entryId, iFrame, windowIndex))));
    }
    public void MoveCueIndex(int oldIndex, int newIndex) => source?.MoveCueIndex(oldIndex, newIndex);
    void EditActionWindows(string label, System.Func<bool> edit)
    {
        if (owner == null || index < 0) return;
        if (EditorJsonUtility.ToJson(owner) != ownerSnapshot)
        {
            writeRejected = true;
            Debug.LogWarning("Combo changed in another editor. Reopen the timing command before editing.");
            return;
        }
        Undo.RecordObject(owner, label);
        if (!edit()) return;
        owner.TryGetComboStep(entryId, out step, out index);
        EditorUtility.SetDirty(owner);
        chainWindowChanged = true;
        ownerSnapshot = EditorJsonUtility.ToJson(owner);
    }
    public void RemoveCueIndex(int i) => source?.RemoveCueIndex(i);
    public void CollectValidationIssues(List<string> issues)
    {
        if (index < 0) issues?.Add("The selected combo step no longer exists.");
        source?.CollectValidationIssues(issues);
    }
    public void Save()
    {
        if (writeRejected) return;
        if (chainWindowChanged)
        {
            if (owner != null) AssetDatabase.SaveAssetIfDirty(owner);
            chainWindowChanged = false;
        }
        else source?.Save();
    }
}
#endif
