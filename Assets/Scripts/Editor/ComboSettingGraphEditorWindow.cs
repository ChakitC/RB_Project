using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public sealed class ComboSettingGraphEditorWindow : EditorWindow
{
    // Keep the serialized draft and source identities across editor/domain reloads.
    [SerializeField] SkillDefinition source;
    [SerializeField] SkillDefinition draft;
    [SerializeField] CharacterStats character;
    [SerializeField] string sourceSnapshot, draftSnapshot;
    [SerializeField] string selectedNode, selectedEdge;
    [SerializeField] bool advanced;
    ComboGraphCanvas canvas;
    ScrollView library, inspector;
    Label status;
    ObjectField assetField, characterField;
    string search = "";
    bool allSkills;
    readonly List<(SkillDefinition skill, ComboNodeKind kind, string category)> catalog = new();
    internal List<(SkillDefinition skill, ComboNodeKind kind, string category)> AvailableActions => catalog;
    internal IEnumerable<SkillComboStep> DraftSteps => draft != null ? draft.ComboSteps : Array.Empty<SkillComboStep>();
    internal SkillDefinition DraftIdentity => draft;
    bool Editable => draft?.IsComboGraph == true && !EditorApplication.isPlayingOrWillChangePlaymode;
    const string UiPath = "Assets/Scripts/Editor/ComboDesigner";

    [MenuItem("Tools/RB/Skills/Combo Setting Graph")]
    public static void Open() => Open(null, null);
    public static ComboSettingGraphEditorWindow Open(SkillDefinition graph, CharacterStats owner)
    {
        var w = GetWindow<ComboSettingGraphEditorWindow>();
        if ((graph != null && graph != w.source) || (owner != null && owner != w.character))
            if (w.ConfirmDraft()) { if(owner != null) w.character = owner; w.SetAssetConfirmed(graph != null ? graph : w.source); }
        w.Show(); return w;
    }
    [OnOpenAsset(1)]
    static bool OnOpenGraph(int id, int line)
    {
        if (EditorUtility.InstanceIDToObject(id) is not SkillDefinition { IsComboGraph: true } graph) return false;
        Open(graph, null); return true;
    }
    internal static void ApplyStyle(VisualElement element)
    {
        var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(UiPath + ".uss");
        if (sheet != null && !element.styleSheets.Contains(sheet)) element.styleSheets.Add(sheet);
    }
    void OnEnable()
    {
        titleContent = new GUIContent("Combo Designer"); minSize = new Vector2(1050, 600);
        Undo.undoRedoPerformed += OnUndo; EditorApplication.projectChanged += OnProjectChanged;
        EditorApplication.playModeStateChanged += OnPlayMode; BuildUi();
        if (source != null && draft == null) LoadDraft(); else RebuildGraph();
        canvas?.Frame();
    }
    void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndo; EditorApplication.projectChanged -= OnProjectChanged;
        EditorApplication.playModeStateChanged -= OnPlayMode; canvas?.CancelGesture();
    }
    void OnDestroy() { if (draft != null) DestroyImmediate(draft); }
    public override void SaveChanges() { if (SaveGraph()) base.SaveChanges(); }
    public override void DiscardChanges() { LoadDraft(); base.DiscardChanges(); }
    void OnUndo() { hasUnsavedChanges = draft != null && !SnapshotMatches(draftSnapshot, draft); RebuildGraph(); }
    void OnProjectChanged() { RefreshCatalog(); RebuildGraph(); }
    void OnPlayMode(PlayModeStateChange _) => RebuildGraph();

    void BuildUi()
    {
        var root = rootVisualElement; root.Clear();
        var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UiPath + ".uxml");
        if (tree == null) { root.Add(new Label("Combo Designer layout is importing. Reopen after compilation.")); return; }
        tree.CloneTree(root); ApplyStyle(root);
        var toolbar = new Toolbar(); root.Q("toolbarHost").Add(toolbar);
        characterField = new ObjectField("Character") { objectType = typeof(CharacterStats), allowSceneObjects = false, value = character }; characterField.AddToClassList("owner-field");
        characterField.RegisterValueChangedCallback(e => { if (!ConfirmDraft()) { SyncFields(); return; } character = e.newValue as CharacterStats; SetAssetConfirmed(character != null ? character.playerComboSkill : null); }); toolbar.Add(characterField);
        assetField = new ObjectField { objectType = typeof(SkillDefinition), allowSceneObjects = false, value = source }; assetField.AddToClassList("asset-field");
        assetField.RegisterValueChangedCallback(e => SetAsset(e.newValue as SkillDefinition)); toolbar.Add(assetField);
        toolbar.Add(new ToolbarButton(() => SaveGraph()) { text = "Save" });
        var menu = new ToolbarMenu { text = "Graph" };
        menu.menu.AppendAction("New", _ => NewGraph(false), _ => MenuState());
        menu.menu.AppendAction("From Linear", _ => NewGraph(true), _ => MenuState());
        menu.menu.AppendAction("Assign to Character", _ => Assign(), _ => MenuState());
        menu.menu.AppendAction("Revert", _ => { if (!hasUnsavedChanges || EditorUtility.DisplayDialog("Revert Combo Graph", "Discard this graph draft?", "Revert", "Cancel")) LoadDraft(); }, _ => MenuState()); toolbar.Add(menu);
        toolbar.Add(new ToolbarButton(() => canvas.Frame()) { text = "Frame All" });
        toolbar.Add(new ToolbarButton(() => { if(Editable) ApplyPositions(ComboGraphLayout.Arrange(draft), "Arrange Combo Graph"); }) { text = "Auto Arrange" });
        var outer = new TwoPaneSplitView(0, 220, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "combo-library-split" }; outer.AddToClassList("grow"); root.Q("bodyHost").Add(outer);
        var left = new VisualElement(); left.AddToClassList("library"); outer.Add(left); left.Add(Heading("ACTION LIBRARY"));
        var filter = new ToolbarSearchField(); filter.RegisterValueChangedCallback(e => { search = e.newValue; DrawCatalog(); }); left.Add(filter);
        var all = new Toggle("All project Skills"); all.RegisterValueChangedCallback(e => { allSkills = e.newValue; RefreshCatalog(); }); left.Add(all);
        library = new ScrollView(); library.AddToClassList("grow"); left.Add(library);
        var inner = new TwoPaneSplitView(1, 310, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "combo-details-split" }; outer.Add(inner);
        canvas = new ComboGraphCanvas(); inner.Add(canvas); inspector = new ScrollView(); inspector.AddToClassList("details"); inner.Add(inspector);
        canvas.Selected = (node, edge) => { selectedNode = node; selectedEdge = edge; DrawInspector(); };
        canvas.ConnectRequested = (from, to) => { if (Editable) ComboGraphConnectionWindow.Open(this, from, to); };
        canvas.Moved = p => ApplyPositions(p, "Move Combo Actions"); canvas.DeleteRequested = DeleteSelection;
        canvas.Rerouted = SetReroutePoints;
        canvas.RegisterCallback<DragUpdatedEvent>(e => { if (Editable && DragAndDrop.objectReferences.Any(o => o is SkillDefinition { IsCombo: false })) { DragAndDrop.visualMode = DragAndDropVisualMode.Copy; e.StopPropagation(); } });
        canvas.RegisterCallback<DragPerformEvent>(e => { if (!Editable) return; var p = canvas.FromView(canvas.WorldToLocal(e.mousePosition)); foreach (var s in DragAndDrop.objectReferences.OfType<SkillDefinition>().Where(s => !s.IsCombo)) { AddNode(s, ComboNodeKind.Skill, p); p += new Vector2(30, 30); } DragAndDrop.AcceptDrag(); e.StopPropagation(); });
        root.RegisterCallback<KeyDownEvent>(e => { if ((e.ctrlKey || e.commandKey) && e.keyCode == KeyCode.S) { SaveGraph(); e.StopPropagation(); } });
        status = root.Q<Label>("status"); RefreshCatalog();
    }
    DropdownMenuAction.Status MenuState() => EditorApplication.isPlayingOrWillChangePlaymode ? DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal;
    bool ConfirmDraft()
    {
        if (!hasUnsavedChanges) return true;
        int choice = EditorUtility.DisplayDialogComplex("Unsaved Combo Graph", "Save this graph before switching?", "Save", "Cancel", "Discard");
        return choice == 2 || (choice == 0 && SaveGraph());
    }
    public void SetAsset(SkillDefinition graph)
    {
        if (graph == source && draft != null) return;
        if (!ConfirmDraft()) { SyncFields(); return; } SetAssetConfirmed(graph);
    }
    void SetAssetConfirmed(SkillDefinition graph)
    {
        source = graph;
        if (character == null && source != null)
        {
            var owners = AssetDatabase.FindAssets("t:CharacterStats").Select(g => AssetDatabase.LoadAssetAtPath<CharacterStats>(AssetDatabase.GUIDToAssetPath(g))).Where(c => c != null && c.playerComboSkill == source).ToArray();
            if (owners.Length == 1) character = owners[0];
        }
        LoadDraft(); SyncFields(); RefreshCatalog(); canvas?.Frame();
    }
    void SyncFields() { assetField?.SetValueWithoutNotify(source); characterField?.SetValueWithoutNotify(character); }
    void LoadDraft()
    {
        if (draft != null) DestroyImmediate(draft); draft = source != null ? Instantiate(source) : null;
        if (draft != null) { draft.name = source.name; draft.hideFlags = HideFlags.HideAndDontSave; }
        sourceSnapshot = source != null ? EditorJsonUtility.ToJson(source) : null; draftSnapshot = draft != null ? EditorJsonUtility.ToJson(draft) : null;
        hasUnsavedChanges = false; selectedNode = selectedEdge = null; RebuildGraph();
    }
    public bool SaveGraph()
    {
        if (!Editable || source == null) return false;
        if (!SnapshotMatches(sourceSnapshot, source)) { SetStatus("Source changed outside this window. Draft retained; reload before saving.", false); return false; }
        if (!draft.ValidateComboGraph(character, out var reason)) { SetStatus(reason, false); return false; }
        Undo.RecordObject(source, "Save Combo Graph"); var flags = source.hideFlags;
        EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(draft), source); source.hideFlags = flags;
        EditorUtility.SetDirty(source); AssetDatabase.SaveAssetIfDirty(source); sourceSnapshot = EditorJsonUtility.ToJson(source); draftSnapshot = EditorJsonUtility.ToJson(draft);
        hasUnsavedChanges = false; Validate(); return true;
    }
    static bool SnapshotMatches(string snapshot, SkillDefinition data)
    {
        string current = EditorJsonUtility.ToJson(data);
        if (snapshot == current) return true;
        if (string.IsNullOrEmpty(snapshot)) return false;
        var old = Newtonsoft.Json.Linq.JObject.Parse(snapshot);
        var edges = (old["MonoBehaviour"] ?? old)["comboGraphEdges"] as Newtonsoft.Json.Linq.JArray;
        if (edges == null) return false;
        foreach (var edge in edges.OfType<Newtonsoft.Json.Linq.JObject>())
            if (edge["reroutePoints"] == null) edge["reroutePoints"] = new Newtonsoft.Json.Linq.JArray();
        return Newtonsoft.Json.Linq.JToken.DeepEquals(old, Newtonsoft.Json.Linq.JObject.Parse(current));
    }
    void Edit(string label, Action change, bool details = true)
    {
        if (!Editable) return; Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName(label); Undo.RecordObject(draft, label);
        change(); EditorUtility.SetDirty(draft); MarkChanged(); RebuildGraph(details);
    }
    void MarkChanged() { hasUnsavedChanges = true; saveChangesMessage = "Save changes to " + source.name + "?"; }
    void SetStatus(string message, bool good) { if(status == null) return; status.text = message; status.EnableInClassList("success", good); status.EnableInClassList("error", !good); }
    void Validate()
    {
        string reason = "Select a Combo Skill, or use Graph > New."; bool valid = draft != null && draft.ValidateComboGraph(character, out reason);
        if (valid) { var reachable = ComboGraphLayout.Reachable(draft); int unreachable = draft.ComboSteps.Count(s => !reachable.Contains(s.EntryId)); reason = $"{draft.ComboSteps.Count} actions · {draft.ComboGraphEdges.Count} connections" + (unreachable > 0 ? $" · {unreachable} unreachable actions" : " · Ready"); }
        SetStatus((EditorApplication.isPlayingOrWillChangePlaymode ? "Play Mode · Read only · " : hasUnsavedChanges ? "Unsaved · " : "") + reason, valid);
    }
    void RefreshCatalog()
    {
        catalog.Clear();
        if (character != null && !allSkills)
        {
            foreach (var attack in SkillHitboxCharacterSetup.CollectAttacks(null, character))
                if (attack.Skill != null && !attack.Skill.IsCombo && !catalog.Any(c => c.skill == attack.Skill)) catalog.Add((attack.Skill, attack.Category == "Skills" ? ComboNodeKind.Skill : ComboNodeKind.Melee, attack.Category));
        }
        else foreach (var guid in AssetDatabase.FindAssets("t:SkillDefinition")) { var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(guid)); if (skill != null && !skill.IsCombo) catalog.Add((skill, ComboNodeKind.Skill, "Skill")); }
        DrawCatalog();
    }
    void DrawCatalog()
    {
        if (library == null) return; library.Clear();
        foreach (var item in catalog.OrderBy(i => i.kind).ThenBy(i => ComboGraphCanvas.Name(i.skill)))
        {
            if ((ComboGraphCanvas.Name(item.skill) + item.skill.name).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var button = new Button(() => AddNode(item.skill, item.kind, canvas.Center)) { tooltip = AssetDatabase.GetAssetPath(item.skill) }; button.AddToClassList("action-button"); button.AddToClassList("row");
            if (item.skill.icon != null) { var icon = new Image { sprite = item.skill.icon }; icon.AddToClassList("icon"); button.Add(icon); }
            var label = new Label(item.kind + "\n" + ComboGraphCanvas.Name(item.skill)); label.AddToClassList("grow"); button.Add(label); button.SetEnabled(Editable); library.Add(button);
        }
    }
    SkillComboStep NewStep(SkillDefinition skill, ComboNodeKind kind, Vector2 position)
    {
        var step = new SkillComboStep(skill, Guid.NewGuid().ToString("N"), new Vector2(.65f,.95f), false) { graphKind = skill.UsesAerial ? ComboNodeKind.Skill : kind, graphPosition = position };
        ComboGraphAuthoring.AutoBindUpgrade(character, ref step); return step;
    }
    public void AddNode(SkillDefinition skill, ComboNodeKind kind, Vector2 position)
    {
        if (!Editable || skill == null || skill.IsCombo) return;
        while (draft.ComboSteps.Any(s => new Rect(s.graphPosition,new Vector2(260,160)).Overlaps(new Rect(position,new Vector2(260,160))))) position += new Vector2(0,190);
        var step = NewStep(skill,kind,position); selectedNode = step.EntryId; selectedEdge = null; Edit("Add Combo Action", () => draft.AddGraphStep(step));
    }
    internal bool ButtonAvailable(string from, string path, string excludingEdge, out string error)
    {
        error = "Choose a physical button."; if(string.IsNullOrWhiteSpace(path)) return false;
        string layout = InputControlPath.TryGetControlLayout(path); if(string.IsNullOrEmpty(layout) || !InputSystem.IsFirstLayoutBasedOnSecond(layout,"Button")) return false;
        var conflict = draft.ComboGraphEdges.FirstOrDefault(e => e != null && e.from == from && e.id != excludingEdge && (e.buttons ?? Array.Empty<string>()).Any(p => string.Equals(p?.Trim(),path.Trim(),StringComparison.OrdinalIgnoreCase)));
        if(conflict != null) { error = ComboGraphBindingPicker.Label(path) + " already leads to " + NodeName(conflict.to) + ". Edit that connection."; return false; }
        error = null; return true;
    }
    internal bool CreateConnection(string from, string to, SkillDefinition skill, ComboNodeKind kind, string button, out string error)
    {
        error = "Select a valid graph and destination.";
        if (!Editable || (from != ComboGraphEdge.Start && !draft.TryGetComboStep(from,out _,out _))) return false;
        bool newNode = to == null; if(newNode ? skill == null || skill.IsCombo : !draft.TryGetComboStep(to,out _,out _)) return false;
        var existing = newNode ? null : draft.ComboGraphEdges.FirstOrDefault(e => e != null && e.from == from && e.to == to);
        if(!ButtonAvailable(from,button,existing?.id,out error)) return false;
        var p = from == ComboGraphEdge.Start ? draft.comboGraphStartPosition : draft.ComboSteps.First(s => s.EntryId == from).graphPosition;
        var step = newNode ? NewStep(skill,kind,p + new Vector2(330,0)) : default;
        if(newNode) { while(draft.ComboSteps.Any(s => new Rect(s.graphPosition,new Vector2(260,160)).Overlaps(new Rect(step.graphPosition,new Vector2(260,160))))) step.graphPosition += new Vector2(0,190); to = step.EntryId; }
        var destination = to;
        Edit("Connect Combo Actions", () => { if(newNode) draft.AddGraphStep(step); if(existing != null) existing.buttons = (existing.buttons ?? Array.Empty<string>()).Append(button).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); else ComboGraphAuthoring.Connect(draft,from,destination,button); selectedNode = destination; selectedEdge = null; }); return true;
    }
    void ApplyPositions(Dictionary<string,Vector2> positions,string label)
    { Edit(label, () => { foreach(var p in positions) { if(p.Key == ComboGraphEdge.Start) draft.comboGraphStartPosition = p.Value; else if(draft.TryGetComboStep(p.Key,out var step,out int i)) { step.graphPosition = p.Value; draft.SetGraphStep(i,step); } } }); }
    internal void SetReroutePoints(string edgeId, Vector2[] points)
    {
        if (!Editable || points == null || points.Any(p => float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.x) || float.IsInfinity(p.y))) return;
        if (!draft.ComboGraphEdges.Any(e => e != null && e.id == edgeId)) return;
        Edit("Edit Connection Route", () => { draft.ComboGraphEdges.First(e => e != null && e.id == edgeId).reroutePoints = points.ToArray(); selectedNode = null; selectedEdge = edgeId; });
    }
    void DeleteSelection(string[] ids,string edge)
    { Edit("Delete Combo Selection", () => { foreach(var id in ids) if(id != ComboGraphEdge.Start) draft.RemoveGraphStep(id); if(edge != null) draft.RemoveGraphEdge(edge); selectedNode = selectedEdge = null; }); }
    void RebuildGraph(bool details = true)
    { if(canvas == null) return; canvas.Editable = Editable; canvas.Bind(draft,selectedNode,selectedEdge); if(details) DrawInspector(); DrawCatalog(); Validate(); }
    string NodeName(string id) => id == ComboGraphEdge.Start ? "Start" : draft.TryGetComboStep(id,out var step,out _) ? ComboGraphCanvas.Name(step.executionSkill) : "Missing action";
    static Label Heading(string text) { var label = new Label(text); label.AddToClassList("section-title"); return label; }
    static Label Note(string text) { var label = new Label(text); label.AddToClassList("muted"); return label; }
    void ChangeStep(string id, Func<SkillComboStep,SkillComboStep> update,bool details = true)
    { if(draft.TryGetComboStep(id,out var step,out int index)) Edit("Edit Combo Action", () => draft.SetGraphStep(index,update(step)),details); }

    void DrawInspector()
    {
        if(inspector == null) return; inspector.Unbind(); inspector.Clear(); inspector.SetEnabled(Editable); inspector.Add(Heading("DETAILS"));
        if(draft?.IsComboGraph != true) { inspector.Add(Note("Choose a graph to start designing.")); return; }
        if(selectedEdge != null)
        {
            var edge = draft.ComboGraphEdges.FirstOrDefault(e => e != null && e.id == selectedEdge); if(edge == null) return;
            inspector.Add(Heading(NodeName(edge.from) + " → " + NodeName(edge.to)));
            var targets = draft.ComboSteps.ToArray(); var target = new DropdownField("Next Action",targets.Select((s,i) => ComboGraphCanvas.Name(s.executionSkill) + " · " + (i+1)).ToList(),Mathf.Max(0,Array.FindIndex(targets,s => s.EntryId == edge.to)));
            target.RegisterValueChangedCallback(e => Edit("Change Destination", () => edge.to = targets[target.index].EntryId)); inspector.Add(target);
            DrawBindings(inspector,edge.buttons,v => Edit("Set Connection Buttons", () => { var current = draft.ComboGraphEdges.FirstOrDefault(e => e != null && e.id == edge.id); if(current != null) current.buttons = v; }),edge.from,edge.id);
            inspector.Add(Note("Double-click a wire to add a reroute point. Drag a point to route the wire; select it and press Delete to remove only that point."));
            var reset = new Button(() => SetReroutePoints(edge.id, Array.Empty<Vector2>())) { text = "Reset Route" };
            reset.SetEnabled(edge.reroutePoints?.Length > 0); inspector.Add(reset);
            inspector.Add(new Button(() => DeleteSelection(Array.Empty<string>(),edge.id)) { text = "Delete Connection" }); return;
        }
        if(selectedNode == ComboGraphEdge.Start) { inspector.Add(Heading("Start")); DrawOutgoing(ComboGraphEdge.Start); return; }
        if(!draft.TryGetComboStep(selectedNode,out var step,out int index)) { inspector.Add(Note("Select an action or connection. Use Add Next to build a path.")); return; }
        string id = step.EntryId; inspector.Add(Heading(ComboGraphCanvas.Name(step.executionSkill)));
        var asset = new ObjectField("Skill") { objectType = typeof(SkillDefinition),allowSceneObjects = false,value = step.executionSkill };
        asset.RegisterValueChangedCallback(e => { var skill = e.newValue as SkillDefinition; if(skill?.IsCombo == true) { asset.SetValueWithoutNotify(step.executionSkill); return; } ChangeStep(id,s => { s.executionSkill = skill; if(skill?.UsesAerial == true) s.graphKind = ComboNodeKind.Skill; ComboGraphAuthoring.AutoBindUpgrade(character,ref s); return s; }); }); inspector.Add(asset);
        var kind = new EnumField("Execution",step.graphKind); kind.SetEnabled(step.executionSkill?.UsesAerial != true); kind.RegisterValueChangedCallback(e => ChangeStep(id,s => { s.graphKind = (ComboNodeKind)e.newValue; return s; })); inspector.Add(kind);
        inspector.Add(Heading(step.executionSkill?.UsesAerial == true ? "CAST WINDOW" : "INPUT WINDOW"));
        var range = new MinMaxSlider(step.chainWindowN.x*100,step.chainWindowN.y*100,0,100);
        var row = new VisualElement(); row.AddToClassList("row");
        var open = new FloatField("Open %") { value = step.chainWindowN.x*100,isDelayed = true }; open.AddToClassList("grow");
        var close = new FloatField("Close %") { value = step.chainWindowN.y*100,isDelayed = true }; close.AddToClassList("grow");
        void Window(Vector2 percent) { percent.x = Mathf.Clamp(percent.x,0,100); percent.y = Mathf.Clamp(percent.y,percent.x,100); range.SetValueWithoutNotify(percent); open.SetValueWithoutNotify(percent.x); close.SetValueWithoutNotify(percent.y); ChangeStep(id,s => { s.chainWindowN = percent/100; return s; },false); }
        range.RegisterValueChangedCallback(e => Window(e.newValue)); open.RegisterValueChangedCallback(e => Window(new Vector2(e.newValue,close.value))); close.RegisterValueChangedCallback(e => Window(new Vector2(open.value,e.newValue)));
        int rangeUndoGroup = -1;
        range.RegisterCallback<PointerDownEvent>(_ => { Undo.IncrementCurrentGroup(); rangeUndoGroup = Undo.GetCurrentGroup(); }, TrickleDown.TrickleDown);
        range.RegisterCallback<PointerUpEvent>(_ => { if(rangeUndoGroup >= 0) Undo.CollapseUndoOperations(rangeUndoGroup); rangeUndoGroup = -1; }, TrickleDown.TrickleDown);
        inspector.Add(range); inspector.Add(open); inspector.Add(close);
        if(step.executionSkill?.UsesAerial == true) { inspector.Add(Heading("RELEASE BUTTON")); DrawBindings(inspector,step.graphReleaseButtons,v => ChangeStep(id,s => { s.graphReleaseButtons = v; return s; })); }
        var sources = ComboGraphAuthoring.UpgradeSources(character,step.executionSkill); var options = new List<string> { "No source" }; options.AddRange(sources.Select(s => s.label));
        var upgrades = new DropdownField("Upgrade Source",options,sources.FindIndex(s => s.slot == step.upgradeSlotId && s.option == step.upgradeOptionId)+1);
        upgrades.RegisterValueChangedCallback(e => ChangeStep(id,s => { int n = upgrades.index-1; s.upgradeSlotId = n >= 0 ? sources[n].slot : ""; s.upgradeOptionId = n >= 0 ? sources[n].option : ""; return s; })); inspector.Add(upgrades);
        if(character != null && !ComboGraphUpgradeResolver.TryResolve(character,step,out _,out var issue)) inspector.Add(new HelpBox(issue,HelpBoxMessageType.Error));
        var timeline = new Button(() => SkillAnimationVfxEditorWindow.OpenComboGraphNode(draft,id,character)) { text = "Open Timeline" }; timeline.AddToClassList("primary"); timeline.SetEnabled(step.executionSkill != null && character?.CharacterPrefab != null); inspector.Add(timeline);
        inspector.Add(Note("Timeline edits the shared Skill used by every node referencing it. Graph changes stay in this draft.")); DrawOutgoing(id);
        var foldout = new Foldout { text = "Advanced",value = advanced }; foldout.RegisterValueChangedCallback(e => advanced = e.newValue); inspector.Add(foldout);
        if(step.graphKind == ComboNodeKind.Melee)
        {
            var serialized = new SerializedObject(draft); var property = serialized.FindProperty("comboSteps").GetArrayElementAtIndex(index);
            foreach(var field in new[] { "graphMeleeType","dashWindowN","additionalDashWindowsN","iFrameWindowN","additionalIFrameWindowsN","playerParryEnabled","playerParryWindowsN","approachWindowN","approachMaxDistance","approachStopDistance" })
            { var input = new PropertyField(property.FindPropertyRelative(field)); input.Bind(serialized); input.RegisterCallback<SerializedPropertyChangeEvent>(_ => { MarkChanged(); Validate(); }); foldout.Add(input); }
        }
        foldout.Add(Note("Graph casts are free. Upgrades use the saved source even when it is not equipped."));
        foldout.Add(new Button(() => DeleteSelection(new[] { id },null)) { text = "Delete Action" });
    }
    void DrawOutgoing(string from)
    {
        inspector.Add(Heading("NEXT ACTIONS"));
        foreach(var edge in draft.ComboGraphEdges.Where(e => e != null && e.from == from))
        { var id = edge.id; var button = new Button(() => { selectedNode = null; selectedEdge = id; RebuildGraph(); }) { text = ComboGraphBindingPicker.Labels(edge.buttons) + " → " + NodeName(edge.to) }; button.AddToClassList("action-button"); inspector.Add(button); }
        inspector.Add(new Button(() => ComboGraphConnectionWindow.Open(this,from,null)) { text = "+ Add Next" });
    }
    void DrawBindings(VisualElement parent,string[] paths,Action<string[]> apply,string from = null,string edgeId = null)
    {
        var values = paths ?? Array.Empty<string>(); var identity = draft;
        void Pick(int index) { ComboGraphBindingPicker.Open(path => { if(this == null || !Editable || draft != identity) return; if(from != null && !ButtonAvailable(from,path,edgeId,out var error)) { SetStatus(error,false); return; } var result = values.ToList(); if(index < 0) result.Add(path); else result[index] = path; apply(result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()); }); }
        for(int i = 0; i < values.Length; i++)
        { int index = i; var row = new VisualElement(); row.AddToClassList("row"); var button = new Button(() => Pick(index)) { text = ComboGraphBindingPicker.Label(values[i]),tooltip = values[i] }; button.AddToClassList("binding"); row.Add(button); row.Add(new Button(() => apply(values.Where((_,n) => n != index).ToArray())) { text = "−" }); parent.Add(row); }
        parent.Add(new Button(() => Pick(-1)) { text = values.Length == 0 ? "Choose Button" : "+ Alternative Button" });
    }
    void NewGraph(bool fromLinear)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) return;
        if(fromLinear && (source == null || !source.IsCombo || source.IsComboGraph)) { SetStatus("Select a Linear Combo asset first.",false); return; }
        if(!ConfirmDraft()) return;
        string path = EditorUtility.SaveFilePanelInProject("Create Combo Graph","PlayerCombo_Graph","asset","Choose a location.");
        if(!string.IsNullOrEmpty(path)) SetAssetConfirmed(ComboGraphAuthoring.CreateGraph(path,fromLinear ? source : null));
    }
    void Assign()
    { if(character == null || !SaveGraph()) return; Undo.RecordObject(character,"Assign Player Combo Graph"); character.playerComboSkill = source; EditorUtility.SetDirty(character); AssetDatabase.SaveAssetIfDirty(character); }
}
