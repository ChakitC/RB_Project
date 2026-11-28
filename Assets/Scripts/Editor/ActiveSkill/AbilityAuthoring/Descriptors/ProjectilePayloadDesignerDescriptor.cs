using System.Collections.Generic;
using UnityEditor;

// Descriptor for ProjectileSkillPayloadDef. See PayloadDesignerDescriptorBase for the contract.
internal sealed class ProjectilePayloadDesignerDescriptor : PayloadDesignerDescriptorBase<ProjectileSkillPayloadDef>
{
    public override string DisplayName => "Fire Projectile";
    public override string Description => "Fires one or more projectiles from the skill's cast origin.";
    public override string Category => "Damage";

    protected override void ApplySafeDefaults(ProjectileSkillPayloadDef payload, PayloadDesignerContext context)
    {
        // Spread angle already defaults to a usable value. Projectile Prefab is a required
        // author choice and is intentionally left blank.
    }

    protected override void DrawWizard(ProjectileSkillPayloadDef payload, PayloadDesignerContext context)
    {
        var serialized = new SerializedObject(payload);
        serialized.Update();

        EditorGUILayout.LabelField("Execution", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serialized.FindProperty("projectilePrefab"), new UnityEngine.GUIContent("Projectile Type (Prefab)"));
        EditorGUILayout.PropertyField(serialized.FindProperty("projectileConfigOverride"));
        var pattern = serialized.FindProperty("shotPattern");
        EditorGUILayout.PropertyField(pattern);
        if (!pattern.objectReferenceValue) EditorGUILayout.PropertyField(serialized.FindProperty("spreadAngle"));
        EditorGUILayout.PropertyField(serialized.FindProperty("launchOffset"));

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Presentation", EditorStyles.boldLabel);
        DrawPresentation(serialized);

        serialized.ApplyModifiedProperties();
    }

    internal static void DrawPresentation(SerializedObject serialized)
    {
        foreach (var (path, label) in AnimationTimelineDraftSession.ProjectilePresentationFields)
        {
            var property = serialized.FindProperty(path);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(property, new UnityEngine.GUIContent(label, property.tooltip));
            if (EditorGUI.EndChangeCheck() && property.propertyType == SerializedPropertyType.Float)
                property.floatValue = UnityEngine.Mathf.Max(.01f, property.floatValue);
        }
    }

    protected override PayloadGameplaySummary BuildSummary(ProjectileSkillPayloadDef payload, PayloadDesignerContext context)
    {
        string prefabName = payload.HasExplicitProjectilePrefab
            ? payload.GetResolvedProjectilePrefab().name
            : "<no projectile prefab assigned>";

        var summary = PayloadGameplaySummary.Of(payload.shotPattern
            ? $"Fires {payload.shotPattern.shots.Count} shots of '{prefabName}' using {payload.shotPattern.name}."
            : $"Fires the skill's configured projectile count of '{prefabName}' with a {payload.SpreadAngle:0.#} degree spread.");

        if (!payload.HasExplicitProjectilePrefab)
            summary.AddWarning("No Projectile Prefab assigned -- this ability will do nothing.");

        if (payload.HasProjectilePresentationAssets)
            summary.AddDetail("Has projectile VFX configured.");

        if (payload.HasHitVfxScaleWithoutHitVfx)
            summary.AddWarning("Hit VFX Scale is set, but there is no Projectile Hit VFX assigned.");

        return summary;
    }

    protected override void CollectAuthoringIssues(
        ProjectileSkillPayloadDef payload,
        PayloadDesignerContext context,
        List<PayloadAuthoringIssue> issues)
    {
        CollectRuntimeValidationIssuesAsErrors(payload, issues);
    }
}
