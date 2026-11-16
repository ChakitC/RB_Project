using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

public partial class SkillDefinition
{
    public ComboFlowMode comboFlowMode;
    public Vector2 comboGraphStartPosition = new(40, 300);
    [SerializeField] List<ComboGraphEdge> comboGraphEdges = new();
    public bool IsComboGraph => IsCombo && comboFlowMode == ComboFlowMode.Graph;
    public IReadOnlyList<ComboGraphEdge> ComboGraphEdges => comboGraphEdges;

    public bool ValidateComboGraph(CharacterStats character, out string reason)
    {
        reason = null;
        if (!IsComboGraph) { reason = "Select a Combo Skill in Graph mode."; return false; }
        var issues = new List<SkillValidationIssue>();
        CollectValidationIssues(issues);
        if (!TryGetValidationError(issues, out reason)) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in ComboSteps)
        {
            if (node.EntryId == ComboGraphEdge.Start || !ids.Add(node.EntryId))
            { reason = "Node IDs must be unique and cannot use Start's reserved ID."; return false; }
            if (!Enum.IsDefined(typeof(ComboNodeKind), node.graphKind))
            { reason = "Unknown node execution kind."; return false; }
            if (node.executionSkill.skillClip == null || !node.executionSkill.skillClip.IsValid)
            { reason = "Graph actions need a valid animation so completion and input timing are defined."; return false; }
            if (node.executionSkill.UsesAerial && node.graphKind != ComboNodeKind.Skill)
            { reason = "Aerial nodes must use Skill execution."; return false; }
            if (node.executionSkill.UsesAerial && !ValidButtons(node.graphReleaseButtons, out reason)) return false;
            if (character != null && !ComboGraphUpgradeResolver.TryResolve(character, node, out _, out reason)) return false;
        }
        var edgeIds = new HashSet<string>(StringComparer.Ordinal);
        var buttons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasStart = false;
        if (comboGraphEdges == null) { reason = "Graph has no connections."; return false; }
        foreach (var edge in comboGraphEdges)
        {
            if (edge == null || string.IsNullOrWhiteSpace(edge.id) || !edgeIds.Add(edge.id))
            { reason = "Connections need unique IDs."; return false; }
            if ((edge.from != ComboGraphEdge.Start && !ids.Contains(edge.from)) || !ids.Contains(edge.to))
            { reason = "Connection points to a missing node (Start is output-only)."; return false; }
            if (!ValidButtons(edge.buttons, out reason)) return false;
            foreach (string button in edge.buttons)
                if (!buttons.Add(edge.from + "|" + button.Trim()))
                { reason = $"{edge.from}: {button} is assigned to more than one outgoing connection."; return false; }
            hasStart |= edge.from == ComboGraphEdge.Start;
        }
        if (!hasStart) { reason = "Connect Start to at least one action."; return false; }
        return true;
    }

    static bool ValidButtons(string[] paths, out string reason)
    {
        reason = null;
        if (paths == null || paths.Length == 0) { reason = "Assign at least one physical button."; return false; }
        foreach (string path in paths)
        {
            // Restrict to concrete layout/control paths; aliases and wildcards could overlap invisibly.
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("<", StringComparison.Ordinal) ||
                path.IndexOf(">/", StringComparison.Ordinal) < 2 || path.IndexOfAny(new[] { '*', '{', '}', ';' }) >= 0)
            { reason = $"Invalid physical button path: {path}"; return false; }
            string layout = InputControlPath.TryGetControlLayout(path);
            if (string.IsNullOrEmpty(layout) || !InputSystem.IsFirstLayoutBasedOnSecond(layout, "Button"))
            { reason = $"Select a button control, not an axis or stick: {path}"; return false; }
        }
        return true;
    }

    public bool TryGetGraphEdge(string from, InputControl control, out ComboGraphEdge match)
    {
        match = null;
        if (comboGraphEdges == null) return false;
        foreach (var edge in comboGraphEdges)
        {
            if (edge == null || edge.from != from || !MatchesGraphButton(edge.buttons, control)) continue;
            // Reject ambiguous bindings, including equivalent aliases that escaped authoring validation.
            if (match != null) { match = null; return false; }
            match = edge;
        }
        return match != null;
    }

    public static bool MatchesGraphButton(string[] buttons, InputControl control)
    {
        if (buttons == null || control is not ButtonControl) return false;
        foreach (string button in buttons)
            if (!string.IsNullOrWhiteSpace(button) && InputControlPath.Matches(button.Trim(), control)) return true;
        return false;
    }

#if UNITY_EDITOR
    public void SetGraphStep(int index, SkillComboStep step) => comboSteps[index] = step;
    public void AddGraphStep(SkillComboStep step) => (comboSteps ??= new()).Add(step);
    public void RemoveGraphStep(string id)
    {
        comboSteps.RemoveAll(s => s.EntryId == id);
        comboGraphEdges.RemoveAll(e => e != null && (e.from == id || e.to == id));
    }
    public void AddGraphEdge(ComboGraphEdge edge) => (comboGraphEdges ??= new()).Add(edge);
    public void RemoveGraphEdge(string id) => comboGraphEdges.RemoveAll(e => e != null && e.id == id);
#endif
}
