using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed partial class PlayerNormalAttackTestFixture
{
    CharacterStats AiresGraphCharacter()
    {
        var stats = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<CharacterStats>(
            "Assets/Scripts/CharacterStats/Asosiation/ChaDef.Aires.asset")));
        var graph = Own(Object.Instantiate(stats.playerComboSkill));
        stats.playerComboSkill = graph;
        // Share the production executions while giving these input scenarios their own bindings.
        var melee = graph.ComboSteps.Where(s => s.graphKind == ComboNodeKind.Melee).Take(3).ToArray();
        var aerial = graph.ComboSteps.First(s => s.executionSkill.UsesAerial);
        foreach (var node in graph.ComboSteps.ToArray())
            if (node.EntryId != aerial.EntryId && !melee.Any(s => s.EntryId == node.EntryId))
                graph.RemoveGraphStep(node.EntryId);
        foreach (var edge in graph.ComboGraphEdges.ToArray()) graph.RemoveGraphEdge(edge.id);
        void Connect(string from, string to, string button) => graph.AddGraphEdge(new ComboGraphEdge {
            id = from + "/" + to, from = from, to = to, buttons = new[] { button }
        });
        const string attack = "<Mouse>/leftButton", branch = "<Keyboard>/1";
        Connect(ComboGraphEdge.Start, melee[0].EntryId, attack);
        Connect(melee[0].EntryId, melee[1].EntryId, attack);
        Connect(melee[1].EntryId, melee[2].EntryId, attack);
        Connect(melee[1].EntryId, aerial.EntryId, branch);
        Connect(ComboGraphEdge.Start, aerial.EntryId, branch);
        Connect(aerial.EntryId, melee[0].EntryId, attack);
        return stats;
    }

    void PrepareGraphAerialGround()
    {
        var floor = Own(GameObject.CreatePrimitive(PrimitiveType.Cube));
        floor.name = "Graph Aerial Test Ground";
        floor.transform.position = ctx.transform.position + Vector3.down * .5f;
        floor.transform.localScale = new Vector3(200, 1, 200);
        var aim = ctx.gameObject.AddComponent<WeaponAimTestSource>();
        aim.Owner = ctx; aim.Point = ctx.transform.position + Vector3.forward * 8; aim.Forward = Vector3.forward;
        ctx.WeaponAim = aim;
        Physics.SyncTransforms();
    }

    void GraphKey(bool held)
    {
        InputSystem.QueueStateEvent(keyboard, held ? new KeyboardState(Key.Digit1) : new KeyboardState());
        InputSystem.Update();
    }

    IEnumerator GraphWindow()
    {
        float deadline = Time.realtimeSinceStartup + 8f;
        var controller = ctx.MeleeController;
        string last = "No active graph";
        while (controller.IsGraphActive && Time.realtimeSinceStartup < deadline)
        {
            int request = (int)typeof(MeleeController).GetField("_requestId", Hidden).GetValue(controller);
            var step = controller.CurrentGraphStep;
            bool found = ctx.AnimBrain.TryGetSkillAnimationPhase(request, out var phase, out float time);
            last = $"{step.executionSkill.name}: request={request}, phase={phase}, normalized={time}, found={found}, active={controller.IsGraphActive}";
            if (found &&
                phase == SkillAnimationPhase.Hit && time >= step.chainWindowN.x && time < step.chainWindowN.y) yield break;
            yield return null;
        }
        Assert.Fail("Graph did not reach its authored input window. " + last);
    }

    IEnumerator GraphNode(string id)
    {
        float deadline = Time.realtimeSinceStartup + 8f;
        while (ctx.MeleeController.IsGraphActive && ctx.MeleeController.CurrentGraphNodeId != id && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(ctx.MeleeController.CurrentGraphNodeId, Is.EqualTo(id));
    }

    public IEnumerator GraphAiresMeleeBranchesIntoFullAerialSkill()
    {
        yield return Setup(AiresGraphCharacter());
        PrepareGraphAerialGround();
        var graph = ctx.baseStats.playerComboSkill;
        Assert.That(graph.ValidateComboGraph(ctx.baseStats, out var error), Is.True, error);
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        Buttons(left: true); Buttons();
        Assert.That(ctx.MeleeController.CurrentGraphNodeId, Is.EqualTo(graph.ComboSteps[0].EntryId));
        yield return GraphWindow(); Buttons(left: true); Buttons();
        yield return GraphNode(graph.ComboSteps[1].EntryId);
        yield return GraphWindow();
        Buttons(left: true); Buttons(); // Select M3, then replace it with the Skill branch.
        GraphKey(true); GraphKey(false);
        var aerial = graph.ComboSteps.First(s => s.executionSkill.UsesAerial);
        yield return GraphNode(aerial.EntryId);
        Assert.That(ctx.MeleeController.IsMeleeActionActive, Is.False);
        float deadline = Time.realtimeSinceStartup + 8;
        while (!ctx.AnimBrain.IsAerialSkillLoop && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(ctx.AnimBrain.IsAerialSkillLoop, Is.True);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
        Buttons(right: true); Buttons(left: true, right: true);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.True, "Loop keeps native aiming/shooting on the outgoing edge button.");
        Buttons();
        GraphKey(true); GraphKey(false);
        yield return GraphWindow();
        Buttons(left: true); Buttons();
        yield return GraphNode(graph.ComboSteps[0].EntryId);
        yield return WaitForComboEnd();
    }

    public IEnumerator GraphHeldAndEarlyButtonsDoNotAdvanceAndAimStillShoots()
    {
        yield return Setup(AiresGraphCharacter());
        Buttons(right: true); Buttons(left: true, right: true);
        Assert.That(ctx.MeleeController.IsGraphActive, Is.False);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.True);
        Buttons(); yield return null;
        Buttons(left: true);
        Assert.That(ctx.MeleeController.IsGraphActive, Is.True);
        string first = ctx.MeleeController.CurrentGraphNodeId;
        Buttons(); Buttons(left: true); // Before the acceptance window; keep held through completion.
        float deadline = Time.realtimeSinceStartup + 8;
        while (ctx.MeleeController.IsGraphActive && Time.realtimeSinceStartup < deadline)
        { Assert.That(ctx.MeleeController.CurrentGraphNodeId, Is.EqualTo(first)); yield return null; }
        Assert.That(ctx.MeleeController.IsGraphActive, Is.False);
        yield return null;
        Assert.That(ctx.MeleeController.IsGraphActive, Is.False, "Held input must not restart from Start.");
        Buttons(); Buttons(left: true); Buttons();
        Assert.That(ctx.MeleeController.IsGraphActive, Is.True);
        ctx.MeleeController.InterruptMelee();
        Assert.That(ctx.MeleeController.IsGraphActive, Is.False);
    }

    public IEnumerator GraphStartSkillIsFreeAndReleaseCannotAlsoSelectBranch()
    {
        // Clone only configuration; production clips, payloads and upgrade data remain shared.
        var stats = AiresGraphCharacter();
        var graph = stats.playerComboSkill;
        int index = graph.ComboSteps.ToList().FindIndex(s => s.executionSkill.UsesAerial);
        var step = graph.ComboSteps[index];
        var skill = Own(Object.Instantiate(step.executionSkill)); skill.baseManaCost = 99999; skill.baseCooldown = 100;
        step.executionSkill = skill; step.upgradeSlotId = step.upgradeOptionId = ""; graph.SetGraphStep(index, step);
        graph.ComboGraphEdges.First(e => e.from == step.EntryId).buttons = new[] { "<Keyboard>/1" };
        yield return Setup(stats);
        PrepareGraphAerialGround();
        GraphKey(true);
        Assert.That(ctx.MeleeController.IsGraphActive, Is.True, "Graph ignores normal energy and cooldown costs.");
        Assert.That(ctx.AnimBrain.IsAerialSkillActive, Is.True);
        GraphKey(false);
        float deadline = Time.realtimeSinceStartup + 8;
        while (!ctx.AnimBrain.IsAerialSkillLoop && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(ctx.AnimBrain.IsAerialSkillLoop, Is.True);
        GraphKey(true); // Release and branch share the same key. This press only releases.
        yield return GraphWindow(); // Prove the skill casts, rather than merely expiring in Loop.
        yield return WaitForComboEnd();
        Assert.That(ctx.MeleeController.IsGraphActive, Is.False);
        GraphKey(false); GraphKey(true);
        Assert.That(ctx.MeleeController.IsGraphActive, Is.True, "Free graph cast did not stamp a cooldown.");
        GraphKey(false); ctx.MeleeController.InterruptMelee();
    }

    public IEnumerator GraphGamepadAndDisabledInputClearPending()
    {
        var stats = AiresGraphCharacter();
        var graph = stats.playerComboSkill;
        foreach (var edge in graph.ComboGraphEdges)
            if (edge.buttons.Contains("<Mouse>/leftButton")) edge.buttons = new[] { "<Mouse>/leftButton", "<Gamepad>/buttonSouth" };
        yield return Setup(stats);
        var pad = InputSystem.AddDevice<Gamepad>();
        try
        {
            UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(pad, input.user);
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South)); InputSystem.Update();
            Assert.That(ctx.MeleeController.IsGraphActive, Is.True);
            InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
            yield return GraphWindow();
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South)); InputSystem.Update();
            input.DeactivateInput(); yield return null;
            Assert.That(ctx.MeleeController.IsGraphActive, Is.False, "Input loss clears the buffered successor.");
            input.ActivateInput(); yield return null;
            Assert.That(ctx.MeleeController.IsGraphActive, Is.False, "A button held through reactivation cannot restart the graph.");
            InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South)); InputSystem.Update();
            Assert.That(ctx.MeleeController.CurrentGraphNodeId, Is.EqualTo(graph.ComboSteps[0].EntryId));
            ctx.MeleeController.InterruptMelee();
        }
        finally { InputSystem.RemoveDevice(pad); }
    }
}
