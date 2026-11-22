using System.Collections.Generic;
using Animancer;
using UnityEngine;
using UnityEngine.Playables;

internal sealed class CharacterAnimationPresentation
{
    private AnimancerLayer upperActionPresentationLayer;
    private AnimancerLayer fullBodyActionLayer;
    private AvatarMask fullBodyActionMask;
    private readonly List<AnimancerState> retiredTemporaryStates = new();
    private readonly Dictionary<AnimancerState, UpperBodyAction> upperActions = new();
    private readonly List<AnimancerState> finishedActions = new();
    private readonly HashSet<AnimancerState> movementStates = new();
    private LinearMixerState reloadMixer;
    private AnimancerState slideState;
    private ClipState aimPose;

    private AnimancerComponent animancer;
    private CharacterAnimProfileSO profile;
    private int locomotionLayerIndex, actionLayerIndex;
    private AnimancerLayer ActLayer => animancer.Layers[actionLayerIndex];
    private AnimancerLayer LocoLayer => animancer.Layers[locomotionLayerIndex];
    private AvatarMask UpperBodyMask => profile.upperBodyMask;
    private float ActionFadeIn => profile.actionFadeIn;
    private float ActionFadeOut => profile.actionFadeOut;
    private const float ActionLayerActiveWeightThreshold = 0.001f;
    internal AnimancerLayer FullBodyLayer => fullBodyActionLayer;
    internal float LocomotionWeight => LayerWeight(animancer != null && animancer.IsGraphInitialized ? LocoLayer : null);
    internal float UpperWeight => LayerWeight(upperActionPresentationLayer);
    internal bool IsReleasingAimPose => aimPose != null && upperActionPresentationLayer?.CurrentState == aimPose &&
        upperActionPresentationLayer.TargetWeight == 0f && UpperWeight > 0f;
    internal float FullBodyWeight => LayerWeight(fullBodyActionLayer);
    private static float LayerWeight(AnimancerLayer layer) => layer != null && layer.Playable.IsValid() ? layer.Weight : 0f;
    internal int PendingCleanupCount => retiredTemporaryStates.Count;

    internal void Bind(CharacterAnimationBindingSnapshot binding, int locomotion, int action)
    {
        DisposePresentationLayers();
        animancer = binding.Animancer;
        profile = binding.Profile;
        locomotionLayerIndex = locomotion;
        actionLayerIndex = action;
        InitializePresentationLayers();
    }

    private void InitializePresentationLayers()
    {
        upperActionPresentationLayer = ActLayer;
        upperActionPresentationLayer.SetLayerWeightOnPlay = false;
        upperActionPresentationLayer.Weight = 0f;

        // Reserve the next layer above both configured layers. Production prefabs use 0 and 1.
        fullBodyActionLayer = animancer.Layers[Mathf.Max(locomotionLayerIndex, actionLayerIndex) + 1];
        fullBodyActionMask = new AvatarMask
        {
            name = "Character Full Body Action",
            hideFlags = HideFlags.HideAndDontSave,
        };
        // An unmasked profile (such as the turret) also needs a live mask after a scene reload.
        upperActionPresentationLayer.Mask = UpperBodyMask ? UpperBodyMask : fullBodyActionMask;
        fullBodyActionLayer.Mask = fullBodyActionMask;
        fullBodyActionLayer.SetLayerWeightOnPlay = false;
        fullBodyActionLayer.Weight = 0f;
    }

    internal void PrepareLocomotionTransition(ITransition transition) => LocoLayer.GetOrCreateState(transition);

    internal AnimancerState CreateLocomotionPose(ClipTransition transition)
    {
        // A distinct state cannot reuse old Hit callbacks or change the Loop request clock.
        var state = new ClipState(transition.Clip);
        state.SetParent(LocoLayer);
        state.SharedEvents = null;
        state.Speed = 0f;
        state.NormalizedTime = 0f;
        state.IsPlaying = true;
        RegisterLocomotion(state, transition);
        return state;
    }

    internal void DestroyLocomotionPose(AnimancerState state)
    {
        if (state == null) return;
        movementStates.Remove(state);
        if (state.Playable.IsValid()) state.Destroy();
    }

    // The skill immediately supplies the existing blend weights. A nonzero fade keeps
    // outgoing Loop states alive at their current times while CurrentState changes.
    internal AnimancerState AdoptLocomotionPose(AnimancerState state, ClipTransition transition)
        => RegisterLocomotion(LocoLayer.Play(state, .1f), transition);

    internal AnimancerState PlayLocomotionTransition(ITransition transition)
        => RegisterLocomotion(PrepareTransitionState(LocoLayer.Play(transition), transition), transition);

    internal AnimancerState PlayLocomotionTransition(ITransition transition, float fadeDuration,
        FadeMode mode = FadeMode.FixedSpeed)
        => RegisterLocomotion(PrepareTransitionState(LocoLayer.Play(transition, fadeDuration, mode), transition), transition);

    private AnimancerState RegisterLocomotion(AnimancerState state, ITransition transition)
    {
        if (ReferenceEquals(transition, profile.slide)) slideState = state;
        if (ReferenceEquals(transition, profile.ResolveLocomotionMixer()) ||
            ReferenceEquals(transition, profile.slide) || ReferenceEquals(transition, profile.sprint) ||
            ReferenceEquals(transition, profile.crouchIdle) || ReferenceEquals(transition, profile.crouchMove))
            movementStates.Add(state);
        else
            movementStates.Remove(state);
        return state;
    }

    internal AnimancerState PlayLocomotionTransition(AnimationClip clip, float fadeDuration)
        => UnregisteredLocomotion(TrackPlayedState(LocoLayer.Play(clip, fadeDuration)));

    internal AnimancerState PlayLocomotionTransition(AnimancerState state, float fadeDuration)
        => UnregisteredLocomotion(TrackPlayedState(LocoLayer.Play(state, fadeDuration)));

    private AnimancerState UnregisteredLocomotion(AnimancerState state)
    {
        movementStates.Remove(state);
        return state;
    }

    private AnimancerState PrepareTransitionState(AnimancerState state, ITransition transition)
    {
        // Animancer assigns transition events only when creating a state. Cleanup detaches
        // our callbacks, so replay must restore the authored sequence before binding new ones.
        if (state != null) state.SharedEvents = transition.Events;
        return TrackPlayedState(state);
    }

    private AnimancerState TrackPlayedState(AnimancerState state)
    {
        // A cached state may be played again before its previous fade finishes.
        // Reclaiming it cancels cleanup belonging to that previous playback.
        retiredTemporaryStates.Remove(state);
        return state;
    }

    internal AnimancerState PlayActionPresentation(ClipTransition transition,
        UpperBodyAction upperAction, bool fullBody, float? fade = null)
    {
        if (transition == null || !transition.IsValid)
            return null;

        AnimancerLayer layer = fullBody ? fullBodyActionLayer : ActLayer;
        FadeActionLayer(fullBody ? ActLayer : fullBodyActionLayer);
        AnimancerState state;
        if (!fullBody && upperAction == UpperBodyAction.Reload && profile.slidingReload)
        {
            if (reloadMixer == null)
            {
                reloadMixer = new LinearMixerState { ExtrapolateSpeed = false };
                reloadMixer.SetParent(layer);
                reloadMixer.Add(transition.Clip, 0f);
                reloadMixer.Add(profile.slidingReload, 1f);
            }
            UpdateSlideReload();
            reloadMixer.NormalizedTime = 0f;
            float currentWeight = layer.Weight;
            state = layer.Play(reloadMixer, currentWeight > ActionLayerActiveWeightThreshold ? transition.FadeDuration : 0f);
            layer.Weight = currentWeight;
            layer.StartFade(1f, fade ?? ActionFadeIn);
        }
        else if (layer.Weight > ActionLayerActiveWeightThreshold && layer.CurrentState != null)
        {
            layer.StartFade(1f, fade ?? ActionFadeIn);
            state = fade.HasValue ? layer.Play(transition, fade.Value) : layer.Play(transition);
        }
        else
        {
            float weight = layer.Weight;
            state = layer.Play(transition, 0f, transition.FadeMode);
            layer.Weight = weight;
            layer.StartFade(1f, fade ?? ActionFadeIn);
        }

        PrepareTransitionState(state, transition);
        if (state != null && !fullBody) upperActions[state] = upperAction;
        return state;
    }

    internal void FadeActionLayer(AnimancerLayer layer)
    {
        if (layer != null && layer.Playable.IsValid())
            layer.StartFade(0f, ActionFadeOut);
    }

    internal void SetAimPose(bool active)
    {
        var layer = ActLayer;
        if (!active)
        {
            if (aimPose != null && layer.CurrentState == aimPose && layer.TargetWeight > 0f)
                layer.StartFade(0f, profile.aimReleaseFade);
            return;
        }
        var clip = profile.shootHoldLoop?.Clip;
        if (!clip || (aimPose != null && layer.CurrentState == aimPose && layer.TargetWeight == 1f))
            return;

        // An independent, stationary state keeps the grip without advancing the firing clip or its events.
        if (aimPose == null)
        {
            aimPose = new ClipState(clip);
            aimPose.SetParent(layer);
            aimPose.SharedEvents = null;
            aimPose.Speed = 0f;
            aimPose.NormalizedTime = 0f;
        }
        float weight = layer.Weight;
        layer.Play(aimPose, weight > ActionLayerActiveWeightThreshold ? ActionFadeIn : 0f);
        layer.Weight = weight;
        layer.StartFade(1f, ActionFadeIn);
        upperActions[aimPose] = UpperBodyAction.Aim;
    }

    internal void FadeOutActions()
    {
        FadeActionLayer(upperActionPresentationLayer);
        FadeActionLayer(fullBodyActionLayer);
    }

    internal void RetireTemporaryState(AnimancerState state)
    {
        if (state == null || !state.Playable.IsValid())
            return;

        // Gameplay has ended, but this pose is still needed by the next cross fade.
        state.SharedEvents = null;
        state.Speed = 0f;
        if (!retiredTemporaryStates.Contains(state))
            retiredTemporaryStates.Add(state);
    }

    internal void UpdatePresentationTransitions()
    {
        for (int i = retiredTemporaryStates.Count - 1; i >= 0; i--)
        {
            AnimancerState state = retiredTemporaryStates[i];
            if (!state.Playable.IsValid())
                retiredTemporaryStates.RemoveAt(i);
            else if (state.Weight == 0f && state.TargetWeight == 0f)
            {
                retiredTemporaryStates.RemoveAt(i);
                movementStates.Remove(state);
                state.Destroy();
            }
        }

        UpdateSlideReload();
        finishedActions.Clear();
        foreach (var pair in upperActions)
            if (!pair.Key.Playable.IsValid() ||
                (pair.Key.Weight == 0f && pair.Key.TargetWeight == 0f))
                finishedActions.Add(pair.Key);
        foreach (var state in finishedActions)
            upperActions.Remove(state);
    }

    private void UpdateSlideReload()
    {
        if (reloadMixer != null)
            reloadMixer.Parameter = slideState != null && slideState.Playable.IsValid() ? slideState.Weight : 0f;
    }

    internal float GetWeaponAim(bool aiming, bool aerial, out Quaternion right, out Quaternion left,
        out WeaponRecoilSample.GripPose grip, out float gripWeight)
    {
        right = left = Quaternion.identity;
        grip = default;
        gripWeight = 0f;
        if (upperActionPresentationLayer == null) return 0f;
        float movement = 0f;
        foreach (var state in movementStates)
            if (state.Playable.IsValid()) movement += state.Weight;
        float layer = UpperWeight;
        float shoot = 0f;
        foreach (var entry in upperActions)
        {
            var state = entry.Key;
            if (entry.Value != UpperBodyAction.Aim && entry.Value != UpperBodyAction.ShootPulse && entry.Value != UpperBodyAction.ShootHold ||
                !state.Playable.IsValid() || state.Weight <= 0f) continue;
            float weight = layer * state.Weight;
            if (weight <= 0f) continue;
            shoot += weight;
            float ratio = weight / shoot;
            var sample = profile.FindRecoil(state.Clip);
            right = Quaternion.Slerp(right, sample?.Evaluate(false, state.NormalizedTime) ?? Quaternion.identity, ratio);
            left = Quaternion.Slerp(left, sample?.Evaluate(true, state.NormalizedTime) ?? Quaternion.identity, ratio);
            if (sample?.rightGrip != null && sample.rightGrip.Length > 0)
            {
                var pose = sample.EvaluateGrip(state.NormalizedTime);
                grip = gripWeight == 0f ? pose : WeaponRecoilSample.GripPose.Blend(grip, pose, weight / (gripWeight + weight));
                gripWeight += weight;
            }
        }
        right = Quaternion.Slerp(Quaternion.identity, right, shoot);
        left = Quaternion.Slerp(Quaternion.identity, left, shoot);
        float visibility = (1f - FullBodyWeight) * (aerial ? 1f : Mathf.Clamp01(movement));
        gripWeight = Mathf.Clamp01(gripWeight) * visibility;
        // Grounded ADS follows the visible grip pose; the aerial skill has its own aiming posture.
        bool hasAimPose = profile.useWeaponAimIK && profile.shootHoldLoop?.Clip;
        return Mathf.Clamp01(shoot + (aiming && (aerial || !hasAimPose) ? 1f - layer : 0f)) * visibility;
    }

    internal void StopPresentationTransitions()
    {
        foreach (var state in retiredTemporaryStates)
            if (state.Playable.IsValid())
                state.Destroy();
        retiredTemporaryStates.Clear();
        upperActions.Clear();
        movementStates.Clear();
        slideState = null;
        if (aimPose != null && aimPose.Playable.IsValid()) aimPose.Destroy();
        aimPose = null;
        if (reloadMixer != null && reloadMixer.Playable.IsValid()) reloadMixer.Destroy();
        reloadMixer = null;
        finishedActions.Clear();
        if (upperActionPresentationLayer != null && upperActionPresentationLayer.Playable.IsValid())
            upperActionPresentationLayer.Stop();
        if (fullBodyActionLayer != null && fullBodyActionLayer.Playable.IsValid())
            fullBodyActionLayer.Stop();
    }

    internal void DisposePresentationLayers()
    {
        StopPresentationTransitions();
        // Stop has already zeroed this layer. Keep its copied native mask until the
        // next Bind replaces it: assigning null asks Animancer for a static default
        // mask which can have been destroyed by a scene unload without domain reload.
        upperActionPresentationLayer = null;
        fullBodyActionLayer = null;
        if (fullBodyActionMask != null)
        {
            if (Application.isPlaying) Object.Destroy(fullBodyActionMask);
            else Object.DestroyImmediate(fullBodyActionMask);
            fullBodyActionMask = null;
        }
    }
}
