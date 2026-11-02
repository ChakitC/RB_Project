using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;

public readonly struct AnimationVfxSessionToken : IEquatable<AnimationVfxSessionToken>
{
    readonly long _value;

    internal AnimationVfxSessionToken(long value)
    {
        _value = value;
    }

    internal bool IsValid => _value != 0;

    public bool Equals(AnimationVfxSessionToken other) => _value == other._value;
    public override bool Equals(object obj) => obj is AnimationVfxSessionToken other && Equals(other);
    public override int GetHashCode() => _value.GetHashCode();
    public static bool operator ==(AnimationVfxSessionToken left, AnimationVfxSessionToken right) => left.Equals(right);
    public static bool operator !=(AnimationVfxSessionToken left, AnimationVfxSessionToken right) => !left.Equals(right);
}

[DisallowMultipleComponent]
public sealed class AnimationVfxPresenter : MonoBehaviour
{
    readonly struct ActiveLoop
    {
        public readonly VfxLease Lease;
        public readonly VfxSessionEndMode EndMode;
        public ActiveLoop(GameObject instance, IAnimationVfxCue cue)
        { Lease = new VfxLease(instance); EndMode = cue.SessionEndMode; }
    }

    sealed class Session
    {
        public readonly IAnimationVfxCueSource Source;
        public readonly AnimationVfxAnchorContext Anchors;
        public readonly int LayerOverride;
        public readonly bool UseWorldTimeScale;
        public readonly bool TrackOneShots;
        public bool PhaseEnded;
        public readonly List<VfxLease> OwnedEffects = new();
        public readonly Dictionary<string, List<ActiveLoop>> ActiveLoops =
            new Dictionary<string, List<ActiveLoop>>(StringComparer.Ordinal);

        public Session(
            IAnimationVfxCueSource source,
            AnimationVfxAnchorContext anchors,
            int layerOverride = -1,
            bool useWorldTimeScale = true, bool trackOneShots = false)
        {
            Source = source;
            Anchors = anchors;
            LayerOverride = layerOverride;
            UseWorldTimeScale = useWorldTimeScale;
            TrackOneShots = trackOneShots;
        }
    }

    readonly Dictionary<AnimationVfxSessionToken, Session> _sessions =
        new Dictionary<AnimationVfxSessionToken, Session>();

    long _nextTokenValue = 1;

    public AnimationVfxSessionToken BeginSession(
        IAnimationVfxCueSource source,
        AnimationVfxAnchorContext anchors,
        int layerOverride = -1,
        bool useWorldTimeScale = true, bool trackOneShots = false)
    {
        if (source == null)
            return default;

        AnimationVfxSessionToken token = CreateToken();
        _sessions.Add(token, new Session(source, anchors.WithFallbackRoot(transform), layerOverride, useWorldTimeScale, trackOneShots));
        return token;
    }

    public void HandleCue(AnimationVfxSessionToken token, int cueIndex)
    {
        if (!token.IsValid || cueIndex < 0 || !_sessions.TryGetValue(token, out Session session) || session.PhaseEnded)
            return;

        var replacedLoopKeys = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < session.Source.CueCount; i++)
        {
            IAnimationVfxCue cue = session.Source.GetCue(i);
            if (cue == null || cue.CueIndex != cueIndex || cue.Action != AnimationVfxAction.StartLoop ||
                cue.Prefab == null || string.IsNullOrWhiteSpace(cue.LoopKey))
            {
                continue;
            }

            string key = cue.LoopKey.Trim();
            if (replacedLoopKeys.Add(key))
                StopLoop(session, key, allowParticlesToFinish: false, extraLife: 0f);
        }

        for (int i = 0; i < session.Source.CueCount; i++)
        {
            IAnimationVfxCue cue = session.Source.GetCue(i);
            if (cue != null && cue.CueIndex == cueIndex)
                PlayCue(session, cue);
        }
    }

    public void EndPhase(AnimationVfxSessionToken token)
    {
        if (!_sessions.TryGetValue(token, out var session)) return;
        session.PhaseEnded = true;
        StopAllLoops(session);
    }

    public void EndSession(AnimationVfxSessionToken token, bool interrupted = false)
    {
        if (!token.IsValid || !_sessions.TryGetValue(token, out Session session))
            return;

        _sessions.Remove(token);
        StopAllLoops(session);
        if (interrupted) foreach (var lease in session.OwnedEffects) lease.Stop(false);
    }

    public void EndAllSessions()
    {
        if (_sessions.Count == 0)
            return;

        var sessions = new List<Session>(_sessions.Values);
        _sessions.Clear();
        for (int i = 0; i < sessions.Count; i++)
        {
            StopAllLoops(sessions[i]);
            foreach (var lease in sessions[i].OwnedEffects) lease.Stop(false);
        }
    }

    void OnDisable()
    {
        EndAllSessions();
    }

    AnimationVfxSessionToken CreateToken()
    {
        while (true)
        {
            if (_nextTokenValue <= 0)
                _nextTokenValue = 1;

            var token = new AnimationVfxSessionToken(_nextTokenValue++);
            if (!_sessions.ContainsKey(token))
                return token;
        }
    }

    void PlayCue(Session session, IAnimationVfxCue cue)
    {
        switch (cue.Action)
        {
            case AnimationVfxAction.StartLoop:
                StartLoop(session, cue);
                break;

            case AnimationVfxAction.StopLoop:
                StopLoop(session, cue.LoopKey, cue.AllowParticlesToFinish, cue.ExtraLife);
                break;

            case AnimationVfxAction.OneShot:
            default:
                SpawnOneShot(session, cue);
                break;
        }
    }

    void SpawnOneShot(Session session, IAnimationVfxCue cue)
    {
        if (cue.Prefab == null)
            return;

        VfxSpawner spawner = VfxSpawner.Instance;
        if (spawner == null)
            return;

        Transform anchor = AnimationVfxAnchorResolver.Resolve(session.Anchors, cue);
        AnimationVfxAnchorResolver.ResolvePose(anchor, cue, out Vector3 position, out Quaternion rotation);
        GameObject instance = spawner.SpawnVfx(cue.Prefab, position, rotation, cue.ExtraLife,
            minimumLifetime: GetAnimClipLifetime(cue.AnimClip),
            lifetimeMode: cue.LifetimeMode, explicitLifetime: cue.ExplicitLifetime,
            useWorldTimeScale: session.UseWorldTimeScale,
            configure: spawned => ConfigureInstance(spawned, session, anchor, cue));
        PlayAnimClip(instance, cue.AnimClip);
        if (session.TrackOneShots && instance != null) session.OwnedEffects.Add(new VfxLease(instance));
        if (instance != null) PlayCameraShake(cue);
    }

    static void ConfigureInstance(GameObject instance, Session session, Transform anchor, IAnimationVfxCue cue)
    {
        if (anchor != null) instance.GetComponent<PooledVfxHandle>().SetOwnerScene(anchor.gameObject.scene.handle);
        if (session.LayerOverride >= 0) SetLayerRecursive(instance.transform, session.LayerOverride);
        if (anchor != null && cue.Action == AnimationVfxAction.StartLoop &&
            cue.AnchorMode == AnimationVfxAnchorMode.FollowAnchor &&
            cue.Anchor != AnimationVfxAnchor.GenericBone && cue.SessionEndMode == VfxSessionEndMode.FinishParticles)
            instance.transform.localScale = Vector3.Scale(instance.transform.localScale, anchor.lossyScale);
        ApplyScale(instance, cue.LocalScale);
        ApplyFollowMode(instance, anchor, cue);
    }

    void StartLoop(Session session, IAnimationVfxCue cue)
    {
        if (cue.Prefab == null || string.IsNullOrWhiteSpace(cue.LoopKey))
            return;

        VfxSpawner spawner = VfxSpawner.Instance;
        if (spawner == null)
            return;

        string key = cue.LoopKey.Trim();
        Transform anchor = AnimationVfxAnchorResolver.Resolve(session.Anchors, cue);
        AnimationVfxAnchorResolver.ResolvePose(anchor, cue, out Vector3 position, out Quaternion rotation);
        Transform parent = cue.AnchorMode == AnimationVfxAnchorMode.FollowAnchor &&
            !UsesGenericBoneFollower(cue) && cue.SessionEndMode == VfxSessionEndMode.Immediate ? anchor : null;
        GameObject instance = spawner.SpawnLoopingVfx(cue.Prefab, position, rotation,
            parent: parent,
            useWorldTimeScale: session.UseWorldTimeScale,
            configure: spawned => ConfigureInstance(spawned, session, anchor, cue));
        if (instance == null) return;
        PlayAnimClip(instance, cue.AnimClip);

        PlayCameraShake(cue);

        if (!session.ActiveLoops.TryGetValue(key, out List<ActiveLoop> instances))
        {
            instances = new List<ActiveLoop>();
            session.ActiveLoops.Add(key, instances);
        }

        instances.Add(new ActiveLoop(instance, cue));
        if (session.TrackOneShots) session.OwnedEffects.Add(new VfxLease(instance));
    }

    static void PlayCameraShake(IAnimationVfxCue cue)
    {
        if (Application.isPlaying && !cue.CameraShakeDisabled && cue.CameraShakeStrength > 0f)
            GameplayCameraController.Instance?.AddImpulse(cue.CameraShakeStrength, cue.CameraShakeDuration,
                cue.CameraShakeFrequency, cue.CameraShakeStrengthMode, cue.CameraShakeStrengthCurve);
    }

    void StopLoop(Session session, string loopKey, bool allowParticlesToFinish, float extraLife)
    {
        if (session == null || string.IsNullOrWhiteSpace(loopKey))
            return;

        string key = loopKey.Trim();
        if (!session.ActiveLoops.TryGetValue(key, out List<ActiveLoop> instances))
            return;

        session.ActiveLoops.Remove(key);
        for (int i = 0; i < instances.Count; i++)
            instances[i].Lease.Stop(allowParticlesToFinish, extraLife);
    }

    void StopAllLoops(Session session)
    {
        if (session == null || session.ActiveLoops.Count == 0)
            return;

        var groups = new List<List<ActiveLoop>>(session.ActiveLoops.Values);
        session.ActiveLoops.Clear();
        for (int i = 0; i < groups.Count; i++)
        {
            List<ActiveLoop> instances = groups[i];
            for (int j = 0; j < instances.Count; j++)
                instances[j].Lease.Stop(instances[j].EndMode == VfxSessionEndMode.FinishParticles);
        }
    }

    static void SetLayerRecursive(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform child in t)
            SetLayerRecursive(child, layer);
    }

    static void ApplyScale(GameObject instance, Vector3 scaleMultiplier)
    {
        if (instance != null)
            instance.transform.localScale = Vector3.Scale(instance.transform.localScale, scaleMultiplier);
    }

    static void ApplyFollowMode(GameObject instance, Transform anchor, IAnimationVfxCue cue)
    {
        if (instance == null || anchor == null || cue == null ||
            cue.AnchorMode != AnimationVfxAnchorMode.FollowAnchor)
            return;

        if (UsesGenericBoneFollower(cue))
            ConfigureGenericBoneFollower(instance, anchor, cue);
        else if (cue.Action == AnimationVfxAction.StartLoop && cue.SessionEndMode == VfxSessionEndMode.FinishParticles)
        {
            var follower = instance.GetComponent<AnimationVfxFollowAnchor>();
            if (follower == null) follower = instance.AddComponent<AnimationVfxFollowAnchor>();
            follower.enabled = true;
            follower.Configure(anchor, cue.LocalPosition, Quaternion.Euler(cue.LocalEulerAngles), followScale: true);
        }
        else
            instance.transform.SetParent(anchor, true);
    }

    static bool UsesGenericBoneFollower(IAnimationVfxCue cue)
    {
        return cue != null &&
               cue.Anchor == AnimationVfxAnchor.GenericBone &&
               cue.AnchorMode == AnimationVfxAnchorMode.FollowAnchor;
    }

    static void ConfigureGenericBoneFollower(GameObject instance, Transform anchor, IAnimationVfxCue cue)
    {
        if (instance == null || anchor == null || cue == null)
            return;

        AnimationVfxFollowAnchor follower = instance.GetComponent<AnimationVfxFollowAnchor>();
        if (follower == null)
            follower = instance.AddComponent<AnimationVfxFollowAnchor>();
        follower.enabled = true;
        follower.Configure(anchor, cue.LocalPosition, Quaternion.Euler(cue.LocalEulerAngles));
    }

    static float GetAnimClipLifetime(AnimationClip clip)
    {
        return clip != null ? clip.length : 0f;
    }

    internal static void PlayAnimClip(GameObject instance, AnimationClip clip)
    {
        if (instance == null || clip == null)
            return;
        Animator animator = instance.GetComponentInChildren<Animator>(true);
        if (animator == null)
            return;
        AnimancerComponent animancer = animator.GetComponent<AnimancerComponent>();
        if (animancer == null)
            animancer = animator.gameObject.AddComponent<AnimancerComponent>();
        animancer.Play(clip);
    }
}
