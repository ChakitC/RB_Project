using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class ComboGraphAuthoring
{
    public static List<(string label, string slot, string option)> UpgradeSources(CharacterStats character, SkillDefinition skill)
    {
        var result = new List<(string, string, string)>();
        if (character?.skillSlots == null) return result;
        foreach (var slot in character.skillSlots)
        {
            if (slot?.options == null) continue;
            foreach (var option in slot.options)
                if (option != null && option.ActiveSkillAsset == skill)
                    result.Add(($"{slot.displayName} / {option.ResolvedDisplayName}", slot.ResolvedSlotId, option.ResolvedOptionId));
        }
        return result;
    }

    public static void AutoBindUpgrade(CharacterStats character, ref SkillComboStep step)
    {
        step.upgradeSlotId = step.upgradeOptionId = string.Empty;
        var sources = UpgradeSources(character, step.executionSkill);
        if (sources.Count == 1) { step.upgradeSlotId = sources[0].slot; step.upgradeOptionId = sources[0].option; }
    }

    public static SkillDefinition CreateGraph(string path, SkillDefinition linear = null)
    {
        var graph = ScriptableObject.CreateInstance<SkillDefinition>();
        graph.name = System.IO.Path.GetFileNameWithoutExtension(path);
        graph.comboEnabled = true;
        graph.comboFlowMode = ComboFlowMode.Graph;
        var serialized = new SerializedObject(graph);
        serialized.FindProperty("skillId").stringValue = Guid.NewGuid().ToString("N");
        serialized.FindProperty("displayName").stringValue = graph.name;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (linear != null)
        {
            string previous = ComboGraphEdge.Start;
            for (int i = 0; i < linear.MeleeStepCount; i++)
            {
                var step = linear.GetMeleeStep(i);
                // A new container owns these entries; the referenced execution assets stay shared.
                step = CopyWithId(step, Guid.NewGuid().ToString("N"));
                step.graphPosition = new Vector2(340 + i * 300, 280);
                graph.AddGraphStep(step);
                Connect(graph, previous, step.EntryId, "<Mouse>/leftButton");
                previous = step.EntryId;
            }
            if (linear.MeleeStepCount > 0 && linear.GetMeleeStep(linear.MeleeStepCount - 1).chainWindowN.y > 0)
                Connect(graph, previous, previous, "<Mouse>/leftButton");
        }
        AssetDatabase.CreateAsset(graph, path);
        AssetDatabase.SaveAssetIfDirty(graph);
        return graph;
    }

    static SkillComboStep CopyWithId(SkillComboStep source, string id)
    {
        var result = new SkillComboStep(source.executionSkill, id, source.chainWindowN, source.dropBufferOnWindowExpire);
        result.dashWindowN = source.dashWindowN; result.additionalDashWindowsN = source.additionalDashWindowsN;
        result.iFrameWindowN = source.iFrameWindowN; result.additionalIFrameWindowsN = source.additionalIFrameWindowsN;
        result.playerParryEnabled = source.playerParryEnabled; result.playerParryWindowsN = source.playerParryWindowsN;
        result.approachWindowN = source.approachWindowN; result.approachMaxDistance = source.approachMaxDistance;
        result.approachStopDistance = source.approachStopDistance;
        return result;
    }

    public static void Connect(SkillDefinition graph, string from, string to, params string[] buttons) =>
        graph.AddGraphEdge(new ComboGraphEdge { id = Guid.NewGuid().ToString("N"), from = from, to = to, buttons = buttons });

    public static SkillDefinition CreateAiresExample()
    {
        const string path = "Assets/Data/Combat/ComboSkills/Aires_PlayerCombo_Graph.asset";
        var graph = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
        if (graph != null) return graph;
        var linear = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Combat/ComboSkills/Aires_Melee_Combo.asset");
        var stats = AssetDatabase.LoadAssetAtPath<CharacterStats>("Assets/Scripts/CharacterStats/Asosiation/ChaDef.Aires.asset");
        var aerial = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Aires/Aires_Skill_2.asset");
        if (linear == null || stats == null || aerial == null || linear.MeleeStepCount != 3)
            throw new InvalidOperationException("Aires example requires the existing three-action combo, character and aerial skill.");
        graph = CreateGraph(path, linear);
        var last = graph.ComboSteps[2]; last.chainWindowN = new Vector2(.65f, .95f); last.graphPosition = new Vector2(950, 130);
        graph.SetGraphStep(2, last);
        var skill = new SkillComboStep(aerial, Guid.NewGuid().ToString("N"), new Vector2(.65f, .95f), false)
        { graphKind = ComboNodeKind.Skill, graphPosition = new Vector2(950, 450), graphReleaseButtons = new[] { "<Keyboard>/1" } };
        AutoBindUpgrade(stats, ref skill);
        graph.AddGraphStep(skill);
        Connect(graph, ComboGraphEdge.Start, skill.EntryId, "<Keyboard>/1");
        Connect(graph, graph.ComboSteps[1].EntryId, skill.EntryId, "<Keyboard>/1");
        Connect(graph, last.EntryId, graph.ComboSteps[0].EntryId, "<Mouse>/leftButton");
        Connect(graph, skill.EntryId, graph.ComboSteps[0].EntryId, "<Mouse>/leftButton");
        if (!graph.ValidateComboGraph(stats, out string reason)) throw new InvalidOperationException(reason);
        Undo.RecordObject(stats, "Assign Aires Player Combo Graph");
        stats.playerComboSkill = graph;
        EditorUtility.SetDirty(graph); EditorUtility.SetDirty(stats);
        AssetDatabase.SaveAssetIfDirty(graph); AssetDatabase.SaveAssetIfDirty(stats);
        return graph;
    }
}
