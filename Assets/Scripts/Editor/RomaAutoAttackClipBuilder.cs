using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Rebases the test attack rig to Roma's locomotion axes without changing its world pose.</summary>
public static class RomaAutoAttackClipBuilder
{
    public const string SourcePath = "Assets/Animation/Ch_Roma_Anim/Test Auto Attack/Roma_AutoAttack_Test.fbx";
    public const string IdlePath = "Assets/Animation/Ch_Roma_Anim/Roma_Idle.Battle.fbx";
    public const string ModelPath = "Assets/Character/Roma/Roma.fbx";
    public const string OutputFolder = "Assets/Animation/Ch_Roma_Anim/Test Auto Attack";
    const string SkillFolder = "Assets/Data/Combat/MeleeSkills/RomaAutoAttack";
    static readonly string[] Axes = { "x", "y", "z", "w" };

    public static string OutputPath(int action) => OutputFolder + "/Roma_AutoAttack_Test Action_" + action + ".anim";

    [MenuItem("Tools/Animation/Rebuild Roma Auto Attack Clips")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Rebuild Roma clips in Edit Mode.");
        var source = AssetDatabase.LoadAllAssetsAtPath(SourcePath).OfType<AnimationClip>()
            .Where(c => c.name.Contains("Action_")).OrderBy(c => c.name).ToArray();
        var idle = AssetDatabase.LoadAllAssetsAtPath(IdlePath).OfType<AnimationClip>()
            .First(c => !c.name.StartsWith("__preview"));
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var skills = Enumerable.Range(1, 3).Select(i => AssetDatabase.LoadAssetAtPath<SkillDefinition>(
            SkillFolder + "/Roma_AutoAttack_Action" + i + ".asset")).ToArray();
        if (source.Length != 3 || skills.Any(s => s == null))
            throw new InvalidOperationException("Expected all three Roma Actions and execution Skills.");

        // Build everything before writing assets. Do not alter the FBX importer or shared profile.
        var corrected = new AnimationClip[3];
        try
        {
            for (int i = 0; i < 3; i++) corrected[i] = CreateCorrected(source[i], idle, model);
            for (int i = 0; i < 3; i++)
            {
                var target = AssetDatabase.LoadAssetAtPath<AnimationClip>(OutputPath(i + 1));
                if (target == null)
                {
                    target = corrected[i];
                    AssetDatabase.CreateAsset(target, OutputPath(i + 1));
                }
                else EditorUtility.CopySerialized(corrected[i], target);
                EditorUtility.SetDirty(target);
                AssetDatabase.SaveAssetIfDirty(target);
                skills[i].skillClip.Clip = target;
                EditorUtility.SetDirty(skills[i]);
                AssetDatabase.SaveAssetIfDirty(skills[i]);
            }
        }
        finally
        {
            foreach (var clip in corrected)
                if (clip != null && !EditorUtility.IsPersistent(clip)) UnityEngine.Object.DestroyImmediate(clip);
        }
    }

    public static AnimationClip CreateCorrected(AnimationClip source, AnimationClip idle, GameObject model)
    {
        var clip = UnityEngine.Object.Instantiate(source);
        clip.name = source.name;
        try
        {
            BakeImportedRotations(source, clip, model);
            Rebase(clip, idle, model.transform, "root");
            Rebase(clip, idle, model.transform, "root/c_traj");
            clip.EnsureQuaternionContinuity();
            return clip;
        }
        catch { UnityEngine.Object.DestroyImmediate(clip); throw; }
    }

    static AnimationCurve Read(AnimationClip clip, string path, string property) =>
        AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property));

    static void BakeImportedRotations(AnimationClip source, AnimationClip destination, GameObject model)
    {
        // FBX compressed quaternion playback is not identical to its editable Hermite curves.
        // Sample the imported pose before converting to .anim so limbs retain their actual motion.
        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var clone = UnityEngine.Object.Instantiate(model);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(clone, scene);
        try
        {
            var paths = AnimationUtility.GetCurveBindings(source).Where(b => b.type == typeof(Transform)
                && b.propertyName == "m_LocalRotation.x").Select(b => b.path)
                .Where(p => clone.transform.Find(p) != null).ToArray();
            var bones = paths.Select(p => clone.transform.Find(p)).ToArray();
            var curves = Enumerable.Range(0, paths.Length * 4).Select(_ => new AnimationCurve()).ToArray();
            var previous = new Quaternion[paths.Length];
            int count = Mathf.CeilToInt(source.length * 240f);
            for (int i = 0; i <= count; i++)
            {
                float time = source.length * i / count;
                source.SampleAnimation(clone, time);
                for (int bone = 0; bone < bones.Length; bone++)
                {
                    Quaternion q = bones[bone].localRotation;
                    if (i > 0 && Quaternion.Dot(previous[bone], q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    previous[bone] = q;
                    for (int axis = 0; axis < 4; axis++) curves[bone * 4 + axis].AddKey(time, q[axis]);
                }
            }
            var bindings = paths.SelectMany(p => Axes.Select(axis => EditorCurveBinding.FloatCurve(p, typeof(Transform), "m_LocalRotation." + axis))).ToArray();
            for (int bone = 0; bone < bones.Length; bone++) ReduceRotationKeys(curves, bone * 4);
            foreach (var curve in curves)
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
            AnimationUtility.SetEditorCurves(destination, bindings, curves);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(clone);
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void ReduceRotationKeys(AnimationCurve[] curves, int offset)
    {
        var keys = Enumerable.Range(0, 4).Select(axis => curves[offset + axis].keys).ToArray();
        // Keep every moving sample; collapse only constant channels as a quaternion group.
        if (keys.Any(channel => channel.Any(k => Mathf.Abs(k.value - channel[0].value) > .0000001f))) return;
        for (int axis = 0; axis < 4; axis++)
            curves[offset + axis] = AnimationCurve.Constant(keys[axis][0].time, keys[axis][keys[axis].Length - 1].time, keys[axis][0].value);
    }
    static Quaternion ConstantRotation(AnimationClip clip, string path)
    {
        var curves = Axes.Select(a => Read(clip, path, "m_LocalRotation." + a)).ToArray();
        if (curves.Any(c => c == null)) throw new InvalidOperationException("Missing rotation: " + path);
        var rotation = new Quaternion(curves[0].Evaluate(0), curves[1].Evaluate(0), curves[2].Evaluate(0), curves[3].Evaluate(0));
        for (int i = 0; i <= Mathf.CeilToInt(clip.length * 120); i++)
        {
            float t = Mathf.Min(clip.length, i / 120f);
            var q = new Quaternion(curves[0].Evaluate(t), curves[1].Evaluate(t), curves[2].Evaluate(t), curves[3].Evaluate(t));
            if (Quaternion.Angle(rotation, q) > .05f)
                throw new InvalidOperationException("Expected a constant rig basis: " + path);
        }
        return rotation;
    }

    static void Rebase(AnimationClip clip, AnimationClip idle, Transform model, string path)
    {
        Quaternion oldRotation = ConstantRotation(clip, path);
        Quaternion desired = ConstantRotation(idle, path);
        Quaternion compensation = Quaternion.Inverse(desired) * oldRotation;
        Transform parent = model.Find(path);
        if (parent == null) throw new InvalidOperationException("Missing rig node: " + path);
        foreach (Transform child in parent)
        {
            string childPath = path + "/" + child.name;
            var positions = Axes.Take(3).Select(a => Read(clip, childPath, "m_LocalPosition." + a)).ToArray();
            var rotations = Axes.Select(a => Read(clip, childPath, "m_LocalRotation." + a)).ToArray();
            // Constant basis changes are linear in both values and Hermite tangents.
            // Preserve the original keys rather than resampling the motion.
            var pc = TransformCurves(positions, new[] { child.localPosition.x, child.localPosition.y, child.localPosition.z },
                clip.length, v => { var p = compensation * new Vector3(v[0], v[1], v[2]); return new[] { p.x, p.y, p.z }; });
            var qc = TransformCurves(rotations, new[] { child.localRotation.x, child.localRotation.y, child.localRotation.z, child.localRotation.w },
                clip.length, v => { var q = compensation * new Quaternion(v[0], v[1], v[2], v[3]); return new[] { q.x, q.y, q.z, q.w }; });
            for (int j = 0; j < 3; j++) Write(clip, childPath, "m_LocalPosition." + Axes[j], pc[j]);
            for (int j = 0; j < 4; j++) Write(clip, childPath, "m_LocalRotation." + Axes[j], qc[j]);
        }
        for (int j = 0; j < 4; j++)
            Write(clip, path, "m_LocalRotation." + Axes[j], AnimationCurve.Constant(0, clip.length, desired[j]));
    }

    static void Write(AnimationClip clip, string path, string property, AnimationCurve curve)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);
    }

    static AnimationCurve[] TransformCurves(AnimationCurve[] source, float[] defaults, float duration, Func<float[], float[]> transform)
    {
        var times = source.FirstOrDefault(c => c != null)?.keys.Select(k => k.time).ToArray() ?? new[] { 0f, duration };
        var keys = source.Select(c => c?.keys).ToArray();
        foreach (var channel in keys.Where(k => k != null))
            if (channel.Length != times.Length || channel.Where((k, i) => Mathf.Abs(k.time - times[i]) > .000001f
                || k.weightedMode != WeightedMode.None).Any())
                throw new InvalidOperationException("Roma basis conversion requires synchronized, unweighted curve keys.");
        var output = source.Select(_ => new AnimationCurve()).ToArray();
        for (int i = 0; i < times.Length; i++)
        {
            var value = transform(keys.Select((k, j) => k == null ? defaults[j] : k[i].value).ToArray());
            var input = transform(keys.Select(k => k == null ? 0f : k[i].inTangent).ToArray());
            var exit = transform(keys.Select(k => k == null ? 0f : k[i].outTangent).ToArray());
            for (int j = 0; j < output.Length; j++)
                output[j].AddKey(new Keyframe(times[i], value[j], input[j], exit[j]));
        }
        for (int j = 0; j < output.Length; j++)
            if (source[j] != null) { output[j].preWrapMode = source[j].preWrapMode; output[j].postWrapMode = source[j].postWrapMode; }
        return output;
    }
}
