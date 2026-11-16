using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class TimelineCharacterPreviewStage : PreviewSceneStage
{
    [SerializeField] internal SkillAnimationVfxEditorWindow owner;
    [SerializeField] internal GameObject sourcePrefab;
    // Stage switching can unload assets referenced only by managed locals.
    [SerializeField] internal SkillDefinition openingSkill;
    [SerializeField] internal GameObject character;
    [SerializeField] internal List<Material> materials = new();

    protected override GUIContent CreateHeaderContent() => new("Timeline Preview");

    protected override bool OnOpenStage()
    {
        if (!base.OnOpenStage()) return false;
        if (character != null)
        {
            SceneManager.MoveGameObjectToScene(character, scene);
            return true;
        }
        if (sourcePrefab == null) return false;
        var holder = new GameObject("Preview Setup"); holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, scene);
        try
        {
            character = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab, holder.transform);
            PrefabUtility.UnpackPrefabInstance(character, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var behaviour in character.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour is not SetAnimationVfxData && behaviour is not SkillVfxAuthoringEntry) behaviour.enabled = false;
            foreach (var camera in character.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in character.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in character.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null) continue;
                    if (!copies.TryGetValue(slots[i], out var copy))
                    {
                        copy = new Material(slots[i]) { hideFlags = HideFlags.HideAndDontSave };
                        copies.Add(slots[i], copy); materials.Add(copy);
                    }
                    slots[i] = copy;
                }
                renderer.sharedMaterials = slots;
            }
            character.transform.SetParent(null, false);
            character.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            character.name = sourcePrefab.name + " (Timeline Preview)";
            return true;
        }
        finally { DestroyImmediate(holder); }
    }

    protected override void OnCloseStage()
    {
        try { if (owner != null) owner.TimelinePreviewStageClosing(this); }
        finally
        {
            foreach (var material in materials) if (material != null) DestroyImmediate(material);
            materials.Clear();
            base.OnCloseStage();
        }
    }
}
