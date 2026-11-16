using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

internal sealed class ComboGraphBindingPicker : EditorWindow
{
    Action<string> accept;
    InputActionRebindingExtensions.RebindingOperation operation;
    readonly HashSet<InputControl> held = new();
    Label message;
    ScrollView choices;
    string query = "";
    bool listening;
    public static string Label(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "Choose Button";
        if (path == "<Mouse>/leftButton") return "Left Mouse";
        if (path == "<Mouse>/rightButton") return "Right Mouse";
        if (path == "<Mouse>/middleButton") return "Middle Mouse";
        return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.None);
    }
    public static string Labels(string[] paths) => paths == null || paths.Length == 0 ? "Choose Button" : string.Join(" / ", paths.Select(Label));
    public static void Open(Action<string> onPick)
    {
        var window = CreateInstance<ComboGraphBindingPicker>(); window.accept = onPick;
        window.titleContent = new GUIContent("Choose Button"); window.minSize = new Vector2(370, 420); window.ShowUtility();
    }
    void OnEnable()
    {
        ComboSettingGraphEditorWindow.ApplyStyle(rootVisualElement); rootVisualElement.AddToClassList("popup");
        var search = new TextField("Search"); search.RegisterValueChangedCallback(e => { query = e.newValue; Populate(); }); rootVisualElement.Add(search);
        var listen = new Button(() => EditorApplication.delayCall += BeginListen) { text = "Listen — press a button" }; listen.AddToClassList("primary"); rootVisualElement.Add(listen);
        message = new Label("Keyboard, mouse or gamepad. Escape cancels listening."); message.AddToClassList("muted"); rootVisualElement.Add(message);
        choices = new ScrollView(); choices.AddToClassList("grow"); rootVisualElement.Add(choices); Populate();
        rootVisualElement.RegisterCallback<KeyDownEvent>(e => { if (listening) { if(e.keyCode == KeyCode.Escape) StopListen(); e.StopImmediatePropagation(); } }, TrickleDown.TrickleDown);
        EditorApplication.update += Tick;
    }
    internal static IEnumerable<string> Paths()
    {
        foreach (string device in new[] { "Keyboard", "Mouse", "Gamepad" })
        {
            var layout = InputSystem.LoadLayout(device);
            if (layout == null) continue;
            foreach (var c in layout.controls)
            {
                string path = "<" + device + ">/" + c.name;
                string controlLayout = InputControlPath.TryGetControlLayout(path);
                if (c.name.ToString() == "anyKey" || string.IsNullOrEmpty(controlLayout)) continue;
                if (InputSystem.IsFirstLayoutBasedOnSecond(controlLayout, "Button")) yield return path;
            }
        }
        foreach(string direction in new[] { "up", "down", "left", "right" }) yield return "<Gamepad>/dpad/" + direction;
    }
    void Populate()
    {
        choices.Clear();
        foreach (var path in Paths().Distinct().Where(p => (Label(p) + p).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
        { var value = path; choices.Add(new Button(() => Pick(value)) { text = Label(path), tooltip = path }); }
    }
    internal static string CanonicalPath(InputControl control)
    {
        string layout = control.device is Keyboard ? "Keyboard" : control.device is Mouse ? "Mouse" : control.device is Gamepad ? "Gamepad" : null;
        return layout == null ? null : "<" + layout + ">" + control.path.Substring(control.device.path.Length);
    }
    void BeginListen()
    {
        if (this == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        StopListen(); held.Clear();
        foreach (var device in InputSystem.devices)
            foreach (var button in device.allControls.OfType<ButtonControl>()) if (button.isPressed) held.Add(button);
        listening = true; message.text = "Listening… Release held buttons, then press once. Escape cancels.";
        operation = new InputActionRebindingExtensions.RebindingOperation()
            .WithExpectedControlType("Button")
            .WithControlsHavingToMatchPath("<Keyboard>/*").WithControlsHavingToMatchPath("<Mouse>/*").WithControlsHavingToMatchPath("<Gamepad>/*")
            .WithControlsExcluding("<Keyboard>/anyKey").WithCancelingThrough("<Keyboard>/escape")
            .OnPotentialMatch(op =>
            {
                var control = op.selectedControl;
                if (held.Contains(control) || CanonicalPath(control) == null) { op.RemoveCandidate(control); return; }
                op.Complete();
            })
            .OnGeneratePath(CanonicalPath)
            .OnApplyBinding((op, path) => EditorApplication.delayCall += () => { if(this != null && listening) Pick(path); })
            .OnCancel(op => { listening = false; if(message != null) message.text = "Listening cancelled."; });
        operation.Start();
    }
    void Tick()
    {
        if (!listening) return;
        held.RemoveWhere(c => c is not ButtonControl b || !b.isPressed);
        if (EditorApplication.isPlayingOrWillChangePlaymode) StopListen();
    }
    void Pick(string path) { StopListen(); if (!EditorApplication.isPlayingOrWillChangePlaymode) accept?.Invoke(path); Close(); }
    void StopListen() { listening = false; operation?.Dispose(); operation = null; if (message != null) message.text = "Select a button, or use Listen."; }
    void OnLostFocus() => StopListen();
    void OnDisable() { EditorApplication.delayCall -= BeginListen; EditorApplication.update -= Tick; StopListen(); }
}
