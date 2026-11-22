using System.Collections.Generic;
using Animancer;
using UnityEngine;

public sealed partial class CharacterAnimBrain
{
    private readonly CharacterAnimationPresentation presentation = new();
    private AnimationPlayback CreatePlayback() => new(PlayClip, Timeline, sessions);
    private AnimancerState PlayClip(AnimationPlaybackOptions options)
    {
        if (options.PreparedState != null)
            return presentation.AdoptLocomotionPose(options.PreparedState, options.Transition);
        if (options.TargetLayer != AnimationPlaybackOptions.Layer.Locomotion)
            return PlayActionPresentation(options.Transition, options.UpperAction,
                options.TargetLayer == AnimationPlaybackOptions.Layer.FullBodyAction, options.FadeDuration);
        return options.FadeDuration.HasValue
            ? presentation.PlayLocomotionTransition(options.Transition, options.FadeDuration.Value, options.FadeMode)
            : presentation.PlayLocomotionTransition(options.Transition);
    }

    private AnimancerLayer fullBodyActionLayer => presentation.FullBodyLayer;
    private AnimancerState PlayActionPresentation(ClipTransition transition, UpperBodyAction action, bool fullBody, float? fade = null)
        => presentation.PlayActionPresentation(transition, action, fullBody, fade);

    internal bool HasFullBodyAimTakeover => IsExclusiveLocomotionActive || presentation.FullBodyWeight > 0f ||
        (commanParryState != null && actionSM.CurrentState == commanParryState);
    internal bool IsReleasingAimPose => presentation.IsReleasingAimPose;

    public float GetWeaponAim(bool aiming, out Quaternion rightRecoil, out Quaternion leftRecoil)
        => GetWeaponAim(aiming, out rightRecoil, out leftRecoil, out _, out _);

    internal float GetWeaponAim(bool aiming, out Quaternion rightRecoil, out Quaternion leftRecoil,
        out WeaponRecoilSample.GripPose grip, out float gripWeight)
        => presentation.GetWeaponAim(aiming, IsAerialSkillLoop, out rightRecoil, out leftRecoil, out grip, out gripWeight);
}
