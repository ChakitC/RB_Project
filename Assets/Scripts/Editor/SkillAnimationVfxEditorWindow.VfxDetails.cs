#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [Serializable]
    sealed class VfxDetailsState
    {
        public SkillVfxAuthoringEntry entry;
        public bool expanded = true;
        public bool attachment, shake, playback, transform;
    }

    // Window-only presentation state: never serialize foldouts into skill/VFX data.
    [SerializeField] List<VfxDetailsState> vfxDetailsStates = new();
    [SerializeField] VfxDetailsState sharedVfxDetails;
    readonly Dictionary<string, Rect> vfxDetailsFoldoutRects = new();

    VfxDetailsState GetVfxDetailsState(SkillVfxAuthoringEntry entry)
    {
        // Inherit the current event's old preferences once, then keep one set for
        // the VFX lane. Switching events must not collapse the user's categories.
        if (sharedVfxDetails == null)
        {
            sharedVfxDetails = vfxDetailsStates.Find(item => item != null && item.entry == entry)
                ?? new VfxDetailsState();
            sharedVfxDetails.entry = null;
            vfxDetailsStates.Clear();
        }
        return sharedVfxDetails;
    }

    bool DrawVfxDetailsFoldout(SkillVfxAuthoringEntry entry, string key, string label, bool expanded)
    {
        bool value = EditorGUILayout.Foldout(expanded, label, true, EditorStyles.foldoutHeader);
        if (Event.current.type == EventType.Repaint)
            vfxDetailsFoldoutRects[entry.GetInstanceID() + ":" + key] = LastControlWindowRect();
        return value;
    }

    void DrawVfxEntry(SkillVfxAuthoringEntry entry)
    {
        if (entry == null) return;
        var state = GetVfxDetailsState(entry);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                state.expanded = DrawVfxDetailsFoldout(entry, "Effect", entry.name, state.expanded);
                if (GUILayout.Button(new GUIContent("Pivot", "Select this effect's placement pivot in the Scene."), GUILayout.Width(48)))
                    SelectVfxPlacement(entry);
                if (GUILayout.Button("Remove", GUILayout.Width(62))) { Undo.DestroyObjectImmediate(entry.gameObject); return; }
            }
            if (!state.expanded) return;
            using var so = new SerializedObject(entry);
            so.Update();
            EditorGUI.BeginChangeCheck();
            var prefab = (GameObject)EditorGUILayout.ObjectField("Prefab", entry.Prefab, typeof(GameObject), false);
            if (Event.current.type == EventType.Repaint) eventPrefabFieldRect = LastControlWindowRect();
            if (EditorGUI.EndChangeCheck())
            {
                var placement = entry.GetPlacementTransform();
                var pos = placement.position; var rot = placement.rotation; var scale = placement.localScale;
                var data = entry.CreateAnimationData(); data.prefab = prefab;
                Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
                Undo.RecordObject(entry, "Change VFX Prefab");
                entry.StopVisualPreview();
                if (placement != entry.transform) Undo.DestroyObjectImmediate(placement.gameObject);
                entry.Configure(data); entry.CreateAuthoredPrefabInstance("Change VFX Prefab");
                placement = entry.GetPlacementTransform(); Undo.RecordObject(placement, "Change VFX Prefab");
                placement.SetPositionAndRotation(pos, rot); placement.localScale = scale;
                Undo.CollapseUndoOperations(group); so.Update();
            }
            EditorGUILayout.PropertyField(so.FindProperty("action"));
            var action = (AnimationVfxAction)so.FindProperty("action").enumValueIndex;
            if (action != AnimationVfxAction.StopLoop)
            {
                state.attachment = DrawVfxDetailsFoldout(entry, "Attachment", "Attachment / Anchor", state.attachment);
                if (state.attachment)
                {
                    var requested = entry.CreateAnimationData();
                    EditorGUI.BeginChangeCheck();
                    requested.anchor = (AnimationVfxAnchor)EditorGUILayout.IntPopup(new GUIContent("Anchor Point"), (int)requested.anchor, anchorPointLabels, anchorPointValues);
                    var anchor = requested.anchor;
                    if ((int)anchor >= 0 && (int)anchor < anchorPointLabels.Length)
                        GUILayout.Label(anchorPointLabels[(int)anchor].tooltip, EditorStyles.wordWrappedMiniLabel);
                    if (anchor == AnimationVfxAnchor.GenericBone)
                        using (new EditorGUI.DisabledScope(true))
                            EditorGUILayout.TextField("Path from Animator", requested.customAnchorPath);
                    if (anchor == AnimationVfxAnchor.CustomChildPath)
                        requested.customAnchorPath = EditorGUILayout.DelayedTextField("Path from Character", requested.customAnchorPath);
                    if (anchor == AnimationVfxAnchor.HumanoidBone) requested.humanoidBone = (HumanBodyBones)EditorGUILayout.EnumPopup("Bone", requested.humanoidBone);
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (anchor == AnimationVfxAnchor.GenericBone && string.IsNullOrEmpty(requested.customAnchorPath))
                            requested.customAnchorPath = AnimationGenericRootMotionPreview.FindBonePath(authoringTarget.PreviewAnimator, GetClip(GetSource()));
                        so.ApplyModifiedProperties(); ChangeVfxAnchorAtEvent(entry, requested); GUIUtility.ExitGUI();
                    }
                    var cue = requested;
                    GetAnchorPreviewInfo(authoringTarget, cue, out var resolved, out var fallback);
                    GUILayout.Label("Resolved To (Preview)", EditorStyles.miniBoldLabel);
                    string path = AnchorHierarchyPath(resolved);
                    GUILayout.Label(new GUIContent(path, path), EditorStyles.wordWrappedMiniLabel);
                    if (!string.IsNullOrEmpty(fallback)) EditorGUILayout.HelpBox(fallback, MessageType.Warning);
                    DrawVfxAnchorActions(entry);
                    var follow = so.FindProperty("parentToAnchor");
                    follow.boolValue = EditorGUILayout.Popup(new GUIContent("After Spawn"), follow.boolValue ? 1 : 0, afterSpawnLabels) == 1;
                }
                bool shakeEnabled = CameraShakeAuthoringGUI.IsEnabled(so.FindProperty("cameraShakeStrength"), so.FindProperty("cameraShakeDisabled"));
                state.shake = DrawVfxDetailsFoldout(entry, "CameraShake", "Camera Shake (" + (shakeEnabled ? "On" : "Off") + ")", state.shake);
                if (state.shake)
                {
                    var shakeToggle = CameraShakeAuthoringGUI.DrawLayout(so.FindProperty("cameraShakeStrength"),
                        so.FindProperty("cameraShakeDuration"), so.FindProperty("cameraShakeDisabled"),
                        so.FindProperty("cameraShakeFrequency"), so.FindProperty("cameraShakeStrengthMode"), so.FindProperty("cameraShakeStrengthCurve"), previewTarget: authoringTarget);
                    if (Event.current.type == EventType.Repaint)
                        cameraShakeVfxToggleRects[entry.GetInstanceID()] = new Rect(GUIUtility.GUIToScreenPoint(shakeToggle.position) - windowGuiOrigin, shakeToggle.size);
                }
            }
            state.playback = DrawVfxDetailsFoldout(entry, "Playback", "Playback / Lifetime", state.playback);
            if (state.playback)
            {
                if (action != AnimationVfxAction.StopLoop) EditorGUILayout.PropertyField(so.FindProperty("animClip"));
                if (action != AnimationVfxAction.OneShot) EditorGUILayout.PropertyField(so.FindProperty("loopKey"));
                if (action == AnimationVfxAction.OneShot)
                {
                    EditorGUILayout.PropertyField(so.FindProperty("lifetimeMode"));
                    if ((VfxLifetimeMode)so.FindProperty("lifetimeMode").enumValueIndex == VfxLifetimeMode.Explicit) EditorGUILayout.PropertyField(so.FindProperty("explicitLifetime"));
                    else EditorGUILayout.PropertyField(so.FindProperty("extraLife"));
                }
                else if (action == AnimationVfxAction.StartLoop) EditorGUILayout.PropertyField(so.FindProperty("sessionEndMode"));
                else { EditorGUILayout.PropertyField(so.FindProperty("allowParticlesToFinish")); EditorGUILayout.PropertyField(so.FindProperty("extraLife")); }
            }
            bool changed = so.ApplyModifiedProperties();
            if (action != AnimationVfxAction.StopLoop)
                state.transform = DrawVfxDetailsFoldout(entry, "Transform", "Transform", state.transform);
            if (action != AnimationVfxAction.StopLoop && state.transform)
            {
                var placement = entry.GetPlacementTransform();
                using var transform = new SerializedObject(placement);
                EditorGUILayout.PropertyField(transform.FindProperty("m_LocalPosition"), new GUIContent("Local Position"));
                EditorGUI.BeginChangeCheck(); var euler = EditorGUILayout.Vector3Field("Local Rotation", placement.localEulerAngles);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(placement, "Rotate VFX"); placement.localEulerAngles = euler; changed = true; }
                EditorGUILayout.PropertyField(transform.FindProperty("m_LocalScale"), new GUIContent("Local Scale"));
                changed |= transform.ApplyModifiedProperties();
            }
            if (changed) RefreshVfxPreviewAtPlayhead();
        }
    }
}
#endif
