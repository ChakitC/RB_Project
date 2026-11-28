#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-500)]
public sealed class ProjectileDesignerRange : MonoBehaviour
{
    [Serializable]
    public class Settings
    {
        public Vector3 muzzle, aim = new Vector3(6, 0, 0.75f);
        public bool moves, wall;
        public Vector3 direction = Vector3.right;
        [Min(0)] public float distance = 3f, targetSpeed = 2f;
        public Vector3 wallCenter = new Vector3(3, 0, 0), wallSize = new Vector3(0.15f, 3, 3);
        [Min(0.01f)] public float speed = 4f, lifetime = 5f;

        public Vector3 TargetAt(float t)
        {
            if (!moves || distance <= 0f) return aim;
            float offset = Mathf.PingPong(t * Mathf.Max(0, targetSpeed), distance);
            return aim + direction.normalized * offset;
        }
    }

    [Serializable]
    public class Trace
    {
        public List<Vector3> positions = new();
        public List<float> times = new();
        public string outcome;
        public float ended;
        public bool released;
        public void Sample(float time, Vector3 position)
        {
            positions.Add(position);
            times.Add(time);
        }
    }

    public List<Trace> traces = new();
    readonly List<Projectile> live = new();
    ProjectileConfig config;
    GameObject target, wall;
    static Projectile rangeTemplate;
    Settings settings;
    float time;
    bool fired;

    public void Fire(ShotPattern pattern, ProjectileMotion motion, Settings input, Projectile prefab)
    {
        settings = input;
        config = ScriptableObject.CreateInstance<ProjectileConfig>();
        config.motion = motion;
        config.lifeTime = input.lifetime;
        config.baseSpeed = input.speed;
        target = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        target.name = "Range target";
        target.transform.position = input.aim;
        target.transform.localScale = Vector3.one * 0.5f;
        if (input.wall)
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Range wall";
            wall.transform.SetPositionAndRotation(input.wallCenter, Quaternion.identity);
            wall.transform.localScale = input.wallSize;
        }
        Physics.SyncTransforms();
        if (!prefab)
        {
            if (!rangeTemplate)
            {
                var template = new GameObject("Range projectile template");
                template.SetActive(false);
                template.transform.SetParent(ProjectilePool.Instance.transform, false);
                template.layer = LayerMask.NameToLayer("PlayerBullet");
                template.AddComponent<SphereCollider>().radius = 0.045f;
                rangeTemplate = template.AddComponent<Projectile>();
            }
            prefab = rangeTemplate;
        }
        var pool = ProjectilePool.Instance;
        var flightTarget = new ProjectileFlightTarget(input.aim, null, target.transform);
        for (int i = 0; i < pattern.shots.Count; i++)
        {
            Pose spawn = pattern.Resolve(i, new Pose(input.muzzle, Quaternion.identity));
            var shot = pool.AcquireInactive(prefab, spawn.position, spawn.rotation);
            var trace = new Trace();
            trace.Sample(0f, spawn.position);
            traces.Add(trace);
            live.Add(shot);
            shot.Init(config, new ProjectileContext { dir = spawn.forward, flightTarget = flightTarget,
                stats = new ProjectileStats { speed = input.speed }, projectilePrefab = prefab });
            shot.PreviewContact += (age, position, collider) =>
            {
                if (!collider || !string.IsNullOrEmpty(trace.outcome)) return;
                trace.Sample(age, position);
                trace.ended = age;
                trace.outcome = collider.gameObject == target ? "Target" : "Wall";
            };
            shot.PreviewEnd += (age, position) =>
            {
                trace.released = true;
                if (!string.IsNullOrEmpty(trace.outcome)) return;
                trace.Sample(age, position);
                trace.ended = age;
                trace.outcome = "Expired";
            };
            pool.ActivateForSpawn(shot);
        }
        fired = true;
    }

    void FixedUpdate()
    {
        if (!fired) return;
        for (int i = 0; i < live.Count; i++)
            if (time > 0f && string.IsNullOrEmpty(traces[i].outcome) && live[i])
                traces[i].Sample(time, live[i].GetComponent<Rigidbody>().position);
        target.transform.position = settings.TargetAt(time);
        if (settings.moves) Physics.SyncTransforms();
        time += Time.fixedDeltaTime * TimeSlowManager.Instance.WorldTimeScale;
    }

    public void StopRun()
    {
        fired = false;
        for (int i = 0; i < live.Count; i++)
            if (live[i] && !traces[i].released) live[i].DespawnForRoomTransition();
        if (target) { target.SetActive(false); Destroy(target); }
        if (wall) { wall.SetActive(false); Destroy(wall); }
        if (config) Destroy(config);
        Destroy(gameObject);
    }
}
#endif
