#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineDraftSession
{
    // Keep draft identities alive across Undo/Redo. Populate this before recording
    // the session; Undo removes ownership, not the objects referenced by Redo.
    [SerializeField] List<ScriptableObject> pendingObjects = new();
    internal bool TryCreateFirstHitbox(SkillHitboxAuthoringSession hitbox, IAnimationVfxTimelineSource source,
        float time, out string error)
    {
        error = null;
        var skill = hitbox != null ? hitbox.skill : null;
        var workingSkill = Working(skill);
        if (EditorApplication.isPlayingOrWillChangePlaymode || skill == null || source?.SourceAsset != skill ||
            workingSkill == null || workingSkill.skillClip?.Clip == null || workingSkill.skillClip.Clip.length <= 0 ||
            hitbox.payloads.Count != 0 || !float.IsFinite(time))
        { error = "Choose a saved Skill / Step with an animation in Edit Mode before creating its first Hitbox."; return false; }
        var issues = Validate();
        if (skill.payload != null && AssetDatabase.GetAssetPath(skill.payload) != AssetDatabase.GetAssetPath(skill))
            issues.Add("The existing payload must be embedded in this skill before adding a Hitbox.");
        if (issues.Count > 0) { error = string.Join("\n", issues); return false; }

        // Build and validate the entire addition before changing either live draft.
        var payload = CreateInstance<PrefabHitboxSkillPayloadDef>();
        payload.name = "Hitbox Execution"; payload.hideFlags = HideFlags.HideAndDontSave;
        var probe = SkillHitboxAuthoringSession.Create(skill);
        CompositeSkillPayloadDef composite = null;
        SkillPayloadDef oldCopy = null;
        bool accepted = false;
        try
        {
            var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = "Group01", Anchor = SkillHitboxLayoutData.AnchorSpace.CasterRoot };
            group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { LocalPosition = new Vector3(0, 1, 1) });
            var draft = new SkillHitboxAuthoringSession.PayloadDraft { source = payload, isNew = true };
            draft.hitboxLayout.ReplaceGroups(new List<SkillHitboxLayoutData.HitBoxGroupData> { group }); probe.payloads.Add(draft);
            var events = source.Transition.SerializedEvents;
            for (int i = 0; i < (events?.NormalizedTimes?.Length ?? 1) - 1; i++)
                if (Enum.TryParse<CombatTimelineEventName>(NameAt(events, i), true, out var name) && probe.Owns(name))
                    probe.markers.Add(new SkillHitboxAuthoringSession.Marker { id = IdAt(source, i), name = name, time = events.NormalizedTimes[i] });
            float start = Mathf.Clamp(time, 0, .998f), end = Mathf.Min(1, start + .1f);
            if (!probe.CanAddWindow(draft, start, end, out error)) return false;
            probe.AddWindow(draft, start, end);
            foreach (var step in draft.steps) JsonUtility.FromJsonOverwrite("{\"groupKeys\":[\"Group01\"]}", step);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(draft), payload);
            if (skill.payload != null)
            {
                composite = skill.payload is CompositeSkillPayloadDef savedComposite ? Instantiate(Working(savedComposite)) : CreateInstance<CompositeSkillPayloadDef>();
                composite.name = skill.payload is CompositeSkillPayloadDef ? skill.payload.name : "Composite Execution";
                composite.hideFlags = HideFlags.HideAndDontSave;
                if (skill.payload is not CompositeSkillPayloadDef)
                {
                    oldCopy = Instantiate(Working(skill.payload) ?? skill.payload); oldCopy.hideFlags = HideFlags.HideAndDontSave;
                    NodeAbilityAuthoringService.CopyRootOwnedExecutionFields(oldCopy, composite);
                    NodeAbilityAuthoringService.ResetChildExecutionFieldsToCompositeDefaults(oldCopy);
                    var oldStep = new PayloadStep(); oldStep.SetPayload(oldCopy); composite.AddStep(oldStep);
                }
                var newStep = new PayloadStep(); newStep.SetPayload(payload); composite.AddStep(newStep);
                composite.CollectValidationIssues(issues);
            }
            else payload.CollectValidationIssues(issues);
            if (issues.Count > 0) { error = "Cannot add this Hitbox:\n" + string.Join("\n", issues); return false; }

            // Existing payloads also need a working copy when conversion moves root-owned settings.
            AddOwner(skill.payload);
            foreach (var owner in owners) Remap(owner.working, false);
            var payloadOwner = PreparePendingPayload(payload, skill);
            var compositeOwner = composite != null && skill.payload is not CompositeSkillPayloadDef ? PreparePendingPayload(composite, skill) : null;
            Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
            Record(source, "Create First Hitbox"); hitbox.Record("Create First Hitbox");
            owners.Add(payloadOwner);
            if (skill.payload is CompositeSkillPayloadDef existingComposite)
            {
                var step = new PayloadStep(); step.SetPayload(Working(payload)); Working(existingComposite).AddStep(step);
            }
            else if (composite != null)
            {
                // The candidate's old child was only a validation copy.
                composite.SetStepPayload(0, Working(skill.payload));
                NodeAbilityAuthoringService.ResetChildExecutionFieldsToCompositeDefaults(Working(skill.payload));
                owners.Add(compositeOwner);
                EditorUtility.CopySerialized(composite, compositeOwner.working);
                workingSkill.payload = Working(composite);
            }
            else workingSkill.payload = Working(payload);
            foreach (var owner in owners) Remap(owner.working, false);
            hitbox.payloads.Add(draft); hitbox.markers = probe.markers.ToList();
            MergeHitbox(hitbox, source);
            Undo.CollapseUndoOperations(undo);
            accepted = true; return true;
        }
        finally
        {
            Undo.ClearUndo(probe); DestroyImmediate(probe);
            if (oldCopy != null) DestroyImmediate(oldCopy);
            if (!accepted) DestroyImmediate(payload);
            if (composite != null && (!accepted || skill.payload is CompositeSkillPayloadDef)) DestroyImmediate(composite);
        }
    }

    Owner PreparePendingPayload(SkillPayloadDef payload, SkillDefinition skill)
    {
        var copy = Instantiate(payload); copy.name = payload.name; copy.hideFlags = HideFlags.HideAndDontSave;
        pendingObjects.Add(payload); pendingObjects.Add(copy);
        return new Owner { original = payload, working = copy, embedOnSave = skill, baseline = EditorJsonUtility.ToJson(payload) };
    }

    internal void RevertPendingHitbox(SkillHitboxAuthoringSession hitbox, IAnimationVfxTimelineSource source)
    {
        if (hitbox == null || !hitbox.payloads.Any(p => p.isNew)) return;
        // Remove the newly owned events while their names are still known. Restore
        // pre-existing markers from the saved clip without touching VFX/other lanes.
        hitbox.markers.Clear();
        var saved = hitbox.skill.skillClip.SerializedEvents;
        for (int i = 0; i < (saved?.NormalizedTimes?.Length ?? 1) - 1; i++)
            if (Enum.TryParse<CombatTimelineEventName>(NameAt(saved, i), true, out var name) && hitbox.Owns(name))
                hitbox.markers.Add(new SkillHitboxAuthoringSession.Marker { id = Guid.NewGuid().ToString("N"), name = name, time = saved.NormalizedTimes[i], originalIndex = i });
        MergeHitbox(hitbox, source);
        var originalRoot = hitbox.skill.payload;
        if (Working(originalRoot) is { } workingRoot)
        {
            Undo.ClearUndo(workingRoot);
            if (originalRoot is CompositeSkillPayloadDef)
                EditorUtility.CopySerialized(originalRoot, workingRoot);
            else
                NodeAbilityAuthoringService.CopyRootOwnedExecutionFields(originalRoot, workingRoot);
            workingRoot.hideFlags = HideFlags.HideAndDontSave;
        }
        Working(hitbox.skill).payload = Working(originalRoot) ?? originalRoot;
        foreach (var owner in owners.Where(o => o.embedOnSave == hitbox.skill).ToArray())
        {
            owners.Remove(owner);
            Undo.ClearUndo(owner.working); Undo.ClearUndo(owner.original);
            DestroyImmediate(owner.working); DestroyImmediate(owner.original);
        }
        Undo.ClearUndo(this);
        foreach (var owner in owners) { owner.cachedInput = null; Remap(owner.working, false); }
    }
}
#endif
