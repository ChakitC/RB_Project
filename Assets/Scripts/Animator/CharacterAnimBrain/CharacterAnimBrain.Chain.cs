using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    private enum ChainPlaybackKind
    {
        None = 0,
        Skill = 1,
        UtilityWarpOut = 2,
        UtilityWarpIn = 3,
        Cutscene = 4,
    }

    private Locomotion_Chain chain;
    private PlaybackChannel _chainChannel => sessions.Chain;
    private bool _activeChainUsesRootMotion;
    private ChainPlaybackKind _activeChainKind;
    private bool _chainStateCanExit = true;
    private ClipTransition _activeChainCutsceneClip;
    private CutsceneDef _activeChainCutsceneDef;

    private ClipTransition ActiveChainClip => ResolveChainClip();
    private bool HasActiveChainClip => HasValidChainClip();
    internal int ActiveChainRequestId => _chainChannel.RequestId;
    internal bool CanExitChainState => _chainStateCanExit;
    internal bool ActiveChainUsesRootMotion => _activeChainUsesRootMotion;
    internal bool ActiveChainUsesPlanarRootMotion => _chainChannel.Request.UsesPlanarRootMotion;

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

        return chain.TryGetPlaybackTiming(out remainingDuration, out totalDuration);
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
        (_initialized && locomotionSM.CurrentState == chain);

    /// <summary>True when the active chain playback is a utility warp (in or out).</summary>
    public bool IsChainUtilityPlaybackActive =>
        (_activeChainKind == ChainPlaybackKind.UtilityWarpOut ||
         _activeChainKind == ChainPlaybackKind.UtilityWarpIn) &&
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
            ChainPlaybackKind.Skill,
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
            ChainPlaybackKind.UtilityWarpOut,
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
            ChainPlaybackKind.UtilityWarpIn,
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

        _activeChainCutsceneClip = clip;
        _activeChainCutsceneDef = def;
        bool started = TryStartChainPlayback(
            requestId,
            ChainPlaybackKind.Cutscene,
            skillDef: null,
            castPointNormalized: 0f,
            requestAdvanceMoment: false,
            advancePointNormalized: 1f,
            usesRootMotion: UseRootMotionForChainPlayback,
            usesPlanarRootMotion: false, onAccepted: onAccepted);
        if (!started)
        {
            _activeChainCutsceneClip = null;
            _activeChainCutsceneDef = null;
        }

        return started;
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

    internal void PollActiveChainPlayback(AnimancerState state)
    {
        if (state == null || _chainChannel.Request.RequestId <= 0)
        {
            return;
        }

        if (state.NormalizedTime >= _chainChannel.Request.CastPointNormalized &&
            _chainChannel.Request.TryReleaseCast())
        {
            var token = sessions.Capture(_chainChannel);
            int requestId = token.RequestId;
            EmitPlaybackSignal(ResolveActiveChainPlaybackKind(), PlaybackPhase.CastMoment, requestId);

            if (!sessions.IsCurrent(token))
                return;
        }

        if (state.NormalizedTime >= _chainChannel.Request.AdvancePointNormalized &&
            _chainChannel.Request.TryReleaseAdvance())
        {
            EmitPlaybackSignal(
                ResolveActiveChainPlaybackKind(),
                PlaybackPhase.AdvanceMoment,
                _chainChannel.Request.RequestId);
        }
    }

    internal void NotifyChainPlaybackStateExited(bool completedNormally)
    {
        sessions.Close(_chainChannel, ResolveActiveChainPlaybackKind(), completedNormally, true, true, false,
            ClearActiveChainRequest, EmitPlaybackSignal);
    }

    internal void CompleteActiveChainPlayback()
    {
        AllowChainStateExit();

        if (locomotionSM.CurrentState == chain)
            TrySetLocomotionState(IsDowned ? crawlState : locomotion);
    }

    internal void AllowChainStateExit()
    {
        _chainStateCanExit = true;
    }

    internal void AbortActiveChainPlaybackForExternalState()
    {
        if (!IsChainPlaybackActive)
            return;

        AllowChainStateExit();
    }

    private bool TryStartChainPlayback(
        int requestId,
        ChainPlaybackKind kind,
        SkillDefinition skillDef,
        float castPointNormalized,
        bool requestAdvanceMoment,
        float advancePointNormalized,
        bool usesRootMotion,
        bool usesPlanarRootMotion,
        Action onAccepted = null)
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
            try { presentation.PrepareLocomotionTransition(_activeChainCutsceneClip); }
            catch (ArgumentException) { return false; }
            onAccepted();
        }
        InterruptActiveSkillRequest();
        InterruptActiveUtilityRequest();

        ArmChainRequest(
            requestId,
            kind,
            skillDef,
            castPointNormalized,
            requestAdvanceMoment,
            advancePointNormalized,
            usesRootMotion,
            usesPlanarRootMotion);

        try
        {
            if (TryResetLocomotionState(chain))
                return true;
        }
        catch (ArgumentException ex)
        {
            Debug.LogWarning($"[CharacterAnimBrain] Invalid chain clip. {ex.Message}", this);
        }

        ClearActiveChainRequest();
        return false;
    }

    private void ArmChainRequest(
        int requestId,
        ChainPlaybackKind kind,
        SkillDefinition skillDef,
        float castPointNormalized,
        bool requestAdvanceMoment,
        float advancePointNormalized,
        bool usesRootMotion,
        bool usesPlanarRootMotion)
    {
        _activeChainKind = kind;
        _chainChannel.Request.Definition = skillDef;
        _chainChannel.Request.Begin(requestId, castPointNormalized);
        if (requestAdvanceMoment)
            _chainChannel.Request.RequestAdvanceMoment(advancePointNormalized);
        _activeChainUsesRootMotion = usesRootMotion;
        _chainChannel.Request.UsesPlanarRootMotion = usesRootMotion && usesPlanarRootMotion;
        _chainChannel.Request.IgnoresCharacterCollisionDuringRootMotion =
            usesRootMotion &&
            kind == ChainPlaybackKind.Skill &&
            (skillDef == null || skillDef.IgnoreCharacterCollisionDuringRootMotion);
        _chainStateCanExit = false;
        SetActiveChainTimelineEventNames(kind == ChainPlaybackKind.Skill ? skillDef : null);
        if (kind == ChainPlaybackKind.Skill)
            Timeline.EnsureSkillVfxPresenter(skillDef);
    }

    private void ClearActiveChainRequest()
    {
        timeline?.EndSkillVfxSession(_chainChannel);
        _chainChannel.Clear();
        _activeChainKind = ChainPlaybackKind.None;
        _activeChainCutsceneClip = null;
        _activeChainCutsceneDef = null;
        _activeChainUsesRootMotion = false;
        _chainStateCanExit = true;
    }

    private void InterruptActiveChainRequest()
    {
        sessions.Close(_chainChannel, ResolveActiveChainPlaybackKind(), false, false, false, false,
            ClearActiveChainRequest, EmitPlaybackSignal);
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

    internal void ApplyActiveChainRootMotionPolicy() => SetRootMotionShape(
        _chainChannel.Request.UsesPlanarRootMotion,
        _chainChannel.Request.IgnoresCharacterCollisionDuringRootMotion);

    internal void ClearActiveChainRootMotionPolicy()
    {
        ClearActiveRootMotionPolicy();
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

    private ClipTransition ResolveChainClip()
    {
        return _activeChainKind switch
        {
            ChainPlaybackKind.Skill => ResolveSkillClip(_chainChannel.Request.Definition),
            ChainPlaybackKind.UtilityWarpOut => UtilityWarpOutClip,
            ChainPlaybackKind.UtilityWarpIn => UtilityWarpInClip,
            ChainPlaybackKind.Cutscene => _activeChainCutsceneClip,
            _ => null,
        };
    }

    private bool HasValidChainClip()
    {
        ClipTransition clip = ResolveChainClip();
        return clip != null && clip.IsValid;
    }

    private void SetActiveChainTimelineEventNames(SkillDefinition skillDef)
    {
        _chainChannel.Request.TimelineEventNames.Clear();

        if (skillDef == null)
            return;

        skillDef.CollectTimelineEventNames(_chainChannel.Request.TimelineEventNames);
    }
}
