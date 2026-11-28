using Sirenix.OdinInspector;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
[HideMonoScript]
public sealed partial class SkillVfxAuthoringEntry : MonoBehaviour
{
#if UNITY_EDITOR
    const HideFlags PlaybackFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable;
    [System.NonSerialized] bool visualPreviewActive;
    [System.NonSerialized] bool visualPreviewLooping;
    [System.NonSerialized] bool visualPreviewStopping;
    [System.NonSerialized] double lastPreviewUpdateTime;
    [System.NonSerialized] double visualPreviewStopDeadline;
    [System.NonSerialized] float visualPreviewElapsedTime;
    [System.NonSerialized] float visualPreviewDuration;
    [System.NonSerialized] GameObject visualPreviewRoot;
    [System.NonSerialized] GameObject visualPreviewSource;
    [System.NonSerialized] Transform previewPlacement;
    [System.NonSerialized] Matrix4x4 eventWorldToParent;
    [System.NonSerialized] Quaternion eventParentRotation;
    [System.NonSerialized] AnimationVfxFollowAnchor visualPreviewFollowAnchor;
    [System.NonSerialized] ParticleSystem[] visualPreviewParticleSystems = System.Array.Empty<ParticleSystem>();
    [System.NonSerialized] bool[] visualPreviewOriginalLooping = System.Array.Empty<bool>();
    [System.NonSerialized] MonoBehaviour[] cartoonFxPreviewBehaviours = System.Array.Empty<MonoBehaviour>();
    [System.NonSerialized] bool cartoonFxPreviewBehavioursCached;
    [System.NonSerialized] bool timelinePreviewActive;
    [System.NonSerialized] float timelinePreviewElapsedTime;
    [System.NonSerialized] float timelinePreviewStopTime = -1f;
    [System.NonSerialized] bool timelinePreviewAllowFinish;
    [System.NonSerialized] float timelinePreviewStopExtraLife;
    [System.NonSerialized] bool timelinePreviewCompleted;
    [System.NonSerialized] float timelinePreviewCompletedTime;
    [System.NonSerialized] float timelinePreviewCompletedStopTime = -1f;
    [System.NonSerialized] bool timelinePreviewCompletedAllowFinish;
    [System.NonSerialized] float timelinePreviewCompletedExtraLife;

    public static int ActivePreviewCount => PreviewCoordinator.ActiveCount;
    public static int ActivePreviewParticleSystemCount => PreviewCoordinator.ActiveParticleSystemCount;
    public static int ActivePreviewCartoonFxCallbackCount => PreviewCoordinator.ActiveCartoonFxCallbackCount;
    public static float ActivePreviewUpdateFps => PreviewCoordinator.UpdateFps;
    public static bool HasActivePreviews => PreviewCoordinator.ActiveCount > 0;
    public static event System.Action PreviewActivityChanged
    {
        add => PreviewCoordinator.ActivityChanged += value;
        remove => PreviewCoordinator.ActivityChanged -= value;
    }

    public static bool UpdateActivePreviews(double editorTime)
    {
        return PreviewCoordinator.Update(editorTime);
    }

    public static void CleanupOrphanedVisualPreviews()
    {
        PreviewCoordinator.CleanupOrphanedPlaybackObjects();
    }
#endif

    [SerializeField, Min(0), LabelText("Legacy VFX Cue Index"), ShowIf(nameof(ShowLegacyCueIndex))]
    [PropertyTooltip("ลำดับคิว VFX แบบเก่า เริ่มนับจาก 0 และจะแสดงเฉพาะ Entry ที่ไม่ได้อยู่ใต้ Skill VFX Authoring Slot")]
    private int cueIndex;

    [SerializeField]
    [PropertyTooltip("กำหนดการทำงานของ VFX: One Shot เล่นหนึ่งครั้ง, Start Loop เริ่มเอฟเฟกต์ต่อเนื่อง และ Stop Loop หยุดเอฟเฟกต์ที่ใช้ Loop Key เดียวกัน")]
    private AnimationVfxAction action;

    [SerializeField, HideInInspector]
    private GameObject prefab;

    [ShowInInspector, ReadOnly, ShowIf(nameof(RequiresPrefab)), LabelText("VFX Prefab From Child")]
    [PropertyTooltip("Prefab VFX ที่อ่านจากลูกโดยตรงของ Entry นี้ ตำแหน่ง การหมุน และขนาดของลูกจะถูกใช้เป็นค่าจัดวางตอนบันทึก")]
    private GameObject AuthoredPrefab => ResolvePrefabAsset();

    [SerializeField, ShowIf(nameof(RequiresPrefab))]
    [PropertyTooltip("จุดอ้างอิงบนตัวละครที่ใช้คำนวณตำแหน่งเกิดของ VFX")]
    private AnimationVfxAnchor anchor = AnimationVfxAnchor.CastOrigin;

    [SerializeField, ShowIf(nameof(ShowAnchorPath)), LabelText("$AnchorPathLabel")]
    [PropertyTooltip("พาธของ Transform ใต้รากตัวละคร ใช้ระบุตำแหน่ง Custom Anchor หรือ Generic Bone")]
    private string customAnchorPath;

    [SerializeField, ShowIf(nameof(ShowHumanoidBone))]
    [PropertyTooltip("กระดูก Humanoid ที่ใช้เป็นจุดอ้างอิงของ VFX")]
    private HumanBodyBones humanoidBone = HumanBodyBones.RightHand;

    [SerializeField, HideInInspector]
    private bool parentToAnchor;

    [ShowInInspector, ShowIf(nameof(RequiresPrefab)), LabelText("Anchor Mode")]
    [PropertyTooltip("World Space ให้ VFX อยู่ที่ตำแหน่งเกิดเดิม ส่วน Follow Anchor ให้ VFX เคลื่อนที่ตาม Anchor ที่เลือก")]
    private AnimationVfxAnchorMode AnchorMode
    {
        get => parentToAnchor ? AnimationVfxAnchorMode.FollowAnchor : AnimationVfxAnchorMode.WorldSpace;
        set => parentToAnchor = value == AnimationVfxAnchorMode.FollowAnchor;
    }

    [SerializeField, ShowIf(nameof(UsesLoopKey))]
    [PropertyTooltip("ชื่อกลุ่มของ VFX แบบ Loop โดย Start Loop และ Stop Loop ต้องใช้ค่าเดียวกันจึงจะควบคุมเอฟเฟกต์ชุดเดียวกัน")]
    private string loopKey;

    [SerializeField, Min(0f), ShowIf(nameof(ShowExtraLife))]
    [PropertyTooltip("ถ้า VFX ไม่มี Particle System, Trail Renderer และ Animation Clip ค่านี้คืออายุรวมทั้งหมด มิฉะนั้นจะเป็นเวลาที่บวกเพิ่มก่อนทำลาย")]
    private float extraLife;

    [SerializeField, ShowIf(nameof(ShowLifetime))]
    private VfxLifetimeMode lifetimeMode;
    [SerializeField, Min(0f), ShowIf(nameof(ShowExplicitLifetime))]
    private float explicitLifetime;
    [SerializeField, ShowIf(nameof(ShowSessionEnd))]
    private VfxSessionEndMode sessionEndMode;

    [SerializeField, ShowIf(nameof(ShowStopOptions))]
    [PropertyTooltip("เปิดไว้เพื่อหยุดปล่อยอนุภาคใหม่และรอให้อนุภาคเดิมเล่นจนจบ ปิดไว้เพื่อลบ VFX ทันที")]
    private bool allowParticlesToFinish = true;

    [SerializeField, ShowIf(nameof(RequiresPrefab))]
    [PropertyTooltip("Animation Clip ของตัว VFX ที่ใช้สำหรับสุ่มตัวอย่างและแสดงผลใน Visual Preview")]
    private AnimationClip animClip;
    [SerializeField, Min(0f), ShowIf(nameof(ShowCameraShakeSettings))]
    [Tooltip("Camera shake strength when this VFX spawns. 0 disables shake.")]
    private float cameraShakeStrength;
    [SerializeField, Min(0f), ShowIf(nameof(ShowCameraShakeSettings))]
    [Tooltip("Shake duration in seconds. 0 uses the default 0.2 seconds.")]
    private float cameraShakeDuration;
    [SerializeField, HideInInspector] private bool cameraShakeDisabled;
    [SerializeField, Min(0f), ShowIf(nameof(ShowCameraShakeSettings)), LabelText("Frequency (Hz)")]
    [Tooltip("Shake cycles per second. 0 keeps the original single pulse.")]
    private float cameraShakeFrequency;
    [SerializeField, ShowIf(nameof(ShowCameraShakeSettings)), LabelText("Strength Mode")]
    private CameraShakeStrengthMode cameraShakeStrengthMode;
    [SerializeField, ShowIf(nameof(ShowCameraShakeCurve)), LabelText("Strength Curve")]
    [Tooltip("X: normalized shake time (0–1). Y: strength multiplier. Empty uses a 1-to-0 fade.")]
    private AnimationCurve cameraShakeStrengthCurve = new AnimationCurve();
    bool ShowCameraShakeCurve => ShowCameraShakeSettings && cameraShakeStrengthMode == CameraShakeStrengthMode.Curve;

    [ShowInInspector, ShowIf(nameof(RequiresPrefab)), LabelText("Enable Camera Shake")]
    public bool CameraShakeEnabled
    {
        get => !cameraShakeDisabled && float.IsFinite(cameraShakeStrength) && cameraShakeStrength > 0f;
        set
        {
            cameraShakeDisabled = !value;
            if (value && (!float.IsFinite(cameraShakeStrength) || cameraShakeStrength <= 0f)) cameraShakeStrength = 1f;
        }
    }
    bool ShowCameraShakeSettings => RequiresPrefab && CameraShakeEnabled;

    public int CueIndex
    {
        get
        {
            SkillVfxAuthoringSlot slot = GetComponentInParent<SkillVfxAuthoringSlot>(true);
            return slot != null ? slot.CueIndex : cueIndex;
        }
    }
    public SkillVfxAction Action => (SkillVfxAction)action;
    public AnimationVfxAction AnimationAction => action;
    public GameObject Prefab => ResolvePrefabAsset();
    public SkillVfxAnchor Anchor => (SkillVfxAnchor)anchor;
    public AnimationVfxAnchor AnimationAnchor => anchor;
    public AnimationVfxAnchorMode AnimationAnchorMode => parentToAnchor
        ? AnimationVfxAnchorMode.FollowAnchor
        : AnimationVfxAnchorMode.WorldSpace;
    public string CustomAnchorPath => customAnchorPath;
    public HumanBodyBones HumanoidBone => humanoidBone;
    public bool ParentToAnchor => parentToAnchor;
    public string LoopKey => loopKey;
    public float ExtraLife => extraLife;
    public VfxSessionEndMode SessionEndMode => sessionEndMode;
    private bool ShowLifetime => action == AnimationVfxAction.OneShot;
    private bool ShowExplicitLifetime => ShowLifetime && lifetimeMode == VfxLifetimeMode.Explicit;
    private bool ShowSessionEnd => action == AnimationVfxAction.StartLoop;
    public bool AllowParticlesToFinish => allowParticlesToFinish;
    public bool RequiresPrefab => action != AnimationVfxAction.StopLoop;
    public AnimationClip AnimClip => animClip;

    private bool UsesLoopKey => action != AnimationVfxAction.OneShot;
    private bool ShowLegacyCueIndex => GetComponentInParent<SkillVfxAuthoringSlot>(true) == null;
    private bool ShowAnchorPath => RequiresPrefab &&
                                   (anchor == AnimationVfxAnchor.CustomChildPath ||
                                    anchor == AnimationVfxAnchor.GenericBone);
    private bool ShowGenericBonePath => RequiresPrefab && anchor == AnimationVfxAnchor.GenericBone;
    private string AnchorPathLabel => anchor == AnimationVfxAnchor.GenericBone
        ? "Generic Bone Path"
        : "Custom Anchor Path";
    private bool ShowHumanoidBone => RequiresPrefab && anchor == AnimationVfxAnchor.HumanoidBone;
    private bool ShowExtraLife => (action == AnimationVfxAction.OneShot && lifetimeMode == VfxLifetimeMode.Auto) || action == AnimationVfxAction.StopLoop;
    private bool ShowStopOptions => action == AnimationVfxAction.StopLoop;

    [Button("Use Selected Bone"), ShowIf(nameof(ShowGenericBonePath))]
    [PropertyTooltip("ใช้ Transform ที่เลือกอยู่ใน Hierarchy เป็น Generic Bone และบันทึกพาธจากรากตัวละครให้อัตโนมัติ")]
    void UseSelectedGenericBone()
    {
#if UNITY_EDITOR
        SetAnimationVfxData authoring = ResolveAuthoring();
        if (authoring == null)
        {
            Debug.LogWarning("Could not find SetAnimationVfxData for this VFX entry.", this);
            return;
        }

        if (!authoring.TryGetSelectedGenericBonePath(out string path, out string error))
        {
            Debug.LogWarning(error, this);
            return;
        }

        Undo.RecordObject(this, "Set Generic Bone Path");
        customAnchorPath = path;
        EditorUtility.SetDirty(this);
#endif
    }

    public void Configure(IAnimationVfxCue cue)
    {
        if (cue == null)
            return;

        cueIndex = Mathf.Max(0, cue.CueIndex);
        action = cue.Action;
        prefab = cue.Prefab;
        anchor = cue.Anchor;
        customAnchorPath = cue.CustomAnchorPath;
        humanoidBone = cue.HumanoidBone;
        parentToAnchor = cue.AnchorMode == AnimationVfxAnchorMode.FollowAnchor;
        loopKey = cue.LoopKey;
        lifetimeMode = cue.LifetimeMode;
        explicitLifetime = cue.ExplicitLifetime;
        sessionEndMode = cue.SessionEndMode;
        extraLife = cue.ExtraLife;
        allowParticlesToFinish = cue.AllowParticlesToFinish;
        animClip = cue.AnimClip;
        cameraShakeStrength = cue.CameraShakeStrength;
        cameraShakeDuration = cue.CameraShakeDuration;
        cameraShakeDisabled = cue.CameraShakeDisabled;
        cameraShakeFrequency = cue.CameraShakeFrequency;
        cameraShakeStrengthMode = cue.CameraShakeStrengthMode;
        cameraShakeStrengthCurve = CameraShakeImpulseSignal.CloneCurve(cue.CameraShakeStrengthCurve);
    }

    public void Configure(SkillVfxEvent cue)
    {
        Configure((IAnimationVfxCue)cue);
    }

    public AnimationVfxCue CreateAnimationData()
    {
        return new AnimationVfxCue
        {
            cueIndex = CueIndex,
            action = action,
            prefab = ResolvePrefabAsset(),
            anchor = anchor,
            customAnchorPath = customAnchorPath,
            humanoidBone = humanoidBone,
            anchorMode = AnimationAnchorMode,
            loopKey = loopKey,
            lifetimeMode = lifetimeMode,
            explicitLifetime = explicitLifetime,
            sessionEndMode = sessionEndMode,
            extraLife = extraLife,
            allowParticlesToFinish = allowParticlesToFinish,
            animClip = animClip,
            cameraShakeStrength = cameraShakeStrength,
            cameraShakeDuration = cameraShakeDuration,
            cameraShakeDisabled = cameraShakeDisabled,
            cameraShakeFrequency = cameraShakeFrequency,
            cameraShakeStrengthMode = cameraShakeStrengthMode,
            cameraShakeStrengthCurve = CameraShakeImpulseSignal.CloneCurve(cameraShakeStrengthCurve),
            localScale = Vector3.one,
        };
    }

    public SkillVfxEvent CreateData() => AnimationVfxCueUtility.ToSkillEvent(CreateAnimationData());

    public Transform GetPlacementTransform()
    {
#if UNITY_EDITOR
        GameObject instance = FindAuthoredPrefabInstance();
        if (instance != null)
            return instance.transform;
#endif
        return transform;
    }

    public GameObject ResolvePrefabAsset()
    {
#if UNITY_EDITOR
        GameObject instance = FindAuthoredPrefabInstance();
        if (instance != null)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            if (source != null)
                return source;
        }
#endif
        return prefab;
    }

    public int GetAuthoredPrefabInstanceCount()
    {
#if UNITY_EDITOR
        int count = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (IsDirectPrefabInstanceRoot(child.gameObject))
                count++;
        }

        return count;
#else
        return 0;
#endif
    }

    public GameObject CreateAuthoredPrefabInstance(string undoLabel)
    {
#if UNITY_EDITOR
        GameObject existing = FindAuthoredPrefabInstance();
        if (existing != null || !RequiresPrefab || prefab == null)
            return existing;

        GameObject instance = PrefabUtility.InstantiatePrefab(prefab, transform) as GameObject;
        if (instance == null)
            instance = Instantiate(prefab, transform);

        if (instance != null)
        {
            instance.name = prefab.name;
            Undo.RegisterCreatedObjectUndo(instance, undoLabel);
            prefab = null;
        }

        return instance;
#else
        return null;
#endif
    }

    public void SetCueIndex(int value)
    {
        cueIndex = Mathf.Max(0, value);
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        DestroyPlaybackPreview();
#endif
    }

    void OnDestroy()
    {
#if UNITY_EDITOR
        DestroyPlaybackPreview();
#endif
    }

    [Button("Refresh Visual Preview")]
    [PropertyOrder(10)]
    [PropertyTooltip("สร้าง Visual Preview ใหม่จากค่าปัจจุบันของ Entry นี้")]
    public void RefreshVisualPreview()
    {
#if UNITY_EDITOR
        DestroyVisualPreview();
        if (!RequiresPrefab)
            return;

        PlayVisualPreview();
#endif
    }

    [ButtonGroup("entryPreviewRow")]
    [Button("Play Visual Preview")]
    [PropertyTooltip("เล่นตัวอย่าง VFX ของ Entry นี้ใน Scene View โดยไม่บันทึกวัตถุตัวอย่างลง Scene")]
    public void PlayVisualPreview()
    {
#if UNITY_EDITOR
        ResolveAuthoring()?.StopTimelineVfxPreview();
        ReleasePlaybackPreview();
        if (!PreparePlaybackPreview(true))
            return;

        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem == null)
                continue;

            ParticleSystem.MainModule main = particleSystem.main;
            main.loop = (action == AnimationVfxAction.StartLoop ||
                (action == AnimationVfxAction.OneShot && lifetimeMode == VfxLifetimeMode.Explicit)) && visualPreviewOriginalLooping[i];
            particleSystem.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            particleSystem.Simulate(0.0001f, withChildren: false, restart: true, fixedTimeStep: false);
        }

        visualPreviewActive = visualPreviewRoot != null && (visualPreviewDuration > 0f || action == AnimationVfxAction.StartLoop);
        visualPreviewLooping = action == AnimationVfxAction.StartLoop;
        visualPreviewStopping = false;
        visualPreviewElapsedTime = 0.0001f;
        lastPreviewUpdateTime = EditorApplication.timeSinceStartup;
        visualPreviewStopDeadline = 0d;

        EnsureSceneViewParticleEffectsVisible();
        if (visualPreviewActive)
            PreviewCoordinator.Register(this);
#endif
    }

    public bool SampleTimelinePreview(
        float elapsedTime,
        float stopTime,
        bool allowParticlesToFinishAfterStop,
        float stopExtraLife,
        bool forceRestart)
        => SampleTimelinePreview(elapsedTime, stopTime, allowParticlesToFinishAfterStop,
            stopExtraLife, forceRestart, null, 0f);

    public bool SampleTimelinePreview(
        float elapsedTime,
        float stopTime,
        bool allowParticlesToFinishAfterStop,
        float stopExtraLife,
        bool forceRestart,
        System.Action<float> sampleAnimationAtTime,
        float eventStartTime)
    {
#if UNITY_EDITOR
        if (Application.isPlaying || action == AnimationVfxAction.StopLoop || elapsedTime < 0f ||
            (stopTime >= 0f && !allowParticlesToFinishAfterStop))
        {
            StopTimelinePreview();
            return false;
        }

        float sampleTime = Mathf.Max(0f, elapsedTime);
        forceRestart |= previewPlacementDirty || previewContentDirty;
        if (previewContentDirty)
            DestroyPlaybackPreview();
        previewPlacementDirty = previewContentDirty = false;
        float clampedStopTime = stopTime >= 0f ? Mathf.Clamp(stopTime, 0f, sampleTime) : -1f;
        float clampedExtraLife = Mathf.Max(0f, stopExtraLife);
        bool matchesCompletedSample = timelinePreviewCompleted &&
                                      Mathf.Approximately(clampedStopTime, timelinePreviewCompletedStopTime) &&
                                      allowParticlesToFinishAfterStop == timelinePreviewCompletedAllowFinish &&
                                      Mathf.Approximately(clampedExtraLife, timelinePreviewCompletedExtraLife);
        if (!forceRestart && matchesCompletedSample && sampleTime >= timelinePreviewCompletedTime)
            return false;

        timelinePreviewCompleted = false;
        bool wasTimelineActive = timelinePreviewActive;
        // A moving loop reaching its stop keeps the particles already emitted along its path.
        bool reachesStop = action == AnimationVfxAction.StartLoop && allowParticlesToFinishAfterStop &&
                           timelinePreviewStopTime < 0f && clampedStopTime >= timelinePreviewElapsedTime;
        bool restart = forceRestart || !wasTimelineActive || sampleTime < timelinePreviewElapsedTime ||
                       (!reachesStop && !Mathf.Approximately(clampedStopTime, timelinePreviewStopTime)) ||
                       allowParticlesToFinishAfterStop != timelinePreviewAllowFinish ||
                       !Mathf.Approximately(stopExtraLife, timelinePreviewStopExtraLife);

        PreviewCoordinator.Unregister(this);
        visualPreviewActive = false;
        visualPreviewLooping = false;
        visualPreviewStopping = false;
        bool prepared;
        if (restart && sampleAnimationAtTime != null)
        {
            // Bind at the exact event time even if playback skipped that frame
            // or the user scrubbed directly into the middle of the effect.
            try
            {
                sampleAnimationAtTime(eventStartTime);
                prepared = PreparePlaybackPreview(true);
            }
            finally
            {
                sampleAnimationAtTime(eventStartTime + sampleTime);
            }
            visualPreviewFollowAnchor?.ApplyNow();
        }
        else
            prepared = PreparePlaybackPreview(restart);
        if (!prepared)
        {
            StopTimelinePreview();
            return false;
        }

        if (restart)
        {
            UnregisterCartoonFxEditorPreview();
            RegisterCartoonFxEditorPreview();
            RestartTimelineParticles(sampleTime, clampedStopTime);
        }
        else
        {
            AdvanceTimelineParticles(timelinePreviewElapsedTime, sampleTime, clampedStopTime);
        }

        SamplePreviewAnimClip(sampleTime);

        timelinePreviewActive = true;
        timelinePreviewElapsedTime = sampleTime;
        timelinePreviewStopTime = clampedStopTime;
        timelinePreviewAllowFinish = allowParticlesToFinishAfterStop;
        timelinePreviewStopExtraLife = clampedExtraLife;
        visualPreviewFollowAnchor?.ApplyNow();

        bool shouldRemainVisible = clampedStopTime < 0f
            ? action == AnimationVfxAction.StartLoop || sampleTime < visualPreviewDuration
            : sampleTime - clampedStopTime < visualPreviewDuration + timelinePreviewStopExtraLife;
        if (!shouldRemainVisible)
        {
            ReleasePlaybackPreview();
            timelinePreviewCompleted = true;
            timelinePreviewCompletedTime = sampleTime;
            timelinePreviewCompletedStopTime = clampedStopTime;
            timelinePreviewCompletedAllowFinish = allowParticlesToFinishAfterStop;
            timelinePreviewCompletedExtraLife = clampedExtraLife;
            return false;
        }

        return true;
#else
        return false;
#endif
    }

    public void StopTimelinePreview()
    {
#if UNITY_EDITOR
        if (!timelinePreviewActive && visualPreviewRoot == null)
            return;

        ReleasePlaybackPreview();
        SceneView.RepaintAll();
#endif
    }

    [ButtonGroup("entryPreviewRow")]
    [Button("Stop Visual Preview")]
    [PropertyTooltip("หยุดและลบ Visual Preview ของ Entry นี้")]
    public void StopVisualPreview()
    {
#if UNITY_EDITOR
        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem != null)
                particleSystem.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        visualPreviewActive = false;
        visualPreviewLooping = false;
        visualPreviewStopping = false;
        DestroyPlaybackPreview();

        SceneView.RepaintAll();
#endif
    }

    public bool UpdateVisualPreview(double editorTime)
    {
#if UNITY_EDITOR
        if (!visualPreviewActive || Application.isPlaying)
            return false;

        visualPreviewFollowAnchor?.ApplyNow();

        float deltaTime = Mathf.Clamp((float)(editorTime - lastPreviewUpdateTime), 0f, 0.1f);
        lastPreviewUpdateTime = editorTime;
        visualPreviewElapsedTime += deltaTime;

        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem == null)
                continue;

            if (deltaTime > 0f)
                particleSystem.Simulate(deltaTime, withChildren: false, restart: false, fixedTimeStep: false);

        }

        SamplePreviewAnimClip(visualPreviewElapsedTime);

        if (visualPreviewStopping)
            visualPreviewActive = editorTime < visualPreviewStopDeadline;
        else
            visualPreviewActive = visualPreviewLooping ||
                                  visualPreviewElapsedTime < visualPreviewDuration;

        if (!visualPreviewActive)
            ReleasePlaybackPreview();

        return visualPreviewActive;
#else
        return false;
#endif
    }

    [Button("Preview Session End"), ShowIf(nameof(ShowSessionEnd))]
    public void CompleteSessionVisualPreview()
    {
#if UNITY_EDITOR
        if (visualPreviewRoot == null || (!timelinePreviewActive && !visualPreviewActive)) return;
        if (action == AnimationVfxAction.StartLoop &&
            (sessionEndMode == VfxSessionEndMode.Immediate || visualPreviewParticleSystems.Length == 0))
        {
            StopVisualPreview();
            return;
        }
        if (timelinePreviewActive)
        {
            visualPreviewElapsedTime = timelinePreviewElapsedTime;
            timelinePreviewActive = false;
        }
        visualPreviewActive = true;
        lastPreviewUpdateTime = EditorApplication.timeSinceStartup;
        PreviewCoordinator.Register(this);
        if (action == AnimationVfxAction.StartLoop)
            StopLoopVisualPreview(true, 0f);
#endif
    }

    public void DestroyVisualPreview()
    {
#if UNITY_EDITOR
        visualPreviewActive = false;
        DestroyPlaybackPreview();
#endif
    }

    public void StopLoopVisualPreview(bool allowParticlesToFinish, float stopExtraLife)
    {
#if UNITY_EDITOR
        if (!visualPreviewActive || visualPreviewRoot == null || !allowParticlesToFinish)
        {
            StopVisualPreview();
            return;
        }

        double now = EditorApplication.timeSinceStartup;
        visualPreviewFollowAnchor?.ClearAnchor();
        visualPreviewRoot.transform.SetParent(null, true);
        UpdateVisualPreview(now);
        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem == null)
                continue;

            ParticleSystem.MainModule main = particleSystem.main;
            main.loop = false;
            particleSystem.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        visualPreviewLooping = false;
        visualPreviewStopping = true;
        lastPreviewUpdateTime = now;
        visualPreviewStopDeadline = now + visualPreviewDuration + Mathf.Max(0f, stopExtraLife);
#endif
    }

#if UNITY_EDITOR
    void ReleasePlaybackPreview()
    {
        PreviewCoordinator.Unregister(this);
        visualPreviewActive = false;
        visualPreviewLooping = false;
        visualPreviewStopping = false;
        visualPreviewElapsedTime = 0f;
        visualPreviewStopDeadline = 0d;
        timelinePreviewActive = false;
        timelinePreviewElapsedTime = 0f;
        timelinePreviewStopTime = -1f;
        timelinePreviewAllowFinish = false;
        timelinePreviewStopExtraLife = 0f;
        timelinePreviewCompleted = false;
        timelinePreviewCompletedTime = 0f;
        timelinePreviewCompletedStopTime = -1f;
        timelinePreviewCompletedAllowFinish = false;
        timelinePreviewCompletedExtraLife = 0f;

        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem != null)
                particleSystem.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        UnregisterCartoonFxEditorPreview();
        if (visualPreviewRoot != null)
            visualPreviewRoot.SetActive(false);
    }

    bool PreparePlaybackPreview(bool resetPose)
    {
        GameObject authoredInstance = FindAuthoredPrefabInstance();
        GameObject source = authoredInstance != null ? authoredInstance : prefab;
        if (source == null)
            return false;

        if (visualPreviewRoot == null || visualPreviewSource != source)
        {
            DestroyPlaybackPreview();
            visualPreviewRoot = Instantiate(source);
            visualPreviewSource = source;
            visualPreviewRoot.name = $"__SkillVfxPlayback_Cue{CueIndex + 1}";
            SetPlaybackHideFlags(visualPreviewRoot.transform);
            visualPreviewRoot.AddComponent<SkillVfxPlaybackPreview>().Owner = this;
            PreviewCoordinator.WatchPlaybackRoots();
            visualPreviewParticleSystems = visualPreviewRoot.GetComponentsInChildren<ParticleSystem>(true);
            visualPreviewOriginalLooping = new bool[visualPreviewParticleSystems.Length];
            for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
            {
                ParticleSystem particleSystem = visualPreviewParticleSystems[i];
                if (particleSystem == null)
                    continue;

                visualPreviewOriginalLooping[i] = particleSystem.main.loop;

                // Deterministic editor preview: pin the random seed so scrubbing to the same
                // playhead time always reproduces the same particle state (no flicker).
                // Applied once on the throwaway clone - never touches the prefab asset.
                particleSystem.useAutoRandomSeed = false;
                particleSystem.randomSeed = (uint)(i + 1);
                ParticleSystem.MainModule main = particleSystem.main;
                main.useUnscaledTime = true;
            }

            resetPose = true;
            CachePreviewSourceState(source);
        }

        // World-space and GenericBone-follow previews stay unparented. Keep them
        // in their author's scene so an isolated Timeline stage can render them.
        if (visualPreviewRoot.scene != gameObject.scene)
        {
            visualPreviewRoot.transform.SetParent(null, true);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(visualPreviewRoot, gameObject.scene);
            resetPose = true;
        }

        visualPreviewDuration = action == AnimationVfxAction.OneShot
            ? VfxSpawner.CalculateOneShotLifetime(VfxSpawner.EstimateLifetime(visualPreviewRoot),
                animClip != null ? animClip.length : 0f, extraLife, lifetimeMode, explicitLifetime)
            : VfxSpawner.EstimateLifetime(visualPreviewRoot);

        if (resetPose)
            ApplyPlaybackPose(authoredInstance, source);
        else
            visualPreviewFollowAnchor?.ApplyNow();

        visualPreviewRoot.SetActive(true);
        RegisterCartoonFxEditorPreview();
        EnsureSceneViewParticleEffectsVisible();
        return true;
    }

    void ApplyPlaybackPose(GameObject authoredInstance, GameObject source)
    {
        Transform placement = authoredInstance != null ? authoredInstance.transform : transform;
        previewPlacement = placement;
        var parent = placement.parent;
        eventWorldToParent = parent != null ? parent.worldToLocalMatrix : Matrix4x4.identity;
        eventParentRotation = parent != null ? parent.rotation : Quaternion.identity;
        visualPreviewRoot.transform.SetParent(null, true);
        visualPreviewRoot.transform.SetPositionAndRotation(placement.position, placement.rotation);
        visualPreviewRoot.transform.localScale = authoredInstance != null
            ? placement.lossyScale
            : Vector3.Scale(placement.lossyScale, source.transform.localScale);

        RemoveVisualPreviewFollower();
        if (!parentToAnchor)
            return;

        IAnimationVfxCue cue = CreateAnimationData();
        Transform anchorTransform = ResolvePreviewAnchor(cue);
        if (anchorTransform == null)
            return;

        if (anchor == AnimationVfxAnchor.GenericBone)
        {
            Vector3 localPosition = AnimationVfxAnchorResolver.ResolveLocalPosition(
                anchorTransform,
                cue,
                placement.position);
            Quaternion localRotation = Quaternion.Inverse(anchorTransform.rotation) * placement.rotation;
            visualPreviewFollowAnchor = visualPreviewRoot.AddComponent<AnimationVfxFollowAnchor>();
            visualPreviewFollowAnchor.Configure(anchorTransform, localPosition, localRotation);
            visualPreviewFollowAnchor.ApplyNow();
        }
        else
        {
            visualPreviewRoot.transform.SetParent(anchorTransform, true);
        }
    }

    public bool TryGetWorldTimelinePivot(Transform selected, out Transform pivot)
    {
        pivot = timelinePreviewActive && !parentToAnchor && selected == previewPlacement &&
                visualPreviewRoot != null && visualPreviewRoot.activeInHierarchy
            ? visualPreviewRoot.transform : null;
        return pivot != null;
    }

    public void EditWorldTimelinePivot(Transform selected, Vector3 position, Quaternion rotation, Vector3 localScale)
    {
        if (!TryGetWorldTimelinePivot(selected, out var pivot)) return;
        Undo.RecordObject(selected, "Edit World Space VFX Pivot");
        // The authored parent is now at the playhead. Convert edits using its pose at emission.
        if (position != pivot.position) selected.localPosition = eventWorldToParent.MultiplyPoint3x4(position);
        if (rotation != pivot.rotation) selected.localRotation = Quaternion.Inverse(eventParentRotation) * rotation;
        selected.localScale = localScale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(selected);
    }

    void RestartTimelineParticles(float sampleTime, float stopTime)
    {
        SetTimelineParticleLooping(true);
        StopTimelineParticles(ParticleSystemStopBehavior.StopEmittingAndClear);

        float emittingTime = stopTime >= 0f ? stopTime : sampleTime;
        SimulateTimelineParticles(Mathf.Max(0.0001f, emittingTime), true);
        if (stopTime < 0f)
            return;

        SetTimelineParticleLooping(false);
        StopTimelineParticles(ParticleSystemStopBehavior.StopEmitting);
        float afterStop = sampleTime - stopTime;
        if (afterStop > 0f)
            SimulateTimelineParticles(afterStop, false);
    }

    void AdvanceTimelineParticles(float previousTime, float sampleTime, float stopTime)
    {
        if (stopTime < 0f)
        {
            SimulateTimelineParticles(sampleTime - previousTime, false);
            return;
        }

        if (previousTime < stopTime || (previousTime == stopTime && timelinePreviewStopTime < 0f))
        {
            float beforeStop = Mathf.Min(sampleTime, stopTime) - previousTime;
            if (beforeStop > 0f)
                SimulateTimelineParticles(beforeStop, false);
            if (sampleTime < stopTime)
                return;

            SetTimelineParticleLooping(false);
            StopTimelineParticles(ParticleSystemStopBehavior.StopEmitting);
        }

        float afterStop = sampleTime - Mathf.Max(previousTime, stopTime);
        if (afterStop > 0f)
            SimulateTimelineParticles(afterStop, false);
    }

    void SetTimelineParticleLooping(bool enabled)
    {
        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem == null)
                continue;
            ParticleSystem.MainModule main = particleSystem.main;
            main.loop = enabled && (action == AnimationVfxAction.StartLoop ||
                (action == AnimationVfxAction.OneShot && lifetimeMode == VfxLifetimeMode.Explicit)) && visualPreviewOriginalLooping[i];
        }
    }

    void StopTimelineParticles(ParticleSystemStopBehavior behavior)
    {
        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem != null)
                particleSystem.Stop(false, behavior);
        }
    }

    void SimulateTimelineParticles(float time, bool restart)
    {
        if (time <= 0f)
            return;
        for (int i = 0; i < visualPreviewParticleSystems.Length; i++)
        {
            ParticleSystem particleSystem = visualPreviewParticleSystems[i];
            if (particleSystem != null)
                particleSystem.Simulate(time, withChildren: false, restart: restart, fixedTimeStep: false);
        }
    }

    void SamplePreviewAnimClip(float time)
    {
        if (animClip == null || visualPreviewRoot == null)
            return;
        float sampleTime = action == AnimationVfxAction.StartLoop
            ? time % Mathf.Max(0.0001f, animClip.length)
            : Mathf.Min(time, animClip.length);
        animClip.SampleAnimation(visualPreviewRoot, sampleTime);
    }

    void DestroyPlaybackPreview()
    {
        ReleasePlaybackPreview();
        visualPreviewDuration = 0f;
        visualPreviewParticleSystems = System.Array.Empty<ParticleSystem>();
        visualPreviewOriginalLooping = System.Array.Empty<bool>();
        cartoonFxPreviewBehaviours = System.Array.Empty<MonoBehaviour>();
        cartoonFxPreviewBehavioursCached = false;

        if (visualPreviewRoot != null)
            DestroyImmediate(visualPreviewRoot);

        visualPreviewRoot = null;
        visualPreviewSource = null;
        visualPreviewFollowAnchor = null;
    }

    Transform ResolvePreviewAnchor(IAnimationVfxCue cue)
    {
        SetAnimationVfxData authoring = ResolveAuthoring();
        if (authoring != null)
            return authoring.ResolveEntryPreviewAnchor(cue);

        return SkillVfxAnchorResolver.Resolve(transform, CreateData());
    }

    void RemoveVisualPreviewFollower()
    {
        if (visualPreviewFollowAnchor == null && visualPreviewRoot != null)
            visualPreviewFollowAnchor = visualPreviewRoot.GetComponent<AnimationVfxFollowAnchor>();
        if (visualPreviewFollowAnchor != null)
            DestroyImmediate(visualPreviewFollowAnchor);
        visualPreviewFollowAnchor = null;
    }

    SetAnimationVfxData ResolveAuthoring()
    {
        var slot = GetComponentInParent<SkillVfxAuthoringSlot>(true);
        if (slot != null) return slot.ResolveAuthoring();

        SetAnimationVfxData[] candidates = FindObjectsByType<SetAnimationVfxData>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        SetAnimationVfxData match = null;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i] != null && candidates[i].ContainsAuthoringTransform(transform))
            {
                if (match != null) return null;
                match = candidates[i];
            }
        }

        return match;
    }

    static void EnsureSceneViewParticleEffectsVisible()
    {
        for (int i = 0; i < SceneView.sceneViews.Count; i++)
        {
            SceneView sceneView = SceneView.sceneViews[i] as SceneView;
            if (sceneView == null)
                continue;

            bool requiresRepaint = !sceneView.sceneViewState.fxEnabled ||
                                   !sceneView.sceneViewState.showParticleSystems;
            sceneView.sceneViewState.fxEnabled = true;
            sceneView.sceneViewState.showParticleSystems = true;
            if (requiresRepaint)
                sceneView.Repaint();
        }
    }

    static void SetPlaybackHideFlags(Transform root)
    {
        if (root == null)
            return;

        root.gameObject.hideFlags = PlaybackFlags;
        for (int i = 0; i < root.childCount; i++)
            SetPlaybackHideFlags(root.GetChild(i));
    }

    void RegisterCartoonFxEditorPreview()
    {
        if (visualPreviewRoot == null)
            return;

        if (!cartoonFxPreviewBehavioursCached)
        {
            MonoBehaviour[] behaviours = visualPreviewRoot.GetComponentsInChildren<MonoBehaviour>(true);
            var previewBehaviours = new System.Collections.Generic.List<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour != null && behaviour.GetType().FullName == "CartoonFX.CFXR_Effect")
                    previewBehaviours.Add(behaviour);
            }

            cartoonFxPreviewBehaviours = previewBehaviours.ToArray();
            cartoonFxPreviewBehavioursCached = true;
        }

        for (int i = 0; i < cartoonFxPreviewBehaviours.Length; i++)
        {
            MonoBehaviour behaviour = cartoonFxPreviewBehaviours[i];
            if (behaviour == null)
                continue;

            System.Reflection.MethodInfo registerMethod = behaviour.GetType().GetMethod(
                "RegisterEditorUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            registerMethod?.Invoke(behaviour, null);
        }
    }

    void UnregisterCartoonFxEditorPreview()
    {
        for (int i = 0; i < cartoonFxPreviewBehaviours.Length; i++)
        {
            MonoBehaviour behaviour = cartoonFxPreviewBehaviours[i];
            if (behaviour == null)
                continue;

            System.Reflection.MethodInfo unregisterMethod = behaviour.GetType().GetMethod(
                "UnregisterEditorUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            unregisterMethod?.Invoke(behaviour, null);
        }

    }

    static class PreviewCoordinator
    {
        const string PlaybackNamePrefix = "__SkillVfxPlayback_";

        static readonly System.Collections.Generic.List<SkillVfxAuthoringEntry> activeEntries =
            new System.Collections.Generic.List<SkillVfxAuthoringEntry>();

        static double lastUpdateTime;
        static double nextOwnershipCheck;
        static float updateFps;

        public static event System.Action ActivityChanged;

        public static int ActiveCount => activeEntries.Count;
        public static float UpdateFps => updateFps;

        public static int ActiveParticleSystemCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < activeEntries.Count; i++)
                {
                    SkillVfxAuthoringEntry entry = activeEntries[i];
                    if (entry != null)
                        count += entry.visualPreviewParticleSystems.Length;
                }

                return count;
            }
        }

        public static int ActiveCartoonFxCallbackCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < activeEntries.Count; i++)
                {
                    SkillVfxAuthoringEntry entry = activeEntries[i];
                    if (entry == null)
                        continue;

                    for (int j = 0; j < entry.cartoonFxPreviewBehaviours.Length; j++)
                    {
                        if (entry.cartoonFxPreviewBehaviours[j] != null)
                            count++;
                    }
                }

                return count;
            }
        }

        [InitializeOnLoadMethod]
        static void Initialize()
        {
            EditorApplication.delayCall += CleanupOrphanedPlaybackObjects;
            Undo.undoRedoPerformed += QueueOrphanCleanup;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosed += _ => QueueOrphanCleanup();
            AssemblyReloadEvents.beforeAssemblyReload -= CleanupAll;
            AssemblyReloadEvents.beforeAssemblyReload += CleanupAll;
            EditorApplication.quitting -= CleanupAll;
            EditorApplication.quitting += CleanupAll;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        public static void Register(SkillVfxAuthoringEntry entry)
        {
            if (entry == null || activeEntries.Contains(entry))
                return;

            activeEntries.Add(entry);
            ActivityChanged?.Invoke();
        }

        public static void Unregister(SkillVfxAuthoringEntry entry)
        {
            if (!activeEntries.Remove(entry))
                return;

            if (activeEntries.Count == 0)
            {
                lastUpdateTime = 0d;
                updateFps = 0f;
            }

            ActivityChanged?.Invoke();
        }

        public static bool Update(double now)
        {
            bool hadWork = activeEntries.Count > 0;
            if (!hadWork)
                return false;

            if (lastUpdateTime > 0d)
            {
                float currentFps = (float)(1d / System.Math.Max(0.0001d, now - lastUpdateTime));
                updateFps = updateFps <= 0f ? currentFps : Mathf.Lerp(updateFps, currentFps, 0.2f);
            }

            lastUpdateTime = now;
            for (int i = activeEntries.Count - 1; i >= 0; i--)
            {
                SkillVfxAuthoringEntry entry = activeEntries[i];
                if (entry == null || !entry.UpdateVisualPreview(now))
                {
                    activeEntries.Remove(entry);
                    continue;
                }
            }

            if (activeEntries.Count == 0)
            {
                lastUpdateTime = 0d;
                updateFps = 0f;
                ActivityChanged?.Invoke();
            }

            return hadWork;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.EnteredPlayMode)
                CleanupAll();
        }

        static void CleanupAll()
        {
            while (activeEntries.Count > 0)
            {
                int index = activeEntries.Count - 1;
                SkillVfxAuthoringEntry entry = activeEntries[index];
                activeEntries.RemoveAt(index);
                if (entry != null)
                    entry.DestroyPlaybackPreview();
            }

            lastUpdateTime = 0d;
            updateFps = 0f;
            ActivityChanged?.Invoke();
            CleanupOrphanedPlaybackObjects();
        }

        public static void WatchPlaybackRoots()
        {
            EditorApplication.update -= CheckPlaybackOwnership;
            EditorApplication.update += CheckPlaybackOwnership;
        }

        static void CheckPlaybackOwnership()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < nextOwnershipCheck || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            nextOwnershipCheck = now + 1d;
            bool hasOwner = false;
            bool removed = false;
            foreach (var preview in Resources.FindObjectsOfTypeAll<SkillVfxPlaybackPreview>())
            {
                if (preview == null || !IsPlaybackObject(preview.gameObject))
                    continue;
                if (preview.Owner != null && preview.Owner.visualPreviewRoot == preview.gameObject)
                    hasOwner = true;
                else
                {
                    DestroyImmediate(preview.gameObject);
                    removed = true;
                }
            }
            if (removed)
                SceneView.RepaintAll();
            if (!hasOwner)
                EditorApplication.update -= CheckPlaybackOwnership;
        }

        static void QueueOrphanCleanup()
        {
            // Check after Undo or scene teardown has finished releasing owner references.
            EditorApplication.delayCall -= CleanupOrphanedPlaybackObjects;
            EditorApplication.delayCall += CleanupOrphanedPlaybackObjects;
        }

        static bool IsPlaybackObject(GameObject candidate)
        {
            // A detached preview can still render after Unity clears its scene handle.
            return candidate != null && !EditorUtility.IsPersistent(candidate) &&
                   (candidate.hideFlags & PlaybackFlags) == PlaybackFlags &&
                   candidate.name.StartsWith(PlaybackNamePrefix, System.StringComparison.Ordinal);
        }

        public static void CleanupOrphanedPlaybackObjects()
        {
            GameObject[] objects = Resources.FindObjectsOfTypeAll<GameObject>();
            SkillVfxAuthoringEntry[] entries = Resources.FindObjectsOfTypeAll<SkillVfxAuthoringEntry>();
            bool removed = false;
            for (int i = 0; i < objects.Length; i++)
            {
                GameObject candidate = objects[i];
                if (!IsPlaybackObject(candidate))
                {
                    continue;
                }

                bool hasOwner = false;
                for (int j = 0; j < entries.Length; j++)
                {
                    if (entries[j] != null && entries[j].visualPreviewRoot == candidate)
                    {
                        hasOwner = true;
                        break;
                    }
                }

                if (!hasOwner)
                {
                    DestroyImmediate(candidate);
                    removed = true;
                }
            }
            if (removed)
                SceneView.RepaintAll();
        }
    }

    GameObject FindAuthoredPrefabInstance()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (IsDirectPrefabInstanceRoot(child.gameObject))
                return child.gameObject;
        }

        return null;
    }

    static bool IsDirectPrefabInstanceRoot(GameObject candidate)
    {
        return candidate != null &&
               PrefabUtility.IsPartOfPrefabInstance(candidate) &&
               PrefabUtility.GetNearestPrefabInstanceRoot(candidate) == candidate;
    }
#endif
}
