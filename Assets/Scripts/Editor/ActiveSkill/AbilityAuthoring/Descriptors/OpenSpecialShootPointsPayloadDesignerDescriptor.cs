using System.Collections.Generic;
using UnityEditor;

internal sealed class OpenSpecialShootPointsPayloadDesignerDescriptor : PayloadDesignerDescriptorBase<OpenSpecialShootPointsSkillPayloadDef>
{
    public override string DisplayName => "Open Special Shoot Points";
    public override string Category => "Enemy";
    public override string Description => "Open the caster's shoot points at a timeline marker and apply a status on timeout.";
    protected override void ApplySafeDefaults(OpenSpecialShootPointsSkillPayloadDef payload, PayloadDesignerContext context) { }
    protected override void DrawWizard(OpenSpecialShootPointsSkillPayloadDef payload, PayloadDesignerContext context)
    {
        var data = new SerializedObject(payload);
        EditorGUILayout.PropertyField(data.FindProperty("pointCount"));
        EditorGUILayout.PropertyField(data.FindProperty("activeDuration"));
        EditorGUILayout.PropertyField(data.FindProperty("timeoutStatus"));
        data.ApplyModifiedProperties();
    }
    protected override PayloadGameplaySummary BuildSummary(OpenSpecialShootPointsSkillPayloadDef payload, PayloadDesignerContext context)
        => PayloadGameplaySummary.Of(Description);
    protected override void CollectAuthoringIssues(OpenSpecialShootPointsSkillPayloadDef payload, PayloadDesignerContext context,
        List<PayloadAuthoringIssue> issues) => CollectRuntimeValidationIssuesAsErrors(payload, issues);
}
