#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SkillDefinition)), CanEditMultipleObjects]
public sealed class SkillDefinitionEditor : OdinEditor
{
    private readonly Dictionary<SkillPayloadDef, PropertyTree> stepPayloadEditors = new();
    private readonly HashSet<long> expandedStepIds = new();
    readonly List<SkillValidationIssue> diagnostics = new();
    bool advanced;
    bool showAll;
    bool markers;
    bool identity = true;
    bool gameplay = true;
    bool animation = true;
    string operationError;

    protected override void OnDisable()
    {
        DestroyStepPayloadEditors();
        base.OnDisable();
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        if (targets.Length != 1 || target is not SkillDefinition skill)
        {
            EditorGUILayout.HelpBox("Common values only. Select one skill to change execution or edit its timeline.", MessageType.Info);
            bool multiLocked = targets.OfType<SkillDefinition>().Any(SkillAnimationVfxEditorWindow.HasInspectorDraft);
            if (multiLocked) EditorGUILayout.HelpBox("A selected skill has an unsaved Timeline draft. Select that skill to resolve it first.", MessageType.Warning);
            using (new EditorGUI.DisabledScope(multiLocked || EditorApplication.isPlayingOrWillChangePlaymode)) DrawMultiSelection();
            serializedObject.ApplyModifiedProperties();
            return;
        }
        bool locked = SkillAnimationVfxEditorWindow.HasInspectorDraft(skill);
        if (locked)
        {
            EditorGUILayout.HelpBox("The Timeline has pending changes. Projectile VFX can be edited here. Resolve the Timeline changes to edit other settings.", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (skill.payload is ProjectileSkillPayloadDef shot) DrawPendingProjectileVfx(shot, "Projectile VFX");
                if (skill.payload is CompositeSkillPayloadDef composite)
                    for (int i = 0; i < composite.Steps.Count; i++)
                        if (composite.Steps[i] is PayloadStep step && step.Payload is ProjectileSkillPayloadDef projectile)
                            DrawPendingProjectileVfx(projectile, $"Step {i + 1} · Projectile VFX");
            }
            if (GUILayout.Button("Resolve Timeline Changes") && SkillAnimationVfxEditorWindow.PrepareInspectorEdit(skill))
            { serializedObject.Update(); locked = false; }
        }
        diagnostics.Clear();
        bool usageReady = SkillExecutionUsageIndex.TryHasKnownUsage(skill, out bool knownUsage);
        if (usageReady)
        {
            if (knownUsage) SkillExecutionUsageIndex.CollectIssues(skill, diagnostics);
            else skill.CollectValidationIssues(diagnostics, skill.ValidationExecutionKind, includeAuthoring: true);
        }
        else Repaint();
        int errors = diagnostics.Count(d => d.Severity == SkillValidationSeverity.Error);
        EditorGUILayout.LabelField("Skill Setup", !usageReady ? "Checking skill usage..." : errors == 0 && diagnostics.Count == 0 ? "Ready" :
            $"{errors} errors / {diagnostics.Count - errors} warnings", EditorStyles.boldLabel);
        showAll = EditorGUILayout.ToggleLeft("Show All Settings", showAll);
        using (new EditorGUI.DisabledScope(locked || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawType(skill);
            if (!string.IsNullOrEmpty(operationError)) EditorGUILayout.HelpBox(operationError, MessageType.Error);
            identity = EditorGUILayout.Foldout(identity, "Identity", true);
            if (identity)
            {
                Fields("displayName", "icon", "skillId", "tags", "description");
                DrawIssues(0);
            }
            gameplay = EditorGUILayout.Foldout(gameplay, "Gameplay & Effects", true);
            if (gameplay)
            {
                Fields("baseManaCost", "baseCooldown", "baseMaxCharges");
                DrawStats(skill);
                if (skill.IsCombo)
                {
                    Field("comboFlowMode", "Combo Flow");
                    if (skill.IsComboGraph)
                    {
                        EditorGUILayout.HelpBox("Player graph: author actions, buttons and saved upgrade sources in Combo Setting Graph. AI animation profiles keep their Linear combo.", MessageType.Info);
                        if (GUILayout.Button("Open Combo Setting Graph"))
                        { serializedObject.ApplyModifiedProperties(); ComboSettingGraphEditorWindow.Open(skill, null); }
                    }
                    else Field("comboSteps", "Combo Steps");
                    if (GUILayout.Button("Assign Missing Step IDs"))
                    { serializedObject.ApplyModifiedProperties(); skill.EnsureComboStepIds(); serializedObject.Update(); }
                    if (skill.payload != null && GUILayout.Button("Remove Unused Root Execution")) ChangeType(skill, true);
                }
                else
                {
                    // Commit root edits before the nested editor touches sub-assets.
                    serializedObject.ApplyModifiedProperties();
                    DrawCompositeStepAuthoring(skill);
                    serializedObject.Update();
                }
                DrawIssues(1);
            }
            animation = EditorGUILayout.Foldout(animation, "Animation & Timing", true);
            if (animation) DrawTiming(skill);
            advanced = EditorGUILayout.Foldout(advanced, "Advanced", true);
            if (advanced || showAll) DrawAdvanced(skill);
        }
        serializedObject.ApplyModifiedProperties();
    }

    static void DrawPendingProjectileVfx(ProjectileSkillPayloadDef projectile, string label)
    {
        using var serialized = new SerializedObject(projectile);
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        ProjectilePayloadDesignerDescriptor.DrawPresentation(serialized);
        serialized.ApplyModifiedProperties();
    }

    void DrawType(SkillDefinition skill)
    {
        EditorGUILayout.LabelField("Skill Type", EditorStyles.boldLabel);
        int mode = EditorGUILayout.Popup("Mode", skill.IsCombo ? 1 : 0, new[] { "Single", "Combo" });
        if ((mode == 1) != skill.IsCombo) ChangeType(skill, mode == 1);
        if (skill.IsCombo) return;
        if (skill.payload is CompositeSkillPayloadDef) return;
        if (GUILayout.Button(skill.payload == null ? "Create Composite Execution" : "Convert Existing Execution To Composite"))
        {
            serializedObject.ApplyModifiedProperties();
            var issues = new List<PayloadAuthoringIssue>();
            if (!NodeAbilityAuthoringService.ConvertToCompositePreservingExecution(skill, out _, issues))
                operationError = string.Join("\n", issues);
            serializedObject.Update();
            GUIUtility.ExitGUI();
        }
    }

    void ChangeType(SkillDefinition skill, bool combo)
    {
        serializedObject.ApplyModifiedProperties();
        // Invalid legacy combos may still contain a root payload.
        SkillInspectorAuthoring.ChangeType(skill, combo, null, Confirm, out operationError);
        DestroyStepPayloadEditors();
        serializedObject.Update();
        GUIUtility.ExitGUI();
    }

    static bool Confirm(string message) => EditorUtility.DisplayDialog("Change Skill Execution", message, "Replace", "Cancel");

    void DrawStats(SkillDefinition skill)
    {
        var stats = SkillInspectorVisibility.Evaluate(skill, out string explanation);
        if (showAll) stats = SkillInspectorVisibility.Stats.All;
        if (explanation != null) EditorGUILayout.HelpBox(explanation, MessageType.Info);
        bool Has(SkillInspectorVisibility.Stats value) => (stats & value) != 0;
        if (Has(SkillInspectorVisibility.Stats.Damage)) Fields("baseDamage", "damageCoefficient", "baseStaggerPower", "baseCritChance");
        if (Has(SkillInspectorVisibility.Stats.Count)) Field("baseProjectilesCount", "Projectile / Spawn Count");
        if (Has(SkillInspectorVisibility.Stats.Speed)) Field("projectileSpeed", "Projectile Speed (m/s)");
        if (Has(SkillInspectorVisibility.Stats.Area))
        {
            if (showAll || SkillPayloadAssetUtility.GetReachablePayloads(skill.payload).Any(p => p is ProjectileSkillPayloadDef))
                Field("AreaofEffec", "Projectile Area Damage");
            Field("baseRadius", "Radius (m)");
        }
        if (Has(SkillInspectorVisibility.Stats.Duration)) Field("baseEffectDuration", "Effect Duration (s)");
        if (Has(SkillInspectorVisibility.Stats.Heal)) Field("baseHealPower", "Heal Power");
    }

    void DrawTiming(SkillDefinition skill)
    {
        Field("baseCastTime", "Cast Time (s)");
        EditorGUILayout.LabelField("Cast Time controls the skill's cast duration. Cast Point is the release position in the animation; Placement Point controls target alignment.", EditorStyles.wordWrappedMiniLabel);
        if (!skill.IsCombo || showAll)
        {
            Fields("skillClip", "targetRush", "aerial", "castCue", "ignoreCharacterCollisionDuringRootMotion");
            Percent("castPointNormalized", "Cast Point");
            Field("placementTimingSource", "Placement Timing");
            if (showAll || serializedObject.FindProperty("placementTimingSource").enumValueIndex != (int)SkillPlacementTimingSource.Legacy)
                Percent("placementPointNormalized", "Placement Point");
            if (skill.placementTimingSource == SkillPlacementTimingSource.HitStart && !skill.TryGetPlacementHitStart(out _))
                EditorGUILayout.HelpBox("HitStart is missing. Placement uses the fallback point; release timing is unchanged.", MessageType.Warning);
            if (skill.payload != null)
            {
                using var execution = new SerializedObject(skill.payload);
                execution.Update();
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(execution.FindProperty("helperFacingMode"), new GUIContent("Helper Facing"));
                EditorGUILayout.PropertyField(execution.FindProperty("chainContinueMode"), new GUIContent("Chain Continue Mode"));
                if (showAll || skill.payload.GetChainContinueMode() == ChainStepContinueMode.OnAttackNormalizedTime)
                    EditorGUILayout.PropertyField(execution.FindProperty("chainContinueNormalizedTime"), new GUIContent("Chain Continue Time (normalized)"));
                if (EditorGUI.EndChangeCheck()) execution.ApplyModifiedProperties();
            }
            if (GUILayout.Button("Open Animation Event VFX Timeline"))
            { serializedObject.ApplyModifiedProperties(); SkillAnimationVfxEditorWindow.OpenForSkill(skill); }
            markers = EditorGUILayout.Foldout(markers, "Timeline Markers", true);
            if (markers)
            {
                var required = new List<CombatTimelineEventName>();
                skill.CollectTimelineEventNames(required);
                EditorGUILayout.LabelField("Required", required.Count == 0 ? "None" : string.Join(", ", required), EditorStyles.wordWrappedMiniLabel);
                foreach (var marker in SkillTimelineMarkerAudit.ReadMarkers(skill))
                    EditorGUILayout.LabelField(marker.RawName, $"{marker.NormalizedTime * 100f:0.#}%");
            }
        }
        if (skill.IsCombo)
        {
            for (int i = 0; i < skill.MeleeStepCount; i++)
            {
                var step = skill.GetMeleeStep(i);
                EditorGUILayout.LabelField($"Step {i + 1}: {(step.executionSkill != null ? step.executionSkill.name : "Missing Skill")}",
                    $"Chain {step.chainWindowN.x * 100f:0.#}% - {step.chainWindowN.y * 100f:0.#}%");
                using (new EditorGUILayout.HorizontalScope())
                using (new EditorGUI.DisabledScope(step.executionSkill == null))
                {
                    if (GUILayout.Button("Select Step Skill")) Selection.activeObject = step.executionSkill;
                    using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(step.EntryId)))
                        if (GUILayout.Button("Open Step Timeline"))
                        { serializedObject.ApplyModifiedProperties(); SkillAnimationVfxEditorWindow.OpenForSkill(skill, step.EntryId); }
                }
            }
        }
        DrawIssues(2);
    }

    void DrawAdvanced(SkillDefinition skill)
    {
        Field("removeSelfStatusOnCompletion", "Remove Self Status On Completion");
        EditorGUILayout.LabelField("Party Command Placement", EditorStyles.boldLabel);
        Fields("partyCommandPlacementMode", "partyCommandNoTargetPlacement", "partyCommandTargetDistance", "partyCommandPlayerDistance");
        EditorGUILayout.LabelField("Parry", EditorStyles.boldLabel);
        Fields("parrySettings", "parryablePreCast");
        if (showAll || serializedObject.FindProperty("parryablePreCast").boolValue)
            Fields("preCastOpenTimelineEvent", "preCastCloseTimelineEvent", "useFallbackPreCastWindow", "fallbackPreCastOpenNormalized", "fallbackPreCastCloseNormalized", "preCastIndicatorPrefab", "cancelPreCastOnStun", "cancelPreCastOnStagger");
        EditorGUILayout.LabelField("Feedback & Cutscene", EditorStyles.boldLabel);
        Fields("hitLagDuration", "hitLagTimeScale", "hitLagShape", "isCutsceneSkill");
        if (showAll || serializedObject.FindProperty("isCutsceneSkill").boolValue) Field("cutsceneDef");
        Field("upgradeTree");
        skill.ValidationExecutionKind = (SkillExecutionKind)EditorGUILayout.EnumPopup("Validate As (preview only)", skill.ValidationExecutionKind);
        if (showAll)
        {
            if (!skill.IsCombo) Field("comboSteps", "Stored Combo Steps");
            Field("skillVfxEvents", "Stored VFX Cues");
            using (new EditorGUI.DisabledScope(true)) Field("payload", "Execution Reference");
        }
    }

    void DrawIssues(int section)
    {
        foreach (var issue in diagnostics)
        {
            int owner = issue.Code == "skill.id" ? 0 :
                issue.Code.Contains("timeline") || issue.Code.Contains("animation") || issue.Code.Contains("vfx") ? 2 : 1;
            if (owner == section) EditorGUILayout.HelpBox(issue.ToString(),
                issue.Severity == SkillValidationSeverity.Error ? MessageType.Error : MessageType.Warning);
        }
    }

    void DrawMultiSelection()
    {
        var it = serializedObject.GetIterator();
        if (!it.NextVisible(true)) return;
        do
        {
            if (it.name == "m_Script" || it.name == "comboEnabled" || it.name == "comboSteps" || it.name == "payload") continue;
            EditorGUILayout.PropertyField(it, true);
        } while (it.NextVisible(false));
    }

    void Fields(params string[] names) { foreach (string name in names) Field(name); }
    void Field(string name, string label = null)
    {
        var property = serializedObject.FindProperty(name);
        if (property != null) EditorGUILayout.PropertyField(property,
            new GUIContent(label ?? ObjectNames.NicifyVariableName(name.StartsWith("base") ? name.Substring(4) : name), property.tooltip), true);
    }
    void Percent(string name, string label)
    {
        var property = serializedObject.FindProperty(name);
        EditorGUI.BeginChangeCheck();
        float next = EditorGUILayout.Slider(new GUIContent(label + " (%)"), property.floatValue * 100f, 0f, 100f);
        if (EditorGUI.EndChangeCheck()) property.floatValue = next / 100f;
    }

    static void DrawPayloadTree(PropertyTree tree)
    {
        // The hitbox step list already has a Unity PropertyDrawer. Drawing it
        // through Odin's list bridge can produce a non-finite layout height.
        if (tree.TargetType == typeof(PrefabHitboxSkillPayloadDef))
        {
            var execution = tree.UnitySerializedObject;
            execution.Update();
            var field = execution.GetIterator();
            if (field.NextVisible(true))
            {
                do
                {
                    if (field.name == "m_Script" || field.name == "helperFacingMode" || field.name == "chainContinueMode" ||
                        field.name == "chainContinueNormalizedTime") continue;
                    EditorGUILayout.PropertyField(field, true);
                } while (field.NextVisible(false));
            }
            execution.ApplyModifiedProperties();
            return;
        }
        tree.BeginDraw(true);
        try
        {
            foreach (var property in tree.RootProperty.Children)
            {
                if (property.Name == "helperFacingMode" || property.Name == "chainContinueMode" || property.Name == "chainContinueNormalizedTime") continue;
                property.Draw();
            }
        }
        finally { tree.EndDraw(); }
    }

    private void DrawCompositeStepAuthoring(SkillDefinition skill)
    {
        if (skill.payload is not CompositeSkillPayloadDef composite)
        {
            DestroyStepPayloadEditors();
            return;
        }

        IReadOnlyList<SkillEffectStep> steps = composite.Steps;
        List<Type> stepPayloadTypes = SkillPayloadAssetUtility.GetPayloadTypes()
            .Where(t => t != typeof(CompositeSkillPayloadDef) && t.Assembly != typeof(SkillDefinitionEditor).Assembly)
            .ToList();

        var liveWrappedPayloads = new HashSet<SkillPayloadDef>();
        EditorGUILayout.LabelField($"Effect Steps ({steps.Count})", EditorStyles.boldLabel);
        using var root = new SerializedObject(composite);
        var placement = root.FindProperty("overrideTargetPlacement");
        EditorGUILayout.PropertyField(placement);
        if (placement.boolValue) EditorGUILayout.PropertyField(root.FindProperty("targetStandOffDistanceAtCastPoint"));
        root.ApplyModifiedProperties();

        var types = stepPayloadTypes.Select(SkillPayloadAssetUtility.GetPayloadDisplayName).Prepend("Add Component...").ToArray();
        int add = EditorGUILayout.Popup(0, types);
        if (add > 0)
        {
            Undo.RegisterCompleteObjectUndo(composite, "Add Skill Component");
            composite.AddStep(new PayloadStep());
            SkillPayloadAssetUtility.CreateEmbeddedStepPayload(skill, composite, steps.Count - 1, stepPayloadTypes[add - 1], null);
            root.Update();
            expandedStepIds.Add(root.FindProperty("steps").GetArrayElementAtIndex(steps.Count - 1).managedReferenceId);
            GUIUtility.ExitGUI();
        }
        var list = root.FindProperty("steps");
        for (int i = 0; i < steps.Count; i++)
        {
            if (steps[i] is not PayloadStep payloadStep)
                continue;

            SkillPayloadDef wrapped = payloadStep.Payload;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            var row = list.GetArrayElementAtIndex(i);
            long stepId = row.managedReferenceId;
            string effect = wrapped != null ? SkillPayloadAssetUtility.GetPayloadDisplayName(wrapped.GetType()) : "Missing Payload";
            var upgrade = row.FindPropertyRelative("requiredUpgradeId");
            bool gated = !string.IsNullOrWhiteSpace(upgrade.stringValue);
            string title = gated ? $"{i + 1}. {effect}" : $"{i + 1}. {effect} (no upgrade required)";
            bool expanded = EditorGUILayout.Foldout(expandedStepIds.Contains(stepId), title, true);
            if (gated) EditorGUILayout.LabelField($"Requires upgrade: {upgrade.stringValue}", EditorStyles.wordWrappedMiniLabel);
            if (!expanded)
            {
                expandedStepIds.Remove(stepId);
                EditorGUILayout.EndVertical();
                continue;
            }
            expandedStepIds.Add(stepId);
            EditorGUILayout.PropertyField(upgrade);
            root.ApplyModifiedProperties();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(i == 0))
                    if (GUILayout.Button("Move Up"))
                    { list.MoveArrayElement(i, i - 1); root.ApplyModifiedProperties(); GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(i == steps.Count - 1))
                    if (GUILayout.Button("Move Down"))
                    { list.MoveArrayElement(i, i + 1); root.ApplyModifiedProperties(); GUIUtility.ExitGUI(); }
            }
            if (stepPayloadTypes.Count == 0)
            {
                EditorGUILayout.HelpBox("No concrete SkillPayloadDef types were found.", MessageType.Error);
                EditorGUILayout.EndVertical();
                continue;
            }

            string[] displayNames = new string[stepPayloadTypes.Count];
            int selectedIndex = -1;
            for (int t = 0; t < stepPayloadTypes.Count; t++)
            {
                displayNames[t] = SkillPayloadAssetUtility.GetPayloadDisplayName(stepPayloadTypes[t]);
                if (wrapped != null && wrapped.GetType() == stepPayloadTypes[t])
                    selectedIndex = t;
            }

            EditorGUI.BeginChangeCheck();
            int nextIndex = EditorGUILayout.Popup("Payload Type", Mathf.Max(selectedIndex, 0), displayNames);
            if (EditorGUI.EndChangeCheck())
            {
                Type nextType = stepPayloadTypes[nextIndex];
                if (wrapped == null || ConfirmPayloadReplacement(wrapped, nextType, composite, i))
                {
                    SkillPayloadDef newWrapped = SkillPayloadAssetUtility.CreateEmbeddedStepPayload(skill, composite, i, nextType, wrapped);
                    RefreshStepPayloadEditor(newWrapped);
                    GUIUtility.ExitGUI();
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (wrapped == null)
                {
                    if (GUILayout.Button("Create Step Payload"))
                    {
                        Type createType = stepPayloadTypes[Mathf.Max(selectedIndex, 0)];
                        SkillPayloadDef newWrapped = SkillPayloadAssetUtility.CreateEmbeddedStepPayload(skill, composite, i, createType, null);
                        RefreshStepPayloadEditor(newWrapped);
                        GUIUtility.ExitGUI();
                    }
                }

                if (GUILayout.Button("Remove Component") && (wrapped == null || ConfirmChildRemoval(wrapped, composite, i)))
                {
                    SkillPayloadAssetUtility.RemoveEmbeddedStepPayload(skill, composite, i, wrapped);
                    composite.RemoveStep(payloadStep);
                    EditorUtility.SetDirty(composite);
                    GUIUtility.ExitGUI();
                }
            }

            if (wrapped != null)
            {
                liveWrappedPayloads.Add(wrapped);

                PropertyTree nestedEditor = RefreshStepPayloadEditor(wrapped);
                if (nestedEditor != null)
                {
                    EditorGUILayout.Space(2f);
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    DrawPayloadTree(nestedEditor);
                    EditorGUILayout.EndVertical();
                }
            }

            EditorGUILayout.EndVertical();
        }

        PruneStepPayloadEditors(liveWrappedPayloads);
    }

    private PropertyTree RefreshStepPayloadEditor(SkillPayloadDef payload)
    {
        if (payload == null)
            return null;

        if (stepPayloadEditors.TryGetValue(payload, out PropertyTree existing) && existing != null)
            return existing;

        PropertyTree created = PropertyTree.Create(payload);
        stepPayloadEditors[payload] = created;
        return created;
    }

    private void PruneStepPayloadEditors(HashSet<SkillPayloadDef> live)
    {
        List<SkillPayloadDef> stale = null;
        foreach (KeyValuePair<SkillPayloadDef, PropertyTree> kv in stepPayloadEditors)
        {
            if (live.Contains(kv.Key))
                continue;

            stale ??= new List<SkillPayloadDef>();
            stale.Add(kv.Key);
        }

        if (stale == null)
            return;

        for (int i = 0; i < stale.Count; i++)
        {
            SkillPayloadDef key = stale[i];
            if (stepPayloadEditors[key] != null)
                stepPayloadEditors[key].Dispose();
            stepPayloadEditors.Remove(key);
        }
    }

    private void DestroyStepPayloadEditors()
    {
        expandedStepIds.Clear();
        foreach (PropertyTree editor in stepPayloadEditors.Values)
        {
            if (editor != null)
                editor.Dispose();
        }

        stepPayloadEditors.Clear();
    }

    private bool ConfirmPayloadReplacement(SkillPayloadDef currentPayload, Type nextType, CompositeSkillPayloadDef composite, int index)
    {
        if (currentPayload == null || currentPayload.GetType() == nextType) return false;
        return ConfirmChildRemoval(currentPayload, composite, index);
    }

    bool ConfirmChildRemoval(SkillPayloadDef payload, CompositeSkillPayloadDef composite, int index)
    {
        var skill = (SkillDefinition)target;
        if (!Confirm("Replace/remove '" + payload.name + "' and its embedded execution data? This supports Undo.")) return false;
        var blockers = SkillInspectorAuthoring.FindBlockingReferences(skill, payload, composite, $"steps.Array.data[{index}].payload");
        // Only the selected step binding is allowed; other references remain blockers.
        if (blockers.Count > 0)
        {
            operationError = "Execution is referenced elsewhere. Resolve these references before replacing it.\n" + string.Join("\n", blockers);
            return false;
        }
        return SkillAnimationVfxEditorWindow.PrepareInspectorEdit(skill);
    }
}
#endif
