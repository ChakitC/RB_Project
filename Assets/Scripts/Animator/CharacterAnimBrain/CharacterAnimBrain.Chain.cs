using System;
using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    private Locomotion_Chain chain;
    private ChainPlayback chainPlayback;
    private PlaybackChannel _chainChannel => sessions.Chain;
    internal int ActiveChainRequestId => _chainChannel.RequestId;

    internal bool TryGetActiveChainPlaybackTiming(
        int requestId,
        out float remainingDuration,
        out float totalDuration)
    {
        remainingDuration = 0f;
        totalDuration = 0f;

        if (!_initialized ||
            requestId <= 0 ||
            requestId != _chainChannel.RequestId ||
            locomotionSM.CurrentState != chain ||
            chain == null)
        {
            return false;
        }

        return chainPlayback.TryGetPlaybackTiming(out remainingDuration, out totalDuration);
    }

    /// <summary>
    /// Normalized point in the active chain playback where its command fires — for a warp-out that
    /// is the frame the actor is teleported. Presentation needs it because the fade has to be
    /// finished by then, not by the end of the clip.
    /// </summary>
    internal bool TryGetActiveChainCastPointNormalized(int requestId, out float castPointNormalized)
    {
        castPointNormalized = 1f;

        if (!_initialized ||
            requestId <= 0 ||
            requestId != _chainChannel.RequestId)
        {
            return false;
        }

        castPointNormalized = Mathf.Clamp01(_chainChannel.Request.CastPointNormalized);
        return true;
    }

    public bool IsChainPlaybackActive =>
        _chainChannel.IsActive ||
        (_initialized && chain != null && locomotionSM.CurrentState == chain);

    /// <summary>True when the active chain playback is a utility warp (in or out).</summary>
    public bool IsChainUtilityPlaybackActive =>
        (_chainChannel.Kind == PlaybackKind.ChainUtilityWarpOut ||
         _chainChannel.Kind == PlaybackKind.ChainUtilityWarpIn) &&
        IsChainPlaybackActive;

    public event Action<int> ChainCastMomentReached;
    public event Action<int> ChainAdvanceMomentReached;
    public event Action<int> ChainPlaybackInterrupted;
    public event Action<int> ChainPlaybackCompleted;

    public bool TryPlayChainSkill(
        int requestId,
        SkillDefinition skillDef,
        float castPointNormalized,
        bool requestAdvanceMoment,
        float advancePointNormalized)
    {
        return TryPlayChainSkill(
            requestId,
            skillDef,
            castPointNormalized,
            requestAdvanceMoment,
            advancePointNormalized,
            usePlanarRootMotion: false);
    }

    public bool TryPlayChainSkill(
        int requestId,
        SkillDefinition skillDef,
        float castPointNormalized,
        bool requestAdvanceMoment,
        float advancePointNormalized,
        bool usePlanarRootMotion)
    {
        if (skillDef == null || skillDef.UsesTargetRush)
            return false;

        return TryStartChainPlayback(
            requestId,
            PlaybackKind.ChainSkill,
            skillDef,
            castPointNormalized,
            requestAdvanceMoment,
            advancePointNormalized,
            usesRootMotion: usePlanarRootMotion || UseRootMotionForChainPlayback,
            usesPlanarRootMotion: usePlanarRootMotion);
    }

    public bool TryPlayChainUtilityWarpOut(int requestId)
    {
        return TryStartChainPlayback(
            requestId,
            PlaybackKind.ChainUtilityWarpOut,
            null,
            UtilityWarpOutCastPointNormalized,
            requestAdvanceMoment: false,
            advancePointNormalized: 1f,
            usesRootMotion: UseRootMotionForChainPlayback,
            usesPlanarRootMotion: false);
    }

    public bool TryPlayChainUtilityWarpIn(int requestId)
    {
        return TryStartChainPlayback(
            requestId,
            PlaybackKind.ChainUtilityWarpIn,
            null,
            UtilityWarpInCastPointNormalized,
            requestAdvanceMoment: false,
            advancePointNormalized: 1f,
            usesRootMotion: UseRootMotionForChainPlayback,
            usesPlanarRootMotion: false);
    }

    public bool TryPlayChainCutscene(int requestId, ClipTransition clip)
    {
        return TryPlayChainCutscene(requestId, clip, null);
    }

    public bool TryPlayChainCutscene(int requestId, CutsceneDef def)
    {
        return def != null
            ? TryPlayChainCutscene(requestId, def.characterCutsceneClip, def)
            : false;
    }

    internal bool TryPlayAcceptedChainCutscene(int requestId, CutsceneDef def, Action onAccepted)
    {
        return def != null && TryPlayChainCutscene(requestId, def.characterCutsceneClip, def, onAccepted);
    }

    private bool TryPlayChainCutscene(int requestId, ClipTransition clip, CutsceneDef def, Action onAccepted = null)
    {
        if (clip == null || !clip.IsValid) return false;
        if (requestId <= 0 || IsChainPlaybackActive) return false;

        return TryStartChainPlayback(
            requestId,
            PlaybackKind.ChainCutscene,
            skillDef: null,
            castPointNormalized: 0f,
            requestAdvanceMoment: false,
            advancePointNormalized: 1f,
            usesRootMotion: UseRootMotionForChainPlayback,
            usesPlanarRootMotion: false, onAccepted: onAccepted, cutsceneClip: clip, cutsceneDef: def);
    }

    public void CancelChainPlaybackRequest(int requestId)
    {
        using var commandScope = signals.Begin();
        if (requestId <= 0 || requestId != _chainChannel.Request.RequestId)
            return;

        if (!TryInitialize())
        {
            InterruptActiveChainRequest();
            return;
        }

        AllowChainStateExit();

        if (locomotionSM.CurrentState == chain)
            TrySetLocomotionState(IsDowned ? crawlState : locomotion);
        else
            InterruptActiveChainRequest();
    }

    internal void AllowChainStateExit() => chainPlayback?.AllowExit();

    internal void AbortActiveChainPlaybackForExternalState()
    {
        if (!IsChainPlaybackActive)
            return;

        AllowChainStateExit();
    }

    private bool TryStartChainPlayback(
        int requestId,
        PlaybackKind kind,
        SkillDefinition skillDef,
        float castPointNormalized,
        bool requestAdvanceMoment,
        float advancePointNormalized,
        bool usesRootMotion,
        bool usesPlanarRootMotion,
        Action onAccepted = null,
        ClipTransition cutsceneClip = null,
        CutsceneDef cutsceneDef = null)
    {
        using var commandScope = signals.Begin();
        if (requestId <= 0)
            return false;

        if (!TryInitialize())
            return false;

        if (!CanStartAnimation(CharacterAnimationMode.Chain, CharacterAnimationTransitionReason.NormalCommand))
            return false;

        if (onAccepted != null)
        {
            if (!locomotionSM.CurrentState.CanExitState) return false;
            try { presentation.PrepareLocomotionTransition(cutsceneClip); }
            catch (ArgumentException) { return false; }
            onAccepted();
        }
        InterruptActiveSkillRequest();
        InterruptActiveUtilityRequest();

        ClipTransition clip = kind switch
        {
            PlaybackKind.ChainSkill => ResolveSkillClip(skillDef),
            PlaybackKind.ChainUtilityWarpOut => UtilityWarpOutClip,
            PlaybackKind.ChainUtilityWarpIn => UtilityWarpInClip,
            PlaybackKind.ChainCutscene => cutsceneClip,
            _ => null,
        };
        if (chain == null)
        {
            chainPlayback = new ChainPlayback(CreatePlayback(), sessions, Timeline, EmitPlaybackSignal, this);
            chain = new Locomotion_Chain(this, chainPlayback);
        }
        chainPlayback.Arm(requestId, kind, clip, skillDef, cutsceneDef, castPointNormalized,
            requestAdvanceMoment, advancePointNormalized, usesRootMotion, usesPlanarRootMotion);

        try
        {
            if (TryResetLocomotionState(chain))
                return true;
        }
        catch (ArgumentException ex)
        {
            Debug.LogWarning($"[CharacterAnimBrain] Invalid chain clip. {ex.Message}", this);
        }

        chainPlayback.ClearRequest();
        return false;
    }

    private void InterruptActiveChainRequest()
    {
        if (chainPlayback != null) chainPlayback.Close(false);
        else _chainChannel.Clear();
    }

    internal bool TryGetAnimationSamplingRoot(out GameObject sampleRoot)
    {
        sampleRoot = null;

        if (!TryInitialize() || animancer == null || animancer.Animator == null)
            return false;

        sampleRoot = animancer.Animator.gameObject;
        return sampleRoot != null;
    }

    internal bool TryGetRootMotionSamplingAnimator(out Animator samplingAnimator)
    {
        samplingAnimator = null;

        if (!TryInitialize() || animancer == null || animancer.Animator == null)
            return false;

        samplingAnimator = animancer.Animator;
        return true;
    }

    internal void ApplyActiveChainRootMotionPolicy()
    {
        var request = _chainChannel.Request;
        SetRootMotionShape(request.UsesPlanarRootMotion,
            request.UsesPlanarRootMotion || (chainPlayback.UsesRootMotion && request.Definition != null && request.Definition.ApplyClipRootYaw),
            request.IgnoresCharacterCollisionDuringRootMotion, false);
    }

    internal void ClearActiveRootMotionPolicy() => SetRootMotionShape(false, false);

    internal bool TryResolveChainSkillAnimationClip(SkillDefinition skillDef, out AnimationClip clip)
    {
        return TryResolveSkillAnimationClip(skillDef, out clip);
    }

    internal bool TryResolveChainUtilityWarpOutAnimationClip(
        out AnimationClip clip,
        out float castPointNormalized)
    {
        clip = null;
        castPointNormalized = 0f;

        if (!TryInitialize())
            return false;

        castPointNormalized = UtilityWarpOutCastPointNormalized;
        return TryExtractAnimationClip(UtilityWarpOutClip, out clip);
    }

    internal bool TryResolveChainUtilityWarpInAnimationClip(
        out AnimationClip clip,
        out float castPointNormalized)
    {
        clip = null;
        castPointNormalized = 0f;

        if (!TryInitialize())
            return false;

        castPointNormalized = UtilityWarpInCastPointNormalized;
        return TryExtractAnimationClip(UtilityWarpInClip, out clip);
    }

    static bool TryExtractAnimationClip(ClipTransition transition, out AnimationClip clip)
    {
        clip = transition != null ? transition.Clip : null;
        return transition != null && transition.IsValid && clip != null;
    }
}
