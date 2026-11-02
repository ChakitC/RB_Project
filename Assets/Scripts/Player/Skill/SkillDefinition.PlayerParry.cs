using System;
using System.Collections.Generic;
using UnityEngine;

public partial class SkillDefinition
{
    public bool SetComboPlayerParryEnabled(string id, bool enabled)
    {
        if (!TryGetComboStep(id, out var step, out int index)) return false;
        step.playerParryEnabled = enabled;
        if (enabled && (step.playerParryWindowsN == null || step.playerParryWindowsN.Length == 0))
            step.playerParryWindowsN = new[] { new Vector2(.1f, .3f) };
        comboSteps[index] = step;
        return true;
    }

    public bool EditComboPlayerParryWindow(string id, int window, Vector2 value, bool add = false, bool remove = false)
    {
        if (!TryGetComboStep(id, out var step, out int index) || !float.IsFinite(value.x) || !float.IsFinite(value.y)) return false;
        var ranges = new List<Vector2>(step.playerParryWindowsN ?? Array.Empty<Vector2>());
        value = new Vector2(Mathf.Clamp01(Mathf.Min(value.x, value.y)), Mathf.Clamp01(Mathf.Max(value.x, value.y)));
        if (add) ranges.Add(value);
        else if (window >= 0 && window < ranges.Count)
        {
            if (remove) ranges.RemoveAt(window); else ranges[window] = value;
        }
        else return false;
        step.playerParryWindowsN = ranges.ToArray();
        comboSteps[index] = step;
        return true;
    }
}
