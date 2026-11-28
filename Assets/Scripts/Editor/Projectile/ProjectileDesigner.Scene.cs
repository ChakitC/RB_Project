using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class ProjectileDesigner
{
    static readonly Color[] Colors = { new Color(.2f,.86f,1), new Color(.88f,.54f,1), new Color(1,.72f,.25f) };

    sealed class Path
    {
        public readonly List<Vector3> positions = new();
        public readonly List<(ProjectileMotion.Kind kind, Vector3[] points)> lines = new();
        public Pose?[] starts;
        public float endTime;
    }
    Path[] paths;

    void Predict()
    {
        paths = new Path[pattern.shots.Count];
        float tick = Time.fixedDeltaTime;
        for (int i = 0; i < paths.Length; i++)
        {
            Pose launch = PreviewShotPose(i);
            var flight = new ProjectileMotion.Flight(motion, launch, range.aim, range.speed);
            var path = paths[i] = new Path { starts = new Pose?[motion.phases.Count], endTime = range.lifetime };
            path.positions.Add(launch.position);
            var line = new List<Vector3> { launch.position };
            for (int frame = 0; (frame+1)*tick < range.lifetime && !flight.Finished; frame++)
            {
                float left = tick;
                var target = range.TargetAt(frame * tick);
                while (left > 0 && !flight.Finished)
                {
                    int phase = flight.phaseIndex;
                    path.starts[flight.phaseIndex] = flight.phaseStart;
                    flight.Step(ref left, target);
                    if (motion.phases[phase].kind == ProjectileMotion.Kind.Curve || left <= 0 || phase != flight.phaseIndex)
                        line.Add(flight.pose.position);
                    if (phase != flight.phaseIndex)
                    {
                        path.lines.Add((motion.phases[phase].kind, line.ToArray()));
                        line.Clear();
                        line.Add(flight.pose.position);
                    }
                }
                path.positions.Add(flight.pose.position);
                if (flight.Finished) path.endTime = (frame + 1) * tick;
            }
            if (line.Count > 1) path.lines.Add((motion.phases[flight.phaseIndex].kind, line.ToArray()));
        }
    }

    void SceneGUI(SceneView view)
    {
        if ((!inTimeline && !InScene) || !pattern || !motion || ProjectileSpreadPreview.IsCameraInput(Event.current)) return;
        if (inTimeline)
        {
            if (!SyncRelease()) return;
        }
        else DrawSceneControls(view);
        if (paths == null) Predict();
        shotIndex = Mathf.Clamp(shotIndex, 0, Mathf.Max(0, paths.Length-1));
        Color previous = Handles.color;
        if (Event.current.type == EventType.Repaint)
        {
            for (int i=0; i<paths.Length; i++)
            {
                var path = paths[i];
                foreach (var line in path.lines)
                {
                    var color = Colors[(int)line.kind];
                    color.a = i == shotIndex ? 1f : 0.55f;
                    Handles.color = color;
                    Handles.DrawAAPolyLine(i == shotIndex ? 3f : 2f, line.points);
                }
                if (inTimeline && (cursor < 0 || cursor >= path.endTime)) continue;
                int frame = inTimeline ? Mathf.FloorToInt(cursor / Time.fixedDeltaTime + .00001f) : Mathf.RoundToInt(cursor / Time.fixedDeltaTime);
                int sample = Mathf.Min(frame, path.positions.Count-1);
                Handles.color = Color.white;
                Handles.SphereHandleCap(0, path.positions[sample], Quaternion.identity, Size(path.positions[sample]), EventType.Repaint);
            }
            Handles.color = Color.green;
            for (int shot = 0; shot < recorded.Count; shot++)
            {
                var trace = recorded[shot];
                int visible = trace.times.BinarySearch(cursor);
                if (visible < 0) visible = ~visible - 1;
                for (int i=1; i<=visible; i++) Handles.DrawLine(trace.positions[i-1], trace.positions[i], 2.5f);
                if (shot == shotIndex && visible >= 0 && trace.outcome != null && cursor >= trace.ended)
                    Handles.Label(trace.positions[visible], $"{trace.outcome}  {trace.ended:0.00}s");
            }
            Handles.color = Color.red;
            Handles.DrawWireDisc(range.TargetAt(cursor), view.camera.transform.forward, .25f);
            if (range.wall) Handles.DrawWireCube(range.wallCenter, range.wallSize);
        }
        if (!Application.isPlaying)
        {
            if (!details) QuickHandles(view, paths.Length == 0 ? null : paths[shotIndex]);
            else if (mode == Mode.Pattern && paths.Length > 0) PatternHandles();
            else if (mode == Mode.Motion && paths.Length > 0) MotionHandles(paths[shotIndex]);
            else if (mode == Mode.Range)
            {
                Position(this, "Muzzle", range.muzzle, p => range.muzzle = p);
                Position(this, "Target", range.aim, p => range.aim = p);
                if (range.wall) Position(this, "Wall", range.wallCenter, p => range.wallCenter = p);
            }
        }
        Handles.color = previous;
    }

    void DrawSceneControls(SceneView view)
    {
        Handles.BeginGUI();
        Rect bar = new Rect(56, 10, Mathf.Min(360, view.position.width - 64), 50);
        GUILayout.BeginArea(bar, EditorStyles.helpBox);
        string status = recorded.Count == 0 ? $"{pattern.shots.Count} shots" : TestResultLabel();
        GUILayout.Label($"Projectile Designer   ·   {status}", EditorStyles.boldLabel);
        TestControls(view);
        GUILayout.EndArea();
        if (bar.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseDown)
            Event.current.Use();
        Handles.EndGUI();
    }

    static float Size(Vector3 p) => HandleUtility.GetHandleSize(p) * 0.075f;

    void QuickHandles(SceneView view, Path path)
    {
        Transform camera = view.camera.transform;
        if (path != null)
        {
            bool spread = false, bend = false;
            for (int i = 0; i < path.starts.Length && !(spread && bend); i++)
            {
                if (!path.starts[i].HasValue) continue;
                var start = path.starts[i].Value;
                var phase = motion.phases[i];
                if (!spread && phase.kind == ProjectileMotion.Kind.Straight)
                {
                    spread = true;
                    var tip = SpreadHandle(start, phase);
                    Handles.Label(tip + camera.up * Size(tip) * 2, $"Spread  {phase.distance:0.0} m");
                }
                if (!bend && phase.kind == ProjectileMotion.Kind.Curve)
                {
                    bend = true;
                    int index = phase.knots.Count / 2;
                    var point = phase.knots.Count == 0 ? phase.Sample(start, range.aim, .5f)
                        : phase.Anchor(start, phase.End(start, range.aim), phase.knots[index]);
                    Handles.color = Colors[1];
                    Handles.Label(point + camera.up * Size(point) * 2, "Bend");
                    EditorGUI.BeginChangeCheck();
                    var moved = Handles.Slider2D(point, camera.forward, camera.right, camera.up, Size(point),
                        Handles.DotHandleCap, Vector2.zero);
                    if (EditorGUI.EndChangeCheck())
                    {
                        var delta = Quaternion.Inverse(start.rotation) * (moved - point);
                        Edit(motion, "Bend flight path", () => MoveBend(phase, delta));
                    }
                }
            }
        }
        Handles.color = new Color(1, .35f, .35f);
        Handles.Label(range.aim + camera.up * Size(range.aim) * 2, "Target");
        Handles.DrawWireDisc(range.aim, camera.forward, Size(range.aim) * 1.6f);
        bool side = Mathf.Abs(camera.forward.y) < .1f;
        EditorGUI.BeginChangeCheck();
        var aim = Handles.Slider2D(range.aim, side ? camera.forward : Vector3.up,
            side ? camera.right : Vector3.right, side ? camera.up : Vector3.forward,
            Size(range.aim), Handles.DotHandleCap, Vector2.zero);
        if (EditorGUI.EndChangeCheck()) Edit(this, "Move target", () => range.aim = aim);
    }

    internal static void MoveBend(ProjectileMotion.Phase phase, Vector3 localDelta)
    {
        if (phase.knots.Count == 0)
        {
            // The arrival control point contributes 3/8 of the cubic's midpoint.
            phase.arrival += localDelta * (8f / 3f);
            return;
        }
        int index = phase.knots.Count / 2;
        var knot = phase.knots[index];
        knot.offset += localDelta;
        phase.knots[index] = knot;
    }

    Vector3 SpreadHandle(Pose start, ProjectileMotion.Phase phase)
    {
        Vector3 tip = start.position + start.forward * phase.distance;
        Handles.color = Colors[0];
        EditorGUI.BeginChangeCheck();
        var moved = Handles.Slider(tip, start.forward, Size(tip), Handles.CubeHandleCap, 0f);
        if (EditorGUI.EndChangeCheck())
            Edit(motion, "Spread distance", () => phase.distance = Mathf.Max(.001f, Vector3.Dot(moved-start.position,start.forward)));
        return tip;
    }

    void Position(UnityEngine.Object owner, string label, Vector3 position, System.Action<Vector3> apply)
    {
        Handles.Label(position, label);
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.PositionHandle(position, Quaternion.identity);
        if (EditorGUI.EndChangeCheck()) Edit(owner, label, () => apply(moved));
    }

    void PatternHandles()
    {
        Quaternion group = LaunchBasis * Quaternion.Euler(pattern.orientation);
        if (rotateGroup)
        {
            Quaternion localFrame = LocalFiringFrame(pattern);
            Quaternion facing = group * localFrame;
            if (Event.current.type == EventType.Repaint)
            {
                float length = HandleUtility.GetHandleSize(range.muzzle) * 1.4f;
                Handles.color = Colors[0];
                Handles.ArrowHandleCap(0, range.muzzle, facing, length, EventType.Repaint);
                Handles.Label(range.muzzle + facing * Vector3.forward * length, "Firing direction");
            }
            EditorGUI.BeginChangeCheck();
            Quaternion turned = Handles.RotationHandle(facing, range.muzzle);
            if (EditorGUI.EndChangeCheck()) SetFacing(Quaternion.Inverse(LaunchBasis) * turned, localFrame);
            return;
        }
        for (int i = 0; i < pattern.shots.Count; i++)
        {
            Pose pose = PreviewShotPose(i);
            Vector3 end = pose.position + pose.forward * HandleUtility.GetHandleSize(pose.position) * .75f;
            Handles.color = i == shotIndex ? Color.yellow : Color.cyan;
            Handles.DrawLine(pose.position, end, 2f);
            if (i != shotIndex)
            {
                if (Handles.Button(end, Quaternion.identity, Size(end), Size(end), Handles.SphereHandleCap))
                { shotIndex = i; Repaint(); }
                continue;
            }
            var shot = pattern.shots[i];
            int index = i;
            Position(pattern, "Shot origin", pose.position, p => {
                shot.offset = Quaternion.Inverse(group) * (p-range.muzzle); pattern.shots[index] = shot;
            });
            Position(pattern, "Direction", end, p => {
                Vector3 dir = p-pose.position;
                if (dir.sqrMagnitude < 1e-8f) return;
                Quaternion localTurn = Quaternion.Inverse(pose.rotation) * Quaternion.FromToRotation(pose.forward, dir) * pose.rotation;
                shot.angles = (Quaternion.Euler(shot.angles) * localTurn).eulerAngles;
                pattern.shots[index] = shot;
            });
        }
    }

    void MotionHandles(Path path)
    {
        if (phaseIndex < 0 || phaseIndex >= path.starts.Length || !path.starts[phaseIndex].HasValue) return;
        Pose start = path.starts[phaseIndex].Value;
        var phase = motion.phases[phaseIndex];
        if (phase.kind == ProjectileMotion.Kind.Straight)
        {
            SpreadHandle(start, phase);
            return;
        }
        if (phase.kind != ProjectileMotion.Kind.Curve) return;
        Quaternion inv = Quaternion.Inverse(start.rotation);
        Vector3 end = phase.End(start, range.aim);
        if (phase.destination == ProjectileMotion.Destination.LocalPoint)
            Position(motion, "Phase end", end, p => phase.localEnd = inv*(p-start.position));
        void Tangent(string label, Vector3 origin, Vector3 arm, System.Action<Vector3> set)
        {
            Vector3 point = origin + start.rotation*arm;
            Handles.DrawDottedLine(origin,point,3f);
            Position(motion,label,point,p=>set(inv*(p-origin)));
        }
        Handles.color = Colors[1];
        Tangent("Departure", start.position, phase.departure, p=>phase.departure=p);
        Tangent("Arrival", end, phase.arrival, p=>phase.arrival=p);
        if (phase.knots.Count == 0)
        {
            var mid = phase.Sample(start,range.aim,.5f);
            Position(motion,"Return bend",mid,p=>MoveBend(phase, inv*(p-mid)));
        }
        for (int i=0; i<phase.knots.Count; i++)
        {
            int index = i;
            var knot = phase.knots[index];
            Vector3 anchor = phase.Anchor(start,end,knot);
            if (index != knotIndex)
            {
                if (Handles.Button(anchor,Quaternion.identity,Size(anchor),Size(anchor),Handles.DotHandleCap))
                { knotIndex=index; Repaint(); }
                continue;
            }
            Position(motion,$"Waypoint {i+1}",anchor,p=>{knot.offset+=inv*(p-anchor);phase.knots[index]=knot;});
            Tangent("In",anchor,knot.incoming,p=>{knot.incoming=p;phase.knots[index]=knot;});
            Tangent("Out",anchor,knot.outgoing,p=>{knot.outgoing=p;phase.knots[index]=knot;});
        }
    }
}
