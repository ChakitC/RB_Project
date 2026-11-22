#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] bool hitboxMode;
    [SerializeField] SkillHitboxAuthoringSession hitboxSession;
    [SerializeField] ScriptableObject hitboxSourceAsset;
    [SerializeField] string hitboxSourceEntry;
    readonly SkillHitboxTimelineAdapter hitboxPanel = new();
    List<string> hitboxIssues = new();
    Vector2 hitboxTimelineScroll;
    Vector2 hitboxValidationScroll;
    bool hitboxShowValidation;
    float hitboxHeaderBottom = 90f;
    Animator hitboxPreviewAnimator;
    [MenuItem("Tools/RB/Animation VFX/Edit Hitboxes")]
    public static void OpenHitboxAuthoring() => OpenCharacterHitboxes(Selection.activeGameObject);

    void InitializeHitboxAuthoring()
    {
        hitboxWorkspace ??= new SkillHitboxWorkspaceState();
        hitboxPanel.Workspace = hitboxWorkspace;
        hitboxPanel.PreviewHitLag = PreviewSelectedHitLag;
        hitboxPanel.RuntimeCharacter = () => runtimeBoneCharacter;
        hitboxPanel.RuntimeCharacterSelected = actor => { runtimeBoneCharacter = actor; Repaint(); };
        if (focusedHitboxEditor == null) focusedHitboxEditor = this;
        if (hitboxSession != null) hitboxPanel.RestoreWorkspace(hitboxSession);
        hitboxValidationDirty = true;
        SceneView.beforeSceneGui -= HandleHitboxSceneToolKey;
        SceneView.beforeSceneGui += HandleHitboxSceneToolKey;
        SceneView.duringSceneGui -= DrawHitboxScene;
        SceneView.duringSceneGui += DrawHitboxScene;
        Undo.undoRedoPerformed -= HitboxUndoChanged;
        Undo.undoRedoPerformed += HitboxUndoChanged;
        EditorApplication.projectChanged -= InvalidateHitboxChoices;
        EditorApplication.projectChanged += InvalidateHitboxChoices;
        hitboxChoicesDirty = true;
        hitboxPanel.Repaint = () =>
        {
            hitboxValidationDirty = true;
            UpdateAuthoringDirtyState(); Repaint();
        };
        saveChangesMessage = "Save all pending Timeline changes for this skill or entry?";
    }

    void StopHitboxAuthoring()
    {
        hitboxPanel.EndTimelineDrag();
        SceneView.beforeSceneGui -= HandleHitboxSceneToolKey;
        SceneView.duringSceneGui -= DrawHitboxScene;
        Undo.undoRedoPerformed -= HitboxUndoChanged;
        EditorApplication.projectChanged -= InvalidateHitboxChoices;
        hitboxPreviewAnimator = null;
        // Selection IDs also belong to clean sessions. Keep them across recompile;
        // changing source or closing the window remains the disposal boundary.
        if (hitboxSession != null) hitboxPanel.CaptureWorkspace(hitboxSession);
    }

    void OnDestroy() { CloseCharacterPreview(); ReleaseHitboxSession(); ReleaseParrySession(); ReleaseTimelineDraft(); }

    void ReleaseHitboxSession()
    {
        hitboxPanel.EndTimelineDrag();
        if (hitboxSession != null) DestroyImmediate(hitboxSession);
        hitboxSession = null; hitboxSourceAsset = null; hitboxSourceEntry = null;
        hitboxIssues.Clear(); hitboxWorkspace.hitId = hitboxWorkspace.groupKey = null;
        hitboxValidationDirty = true; UpdateAuthoringDirtyState();
    }

    bool HitboxSourceChanged => hitboxMode && hitboxSession != null && authoringTarget != null &&
        (authoringTarget.TimelineSourceAsset != hitboxSourceAsset || authoringTarget.TimelineEntryId != hitboxSourceEntry);

    void GuardExternalHitboxSourceChange()
    {
        if (!HitboxSourceChanged) return;
        StopPreview(true);
        if (ConfirmHitboxDraft()) ReleaseHitboxSession();
        else authoringTarget.SetTimelineSource(hitboxSourceAsset, hitboxSourceEntry);
    }

    // Instance-scoped dialog seam lets Editor tests exercise Save/Discard/Cancel without modal UI.
    internal Func<int> confirmTimelineChanges;

    bool ConfirmHitboxDraft()
    {
        if (!HasPendingAuthoringChanges()) { ReleaseParrySession(); return true; }
        int choice = confirmTimelineChanges != null ? confirmTimelineChanges() :
            EditorUtility.DisplayDialogComplex("Unsaved Timeline Changes", "Save all changes for the current Skill / Entry?", "Save All", "Cancel", "Discard");
        if (choice == 1) return false;
        if (choice == 0 && !SaveAllWithDialog()) return false;
        if (choice == 2) DiscardChanges();
        ReleaseParrySession(); return true;
    }

    public override void SaveChanges()
    {
        // Unity keeps the window open while hasUnsavedChanges remains true.
        if (!SaveAllWithDialog()) return;
        base.SaveChanges();
    }
    public override void DiscardChanges()
    {
        StopPreview(true);
        if (hitboxSession != null) hitboxSession.Reload();
        if (parrySession != null) parrySession.Reload();
        ReleaseTimelineDraft(); EnsureTimelineDraft();
        foreach (var source in DraftSources()) authoringTarget.LoadTimelineVfxData(source);
        selectedEventId = null; selectedEventIndex = -1; timelineSaveError = null;
        allSelectedEntry = null; selectedAudioCue = -1; selectedLaneIndex = -1;
        base.DiscardChanges(); Repaint();
    }

    bool SaveHitboxDraft() { return SaveAllWithDialog(); }
    bool AnchorExists(SkillHitboxAuthoringSession.PayloadDraft payload, SkillHitboxLayoutData.HitBoxGroupData group) =>
        SkillHitboxSceneHandles.TryBasis(authoringTarget, payload, group, out _);

    void HitboxUndoChanged()
    {
        hitboxChoicesDirty = true;
        if (hitboxSession != null)
        { hitboxPanel.RestoreWorkspace(hitboxSession); hitboxValidationDirty = true; }
        UpdateAuthoringDirtyState();
        Repaint(); SceneView.RepaintAll();
    }

    Animator GetPreviewAnimator() => hitboxMode
        ? SkillHitboxSceneHandles.AnchorRoot(authoringTarget, SkillHitboxLayoutData.AnchorSpace.AnimatorRoot)?.GetComponent<Animator>()
        : authoringTarget != null ? authoringTarget.PreviewAnimator : null;

    void DrawHitboxModeSelector()
    {
        int mode;
        using (new EditorGUILayout.HorizontalScope())
        {
            mode = GUILayout.Toolbar(hitboxMode ? 1 : 0, new[] { "Animation / VFX", "Hitbox" });
            bool locked = GUILayout.Toggle(selectionLocked,
                new GUIContent(selectionLocked ? "Locked" : "Lock",
                    "Keep this Timeline on its current target when selecting other objects. Use Selection still changes the target explicitly."),
                EditorStyles.toolbarButton, GUILayout.Width(76f));
            if (locked != selectionLocked) { SetSelectionLocked(locked); GUIUtility.ExitGUI(); }
        }
        if ((mode == 1) == hitboxMode) return;
        StopPreview(true); hitboxMode = mode == 1; _playheadInCutscene = false;
        SceneView.RepaintAll();
    }

    void DrawHitboxMode()
    {
        minSize = new Vector2(850, 670);
        if (authoringTarget == null) return;
        if (EditorUtility.IsPersistent(authoringTarget))
        { EditorGUILayout.HelpBox("Open the prefab in Prefab Mode, or select a scene instance to preview.", MessageType.Warning); return; }
        var source = GetSource();
        if (IsRushPrefix(source))
        { EditorGUILayout.HelpBox("Hitboxes belong to Hit. Select Hit to edit gameplay markers.", MessageType.Info); return; }
        if (source?.SourceAsset is not SkillDefinition skill)
        { EditorGUILayout.HelpBox("Choose a Skill or a migrated Melee combo step.", MessageType.Info); return; }
        if (hitboxSession == null || hitboxSession.skill != skill)
        {
            if (!ConfirmHitboxDraft()) return;
            ReleaseHitboxSession(); hitboxSession = SkillHitboxAuthoringSession.Create(skill);
            hitboxSourceAsset = authoringTarget.TimelineSourceAsset; hitboxSourceEntry = authoringTarget.TimelineEntryId;
            hitboxValidationDirty = true;
        }
        EnsureParrySession(source);
        DrawHitboxTimingGuide(source);
        // Validation may add/remove controls above the workspace. Keep that tree
        // stable between Layout and Repaint, including edits arriving from Scene View.
        if (hitboxValidationDirty && !hitboxPanel.IsDragging && Event.current.type == EventType.Layout)
        { hitboxIssues = hitboxSession.Validate(AnchorExists); hitboxValidationDirty = false; }
        if (hitboxIssues.Count > 0)
        {
            hitboxShowValidation = EditorGUILayout.Foldout(hitboxShowValidation, $"Hitbox: {hitboxIssues.Count} issues", true);
            if (hitboxShowValidation)
            {
                hitboxValidationScroll = EditorGUILayout.BeginScrollView(hitboxValidationScroll, GUILayout.MaxHeight(90));
                foreach (var issue in hitboxIssues) EditorGUILayout.HelpBox(issue, MessageType.Warning);
                EditorGUILayout.EndScrollView();
            }
        }
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            DrawHitboxWorkspace(source);
        if (GUI.changed)
        { UpdateAuthoringDirtyState(); hitboxValidationDirty = true; Repaint(); SceneView.RepaintAll(); }
        else RefreshAuthoringDirtyIndicator();
    }

    static SkillAnimationVfxEditorWindow focusedHitboxEditor;
    void OnFocus() => focusedHitboxEditor = this;

    void HandleHitboxSceneToolKey(SceneView view)
    {
        if (focusedHitboxEditor != this || Tools.viewToolActive) return;
        HandleHitboxToolKey(view);
    }

    void HandleHitboxToolKey(EditorWindow owner)
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown || focusedWindow != owner || !hitboxMode || EditingActivationZone ||
            hitboxSession == null || authoringTarget == null || EditorUtility.IsPersistent(authoringTarget) ||
            EditorApplication.isPlayingOrWillChangePlaymode || EditorGUIUtility.editingTextField ||
            GUIUtility.hotControl != 0 || e.alt || e.control || e.command || e.shift) return;

        SkillHitboxSceneHandles.EditMode mode;
        switch (e.keyCode)
        {
            case KeyCode.W: mode = SkillHitboxSceneHandles.EditMode.Move; break;
            case KeyCode.E: mode = SkillHitboxSceneHandles.EditMode.Rotate; break;
            case KeyCode.R: mode = SkillHitboxSceneHandles.EditMode.Size; break;
            default: return;
        }
        var groups = hitboxPanel.Selected(hitboxSession)?.hitboxLayout.Groups;
        int group = hitboxPanel.GroupIndex, shape = hitboxPanel.ShapeIndex;
        if (groups == null || group < 0 || group >= groups.Count || groups[group] == null ||
            shape < 0 || shape >= groups[group].Shapes.Count || groups[group].Shapes[shape] == null ||
            IsRushPrefix(GetSource())) return;

        hitboxPanel.SetShapeTool(mode);
        e.Use();
        Repaint();
    }

    void DrawHitboxScene(SceneView view)
    {
        if (!hitboxMode || hitboxSession == null || authoringTarget == null || Application.isPlaying ||
            EditorUtility.IsPersistent(authoringTarget) || EditingActivationZone) return;
        using var read = new TimelineReadScope(this, Event.current.type == EventType.Layout ||
            Event.current.type == EventType.Repaint || Event.current.type == EventType.MouseMove);
        if (IsRushPrefix(GetSource())) return;
        var animator = GetPreviewAnimator();
        if (hitboxPreviewAnimator != animator)
        {
            if (!ReferenceEquals(hitboxPreviewAnimator, null)) StopPreview(true);
            hitboxPreviewAnimator = animator;
        }
        hitboxPanel.PreviewTime = ScrubTo;
        hitboxPanel.DrawScene(hitboxSession, authoringTarget, normalizedTime);
        hitboxPanel.CaptureWorkspace(hitboxSession);
        if (GUI.changed) UpdateAuthoringDirtyState();
        else RefreshAuthoringDirtyIndicator();
    }
}
#endif
