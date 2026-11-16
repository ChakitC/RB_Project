using System;
using System.Collections.Generic;
using System.Linq;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class MeleeSkillIntegrationTests
{
    SkillDefinition MakeGraph()
    {
        var graph = MakeCombo(3);
        graph.comboFlowMode = ComboFlowMode.Graph;
        ComboGraphAuthoring.Connect(graph, ComboGraphEdge.Start, "step-0", "<Mouse>/leftButton");
        ComboGraphAuthoring.Connect(graph, "step-0", "step-1", "<Mouse>/leftButton");
        ComboGraphAuthoring.Connect(graph, "step-0", "step-2", "<Keyboard>/e");
        ComboGraphAuthoring.Connect(graph, "step-2", "step-2", "<Gamepad>/buttonSouth");
        Assert.That(graph.ValidateComboGraph(null, out var error), Is.True, error);
        return graph;
    }

    [Test]
    public void GraphLatestValidPressWaitsForCompletionAndSurvivesWindowClose()
    {
        var graph = MakeGraph();
        var type = typeof(MeleeController).Assembly.GetType("MeleeComboSession");
        var session = Activator.CreateInstance(type);
        Assert.That(CallPublic(session, "StartGraph", graph, "step-0", 1d), Is.True);
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-1", 2d, .1f), Is.False);
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-1", 3d, .4f), Is.True);
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-2", 4d, .5f), Is.True);
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-1", 3d, .6f), Is.False, "Stale input cannot replace newer input.");
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-2", 4d, .6f), Is.True, "Distinct presses with equal timestamps use delivery order.");
        Assert.That(CallPublic(session, "QueueGraphChoice", "missing", 5d, .6f), Is.False);
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-1", 6d, .9f), Is.False);
        Assert.That(type.GetProperty("CurrentNodeId").GetValue(session), Is.EqualTo("step-0"));
        CallPublic(session, "NotifyChainWindowClosed");
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Advance"));
        Assert.That(type.GetProperty("CurrentNodeId").GetValue(session), Is.EqualTo("step-2"));
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-2", 7d, .4f), Is.True);
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Advance"));
        Assert.That(CallPublic(session, "NotifyStepCompleted").ToString(), Is.EqualTo("Complete"), "Loops require another press.");
        CallPublic(session, "Clear");
        Assert.That(CallPublic(session, "QueueGraphChoice", "step-1", 8d, .4f), Is.False);
    }

    [Test]
    public void GraphRejectsDuplicateButtonsMissingNodesAxesAndMissingAnimation()
    {
        var graph = MakeGraph();
        ComboGraphAuthoring.Connect(graph, "step-0", "step-2", "<Mouse>/leftButton");
        Assert.That(graph.ValidateComboGraph(null, out _), Is.False);
        var edge = graph.ComboGraphEdges.Last(); edge.buttons = new[] { "<Gamepad>/leftStick" };
        Assert.That(graph.ValidateComboGraph(null, out _), Is.False);
        edge.buttons = new[] { "<Keyboard>/q" }; edge.to = "missing";
        Assert.That(graph.ValidateComboGraph(null, out _), Is.False);
        edge.to = "step-2";
        var step = graph.ComboSteps[2]; step.graphKind = ComboNodeKind.Skill;
        step.executionSkill.skillClip = null; graph.SetGraphStep(2, step);
        Assert.That(graph.ValidateComboGraph(null, out _), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GraphMeleeSkillHandoffAndCancellation(bool nested)
    {
        var ctx = MakeRig(nested); var graph = MakeGraph();
        var step = graph.ComboSteps[1]; step.graphKind = ComboNodeKind.Skill;
        step.executionSkill.baseManaCost = 9999; step.executionSkill.baseCooldown = 60;
        graph.SetGraphStep(1, step);
        ComboGraphAuthoring.Connect(graph, "step-1", "step-0", "<Keyboard>/1");
        var animancer = ctx.GetComponent<AnimancerComponent>();
        var controller = ctx.MeleeController;
        Assert.That(controller.TryStartGraph(graph, "step-0", 1), Is.True);
        Assert.That(controller.TryQueueGraphEdge(graph.ComboGraphEdges[1], 2), Is.False);
        animancer.Evaluate(0f);
        animancer.Evaluate(.5f); animancer.Evaluate(.01f);
        Assert.That(controller.TryQueueGraphEdge(graph.ComboGraphEdges[1], 3), Is.True);
        animancer.Evaluate(.55f); animancer.Evaluate(.01f);
        Assert.That(controller.CurrentGraphNodeId, Is.EqualTo("step-1"));
        Assert.That(controller.IsMeleeActionActive, Is.False);
        Assert.That(ctx.AnimBrain.IsMeleePlaybackActive, Is.False);
        animancer.Evaluate(.5f); animancer.Evaluate(.01f);
        Assert.That(controller.TryQueueGraphEdge(graph.ComboGraphEdges.Last(), 4), Is.True);
        animancer.Evaluate(.55f); animancer.Evaluate(.01f);
        Assert.That(controller.CurrentGraphNodeId, Is.EqualTo("step-0"));
        Assert.That(controller.IsMeleeActionActive, Is.True);
        controller.InterruptMelee();
        Assert.That(controller.IsGraphActive, Is.False);
        Assert.That(controller.TryStartGraph(graph, "step-0", 5), Is.True);
        animancer.Evaluate(0f);
        animancer.Evaluate(1.1f); animancer.Evaluate(.01f);
        Assert.That(controller.IsGraphActive, Is.False, "Interrupted pending targets must not survive a restart.");
    }

    [Test]
    public void GraphCharacterChangeCancelsPendingTarget()
    {
        var ctx = MakeRig(false); var graph = MakeGraph();
        Assert.That(ctx.MeleeController.TryStartGraph(graph, "step-0", 1), Is.True);
        var animancer = ctx.GetComponent<AnimancerComponent>(); animancer.Evaluate(0f); animancer.Evaluate(.5f); animancer.Evaluate(.01f);
        Assert.That(ctx.MeleeController.TryQueueGraphEdge(graph.ComboGraphEdges[1], 2), Is.True);
        ctx.baseStats = Track(ScriptableObject.CreateInstance<CharacterStats>());
        Call(ctx.MeleeController, "Update");
        Assert.That(ctx.MeleeController.IsGraphActive, Is.False);
    }

    [Test]
    public void GraphReadsUnequippedUpgradeSourceAndRejectsAmbiguity()
    {
        var ctx = MakeRig(false); var skill = MakeSkill();
        var tree = Track(ScriptableObject.CreateInstance<SkillUpgradeTreeDefinition>());
        tree.nodes = new List<SkillUpgradeNodeData> { new() { nodeId = "damage", cost = 1,
            grantedUpgradeIds = new List<string> { "graph.saved.upgrade" } } };
        var option = new CharacterSkillLoadoutOption { optionId = "unequipped", skillAsset = skill, upgradeTreeOverride = tree };
        ctx.baseStats.skillSlots = new List<CharacterSkillLoadoutSlot> { new() { slotId = "slot", defaultOptionIndex = 0,
            options = new List<CharacterSkillLoadoutOption> { new() { optionId = "equipped", skillAsset = MakeSkill() }, option } } };
        var step = new SkillComboStep(skill, "node", new Vector2(.3f, .8f), false);
        Assert.That(ComboGraphUpgradeResolver.TryResolve(ctx.baseStats, step, out _, out _), Is.False,
            "An override tree cannot silently lose upgrades when no source is selected.");
        ComboGraphAuthoring.AutoBindUpgrade(ctx.baseStats, ref step);
        Assert.That(step.upgradeOptionId, Is.EqualTo("unequipped"));
        var model = new ActiveSkillProgressModel(ctx.baseStats, new CharacterProgressData { skillPoints = 10 }, 10);
        Assert.That(model.TryUnlock("slot", "unequipped", tree, "damage", out var error), Is.True, error);
        ctx.ActiveSkillProgress = ctx.gameObject.AddComponent<CharacterActiveSkillProgress>();
        Set(ctx.ActiveSkillProgress, "_model", model);
        Assert.That(ComboGraphUpgradeResolver.TryCreateSnapshot(ctx, step, out var snapshot, out error), Is.True, error);
        Assert.That(snapshot.HasUpgrade("graph.saved.upgrade"), Is.True);
        Assert.That(ctx.baseStats.skillSlots[0].defaultOptionIndex, Is.Zero);
        ctx.baseStats.skillSlots[0].options.Add(option);
        Assert.That(ComboGraphUpgradeResolver.TryResolve(ctx.baseStats, step, out _, out _), Is.False);
    }

    [Test]
    public void GraphDraftUndoRevertAndExternalChangeProtection()
    {
        var graph = MakeGraph();
        var window = Track(ScriptableObject.CreateInstance<ComboSettingGraphEditorWindow>());
        window.SetAsset(graph);
        int before = graph.ComboSteps.Count;
        window.AddNode(MakeSkill(), ComboNodeKind.Melee, Vector2.one * 200);
        Assert.That(graph.ComboSteps.Count, Is.EqualTo(before), "Authoring must edit a draft.");
        var draft = (SkillDefinition)typeof(ComboSettingGraphEditorWindow).GetField("draft", Hidden).GetValue(window);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(draft.ComboSteps.Count, Is.EqualTo(before));
        Undo.PerformRedo(); Assert.That(draft.ComboSteps.Count, Is.EqualTo(before + 1));
        graph.comboGraphStartPosition = Vector2.one * 999;
        Assert.That(window.SaveGraph(), Is.False, "A stale draft must not overwrite external edits.");
        window.DiscardChanges();
        Assert.That(window.hasUnsavedChanges, Is.False);
        Assert.That(graph.comboGraphStartPosition, Is.EqualTo(Vector2.one * 999));
    }
}
