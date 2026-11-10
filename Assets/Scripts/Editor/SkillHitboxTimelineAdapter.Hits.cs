#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    static PrefabHitboxSkillPayloadDef.HitboxStep StepFor(SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        int index = draft.startIds.IndexOf(id);
        return index >= 0 && index < draft.steps.Count ? draft.steps[index] : null;
    }

    void SelectWindow(SkillHitboxAuthoringSession session, string id)
    {
        SelectHit(session, id, true);
    }

    internal void AddHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, float time)
    {
        if (session == null || !session.payloads.Contains(draft)) return;
        float start = Mathf.Min(time, .998f), end = Mathf.Min(1, start + .1f);
        if (!session.CanAddWindow(draft, start, end, out var reason))
        {
            EditorWindow.focusedWindow?.ShowNotification(new GUIContent(reason), 6);
            Repaint?.Invoke(); return;
        }
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        var before = session.markers.Select(m => m.id).ToArray();
        session.AddWindow(draft, start, end);
        // AddWindow also creates steps for payloads sharing these event names.
        // Give every new step its own geometry instead of reusing the selection.
        foreach (var affected in session.SharedTimingPayloads(draft))
        {
            var group = new SkillHitboxLayoutData.HitBoxGroupData { GroupKey = UniqueKey(affected), Anchor = SkillHitboxLayoutData.AnchorSpace.CasterRoot };
            group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { LocalPosition = new Vector3(0, 1, 1) });
            var groups = affected.hitboxLayout.Groups.ToList(); groups.Add(group); affected.hitboxLayout.ReplaceGroups(groups);
            string newId = session.markers.First(m => !before.Contains(m.id) && m.name == affected.source.HitboxStartEventName).id;
            ToggleWindowGroup(session, affected, newId, group.GroupKey);
            if (affected == draft) { GroupIndex = groups.Count - 1; ShapeIndex = 0; }
        }
        string id = session.markers.First(m => !before.Contains(m.id) && m.name == draft.source.HitboxStartEventName).id;
        Undo.CollapseUndoOperations(undo);
        PayloadIndex = session.payloads.IndexOf(draft);
        Workspace.groupExpanded = Workspace.shapeExpanded = true;
        SelectWindow(session, id);
    }

    void DuplicateHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        if (session == null || !session.payloads.Contains(draft)) return;
        var window = session.Windows(draft).Find(w => w.Start.id == id);
        if (window.Start == null) return;
        Undo.IncrementCurrentGroup();
        string copy = session.DuplicateWindow(window);
        if (copy != null) SelectWindow(session, copy);
    }

    void DeleteHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        if (session == null || !session.payloads.Contains(draft)) return;
        var windows = session.Windows(draft);
        int index = windows.FindIndex(w => w.Start.id == id);
        if (index < 0) return;
        EndTimelineDrag(); Undo.IncrementCurrentGroup(); session.RemoveWindow(windows[index]);
        windows = session.Windows(draft);
        SelectWindow(session, windows.Count > 0 ? windows[Mathf.Min(index, windows.Count - 1)].Start.id : null);
    }

    internal bool HandleHitDelete(SkillHitboxAuthoringSession session, Event current, bool focused, bool editingText)
    {
        if (!focused || editingText || IsDragging) return false;
        bool key = current.type == EventType.KeyDown && (current.keyCode == KeyCode.Delete || current.keyCode == KeyCode.Backspace);
        bool command = (current.type == EventType.ValidateCommand || current.type == EventType.ExecuteCommand) &&
            (current.commandName == "Delete" || current.commandName == "SoftDelete");
        var draft = Selected(session);
        if ((!key && !command) || draft == null || !session.Windows(draft).Any(w => w.Start.id == selectedWindow)) return false;
        if (current.type != EventType.ValidateCommand) DeleteHit(session, draft, selectedWindow);
        current.Use(); return true;
    }

    internal GenericMenu CreateHitMenu(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        var menu = new GenericMenu();
        var window = session.Windows(draft).Find(w => w.Start.id == id);
        if (window.Start == null) return menu;
        menu.AddItem(new GUIContent("Copy Hit"), false, () => CopyHit(session, draft, id));
        AddPasteHitItem(menu, session, draft, CurrentTime?.Invoke() ?? 0, "Paste Hit at Playhead");
        if (session.TryDuplicatePlacement(window, out _))
            menu.AddItem(new GUIContent("Copy as New Hit"), false, () => CopyAsNewHit(session, draft, id));
        else menu.AddDisabledItem(new GUIContent("Copy as New Hit (no free space or invalid timing)"));
        menu.AddSeparator("");
        AddPasteGroupItem(menu, session, draft, id);
        menu.AddSeparator("");
        if (session.TryDuplicatePlacement(window, out _))
            menu.AddItem(new GUIContent("Duplicate Hit"), false, () => DuplicateHit(session, draft, id));
        else menu.AddDisabledItem(new GUIContent("Duplicate Hit (no free space or invalid timing)"));
        menu.AddItem(new GUIContent("Delete Hit"), false, () => DeleteHit(session, draft, id));
        menu.AddSeparator("");
        AddWindowGroupItems(menu, "Assign Groups/", session, draft, id);
        menu.AddSeparator("");
        menu.AddDisabledItem(new GUIContent("Shared timing affects: " + session.AffectedBy(window)));
        return menu;
    }

    void AddWindowGroupItems(GenericMenu menu, string prefix, SkillHitboxAuthoringSession session,
        SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        var step = StepFor(draft, id);
        foreach (var group in draft.hitboxLayout.Groups.Where(g => g != null))
        {
            string key = group.GroupKey;
            menu.AddItem(new GUIContent(prefix + key), step != null && step.GroupKeys.Contains(key), () =>
            { ToggleWindowGroup(session, draft, id, key); Repaint?.Invoke(); SceneView.RepaintAll(); });
        }
        if (draft.hitboxLayout.Groups.Count == 0) menu.AddDisabledItem(new GUIContent(prefix + "Create a group first"));
    }

    SerializedProperty SerializedStep(SerializedObject so, SkillHitboxAuthoringSession session,
        SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        int index = draft.startIds.IndexOf(id);
        return index >= 0 && index < draft.steps.Count ? so.FindProperty("payloads")
            .GetArrayElementAtIndex(session.payloads.IndexOf(draft)).FindPropertyRelative("steps").GetArrayElementAtIndex(index) : null;
    }

    internal void DrawImpactVfxForStart(SkillHitboxAuthoringSession session, string startId, SetAnimationVfxData target = null)
    {
        if (session == null) return;
        var drafts = session.payloads.Where(p => p.startIds.Contains(startId)).ToArray();
        using var so = new SerializedObject(session);
        so.Update();
        foreach (var draft in drafts)
        {
            var step = SerializedStep(so, session, draft, startId);
            if (step == null) continue;
            if (drafts.Length > 1) GUILayout.Label(draft.source.name, EditorStyles.boldLabel);
            DrawHitFeedbackSettings(step, Workspace.DetailsFor(draft.source, startId), target);
        }
        if (so.ApplyModifiedProperties()) Repaint?.Invoke();
    }

    internal Rect CameraShakeToggleRect { get; private set; }

    bool DrawHitCategory(bool expanded, string label, string rectKey)
    {
        bool next = EditorGUILayout.Foldout(expanded, label, true, EditorStyles.foldoutHeader);
        Remember(rectKey);
        return next;
    }

    void DrawHitFeedbackSettings(SerializedProperty step, SkillHitboxWorkspaceState.HitDetails state, SetAnimationVfxData target)
    {
        state.impactVfx = DrawHitCategory(state.impactVfx, "On Damage / Impact VFX", "hitImpactVfx");
        if (state.impactVfx) DrawImpactVfxSettings(step);
        bool enabled = CameraShakeAuthoringGUI.IsEnabled(step.FindPropertyRelative("cameraShakeStrength"), step.FindPropertyRelative("cameraShakeDisabled"));
        state.cameraShake = DrawHitCategory(state.cameraShake, "Camera Shake (" + (enabled ? "On" : "Off") + ")", "hitCameraShake");
        if (Event.current.type == EventType.Repaint) CameraShakeToggleRect = default;
        if (state.cameraShake) DrawCameraShakeSettings(step, target);
        state.hitLag = DrawHitCategory(state.hitLag, "Hit Lag (" + (step.FindPropertyRelative("hitLagEnabled").boolValue ? "On" : "Off") + ")", "hitLag");
        if (state.hitLag) HitLagAuthoringGUI.Draw(step, () => PreviewHitLag?.Invoke(step.propertyPath));
    }

    internal Action<string> PreviewHitLag;

    void DrawCameraShakeSettings(SerializedProperty step, SetAnimationVfxData target)
    {
        var rect = CameraShakeAuthoringGUI.DrawLayout(step.FindPropertyRelative("cameraShakeStrength"),
            step.FindPropertyRelative("cameraShakeDuration"), step.FindPropertyRelative("cameraShakeDisabled"),
            step.FindPropertyRelative("cameraShakeFrequency"), step.FindPropertyRelative("cameraShakeStrengthMode"),
            step.FindPropertyRelative("cameraShakeStrengthCurve"), "Camera Shake Strength", "Shake Duration (s)", target);
        if (Event.current.type == EventType.Repaint)
            CameraShakeToggleRect = new Rect(GUIUtility.GUIToScreenPoint(rect.position), rect.size);
    }

    static void DrawImpactVfxSettings(SerializedProperty step)
    {
        var settings = step.FindPropertyRelative("impactVfx");
        if (settings == null) return;
        GUILayout.Label("Spawns at the contact point only when this Hit successfully applies damage.", EditorStyles.wordWrappedMiniLabel);
        var prefab = settings.FindPropertyRelative("prefab");
        var scale = settings.FindPropertyRelative("scale");
        var policy = settings.FindPropertyRelative("spawnPolicy");
        EditorGUI.BeginChangeCheck();
        var next = (GameObject)EditorGUILayout.ObjectField("Prefab", prefab.objectReferenceValue, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
        {
            // Older unconfigured steps serialized zero values. Make the first
            // assignment usable without changing already configured effects.
            if (prefab.objectReferenceValue == null && next != null)
            {
                if (scale.floatValue <= 0f) scale.floatValue = 1f;
                if (policy.intValue == (int)PrefabHitboxSkillPayloadDef.ImpactSpawnPolicy.Disabled)
                    policy.intValue = (int)PrefabHitboxSkillPayloadDef.ImpactSpawnPolicy.EveryHit;
            }
            prefab.objectReferenceValue = next;
        }
        EditorGUILayout.PropertyField(scale, new GUIContent("Scale"));
        EditorGUILayout.PropertyField(policy, new GUIContent("Spawn Policy",
            "Every Hit: every successful damage application. First Hit Per Step: only the first successful hit across all targets in this activation. Disabled: no impact effect."));
        if (prefab.objectReferenceValue != null && policy.intValue == (int)PrefabHitboxSkillPayloadDef.ImpactSpawnPolicy.Disabled)
            EditorGUILayout.HelpBox("Impact VFX is disabled by Spawn Policy.", MessageType.Info);
    }

    void DrawHitSummary(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        var so = new SerializedObject(session); var step = SerializedStep(so, session, draft, id);
        if (step == null) return;
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Damage ×", GUILayout.Width(65));
            EditorGUILayout.PropertyField(step.FindPropertyRelative("damageMultiplier"), GUIContent.none, GUILayout.Width(65));
            GUILayout.Space(12);
            var enabled = step.FindPropertyRelative("overrideKnockback");
            enabled.boolValue = GUILayout.Toggle(enabled.boolValue, "Override Knockback", GUILayout.Width(150));
            if (enabled.boolValue)
            {
                GUILayout.Label("Distance", GUILayout.Width(52));
                EditorGUILayout.PropertyField(step.FindPropertyRelative("knockbackDistance"), GUIContent.none, GUILayout.Width(65));
                GUILayout.Label("Duration (s)", GUILayout.Width(72));
                EditorGUILayout.PropertyField(step.FindPropertyRelative("knockbackDuration"), GUIContent.none, GUILayout.Width(65));
            }
            else GUILayout.Label("No Hit knockback", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            showHitDetails = GUILayout.Toggle(showHitDetails, "More settings", EditorStyles.miniButton, GUILayout.Width(100));
        }
        so.ApplyModifiedProperties();
    }

    void DrawHitDetails(SkillHitboxAuthoringSession session)
    {
        if (!showHitDetails) return;
        using var so = new SerializedObject(session);
        DrawHitDetailsProperties(session, so);
    }

    void DrawHitDetailsProperties(SkillHitboxAuthoringSession session, SerializedObject so)
    {
        var draft = Selected(session); if (draft == null) return;
        var step = SerializedStep(so, session, draft, selectedWindow);
        if (step == null) return;
        GUILayout.Label(new GUIContent("SELECTED HIT · " + draft.source.name, draft.source.name), EditorStyles.boldLabel, GUILayout.MinWidth(0));
        EditorGUILayout.PropertyField(step.FindPropertyRelative("hitPolicy"));
        EditorGUILayout.PropertyField(step.FindPropertyRelative("clearHitCacheOnEnter"));
        GUILayout.Label("These values apply only to this payload's selected Hit.", EditorStyles.wordWrappedMiniLabel);
        so.ApplyModifiedProperties(); GUILayout.Space(12);
    }
}
#endif
