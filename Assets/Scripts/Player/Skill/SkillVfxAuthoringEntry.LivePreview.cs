#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillVfxAuthoringEntry
{
    bool previewPlacementDirty, previewContentDirty;
    readonly Dictionary<int, Hash128> previewSourceState = new();

    // Serialized fingerprints are captured only on clone creation or edit notifications,
    // never in the playback/idle loop. They also suppress delayed duplicate Undo events.
    void CachePreviewSourceState(GameObject source)
    {
        previewSourceState.Clear();
        foreach (var component in source.GetComponentsInChildren<Component>(true))
        {
            if (component == null) continue;
            CachePreviewObject(component);
            CachePreviewObject(component.gameObject);
            if (component is Renderer renderer)
                foreach (var material in renderer.sharedMaterials)
                    if (material != null) CachePreviewObject(material);
        }
        CachePreviewObject(this);
        if (animClip != null) CachePreviewObject(animClip);
    }

    void CachePreviewObject(Object target)
    {
        previewSourceState[target.GetInstanceID()] = Hash128.Compute(EditorJsonUtility.ToJson(target));
    }

    // Called by the Timeline's existing editor scheduler; no additional update subscription.
    public bool InvalidateLivePreview(Object target, int instanceId, bool structureChanged)
    {
        if (visualPreviewRoot == null || target == visualPreviewRoot ||
            (target is Component previewComponent && previewComponent.transform.IsChildOf(visualPreviewRoot.transform)))
            return false;

        var placement = GetPlacementTransform();
        Transform changed = target is Component component ? component.transform : (target as GameObject)?.transform;
        bool authored = changed != null && (changed == transform || changed.IsChildOf(transform));
        bool placementParent = target is Transform parent && placement.IsChildOf(parent) &&
            parent.GetComponent<SkillVfxAuthoringSlot>() != null;
        bool known = previewSourceState.TryGetValue(instanceId, out var previous);
        if (!authored && !placementParent && !known) return false;

        if (!structureChanged && target != null)
        {
            var current = Hash128.Compute(EditorJsonUtility.ToJson(target));
            if (known && current == previous) return false;
            previewSourceState[instanceId] = current;
        }

        bool placementOnly = !structureChanged && target is Transform &&
            (changed == placement || changed == transform || placementParent);
        previewPlacementDirty = true;
        previewContentDirty |= !placementOnly;
        return true;
    }
}
#endif
