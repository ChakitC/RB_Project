using System;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;

public partial class SkillDefinition
{
    [FoldoutGroup("Combo"), LabelText("Enable Combo")]
    public bool comboEnabled;
    [FoldoutGroup("Combo"), ShowIf(nameof(comboEnabled))]
    [SerializeField] List<SkillComboStep> comboSteps = new();
    public bool IsCombo => comboEnabled;
    public IReadOnlyList<SkillComboStep> ComboSteps => comboSteps;
    public int MeleeStepCount => IsCombo ? comboSteps?.Count ?? 0 : 1;
    public SkillComboStep GetMeleeStep(int index) => IsCombo ? comboSteps[index] :
        new SkillComboStep(this, "main", Vector2.zero, false);

    public bool TryGetComboStep(string id, out SkillComboStep step, out int index)
    {
        if (IsCombo && comboSteps != null && !string.IsNullOrWhiteSpace(id))
            for (int i = 0; i < comboSteps.Count; i++)
                if (comboSteps[i].EntryId == id) { step = comboSteps[i]; index = i; return true; }
        step = default; index = -1; return false;
    }

    public bool SetComboChainWindow(string id, Vector2 value)
    {
        if (!TryGetComboStep(id, out var step, out int index)) return false;
        float start = Mathf.Clamp01(value.x), end = Mathf.Clamp01(value.y);
        step.chainWindowN = new Vector2(Mathf.Min(start, end), Mathf.Max(start, end));
        comboSteps[index] = step;
        return true;
    }

    public bool SetComboDashWindow(string id, Vector2 value)
        => SetComboActionWindow(id, false, 0, value);

    public bool SetComboIFrameWindow(string id, Vector2 value)
        => SetComboActionWindow(id, true, 0, value);

    public bool SetComboActionWindow(string id, bool iFrame, int windowIndex, Vector2 value)
    {
        if (!float.IsFinite(value.x) || !float.IsFinite(value.y) || !TryGetComboStep(id, out var step, out int index)) return false;
        if (windowIndex < 0 || windowIndex >= step.ActionWindowCount(iFrame)) return false;
        float start = Mathf.Clamp01(value.x), end = Mathf.Clamp01(value.y);
        value = new Vector2(Mathf.Min(start, end), Mathf.Max(start, end));
        if (windowIndex == 0)
        {
            if (iFrame) step.iFrameWindowN = value;
            else step.dashWindowN = value;
        }
        else
        {
            var ranges = (Vector2[])(iFrame ? step.additionalIFrameWindowsN : step.additionalDashWindowsN).Clone();
            ranges[windowIndex - 1] = value;
            if (iFrame) step.additionalIFrameWindowsN = ranges;
            else step.additionalDashWindowsN = ranges;
        }
        comboSteps[index] = step;
        return true;
    }

    public bool AddComboActionWindow(string id, bool iFrame, Vector2 value)
    {
        if (!float.IsFinite(value.x) || !float.IsFinite(value.y) || !TryGetComboStep(id, out var step, out int index)) return false;
        var ranges = new List<Vector2>((iFrame ? step.additionalIFrameWindowsN : step.additionalDashWindowsN) ?? Array.Empty<Vector2>());
        float start = Mathf.Clamp01(value.x), end = Mathf.Clamp01(value.y);
        ranges.Add(new Vector2(Mathf.Min(start, end), Mathf.Max(start, end)));
        if (iFrame) step.additionalIFrameWindowsN = ranges.ToArray();
        else step.additionalDashWindowsN = ranges.ToArray();
        comboSteps[index] = step;
        return true;
    }

    public bool RemoveComboActionWindow(string id, bool iFrame, int windowIndex)
    {
        if (!TryGetComboStep(id, out var step, out int index) || windowIndex < 0 || windowIndex >= step.ActionWindowCount(iFrame)) return false;
        var ranges = new List<Vector2>((iFrame ? step.additionalIFrameWindowsN : step.additionalDashWindowsN) ?? Array.Empty<Vector2>());
        if (windowIndex == 0)
        {
            var first = ranges.Count > 0 ? ranges[0] : Vector2.zero;
            if (iFrame) step.iFrameWindowN = first;
            else step.dashWindowN = first;
            if (ranges.Count > 0) ranges.RemoveAt(0);
        }
        else ranges.RemoveAt(windowIndex - 1);
        if (iFrame) step.additionalIFrameWindowsN = ranges.ToArray();
        else step.additionalDashWindowsN = ranges.ToArray();
        comboSteps[index] = step;
        return true;
    }

    public bool ValidateMelee(out string reason)
    {
        if (IsComboGraph) { reason = "Graph combos require the player graph entry point."; return false; }
        var issues = new List<SkillValidationIssue>();
        CollectValidationIssues(issues, SkillExecutionKind.BasicMelee);
        return TryGetValidationError(issues, out reason);
    }

#if UNITY_EDITOR
    internal bool SetComboApproach(string id, Vector2 window, float maxDistance, float stopDistance)
    {
        if (!TryGetComboStep(id, out var step, out int index) ||
            !float.IsFinite(window.x) || !float.IsFinite(window.y) ||
            !float.IsFinite(maxDistance) || !float.IsFinite(stopDistance)) return false;

        step.approachWindowN = new Vector2(Mathf.Clamp01(Mathf.Min(window.x, window.y)),
            Mathf.Clamp01(Mathf.Max(window.x, window.y)));
        step.approachMaxDistance = Mathf.Max(0f, maxDistance);
        step.approachStopDistance = Mathf.Max(0f, stopDistance);
        comboSteps[index] = step;
        return true;
    }

    [FoldoutGroup("Combo"), ShowIf(nameof(comboEnabled)), Button("Assign Missing Step IDs")]
    public void EnsureComboStepIds()
    {
        var ids = new HashSet<string>();
        if (comboSteps == null) return;
        UnityEditor.Undo.RecordObject(this, "Assign Combo Step IDs");
        bool changed = false;
        for (int i = 0; i < comboSteps.Count; i++)
        {
            var step = comboSteps[i];
            if (!string.IsNullOrWhiteSpace(step.EntryId) && ids.Add(step.EntryId)) continue;
            string id = Guid.NewGuid().ToString("N"); ids.Add(id);
            step.AssignEntryId(id);
            comboSteps[i] = step;
            changed = true;
        }
        if (changed) UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
