// Shared value conversion for saved cues, working copies and authoring entries.
// Object references retain their identity; mutable curve data belongs to the copy.
public static class AnimationVfxCueUtility
{
    public static AnimationVfxCue Clone(IAnimationVfxCue cue)
    {
        if (cue == null)
            return null;
        return new AnimationVfxCue
        {
            cueIndex = cue.CueIndex,
            action = cue.Action,
            prefab = cue.Prefab,
            anchor = cue.Anchor,
            anchorMode = cue.AnchorMode,
            customAnchorPath = cue.CustomAnchorPath,
            humanoidBone = cue.HumanoidBone,
            localPosition = cue.LocalPosition,
            localEulerAngles = cue.LocalEulerAngles,
            localScale = cue.LocalScale,
            loopKey = cue.LoopKey,
            lifetimeMode = cue.LifetimeMode,
            explicitLifetime = cue.ExplicitLifetime,
            sessionEndMode = cue.SessionEndMode,
            extraLife = cue.ExtraLife,
            allowParticlesToFinish = cue.AllowParticlesToFinish,
            animClip = cue.AnimClip,
            cameraShakeStrength = cue.CameraShakeStrength,
            cameraShakeDuration = cue.CameraShakeDuration,
            cameraShakeDisabled = cue.CameraShakeDisabled,
            cameraShakeFrequency = cue.CameraShakeFrequency,
            cameraShakeStrengthMode = cue.CameraShakeStrengthMode,
            cameraShakeStrengthCurve = CameraShakeImpulseSignal.CloneCurve(cue.CameraShakeStrengthCurve),
        };
    }

    public static SkillVfxEvent ToSkillEvent(IAnimationVfxCue cue)
    {
        if (cue == null)
            return null;
        return new SkillVfxEvent
        {
            cueIndex = cue.CueIndex,
            action = (SkillVfxAction)cue.Action,
            prefab = cue.Prefab,
            anchor = (SkillVfxAnchor)cue.Anchor,
            parentToAnchor = cue.AnchorMode == AnimationVfxAnchorMode.FollowAnchor,
            customAnchorPath = cue.CustomAnchorPath,
            humanoidBone = cue.HumanoidBone,
            localPosition = cue.LocalPosition,
            localEulerAngles = cue.LocalEulerAngles,
            localScale = cue.LocalScale,
            loopKey = cue.LoopKey,
            lifetimeMode = cue.LifetimeMode,
            explicitLifetime = cue.ExplicitLifetime,
            sessionEndMode = cue.SessionEndMode,
            extraLife = cue.ExtraLife,
            allowParticlesToFinish = cue.AllowParticlesToFinish,
            animClip = cue.AnimClip,
            cameraShakeStrength = cue.CameraShakeStrength,
            cameraShakeDuration = cue.CameraShakeDuration,
            cameraShakeDisabled = cue.CameraShakeDisabled,
            cameraShakeFrequency = cue.CameraShakeFrequency,
            cameraShakeStrengthMode = cue.CameraShakeStrengthMode,
            cameraShakeStrengthCurve = CameraShakeImpulseSignal.CloneCurve(cue.CameraShakeStrengthCurve),
        };
    }
}
