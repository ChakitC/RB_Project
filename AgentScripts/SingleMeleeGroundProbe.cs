using System;
using System.Collections;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

public static class SingleMeleeGroundProbe
{
    public static string Run()
    {
        var p = UnityEngine.Object.FindFirstObjectByType<PlayerContext>();
        p.StartCoroutine(Observe(p));
        return "Measuring one attack through its return to Idle.";
    }
    static IEnumerator Observe(PlayerContext p)
    {
        while (p.MeleeController.IsComboActive) yield return null;
        var skin = p.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body");
        var animator = skin.GetComponentInParent<Animator>();
        var pelvis = animator.GetComponentsInChildren<Transform>().First(t => t.name == "root.x");
        var trajectory = animator.GetComponentsInChildren<Transform>().First(t => t.name == "c_traj");
        var mesh = new Mesh();
        var rigRoot = animator.transform.Find("root");
        var log = new StringBuilder("time,active,clip,normalized,weight,actorY,modelY,minY,maxY,pelvisY,trajY,pelvisRotation,rootMotion,rigRootX,trajLocalY,trajLocalZ\n");
        double start = Time.realtimeSinceStartupAsDouble;
        bool pressed = false;
        try
        {
            while (Time.realtimeSinceStartupAsDouble - start < 3)
            {
                if (!pressed && Time.realtimeSinceStartupAsDouble - start > .2)
                {
                    typeof(PlayerInputHandler).GetMethod("RequestMeleePress", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(p.GetComponentInChildren<PlayerInputHandler>(), new object[] { MeleeType.Light });
                    pressed = true;
                }
                yield return new WaitForEndOfFrame();
                var state = p.Visual.animancer.Layers[0].CurrentState;
                skin.BakeMesh(mesh);
                var vertices = mesh.vertices.Select(v => skin.transform.TransformPoint(v)).ToArray();
                log.AppendLine($"{Time.realtimeSinceStartupAsDouble-start:F4},{p.MeleeController.IsComboActive},{state?.Clip?.name},{state?.NormalizedTime:F3},{state?.Weight:F3},{p.transform.position.y:F4},{animator.transform.localPosition.y:F4},{vertices.Min(v=>v.y):F4},{vertices.Max(v=>v.y):F4},{pelvis.position.y:F4},{trajectory.position.y:F4},{pelvis.localRotation.eulerAngles.ToString().Replace(',', ';')},{animator.applyRootMotion},{rigRoot.localEulerAngles.x:F4},{trajectory.localPosition.y:F4},{trajectory.localPosition.z:F4}");
            }
        }
        finally
        {
            UnityEngine.Object.Destroy(mesh);
            File.WriteAllText("../BuildArtifacts/single-melee-ground.csv", log.ToString());
        }
    }
}
