using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

// Temporary live diagnostic. All trial settings are runtime copies; no assets are saved.
public static class RomaPointBlankProbe
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string Folder = Path.GetFullPath("../BuildArtifacts/RomaPointBlankFix");
    static readonly FieldInfo Facing = typeof(PlayerMovementCC).GetField("meleeFacingTarget", Hidden);
    static readonly FieldInfo Assist = typeof(PlayerMovementCC).GetField("approachRequest", Hidden);
    static readonly FieldInfo Budget = typeof(PlayerMovementCC).GetField("approachBudget", Hidden);
    static readonly FieldInfo DriverMotor = typeof(RootMotionCCDriver).GetField("_movementMotor", Hidden);
    static readonly MethodInfo Press = typeof(PlayerInputHandler).GetMethod("RequestMeleePress", Hidden);

    public static string Run()
    {
        if (!Application.isPlaying) return "Play Mode required";
        var h = UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "status.txt"), "Running");
        h.StartCoroutine(Observe(h));
        return "Recording point-blank action 1, controlled comparisons, and the authored combo.";
    }

    static IEnumerator Observe(DefensiveParryTestHarness h)
    {
        var p = h.Player;
        var e = h.Rector;
        var originalStats = p.baseStats;
        var originalPosition = p.transform.position;
        var originalRotation = p.transform.rotation;
        bool enabled = h.enabled;
        float capture = Time.captureDeltaTime;
        var savedMotor = DriverMotor.GetValue(p.RootMotionDriver);
        var owned = new List<UnityEngine.Object>();
        int invincible = e.HealthSystem.AcquireInvincibilityToken();
        var rows = new StringBuilder("mode,frame,time,action,norm,active,px,py,pz,dx,dy,dz,rootDx,rootDy,rootDz,yaw,yawChange,assistRequest,budget,exclude,targetDistance,visualX,visualY,visualZ,stopDistance,bodyGap\n");
        var report = new StringBuilder();
        try
        {
            h.enabled = false;
            Time.captureDeltaTime = 1f / 60f;
            var stats = UnityEngine.Object.Instantiate(originalStats); owned.Add(stats);
            var profile = UnityEngine.Object.Instantiate(originalStats.animProfile); owned.Add(profile);
            var combo = UnityEngine.Object.Instantiate(profile.lightMeleeSkill); owned.Add(combo);
            var sourceSteps = combo.ComboSteps.ToArray();
            var stepsField = typeof(SkillDefinition).GetField("comboSteps", Hidden);
            stats.animProfile = profile; profile.lightMeleeSkill = combo;
            p.baseStats = stats;
            var animator = p.AnimBrain.BoundAnimator;
            var traj = animator.transform.Find("root/c_traj");
            Vector3 direction = Vector3.ProjectOnPlane(e.transform.position - originalPosition, Vector3.up).normalized;
            if (direction.sqrMagnitude < .1f) direction = Vector3.forward;
            float standOff = p.cc.bounds.extents.x + e.ColliderRefs.CharacterPositionCollider.bounds.extents.x + .03f;
            Vector3 start = e.transform.position - direction * standOff;
            start.y = originalPosition.y;
            foreach (string mode in new[] { "authored", "noAssist", "combo" })
            {
                p.MeleeController.InterruptMelee();
                DriverMotor.SetValue(p.RootMotionDriver, savedMotor);
                yield return new WaitForSeconds(.6f);
                var steps = sourceSteps.ToArray();
                for (int i = 0; i < steps.Length; i++)
                {
                    if (mode == "noAssist" || mode == "lockedFacing") steps[i].approachMaxDistance = 0;
                    if (mode == "collision")
                    {
                        var leaf = UnityEngine.Object.Instantiate(steps[i].executionSkill); owned.Add(leaf);
                        typeof(SkillDefinition).GetField("ignoreCharacterCollisionDuringRootMotion", Hidden).SetValue(leaf, false);
                        steps[i].executionSkill = leaf;
                    }
                }
                stepsField.SetValue(combo, steps.ToList());
                p.cc.enabled = false;
                p.transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
                p.cc.enabled = true;
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.15f);
                if (mode == "noRoot") DriverMotor.SetValue(p.RootMotionDriver, null);
                var previous = p.transform.position;
                float yaw = p.transform.eulerAngles.y;
                Press.Invoke(p.inputHandler, new object[] { MeleeType.Light });
                if (!p.MeleeController.IsComboActive) throw new InvalidOperationException("Melee did not start: " + mode);
                report.AppendLine($"{mode}: start={previous:F4}; target={e.transform.position:F4}; selected={p.Targeting.CurrentTarget?.name}; assistAtStart={Assist.GetValue(p.movement)}; stop={steps[0].approachStopDistance}");
                if (mode == "lockedFacing") Facing.SetValue(p.movement, SkillTargetHandle.None);
                float peak = 0, peakYaw = 0, sum = 0, nativeSum = 0, time = 0;
                int peakFrame = 0, lastActive = -1, highest = 0, queued = 1, assistFrames = 0;
                for (int frame = 0; frame < 420; frame++)
                {
                    if (mode == "combo" && queued < 4 && p.AnimBrain.CurrentMeleeStepIndex == queued - 1)
                    { Press.Invoke(p.inputHandler, new object[] { MeleeType.Light }); queued++; }
                    yield return new WaitForEndOfFrame();
                    time += Time.deltaTime;
                    var pos = p.transform.position;
                    var delta = pos - previous;
                    float nextYaw = p.transform.eulerAngles.y;
                    float yawChange = Mathf.DeltaAngle(yaw, nextYaw);
                    var native = animator.deltaPosition;
                    var visual = traj ? traj.position : animator.transform.position;
                    int assist = (int)Assist.GetValue(p.movement);
                    if (assist != 0) assistFrames++;
                    var state = p.Visual.animancer.Layers[0].CurrentState;
                    int action = p.AnimBrain.CurrentMeleeStepIndex + 1;
                    bool active = p.MeleeController.IsComboActive;
                    if (active) { lastActive = frame; highest = Mathf.Max(highest, action); }
                    float distance = Vector3.ProjectOnPlane(delta, Vector3.up).magnitude;
                    if (distance > peak) { peak = distance; peakFrame = frame; }
                    peakYaw = Mathf.Max(peakYaw, Mathf.Abs(yawChange));
                    sum += distance; nativeSum += Vector3.ProjectOnPlane(native, Vector3.up).magnitude;
                    float gap = Vector3.ProjectOnPlane(e.transform.position - pos, Vector3.up).magnitude - e.ColliderRefs.CharacterPositionCollider.bounds.extents.x;
                    rows.AppendLine(FormattableString.Invariant($"{mode},{frame},{time:F5},{action},{state.NormalizedTime:F5},{active},{pos.x:F5},{pos.y:F5},{pos.z:F5},{delta.x:F5},{delta.y:F5},{delta.z:F5},{native.x:F5},{native.y:F5},{native.z:F5},{nextYaw:F4},{yawChange:F4},{assist},{Budget.GetValue(p.movement)},{p.cc.excludeLayers.value},{Vector3.ProjectOnPlane(e.transform.position-pos,Vector3.up).magnitude:F5},{visual.x:F5},{visual.y:F5},{visual.z:F5},{p.AnimBrain.CurrentMeleeStep.approachStopDistance},{gap:F5}"));
                    previous = pos; yaw = nextYaw;
                    if (!active && frame - lastActive >= 12) break;
                }
                report.AppendLine($"  actions={highest}, peakStep={peak:F5}m at frame={peakFrame}, peakYaw={peakYaw:F2}, travel={sum:F5}m, nativeTravel={nativeSum:F5}m, assistFrames={assistFrames}, end={p.transform.position:F4}");
                File.WriteAllText(Path.Combine(Folder, "summary.txt"), report.ToString());
            }
            File.WriteAllText(Path.Combine(Folder, "status.txt"), "Completed");
        }
        finally
        {
            p.MeleeController.InterruptMelee();
            DriverMotor.SetValue(p.RootMotionDriver, savedMotor);
            p.baseStats = originalStats;
            p.cc.enabled = false;
            p.transform.SetPositionAndRotation(originalPosition, originalRotation);
            p.cc.enabled = true;
            Physics.SyncTransforms();
            e.HealthSystem.ReleaseInvincibilityToken(invincible);
            Time.captureDeltaTime = capture;
            h.enabled = enabled;
            foreach (var obj in owned) UnityEngine.Object.Destroy(obj);
            File.WriteAllText(Path.Combine(Folder, "trace.csv"), rows.ToString());
            File.WriteAllText(Path.Combine(Folder, "summary.txt"), report.ToString());
        }
    }
}
