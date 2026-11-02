using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

public static class RomaGroundFixLiveProbe
{
    public static string Run()
    {
        var h = UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        h.StartCoroutine(Observe(h));
        return "Checking actual TestSkill returns after Actions 1, 2 and 3.";
    }

    static IEnumerator Observe(DefensiveParryTestHarness h)
    {
        var log = new StringBuilder("lastAction,time,comboActive,step,weight,actorY,minMeshY,trajY\n");
        var summary = new StringBuilder();
        var mesh = new Mesh();
        try
        {
            for (int last = 1; last <= 3; last++)
            {
                h.ResetTrial(); h.SetTestControlsOpen(false);
                yield return new WaitForSeconds(.7f);
                while (h.IsResetting) yield return null;
                var p = h.Player;
                var skin = p.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body");
                var animator = skin.GetComponentInParent<Animator>();
                var trajectory = animator.transform.Find("root/c_traj");
                var input = p.GetComponentInChildren<PlayerInputHandler>();
                var press = typeof(PlayerInputHandler).GetMethod("RequestMeleePress", BindingFlags.Instance | BindingFlags.NonPublic);
                press.Invoke(input, new object[] { MeleeType.Light });
                if (!p.MeleeController.IsComboActive) throw new InvalidOperationException("Melee did not start.");
                int requested = 1, highestStep = 0;
                float started = Time.realtimeSinceStartup, ended = -1, min = float.PositiveInfinity;
                while (Time.realtimeSinceStartup - started < 10)
                {
                    if (requested < last && p.AnimBrain.CurrentMeleeStepIndex == requested - 1)
                    {
                        press.Invoke(input, new object[] { MeleeType.Light });
                        requested++;
                    }
                    if (p.MeleeController.IsComboActive) highestStep = Mathf.Max(highestStep, p.AnimBrain.CurrentMeleeStepIndex);
                    yield return new WaitForEndOfFrame();
                    bool active = p.MeleeController.IsComboActive;
                    if (!active && ended < 0) ended = Time.realtimeSinceStartup;
                    skin.BakeMesh(mesh);
                    float y = mesh.vertices.Min(v => skin.transform.TransformPoint(v).y);
                    if (!active) min = Mathf.Min(min, y);
                    var state = p.Visual.animancer.Layers[0].CurrentState;
                    log.AppendLine($"{last},{Time.realtimeSinceStartup-started:F4},{active},{p.AnimBrain.CurrentMeleeStepIndex},{state.Weight:F4},{p.transform.position.y:F4},{y:F4},{trajectory.position.y:F4}");
                    if (!active && state.Weight > .35f && state.Weight < .65f)
                        ScreenCapture.CaptureScreenshot("../BuildArtifacts/RomaAutoAttackGroundFix/action" + last + "-return.png");
                    if (ended > 0 && Time.realtimeSinceStartup - ended > .65f) break;
                }
                bool passed = highestStep == last - 1 && ended > 0 && min >= -.001f;
                summary.AppendLine($"Action {last}: reached={highestStep+1}, minWorldMeshYDuringReturn={min:F5}, {(passed ? "PASS" : "FAIL")}");
            }
        }
        finally
        {
            UnityEngine.Object.Destroy(mesh);
            File.WriteAllText("../BuildArtifacts/RomaAutoAttackGroundFix/live.csv", log.ToString());
            File.WriteAllText("../BuildArtifacts/RomaAutoAttackGroundFix/live-summary.txt", summary.ToString());
            h.ResetTrial(); h.SetTestControlsOpen(false);
        }
    }
}
