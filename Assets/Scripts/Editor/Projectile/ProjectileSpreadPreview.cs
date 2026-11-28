using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class ProjectileSpreadPreview
{
    internal const string ScenePath = "Assets/Scenes/ProjectileSpreadPreview.unity";
    internal const int ShotCount = 8;
    const float SpreadSpeed = 4f;
    const float ReturnTime = 1.6f;
    const float ArrivalHold = 0.45f;
    static readonly Color Spread = new Color(0.18f, 0.88f, 0.97f);
    static readonly Color Return = new Color(1f, 0.70f, 0.19f);
    static readonly Color Bend = new Color(0.86f, 0.55f, 1f);
    static readonly Color Target = new Color(1f, 0.35f, 0.40f);
    static bool playing = true;
    static bool showRotation;
    static float elapsed;
    static double lastFrame;

    static ProjectileSpreadPreview()
    {
        SceneView.duringSceneGui += Draw;
        EditorApplication.update += Tick;
    }

    static bool IsPreviewOpen => !ProjectileDesigner.Active && !EditorApplication.isPlayingOrWillChangePlaymode &&
        SceneManager.GetActiveScene().path == ScenePath;

    static void Tick()
    {
        if (!playing || !IsPreviewOpen) return;
        double now = EditorApplication.timeSinceStartup;
        double dt = now - lastFrame;
        if (dt < 1.0 / 30.0) return;
        elapsed += (float)System.Math.Min(dt, 0.1);
        lastFrame = now;
        SceneView.RepaintAll();
    }

    internal static Vector3 Direction(int shot, Quaternion orientation) =>
        orientation * (Quaternion.AngleAxis(360f * shot / ShotCount, Vector3.up) * Vector3.forward);

    internal static void ReturnControls(Vector3 tip, Vector3 outward, Vector3 normal, Vector3 target, float radius, Vector3 bendOffset,
        out Vector3 first, out Vector3 second)
    {
        Vector3 delta = target - tip;
        float reach = Mathf.Max(radius * 0.65f, delta.magnitude * 0.30f);
        first = tip + outward * reach;
        Vector3 right = Vector3.Cross(normal, outward);
        Vector3 side = right;
        if (Vector3.Dot(side, delta) < -0.001f) side = -side;
        // Give shots launched away from the target room to turn, even on a shared axis.
        float turn = Mathf.Max(0f, -Vector3.Dot(outward, delta.normalized));
        second = target - delta * 0.28f + side * (reach * turn);
        // At t = 0.5 the second control contributes 3/8 of the midpoint position.
        second += (right * bendOffset.x + outward * bendOffset.z) * (8f / 3f);
    }

    internal static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
    }

    static void Draw(SceneView view)
    {
        if (!IsPreviewOpen || PrefabStageUtility.GetCurrentPrefabStage() != null || IsCameraInput(Event.current)) return;
        var root = GameObject.Find("/Muzzle");
        if (!root || root.scene != SceneManager.GetActiveScene()) return;
        Transform ring = root.transform.Find("Spread Handle");
        Transform target = root.transform.Find("Shared Target");
        Transform bend = root.transform.Find("Return Bend Offset");
        if (!ring || !target) return;

        Vector3 muzzle = root.transform.position;
        float radius = Mathf.Max(0.15f, Vector3.Distance(ring.position, muzzle));
        Quaternion orientation = ring.rotation;
        if (showRotation)
        {
            EditorGUI.BeginChangeCheck();
            orientation = Handles.RotationHandle(orientation, muzzle);
            if (EditorGUI.EndChangeCheck()) SetOrientation(ring, muzzle, radius, orientation);
        }
        Vector3 forward = orientation * Vector3.forward;
        Vector3 normal = orientation * Vector3.up;
        Vector3 right = orientation * Vector3.right;
        float handleSize = HandleUtility.GetHandleSize(muzzle) * 0.085f;
        Color previous = Handles.color;
        Handles.color = Spread;
        Vector3 grip = muzzle + forward * radius;
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.Slider(grip, forward, handleSize, Handles.CubeHandleCap, 0f);
        if (EditorGUI.EndChangeCheck())
        {
            radius = Mathf.Max(0.15f, Vector3.Dot(moved - muzzle, forward));
            SetPosition(ring, muzzle + forward * radius);
        }

        Handles.color = Target;
        EditorGUI.BeginChangeCheck();
        // In a side view the ground plane is edge-on. Drag the target in view space there.
        Transform cameraTransform = view.camera.transform;
        bool sideView = Mathf.Abs(Vector3.Dot(cameraTransform.forward, Vector3.up)) < 0.1f;
        Vector3 targetRight = sideView ? cameraTransform.right : Vector3.right;
        Vector3 targetUp = sideView ? cameraTransform.up : Vector3.forward;
        Vector3 targetNormal = sideView ? cameraTransform.forward : Vector3.up;
        Vector3 aim = Handles.Slider2D(target.position, targetNormal, targetRight,
            targetUp, handleSize * 1.25f, Handles.CircleHandleCap, Vector2.zero);
        if (EditorGUI.EndChangeCheck()) SetPosition(target, aim);

        Vector3 offset = bend ? bend.localPosition : Vector3.zero;
        if (bend)
        {
            Vector3 tip = muzzle + forward * radius;
            ReturnControls(tip, forward, normal, aim, radius, offset, out var first, out var second);
            Vector3 midpoint = Bezier(tip, first, second, aim, 0.5f);
            Handles.color = Bend;
            EditorGUI.BeginChangeCheck();
            Vector3 edited = Handles.Slider2D(midpoint, normal, right,
                forward, handleSize * 1.1f, Handles.DotHandleCap, Vector2.zero);
            if (EditorGUI.EndChangeCheck())
            {
                offset += Quaternion.Inverse(orientation) * (edited - midpoint);
                SetPosition(bend, root.transform.TransformPoint(offset));
            }
            Handles.Label(edited + Vector3.forward * handleSize * 2f, "Return bend");
        }

        float spreadTime = radius / SpreadSpeed;
        float duration = spreadTime + ReturnTime + ArrivalHold;
        elapsed = Mathf.Repeat(elapsed, duration);
        if (Event.current.type == EventType.Repaint)
        {
            Handles.color = new Color(Spread.r, Spread.g, Spread.b, 0.45f);
            Handles.DrawWireDisc(muzzle, normal, radius);
            for (int i = 0; i < ShotCount; i++)
            {
                Vector3 direction = Direction(i, orientation);
                Vector3 tip = muzzle + direction * radius;
                ReturnControls(tip, direction, normal, aim, radius, offset, out var first, out var second);
                Handles.DrawBezier(tip, aim, first, second, i == 0 ? Bend : Return, null, i == 0 ? 3f : 2f);
                Handles.color = Spread;
                Handles.DrawAAPolyLine(3f, muzzle, tip);
                Vector3 shot = elapsed < spreadTime
                    ? muzzle + direction * (elapsed * SpreadSpeed)
                    : Bezier(tip, first, second, aim, Mathf.Clamp01((elapsed - spreadTime) / ReturnTime));
                Handles.color = Color.white;
                Handles.DrawSolidDisc(shot, view.camera.transform.forward, handleSize * 0.48f);
            }
            Handles.color = Target;
            Handles.DrawWireDisc(aim, targetNormal, handleSize * 1.6f, 2f);
            Handles.DrawLine(aim - targetRight * handleSize, aim + targetRight * handleSize, 2f);
            Handles.DrawLine(aim - targetUp * handleSize, aim + targetUp * handleSize, 2f);
            Handles.Label(aim + cameraTransform.up * handleSize * 2f, "Shared target");
            Handles.Label(ring.position + cameraTransform.up * handleSize * 2f, $"Spread  {radius:0.00} m");
        }
        Handles.color = previous;
        Handles.BeginGUI();
        GUILayout.BeginArea(new Rect(12, view.position.height - 197, 330, 152), GUI.skin.window);
        GUILayout.Label("Radial burst   /   8 shots", EditorStyles.boldLabel);
        GUILayout.Label("Drag blue: spread    Purple: bend    Red: target");
        GUILayout.BeginHorizontal();
        showRotation = GUILayout.Toggle(showRotation, "Rotate ring", GUI.skin.button);
        if (GUILayout.Button("XZ")) SetOrientation(ring, muzzle, radius, Quaternion.identity);
        if (GUILayout.Button("XY")) SetOrientation(ring, muzzle, radius, Quaternion.Euler(-90f, 0f, 0f));
        if (GUILayout.Button("YZ")) SetOrientation(ring, muzzle, radius, Quaternion.Euler(0f, 0f, 90f));
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(playing ? "Pause" : "Play")) playing = !playing;
        if (GUILayout.Button("Replay")) { elapsed = 0f; playing = true; }
        if (GUILayout.Button("Frame ring"))
        {
            Vector3 center = (muzzle + aim) * 0.5f;
            FrameRing(view, center, Vector3.Distance(muzzle, aim) * 0.6f + radius * 1.8f + 1f);
        }
        GUILayout.EndHorizontal();
        EditorGUI.BeginChangeCheck();
        float scrub = GUILayout.HorizontalSlider(elapsed, 0f, duration - 0.001f);
        if (EditorGUI.EndChangeCheck()) { elapsed = scrub; playing = false; }
        if (GUILayout.Button("Open Projectile Designer")) ProjectileDesigner.Open();
        GUILayout.EndArea();
        Handles.EndGUI();
    }

    internal static bool IsCameraInput(Event e) => e.type == EventType.ScrollWheel ||
        (e.type == EventType.MouseDown && (e.alt || e.button != 0 || Tools.viewToolActive));

    internal static void FrameRing(SceneView view, Vector3 center, float size)
    {
        view.LookAt(center, view.rotation, size, view.orthographic, true);
    }

    static void SetPosition(Transform handle, Vector3 position)
    {
        Undo.RecordObject(handle, "Move projectile preview handle");
        handle.position = position;
        EditorSceneManager.MarkSceneDirty(handle.gameObject.scene);
        SceneView.RepaintAll();
    }

    static void SetOrientation(Transform ring, Vector3 muzzle, float radius, Quaternion orientation)
    {
        Undo.RecordObject(ring, "Rotate projectile spread");
        ring.SetPositionAndRotation(muzzle + orientation * (Vector3.forward * radius), orientation);
        EditorSceneManager.MarkSceneDirty(ring.gameObject.scene);
        SceneView.RepaintAll();
    }
}
