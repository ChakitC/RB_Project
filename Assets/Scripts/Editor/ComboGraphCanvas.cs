using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

internal sealed class ComboGraphCanvas : VisualElement
{
    readonly VisualElement world = new();
    readonly VisualElement marquee = new();
    readonly Dictionary<string, VisualElement> cards = new();
    readonly Dictionary<string, Vector2> positions = new();
    readonly Dictionary<string, Button> labels = new();
    readonly Dictionary<string, Vector2[][]> curves = new();
    readonly Dictionary<string, List<Vector2>> reroutes = new();
    readonly Dictionary<(string edge, int index), VisualElement> handles = new();
    readonly HashSet<string> selection = new();
    Dictionary<string, Vector2> dragStart;
    Vector2[] rerouteDragStart;
    string dragEdge;
    int selectedPoint = -1;
    SkillDefinition graph;
    Vector2 pan = new(30, 40), down, originalPan, cursor;
    float zoom = 1;
    int gesture, pointer = -1;
    bool space, additive, framePending, frameSelection;
    string connecting, selectedEdge;
    public bool Editable { get; set; }
    public Action<string, string> Selected;
    public Action<string, string> ConnectRequested;
    public Action<Dictionary<string, Vector2>> Moved;
    public Action<string, Vector2[]> Rerouted;
    public Action<string[], string> DeleteRequested;
    public Vector2 Center => FromView(contentRect.center);
    public Vector2 FromView(Vector2 point) => (point - pan) / zoom;
    public Vector2 ToView(Vector2 point) => point * zoom + pan;

    public ComboGraphCanvas()
    {
        AddToClassList("canvas"); focusable = true;
        world.AddToClassList("canvas-world"); Add(world);
        marquee.AddToClassList("marquee"); marquee.pickingMode = PickingMode.Ignore; marquee.style.display = DisplayStyle.None; Add(marquee);
        var hint = new Label("Wheel: zoom · Middle / Space + drag: pan · Double-click wire: add point · Delete: remove selection") { pickingMode = PickingMode.Ignore };
        hint.AddToClassList("canvas-hint"); Add(hint);
        generateVisualContent += Draw;
        RegisterCallback<GeometryChangedEvent>(_ => { if (framePending) Frame(frameSelection); });
        RegisterCallback<WheelEvent>(e =>
        {
            var point = this.WorldToLocal(e.mousePosition); var anchor = FromView(point);
            if (!Finite(point) || !Finite(e.delta.y)) return;
            zoom = Mathf.Clamp(zoom * Mathf.Pow(1.08f, -e.delta.y), .25f, 2f);
            pan = point - anchor * zoom; UpdateView(); e.StopPropagation();
        });
        RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
        RegisterCallback<PointerMoveEvent>(Move);
        RegisterCallback<PointerUpEvent>(Up);
        RegisterCallback<PointerCaptureOutEvent>(_ => { if (gesture != 0) CancelGesture(); });
        RegisterCallback<KeyDownEvent>(e =>
        {
            if (IsControl(e.target as VisualElement)) return;
            if (e.keyCode == KeyCode.Space) { space = true; e.StopPropagation(); }
            if (e.keyCode == KeyCode.Escape) { CancelGesture(); e.StopPropagation(); }
            if (e.keyCode == KeyCode.F) { Frame(true); e.StopPropagation(); }
            if (Editable && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
            {
                if (selectedPoint >= 0 && selectedEdge != null && reroutes.TryGetValue(selectedEdge, out var points))
                {
                    var changed = points.Where((_, i) => i != selectedPoint).ToArray(); selectedPoint = -1;
                    Rerouted?.Invoke(selectedEdge, changed);
                }
                else DeleteRequested?.Invoke(selection.ToArray(), selectedEdge);
                e.StopPropagation();
            }
        });
        RegisterCallback<KeyUpEvent>(e => { if (e.keyCode == KeyCode.Space) space = false; });
        RegisterCallback<FocusOutEvent>(_ => space = false);
    }

    static bool IsControl(VisualElement target)
    {
        for (var e = target; e != null; e = e.parent)
            if (e is Button || e is TextField || e is FloatField) return true;
        return false;
    }
    string CardAt(VisualElement target)
    {
        for (var e = target; e != null && e != this; e = e.parent)
            if (e.ClassListContains("card")) return e.userData as string;
        return null;
    }
    public void Bind(SkillDefinition data, string node, string edge)
    {
        CancelGesture(); graph = data; world.Clear(); cards.Clear(); positions.Clear(); labels.Clear(); curves.Clear(); reroutes.Clear(); handles.Clear();
        selection.RemoveWhere(id => data == null || (id != ComboGraphEdge.Start && !data.TryGetComboStep(id, out _, out _)));
        if (node != null && !selection.Contains(node)) { selection.Clear(); selection.Add(node); }
        if (edge != null) selection.Clear();
        if (edge != selectedEdge) selectedPoint = -1;
        selectedEdge = edge;
        if (data?.IsComboGraph != true) { MarkDirtyRepaint(); return; }
        var reachable = ComboGraphLayout.Reachable(data);
        AddCard(ComboGraphEdge.Start, "Start", "ENTRY", null, data.comboGraphStartPosition, "start", "Choose the first action");
        foreach (var step in data.ComboSteps)
        {
            AddCard(step.EntryId, Name(step.executionSkill), step.graphKind.ToString().ToUpperInvariant(), step.executionSkill?.icon,
                step.graphPosition, step.graphKind == ComboNodeKind.Melee ? "melee" : "skill",
                $"{(step.executionSkill?.UsesAerial == true ? "Cast" : "Input")} window  {step.chainWindowN.x * 100:0.#}–{step.chainWindowN.y * 100:0.#}%");
            if (!reachable.Contains(step.EntryId) || step.executionSkill == null ||
                (step.executionSkill.UsesAerial && (step.graphReleaseButtons == null || step.graphReleaseButtons.Length == 0)))
            { cards[step.EntryId].AddToClassList("warning"); cards[step.EntryId].tooltip = "Check action settings and connections to Start."; }
        }
        foreach (var edgeData in data.ComboGraphEdges.Where(e => e != null))
        {
            var id = edgeData.id;
            var label = new Button(() => SelectEdge(id)) { text = ComboGraphBindingPicker.Labels(edgeData.buttons), tooltip = string.Join(" / ", edgeData.buttons ?? Array.Empty<string>()) };
            label.AddToClassList("edge-label"); labels[id] = label; world.Add(label);
            reroutes[id] = new List<Vector2>(edgeData.reroutePoints ?? Array.Empty<Vector2>());
        }
        foreach (var route in reroutes)
        {
            for (int i = 0; i < route.Value.Count; i++)
            {
                var key = (route.Key, i);
                var handle = new VisualElement { userData = key, tooltip = "Reroute point · drag to move · Delete to remove" };
                handle.AddToClassList("reroute-point"); handles[key] = handle; world.Add(handle);
            }
        }
        if (selectedEdge == null || !reroutes.TryGetValue(selectedEdge, out var selectedRoute) || selectedPoint >= selectedRoute.Count) selectedPoint = -1;
        UpdateSelection(); UpdateView();
    }
    public static string Name(SkillDefinition skill) => skill == null ? "Missing Skill" : string.IsNullOrWhiteSpace(skill.displayName) ? skill.name : skill.displayName;
    void AddCard(string id, string title, string badge, Sprite icon, Vector2 position, string kind, string subtitle)
    {
        var card = new VisualElement { userData = id }; card.AddToClassList("card"); card.AddToClassList(kind);
        card.Add(new Label(badge) { name = "kind" }); card[0].AddToClassList("badge");
        var row = new VisualElement(); row.AddToClassList("row");
        if (icon != null) { var image = new Image { sprite = icon }; image.AddToClassList("icon"); row.Add(image); }
        var name = new Label(title); name.AddToClassList("card-title"); row.Add(name); card.Add(row);
        var timing = new Label(subtitle); timing.AddToClassList("muted"); card.Add(timing);
        var add = new Button(() => ConnectRequested?.Invoke(id, null)) { text = "+ Add Next" }; add.AddToClassList("add-next"); add.SetEnabled(Editable); card.Add(add);
        if (id != ComboGraphEdge.Start) { var input = new VisualElement(); input.AddToClassList("port"); input.AddToClassList("port-in"); card.Add(input); }
        var output = new VisualElement { tooltip = "Drag to another action" }; output.AddToClassList("port"); output.AddToClassList("port-out"); card.Add(output);
        cards[id] = card; positions[id] = position; world.Add(card);
    }
    void SelectEdge(string id) { selection.Clear(); selectedEdge = id; selectedPoint = -1; UpdateSelection(); Selected?.Invoke(null, id); }
    void UpdateSelection()
    {
        foreach (var pair in cards) pair.Value.EnableInClassList("selected", selection.Contains(pair.Key));
        foreach (var pair in labels) pair.Value.EnableInClassList("selected", selectedEdge == pair.Key);
        foreach (var pair in handles) pair.Value.EnableInClassList("selected", selectedEdge == pair.Key.edge && selectedPoint == pair.Key.index);
        MarkDirtyRepaint();
    }
    void UpdateView()
    {
        world.style.translate = new Translate(pan.x, pan.y); world.style.scale = new Scale(new Vector3(zoom, zoom, 1));
        foreach (var pair in positions) { cards[pair.Key].style.left = pair.Value.x; cards[pair.Key].style.top = pair.Value.y; }
        curves.Clear();
        if (graph != null) foreach (var e in graph.ComboGraphEdges)
        {
            if (e == null || !positions.ContainsKey(e.from) || !positions.ContainsKey(e.to)) continue;
            var points = Route(positions[e.from] + new Vector2(250, 72), positions[e.to] + new Vector2(0, 72), reroutes.TryGetValue(e.id, out var route) ? route : e.reroutePoints);
            curves[e.id] = points;
            if (labels.TryGetValue(e.id, out var label)) { var p = Point(points[points.Length / 2], .5f); label.style.left = p.x - 40; label.style.top = p.y - 32; }
        }
        foreach (var pair in handles)
        {
            var p = reroutes[pair.Key.edge][pair.Key.index]; float size = 12 / zoom;
            pair.Value.style.left = p.x - size / 2; pair.Value.style.top = p.y - size / 2;
            pair.Value.style.width = size; pair.Value.style.height = size;
        }
        MarkDirtyRepaint();
    }
    internal static Vector2[][] Route(Vector2 start, Vector2 end, IReadOnlyList<Vector2> points)
    {
        if (points == null || points.Count == 0) return new[] { Curve(start, end) };
        var anchors = new[] { start }.Concat(points).Append(end).ToArray();
        var result = new Vector2[anchors.Length - 1][];
        for (int i = 0; i < result.Length; i++)
        {
            var outDirection = i == 0 ? Vector2.right : (anchors[i + 1] - anchors[i - 1]).normalized;
            var inDirection = i == result.Length - 1 ? Vector2.right : (anchors[i + 2] - anchors[i]).normalized;
            float length = Mathf.Min(80, Vector2.Distance(anchors[i], anchors[i + 1]) / 3);
            result[i] = new[] { anchors[i], anchors[i] + outDirection * length, anchors[i + 1] - inDirection * length, anchors[i + 1] };
        }
        return result;
    }
    (string edge, int segment) HitRoute(Vector2 viewPoint)
    {
        string edge = null; int segment = -1; float best = 8 / zoom; var point = FromView(viewPoint);
        foreach (var pair in curves) for (int i = 0; i < pair.Value.Length; i++)
        {
            float distance = Distance(point, pair.Value[i]);
            if (distance < best) { best = distance; edge = pair.Key; segment = i; }
        }
        return (edge, segment);
    }
    internal static Vector2[] Curve(Vector2 start, Vector2 end)
    {
        float dx = Mathf.Max(80, Mathf.Abs(end.x - start.x) * .45f);
        bool back = end.x <= start.x;
        return new[] { start, start + new Vector2(dx, back ? -220 : 0), end + new Vector2(-dx, back ? -220 : 0), end };
    }
    internal static Vector2 Point(Vector2[] c, float t) { float s = 1 - t; return s*s*s*c[0] + 3*s*s*t*c[1] + 3*s*t*t*c[2] + t*t*t*c[3]; }
    internal static float Distance(Vector2 point, Vector2[] curve)
    {
        float best = float.MaxValue; var a = curve[0];
        for (int i = 1; i <= 40; i++) { var b = Point(curve, i / 40f); var ab = b - a; var p = a + ab * Mathf.Clamp01(Vector2.Dot(point - a, ab) / Mathf.Max(.001f, ab.sqrMagnitude)); best = Mathf.Min(best, Vector2.Distance(point, p)); a = b; }
        return best;
    }
    void Draw(MeshGenerationContext context)
    {
        var painter = context.painter2D;
        foreach (var pair in curves) for (int i = 0; i < pair.Value.Length; i++)
            DrawCurve(painter, pair.Value[i], pair.Key == selectedEdge ? new Color(1, .8f, .4f) : new Color(.48f, .6f, .73f), i == pair.Value.Length - 1);
        if (connecting != null && positions.TryGetValue(connecting, out var from)) DrawCurve(painter, Curve(from + new Vector2(250, 72), FromView(cursor)), new Color(1, .8f, .4f));
    }
    void DrawCurve(Painter2D painter, Vector2[] c, Color color, bool arrow = true)
    {
        painter.strokeColor = color; painter.lineWidth = 2; painter.BeginPath(); painter.MoveTo(ToView(c[0]));
        painter.BezierCurveTo(ToView(c[1]), ToView(c[2]), ToView(c[3])); painter.Stroke();
        if (!arrow) return;
        var p = ToView(Point(c, .88f)); var dir = (Point(c, .9f) - Point(c, .86f)).normalized; var n = new Vector2(-dir.y, dir.x);
        painter.fillColor = color; painter.BeginPath(); painter.MoveTo(p + dir * 6); painter.LineTo(p - dir * 5 + n * 4); painter.LineTo(p - dir * 5 - n * 4); painter.ClosePath(); painter.Fill();
    }
    void Down(PointerDownEvent e)
    {
        bool panning = e.button == 2 || (e.button == 0 && space);
        if (!panning && IsControl(e.target as VisualElement)) return;
        Focus(); down = this.WorldToLocal(e.position); cursor = down; originalPan = pan; additive = e.shiftKey;
        var target = e.target as VisualElement; var id = CardAt(target);
        if (panning) gesture = 1;
        else if (e.button != 0) return;
        else if (target.ClassListContains("reroute-point"))
        {
            var key = ((string edge, int index))target.userData;
            selection.Clear(); selectedEdge = key.edge; selectedPoint = key.index; UpdateSelection(); Selected?.Invoke(null, key.edge);
            if (Editable) { gesture = 5; dragEdge = key.edge; rerouteDragStart = reroutes[key.edge].ToArray(); }
        }
        else if (Editable && target.ClassListContains("port-out")) { connecting = id; gesture = 3; }
        else if (id != null)
        {
            if (!selection.Contains(id)) { if (!additive) selection.Clear(); selection.Add(id); }
            else if (additive) selection.Remove(id);
            selectedEdge = null; selectedPoint = -1; UpdateSelection(); Selected?.Invoke(id, null);
            if (Editable) { gesture = 2; dragStart = selection.ToDictionary(k => k, k => positions[k]); }
        }
        else
        {
            var hit = HitRoute(down);
            if (hit.edge != null)
            {
                SelectEdge(hit.edge);
                if (Editable && e.clickCount == 2)
                {
                    var points = new List<Vector2>(reroutes[hit.edge]); points.Insert(hit.segment, FromView(down));
                    selectedPoint = hit.segment; Rerouted?.Invoke(hit.edge, points.ToArray());
                }
                e.StopPropagation(); return;
            }
            if (!additive) selection.Clear(); selectedEdge = null; selectedPoint = -1; UpdateSelection(); Selected?.Invoke(null, null); gesture = 4;
        }
        if (gesture != 0) { pointer = e.pointerId; this.CapturePointer(pointer); e.StopPropagation(); }
    }
    void Move(PointerMoveEvent e)
    {
        if (gesture == 0) return; cursor = this.WorldToLocal(e.position); var delta = cursor - down;
        if (gesture == 1) pan = originalPan + delta;
        if (gesture == 2 && dragStart != null) foreach (var pair in dragStart) positions[pair.Key] = pair.Value + delta / zoom;
        if (gesture == 5) reroutes[dragEdge][selectedPoint] = rerouteDragStart[selectedPoint] + delta / zoom;
        if (gesture == 4)
        {
            var r = Rect.MinMaxRect(Mathf.Min(down.x, cursor.x), Mathf.Min(down.y, cursor.y), Mathf.Max(down.x, cursor.x), Mathf.Max(down.y, cursor.y));
            marquee.style.display = DisplayStyle.Flex; marquee.style.left = r.x; marquee.style.top = r.y; marquee.style.width = r.width; marquee.style.height = r.height;
        }
        UpdateView(); e.StopPropagation();
    }
    void Up(PointerUpEvent e)
    {
        if (gesture == 0) return; cursor = this.WorldToLocal(e.position); int finished = gesture; gesture = 0;
        if (pointer >= 0) this.ReleasePointer(pointer); pointer = -1; marquee.style.display = DisplayStyle.None;
        if (finished == 2 && dragStart != null && (cursor - down).sqrMagnitude > 4)
            Moved?.Invoke(dragStart.Keys.ToDictionary(k => k, k => positions[k]));
        if (finished == 5 && rerouteDragStart != null)
        {
            if ((cursor - down).sqrMagnitude > 4) Rerouted?.Invoke(dragEdge, reroutes[dragEdge].ToArray());
            else { reroutes[dragEdge] = rerouteDragStart.ToList(); UpdateView(); }
        }
        if (finished == 3)
        {
            var target = positions.FirstOrDefault(p => p.Key != ComboGraphEdge.Start && new Rect(p.Value, new Vector2(250, 150)).Contains(FromView(cursor))).Key;
            var from = connecting; connecting = null; if (target != null) ConnectRequested?.Invoke(from, target);
        }
        if (finished == 4)
        {
            var a = FromView(down); var b = FromView(cursor); var rect = Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));
            foreach (var p in positions) if (rect.Overlaps(new Rect(p.Value, new Vector2(250,150)))) selection.Add(p.Key);
            UpdateSelection(); Selected?.Invoke(selection.FirstOrDefault(), null);
        }
        dragStart = null; rerouteDragStart = null; dragEdge = null; connecting = null; MarkDirtyRepaint(); e.StopPropagation();
    }
    public void CancelGesture()
    {
        if (gesture == 2 && dragStart != null) foreach (var p in dragStart) positions[p.Key] = p.Value;
        if (gesture == 5 && rerouteDragStart != null) reroutes[dragEdge] = rerouteDragStart.ToList();
        if (gesture == 1) pan = originalPan;
        gesture = 0; connecting = null; dragStart = null; rerouteDragStart = null; dragEdge = null; marquee.style.display = DisplayStyle.None;
        if (pointer >= 0) this.ReleasePointer(pointer); pointer = -1; UpdateView();
    }
    public void Frame(bool selected = false)
    {
        var points = positions.Where(p => !selected || selection.Contains(p.Key)).SelectMany(p => new[] { p.Value, p.Value + new Vector2(250, 150) })
            .Concat(reroutes.Where(p => !selected || p.Key == selectedEdge).SelectMany(p => p.Value)).ToArray();
        if (points.Length == 0) return;
        // UI Toolkit layout is undefined before the first geometry pass (NaN, not zero).
        // Keep the current transform usable and complete this request once layout arrives.
        var viewport = contentRect;
        framePending = !Finite(viewport.size) || !Finite(viewport.center) || viewport.width <= 70 || viewport.height <= 70;
        frameSelection = selected;
        if (framePending) return;
        var min = new Vector2(points.Min(p => p.x), points.Min(p => p.y)); var max = new Vector2(points.Max(p => p.x), points.Max(p => p.y));
        zoom = Mathf.Clamp(Mathf.Min((viewport.width - 70) / (max.x-min.x), (viewport.height - 70) / (max.y-min.y)), .25f, 1.25f);
        pan = viewport.center - (min+max)*.5f*zoom; UpdateView();
    }
    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static bool Finite(Vector2 value) => Finite(value.x) && Finite(value.y);
}
