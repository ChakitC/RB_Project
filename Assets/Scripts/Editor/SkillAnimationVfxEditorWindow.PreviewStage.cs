using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] TimelineCharacterPreviewStage characterPreviewStage;
    [SerializeField] GameObject detachedPreviewCharacter;
    [SerializeField] GameObject previewCharacterPrefab;
    [SerializeField] List<Material> detachedPreviewMaterials = new();
    bool closingCharacterPreview;
    bool followingCharacterSelection;
    bool IsOutsideCharacterPreview(GameObject selected) => HasCharacterPreview && selected != null &&
        PreviewCharacter != null && !selected.transform.IsChildOf(PreviewCharacter.transform);
    internal bool HasCharacterPreview => characterPreviewStage != null || detachedPreviewCharacter != null;
    GameObject PreviewCharacter => characterPreviewStage != null ? characterPreviewStage.character : detachedPreviewCharacter;

    internal bool OpenCharacterPreview(GameObject prefab, SkillDefinition skill)
    {
        if (prefab == null || skill == null || EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (!ConfirmHitboxDraft()) return false;
        StopPreview(true);
        if (HasCharacterPreview && previewCharacterPrefab == prefab)
        {
            if (characterPreviewStage == null && !ReopenCharacterPreview(skill)) return false;
            SetSourceSelection(skill, "main"); EnsureTimelineDraft(); return true;
        }
        CloseCharacterPreview();
        var stage = CreateInstance<TimelineCharacterPreviewStage>();
        stage.sourcePrefab = prefab; stage.owner = this; stage.openingSkill = skill;
        characterPreviewStage = stage; previewCharacterPrefab = prefab;
        StageUtility.GoToStage(stage, true);
        if (StageUtility.GetCurrentStage() != stage || stage.character == null)
        {
            characterPreviewStage = null;
            if (stage != null) DestroyImmediate(stage);
            return false;
        }
        var context = SkillHitboxCharacterSetup.ResolveCharacter(stage.character);
        var model = context == null ? SkillHitboxCharacterSetup.ResolveModel(stage.character) : null;
        var tool = context != null ? SkillHitboxCharacterSetup.Prepare(context) : SkillHitboxCharacterSetup.PrepareModel(model);
        if (tool == null) { CloseCharacterPreview(); return false; }
        // Prefab authoring slots are disposable here. Bind the requested skill
        // before creating a draft so stale prefab slots cannot become unsaved edits.
        tool.SetTimelineSource(skill, "main");
        tool.LoadTimelineVfxData();
        SetAuthoringTarget(tool);
        hitboxModelStats = null;
        RefreshHitboxChoices();
        EnsureTimelineDraft();
        stage.openingSkill = null;
        Selection.activeGameObject = stage.character;
        FrameCharacterPreview();
        SceneView.RepaintAll(); Repaint(); return true;
    }

    void FrameCharacterPreview()
    {
        var view = SceneView.lastActiveSceneView;
        if (view == null || PreviewCharacter == null) return;
        var animator = GetPreviewAnimator();
        var renderers = (animator != null ? animator.gameObject : PreviewCharacter).GetComponentsInChildren<Renderer>();
        var bounds = new Bounds(PreviewCharacter.transform.position, Vector3.one);
        bool found = false;
        foreach (var renderer in renderers)
        {
            if (!renderer.enabled || renderer.GetComponentInParent<SkillVfxAuthoringEntry>() != null) continue;
            if (!found) { bounds = renderer.bounds; found = true; }
            else bounds.Encapsulate(renderer.bounds);
        }
        view.Frame(bounds, true);
    }

    bool ReopenCharacterPreview(SkillDefinition openingSkill = null)
    {
        if (detachedPreviewCharacter == null) return false;
        var holdingScene = detachedPreviewCharacter.scene;
        var stage = CreateInstance<TimelineCharacterPreviewStage>();
        stage.owner = this; stage.sourcePrefab = previewCharacterPrefab; stage.openingSkill = openingSkill;
        stage.character = detachedPreviewCharacter; stage.materials = detachedPreviewMaterials;
        characterPreviewStage = stage;
        StageUtility.GoToStage(stage, true);
        if (StageUtility.GetCurrentStage() != stage)
        {
            characterPreviewStage = null; stage.character = null; stage.materials = new(); DestroyImmediate(stage); return false;
        }
        detachedPreviewCharacter = null; detachedPreviewMaterials = new();
        stage.openingSkill = null;
        if (holdingScene.IsValid()) EditorSceneManager.ClosePreviewScene(holdingScene);
        Selection.activeGameObject = stage.character; Repaint(); return true;
    }

    internal void TimelinePreviewStageClosing(TimelineCharacterPreviewStage stage)
    {
        if (stage != characterPreviewStage) return;
        StopPreview(true);
        if (!closingCharacterPreview && HasPendingAuthoringChanges() && stage.character != null)
        {
            var holdingScene = EditorSceneManager.NewPreviewScene();
            detachedPreviewCharacter = stage.character;
            SceneManager.MoveGameObjectToScene(detachedPreviewCharacter, holdingScene);
            detachedPreviewMaterials = stage.materials; stage.materials = new();
        }
        else ClearCharacterPreviewTarget();
        characterPreviewStage = null; Repaint();
    }

    void ClearCharacterPreviewTarget()
    {
        ReleaseHitboxSession(); ReleaseParrySession(); ReleaseTimelineDraft();
        authoringTarget = null; ResetSelection(); UpdateAuthoringDirtyState();
    }

    internal void CloseCharacterPreview()
    {
        closingCharacterPreview = true;
        try
        {
            if (HasCharacterPreview) { StopPreview(true); ClearCharacterPreviewTarget(); }
            if (characterPreviewStage != null)
            {
                characterPreviewStage.owner = null;
                if (StageUtility.GetCurrentStage() == characterPreviewStage) StageUtility.GoToMainStage();
                else DestroyImmediate(characterPreviewStage);
                characterPreviewStage = null;
            }
            if (detachedPreviewCharacter != null)
            {
                var holdingScene = detachedPreviewCharacter.scene;
                DestroyImmediate(detachedPreviewCharacter); detachedPreviewCharacter = null;
                if (holdingScene.IsValid()) EditorSceneManager.ClosePreviewScene(holdingScene);
            }
            foreach (var material in detachedPreviewMaterials) if (material != null) DestroyImmediate(material);
            detachedPreviewMaterials.Clear(); previewCharacterPrefab = null;
        }
        finally { closingCharacterPreview = false; }
    }

    void DrawCharacterPreviewBar()
    {
        if (!HasCharacterPreview) return;
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            GUILayout.Label(characterPreviewStage != null ? "Timeline Preview · Save writes Skill data only" : "Preview hidden · Unsaved draft retained");
            if (characterPreviewStage == null && GUILayout.Button("Reopen Preview", GUILayout.Width(110)))
            { ReopenCharacterPreview(); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("Close Preview", GUILayout.Width(100)) && ConfirmHitboxDraft())
            { CloseCharacterPreview(); GUIUtility.ExitGUI(); }
        }
    }
}
