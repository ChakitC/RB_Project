using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class ProjectileDesigner : EditorWindow
{
    enum Mode { Pattern, Motion, Range }
    [SerializeField] Mode mode;
    [SerializeField] bool details, presets, outcomes, layoutSettings;
    bool returnAfterTest;
    [SerializeField] ShotPattern pattern, patternSource;
    [SerializeField] ProjectileMotion motion, motionSource;
    [SerializeField] ProjectileDesignerRange.Settings range = new();
    [SerializeField] Projectile prefab;
    [SerializeField] ShotPattern.Template template = ShotPattern.Template.Ring;
    [SerializeField] int count = 8, shotIndex, phaseIndex, knotIndex = -1, rate = 2;
    [SerializeField] float arc = 60f, startAngle, cursor;
    [SerializeField] bool playing = true;
    [SerializeField] List<ProjectileDesignerRange.Trace> recorded = new();
    [NonSerialized] ProjectileDesignerRange run;
    Vector2 scroll;
    double last;
    static readonly float[] Rates = { 0.25f, 0.5f, 1f };
    internal static bool Active { get; private set; }
    bool InScene => SceneManager.GetActiveScene().path == ProjectileSpreadPreview.ScenePath;
    const string SessionKey = "RB.ProjectileDesigner.TestSession";
    const string DraftKey = "RB.ProjectileDesigner.WorkingDraft";
    bool loadWorkingDraft;

    [Serializable]
    sealed class TestSession
    {
        public string patternData, motionData, patternPath, motionPath, prefabPath;
        public ProjectileDesignerRange.Settings settings;
        public List<ProjectileDesignerRange.Trace> results;
        public int shot, phase, knot;
        public Mode mode;
        public bool details, presets, returnAfterTest;
    }

    [MenuItem("Tools/Combat/Projectile Designer")]
    public static void Open()
    {
        var w = GetWindow<ProjectileDesigner>("Projectile Designer");
        w.minSize = new Vector2(330, 350);
        if (!w.InScene && !EditorApplication.isPlaying && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(ProjectileSpreadPreview.ScenePath);
        if (w.inTimeline && w.InScene) w.LeaveRelease();
        w.EnsureDrafts();
        var view = SceneView.lastActiveSceneView;
        if (w.InScene && view)
        {
            view.in2DMode = false;
            view.isRotationLocked = false;
            view.orthographic = false;
            view.Repaint();
        }
    }

    void OnEnable()
    {
        loadWorkingDraft = true;
        Active = true;
        SceneView.duringSceneGui += SceneGUI;
        EditorApplication.update += UpdatePreview;
        Undo.undoRedoPerformed += OnDraftUndo;
    }

    void OnDisable()
    {
        if (timelineHost) timelineHost.DetachReleaseDesigner(this);
        RememberDraft();
        Active = false;
        SceneView.duringSceneGui -= SceneGUI;
        EditorApplication.update -= UpdatePreview;
        Undo.undoRedoPerformed -= OnDraftUndo;
        SceneView.RepaintAll();
    }

    void EnsureDrafts()
    {
        if (loadWorkingDraft || !pattern || !motion)
        {
            loadWorkingDraft = false;
            string saved = SessionState.GetString(DraftKey, "");
            if (!string.IsNullOrEmpty(saved))
            {
                RestoreDraft(JsonUtility.FromJson<TestSession>(saved));
                return;
            }
        }
        if (pattern && motion) return;
        if (!pattern)
        {
            pattern = CreateInstance<ShotPattern>();
            pattern.name = "Radial Burst";
            pattern.Generate(ShotPattern.Template.Ring, 8, 360, 0);
        }
        if (!motion)
        {
            motion = CreateInstance<ProjectileMotion>();
            motion.name = "Spread and Return";
            if (InScene)
            {
                var root = GameObject.Find("/Muzzle");
                if (root)
                {
                    range.muzzle = root.transform.position;
                    var target = root.transform.Find("Shared Target");
                    if (target) range.aim = target.position;
                    var grip = root.transform.Find("Spread Handle");
                    if (grip)
                    {
                        pattern.orientation = grip.eulerAngles;
                        motion.phases[0].distance = Vector3.Distance(range.muzzle, grip.position);
                    }
                    var bend = root.transform.Find("Return Bend Offset");
                    if (bend) motion.phases[1].arrival += bend.localPosition * (8f / 3f);
                }
            }
        }
    }

    [InitializeOnLoadMethod]
    static void RegisterTestSession() => EditorApplication.playModeStateChanged += TransferSession;

    // Unity can restore a different window layout (and different draft objects) between modes.
    static void TransferSession(PlayModeStateChange change)
    {
        string json = SessionState.GetString(SessionKey, "");
        if (json.Length == 0) return;
        var session = JsonUtility.FromJson<TestSession>(json);
        if (change == PlayModeStateChange.ExitingPlayMode)
        {
            var activeRun = UnityEngine.Object.FindAnyObjectByType<ProjectileDesignerRange>();
            if (activeRun)
            {
                session.results = activeRun.traces;
                foreach (var trace in session.results)
                    if (string.IsNullOrEmpty(trace.outcome))
                    {
                        trace.outcome = "Stopped";
                        trace.ended = trace.times.Count > 0 ? trace.times[trace.times.Count - 1] : 0;
                    }
                SessionState.SetString(SessionKey, JsonUtility.ToJson(session));
            }
            return;
        }
        if (change != PlayModeStateChange.EnteredPlayMode && change != PlayModeStateChange.EnteredEditMode) return;
        if (change == PlayModeStateChange.EnteredEditMode) SessionState.EraseString(SessionKey);
        var window = GetWindow<ProjectileDesigner>("Projectile Designer");
        if (!window.InScene) return;
        window.loadWorkingDraft = false;
        window.RestoreDraft(session);
        window.returnAfterTest = change == PlayModeStateChange.EnteredPlayMode && session.returnAfterTest;
        if (change == PlayModeStateChange.EnteredPlayMode) window.StartRun();
        else
        {
            window.recorded = session.results ?? new List<ProjectileDesignerRange.Trace>();
            window.cursor = 0;
            foreach (var trace in window.recorded) window.cursor = Mathf.Max(window.cursor, trace.ended);
            window.playing = false;
        }
        window.Repaint();
        SceneView.RepaintAll();
    }

    void RestoreDraft(TestSession session)
    {
        if (!pattern) pattern = CreateInstance<ShotPattern>();
        if (!motion) motion = CreateInstance<ProjectileMotion>();
        JsonUtility.FromJsonOverwrite(session.patternData, pattern);
        JsonUtility.FromJsonOverwrite(session.motionData, motion);
        patternSource = AssetDatabase.LoadAssetAtPath<ShotPattern>(session.patternPath);
        motionSource = AssetDatabase.LoadAssetAtPath<ProjectileMotion>(session.motionPath);
        prefab = AssetDatabase.LoadAssetAtPath<Projectile>(session.prefabPath);
        range = session.settings;
        shotIndex = session.shot;
        phaseIndex = session.phase;
        knotIndex = session.knot;
        mode = session.mode;
        details = session.details;
        presets = session.presets;
        paths = null;
    }

    TestSession CaptureDraft() => new TestSession {
            patternData = JsonUtility.ToJson(pattern), motionData = JsonUtility.ToJson(motion),
            patternPath = AssetDatabase.GetAssetPath(patternSource), motionPath = AssetDatabase.GetAssetPath(motionSource),
            prefabPath = AssetDatabase.GetAssetPath(prefab), settings = range, shot = shotIndex, phase = phaseIndex, knot = knotIndex,
            mode = mode, details = details, presets = presets
    };

    void RememberDraft()
    {
        if (!inTimeline && !loadWorkingDraft && !Application.isPlaying && pattern && motion && InScene)
            SessionState.SetString(DraftKey, JsonUtility.ToJson(CaptureDraft()));
    }

    string TestResultLabel()
    {
        int hits = 0;
        foreach (var trace in recorded) if (trace.outcome == "Target") hits++;
        return $"{hits} / {recorded.Count} hit target";
    }

    void FireTest()
    {
        var session = CaptureDraft();
        session.returnAfterTest = !Application.isPlaying || returnAfterTest;
        SessionState.SetString(SessionKey, JsonUtility.ToJson(session));
        if (Application.isPlaying) StartRun();
        else EditorApplication.isPlaying = true;
    }

    void StartRun()
    {
        if (!run) run = UnityEngine.Object.FindAnyObjectByType<ProjectileDesignerRange>();
        if (run) run.StopRun();
        run = new GameObject("Projectile designer test").AddComponent<ProjectileDesignerRange>();
        run.Fire(pattern, motion, range, prefab);
        recorded = run.traces;
        cursor = 0;
        playing = true;
    }

    void UpdatePreview()
    {
        if (inTimeline) return;
        double now = EditorApplication.timeSinceStartup;
        float dt = (float)Math.Min(0.1, now - last);
        if (dt < 1f / 30f) return;
        last = now;
        if (!InScene) return;
        if (returnAfterTest && run && recorded.Count > 0 && recorded.TrueForAll(t => t.released))
        {
            returnAfterTest = false;
            EditorApplication.isPlaying = false;
            return;
        }
        if (!playing) return;
        cursor = Mathf.Repeat(cursor + dt * Rates[rate], range.lifetime + 0.3f);
        Repaint();
        SceneView.RepaintAll();
    }

    void Invalidate()
    {
        RememberDraft();
        paths = null;
        if (run && Application.isPlaying) run.StopRun();
        run = null;
        recorded = new List<ProjectileDesignerRange.Trace>();
        Repaint();
        SceneView.RepaintAll();
    }

    void OnGUI()
    {
        if (inTimeline) { ReleaseGUI(); return; }
        if (!InScene)
        {
            EditorGUILayout.HelpBox("Open ProjectileSpreadPreview to edit or fire a test.", MessageType.Info);
            if (!EditorApplication.isPlaying && GUILayout.Button("Open test scene")) Open();
            return;
        }
        EnsureDrafts();
        EditorGUILayout.LabelField($"{pattern.shots.Count} shots   ·   {motion.phases.Count} flight phases", EditorStyles.boldLabel);
        TestControls(SceneView.lastActiveSceneView);
        rate = GUILayout.Toolbar(rate, new[] { "0.25×", "0.5×", "1×" });
        EditorGUI.BeginChangeCheck();
        float time = EditorGUILayout.Slider("Preview time", cursor, 0, range.lifetime);
        if (EditorGUI.EndChangeCheck()) { cursor = time; playing = false; }
        if (recorded.Count > 0)
        {
            outcomes = EditorGUILayout.Foldout(outcomes, $"Last test   ·   {TestResultLabel()}", true);
        }
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (outcomes)
            for (int i = 0; i < recorded.Count; i++)
            {
                var trace = recorded[i];
                EditorGUILayout.LabelField($"Shot {i + 1}", string.IsNullOrEmpty(trace.outcome)
                    ? "Flying" : $"{trace.outcome}   {trace.ended:0.000} s");
            }
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Editing mode", EditorStyles.boldLabel);
            details = GUILayout.Toolbar(details ? 1 : 0, new[] { "Drag in scene", "Detailed settings" }, GUILayout.Height(24)) == 1;
            EditorGUILayout.Space(6);
            if (details)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                    {
                        GUILayout.Label("Category", EditorStyles.miniBoldLabel, GUILayout.Width(56));
                        mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "Pattern", "Motion", "Range" }, EditorStyles.toolbarButton);
                    }
                    EditorGUILayout.Space(4);
                    if (mode == Mode.Pattern) PatternPanel();
                    if (mode == Mode.Motion) MotionPanel();
                    if (mode == Mode.Range) RangePanel();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("Drag the labelled points in Scene View. Orbit the view to bend the path higher or sideways.", MessageType.None);
                layoutSettings = EditorGUILayout.Foldout(layoutSettings, "Change shot layout", true);
                if (layoutSettings) LayoutFields();
                PatternFacingFields();
                bool moves = EditorGUILayout.Toggle("Moving target", range.moves);
                if (moves != range.moves) Edit(this, "Move test target", () => range.moves = moves);
                bool wall = EditorGUILayout.Toggle("Test with wall", range.wall);
                if (wall != range.wall) Edit(this, "Toggle test wall", () => range.wall = wall);
            }
            presets = EditorGUILayout.Foldout(presets, "Load or save presets", true);
            if (presets)
            {
                Preset("Shot pattern", ref patternSource, ref pattern);
                Preset("Flight motion", ref motionSource, ref motion);
            }
        }
        EditorGUILayout.EndScrollView();
        if (GUI.changed) SceneView.RepaintAll();
    }

    void TestControls(SceneView view)
    {
        GUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(pattern.shots.Count == 0 || motion.phases.Count == 0 ||
            EditorApplication.isPlayingOrWillChangePlaymode != Application.isPlaying))
            if (GUILayout.Button(Application.isPlaying ? "Fire again" : "Fire test")) FireTest();
        if (GUILayout.Button(playing ? "Pause" : "Preview")) playing = !playing;
        if (GUILayout.Button("Replay")) { playing = true; cursor = 0f; }
        if (GUILayout.Button("Frame ring") && view)
            ProjectileSpreadPreview.FrameRing(view, (range.muzzle + range.aim) * 0.5f,
                Mathf.Max(4f, Vector3.Distance(range.muzzle, range.aim) * 0.75f + 3f));
        GUILayout.EndHorizontal();
    }

    void Preset<T>(string label, ref T source, ref T draft) where T : ScriptableObject
    {
        GUILayout.BeginHorizontal();
        var next = (T)EditorGUILayout.ObjectField(label, source, typeof(T), false);
        if (next != source)
        {
            Undo.RecordObject(this, "Select projectile preset");
            if (next) draft = Instantiate(next);
            source = next;
            Invalidate();
        }
        if (GUILayout.Button("Save As", GUILayout.Width(62)))
        {
            string path = EditorUtility.SaveFilePanelInProject("Save " + label, typeof(T).Name, "asset", label);
            if (!string.IsNullOrEmpty(path))
            {
                var existing = AssetDatabase.LoadMainAssetAtPath(path);
                if (existing && !(existing is T)) ShowNotification(new GUIContent("Choose a file of the same preset type."));
                else
                {
                    if (existing)
                    {
                        Undo.RecordObject(existing, "Save projectile preset");
                        EditorUtility.CopySerialized(draft, existing);
                        existing.name = System.IO.Path.GetFileNameWithoutExtension(path);
                        EditorUtility.SetDirty(existing);
                    }
                    else AssetDatabase.CreateAsset(Instantiate(draft), path);
                    source = AssetDatabase.LoadAssetAtPath<T>(path);
                    AssetDatabase.SaveAssetIfDirty(source);
                }
            }
        }
        GUILayout.EndHorizontal();
    }

    void Edit(UnityEngine.Object owner, string label, Action change)
    {
        Undo.RecordObject(owner, label);
        change();
        if (inTimeline && timelineHost) timelineHost.PublishReleaseEdit(owner as ScriptableObject);
        EditorUtility.SetDirty(owner);
        Invalidate();
    }

    void LayoutFields()
    {
        template = (ShotPattern.Template)EditorGUILayout.EnumPopup("Template", template);
        if (template != ShotPattern.Template.Single) count = EditorGUILayout.IntSlider("Shots", count, 1, 256);
        if (template == ShotPattern.Template.Fan) arc = EditorGUILayout.Slider("Fan angle", arc, 0, 360);
        startAngle = EditorGUILayout.FloatField("Start angle", startAngle);
        if (GUILayout.Button("Generate new pattern"))
            Edit(pattern, "Generate shot pattern", () => { pattern.Generate(template, count, arc, startAngle); shotIndex = 0; });
    }

    void PatternPanel()
    {
        LayoutFields();
        PatternFacingFields();
        if (pattern.shots.Count == 0) return;
        shotIndex = EditorGUILayout.IntSlider("Selected shot", Mathf.Clamp(shotIndex+1, 1, pattern.shots.Count), 1, pattern.shots.Count)-1;
        var shot = pattern.shots[shotIndex];
        EditorGUI.BeginChangeCheck();
        shot.offset = EditorGUILayout.Vector3Field("Launch offset", shot.offset);
        shot.angles = EditorGUILayout.Vector3Field("Launch rotation", shot.angles);
        if (EditorGUI.EndChangeCheck()) Edit(pattern, "Edit shot", () => pattern.shots[shotIndex] = shot);
        rotateGroup = GUILayout.Toggle(rotateGroup, "Rotate whole pattern in Scene View", GUI.skin.button);
    }

    [SerializeField] bool rotateGroup;

    internal static Quaternion LocalFiringFrame(ShotPattern pattern)
    {
        Vector3 sum = Vector3.zero;
        foreach (var shot in pattern.shots) sum += Quaternion.Euler(shot.angles) * Vector3.forward;
        // A full ring has no central ray. Its reference is the muzzle's forward axis.
        if (sum.magnitude <= .0001f * pattern.shots.Count) return Quaternion.identity;
        int last = pattern.shots.Count - 1;
        Quaternion left = Quaternion.Euler(pattern.shots[last / 2].angles);
        Quaternion right = Quaternion.Euler(pattern.shots[(last + 1) / 2].angles);
        return Quaternion.Slerp(left, right, .5f);
    }

    void SetFacing(Quaternion facing, Quaternion localFrame)
    {
        Edit(pattern, "Rotate shot pattern", () =>
            pattern.orientation = (facing * Quaternion.Inverse(localFrame)).eulerAngles);
    }

    void PatternFacingFields()
    {
        Quaternion localFrame = LocalFiringFrame(pattern);
        Quaternion facing = Quaternion.Euler(pattern.orientation) * localFrame;
        EditorGUI.BeginChangeCheck();
        var angles = EditorGUILayout.Vector3Field("Firing rotation", facing.eulerAngles);
        if (EditorGUI.EndChangeCheck()) SetFacing(Quaternion.Euler(angles), localFrame);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Face forward (+Z)")) SetFacing(Quaternion.identity, localFrame);
            Vector3 toward = Quaternion.Inverse(LaunchBasis) * (range.aim - range.muzzle);
            using (new EditorGUI.DisabledScope(toward.sqrMagnitude < 1e-8f))
                if (GUILayout.Button("Aim at target"))
                    SetFacing(Quaternion.FromToRotation(facing * Vector3.forward, toward.normalized) * facing, localFrame);
        }
    }

    void MotionPanel()
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Flight phase order", EditorStyles.boldLabel);
            DrawPhaseOrder();
        }

        EditorGUILayout.Space(8);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (motion.phases.Count == 0)
            {
                EditorGUILayout.LabelField("Selected phase settings", EditorStyles.boldLabel);
                GUILayout.Label("Add a flight phase above to edit its settings.", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            phaseIndex = Mathf.Clamp(phaseIndex, 0, motion.phases.Count - 1);
            EditorGUILayout.LabelField($"Selected phase settings  ·  {phaseIndex + 1}. {motion.phases[phaseIndex].kind}", EditorStyles.boldLabel);
            DrawSelectedPhaseSettings();
        }
    }

    void DrawPhaseOrder()
    {
        var phases = motion.phases;
        for (int i = 0; i < phases.Count; i++)
            if (GUILayout.Toggle(phaseIndex == i, $"{i+1}. {phases[i].kind}", EditorStyles.radioButton) && phaseIndex != i)
            { phaseIndex = i; knotIndex = -1; }
        GUILayout.BeginHorizontal();
        foreach (ProjectileMotion.Kind kind in Enum.GetValues(typeof(ProjectileMotion.Kind)))
            if (GUILayout.Button("+ " + kind))
                Edit(motion, "Add flight phase", () => { phases.Add(new ProjectileMotion.Phase { kind = kind }); phaseIndex = phases.Count-1; knotIndex = -1; });
        GUILayout.EndHorizontal();
        if (phases.Count == 0) return;
        phaseIndex = Mathf.Clamp(phaseIndex, 0, phases.Count-1);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Earlier") && phaseIndex > 0) MovePhase(-1);
        if (GUILayout.Button("Later") && phaseIndex + 1 < phases.Count) MovePhase(1);
        if (GUILayout.Button("Remove phase")) Edit(motion, "Remove phase", () => phases.RemoveAt(phaseIndex));
        GUILayout.EndHorizontal();
    }

    void DrawSelectedPhaseSettings()
    {
        var phases = motion.phases;
        var so = new SerializedObject(motion);
        var phase = so.FindProperty("phases").GetArrayElementAtIndex(phaseIndex);
        var kindProp = phase.FindPropertyRelative("kind");
        EditorGUILayout.PropertyField(kindProp);
        var kindValue = (ProjectileMotion.Kind)kindProp.enumValueIndex;
        void Field(string name) => EditorGUILayout.PropertyField(phase.FindPropertyRelative(name), true);
        if (kindValue == ProjectileMotion.Kind.Straight) Field("distance");
        if (kindValue != ProjectileMotion.Kind.Curve) Field("speedMultiplier");
        if (kindValue == ProjectileMotion.Kind.Curve || kindValue == ProjectileMotion.Kind.Seek && phaseIndex < phases.Count-1) Field("duration");
        if (kindValue == ProjectileMotion.Kind.Seek) Field("degreesPerSecond");
        if (kindValue == ProjectileMotion.Kind.Curve)
        {
            Field("destination");
            if (phase.FindPropertyRelative("destination").enumValueIndex == (int)ProjectileMotion.Destination.LocalPoint) Field("localEnd");
            Field("departure"); Field("arrival"); Field("knots");
        }
        if (so.ApplyModifiedProperties())
        {
            if (inTimeline && timelineHost) timelineHost.PublishReleaseEdit(motion);
            Invalidate();
        }
        if (kindValue != ProjectileMotion.Kind.Curve) return;
        var knots = phases[phaseIndex].knots;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Add waypoint"))
            Edit(motion, "Add waypoint", () => {
                int index = Mathf.Clamp(knotIndex + 1, 0, knots.Count);
                float lower = index == 0 ? 0 : knots[index-1].fraction;
                float upper = index == knots.Count ? 1 : knots[index].fraction;
                knots.Insert(index, new ProjectileMotion.Knot { fraction = (lower+upper)*0.5f,
                    incoming = Vector3.back * 0.4f, outgoing = Vector3.forward * 0.4f });
                knotIndex = index;
            });
        if (GUILayout.Button("Remove waypoint") && knotIndex >= 0 && knotIndex < knots.Count)
            Edit(motion, "Remove waypoint", () => { knots.RemoveAt(knotIndex); knotIndex = -1; });
        GUILayout.EndHorizontal();
        if (knots.Count > 0) knotIndex = EditorGUILayout.IntSlider("Waypoint", Mathf.Clamp(knotIndex+1,1,knots.Count), 1, knots.Count)-1;
    }

    void MovePhase(int delta)
    {
        Edit(motion, "Reorder phases", () => {
            var phase = motion.phases[phaseIndex];
            motion.phases.RemoveAt(phaseIndex);
            phaseIndex += delta;
            motion.phases.Insert(phaseIndex, phase);
        });
    }

    void RangePanel()
    {
        var so = new SerializedObject(this);
        var settings = so.FindProperty("range");
        void Field(string name) => EditorGUILayout.PropertyField(settings.FindPropertyRelative(name));
        Field("muzzle"); Field("aim"); Field("speed"); Field("lifetime"); Field("moves");
        if (settings.FindPropertyRelative("moves").boolValue) { Field("direction"); Field("distance"); Field("targetSpeed"); }
        Field("wall");
        if (settings.FindPropertyRelative("wall").boolValue) { Field("wallCenter"); Field("wallSize"); }
        EditorGUILayout.PropertyField(so.FindProperty("prefab"), new GUIContent("Test projectile prefab"));
        if (so.ApplyModifiedProperties()) Invalidate();
    }
}
