using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Plays one AnimationClip or a masked upper-body overlay for scene preview, with an edit-mode root motion toggle.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("Animation/Solo Root Motion Preview")]
[DefaultExecutionOrder(DefaultExecutionOrder)]
public sealed class SoloRootMotionPreview : MonoBehaviour, IAnimationClipSource
{
    public enum PreviewMode
    {
        SingleClip = 0,
        UpperBody = 1,
    }

    public const int DefaultExecutionOrder = -5000;
    private const float RootMotionScrubStep = 1f / 30f;
    private const int MaxRootMotionScrubSteps = 300;

    [Serializable]
    private struct TransformPose
    {
        public Transform transform;
        public Vector3 localPosition;
        public Quaternion localRotation;
        public Vector3 localScale;

        public TransformPose(Transform transform)
        {
            this.transform = transform;
            localPosition = transform.localPosition;
            localRotation = transform.localRotation;
            localScale = transform.localScale;
        }

        public void Restore()
        {
            if (transform == null)
                return;

            transform.localPosition = localPosition;
            transform.localRotation = localRotation;
            transform.localScale = localScale;
        }
    }

    [SerializeField, Tooltip("Animator ของตัวละครหรือโมเดลที่ component นี้ใช้ควบคุม preview")]
    private Animator animator;

    [SerializeField, Tooltip("โหมดการสร้าง preview graph: เล่นคลิปเดียว หรือซ้อนคลิปช่วงบน")]
    private PreviewMode previewMode;

    [SerializeField, Tooltip("คลิปหลักที่ใช้ preview ถ้าเป็น Upper Body จะเป็น locomotion/base clip")]
    private AnimationClip clip;

    [SerializeField, Tooltip("คลิปช่วงบนที่จะซ้อนทับบน base clip ในโหมด Upper Body")]
    private AnimationClip upperBodyClip;

    [SerializeField, Tooltip("AvatarMask ของ layer ช่วงบน เว้นว่างได้เฉพาะกรณีต้องการให้ overlay กระทบทั้งตัว")]
    private AvatarMask upperBodyMask;

    [SerializeField, Range(0f, 1f), Tooltip("น้ำหนัก blend ของ layer ช่วงบน")]
    private float upperBodyWeight = 1f;

    [SerializeField] private AnimationClip transitionFromBaseClip;
    [SerializeField] private AnimationClip transitionFromUpperClip;
    [SerializeField, Range(0f, 1f)] private float baseTransitionWeight = 1f;
    [SerializeField, Range(0f, 1f)] private float upperTransitionWeight = 1f;


    [SerializeField, Range(0f, 1f), Tooltip("เวลาเริ่มต้นของ preview ในช่วง 0 ถึง 1")]
    private float normalizedStartTime;

    [SerializeField, Tooltip("ความเร็วในการเล่น preview")]
    private float speed = 1f;

    [SerializeField, Tooltip("ให้ root motion ขยับ transform ของ Animator ระหว่าง preview")]
    private bool applyRootMotion;

    [SerializeField, Tooltip("เมื่อปิด component ให้หยุดและ rewind preview กลับจุดเริ่ม")]
    private bool stopOnDisable = true;

    private PlayableGraph graph;
    private AnimationClipPlayable playable;
    private AnimationClipPlayable upperBodyPlayable;
    private AnimationLayerMixerPlayable layerMixer;
    private AnimationMixerPlayable baseTransitionMixer, upperTransitionMixer;
    private AnimationClipPlayable fromBasePlayable, fromUpperPlayable;
    private AnimationClip activeFromBaseClip, activeFromUpperClip;
    private bool isPlaying;
    private bool hasCachedAnimatorRootMotion;
    private bool cachedAnimatorRootMotion;
    private Animator cachedAnimator;
    private PreviewMode activePreviewMode;
    private AnimationClip activeClip;
    private AnimationClip activeUpperBodyClip;
    private AvatarMask activeUpperBodyMask;
    private bool hasPreviewOrigin;
    private Vector3 previewOriginPosition;
    private Quaternion previewOriginRotation;
    private Vector3 previewOriginScale;

    [SerializeField, HideInInspector]
    private bool hasRestorePose;

    [SerializeField, HideInInspector]
    private Transform restorePoseRoot;

    [SerializeField, HideInInspector]
    private TransformPose[] restorePose = Array.Empty<TransformPose>();

#if UNITY_EDITOR
    [SerializeField, Tooltip("ให้ clip ถูก apply อัตโนมัติใน Edit Mode")]
    private bool applyInEditMode = true;

    private double lastEditorUpdateTime;
#endif

    public Animator Animator
    {
        get => animator;
        set
        {
            if (animator == value)
                return;

            StopPreview(false);
            animator = value;
            Play();
        }
    }

    public PreviewMode Mode
    {
        get => previewMode;
        set
        {
            if (previewMode == value)
                return;

            previewMode = value;
            Play();
        }
    }

    public AnimationClip Clip
    {
        get => clip;
        set
        {
            if (clip == value)
                return;

            clip = value;
            Play();
        }
    }

    public AnimationClip UpperBodyClip
    {
        get => upperBodyClip;
        set
        {
            if (upperBodyClip == value)
                return;

            upperBodyClip = value;
            Play();
        }
    }

    public AvatarMask UpperBodyMask
    {
        get => upperBodyMask;
        set
        {
            if (upperBodyMask == value)
                return;

            upperBodyMask = value;
            Play();
        }
    }

    public float UpperBodyWeight
    {
        get => upperBodyWeight;
        set
        {
            upperBodyWeight = Mathf.Clamp01(value);
            ApplyUpperBodyLayerSettings();
        }
    }

    public float Length { get; private set; } = float.NaN;
    public bool IsLooping { get; private set; }
    public bool IsInitialized => graph.IsValid();

    public bool IsPlaying
    {
        get => isPlaying;
        set
        {
            if (value)
                Play();
            else
                Pause();
        }
    }

    public float NormalizedStartTime
    {
        get => normalizedStartTime;
        set => normalizedStartTime = Mathf.Clamp01(value);
    }

    public float Time
    {
        get
        {
            if (playable.IsValid())
                return (float)playable.GetTime();

            return float.IsNaN(Length) ? 0f : normalizedStartTime * Length;
        }
        set
        {
            if (!playable.IsValid())
                return;

            SetPreviewTime(value);
        }
    }

    public float NormalizedTime
    {
        get
        {
            if (Length <= 0f)
                return 0f;

            return Time / Length;
        }
        set
        {
            if (Length <= 0f)
                return;

            Time = value * Length;
        }
    }

    public float Speed
    {
        get => speed;
        set
        {
            speed = value;
            ApplyPlayableSpeedSettings();
        }
    }

    public bool ApplyRootMotion
    {
        get => applyRootMotion;
        set
        {
            if (applyRootMotion == value)
                return;

            applyRootMotion = value;
            ApplyAnimatorRootMotionSetting();
        }
    }

    public bool StopOnDisable
    {
        get => stopOnDisable;
        set => stopOnDisable = value;
    }

#if UNITY_EDITOR
    public bool ApplyInEditMode
    {
        get => applyInEditMode;
        set
        {
            if (applyInEditMode == value)
                return;

            applyInEditMode = value;
            if (!Application.isPlaying)
            {
                if (applyInEditMode && enabled)
                    Play();
                else
                    StopPreview(false);
            }
        }
    }
#endif

#if UNITY_EDITOR
    private void Reset()
    {
        animator = GetComponent<Animator>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator == null)
            animator = GetComponentInParent<Animator>();

        CacheRestorePose();
    }

    private void OnValidate()
    {
        normalizedStartTime = Mathf.Clamp01(normalizedStartTime);
        upperBodyWeight = Mathf.Clamp01(upperBodyWeight);
        if (Application.isPlaying)
            return;

        ApplyAnimatorRootMotionSetting();
        ApplyUpperBodyLayerSettings();

        if (applyInEditMode && enabled)
        {
            if (!IsInitialized || IsGraphConfigurationDirty())
            {
                Play();
            }
            else if (playable.IsValid())
            {
                SetTime(normalizedStartTime * Length);
                Evaluate(0f);
            }
        }
        else
        {
            StopPreview(false);
        }
    }
#endif

    public void Play()
    {
        Play(clip);
    }

    public void Play(AnimationClip previewClip)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && !applyInEditMode)
            return;
#endif

        if (previewClip == null)
        {
            Length = 0f;
            IsLooping = false;
            StopPreview(false);
            return;
        }

        clip = previewClip;
        Length = GetPreviewLength(clip);
        IsLooping = GetPreviewLooping(clip);

        if (animator == null)
        {
            StopPreview(false);
            return;
        }

        EnsureRestorePoseCached();

        if (!hasPreviewOrigin)
            CachePreviewOrigin();

        ApplyAnimatorRootMotionSetting();

        if (graph.IsValid())
            graph.Destroy();

        CreatePlayableGraph();
        ApplyPlayableSpeedSettings();
        SetTime(normalizedStartTime * Length);

        if (speed != 0f)
        {
            isPlaying = true;
            graph.Play();
        }
        else
        {
            isPlaying = false;
            graph.Stop();
        }

        Evaluate(0f);

#if UNITY_EDITOR
        RegisterEditorUpdate();
#endif
    }

    public void Pause()
    {
        isPlaying = false;

        if (graph.IsValid())
            graph.Stop();
    }

    public void Rewind()
    {
        if (!IsInitialized)
            Play();

        if (playable.IsValid())
        {
            RestorePreviewRootToOrigin();
            SetTime(normalizedStartTime * Length);
            Evaluate(0f);
        }
    }

    public void ResetPreviewOrigin()
    {
        Transform previewRoot = GetPreviewRoot();
        if (previewRoot == null)
            return;

        if (!hasPreviewOrigin)
            CachePreviewOrigin();

        RestorePreviewRootToOrigin();

        Rewind();
    }

    public void Evaluate()
    {
        Evaluate(0f);
    }

    public void RefreshPreviewPose()
    {
        if (!playable.IsValid())
            return;

        SetTime(Time);
        Evaluate(0f);
    }

    public void Evaluate(float deltaTime)
    {
        if (!graph.IsValid())
            return;

        ApplyAnimatorRootMotionSetting();
        ApplyUpperBodyLayerSettings();
        graph.Evaluate(deltaTime);
    }

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (applyInEditMode)
                Play();

            RegisterEditorUpdate();
            return;
        }
#endif

        Play();
    }

    private void LateUpdate()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
            return;
#endif

        if (isPlaying && graph.IsValid())
            Evaluate(UnityEngine.Time.deltaTime);

        StopAtClipEndIfNeeded();
    }

    private void OnDisable()
    {
        if (stopOnDisable)
        {
            Rewind();
            StopPreview(true);
        }
        else
        {
            Pause();
            RestoreAnimatorRootMotionSetting();
        }

#if UNITY_EDITOR
        UnregisterEditorUpdate();
#endif
    }

    private void OnDestroy()
    {
        StopPreview(true);
        RestoreCachedPose();

#if UNITY_EDITOR
        UnregisterEditorUpdate();
#endif
    }

    private void StopPreview(bool clearOrigin)
    {
        isPlaying = false;

        if (graph.IsValid())
        {
            graph.Stop();
            graph.Destroy();
        }

        RestoreAnimatorRootMotionSetting();

        if (clearOrigin)
            hasPreviewOrigin = false;
    }

    private void StopAtClipEndIfNeeded()
    {
        if (!isPlaying ||
            IsLooping ||
            !playable.IsValid())
            return;

        float currentTime = (float)playable.GetTime();
        if (speed >= 0f && currentTime >= Length)
        {
            Pause();
            Time = Length;
        }
        else if (speed < 0f && currentTime <= 0f)
        {
            Pause();
            Time = 0f;
        }
    }

    private void SetTime(double value)
    {
        SetPlayableTime(playable, value);
        SetPlayableTime(fromBasePlayable, value);
        SetPlayableTime(fromUpperPlayable, value);

        if (upperBodyPlayable.IsValid())
            SetPlayableTime(upperBodyPlayable, value);
    }

    private void SetPreviewTime(double value)
    {
        if (!playable.IsValid())
            return;

        double targetTime = ClampPreviewTime(value);

        if (ShouldScrubRootMotion())
        {
            ScrubRootMotionToTime(targetTime);
            return;
        }

        SetTime(targetTime);
        Evaluate(0f);
    }

    private double ClampPreviewTime(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return 0d;

        if (Length <= 0f)
            return 0d;

        return Math.Max(0d, Math.Min(value, Length));
    }

    private bool ShouldScrubRootMotion()
    {
#if UNITY_EDITOR
        return applyRootMotion && !Application.isPlaying;
#else
        return false;
#endif
    }

    private void ScrubRootMotionToTime(double targetTime)
    {
        if (!playable.IsValid())
            return;

        if (!hasPreviewOrigin)
            CachePreviewOrigin();

        RestorePreviewRootToOrigin();
        ApplyAnimatorRootMotionSetting();

        bool wasPlaying = isPlaying;
        double startTime = ClampPreviewTime(normalizedStartTime * Length);
        double deltaTime = targetTime - startTime;
        double direction = Math.Sign(deltaTime);
        double remaining = Math.Abs(deltaTime);

        graph.Play();
        SetTime(startTime);

        SetPlayableSpeed(0d);
        graph.Evaluate(0f);

        if (remaining > 0.0001d)
        {
            SetPlayableSpeed(direction);

            double stepSize = Math.Max(RootMotionScrubStep, remaining / MaxRootMotionScrubSteps);
            while (remaining > 0.0001d)
            {
                float step = (float)Math.Min(remaining, stepSize);
                graph.Evaluate(step);
                remaining -= step;
            }
        }

        SetTime(targetTime);
        ApplyPlayableSpeedSettings();

        if (wasPlaying)
            graph.Play();
        else
            graph.Stop();


#if UNITY_EDITOR
        lastEditorUpdateTime = EditorApplication.timeSinceStartup;
#endif
    }

    private void EnsureRestorePoseCached()
    {
        Transform previewRoot = GetPreviewRoot();
        if (previewRoot == null)
            return;

        if (hasRestorePose && restorePoseRoot == previewRoot && restorePose != null && restorePose.Length > 0)
            return;

        CacheRestorePose();
    }

    private void CacheRestorePose()
    {
        Transform previewRoot = GetPreviewRoot();
        if (previewRoot == null)
            return;

        Transform[] transforms = previewRoot.GetComponentsInChildren<Transform>(true);
        restorePose = new TransformPose[transforms.Length];

        for (int i = 0; i < transforms.Length; i++)
            restorePose[i] = new TransformPose(transforms[i]);

        restorePoseRoot = previewRoot;
        hasRestorePose = true;
    }

    private void RestoreCachedPose()
    {
        if (!hasRestorePose || restorePose == null)
            return;

        for (int i = 0; i < restorePose.Length; i++)
            restorePose[i].Restore();
    }

    private void CachePreviewOrigin()
    {
        Transform previewRoot = GetPreviewRoot();
        if (previewRoot == null)
            return;

        previewOriginPosition = previewRoot.position;
        previewOriginRotation = previewRoot.rotation;
        previewOriginScale = previewRoot.localScale;
        hasPreviewOrigin = true;
    }

    private void RestorePreviewRootToOrigin()
    {
        if (!hasPreviewOrigin)
            return;

        Transform previewRoot = GetPreviewRoot();
        if (previewRoot == null)
            return;

        previewRoot.SetPositionAndRotation(previewOriginPosition, previewOriginRotation);
        previewRoot.localScale = previewOriginScale;
    }

    internal Transform GetPreviewRoot()
    {
        return animator != null ? animator.transform : transform;
    }

    private void ApplyAnimatorRootMotionSetting()
    {
        if (animator == null)
            return;

        if (!hasCachedAnimatorRootMotion || cachedAnimator != animator)
        {
            RestoreAnimatorRootMotionSetting();
            cachedAnimator = animator;
            cachedAnimatorRootMotion = animator.applyRootMotion;
            hasCachedAnimatorRootMotion = true;
        }

        if (animator.applyRootMotion != applyRootMotion)
            animator.applyRootMotion = applyRootMotion;
    }

    private void RestoreAnimatorRootMotionSetting()
    {
        if (!hasCachedAnimatorRootMotion || cachedAnimator == null)
            return;

        cachedAnimator.applyRootMotion = cachedAnimatorRootMotion;
        cachedAnimator = null;
        hasCachedAnimatorRootMotion = false;
    }

    private void CreatePlayableGraph()
    {
        if (ShouldBuildUpperBodyGraph())
            CreateUpperBodyPlayableGraph();
        else
            playable = AnimationPlayableUtilities.PlayClip(animator, clip, out graph);

        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        MarkGraphConfiguration();
    }

    private bool ShouldBuildUpperBodyGraph()
    {
        return previewMode == PreviewMode.UpperBody && upperBodyClip != null;
    }

    private void CreateUpperBodyPlayableGraph()
    {
        graph = PlayableGraph.Create($"{nameof(SoloRootMotionPreview)} Upper Body");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

        AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        playable = AnimationClipPlayable.Create(graph, clip);
        upperBodyPlayable = AnimationClipPlayable.Create(graph, upperBodyClip);
        layerMixer = AnimationLayerMixerPlayable.Create(graph, 2);

        baseTransitionMixer = AnimationMixerPlayable.Create(graph, 2);
        upperTransitionMixer = AnimationMixerPlayable.Create(graph, 2);
        graph.Connect(playable, 0, baseTransitionMixer, 1);
        graph.Connect(upperBodyPlayable, 0, upperTransitionMixer, 1);
        if (transitionFromBaseClip != null)
        {
            fromBasePlayable = AnimationClipPlayable.Create(graph, transitionFromBaseClip);
            graph.Connect(fromBasePlayable, 0, baseTransitionMixer, 0);
        }
        if (transitionFromUpperClip != null)
        {
            fromUpperPlayable = AnimationClipPlayable.Create(graph, transitionFromUpperClip);
            graph.Connect(fromUpperPlayable, 0, upperTransitionMixer, 0);
        }
        graph.Connect(baseTransitionMixer, 0, layerMixer, 0);
        graph.Connect(upperTransitionMixer, 0, layerMixer, 1);

        layerMixer.SetInputWeight(0, 1f);
        ApplyUpperBodyLayerSettings();

        output.SetSourcePlayable(layerMixer);
    }

    private float GetPreviewLength(AnimationClip baseClip)
    {
        float length = baseClip != null ? baseClip.length : 0f;

        if (previewMode == PreviewMode.UpperBody && upperBodyClip != null)
            length = Mathf.Max(length, upperBodyClip.length);
        if (previewMode == PreviewMode.UpperBody && transitionFromBaseClip != null)
            length = Mathf.Max(length, transitionFromBaseClip.length);
        if (previewMode == PreviewMode.UpperBody && transitionFromUpperClip != null)
            length = Mathf.Max(length, transitionFromUpperClip.length);

        return length;
    }

    private bool GetPreviewLooping(AnimationClip baseClip)
    {
        if (baseClip == null)
            return false;

        if (previewMode != PreviewMode.UpperBody || upperBodyClip == null)
            return baseClip.isLooping;

        return baseClip.isLooping && upperBodyClip.isLooping;
    }

    private bool IsGraphConfigurationDirty()
    {
        return activePreviewMode != previewMode ||
               activeClip != clip ||
               activeUpperBodyClip != upperBodyClip ||
               activeUpperBodyMask != upperBodyMask ||
               activeFromBaseClip != transitionFromBaseClip || activeFromUpperClip != transitionFromUpperClip;
    }

    private void MarkGraphConfiguration()
    {
        activePreviewMode = previewMode;
        activeClip = clip;
        activeUpperBodyClip = upperBodyClip;
        activeUpperBodyMask = upperBodyMask;
        activeFromBaseClip = transitionFromBaseClip;
        activeFromUpperClip = transitionFromUpperClip;
    }

    private void ApplyUpperBodyLayerSettings()
    {
        if (!layerMixer.IsValid())
            return;

        layerMixer.SetInputWeight(0, 1f);
        layerMixer.SetInputWeight(1, upperBodyWeight);
        float baseWeight = transitionFromBaseClip != null ? Mathf.Clamp01(baseTransitionWeight) : 1f;
        float upperWeight = transitionFromUpperClip != null ? Mathf.Clamp01(upperTransitionWeight) : 1f;
        if (baseTransitionMixer.IsValid())
        {
            baseTransitionMixer.SetInputWeight(0, 1f - baseWeight);
            baseTransitionMixer.SetInputWeight(1, baseWeight);
        }
        if (upperTransitionMixer.IsValid())
        {
            upperTransitionMixer.SetInputWeight(0, 1f - upperWeight);
            upperTransitionMixer.SetInputWeight(1, upperWeight);
        }

        if (upperBodyMask != null)
            layerMixer.SetLayerMaskFromAvatarMask(1, upperBodyMask);
    }

    private void ApplyPlayableSpeedSettings()
    {
        SetPlayableSpeed(speed);
    }

    private void SetPlayableSpeed(double value)
    {
        if (fromBasePlayable.IsValid()) fromBasePlayable.SetSpeed(value);
        if (fromUpperPlayable.IsValid()) fromUpperPlayable.SetSpeed(value);
        if (playable.IsValid())
            playable.SetSpeed(value);

        if (upperBodyPlayable.IsValid())
            upperBodyPlayable.SetSpeed(value);
    }

    private static void SetPlayableTime(AnimationClipPlayable target, double value)
    {
        if (!target.IsValid())
            return;

        target.SetTime(value);
        target.SetTime(value);
    }

    public void GetAnimationClips(List<AnimationClip> clips)
    {
        if (transitionFromBaseClip != null) clips.Add(transitionFromBaseClip);
        if (transitionFromUpperClip != null) clips.Add(transitionFromUpperClip);
        if (clip != null)
            clips.Add(clip);

        if (upperBodyClip != null && upperBodyClip != clip)
            clips.Add(upperBodyClip);
    }

#if UNITY_EDITOR
    private void RegisterEditorUpdate()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        lastEditorUpdateTime = EditorApplication.timeSinceStartup;
    }

    private void UnregisterEditorUpdate()
    {
        EditorApplication.update -= OnEditorUpdate;
    }

    private void OnEditorUpdate()
    {
        if (Application.isPlaying ||
            !this ||
            !enabled ||
            !applyInEditMode)
        {
            UnregisterEditorUpdate();
            return;
        }

        if (!isPlaying ||
            !graph.IsValid())
        {
            lastEditorUpdateTime = EditorApplication.timeSinceStartup;
            return;
        }

        double currentTime = EditorApplication.timeSinceStartup;
        float deltaTime = Mathf.Min((float)(currentTime - lastEditorUpdateTime), 0.1f);
        lastEditorUpdateTime = currentTime;

        Evaluate(deltaTime);
        StopAtClipEndIfNeeded();

        SceneView.RepaintAll();
    }

#endif
}

#if UNITY_EDITOR
[CustomEditor(typeof(SoloRootMotionPreview))]
internal sealed class SoloRootMotionPreviewEditor : Editor
{
    private SerializedProperty animatorProperty;
    private SerializedProperty previewModeProperty;
    private SerializedProperty clipProperty;
    private SerializedProperty upperBodyClipProperty;
    private SerializedProperty upperBodyMaskProperty;
    private SerializedProperty upperBodyWeightProperty;
    private SerializedProperty applyInEditModeProperty;
    private SerializedProperty applyRootMotionProperty;
    private SerializedProperty normalizedStartTimeProperty;
    private SerializedProperty speedProperty;
    private SerializedProperty stopOnDisableProperty;

    private static GUIContent Tip(string text, string tooltip)
    {
        return new GUIContent(text, tooltip);
    }

    private static bool TipButton(string text, string tooltip, params GUILayoutOption[] options)
    {
        return GUILayout.Button(Tip(text, tooltip), options);
    }

    private void OnEnable()
    {
        animatorProperty = serializedObject.FindProperty("animator");
        previewModeProperty = serializedObject.FindProperty("previewMode");
        clipProperty = serializedObject.FindProperty("clip");
        upperBodyClipProperty = serializedObject.FindProperty("upperBodyClip");
        upperBodyMaskProperty = serializedObject.FindProperty("upperBodyMask");
        upperBodyWeightProperty = serializedObject.FindProperty("upperBodyWeight");
        applyInEditModeProperty = serializedObject.FindProperty("applyInEditMode");
        applyRootMotionProperty = serializedObject.FindProperty("applyRootMotion");
        normalizedStartTimeProperty = serializedObject.FindProperty("normalizedStartTime");
        speedProperty = serializedObject.FindProperty("speed");
        stopOnDisableProperty = serializedObject.FindProperty("stopOnDisable");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var preview = (SoloRootMotionPreview)target;
        bool isUpperBodyMode = previewModeProperty.enumValueIndex == (int)SoloRootMotionPreview.PreviewMode.UpperBody;

        DrawSectionHeader("Preview Setup", "ตั้งค่า Animator และคลิปหลักที่จะใช้ preview");
        EditorGUILayout.PropertyField(animatorProperty, Tip("Animator", "Animator ของตัวละครหรือโมเดลที่ต้องการ preview"));
        EditorGUILayout.PropertyField(previewModeProperty, Tip("Preview Mode", "Single Clip = เล่นคลิปเดียว, Upper Body = เล่น locomotion พร้อมคลิปช่วงบน"));

        GUIContent clipLabel = isUpperBodyMode
            ? Tip("Base Clip", "คลิป locomotion หลัก เช่น เดินหน้า ถอยหลัง หรือ strafe")
            : Tip("Clip", "คลิป animation ที่ต้องการ preview");

        EditorGUILayout.PropertyField(clipProperty, clipLabel);

        if (isUpperBodyMode)
        {
            EditorGUILayout.PropertyField(upperBodyClipProperty, Tip("Upper Body Clip", "คลิปช่วงบนที่จะซ้อนทับบน Base Clip เช่น ยิง เล็ง หรือ reload"));
            EditorGUILayout.PropertyField(upperBodyMaskProperty, Tip("Upper Body Mask", "AvatarMask สำหรับจำกัดให้คลิปช่วงบนกระทบเฉพาะกระดูกที่ต้องการ"));
            EditorGUILayout.PropertyField(upperBodyWeightProperty, Tip("Upper Body Weight", "น้ำหนักของ layer ช่วงบน 0 = ไม่ใช้, 1 = ใช้เต็ม"));

            if (upperBodyClipProperty.objectReferenceValue == null)
                EditorGUILayout.HelpBox("ยังไม่ได้ใส่ Upper Body Clip ดังนั้น preview จะเล่นเฉพาะ Base Clip", MessageType.Info);

            if (upperBodyMaskProperty.objectReferenceValue == null)
                EditorGUILayout.HelpBox("ยังไม่ได้ใส่ Upper Body Mask ดังนั้น overlay จะกระทบทั้งตัว", MessageType.Warning);
        }

        DrawSectionHeader("Playback", "ตั้งค่าวิธีเล่น preview ใน Scene และ Play Mode");
        EditorGUILayout.PropertyField(applyInEditModeProperty, Tip("Apply In Edit Mode", "เปิดให้ preview ทำงานใน Edit Mode โดยไม่ต้องเข้า Play Mode"));
        EditorGUILayout.PropertyField(applyRootMotionProperty, Tip("Apply Root Motion", "ให้ root motion จากคลิปขยับ transform ตอน preview"));
        EditorGUILayout.PropertyField(normalizedStartTimeProperty, Tip("Normalized Start Time", "เวลาเริ่มต้นของคลิปในช่วง 0 ถึง 1"));
        EditorGUILayout.PropertyField(speedProperty, Tip("Speed", "ความเร็วในการเล่น preview"));
        EditorGUILayout.PropertyField(stopOnDisableProperty, Tip("Stop On Disable", "เมื่อปิด component ให้หยุดและ rewind preview กลับจุดเริ่ม"));

        if (isUpperBodyMode)
        {
            DrawSectionHeader("Transition Preview", "เลือกคลิปต้นทางแล้วเลื่อนน้ำหนักเพื่อดูช่วง fade ไปยังคู่คลิปปัจจุบัน");
            EditorGUILayout.PropertyField(serializedObject.FindProperty("transitionFromBaseClip"), new GUIContent("From Base Clip"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("baseTransitionWeight"), new GUIContent("Base Fade To Current"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("transitionFromUpperClip"), new GUIContent("From Upper Clip"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("upperTransitionWeight"), new GUIContent("Upper Fade To Current"));
        }

        bool changed = serializedObject.ApplyModifiedProperties();
        if (changed && preview.enabled)
        {
            if (Application.isPlaying)
                preview.Play();
            else
                preview.RefreshPreviewPose();
        }


        DrawSectionHeader("Preview Controls", "ควบคุมการเล่นและ scrub เวลา preview");
        using (new EditorGUI.DisabledScope(preview.Clip == null || preview.Animator == null))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (TipButton("Play", "เริ่มหรือเล่น preview ต่อจากเวลาปัจจุบัน"))
                {
                    CommitInspectorChanges(preview);
                    preview.Play();
                }

                if (TipButton("Pause", "หยุด preview ไว้ที่ pose ปัจจุบันเพื่อจูน offset"))
                {
                    CommitInspectorChanges(preview);
                    preview.Pause();
                }

                if (TipButton("Rewind", "ย้อน preview กลับไปเวลาเริ่มต้น"))
                {
                    CommitInspectorChanges(preview);
                    preview.Rewind();
                }
            }

            if (TipButton("Reset Preview Origin", "ตั้งจุด origin ปัจจุบันใหม่สำหรับ root motion preview"))
            {
                CommitInspectorChanges(preview);
                preview.ResetPreviewOrigin();
            }

            EditorGUI.BeginChangeCheck();
            float normalizedTime = EditorGUILayout.Slider(Tip("Normalized Time", "เลื่อนเวลา preview แบบ normalized 0 ถึง 1"), preview.NormalizedTime, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(preview.GetPreviewRoot(), "Scrub Animation Preview");
                preview.NormalizedTime = normalizedTime;
            }
        }

        DrawSectionHeader("Status", "ข้อมูลสถานะของ preview graph ปัจจุบัน");
        EditorGUILayout.LabelField(Tip("Length", "ความยาว preview เป็นวินาที"), new GUIContent(preview.Length.ToString("0.###")));
        EditorGUILayout.LabelField(Tip("Looping", "บอกว่าคลิป preview loop ได้หรือไม่"), new GUIContent(preview.IsLooping ? "True" : "False"));
        EditorGUILayout.LabelField(Tip("Initialized", "บอกว่า PlayableGraph ถูกสร้างแล้วหรือยัง"), new GUIContent(preview.IsInitialized ? "True" : "False"));
    }

    private void DrawSectionHeader(string label, string tooltip = "")
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField(Tip(label, tooltip), EditorStyles.boldLabel);
    }

    private void CommitInspectorChanges(SoloRootMotionPreview preview)
    {
        EditorGUIUtility.editingTextField = false;
        GUI.FocusControl(null);
        serializedObject.ApplyModifiedProperties();
    }

}
#endif
