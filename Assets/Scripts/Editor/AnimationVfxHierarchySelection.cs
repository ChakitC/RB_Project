#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Read-only discovery; selection must never create components or choose an
// arbitrary actor inside a container with several authoring targets.
public static class AnimationVfxHierarchySelection
{
    public static SetAnimationVfxData Resolve(GameObject selected, out string reason)
    {
        reason = null;
        if (selected == null) { reason = "Select a character, bone or VFX slot in the Hierarchy."; return null; }
        var slot = selected.GetComponentInParent<SkillVfxAuthoringSlot>(true);
        if (slot != null && slot.HasAuthoringBinding)
        {
            if (slot.AuthoringOwner == null || slot.AuthoringOwner.TimelineSourceAsset != slot.AuthoringSource)
            { reason = "This VFX slot's recorded owner/source is unavailable. Its contents are kept."; return null; }
            return slot.AuthoringOwner;
        }
        var candidates = new HashSet<SetAnimationVfxData>(selected.GetComponentsInParent<SetAnimationVfxData>(true));
        foreach (var owner in Object.FindObjectsByType<SetAnimationVfxData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (owner.ContainsAuthoringTransform(selected.transform)) candidates.Add(owner);
        if (candidates.Count == 0)
        {
            foreach (var child in selected.GetComponentsInChildren<SetAnimationVfxData>(true)) candidates.Add(child);
            if (candidates.Count == 0)
            {
                var context = SkillHitboxCharacterSetup.ResolveCharacter(selected);
                if (context != null)
                    foreach (var child in context.GetComponentsInChildren<SetAnimationVfxData>(true)) candidates.Add(child);
            }
        }
        if (candidates.Count == 1) return candidates.Single();
        reason = candidates.Count > 1
            ? "Selection contains multiple authoring targets. Select one character or its VFX slot."
            : slot != null ? "This VFX slot has no recorded owner. Assign its intended owner before using it."
            : $"'{selected.name}' has no Animation VFX authoring component.";
        return null;
    }
}
#endif
