#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    bool liveVfxRefreshPending, samplingLiveVfx;
    readonly List<SkillVfxAuthoringEntry> liveVfxEntries = new();
    readonly List<SkillVfxAuthoringEntry> liveVfxRootEntries = new();
    readonly HashSet<long> liveVfxNotifiedObjects = new();
    bool liveVfxEntriesCollected;

    void CollectLiveVfxEntries()
    {
        if (liveVfxEntriesCollected) return;
        liveVfxEntriesCollected = true;
        liveVfxEntries.Clear();
        foreach (var source in DraftSources())
        {
            var root = authoringTarget.GetTimelineVfxAuthoringRoot(source.EntryId);
            if (root == null) continue;
            root.GetComponentsInChildren(true, liveVfxRootEntries);
            foreach (var entry in liveVfxRootEntries)
                if (!liveVfxEntries.Contains(entry)) liveVfxEntries.Add(entry);
        }
    }

    void QueueLiveVfxChange(Object target, int instanceId, bool structureChanged = false)
    {
        if (authoringTarget == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var go = target is Component component ? component.gameObject : target as GameObject;
        // Ignore disposable playback clones, animated bones and unrelated scene objects.
        if (go != null && ((go.hideFlags & HideFlags.DontSaveInEditor) != 0 ||
            go.GetComponentInParent<SkillVfxAuthoringSlot>(true)?.AuthoringOwner != authoringTarget)) return;
        if (!liveVfxNotifiedObjects.Add(((long)instanceId << 1) | (structureChanged ? 1L : 0L))) return;
        CollectLiveVfxEntries();
        bool changed = false;
        foreach (var entry in liveVfxEntries)
            if (entry != null) changed |= entry.InvalidateLivePreview(target, instanceId, structureChanged);
        if (!changed) return;
        InvalidateAuthoringStatus();
        if (CanRefreshVfxPlacementPreview)
        {
            RequestScrubSample(_playheadInCutscene, true);
        }
    }

    void OnLiveVfxObjectsChanged(ref ObjectChangeEventStream stream)
    {
        liveVfxEntriesCollected = false;
        liveVfxNotifiedObjects.Clear();
        for (int i = 0; i < stream.length; i++)
        {
            int id;
            bool structure = false;
            switch (stream.GetEventType(i))
            {
                case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                    stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var properties);
                    id = properties.instanceId;
                    break;
                case ObjectChangeKind.ChangeAssetObjectProperties:
                    stream.GetChangeAssetObjectPropertiesEvent(i, out var asset);
                    id = asset.instanceId;
                    if (timelineDraft != null && EditorUtility.InstanceIDToObject(id) is ProjectileSkillPayloadDef shot &&
                        timelineDraft.Working(shot) != null)
                    {
                        InvalidateAuthoringStatus();
                        if (!isPlaying && projectilePreviewSampled && AnimationMode.InAnimationMode())
                            RequestScrubSample(_playheadInCutscene, true);
                        Repaint();
                    }
                    break;
                case ObjectChangeKind.ChangeGameObjectStructure:
                    stream.GetChangeGameObjectStructureEvent(i, out var components);
                    id = components.instanceId; structure = true;
                    break;
                case ObjectChangeKind.ChangeGameObjectStructureHierarchy:
                    stream.GetChangeGameObjectStructureHierarchyEvent(i, out var hierarchy);
                    id = hierarchy.instanceId; structure = true;
                    break;
                case ObjectChangeKind.ChangeGameObjectParent:
                    stream.GetChangeGameObjectParentEvent(i, out var parent);
                    id = parent.instanceId; structure = true;
                    break;
                case ObjectChangeKind.DestroyGameObjectHierarchy:
                    stream.GetDestroyGameObjectHierarchyEvent(i, out var destroyed);
                    id = destroyed.instanceId; structure = true;
                    break;
                default: continue;
            }
            QueueLiveVfxChange(EditorUtility.InstanceIDToObject(id), id, structure);
        }
    }
}
#endif
