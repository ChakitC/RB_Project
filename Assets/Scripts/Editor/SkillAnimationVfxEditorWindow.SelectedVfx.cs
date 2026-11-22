#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    void DrawSelectedVfx(IAnimationVfxTimelineSource source, SkillVfxAuthoringEntry[] entries)
    {
        var spawn = entries.Where(e => e.RequiresPrefab).ToArray();
        if (spawn.Length > 0)
        {
            SelectionField(spawn, e => e.Prefab,
                v => (GameObject)EditorGUILayout.ObjectField($"Prefab ({spawn.Length})", v, typeof(GameObject), false),
                value => EditSelection("Change VFX Prefab", () =>
                {
                    foreach (var entry in spawn) ReplaceEffectPrefab(entry, value);
                }));
            DrawSelectedAnchors(source, spawn);
            DrawVfxProperty(spawn, "parentToAnchor", "Follow Anchor After Spawn");
            selectedTransformExpanded = EditorGUILayout.Foldout(selectedTransformExpanded, $"Transform ({spawn.Length})", true);
            if (selectedTransformExpanded) DrawPlacementFields(spawn);
        }
        DrawVfxProperty(entries, "action", "Action");
        selectedPlaybackExpanded = EditorGUILayout.Foldout(selectedPlaybackExpanded, "Playback / Lifetime", true);
        if (selectedPlaybackExpanded) DrawPlaybackFields(entries);
    }

    static void ReplaceEffectPrefab(SkillVfxAuthoringEntry entry, GameObject prefab)
    {
        if (entry.Prefab == prefab) return;
        var placement = entry.GetPlacementTransform();
        var position = placement.position;
        var rotation = placement.rotation;
        var scale = placement.localScale;
        var cue = entry.CreateAnimationData();
        cue.prefab = prefab;
        Undo.RecordObject(entry, "Change VFX Prefab");
        entry.StopVisualPreview();
        if (placement != entry.transform) Undo.DestroyObjectImmediate(placement.gameObject);
        entry.Configure(cue);
        entry.CreateAuthoredPrefabInstance("Change VFX Prefab");
        placement = entry.GetPlacementTransform();
        Undo.RecordObject(placement, "Place VFX Prefab");
        placement.SetPositionAndRotation(position, rotation);
        placement.localScale = scale;
    }

    void DrawVfxProperty(SkillVfxAuthoringEntry[] entries, string path, string label)
    {
        if (entries.Length == 0) return;
        using var so = new SerializedObject(entries);
        EditorGUILayout.PropertyField(so.FindProperty(path), new GUIContent($"{label} ({entries.Length})"));
        if (so.ApplyModifiedProperties()) { InvalidateAuthoringStatus(); RefreshVfxPreviewAtPlayhead(); }
    }

    void DrawPlaybackFields(SkillVfxAuthoringEntry[] entries)
    {
        var one = entries.Where(e => e.AnimationAction == AnimationVfxAction.OneShot).ToArray();
        DrawVfxProperty(entries.Where(e => e.RequiresPrefab).ToArray(), "animClip", "Animation Clip");
        DrawVfxProperty(entries.Where(e => e.AnimationAction != AnimationVfxAction.OneShot).ToArray(), "loopKey", "Loop Key");
        DrawVfxProperty(one, "lifetimeMode", "Lifetime Mode");
        bool Explicit(SkillVfxAuthoringEntry e) => e.AnimationAction == AnimationVfxAction.OneShot &&
            e.CreateAnimationData().lifetimeMode == VfxLifetimeMode.Explicit;
        DrawVfxProperty(one.Where(Explicit).ToArray(), "explicitLifetime", "Explicit Lifetime");
        DrawVfxProperty(entries.Where(e => e.AnimationAction == AnimationVfxAction.StartLoop).ToArray(), "sessionEndMode", "Session End Mode");
        DrawVfxProperty(entries.Where(e => !e.RequiresPrefab).ToArray(), "allowParticlesToFinish", "Allow Particles To Finish");
        DrawVfxProperty(entries.Where(e => e.AnimationAction != AnimationVfxAction.StartLoop && !Explicit(e)).ToArray(), "extraLife", "Extra Life");
    }

    void DrawPlacementFields(SkillVfxAuthoringEntry[] entries)
    {
        var transforms = entries.Select(e => e.GetPlacementTransform()).ToArray();
        void Vector(string label, Func<Transform, Vector3> get, Action<Transform, Vector3> set)
        {
            EditorGUILayout.LabelField(label);
            using var row = new EditorGUILayout.HorizontalScope();
            for (int axis = 0; axis < 3; axis++)
            {
                int component = axis;
                GUILayout.Label("XYZ"[axis].ToString(), GUILayout.Width(12));
                SelectionField(transforms, t => get(t)[component], v => EditorGUILayout.DelayedFloatField(v),
                    next => SetPlacementAxis(transforms, component, next, label, get, set));
            }
        }
        Vector("Local Position", t => t.localPosition, (t, v) => t.localPosition = v);
        Vector("Local Rotation", t => t.localEulerAngles, (t, v) => t.localEulerAngles = v);
        Vector("Local Scale", t => t.localScale, (t, v) => t.localScale = v);
    }

    internal void SetPlacementAxis(Transform[] transforms, int axis, float next, string label,
        Func<Transform, Vector3> get, Action<Transform, Vector3> set)
    {
        if (!float.IsFinite(next)) return;
        EditSelection(label, () =>
        {
            Undo.RecordObjects(transforms, label);
            foreach (var t in transforms)
            {
                var value = get(t);
                value[axis] = next;
                set(t, value);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        });
    }

    void DrawSelectedAnchors(IAnimationVfxTimelineSource source, SkillVfxAuthoringEntry[] entries)
    {
        void Change(Action<AnimationVfxCue> change) => ChangeSelectedAnchors(source, entries, change);
        SelectionField(entries, e => e.AnimationAnchor, v => (AnimationVfxAnchor)EditorGUILayout.IntPopup(
            new GUIContent($"Anchor Point ({entries.Length})"), (int)v, anchorPointLabels, anchorPointValues), next =>
        {
            if (next == AnimationVfxAnchor.GenericBone || next == AnimationVfxAnchor.CustomChildPath)
                OpenSelectedBonePicker(source, entries, next);
            else Change(c => c.anchor = next);
        });
        var custom = entries.Where(e => e.AnimationAnchor == AnimationVfxAnchor.CustomChildPath).ToArray();
        SelectionField(custom, e => e.CustomAnchorPath, v => EditorGUILayout.DelayedTextField($"Child Path ({custom.Length})", v ?? ""),
            next => ChangeSelectedAnchors(source, custom, c => c.customAnchorPath = next));
        var humanoid = entries.Where(e => e.AnimationAnchor == AnimationVfxAnchor.HumanoidBone).ToArray();
        SelectionField(humanoid, e => e.HumanoidBone, v => (HumanBodyBones)EditorGUILayout.EnumPopup($"Bone ({humanoid.Length})", v),
            next => ChangeSelectedAnchors(source, humanoid, c => c.humanoidBone = next));
        if (GUILayout.Button($"Choose Bone / Socket ({entries.Length})…")) OpenSelectedBonePicker(source, entries);
    }

    void OpenSelectedBonePicker(IAnimationVfxTimelineSource source, SkillVfxAuthoringEntry[] entries,
        AnimationVfxAnchor anchor = AnimationVfxAnchor.GenericBone)
    {
        var owner = authoringTarget;
        var draft = timelineDraft;
        string entryId = source.EntryId;
        string activeId = selectedEventId;
        var markerIds = selectedMarkerIds.ToArray();
        bool Valid() => this != null && owner && owner == authoringTarget && draft == timelineDraft &&
            SelectedSource()?.EntryId == entryId && selectedEventId == activeId && selectedMarkerIds.SequenceEqual(markerIds) &&
            entries.All(e => e && e.GetComponentInParent<SkillVfxAuthoringSlot>(true) is { } slot &&
                slot.AuthoringOwner == owner && slot.AuthoringEntry == entryId);
        SkillHitboxBonePickerWindow.OpenForVfx(owner, entries[0].CustomAnchorPath, Valid, path =>
            Valid() && ChangeSelectedAnchors(draft.Source(entryId), entries, c =>
            {
                c.anchor = anchor;
                c.customAnchorPath = anchor == AnimationVfxAnchor.GenericBone ? path :
                    AnimationUtility.CalculateTransformPath(owner.PreviewAnimator.transform.Find(path), owner.CharacterRoot);
            }));
    }
}
#endif
