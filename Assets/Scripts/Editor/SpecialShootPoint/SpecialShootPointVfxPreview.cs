using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Owns only preview-scene objects. Binding the actual prefab supplies its presentation scale,
// material property block and all authored child renderers without touching the model prefab.
internal sealed class SpecialShootPointVfxPreview : IDisposable
{
    readonly Scene scene;
    readonly List<(Transform source, Transform copy)> bones = new();
    readonly SpecialShootPointAnchor binding = new();
    readonly SpecialShootPointTargetVisual visual;
    readonly Billboard[] billboards;
    readonly ParticleSystem[] particles;
    internal SpecialShootPointInstance Instance { get; }
    internal SpecialShootPointInstance Source { get; }
    internal Transform Bone { get; }

    internal SpecialShootPointVfxPreview(Scene scene, SpecialShootPointProfileSO profile, SpecialShootPointAnchor point)
    {
        Source = profile.runtimePointPrefab;
        Bone = point.anchor;
        this.scene = scene;
        try
        {
            // Copy the local transforms up to the root so rotated, nonuniform scales shear
            // the marker exactly as they do when the pool attaches it to the animated bone.
            binding.anchor = CopyBone(Bone);
            binding.anchor.gameObject.SetActive(false);
            Instance = Object.Instantiate(Source, binding.anchor, false);
            foreach (var collider in Instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            visual = Instance.GetComponentInChildren<SpecialShootPointTargetVisual>(true);
            billboards = Instance.GetComponentsInChildren<Billboard>(true);
            particles = Instance.GetComponentsInChildren<ParticleSystem>(true);
            binding.vfxScale = point.vfxScale;
            binding.localPosition = point.localPosition;
            binding.localEulerAngles = point.localEulerAngles;
            Instance.Bind(null, profile, binding, 1f);
            binding.anchor.gameObject.SetActive(true);
            if (visual != null && visual.enabled) visual.RestartEditorPreview();
            RenderPipelineManager.beginCameraRendering += FaceCamera;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    Transform CopyBone(Transform source)
    {
        Transform parent = source.parent != null ? CopyBone(source.parent) : null;
        var go = new GameObject(source.name) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(go, scene);
        var copy = go.transform;
        copy.SetParent(parent, false);
        CopyPose(source, copy);
        bones.Add((source, copy));
        return copy;
    }

    static void CopyPose(Transform source, Transform copy)
    {
        copy.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
        copy.localScale = source.localScale;
    }

    internal void Advance(SpecialShootPointProfileSO profile, SpecialShootPointAnchor point, float seconds)
    {
        foreach (var pair in bones) CopyPose(pair.source, pair.copy);
        binding.localPosition = point.localPosition;
        binding.localEulerAngles = point.localEulerAngles;
        if (binding.vfxScale != point.vfxScale)
        {
            binding.vfxScale = point.vfxScale;
            Instance.Bind(null, profile, binding, 1f);
        }
        Instance.transform.SetLocalPositionAndRotation(point.localPosition, point.LocalRotation);
        if (visual != null && visual.isActiveAndEnabled) visual.AdvanceEditorPreview(seconds);
        foreach (var system in particles)
            if (system.gameObject.activeInHierarchy) system.Simulate(seconds, false, false, false);
    }

    void FaceCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera.cameraType != CameraType.SceneView) return;
        foreach (var billboard in billboards)
            if (billboard.isActiveAndEnabled) billboard.transform.rotation = camera.transform.rotation;
    }

    public void Dispose()
    {
        RenderPipelineManager.beginCameraRendering -= FaceCamera;
        // The first copy is the root of this marker's private bone hierarchy.
        if (bones.Count > 0 && bones[0].copy != null) Object.DestroyImmediate(bones[0].copy.gameObject);
        bones.Clear();
    }
}
