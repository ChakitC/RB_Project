using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// In-memory diagnostic. Never changes imported clips or scene objects.
public static class MeleeBlendIsolationProbe
{
    public static string Run()
    {
        var attack = AssetDatabase.LoadAllAssetsAtPath("Assets/Animation/Ch_Roma_Anim/Test Auto Attack/Roma_AutoAttack_Test.fbx")
            .OfType<AnimationClip>().First(c => c.name.EndsWith("Action_1"));
        var idle = AssetDatabase.LoadAllAssetsAtPath("Assets/Animation/Ch_Roma_Anim/Roma_Idle.Battle.fbx")
            .OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Character/Roma/Roma.fbx");
        var normalized = UnityEngine.Object.Instantiate(attack);
        var normalizedFull = UnityEngine.Object.Instantiate(attack);
        var rows = new List<object>();
        try
        {
            NormalizeBasis(normalized);
            NormalizeBasis(normalizedFull);
            AlignTrajectory(normalizedFull, idle, model);
            foreach (int fixedBasis in new[] { 0, 1, 2 })
            foreach (bool rootMotion in new[] { false, true })
            foreach (float idleWeight in new[] { 0f, .25f, .5f, .75f, 1f })
                rows.Add(Sample(model, fixedBasis == 2 ? normalizedFull : fixedBasis == 1 ? normalized : attack, idle, fixedBasis, rootMotion, idleWeight));
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(rows, Newtonsoft.Json.Formatting.Indented);
            File.WriteAllText("../BuildArtifacts/melee-blend-isolation.json", json);
            return json;
        }
        finally { UnityEngine.Object.DestroyImmediate(normalized); UnityEngine.Object.DestroyImmediate(normalizedFull); }
    }

    static object Sample(GameObject model, AnimationClip attack, AnimationClip idle, int fixedBasis, bool rootMotion, float idleWeight)
    {
        var clone = UnityEngine.Object.Instantiate(model);
        clone.name = "Melee Blend Diagnostic";
        clone.hideFlags = HideFlags.HideAndDontSave;
        clone.transform.position = new Vector3(1000f, 0f, 1000f);
        var animator = clone.GetComponent<Animator>();
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = rootMotion;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var graph = PlayableGraph.Create("Melee Blend Isolation");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        var mesh = new Mesh();
        try
        {
            var mixer = AnimationMixerPlayable.Create(graph, 2);
            var a = AnimationClipPlayable.Create(graph, attack);
            var b = AnimationClipPlayable.Create(graph, idle);
            a.SetApplyFootIK(false); a.SetApplyPlayableIK(false);
            b.SetApplyFootIK(false); b.SetApplyPlayableIK(false);
            a.SetTime(attack.length - .0001f); a.SetSpeed(0);
            b.SetTime(.05f); b.SetSpeed(0);
            graph.Connect(a, 0, mixer, 0); graph.Connect(b, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f-idleWeight); mixer.SetInputWeight(1, idleWeight);
            var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
            output.SetSourcePlayable(mixer);
            graph.Play(); graph.Evaluate(0f);
            var body = clone.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body");
            body.BakeMesh(mesh);
            var ys = mesh.vertices.Select(v => body.transform.TransformPoint(v).y - clone.transform.position.y).ToArray();
            var root = clone.transform.Find("root");
            var traj = root.Find("c_traj");
            return new { fixedBasis, rootMotion, idleWeight, minY = ys.Min(), maxY = ys.Max(),
                actorY = clone.transform.position.y, rootX = root.localEulerAngles.x,
                trajY = traj.position.y - clone.transform.position.y,
                trajLocalY = traj.localPosition.y, trajLocalZ = traj.localPosition.z };
        }
        finally
        {
            graph.Destroy();
            UnityEngine.Object.DestroyImmediate(mesh);
            UnityEngine.Object.DestroyImmediate(clone);
        }
    }

    static AnimationCurve Read(AnimationClip clip, string path, string property)
    {
        return AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property));
    }
    static void Write(AnimationClip clip, string path, string property, AnimationCurve curve)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);
    }
    static void NormalizeBasis(AnimationClip clip)
    {
        // Move the constant parent rotation into its only direct child, preserving the attack's world pose.
        var basis = new Quaternion(Read(clip,"root","m_LocalRotation.x").Evaluate(0),
            Read(clip,"root","m_LocalRotation.y").Evaluate(0), Read(clip,"root","m_LocalRotation.z").Evaluate(0),
            Read(clip,"root","m_LocalRotation.w").Evaluate(0));
        var pos = new[] { "x", "y", "z" }.Select(c => Read(clip,"root/c_traj","m_LocalPosition."+c)).ToArray();
        var rot = new[] { "x", "y", "z", "w" }.Select(c => Read(clip,"root/c_traj","m_LocalRotation."+c)).ToArray();
        var pc = Enumerable.Range(0,3).Select(_=>new AnimationCurve()).ToArray();
        var qc = Enumerable.Range(0,4).Select(_=>new AnimationCurve()).ToArray();
        int count = Mathf.CeilToInt(clip.length * 120);
        for (int i=0; i<=count; i++)
        {
            float t = clip.length*i/count;
            var p = basis * new Vector3(pos[0].Evaluate(t),pos[1].Evaluate(t),pos[2].Evaluate(t));
            var q = basis * new Quaternion(rot[0].Evaluate(t),rot[1].Evaluate(t),rot[2].Evaluate(t),rot[3].Evaluate(t));
            for(int j=0;j<3;j++) pc[j].AddKey(t,p[j]);
            for(int j=0;j<4;j++) qc[j].AddKey(t,q[j]);
        }
        string[] axes = { "x", "y", "z", "w" };
        for(int j=0;j<3;j++) Write(clip,"root/c_traj","m_LocalPosition."+axes[j],pc[j]);
        for(int j=0;j<4;j++)
        {
            Write(clip,"root/c_traj","m_LocalRotation."+axes[j],qc[j]);
            Write(clip,"root","m_LocalRotation."+axes[j],AnimationCurve.Constant(0,clip.length,j==3 ? 1 : 0));
        }
        clip.EnsureQuaternionContinuity();
    }

    static void AlignTrajectory(AnimationClip clip, AnimationClip idle, GameObject model)
    {
        string path = "root/c_traj";
        string[] axes = { "x", "y", "z", "w" };
        var old = new Quaternion(); var desired = new Quaternion();
        for(int j=0;j<4;j++)
        {
            old[j] = Read(clip,path,"m_LocalRotation."+axes[j]).Evaluate(0);
            desired[j] = Read(idle,path,"m_LocalRotation."+axes[j]).Evaluate(0);
        }
        var correction = Quaternion.Inverse(desired) * old;
        foreach(Transform child in model.transform.Find(path))
        {
            string childPath = path + "/" + child.name;
            var pos = axes.Take(3).Select(c=>Read(clip,childPath,"m_LocalPosition."+c)).ToArray();
            var rot = axes.Select(c=>Read(clip,childPath,"m_LocalRotation."+c)).ToArray();
            var pc = Enumerable.Range(0,3).Select(_=>new AnimationCurve()).ToArray();
            var qc = Enumerable.Range(0,4).Select(_=>new AnimationCurve()).ToArray();
            int count = Mathf.CeilToInt(clip.length*120);
            for(int i=0;i<=count;i++)
            {
                float t=clip.length*i/count;
                var p=child.localPosition; var q=child.localRotation;
                for(int j=0;j<3;j++) if(pos[j]!=null) p[j]=pos[j].Evaluate(t);
                for(int j=0;j<4;j++) if(rot[j]!=null) q[j]=rot[j].Evaluate(t);
                p=correction*p; q=correction*q;
                for(int j=0;j<3;j++) pc[j].AddKey(t,p[j]);
                for(int j=0;j<4;j++) qc[j].AddKey(t,q[j]);
            }
            for(int j=0;j<3;j++) Write(clip,childPath,"m_LocalPosition."+axes[j],pc[j]);
            for(int j=0;j<4;j++) Write(clip,childPath,"m_LocalRotation."+axes[j],qc[j]);
        }
        for(int j=0;j<4;j++) Write(clip,path,"m_LocalRotation."+axes[j],AnimationCurve.Constant(0,clip.length,desired[j]));
        clip.EnsureQuaternionContinuity();
    }
}
