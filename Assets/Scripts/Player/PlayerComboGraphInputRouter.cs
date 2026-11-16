using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>One physical press has one owner, regardless of native/graph callback order.</summary>
internal sealed class PlayerComboGraphInputRouter : IDisposable
{
    readonly PlayerContext context;
    readonly PlayerInput input;
    readonly Dictionary<InputControl, ButtonState> states = new();
    InputAction action;
    SkillDefinition graph;
    CharacterStats character;
    struct ButtonState { public bool pressed; public double time; public bool consumed; }

    public PlayerComboGraphInputRouter(PlayerContext context, PlayerInput input)
    { this.context = context; this.input = input; Refresh(); }

    public void Refresh()
    {
        if (input != null && (!input.isActiveAndEnabled || !input.inputIsActive))
        {
            if (context?.MeleeController?.IsGraphActive == true) context.MeleeController.InterruptMelee();
            action?.Dispose(); action = null; states.Clear(); character = null; graph = null;
            return;
        }
        var owner = context != null ? context.baseStats : null;
        var next = owner != null ? owner.playerComboSkill : null;
        if (owner == character && next == graph) return;
        if (context?.MeleeController?.IsGraphActive == true) context.MeleeController.InterruptMelee();
        action?.Dispose(); action = null; states.Clear();
        character = owner; graph = next;
        if (graph == null || !graph.IsComboGraph) return;
        action = new InputAction("ComboGraphPhysicalButtons", InputActionType.PassThrough, expectedControlType: "Button");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (graph.ComboGraphEdges != null)
            foreach (var edge in graph.ComboGraphEdges) AddPaths(edge?.buttons);
        foreach (var step in graph.ComboSteps) AddPaths(step.graphReleaseButtons);
        action.performed += OnPhysicalButton;
        action.Enable();
        foreach (var control in action.controls)
            if (control is ButtonControl button)
                states[control] = new ButtonState { pressed = button.isPressed, time = double.NegativeInfinity };
        void AddPaths(string[] buttons)
        {
            if (buttons == null) return;
            foreach (string path in buttons)
                if (!string.IsNullOrWhiteSpace(path) && paths.Add(path)) action.AddBinding(path);
        }
    }

    void OnPhysicalButton(InputAction.CallbackContext callback) => Route(callback);

    public bool Route(InputAction.CallbackContext callback)
    {
        Refresh();
        if (input != null && (!input.isActiveAndEnabled || !input.inputIsActive)) return false;
        if (graph == null || !graph.IsComboGraph || callback.control is not ButtonControl button) return false;
        // PlayerInput may pair a subset of devices. Never listen to another local player's controller.
        if (input != null && input.devices.Count > 0)
        {
            bool paired = false;
            foreach (var device in input.devices) if (device == button.device) { paired = true; break; }
            if (!paired) return false;
        }
        states.TryGetValue(button, out var old);
        bool pressed = button.isPressed;
        if (old.time == callback.time && old.pressed == pressed) return old.consumed;
        bool fresh = pressed && !old.pressed;
        bool consumed = pressed && Handle(button, callback.time, fresh);
        states[button] = new ButtonState { pressed = pressed, time = callback.time, consumed = consumed };
        return consumed;
    }

    bool Handle(InputControl control, double time, bool fresh)
    {
        var controller = context?.MeleeController;
        if (controller == null || context.stateHub == null) return false;
        var active = controller.IsGraphActive ? controller.ActiveGraph : graph;
        string from = controller.IsGraphActive ? controller.CurrentGraphNodeId : ComboGraphEdge.Start;
        bool connected = active.TryGetGraphEdge(from, control, out var edge);
        bool release = controller.IsGraphActive && SkillDefinition.MatchesGraphButton(controller.CurrentGraphStep.graphReleaseButtons, control);
        var facts = context.stateHub.GetActionFacts();
        if (facts.UI != UIStateId.Normal || facts.Paused || facts.Stunned || facts.Life != LifeStateId.Alive)
            return connected || release;
        if (!fresh) return connected || release;
        if (controller.TryReleaseGraphSkill(control)) return true;

        bool shoot = IsNativeControl("Shoot", control);
        bool aim = IsNativeControl("AimOn", control);
        if (controller.IsGraphActive && context.AnimBrain != null && context.AnimBrain.IsAerialSkillLoop && (shoot || aim))
            return false;
        if (!controller.IsComboActive && shoot &&
            ((input != null && input.actions != null && input.actions.FindAction("AimOn", false)?.IsPressed() == true) ||
                context.WeaponSystem?.IsAiming == true || context.movement?.IsSliding == true)) return false;
        if (!connected) return false;
        if (controller.IsGraphActive) controller.TryQueueGraphEdge(edge, time);
        else if (!controller.IsComboActive)
        {
            if (graph.TryGetComboStep(edge.to, out var step, out _) && step.graphKind == ComboNodeKind.Melee &&
                context.stateHub.CanStartMelee()) context.movement?.PrepareMeleeFacing(context.Targeting != null ? 0f : 4f);
            controller.TryStartGraph(graph, edge.to, time);
        }
        return true;
    }

    bool IsNativeControl(string name, InputControl control)
    {
        var native = input != null && input.actions != null ? input.actions.FindAction(name, false) : null;
        if (native == null) return false;
        foreach (var candidate in native.controls) if (candidate == control) return true;
        return false;
    }

    public void Dispose() { action?.Dispose(); action = null; states.Clear(); }
}
