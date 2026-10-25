#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    [SerializeField] DefensiveParryTimelineSession parrySession;
    [SerializeField] ScriptableObject parrySourceAsset;
    [SerializeField] string parrySourceEntry;
    int parryDragControl;
    int parryUndoGroup;
    bool parryDragEnd;
    bool parryDragImpact;
    Vector2 parryMouseDown;
    bool parryDidDrag;

    void UpdateAuthoringDirtyState() => hasUnsavedChanges = HasPendingAuthoringChanges();

    void ReleaseParrySession()
    {
        EndParryDrag();
        if (parrySession != null) DestroyImmediate(parrySession);
        parrySession = null;
        parrySourceAsset = null; parrySourceEntry = null;
        UpdateAuthoringDirtyState();
    }

    bool ConfirmParryDraft()
    {
        if (parrySession != null && parrySession.IsDirty)
        {
            int choice = EditorUtility.DisplayDialogComplex("Unsaved Parry Window",
                "Save this Skill's Parry Window to " + (parrySession.skill != null ? parrySession.skill.name : "the Skill") + "?",
                "Save", "Cancel", "Discard");
            if (choice == 1 || (choice == 0 && !SaveParryDraft())) return false;
        }
        ReleaseParrySession();
        return true;
    }

    void GuardExternalParrySourceChange()
    {
        if (parrySession == null || authoringTarget == null ||
            (authoringTarget.TimelineSourceAsset == parrySourceAsset && authoringTarget.TimelineEntryId == parrySourceEntry)) return;
        StopPreview(true);
        var oldAsset = parrySourceAsset;
        string oldEntry = parrySourceEntry;
        if (!ConfirmParryDraft()) authoringTarget.SetTimelineSource(oldAsset, oldEntry);
    }

    void EnsureParrySession(IAnimationVfxTimelineSource source)
    {
        if (source == null && parrySession != null) return;
        var skill = source?.SourceAsset as SkillDefinition;
        if (parrySession != null && parrySession.skill != skill && !ConfirmParryDraft()) return;
        if (parrySession == null && skill != null)
        {
            parrySession = DefensiveParryTimelineSession.Create(skill);
            parrySourceAsset = authoringTarget.TimelineSourceAsset;
            parrySourceEntry = authoringTarget.TimelineEntryId;
        }
    }

    bool IsParryMainSource(IAnimationVfxTimelineSource source) => parrySession != null &&
        source?.SourceAsset == parrySession.skill && source.EntryId != "cutscene" &&
        !(source is IAnimationVfxTimelineMultiMode mode && mode.IsSecondaryMode);

    bool ShowParryTrack(IAnimationVfxTimelineSource source) => IsParryMainSource(source) && parrySession.IsEnabled;

    void AddParryContextItems(GenericMenu menu, IAnimationVfxTimelineSource source, float time, bool clickInCutscene)
    {
        time = SnapTime(source, time);
        if (!IsParryMainSource(source) || clickInCutscene)
        {
            menu.AddDisabledItem(new GUIContent("Parry/Main Skill only"));
            return;
        }
        if (Application.isPlaying)
        {
            menu.AddDisabledItem(new GUIContent("Parry/Exit Play Mode to edit"));
            return;
        }
        var draft = parrySession;
        bool CanEdit() => draft != null && parrySession == draft && !Application.isPlaying && IsParryMainSource(GetSource());
        void AddSaveCommands()
        {
            menu.AddSeparator("Parry/");
            if (draft.HasConflict)
                menu.AddDisabledItem(new GUIContent("Parry/Settings changed - Revert to reload"));
            if (draft.ValidationError != null)
                menu.AddDisabledItem(new GUIContent("Parry/" + draft.ValidationError));
            if (draft.IsEnabled)
            {
                foreach (DefensiveParryMode mode in System.Enum.GetValues(typeof(DefensiveParryMode)))
                {
                    var value = mode;
                    string label = value == DefensiveParryMode.Contact ? "Contact" : value == DefensiveParryMode.Cooperative ? "Cooperative" : "Timed Approach";
                    menu.AddItem(new GUIContent("Parry/Mode/" + label), draft.mode == value, () =>
                    { if (CanEdit()) { EndParryDrag(); draft.SetMode(value); UpdateAuthoringDirtyState(); Repaint(); } });
                }
                if (draft.mode != DefensiveParryMode.Contact)
                    menu.AddItem(new GUIContent("Parry/Timed Approach Settings..."), false, () =>
                    { if (CanEdit()) DefensiveParryApproachPopup.Show(draft, () => { UpdateAuthoringDirtyState(); Repaint(); }); });
                menu.AddItem(new GUIContent("Parry/Disable Parry"), false, () =>
                { if (CanEdit()) { EndParryDrag(); draft.DisableParry(); UpdateAuthoringDirtyState(); Repaint(); } });
            }
            if (draft.IsDirty)
                menu.AddItem(new GUIContent("Parry/Save All Changes"), false, () => { if (CanEdit()) SaveParryDraft(); });
            else menu.AddDisabledItem(new GUIContent("Parry/Save All Changes"));
            menu.AddItem(new GUIContent("Parry/Revert Parry"), false, () =>
            { if (CanEdit()) { EndParryDrag(); draft.Reload(); UpdateAuthoringDirtyState(); Repaint(); } });
        }
        if (!draft.IsEnabled)
        {
            menu.AddItem(new GUIContent("Parry/Add Parry Window Here"), false, () =>
            {
                if (!CanEdit() || draft.IsEnabled) return;
                float duration = Mathf.Max(0f, draft.end - draft.start);
                draft.AddParry();
                SetParryWindow(time, Mathf.Min(1f, time + duration));
            });
            AddSaveCommands();
            return;
        }
        if (!draft.Contains(time))
        {
            AddParryImpactContextItems(menu, draft, time, CanEdit);
            menu.AddItem(new GUIContent("Parry/Add Parry Window Here"), false, () =>
            { if (CanEdit()) { EndParryDrag(); draft.AddWindow(time); UpdateAuthoringDirtyState(); Repaint(); } });
            AddSaveCommands();
            return;
        }
        // Context actions target only the window under the cursor.
        for (int i = 0; i < draft.WindowCount; i++)
            if (time >= draft.StartAt(i) && time <= draft.EndAt(i)) { draft.selectedWindow = i; break; }
        int selected = Mathf.Clamp(draft.selectedWindow, 0, draft.WindowCount - 1);
        var window = draft.windows[selected];
        AddParryImpactContextItems(menu, draft, time, CanEdit);
        if (time <= draft.EndAt(selected))
            menu.AddItem(new GUIContent("Parry/Set Parry Open Here"), false, () =>
            { if (CanEdit() && time <= draft.EndAt(selected)) SetParryWindow(time, draft.EndAt(selected)); });
        else menu.AddDisabledItem(new GUIContent("Parry/Set Parry Open Here", "Open must be before or at Close."));
        if (time >= draft.StartAt(selected))
            menu.AddItem(new GUIContent("Parry/Set Parry Close Here"), false, () =>
            { if (CanEdit() && time >= draft.StartAt(selected)) SetParryWindow(draft.StartAt(selected), time); });
        else menu.AddDisabledItem(new GUIContent("Parry/Set Parry Close Here", "Close must be after or at Open."));
        menu.AddSeparator("Parry/");
        foreach (DefensiveParryOutcome outcome in System.Enum.GetValues(typeof(DefensiveParryOutcome)))
        {
            var value = outcome;
            string label = value == DefensiveParryOutcome.ContinueSkill ? "Continue Skill" : "Interrupt Skill";
            if (draft.mode == DefensiveParryMode.Cooperative && value == DefensiveParryOutcome.ContinueSkill)
            { menu.AddDisabledItem(new GUIContent("Parry/On Success/Continue Skill (unavailable for Cooperative)")); continue; }
            menu.AddItem(new GUIContent("Parry/On Success/" + label), window.onSuccess == value, () =>
            {
                if (!CanEdit() || !draft.windows.Contains(window)) return;
                Undo.RecordObject(draft, "Edit Parry Outcome"); window.onSuccess = value;
                UpdateAuthoringDirtyState(); Repaint();
            });
        }
        // Include existing bindings as well, so stale step indices can be removed here.
        var stepIndices = new System.Collections.Generic.SortedSet<int>();
        foreach (var payload in SkillHitboxAuthoringSession.FindPayloads(draft.skill.payload))
            for (int i = 0; payload.Steps != null && i < payload.Steps.Count; i++) stepIndices.Add(i);
        if (window.hitboxSteps != null) foreach (int step in window.hitboxSteps) stepIndices.Add(step);
        foreach (int step in stepIndices)
        {
            int index = step;
            bool bound = window.AllowsStep(index);
            menu.AddItem(new GUIContent($"Parry/Hitbox Steps/Step {index}"), bound, () =>
            {
                if (!CanEdit() || !draft.windows.Contains(window)) return;
                Undo.RecordObject(draft, "Edit Parry Hitbox Steps");
                var steps = new System.Collections.Generic.List<int>(window.hitboxSteps ?? System.Array.Empty<int>());
                if (steps.Contains(index)) steps.RemoveAll(s => s == index); else steps.Add(index);
                steps.Sort(); window.hitboxSteps = steps.ToArray();
                UpdateAuthoringDirtyState(); Repaint();
            });
        }
        if (stepIndices.Count == 0) menu.AddDisabledItem(new GUIContent("Parry/Hitbox Steps/No hitbox steps authored"));
        if (draft.WindowCount > 1)
            menu.AddItem(new GUIContent($"Parry/Remove Window {selected + 1}"), false, () =>
            {
                if (!CanEdit() || !draft.windows.Contains(window)) return;
                EndParryDrag(); draft.RemoveWindow(draft.windows.IndexOf(window));
                UpdateAuthoringDirtyState(); Repaint();
            });
        else menu.AddDisabledItem(new GUIContent("Parry/Remove Window (keep at least one)"));
        AddSaveCommands();
    }

    void AddParryImpactContextItems(GenericMenu menu, DefensiveParryTimelineSession draft, float time, System.Func<bool> canEdit)
    {
        for (int i = 0; i < draft.WindowCount; i++)
        {
            int index = i;
            string path = $"Parry/Impact/Window {i + 1}/";
            if (draft.mode != DefensiveParryMode.Contact && time >= draft.EndAt(i) && time <= draft.ImpactLimit(i))
                menu.AddItem(new GUIContent(path + "Set Impact Here"), false, () =>
                {
                    if (!canEdit() || index >= draft.WindowCount) return;
                    EndParryDrag(); draft.SetImpact(index, true, time);
                    UpdateAuthoringDirtyState(); Repaint();
                });
            else menu.AddDisabledItem(new GUIContent(path + "Set Impact Here",
                "Requires Timed Approach or Cooperative. Place at/after Close, before the next window and clip end."));
            if (draft.windows[i].useImpactMarker)
                menu.AddItem(new GUIContent(path + "Remove Impact (use default timing)"), false, () =>
                {
                    if (!canEdit() || index >= draft.WindowCount) return;
                    EndParryDrag(); draft.SetImpact(index, false, draft.windows[index].impactNormalized);
                    UpdateAuthoringDirtyState(); Repaint();
                });
        }
    }

    bool SaveParryDraft() { return SaveAllWithDialog(); }

    void SetParryWindow(float start, float end)
    {
        parrySession.SetRange(parrySession.selectedWindow, start, end);
        UpdateAuthoringDirtyState(); Repaint();
    }

    void EndParryDrag()
    {
        if (parryDragControl == 0) return;
        if (GUIUtility.hotControl == parryDragControl) GUIUtility.hotControl = 0;
        Undo.CollapseUndoOperations(parryUndoGroup);
        parryDragControl = 0;
    }

    void DrawParryRange(Rect area, IAnimationVfxTimelineSource source)
    {
        if (!ShowParryTrack(source)) return;
        int track = FindTrack(TrackKind.Parry);
        if (track < 0) return;
        Rect row = GetTrackContentRect(area, track);
        if (parrySession.ValidationError != null)
        {
            EndParryDrag();
            GUI.Label(row, new GUIContent("Invalid Parry window - right-click > Parry to edit or Revert.", parrySession.ValidationError), EditorStyles.miniLabel);
            return;
        }
        for (int i = 0; i < parrySession.WindowCount; i++)
        {
            Rect start = GetMarkerRect(row, parrySession.StartAt(i));
            Rect end = GetMarkerRect(row, parrySession.EndAt(i));
            var window = parrySession.windows[i];
            Rect impact = GetMarkerRect(row, window.impactNormalized);
            // Separate vertical hit areas so Impact == Close remains editable.
            if (window.useImpactMarker)
            {
                impact.height = 10f;
                start.yMin += 11f; end.yMin += 11f;
            }
            bool active = !_playheadInCutscene && normalizedTime >= parrySession.StartAt(i) && normalizedTime <= parrySession.EndAt(i);
            EditorGUI.DrawRect(Rect.MinMaxRect(start.center.x, row.y + 8, end.center.x, row.yMax - 8),
                active ? new Color(.15f, .55f, .35f) : new Color(.17f, .32f, .42f));
            DrawMarker(start, new Color(.3f, .85f, 1f), $"Parry {i + 1} Open");
            DrawMarker(end, new Color(1f, .7f, .25f), $"Parry {i + 1} Close");
            if (window.useImpactMarker)
            {
                Color impactColor = new Color(1f, .35f, .65f);
                EditorGUI.DrawRect(impact, impactColor);
                GUI.Label(new Rect(impact.xMax + 3f, impact.y - 3f, 110f, 16f),
                    new GUIContent($"Parry {i + 1} Impact", $"Impact: {window.impactNormalized:P1}"), EditorStyles.miniLabel);
                EditorGUIUtility.AddCursorRect(impact, MouseCursor.ResizeHorizontal);
            }
            EditorGUIUtility.AddCursorRect(start, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(end, MouseCursor.ResizeHorizontal);
            int control = GUIUtility.GetControlID("Parry Window".GetHashCode(), FocusType.Passive);
            var evt = Event.current;
            if (Application.isPlaying) { EndParryDrag(); return; }
            bool overImpact = window.useImpactMarker && MarkerHit(impact, evt.mousePosition);
            if (evt.type == EventType.MouseDown && evt.button == 0 && (overImpact || MarkerHit(start, evt.mousePosition) || MarkerHit(end, evt.mousePosition)))
            {
                parryDragImpact = overImpact;
                parryDragEnd = MarkerHit(end, evt.mousePosition) && (!MarkerHit(start, evt.mousePosition) || evt.mousePosition.x >= start.center.x);
                parryMouseDown = evt.mousePosition; parryDidDrag = false;
                parrySession.selectedWindow = i;
                parryDragControl = control; GUIUtility.hotControl = control;
                Undo.IncrementCurrentGroup(); parryUndoGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Drag Parry Window"); evt.Use();
            }
            if (i == parrySession.selectedWindow && parryDragControl != 0 && GUIUtility.hotControl == parryDragControl)
            {
                if (evt.type == EventType.MouseDrag)
                {
                    parryDidDrag |= (evt.mousePosition - parryMouseDown).sqrMagnitude > 16;
                    if (!parryDidDrag) { evt.Use(); continue; }
                    float time = SnapTime(source, MouseToNormalized(row, evt.mousePosition.x));
                    if (parryDragImpact)
                    {
                        parrySession.SetImpact(i, true, Mathf.Clamp(time, parrySession.EndAt(i), parrySession.ImpactLimit(i)));
                        UpdateAuthoringDirtyState(); Repaint();
                    }
                    else
                    {
                        if (parryDragEnd && window.useImpactMarker) time = Mathf.Min(time, window.impactNormalized);
                        SetParryWindow(parryDragEnd ? parrySession.StartAt(i) : Mathf.Min(time, parrySession.EndAt(i)),
                            parryDragEnd ? Mathf.Max(time, parrySession.StartAt(i)) : parrySession.EndAt(i));
                    }
                    evt.Use();
                }
                if (evt.type == EventType.MouseUp) { EndParryDrag(); evt.Use(); }
            }
        }
    }

}
#endif
