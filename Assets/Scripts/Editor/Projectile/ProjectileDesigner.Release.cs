using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class ProjectileDesigner
{
    [SerializeField] bool inTimeline;
    SkillAnimationVfxEditorWindow timelineHost;
    Quaternion launchRotation = Quaternion.identity;
    Quaternion LaunchBasis => inTimeline ? launchRotation : Quaternion.identity;
    string releaseId;
    bool refreshReleaseDraft;
    ProjectileConfig previewConfig;
    Vector3 previewAim;
    float releaseSeconds;
    ProjectileReleaseMarker releaseMarker;
    ProjectileSkillPayloadDef releasePayload;
    SkillDefinition releaseSkill;

    internal static string ReleaseSummary(ShotPattern shots, ProjectileConfig config, int fallbackCount)
    {
        int n = shots ? shots.shots.Count : Mathf.Max(1, fallbackCount);
        string layout = n <= 1 ? "Single" : "Fan";
        if (shots && n > 1)
        {
            Vector3 sum = Vector3.zero;
            foreach (var shot in shots.shots) sum += Quaternion.Euler(shot.angles) * Vector3.forward;
            if (sum.magnitude < .0001f * n) layout = "Ring";
        }
        string phases = config && config.motion
            ? string.Join(" → ", config.motion.phases.Select(p => p.kind.ToString())) : "Payload flight";
        return $"{layout} · {n} shots · {phases}";
    }

    internal static ProjectileDesigner OpenRelease(SkillAnimationVfxEditorWindow host)
    {
        var w = GetWindow<ProjectileDesigner>("Projectile Designer");
        if (!w.inTimeline)
        {
            if (w.pattern && w.motion) SessionState.SetString(DraftKey, JsonUtility.ToJson(w.CaptureDraft()));
            w.pattern = CreateInstance<ShotPattern>();
            w.motion = CreateInstance<ProjectileMotion>();
            w.pattern.hideFlags = w.motion.hideFlags = HideFlags.HideAndDontSave;
            w.range = new ProjectileDesignerRange.Settings();
            w.recorded = new();
            w.mode = Mode.Motion;
            w.details = true;
        }
        if (w.timelineHost && w.timelineHost != host) w.timelineHost.DetachReleaseDesigner(w);
        w.inTimeline = true;
        w.timelineHost = host;
        w.refreshReleaseDraft = true;
        w.SyncRelease();
        w.Repaint();
        SceneView.RepaintAll();
        return w;
    }

    void LeaveRelease()
    {
        if (timelineHost) timelineHost.DetachReleaseDesigner(this);
        timelineHost = null;
        inTimeline = false;
        if (pattern) DestroyImmediate(pattern);
        if (motion) DestroyImmediate(motion);
        patternSource = null; motionSource = null; releaseId = null;
        paths = null; loadWorkingDraft = true;
        range = new ProjectileDesignerRange.Settings();
    }

    void OnDraftUndo()
    {
        if (inTimeline) refreshReleaseDraft = true;
        Invalidate();
    }

    bool SyncRelease()
    {
        if (!timelineHost || !timelineHost.ReleaseContext(out var marker, out var payload, out var skill,
            out var cast, out var character, out releaseSeconds, out cursor)) return false;
        var sourcePattern = payload.ResolvePattern(marker);
        var config = payload.ResolveConfig(marker);
        var sourceMotion = config ? config.motion : null;
        float speed = Mathf.Max(.001f, payload.ResolveSpeed(marker, skill));
        float life = Mathf.Max(.01f, config ? config.lifeTime : 3f);
        bool switched = releaseId != marker.id || releasePayload != payload;
        if (switched || refreshReleaseDraft || patternSource != sourcePattern)
        {
            if (sourcePattern) EditorUtility.CopySerialized(sourcePattern, pattern);
            else pattern.GenerateInheritedFan(Mathf.Max(1, skill.baseProjectilesCount), payload.SpreadAngle);
            pattern.hideFlags = HideFlags.HideAndDontSave;
            patternSource = sourcePattern;
            shotIndex = switched ? 0 : Mathf.Clamp(shotIndex, 0, Mathf.Max(0, pattern.shots.Count - 1));
            count = pattern.shots.Count;
            var total = Vector3.zero;
            foreach (var shot in pattern.shots) total += Quaternion.Euler(shot.angles) * Vector3.forward;
            template = count == 1 ? ShotPattern.Template.Single :
                total.magnitude < .0001f * count ? ShotPattern.Template.Ring : ShotPattern.Template.Fan;
            arc = count > 1 ? Mathf.Abs(pattern.shots[count-1].angles.y - pattern.shots[0].angles.y) : payload.SpreadAngle;
            startAngle = count == 0 ? 0 : template == ShotPattern.Template.Ring ? pattern.shots[0].angles.y :
                (pattern.shots[count-1].angles.y + pattern.shots[0].angles.y)*.5f;
            paths = null;
        }
        if (switched || refreshReleaseDraft || motionSource != sourceMotion || previewConfig != config || range.speed != speed || range.lifetime != life)
        {
            if (sourceMotion) EditorUtility.CopySerialized(sourceMotion, motion);
            else motion.phases = new() { new ProjectileMotion.Phase { kind = ProjectileMotion.Kind.Straight, distance = speed * life } };
            motion.hideFlags = HideFlags.HideAndDontSave;
            motionSource = sourceMotion;
            previewConfig = config;
            range.speed = speed; range.lifetime = life;
            phaseIndex = Mathf.Clamp(phaseIndex, 0, Mathf.Max(0, motion.phases.Count - 1));
            paths = null;
        }
        Vector3 muzzle = payload.ResolveLaunchPosition(cast, marker);
        if (switched)
        {
            var facing = ProjectileSkillPayloadDef.LaunchRotation(marker, cast.rotation, character, cast.forward);
            previewAim = muzzle + facing * Vector3.forward * Mathf.Max(1f, config ? config.baseSpeed : speed);
        }
        var rotation = ProjectileSkillPayloadDef.LaunchRotation(marker, cast.rotation, character, previewAim - muzzle);
        if (range.muzzle != muzzle || launchRotation != rotation || range.aim != previewAim) paths = null;
        range.muzzle = muzzle; range.aim = previewAim;
        launchRotation = rotation;
        releasePayload = payload; releaseSkill = skill; releaseMarker = marker; releaseId = marker.id;
        refreshReleaseDraft = false;
        return true;
    }

    Pose PreviewShotPose(int index)
    {
        var muzzle = new Pose(range.muzzle, LaunchBasis);
        return inTimeline ? releasePayload.ResolveShotPose(patternSource ? pattern : null, muzzle,
            muzzle.forward, index, pattern.shots.Count) : pattern.Resolve(index, muzzle);
    }

    void ReleaseGUI()
    {
        if (!SyncRelease())
        {
            EditorGUILayout.HelpBox("Select a ProjectileRelease in the Animation Timeline to edit its flight.", MessageType.Info);
            return;
        }
        EditorGUILayout.LabelField(releaseSkill.name, EditorStyles.boldLabel);
        EditorGUILayout.LabelField($"Release at {releaseSeconds:0.000} s   ·   {releasePayload.name}", EditorStyles.wordWrappedLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUI.BeginChangeCheck();
        float lifetime = EditorGUILayout.DelayedFloatField("Lifetime (s)", range.lifetime);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(lifetime)) timelineHost.SetReleaseLifetime(Mathf.Max(.01f, lifetime));
        timelineHost.DrawReleaseScrubber();
        EditorGUI.BeginChangeCheck();
        float speed = EditorGUILayout.DelayedFloatField(new GUIContent("Launch speed (m/s)",
            "Base speed for this release. Straight and Seek apply their speed multiplier. Curve uses its duration."), range.speed);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(speed)) timelineHost.SetReleaseSpeed(Mathf.Max(.001f, speed));
        if (releaseMarker.projectileConfig && !releaseMarker.useSkillSpeed)
        {
            if (GUILayout.Button("Use skill speed")) timelineHost.UseSkillSpeed();
        }
        else EditorGUILayout.LabelField("Speed source", "Skill");
        var facing = (ProjectileReleaseMarker.Facing)EditorGUILayout.EnumPopup("Launch direction", releaseMarker.launchFacing);
        if (facing != releaseMarker.launchFacing) timelineHost.SetReleaseFacing(facing);
        var aim = EditorGUILayout.Vector3Field("Preview aim point", range.aim);
        if (aim != range.aim) { previewAim = aim; paths = null; }
        mode = (Mode)GUILayout.Toolbar(Mathf.Clamp((int)mode, 0, 1), new[] { "Pattern", "Motion" });
        if (mode == Mode.Pattern) PatternPanel();
        else
        {
            MotionPanel();
            DrawUnreachablePhase();
        }
        EditorGUILayout.EndScrollView();
        if (GUI.changed) SceneView.RepaintAll();
    }

    void DrawUnreachablePhase()
    {
        if (paths == null) Predict();
        if (paths.Length == 0 || phaseIndex < 0 || phaseIndex >= motion.phases.Count) return;
        var path = paths[Mathf.Clamp(shotIndex, 0, paths.Length - 1)];
        if (path.starts[phaseIndex].HasValue) return;
        float required = 0f;
        for (int i = 0; i <= phaseIndex; i++)
        {
            var phase = motion.phases[i];
            required += phase.kind == ProjectileMotion.Kind.Straight ?
                phase.distance / (range.speed * Mathf.Max(.001f, phase.speedMultiplier)) :
                phase.kind == ProjectileMotion.Kind.Seek && i == motion.phases.Count - 1 ? Time.fixedDeltaTime : phase.duration;
        }
        float seconds = Mathf.Ceil((required + Time.fixedDeltaTime) * 100f) / 100f;
        EditorGUILayout.HelpBox("The projectile expires before this phase. Shorten an earlier phase or extend its lifetime to edit the path in Scene View.", MessageType.Info);
        if (GUILayout.Button($"Extend lifetime to {seconds:0.00} s")) timelineHost.SetReleaseLifetime(seconds);
    }
}
