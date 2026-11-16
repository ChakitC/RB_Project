using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public sealed partial class MeleeSkillIntegrationTests
{
    ComboSettingGraphEditorWindow Designer(SkillDefinition graph)
    {
        var window = Track(ScriptableObject.CreateInstance<ComboSettingGraphEditorWindow>());
        window.SetAsset(graph); return window;
    }
    SkillDefinition DesignerDraft(ComboSettingGraphEditorWindow window) => (SkillDefinition)typeof(ComboSettingGraphEditorWindow).GetField("draft", Hidden).GetValue(window);

    [Test]
    public void GraphDesignerConnectionIsAtomicAndUndoRestoresBothCollections()
    {
        var graph = MakeGraph(); var window = Designer(graph); var draft = DesignerDraft(window);
        int nodes = draft.ComboSteps.Count, edges = draft.ComboGraphEdges.Count;
        Assert.That(window.CreateConnection("step-0",null,MakeSkill(),ComboNodeKind.Skill,null,out _),Is.False);
        Assert.That(window.CreateConnection("step-0",null,MakeSkill(),ComboNodeKind.Skill,"<Mouse>/leftButton",out _),Is.False);
        Assert.That(draft.ComboSteps.Count,Is.EqualTo(nodes)); Assert.That(draft.ComboGraphEdges.Count,Is.EqualTo(edges));
        Assert.That(window.CreateConnection("step-0",null,MakeSkill(),ComboNodeKind.Skill,"<Keyboard>/q",out var error),Is.True,error);
        Undo.FlushUndoRecordObjects();
        Assert.That(draft.ComboSteps.Count,Is.EqualTo(nodes+1)); Assert.That(draft.ComboGraphEdges.Count,Is.EqualTo(edges+1));
        Assert.That(graph.ComboSteps.Count,Is.EqualTo(nodes));
        Undo.PerformUndo(); Assert.That(draft.ComboSteps.Count,Is.EqualTo(nodes)); Assert.That(draft.ComboGraphEdges.Count,Is.EqualTo(edges));
        Undo.PerformRedo(); Assert.That(draft.ComboSteps.Count,Is.EqualTo(nodes+1)); Assert.That(draft.ComboGraphEdges.Count,Is.EqualTo(edges+1));
        Assert.That(draft.ComboSteps.Last().chainWindowN,Is.EqualTo(new Vector2(.65f,.95f)));
        window.DiscardChanges();
    }

    [Test]
    public void GraphDesignerExistingDestinationAddsAlternativeWithoutChangingIds()
    {
        var window = Designer(MakeGraph()); var draft = DesignerDraft(window);
        var edge = draft.ComboGraphEdges.First(e => e.from == "step-0" && e.to == "step-1"); string id = edge.id;
        int count = draft.ComboGraphEdges.Count;
        Assert.That(window.CreateConnection("step-0","step-1",null,ComboNodeKind.Melee,"<Keyboard>/q",out _),Is.True);
        Assert.That(draft.ComboGraphEdges.Count,Is.EqualTo(count)); Assert.That(edge.id,Is.EqualTo(id));
        CollectionAssert.AreEqual(new[] { "<Mouse>/leftButton","<Keyboard>/q" },edge.buttons);
        Assert.That(window.CreateConnection("step-0","step-2",null,ComboNodeKind.Melee,"<Keyboard>/q",out _),Is.False);
        window.DiscardChanges();
    }

    [Test]
    public void GraphDesignerLayoutHandlesCyclesAndUnreachableWithoutMutatingGameplay()
    {
        var graph = MakeGraph(); ComboGraphAuthoring.Connect(graph,"step-1","step-0","<Keyboard>/q");
        graph.AddGraphStep(new SkillComboStep(MakeSkill(),"isolated",new Vector2(.4f,.9f),false));
        string before = EditorJsonUtility.ToJson(graph);
        var a = ComboGraphLayout.Arrange(graph); var b = ComboGraphLayout.Arrange(graph);
        Assert.That(a.Count,Is.EqualTo(5)); CollectionAssert.AreEquivalent(a,b);
        Assert.That(ComboGraphLayout.Reachable(graph),Does.Not.Contain("isolated"));
        var boxes = a.Values.Select(p => new Rect(p,new Vector2(250,150))).ToArray();
        for(int i=0;i<boxes.Length;i++) for(int j=i+1;j<boxes.Length;j++) Assert.That(boxes[i].Overlaps(boxes[j]),Is.False);
        Assert.That(EditorJsonUtility.ToJson(graph),Is.EqualTo(before));
    }

    [Test]
    public void GraphDesignerCurvePickingCoversForwardBackwardAndSelfLoops()
    {
        foreach(var end in new[] { new Vector2(600,130),new Vector2(0,300),new Vector2(0,72) })
        {
            var curve = ComboGraphCanvas.Curve(new Vector2(250,72),end);
            Assert.That(ComboGraphCanvas.Point(curve,0),Is.EqualTo(new Vector2(250,72)));
            Assert.That(ComboGraphCanvas.Point(curve,1),Is.EqualTo(end));
            Assert.That(ComboGraphCanvas.Distance(ComboGraphCanvas.Point(curve,.5f),curve),Is.LessThan(.01f));
            Assert.That(ComboGraphCanvas.Distance(new Vector2(3000,3000),curve),Is.GreaterThan(100));
        }
        var canvas = new ComboGraphCanvas(); var p = new Vector2(-150,920);
        Assert.That(Vector2.Distance(canvas.FromView(canvas.ToView(p)),p),Is.LessThan(.001f));
    }

    [Test]
    public void GraphDesignerDeletesOnlyIncidentEdgesAndUndoRestoresThem()
    {
        var window = Designer(MakeGraph()); var draft = DesignerDraft(window); string original = EditorJsonUtility.ToJson(draft);
        typeof(ComboSettingGraphEditorWindow).GetMethod("DeleteSelection",Hidden).Invoke(window,new object[] { new[] { "step-2",ComboGraphEdge.Start },null });
        Undo.FlushUndoRecordObjects(); Assert.That(draft.ComboSteps.Count,Is.EqualTo(2));
        Assert.That(draft.ComboGraphEdges.All(e => e.from != "step-2" && e.to != "step-2"),Is.True);
        Assert.That(draft.ComboGraphEdges.Any(e => e.from == ComboGraphEdge.Start),Is.True);
        Undo.PerformUndo(); Assert.That(EditorJsonUtility.ToJson(draft),Is.EqualTo(original)); window.DiscardChanges();
    }

    [Test]
    public void GraphDesignerSaveReloadKeepsIdsAndReferences()
    {
        var graph = MakeGraph(); string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Tests/ComboDesignerTest.asset");
        AssetDatabase.CreateAsset(graph,path);
        var window = Designer(graph);
        try
        {
            var legacy = Newtonsoft.Json.Linq.JObject.Parse(EditorJsonUtility.ToJson(graph));
            foreach(var edge in legacy["MonoBehaviour"]["comboGraphEdges"].OfType<Newtonsoft.Json.Linq.JObject>()) edge.Remove("reroutePoints");
            typeof(ComboSettingGraphEditorWindow).GetField("sourceSnapshot",Hidden).SetValue(window,Newtonsoft.Json.JsonConvert.SerializeObject(legacy,new Newtonsoft.Json.JsonSerializerSettings { FloatFormatHandling=Newtonsoft.Json.FloatFormatHandling.Symbol }));
            var draft = DesignerDraft(window);
            Assert.That(window.CreateConnection("step-1","step-0",null,ComboNodeKind.Melee,"<Keyboard>/q",out _),Is.True);
            var ids = draft.ComboSteps.Select(s => s.EntryId).ToArray(); var edges = draft.ComboGraphEdges.Select(e => e.id).ToArray();
            var points = new[] { new Vector2(400,-80), new Vector2(600,220) };
            window.SetReroutePoints(edges[0],points);
            Assert.That(window.SaveGraph(),Is.True); window.DiscardChanges(); draft = DesignerDraft(window);
            CollectionAssert.AreEqual(ids,draft.ComboSteps.Select(s => s.EntryId)); CollectionAssert.AreEqual(edges,draft.ComboGraphEdges.Select(e => e.id));
            Assert.That(draft.ComboSteps[0].executionSkill,Is.SameAs(graph.ComboSteps[0].executionSkill));
            CollectionAssert.AreEqual(points,draft.ComboGraphEdges[0].reroutePoints);
            CollectionAssert.AreEqual(points,AssetDatabase.LoadAssetAtPath<SkillDefinition>(path).ComboGraphEdges[0].reroutePoints);
        }
        finally { window.DiscardChanges(); AssetDatabase.DeleteAsset(path); }
    }

    [Test]
    public void GraphDesignerButtonNamesAndPhysicalPathsDoNotDependOnDeviceInstance()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>(); var mouse = InputSystem.AddDevice<Mouse>(); var pad = InputSystem.AddDevice<Gamepad>();
        try
        {
            Assert.That(ComboGraphBindingPicker.CanonicalPath(keyboard.eKey),Is.EqualTo("<Keyboard>/e"));
            Assert.That(ComboGraphBindingPicker.CanonicalPath(mouse.leftButton),Is.EqualTo("<Mouse>/leftButton"));
            Assert.That(ComboGraphBindingPicker.CanonicalPath(pad.buttonSouth),Is.EqualTo("<Gamepad>/buttonSouth"));
            Assert.That(ComboGraphBindingPicker.Label("<Mouse>/leftButton"),Is.EqualTo("Left Mouse"));
            var paths = ComboGraphBindingPicker.Paths().ToArray(); Assert.That(paths,Does.Contain("<Keyboard>/e")); Assert.That(paths,Does.Contain("<Gamepad>/dpad/up"));
            Assert.That(paths,Does.Not.Contain("<Gamepad>/leftStick"));
        }
        finally { InputSystem.RemoveDevice(keyboard); InputSystem.RemoveDevice(mouse); InputSystem.RemoveDevice(pad); }
    }

    [Test]
    public void GraphDesignerListenRequiresFreshPressAndDisposesOnFocusLoss()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var picker = Track(ScriptableObject.CreateInstance<ComboGraphBindingPicker>());
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        void Press(float value) { InputSystem.QueueStateEvent(keyboard,value > 0 ? new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.E) : new UnityEngine.InputSystem.LowLevel.KeyboardState()); InputSystem.Update(); }
        void Invoke(string name) => typeof(ComboGraphBindingPicker).GetMethod(name,flags).Invoke(picker,null);
        InputActionRebindingExtensions.RebindingOperation Operation() => (InputActionRebindingExtensions.RebindingOperation)typeof(ComboGraphBindingPicker).GetField("operation",flags).GetValue(picker);
        try
        {
            Press(1); Invoke("BeginListen"); Press(1);
            Assert.That(Operation().completed,Is.False,"Held button must not bind.");
            Press(0); Invoke("Tick"); Press(1);
            Assert.That(Operation().completed,Is.True,"A fresh press must complete capture in Edit Mode.");
            Invoke("OnLostFocus"); Assert.That(Operation(),Is.Null);
            Press(0); Invoke("BeginListen");
            InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape)); InputSystem.Update();
            Assert.That(Operation().canceled,Is.True);
        }
        finally { Invoke("OnLostFocus"); InputSystem.RemoveDevice(keyboard); }
    }

    [TestCase(1050,600)]
    [TestCase(1440,900)]
    [TestCase(1920,1080)]
    public void GraphDesignerLayoutAndPointerDragAtSupportedSizes(int width,int height)
    {
        var graph = MakeGraph(); var positions = ComboGraphLayout.Arrange(graph);
        graph.comboGraphStartPosition = positions[ComboGraphEdge.Start];
        for(int i=0;i<graph.ComboSteps.Count;i++) { var s=graph.ComboSteps[i]; s.graphPosition=positions[s.EntryId]; graph.SetGraphStep(i,s); }
        var window = Designer(graph); var draft = DesignerDraft(window);
        var canvas = (ComboGraphCanvas)typeof(ComboSettingGraphEditorWindow).GetField("canvas",Hidden).GetValue(window);
        // Reproduce opening/domain reload: framing happens before the panel has a layout.
        canvas.Frame();
        AssertFiniteView(canvas);
        try
        {
            window.Show(); window.position = new Rect(80,80,width,height);
            var panel = canvas.panel;
            var validate = panel.GetType().GetMethod("ValidateLayout",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            validate.Invoke(panel,null); validate.Invoke(panel,null);
            AssertFiniteView(canvas);
            Assert.That((bool)typeof(ComboGraphCanvas).GetField("framePending",Hidden).GetValue(canvas),Is.False,"The first valid layout completes the deferred frame request.");
            Assert.That(canvas.worldBound.width,Is.GreaterThan(230)); Assert.That(canvas.worldBound.height,Is.GreaterThan(400));
            var zoomPoint = canvas.worldBound.center; var anchor = canvas.FromView(canvas.WorldToLocal(zoomPoint));
            using(var wheel = WheelEvent.GetPooled(new Event { type=EventType.ScrollWheel,delta=new Vector2(0,-3),mousePosition=zoomPoint })) canvas.SendEvent(wheel);
            validate.Invoke(panel,null);
            Assert.That(Vector2.Distance(canvas.FromView(canvas.WorldToLocal(zoomPoint)),anchor),Is.LessThan(.01f),"Cursor anchor stays fixed while zooming.");
            var card = canvas.Query<VisualElement>(className:"card").ToList().First(e => (string)e.userData == "step-0");
            var start = card.worldBound.position + new Vector2(40,30); var end = start + new Vector2(50,35);
            var original = draft.ComboSteps[0].graphPosition;
            void Down() { using(var e = PointerDownEvent.GetPooled(new Event { type=EventType.MouseDown,button=0,mousePosition=start })) card.SendEvent(e); }
            void Move() { using(var e = PointerMoveEvent.GetPooled(new Event { type=EventType.MouseDrag,button=0,mousePosition=end })) canvas.SendEvent(e); }
            Down();
            Assert.That((int)typeof(ComboGraphCanvas).GetField("gesture",Hidden).GetValue(canvas),Is.EqualTo(2),"Pointer-down must begin the node gesture.");
            Move();
            Assert.That(draft.ComboSteps[0].graphPosition,Is.EqualTo(original),"Dragging is a preview until release.");
            using(var e = KeyDownEvent.GetPooled(new Event { type=EventType.KeyDown,keyCode=KeyCode.Escape })) canvas.SendEvent(e);
            Assert.That(draft.ComboSteps[0].graphPosition,Is.EqualTo(original));
            Down();
            Assert.That((int)typeof(ComboGraphCanvas).GetField("gesture",Hidden).GetValue(canvas),Is.EqualTo(2),"A second gesture starts after Escape.");
            Move();
            Assert.That((int)typeof(ComboGraphCanvas).GetField("gesture",Hidden).GetValue(canvas),Is.EqualTo(2),"Move must retain pointer capture.");
            using(var e = PointerUpEvent.GetPooled(new Event { type=EventType.MouseUp,button=0,mousePosition=end })) canvas.SendEvent(e);
            Undo.FlushUndoRecordObjects();
            Assert.That(Vector2.Distance(draft.ComboSteps[0].graphPosition,original),Is.GreaterThan(10));
            Undo.PerformUndo(); Assert.That(draft.ComboSteps[0].graphPosition,Is.EqualTo(original));
            validate.Invoke(panel,null);
            var sourceCard = canvas.Query<VisualElement>(className:"card").ToList().First(e => (string)e.userData == "step-0");
            var targetCard = canvas.Query<VisualElement>(className:"card").ToList().First(e => (string)e.userData == "step-1");
            var port = sourceCard.Q<VisualElement>(className:"port-out");
            string requestedFrom = null, requestedTo = null;
            canvas.ConnectRequested = (from,to) => { requestedFrom = from; requestedTo = to; };
            using(var e = PointerDownEvent.GetPooled(new Event { type=EventType.MouseDown,button=0,mousePosition=port.worldBound.center })) port.SendEvent(e);
            using(var e = PointerMoveEvent.GetPooled(new Event { type=EventType.MouseDrag,button=0,mousePosition=targetCard.worldBound.center })) canvas.SendEvent(e);
            using(var e = PointerUpEvent.GetPooled(new Event { type=EventType.MouseUp,button=0,mousePosition=targetCard.worldBound.center })) canvas.SendEvent(e);
            Assert.That(requestedFrom,Is.EqualTo("step-0")); Assert.That(requestedTo,Is.EqualTo("step-1"));

            // Pan also works when a label/button is underneath the mouse, without clicking it.
            string beforePan = EditorJsonUtility.ToJson(draft);
            var label = canvas.Q<Button>(className:"edge-label");
            var panStart = label.worldBound.center; var panDelta = new Vector2(35,25);
            var oldOrigin = canvas.ToView(Vector2.zero); int clicks = 0; label.clicked += () => clicks++;
            using(var e = PointerDownEvent.GetPooled(new Event { type=EventType.MouseDown,button=2,mousePosition=panStart })) label.SendEvent(e);
            using(var e = PointerMoveEvent.GetPooled(new Event { type=EventType.MouseDrag,button=2,mousePosition=panStart+panDelta })) canvas.SendEvent(e);
            using(var e = PointerUpEvent.GetPooled(new Event { type=EventType.MouseUp,button=2,mousePosition=panStart+panDelta })) canvas.SendEvent(e);
            Assert.That(Vector2.Distance(canvas.ToView(Vector2.zero),oldOrigin+panDelta),Is.LessThan(.01f));
            Assert.That(clicks,Is.Zero); Assert.That(EditorJsonUtility.ToJson(draft),Is.EqualTo(beforePan));
            AssertFiniteView(canvas);
        }
        finally
        {
            // DestroyImmediate alone leaves the native host and its callbacks alive.
            window.DiscardChanges();
            window.Close();
        }
    }

    [Test]
    public void GraphDesignerFramingBeforeLayoutDoesNotPoisonConnections()
    {
        var graph = MakeGraph(); string before = EditorJsonUtility.ToJson(graph);
        var canvas = new ComboGraphCanvas(); canvas.Bind(graph,null,null);
        canvas.Frame(); AssertFiniteView(canvas);
        canvas.Frame(true); AssertFiniteView(canvas);
        Assert.That(EditorJsonUtility.ToJson(graph),Is.EqualTo(before));
    }

    static void AssertFiniteView(ComboGraphCanvas canvas)
    {
        void Finite(Vector2 point) { Assert.That(float.IsNaN(point.x)||float.IsNaN(point.y)||float.IsInfinity(point.x)||float.IsInfinity(point.y),Is.False,"Canvas coordinates must remain finite before and after layout."); }
        Finite(canvas.ToView(Vector2.zero)); Finite(canvas.FromView(Vector2.one));
        var curves = (Dictionary<string,Vector2[][]>)typeof(ComboGraphCanvas).GetField("curves",Hidden).GetValue(canvas);
        Assert.That(curves.Count,Is.GreaterThan(0));
        foreach(var route in curves.Values) foreach(var curve in route) foreach(var point in curve) Finite(canvas.ToView(point));
    }

    [Test]
    public void GraphDesignerReroutesPreserveTheConnectionAndUndoAsOneEdit()
    {
        var graph = MakeGraph(); var window = Designer(graph); var draft = DesignerDraft(window);
        var edge = draft.ComboGraphEdges[0]; string id = edge.id, from = edge.from, to = edge.to;
        var buttons = edge.buttons.ToArray(); var positions = draft.ComboSteps.Select(s => s.graphPosition).ToArray();
        var points = new[] { new Vector2(410,-50), new Vector2(550,200) };
        window.SetReroutePoints(id,points); Undo.FlushUndoRecordObjects();
        Assert.That(draft.ComboGraphEdges[0].reroutePoints,Is.EqualTo(points));
        Assert.That(graph.ComboGraphEdges[0].reroutePoints,Is.Empty,"Editing the draft must not write the source.");
        Undo.PerformUndo(); Assert.That(draft.ComboGraphEdges[0].reroutePoints,Is.Empty);
        Undo.PerformRedo(); Assert.That(draft.ComboGraphEdges[0].reroutePoints,Is.EqualTo(points));
        edge = draft.ComboGraphEdges[0]; Assert.That(edge.id,Is.EqualTo(id)); Assert.That(edge.from,Is.EqualTo(from)); Assert.That(edge.to,Is.EqualTo(to));
        CollectionAssert.AreEqual(buttons,edge.buttons); CollectionAssert.AreEqual(positions,draft.ComboSteps.Select(s => s.graphPosition));
        window.SetReroutePoints(id,Array.Empty<Vector2>()); Assert.That(draft.ComboGraphEdges[0].reroutePoints,Is.Empty);
        window.DiscardChanges();
    }

    [Test]
    public void GraphDesignerLegacySnapshotStillRejectsExternalRouteChanges()
    {
        var graph = MakeGraph(); var window = Designer(graph);
        var legacy = Newtonsoft.Json.Linq.JObject.Parse(EditorJsonUtility.ToJson(graph));
        foreach(var edge in legacy["MonoBehaviour"]["comboGraphEdges"].OfType<Newtonsoft.Json.Linq.JObject>()) edge.Remove("reroutePoints");
        typeof(ComboSettingGraphEditorWindow).GetField("sourceSnapshot",Hidden).SetValue(window,Newtonsoft.Json.JsonConvert.SerializeObject(legacy,new Newtonsoft.Json.JsonSerializerSettings { FloatFormatHandling=Newtonsoft.Json.FloatFormatHandling.Symbol }));
        graph.ComboGraphEdges[0].reroutePoints = new[] { new Vector2(400,100) };
        Assert.That(window.SaveGraph(),Is.False,"New route edits outside the window must still be detected.");
        window.DiscardChanges();
    }

    [Test]
    public void GraphDesignerRoutedCurvesPassThroughEveryOrderedPoint()
    {
        var start = new Vector2(250,72); var end = new Vector2(900,200);
        var points = new[] { new Vector2(400,-80),new Vector2(700,-80),new Vector2(750,200) };
        var route = ComboGraphCanvas.Route(start,end,points);
        Assert.That(route.Length,Is.EqualTo(points.Length+1));
        Assert.That(route[0][0],Is.EqualTo(start)); Assert.That(route.Last()[3],Is.EqualTo(end));
        for(int i=0;i<points.Length;i++)
        { Assert.That(route[i][3],Is.EqualTo(points[i])); Assert.That(route[i+1][0],Is.EqualTo(points[i])); }
        CollectionAssert.AreEqual(ComboGraphCanvas.Curve(start,end),ComboGraphCanvas.Route(start,end,null)[0]);
    }

    [TestCase(1050,600)]
    [TestCase(1440,900)]
    [TestCase(1920,1080)]
    public void GraphDesignerReroutePointerGesturesInsertMoveCancelAndRemove(int width,int height)
    {
        var graph = MakeGraph(); var arranged = ComboGraphLayout.Arrange(graph);
        graph.comboGraphStartPosition = arranged[ComboGraphEdge.Start];
        for(int i=0;i<graph.ComboSteps.Count;i++) { var s=graph.ComboSteps[i]; s.graphPosition=arranged[s.EntryId]; graph.SetGraphStep(i,s); }
        var window = Designer(graph);
        try
        {
            window.Show(); window.position = new Rect(80,80,width,height);
            var draft = DesignerDraft(window); string edgeId = draft.ComboGraphEdges[0].id;
            var canvas = (ComboGraphCanvas)typeof(ComboSettingGraphEditorWindow).GetField("canvas",Hidden).GetValue(window);
            var validate = canvas.panel.GetType().GetMethod("ValidateLayout",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            void Layout() { validate.Invoke(canvas.panel,null); validate.Invoke(canvas.panel,null); }
            Vector2[][] Curves() => ((Dictionary<string,Vector2[][]>)typeof(ComboGraphCanvas).GetField("curves",Hidden).GetValue(canvas))[edgeId];
            ComboGraphEdge Edge() => draft.ComboGraphEdges.First(e => e.id == edgeId);
            void Press(VisualElement target,Vector2 point,int count=1)
            { using(var e = PointerDownEvent.GetPooled(new Event { type=EventType.MouseDown,button=0,clickCount=count,mousePosition=point })) target.SendEvent(e); }
            void Move(Vector2 point)
            { using(var e = PointerMoveEvent.GetPooled(new Event { type=EventType.MouseDrag,button=0,mousePosition=point })) canvas.SendEvent(e); }
            void Release(Vector2 point)
            { using(var e = PointerUpEvent.GetPooled(new Event { type=EventType.MouseUp,button=0,mousePosition=point })) canvas.SendEvent(e); }
            void Key(KeyCode key)
            { using(var e = KeyDownEvent.GetPooled(new Event { type=EventType.KeyDown,keyCode=key })) canvas.SendEvent(e); }
            Layout(); canvas.Frame(); Layout();
            var insert = canvas.LocalToWorld(canvas.ToView(ComboGraphCanvas.Point(Curves()[0],.25f)));
            Press(canvas,insert,2); Release(insert); Layout();
            Assert.That(Edge().reroutePoints.Length,Is.EqualTo(1)); Assert.That(Curves().Length,Is.EqualTo(2));
            var handle = canvas.Q<VisualElement>(className:"reroute-point"); var start = handle.worldBound.center; var end = start + new Vector2(-15,-80);
            var original = Edge().reroutePoints[0]; Press(handle,start); Move(end);
            Assert.That(Edge().reroutePoints[0],Is.EqualTo(original),"Movement previews until release.");
            Key(KeyCode.Escape); Layout(); Assert.That(Edge().reroutePoints[0],Is.EqualTo(original));
            Press(handle,start); Move(end); Release(end); Undo.FlushUndoRecordObjects();
            Assert.That(Vector2.Distance(Edge().reroutePoints[0],original),Is.GreaterThan(20));
            Undo.PerformUndo(); Assert.That(Edge().reroutePoints[0],Is.EqualTo(original));
            Undo.PerformRedo(); Layout(); AssertFiniteView(canvas);
            // Insert on the final segment: ordering must follow the route, not append arbitrarily.
            var visiblePoints = Enumerable.Range(2,7).Select(i => canvas.LocalToWorld(canvas.ToView(ComboGraphCanvas.Point(Curves().Last(),i/10f))))
                .Where(p => canvas.panel.Pick(p) == canvas).ToArray();
            Assert.That(visiblePoints,Is.Not.Empty,"The routed connection must expose a clickable wire segment.");
            var second = visiblePoints[visiblePoints.Length/2];
            Press(canvas,second,2); Release(second); Layout(); Assert.That(Edge().reroutePoints.Length,Is.EqualTo(2));
            int edges = draft.ComboGraphEdges.Count; Key(KeyCode.Delete); Undo.FlushUndoRecordObjects();
            Assert.That(Edge().reroutePoints.Length,Is.EqualTo(1)); Assert.That(draft.ComboGraphEdges.Count,Is.EqualTo(edges));
            Undo.PerformUndo(); Assert.That(Edge().reroutePoints.Length,Is.EqualTo(2));
            Layout(); canvas.Editable=false; var before = Edge().reroutePoints.ToArray();
            handle = canvas.Q<VisualElement>(className:"reroute-point"); start = handle.worldBound.center;
            Press(handle,start); Move(start+new Vector2(80,0)); Release(start+new Vector2(80,0)); Key(KeyCode.Delete);
            CollectionAssert.AreEqual(before,Edge().reroutePoints,"Read-only mode must not edit routes.");
        }
        finally { window.DiscardChanges(); window.Close(); }
    }
}
