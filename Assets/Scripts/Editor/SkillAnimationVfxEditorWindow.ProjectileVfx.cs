using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] float projectileImpactDistance;
    readonly List<PreviewShot> previewShots = new();
    bool projectileVfxInFlight;
    bool projectilePreviewSampled;
    // Reuse the Timeline's particle clock, Cartoon FX support and disposable playback clones.
    sealed class ShotEffect
    {
        SkillVfxAuthoringEntry entry;
        GameObject prefab;

        public bool Sample(GameObject source, Scene scene, Pose pose, float scale, float age, bool trail, bool restart, float stopTime = -1f)
        {
            if (source != prefab) Clear();
            if (!source || age < 0f)
            {
                if (entry) entry.StopTimelinePreview();
                return false;
            }
            if (!entry)
            {
                var go = new GameObject("Projectile preview · " + source.name) { hideFlags = HideFlags.HideAndDontSave };
                SceneManager.MoveGameObjectToScene(go, scene);
                entry = go.AddComponent<SkillVfxAuthoringEntry>();
                entry.Configure(new AnimationVfxCue { prefab = source, action = trail ? AnimationVfxAction.StartLoop : AnimationVfxAction.OneShot });
                prefab = source;
            }
            entry.transform.SetPositionAndRotation(pose.position, pose.rotation);
            entry.transform.localScale = Vector3.one * scale;
            if (entry.TryGetWorldTimelinePivot(entry.transform, out var visual))
            {
                visual.SetPositionAndRotation(pose.position, pose.rotation);
                visual.localScale = prefab.transform.localScale * scale;
            }
            return entry.SampleTimelinePreview(age, stopTime, trail, 0f, restart);
        }

        public void Clear()
        {
            if (entry)
            {
                entry.DestroyVisualPreview();
                DestroyImmediate(entry.gameObject);
            }
            prefab = null;
            entry = null;
        }
    }

    sealed class PreviewShot
    {
        readonly ShotEffect flash = new(), trail = new(), hit = new();
        float lastTrailAge = -1f;
        GameObject lastTrail;
        Pose lastLaunch;

        public bool Sample(ProjectileSkillPayloadDef payload, ProjectileConfig config, Scene scene, Pose launch,
            Vector3 target, Vector3 planeNormal, float speed, float age, bool restart)
        {
            float life = Mathf.Max(.01f, config ? config.lifeTime : 3f);
            var motion = config ? config.motion : null;
            var flight = motion ? new ProjectileMotion.Flight(motion, launch, target, speed) : default;
            var pose = launch;
            float time = 0f;
            bool impact = false;
            float end = Mathf.Min(age, life);
            bool visible = flash.Sample(payload.ProjectileSpawnFlashPrefab, scene, launch, 1f, age, false, restart);
            restart |= age < lastTrailAge || lastTrail != payload.ProjectileTrailVfxPrefab ||
                launch.position != lastLaunch.position || launch.rotation != lastLaunch.rotation;
            var trailPrefab = payload.ProjectileTrailVfxPrefab;
            float scale = payload.ProjectileHitVfxScale;
            if (restart || lastTrailAge < 0f)
                trail.Sample(trailPrefab, scene, new Pose(launch.position, Quaternion.identity), scale, 0f, true, true);

            // Sweep the authored flight against a preview plane. Expiry alone never produces a hit.
            while (time < end && !impact && (!motion || !flight.Finished))
            {
                var previous = pose;
                float delta = Mathf.Min(1f / 30f, end - time);
                if (motion)
                {
                    float left = delta;
                    flight.Step(ref left, target);
                    delta -= left;
                    pose = flight.pose;
                    if (delta <= 0f) break;
                }
                else pose.position += pose.forward * (speed * delta);
                float from = Vector3.Dot(target - previous.position, planeNormal);
                float to = Vector3.Dot(target - pose.position, planeNormal);
                if (from >= 0f && to <= 0f && from > to)
                {
                    float fraction = from / (from - to);
                    pose.position = Vector3.Lerp(previous.position, pose.position, fraction);
                    delta *= fraction;
                    impact = true;
                }
                float next = time + delta;
                if (!impact && next <= time) break;
                time = next;
                if (!impact && (restart || time > lastTrailAge) &&
                    (time >= end || Mathf.FloorToInt(time * 30f) != Mathf.FloorToInt((time - delta) * 30f)))
                    trail.Sample(trailPrefab, scene, new Pose(pose.position, pose.rotation * Quaternion.Inverse(launch.rotation)),
                        scale, time, true, false);
            }
            bool flying = !impact && age < life && (!motion || !flight.Finished);
            if (!flying)
            {
                var tailPose = new Pose(pose.position, pose.rotation * Quaternion.Inverse(launch.rotation));
                visible |= trail.Sample(trailPrefab, scene, tailPose, scale, age, true, false, time);
            }
            visible |= hit.Sample(payload.ProjectileHitVfxPrefab, scene, new Pose(pose.position, Quaternion.LookRotation(-planeNormal)),
                scale, impact ? age - time : -1f, false, restart);
            lastTrailAge = age;
            lastTrail = trailPrefab;
            lastLaunch = launch;
            return visible || flying;
        }

        public void Clear() { flash.Clear(); trail.Clear(); hit.Clear(); }
    }

    void SampleProjectileVfx(IAnimationVfxTimelineSource source, AnimationClip clip, bool restart)
    {
        var skill = ReleaseSkill(source);
        var root = authoringTarget ? authoringTarget.CharacterRoot : null;
        if (!skill || !root || skill.payload is not CompositeSkillPayloadDef composite)
        { ClearProjectileVfx(); return; }
        ProjectileSkillPayloadDef payload = null;
        foreach (var step in composite.Steps)
            if (step is PayloadStep part && string.IsNullOrWhiteSpace(part.RequiredUpgradeId) && part.Payload is ProjectileSkillPayloadDef shot)
            { payload = shot; break; }
        if (!payload) { ClearProjectileVfx(); return; }
        projectilePreviewSampled = true;
        if (!payload.HasProjectilePresentationAssets) { TrimPreviewShots(0); projectileVfxInFlight = false; return; }
        bool sampledPose = false;
        int used = 0;
        projectileVfxInFlight = false;
        try
        {
            if (skill.HasProjectileReleases)
            {
                foreach (var marker in skill.projectileReleases)
                    if (marker != null) SampleRelease(marker, marker.normalizedTime);
            }
            else SampleRelease(null, skill.GetCastPointNormalized());
        }
        finally { if (sampledPose) previewSession.Sample(normalizedTime); }
        TrimPreviewShots(used);

        void SampleRelease(ProjectileReleaseMarker marker, float releaseTime)
        {
            float age = (normalizedTime - releaseTime) * clip.length + releaseTailSeconds;
            if (age < 0f) return;
            sampledPose = true;
            previewSession.Sample(releaseTime);
            var origin = SkillVfxAnchorResolver.CreateContext(root).CastOrigin ?? root;
            var muzzle = payload.ResolveLaunchPosition(origin, marker);
            var facing = ProjectileSkillPayloadDef.LaunchRotation(marker, origin.rotation, root.rotation, origin.forward);
            var normal = facing * Vector3.forward;
            var config = payload.ResolveConfig(marker);
            float speed = payload.ResolveSpeed(marker, skill);
            float distance = projectileImpactDistance > 0f ? projectileImpactDistance :
                Mathf.Max(.01f, speed * Mathf.Min(.6f, (config ? config.lifeTime : 3f) * .8f));
            var target = muzzle + normal * distance;
            var pattern = payload.ResolvePattern(marker);
            int count = pattern ? pattern.shots.Count : Mathf.Max(1, skill.baseProjectilesCount);
            for (int i = 0; i < count; i++)
            {
                if (used == previewShots.Count) previewShots.Add(new PreviewShot());
                var launch = payload.ResolveShotPose(pattern, new Pose(muzzle, facing), normal, i, count);
                projectileVfxInFlight |= previewShots[used++].Sample(payload, config, root.gameObject.scene,
                    launch, target, normal, speed, age, restart);
            }
        }
    }

    void TrimPreviewShots(int count)
    {
        for (int i = previewShots.Count - 1; i >= count; i--)
        { previewShots[i].Clear(); previewShots.RemoveAt(i); }
    }

    void ClearProjectileVfx() { TrimPreviewShots(0); projectileVfxInFlight = projectilePreviewSampled = false; }
}
