using System;
using Animancer;
using UnityEngine;

// Per-request aerial animation. SkillAerialRuntime owns the phase and the movement trajectory.
internal sealed class AerialSkillPlayback : IDisposable
{
    internal enum NextAction { Continue, Cast, Expire, Interrupt }

    readonly AnimationPlayback playback;
    readonly PlaybackChannel channel;
    readonly SkillAerialSettings settings;
    readonly Action releaseRootMotion;
    readonly Action<AnimancerState> onLoopPlaying;

    internal SkillAerialRuntime Runtime { get; private set; }

    internal AerialSkillPlayback(AnimationPlayback playback, PlaybackChannel channel,
        CharacteContext context, Animator animator, Action releaseRootMotion, Action<AnimancerState> onLoopPlaying)
    {
        this.playback = playback;
        this.channel = channel;
        this.releaseRootMotion = releaseRootMotion;
        this.onLoopPlaying = onLoopPlaying;
        var definition = channel.Request.Definition;
        settings = definition.Aerial;
        Runtime = new SkillAerialRuntime(context, definition, animator);
    }

    internal AnimancerState PlayStart()
    {
        return playback.Play(new AnimationPlaybackOptions
        {
            Transition = settings.startClip,
            NormalizedStart = 0f,
            Channel = channel,
            HoldLastFrame = true,
        }, onEnd: BeginLoop);
    }

    void BeginLoop()
    {
        if (Runtime == null || Runtime.Phase != SkillAnimationPhase.Start) return;
        Runtime.BeginLoop();
        releaseRootMotion();
        var loop = playback.Play(new AnimationPlaybackOptions
        {
            Transition = settings.loopClip,
            NormalizedStart = 0f,
            Channel = channel,
        });
        onLoopPlaying(loop);
    }

    internal NextAction Tick(float deltaTime, bool paused, bool canContinue)
    {
        if (!canContinue || Runtime.IsBlocked) return NextAction.Interrupt;
        if (deltaTime <= 0f || paused) return NextAction.Continue;

        Runtime.Tick(deltaTime);
        if (Runtime.Phase != SkillAnimationPhase.Loop || (!Runtime.CastQueued && !Runtime.Expired))
            return NextAction.Continue;
        if (Runtime.TryBeginCast()) return NextAction.Cast;
        return Runtime.Expired ? NextAction.Expire : NextAction.Continue;
    }

    public void Dispose()
    {
        Runtime?.Dispose();
        Runtime = null;
    }
}
