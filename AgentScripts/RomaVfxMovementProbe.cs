using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

// Read-only measurements during real combo playback. Trial settings are runtime copies.
public static class RomaVfxMovementProbe
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string Folder = Path.GetFullPath("../BuildArtifacts/RomaVfxMovementFix");
    static readonly FieldInfo Anchor = typeof(AnimationVfxFollowAnchor).GetField("anchor", Hidden);
    static readonly FieldInfo LocalPosition = typeof(AnimationVfxFollowAnchor).GetField("localPosition", Hidden);
    static readonly FieldInfo LocalRotation = typeof(AnimationVfxFollowAnchor).GetField("localRotation", Hidden);
    static readonly FieldInfo Budget = typeof(PlayerMovementCC).GetField("approachBudget", Hidden);
    static readonly FieldInfo Request = typeof(PlayerMovementCC).GetField("approachRequest", Hidden);
    static readonly MethodInfo Press = typeof(PlayerInputHandler).GetMethod("RequestMeleePress", Hidden);
    sealed class Sample
    {
        public PooledVfxHandle Handle;
        public Vector3 Spawn, Last;
        public float Error, Drift, RotationError;
        public string Prefab;
        public bool Follows;
        public int Action, Frames;
    }

    public static string Run()
    {
        if (!Application.isPlaying) return "Play Mode required";
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "status.txt"), "Running");
        var h = UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        h.StartCoroutine(Observe(h));
        return "Measuring real VFX transforms after all LateUpdates, during all four Actions.";
    }

    static IEnumerator Observe(DefensiveParryTestHarness h)
    {
        var p = h.Player;
        var e = h.Rector;
        var originalStats = p.baseStats;
        Vector3 originalPosition = p.transform.position;
        Quaternion originalRotation = p.transform.rotation;
        bool harnessEnabled = h.enabled;
        float capture = Time.captureDeltaTime;
        int invincible = e.HealthSystem.AcquireInvincibilityToken();
        var owned = new List<UnityEngine.Object>();
        var report = new StringBuilder();
        var rows = new StringBuilder("mode,frame,action,norm,assistMoved,playerX,playerZ,effect,prefab,follow,error,rotationError,drift,fxX,fxY,fxZ,expectedX,expectedY,expectedZ\n");
        try
        {
            h.enabled = false;
            Time.captureDeltaTime = 1f / 60f;
            var stats = UnityEngine.Object.Instantiate(originalStats); owned.Add(stats);
            var profile = UnityEngine.Object.Instantiate(stats.animProfile); owned.Add(profile);
            var combo = UnityEngine.Object.Instantiate(profile.lightMeleeSkill); owned.Add(combo);
            var sourceSteps = combo.ComboSteps.ToArray();
            var prefabs = new HashSet<GameObject>(sourceSteps.SelectMany(s => s.executionSkill.SkillVfxEvents).Where(c => c != null && c.prefab).Select(c => c.prefab));
            stats.animProfile = profile; profile.lightMeleeSkill = combo; p.baseStats = stats;
            foreach (var mode in new[] { "close", "approach", "noAssist" })
            {
                p.MeleeController.InterruptMelee();
                yield return new WaitForSeconds(1f);
                var steps = sourceSteps.ToArray();
                if (mode == "noAssist") for (int i = 0; i < steps.Length; i++) steps[i].approachMaxDistance = 0;
                typeof(SkillDefinition).GetField("comboSteps", Hidden).SetValue(combo, steps.ToList());
                var start = e.transform.position - Vector3.forward * (mode == "close" ? .83f : 6f);
                start.y = originalPosition.y;
                p.cc.enabled = false;
                p.transform.SetPositionAndRotation(start, Quaternion.identity);
                p.cc.enabled = true;
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.2f);
                var samples = new Dictionary<string, Sample>();
                var previous = new HashSet<string>(UnityEngine.Object.FindObjectsByType<PooledVfxHandle>(FindObjectsSortMode.None)
                    .Where(f => f.gameObject.activeInHierarchy).Select(f => f.GetInstanceID() + ":" + f.Generation));
                Press.Invoke(p.inputHandler, new object[] { MeleeType.Light });
                if (!p.MeleeController.IsComboActive) throw new InvalidOperationException("Melee rejected: " + mode);
                int queued = 1, highest = 0, lastActive = 0, assistFrames = 0;
                float totalAssist = 0, maxFollowError = 0;
                for (int frame = 0; frame < 420; frame++)
                {
                    if (queued < 4 && p.AnimBrain.CurrentMeleeStepIndex == queued - 1)
                    { Press.Invoke(p.inputHandler, new object[] { MeleeType.Light }); queued++; }
                    int request = (int)Request.GetValue(p.movement);
                    float budget = (float)Budget.GetValue(p.movement);
                    yield return new WaitForEndOfFrame();
                    float consumed = request != 0 && (int)Request.GetValue(p.movement) == request
                        ? Mathf.Max(0, budget - (float)Budget.GetValue(p.movement)) : 0;
                    totalAssist += consumed;
                    if (consumed > .00001f) assistFrames++;
                    int action = p.AnimBrain.CurrentMeleeStepIndex + 1;
                    bool active = p.MeleeController.IsComboActive;
                    if (active) { highest = Mathf.Max(highest, action); lastActive = frame; }
                    foreach (var fx in UnityEngine.Object.FindObjectsByType<PooledVfxHandle>(FindObjectsSortMode.None))
                    {
                        if (!fx.gameObject.activeInHierarchy || !prefabs.Contains(fx.SourcePrefab)) continue;
                        string key = fx.GetInstanceID() + ":" + fx.Generation;
                        if (previous.Contains(key)) continue;
                        var follower = fx.GetComponent<AnimationVfxFollowAnchor>();
                        var anchor = follower && follower.enabled ? (Transform)Anchor.GetValue(follower) : null;
                        bool follows = anchor && anchor.IsChildOf(p.transform);
                        if (!samples.TryGetValue(key, out var sample))
                        {
                            sample = new Sample { Handle = fx, Spawn = fx.transform.position, Last = fx.transform.position,
                                Prefab = fx.SourcePrefab.name, Follows = follows, Action = action };
                            samples.Add(key, sample);
                        }
                        Vector3 expected = follows ? anchor.position + anchor.rotation * (Vector3)LocalPosition.GetValue(follower) : sample.Spawn;
                        float error = follows ? Vector3.Distance(fx.transform.position, expected) : 0;
                        float rotationError = follows ? Quaternion.Angle(fx.transform.rotation, anchor.rotation * (Quaternion)LocalRotation.GetValue(follower)) : 0;
                        float drift = Vector3.Distance(fx.transform.position, sample.Spawn);
                        sample.Error = Mathf.Max(sample.Error, error); sample.RotationError = Mathf.Max(sample.RotationError, rotationError);
                        sample.Drift = Mathf.Max(sample.Drift, drift); sample.Last = fx.transform.position; sample.Frames++;
                        maxFollowError = Mathf.Max(maxFollowError, error);
                        var pos = fx.transform.position;
                        rows.AppendLine(FormattableString.Invariant($"{mode},{frame},{action},{p.Visual.animancer.Layers[0].CurrentState.NormalizedTime:F5},{consumed:F5},{p.transform.position.x:F5},{p.transform.position.z:F5},{key},{sample.Prefab},{follows},{error:F6},{rotationError:F4},{drift:F5},{pos.x:F5},{pos.y:F5},{pos.z:F5},{expected.x:F5},{expected.y:F5},{expected.z:F5}"));
                    }
                    if (!active && frame - lastActive > 30) break;
                }
                report.AppendLine($"{mode}: actions={highest}, selected={p.Targeting.CurrentTarget?.name}, assistTravel={totalAssist:F5}, assistFrames={assistFrames}, followMaxError={maxFollowError:F6}");
                foreach (var s in samples.Values)
                    report.AppendLine($"  Action {s.Action}: {s.Prefab}; follow={s.Follows}; samples={s.Frames}; maxFollowError={s.Error:F6}m; maxYawError={s.RotationError:F4}; worldDrift={s.Drift:F5}m");
                File.WriteAllText(Path.Combine(Folder, "summary.txt"), report.ToString());
            }
            File.WriteAllText(Path.Combine(Folder, "status.txt"), "Completed");
        }
        finally
        {
            p.MeleeController.InterruptMelee(); p.baseStats = originalStats;
            p.cc.enabled = false; p.transform.SetPositionAndRotation(originalPosition, originalRotation); p.cc.enabled = true;
            Physics.SyncTransforms();
            e.HealthSystem.ReleaseInvincibilityToken(invincible);
            h.enabled = harnessEnabled; Time.captureDeltaTime = capture;
            foreach (var obj in owned) UnityEngine.Object.Destroy(obj);
            File.WriteAllText(Path.Combine(Folder, "trace.csv"), rows.ToString());
            File.WriteAllText(Path.Combine(Folder, "summary.txt"), report.ToString());
        }
    }
}
