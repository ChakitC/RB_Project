public sealed partial class CharacterAnimBrain
{
    private readonly PlaybackSignalDispatcher signals = new();
    private bool TrySetLocomotionState(LocomotionState state)
    {
        using var transition = signals.Begin();
        return locomotionSM.TrySetState(state);
    }
    private bool TryResetLocomotionState(LocomotionState state)
    {
        using var transition = signals.Begin();
        return locomotionSM.TryResetState(state);
    }
    private void ForceSetLocomotionState(LocomotionState state)
    {
        using var transition = signals.Begin();
        locomotionSM.ForceSetState(state);
    }
    private void EmitPlaybackSignal(PlaybackKind kind, PlaybackPhase phase, int requestId)
    {
        EnqueuePlaybackSignal(new PlaybackSignal(kind, phase, requestId));
    }

    private void EmitChainPlaybackSignal(PlaybackKind kind, PlaybackPhase phase, int requestId)
    {
        EnqueuePlaybackSignal(new PlaybackSignal(kind, phase, requestId, isChain: true));
    }

    private void EnqueuePlaybackSignal(PlaybackSignal signal)
    {
        if (signal.Kind != PlaybackKind.None)
            signals.Enqueue(() => RaisePlaybackSignal(signal));
    }
    /// <summary>
    /// Single fan-out point from the canonical <see cref="PlaybackEvent"/> stream to the legacy
    /// per-subsystem events. Adding a phase or kind only needs a change here.
    /// </summary>
    private void RaisePlaybackSignal(PlaybackSignal signal)
    {
        SafeAnimationEvents.Invoke(PlaybackEvent, signal);

        var kind = signal.Kind;
        int requestId = signal.RequestId;
        bool isSkillOrUtility = kind == PlaybackKind.Skill || kind == PlaybackKind.Warp;

        switch (signal.Phase)
        {
            case PlaybackPhase.CastMoment:
                if (signal.IsChain)
                    SafeAnimationEvents.Invoke(ChainCastMomentReached, requestId);
                else if (isSkillOrUtility || kind == PlaybackKind.Melee)
                    SafeAnimationEvents.Invoke(SkillCastMomentReached, requestId);
                break;

            case PlaybackPhase.AdvanceMoment:
                if (signal.IsChain)
                    SafeAnimationEvents.Invoke(ChainAdvanceMomentReached, requestId);
                break;

            case PlaybackPhase.Completed:
                if (signal.IsChain)
                    SafeAnimationEvents.Invoke(ChainPlaybackCompleted, requestId);
                else if (isSkillOrUtility)
                    SafeAnimationEvents.Invoke(SkillCompleted);
                break;

            case PlaybackPhase.Interrupted:
                if (signal.IsChain)
                {
                    SafeAnimationEvents.Invoke(ChainPlaybackInterrupted, requestId);

                    // A chain skill still owns a skill request, so skill runtimes must unwind too.
                    if (kind == PlaybackKind.ChainSkill)
                        SafeAnimationEvents.Invoke(SkillCastInterrupted, requestId);
                }
                else if (isSkillOrUtility || kind == PlaybackKind.Melee)
                {
                    SafeAnimationEvents.Invoke(SkillCastInterrupted, requestId);
                }

                break;
        }
    }
}
