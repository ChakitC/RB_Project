using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;

/// <summary>Authority for the gameplay output. Its lifetime is independent of the TPS driver.</summary>
public static class GameplayCameraDirector
{
    // Rows are active shots, columns are incoming shots in GameplayCameraShot order.
    //                         TPS    Parry  Follow  NPC    Intro  Skill  Dialogue
    static readonly bool[,] allowed =
    {
        /* Gameplay */      { false, true,  true,   true,  true,  true,  true  },
        /* Parry */         { false, true,  true,   true,  true,  true,  true  },
        /* FollowUp */      { false, false, true,   true,  true,  true,  true  },
        /* Npc */           { false, false, false,  false, false, false, false },
        /* StageIntro */    { false, false, false,  false, false, false, false },
        /* SkillCutscene */ { false, false, false,  false, false, false, false },
        /* Dialogue */      { false, false, false,  false, false, false, false }
    };

    static CameraShotHandle current;
    static float cinematicAvailableAt;
    static int publishedFrame = -1;
    static GameplayCameraController suspendedRig;
    static CinemachineCamera presentationCamera;
    static PrioritySettings previousPriority;

    internal static GameplayCameraController Rig { get; private set; }

    internal static void Register(GameplayCameraController rig) => Rig = rig;

    public static bool HasRig => Rig != null;
    public static bool RigRunning => HasRig && Rig.isActiveAndEnabled;
    public static Camera OutputCamera
    {
        get
        {
            var camera = HasRig ? Rig.GameplayCamera : null;
            return camera != null && camera.isActiveAndEnabled ? camera : StandaloneCamera;
        }
    }
    internal static CinemachineBrain OutputBrain => OutputCamera != null ? OutputCamera.GetComponent<CinemachineBrain>() : null;
    // The output and its authored URP overlays are the only cameras owned by this viewport.
    internal static IEnumerable<Camera> OutputStack()
    {
        Camera output = OutputCamera;
        if (output == null) yield break;
        yield return output;
        if (!output.TryGetComponent(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Base)
            yield break;
        var stack = data.cameraStack;
        if (stack == null) yield break;
        foreach (var overlay in stack)
            if (overlay != null) yield return overlay;
    }

    internal static Camera StandaloneCamera => Camera.main;
    public static Vector3 PlanarForward => HasRig ? Rig.PlanarForward : Vector3.forward;
    public static bool HasCombatAlignment => HasRig && Rig.HasCombatAlignment;
    public static bool GameplayInputEnabled => !PresentationActive && (!HasRig || Rig.GameplayInputEnabled);
    public static bool PresentationActive => CurrentKind >= GameplayCameraShot.Npc;
    public static GameplayCameraShot CurrentKind
    {
        get
        {
            if (current?.Owner is UnityEngine.Object owner && owner == null)
                Release(current, CameraShotEnd.Immediate);
            return current?.Kind ?? GameplayCameraShot.Gameplay;
        }
    }
    public static bool IsCinematicPlaying => IsCinematic(CurrentKind);
    public static bool IsDefensiveParryShotActive => HasRig && Rig.IsDefensiveParryShotActive;
    public static float CompanionFadeRadius => HasRig ? Rig.CompanionFadeRadius : 0f;
    public static bool IsDefensiveParryParticipant(CharacteContext actor) => HasRig && Rig.IsDefensiveParryParticipant(actor);
    public static bool IsCooperativeParryShotMirrored(object owner) => HasRig && Rig.IsCooperativeParryShotMirrored(owner);

    public static event Action<Camera> OutputUpdated;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        current = null;
        Rig = null;
        suspendedRig = null;
        presentationCamera = null;
        cinematicAvailableAt = 0f;
        publishedFrame = -1;
        OutputUpdated = null;
        CinemachineCore.CameraUpdatedEvent.RemoveListener(OnBrainUpdated);
        CinemachineCore.CameraUpdatedEvent.AddListener(OnBrainUpdated);
        Camera.onPreCull -= PublishOutput;
        Camera.onPreCull += PublishOutput;
        RenderPipelineManager.beginCameraRendering -= OnBeginRendering;
        RenderPipelineManager.beginCameraRendering += OnBeginRendering;
    }

    static void OnBrainUpdated(CinemachineBrain brain)
    {
        if (brain != null) PublishOutput(brain.OutputCamera);
    }

    static void OnBeginRendering(ScriptableRenderContext context, Camera camera) => PublishOutput(camera);

    static void PublishOutput(Camera camera)
    {
        if (OutputUpdated == null || publishedFrame == Time.frameCount || camera == null || camera != OutputCamera) return;
        publishedFrame = Time.frameCount;
        OutputUpdated.Invoke(camera);
    }

    internal static bool OwnsCinematic(object owner) => IsCinematicPlaying && ReferenceEquals(current.Owner, owner);

    static bool IsCinematic(GameplayCameraShot kind) => kind == GameplayCameraShot.StageIntro ||
        kind == GameplayCameraShot.SkillCutscene || kind == GameplayCameraShot.Dialogue;

    public static bool CanInterrupt(GameplayCameraShot active, GameplayCameraShot incoming) =>
        (uint)active < allowed.GetLength(0) && (uint)incoming < allowed.GetLength(1) &&
        allowed[(int)active, (int)incoming];

    public static bool TryBeginShot(object owner, GameplayCameraShot kind, out CameraShotHandle handle)
        => TryGrant(owner, kind, false, out handle);

    // The TPS driver can carry the blend across successive configured shots of the same kind.
    internal static bool TryBeginCombatShot(object owner, GameplayCameraShot kind, out CameraShotHandle handle)
        => TryGrant(owner, kind, true, out handle);

    static bool TryGrant(object owner, GameplayCameraShot kind, bool keepCombatBlend, out CameraShotHandle handle)
    {
        handle = null;
        if (owner == null || owner is UnityEngine.Object obj && obj == null ||
            !CanInterrupt(CurrentKind, kind) || IsCinematic(kind) && Time.unscaledTime < cinematicAvailableAt)
            return false;

        if (HasRig && current != null && (!keepCombatBlend || current.Kind != kind))
            Rig.CancelCombatShot(current);
        current = handle = new CameraShotHandle(owner, kind);
        return true;
    }

    public static bool IsCurrent(CameraShotHandle handle) => handle != null && ReferenceEquals(handle, current);

    public static void Release(CameraShotHandle handle, CameraShotEnd endMode = CameraShotEnd.BlendOut)
    {
        if (!IsCurrent(handle)) return;
        if (HasRig && Rig.ReleaseCombatShot(handle, endMode)) return;
        HideVirtualShot(handle);
        if (suspendedRig != null)
        {
            var restore = suspendedRig;
            suspendedRig = null;
            restore.enabled = true;
        }
        if (IsCinematic(handle.Kind))
            cinematicAvailableAt = Time.unscaledTime + CutsceneDirector.CooldownSeconds;
        Finish(handle);
    }

    internal static void Finish(CameraShotHandle handle)
    {
        if (IsCurrent(handle)) current = null;
    }

    internal static void ShowVirtualShot(CameraShotHandle handle, CinemachineCamera camera, int priority)
    {
        if (!IsCurrent(handle) || camera == null || presentationCamera != null) return;
        presentationCamera = camera;
        previousPriority = camera.Priority;
        camera.Priority = priority;
        camera.gameObject.SetActive(true);
    }

    internal static void HideVirtualShot(CameraShotHandle handle)
    {
        if (!IsCurrent(handle) || presentationCamera == null) return;
        var camera = presentationCamera;
        presentationCamera = null;
        camera.Priority = previousPriority;
        camera.gameObject.SetActive(false);
    }

    internal static void SuspendForClip(CameraShotHandle handle)
    {
        if (!IsCurrent(handle) || handle.Kind != GameplayCameraShot.SkillCutscene || !RigRunning) return;
        suspendedRig = Rig;
        suspendedRig.enabled = false;
    }

    public static void NotifyShotFired(float pitch, float yaw) => Rig?.NotifyShotFired(pitch, yaw);
    public static void RequestCombatAlignment(float duration = -1f) => Rig?.RequestCombatAlignment(duration);
    public static void SnapYawToPlayer() => Rig?.SnapYawToPlayer();
    public static void AddImpulse(float strength) => Rig?.AddImpulse(strength);
    public static void AddImpulse(float strength, float duration) => Rig?.AddImpulse(strength, duration);
    public static void AddImpulse(float strength, float duration, float frequency, CameraShakeStrengthMode mode, AnimationCurve curve)
        => Rig?.AddImpulse(strength, duration, frequency, mode, curve);
    public static CameraShotHandle BeginFollowUp(object owner, Transform actor, Transform target, PartyFollowUpPresentationProfile profile)
        => HasRig && Rig.BeginFollowUpFocus(owner, actor, target, profile) ? current : null;
    public static CameraShotHandle BeginParry(object owner, PlayerContext player, Transform guard, DefensiveParryActorProfile profile)
        => HasRig && Rig.BeginDefensiveParryShot(owner, player, guard, profile) ? current : null;
    public static CameraShotHandle BeginCooperativeParry(object owner, PlayerContext player, Transform helper,
        Transform caster, DefensiveParryActorProfile profile)
        => HasRig && Rig.BeginCooperativeParryShot(owner, player, helper, caster, profile) ? current : null;

    public static void PlayNormalParryImpact(CameraShotHandle shot) { if (IsCurrent(shot)) Rig?.PlayNormalParryImpact(shot.Owner); }
    public static void BeginCooperativeParryStruggle(CameraShotHandle shot) { if (IsCurrent(shot)) Rig?.BeginCooperativeParryStruggle(shot.Owner); }
    public static void AdvanceCooperativeParryShake(CameraShotHandle shot, float delta) { if (IsCurrent(shot)) Rig?.AdvanceCooperativeParryShake(shot.Owner, delta); }
    public static void PlayCooperativeParrySuccess(CameraShotHandle shot) { if (IsCurrent(shot)) Rig?.PlayCooperativeParrySuccess(shot.Owner); }
    public static void EndCooperativeParryStruggle(CameraShotHandle shot) { if (IsCurrent(shot)) Rig?.EndCooperativeParryStruggle(shot.Owner); }

    public static void SetSensitivity(float x, float y)
    {
        ThirdPersonCameraSettings.SensitivityX = x;
        ThirdPersonCameraSettings.SensitivityY = y;
    }
    public static void SetInvertY(bool value) => ThirdPersonCameraSettings.InvertY = value;
    public static void SetFieldOfView(float value) => ThirdPersonCameraSettings.FieldOfView = value;
}
