#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

internal sealed class AiresUmbrellaAnimationPostprocessor : AssetPostprocessor
{
    const string AnimationFolder = "Assets/Animation/Ch_Aires/Meleecombo/";

    public override uint GetVersion() => 1;

    void OnPostprocessAnimation(GameObject root, AnimationClip clip)
    {
        if (!assetPath.StartsWith(AnimationFolder, StringComparison.Ordinal))
            return;

        foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.name != "Umballa.001" || renderer.sharedMesh == null)
                continue;

            int shape = renderer.sharedMesh.GetBlendShapeIndex("Off");
            if (shape < 0)
                continue;

            var binding = EditorCurveBinding.FloatCurve(
                AnimationUtility.CalculateTransformPath(renderer.transform, root.transform),
                typeof(SkinnedMeshRenderer), "blendShape.Off");
            if (AnimationUtility.GetEditorCurve(clip, binding) != null)
                continue;

            // A trimmed take can omit a constant property before its first key.
            // The FBX preview inherits the source mesh's weight, but the game uses
            // a separate model. Carry that authored default into the clip itself.
            float weight = renderer.GetBlendShapeWeight(shape);
            AnimationUtility.SetEditorCurve(clip, binding,
                AnimationCurve.Constant(0f, clip.length, weight));
        }
    }
}
#endif
