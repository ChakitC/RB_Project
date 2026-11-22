#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    bool allParrySelected;
    int allParryHandle;
    float allParryCycleOffset;
    Rect parryImpactToggleRect;

    static SkillAnimationPhase ParryPhase(IAnimationVfxTimelineSource source) => source?.EntryId == SkillTargetRushSettings.StartEntry
        ? SkillAnimationPhase.Start : source?.EntryId == SkillTargetRushSettings.LoopEntry ? SkillAnimationPhase.Loop : SkillAnimationPhase.Hit;

    static string ParryEntry(SkillAnimationPhase phase) => phase == SkillAnimationPhase.Start ? SkillTargetRushSettings.StartEntry :
        phase == SkillAnimationPhase.Loop ? SkillTargetRushSettings.LoopEntry : "main";

    void AddAllParryAtPlayhead()
    {
        var segment = AllSequence().At(allSeconds);
        if (segment == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        EnsureParrySession(segment.Source);
        float time = ClampAllMarkerTime(segment.Source, SnapTime(segment.Source, segment.PoseTime(allSeconds), .999f));
        if (parrySession.IsEnabled && parrySession.Contains(time))
            parrySession.selectedWindow = Enumerable.Range(0, parrySession.WindowCount).First(i => parrySession.MatchesPhase(i) &&
                time >= parrySession.StartAt(i) && time <= parrySession.EndAt(i));
        else
        {
            Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
            if (!parrySession.IsEnabled)
                EnableParryAt(time, Mathf.Min(.15f, segment.End - time));
            else parrySession.AddWindow(time);
            Undo.CollapseUndoOperations(group);
        }
        SelectAllParry(segment.Id, parrySession.selectedWindow, 0, 0f);
        UpdateAuthoringDirtyState();
    }

    void EnableParryAt(float time, float duration)
    {
        bool preserve = parrySession.skill.UsesTargetRush &&
            (parrySession.WindowCount > 1 || parrySession.skill.ParrySettings.HasMultipleWindowData);
        parrySession.AddParry();
        if (!preserve)
        {
            parrySession.selectedWindow = 0;
            parrySession.SetRange(0, time, Mathf.Min(1f, time + duration));
        }
        else if (parrySession.Contains(time))
            parrySession.selectedWindow = Enumerable.Range(0, parrySession.WindowCount).First(i =>
                parrySession.MatchesPhase(i) && time >= parrySession.StartAt(i) && time <= parrySession.EndAt(i));
        else parrySession.AddWindow(time);
    }

    void SelectAllParry(string entry, int window, int handle, float cycleOffset)
    {
        EndAllMarkerDrag(); PausePreview();
        allSelectedEntry = entry; allParrySelected = true;
        selectedEventId = null; selectedAudioCue = -1; selectedLaneIndex = -1;
        parrySession.selectedWindow = window; allParryHandle = handle; allParryCycleOffset = cycleOffset;
        var segment = AllSelectedSegment();
        parrySession.activePhase = ParryPhase(segment.Source);
        if (handle == 2) segment = AllSequence().Segments.First(s => ParryPhase(s.Source) == parrySession.windows[window].ImpactPhase);
        float time = handle == 0 ? parrySession.StartAt(window) : handle == 1 ? parrySession.EndAt(window) : parrySession.windows[window].impactNormalized;
        ScrubAll(segment.MarkerTime(time) + cycleOffset);
        Repaint();
    }

    void MoveAllParryImpact(float seconds)
    {
        int index = parrySession.selectedWindow;
        if (index < 0 || index >= parrySession.WindowCount) return;
        var sequence = AllSequence();
        var owner = AllSelectedSegment();
        var window = parrySession.windows[index];
        var segment = owner;
        var nextPhase = window.phase == SkillAnimationPhase.Start ? SkillAnimationPhase.Loop : SkillAnimationPhase.Hit;
        if (nextPhase != window.phase && parrySession.CanSetImpactPhase(index, nextPhase))
        {
            var next = sequence.Segments.First(s => ParryPhase(s.Source) == nextPhase);
            if (seconds >= next.Offset) { segment = next; allParryCycleOffset = 0f; }
            if (window.phase == SkillAnimationPhase.Start) allParryCycleOffset = 0f;
        }
        float time = SnapTime(segment.Source, segment.MediaTime(seconds - allParryCycleOffset), .999f);
        parrySession.SetImpactLocation(index, ParryPhase(segment.Source), time);
        ScrubAll(segment.MarkerTime(window.impactNormalized) + allParryCycleOffset);
        UpdateAuthoringDirtyState();
    }

    void MoveAllParryMarker(TargetRushTimelineSequence.Segment segment, float time)
    {
        int index = parrySession.selectedWindow;
        if (index < 0 || index >= parrySession.WindowCount) return;
        var window = parrySession.windows[index];
        if (allParryHandle == 2)
            parrySession.SetImpact(index, true, Mathf.Clamp(time, parrySession.ImpactMinimum(index), parrySession.ImpactLimit(index)));
        else
        {
            float from = parrySession.StartAt(index), to = parrySession.EndAt(index);
            if (allParryHandle == 0) from = Mathf.Min(time, to);
            else to = Mathf.Max(from, window.useImpactMarker && window.ImpactPhase == window.phase ? Mathf.Min(time, window.impactNormalized) : time);
            parrySession.SetRange(index, from, to);
        }
        ScrubAll(segment.MarkerTime(time) + allParryCycleOffset);
        UpdateAuthoringDirtyState();
    }

    void DrawAllParryMarkers(TargetRushTimelineSequence.Segment segment, Func<float, float> x)
    {
        if (parrySession == null || !parrySession.IsEnabled) return;
        for (int i = 0; i < parrySession.WindowCount; i++)
        {
            var window = parrySession.windows[i];
            bool ownsRange = window.phase == ParryPhase(segment.Source);
            bool ownsImpact = window.useImpactMarker && window.ImpactPhase == ParryPhase(segment.Source);
            if (!ownsRange && !ownsImpact) continue;
            for (int cycle = 0; cycle < segment.Cycles; cycle++)
            {
                float offset = cycle * segment.Duration / segment.Cycles;
                float from = x(segment.MarkerTime(parrySession.StartAt(i)) + offset);
                float to = x(segment.MarkerTime(parrySession.EndAt(i)) + offset);
                float top = RulerHeight + 7 * TrackHeight;
                if (ownsRange) EditorGUI.DrawRect(new Rect(from, top + 9, Mathf.Max(1, to - from), 22), new Color(.17f, .36f, .45f));
                for (int handle = 0; handle < 3; handle++)
                {
                    if (handle < 2 ? !ownsRange : !ownsImpact || (window.DefersImpactToLoop && cycle > 0)) continue;
                    float center = handle == 0 ? from : handle == 1 ? to : x(segment.MarkerTime(window.impactNormalized) + offset);
                    Rect marker = new(center - 4, top + (handle == 2 ? 1 : 12), 8, handle == 2 ? 9 : 22);
                    bool selected = allParrySelected && parrySession.selectedWindow == i && allParryHandle == handle;
                    if (selected) EditorGUI.DrawRect(new Rect(marker.x - 2, marker.y - 2, marker.width + 4, marker.height + 4), Color.white);
                    EditorGUI.DrawRect(marker, handle == 0 ? Color.cyan : handle == 1 ? new Color(1, .7f, .25f) : new Color(1, .35f, .65f));
                    GUI.Label(new Rect(marker.xMax + 2, marker.y, 100, 18), new GUIContent(handle == 0 ? "Open" : handle == 1 ? "Close" : window.HasCrossPhaseImpact ? window.phase + " → Impact" : "Impact", window.phase + " Parry " + (i + 1)), EditorStyles.miniLabel);
                    EditorGUIUtility.AddCursorRect(marker, MouseCursor.SlideArrow);
                    var e = Event.current;
                    if (e.type == EventType.MouseDown && e.button == 0 && MarkerHit(marker, e.mousePosition))
                    {
                        SelectAllParry(ParryEntry(window.phase), i, handle, offset);
                        if (!EditorApplication.isPlayingOrWillChangePlaymode)
                        {
                            BeginAllMarkerDrag(); GUIUtility.hotControl = allMarkerControl;
                            allMarkerMouseDown = e.mousePosition; allMarkerGrabOffset = e.mousePosition.x - center;
                        }
                        GUIUtility.keyboardControl = 0; e.Use();
                    }
                }
            }
        }
    }

    void DrawParryWindowDetails(IAnimationVfxTimelineSource source)
    {
        if (parrySession == null) return;
        bool isRush = parrySession.skill != null && parrySession.skill.UsesTargetRush;
        parrySession.activePhase = ParryPhase(source);
        using var disabled = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
        GUILayout.Label("Parry Window", EditorStyles.boldLabel);
        var indices = Enumerable.Range(0, parrySession.WindowCount).Where(i => parrySession.MatchesPhase(i) ||
            (parrySession.windows[i].useImpactMarker && parrySession.windows[i].ImpactPhase == ParryPhase(source))).ToArray();
        if (indices.Length == 0) { EditorGUILayout.HelpBox("No Parry window in this phase. Add one at the playhead.", MessageType.Info); return; }
        int selected = Mathf.Max(0, Array.IndexOf(indices, parrySession.selectedWindow));
        selected = EditorGUILayout.Popup("Window", selected, indices.Select(i => "Window " + (i + 1)).ToArray());
        int index = parrySession.selectedWindow = indices[selected];
        var window = parrySession.windows[index];
        EditorGUI.BeginChangeCheck();
        float commandDistance = EditorGUILayout.FloatField(new GUIContent("Max Parry Distance (m)",
            "Planar distance from the attacker root to the targeted Player root. 0 = unlimited. Checked before accepting a command; does not change approach stand-off."), window.maxCommandDistance);
        if (EditorGUI.EndChangeCheck())
        { parrySession.SetCommandDistance(index, commandDistance); UpdateAuthoringDirtyState(); }
        if (window.maxCommandDistance == 0f) EditorGUILayout.LabelField("Command distance", "Unlimited");
        var ownerSource = timelineDraft?.Source(ParryEntry(window.phase)) ?? source;
        GUILayout.Label(isRush ? window.phase + " · Open" : "Open"); float from = DrawTimeFields(parrySession.StartAt(index), GetClip(ownerSource));
        GUILayout.Label(isRush ? window.phase + " · Close" : "Close"); float to = DrawTimeFields(parrySession.EndAt(index), GetClip(ownerSource));
        if (from != parrySession.StartAt(index) || to != parrySession.EndAt(index))
        { PausePreview(); parrySession.SetRange(index, Mathf.Clamp01(from), Mathf.Clamp01(to)); }
        EditorGUI.BeginChangeCheck();
        var mode = isRush
            ? (DefensiveParryMode)EditorGUILayout.Popup("Mode", (int)parrySession.mode, new[] { "Contact", "Timed Approach" })
            : (DefensiveParryMode)EditorGUILayout.EnumPopup("Mode", parrySession.mode);
        if (EditorGUI.EndChangeCheck()) parrySession.SetMode(mode);
        if (parrySession.mode == DefensiveParryMode.Projectile)
        {
            EditorGUILayout.HelpBox("Impact on projectile contact. The first guarded shot disperses.", MessageType.Info);
            return;
        }
        DrawCustomParryPosition(index);
        DrawRushParryTiming(ownerSource, index);
        EditorGUI.BeginChangeCheck();
        var outcome = (DefensiveParryOutcome)EditorGUILayout.EnumPopup("On success", window.onSuccess);
        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(parrySession, "Edit Parry Outcome"); window.onSuccess = outcome; }
        if (DefensiveParryApproachPopup.DrawWindowTiming(parrySession, index))
        { PausePreview(); UpdateAuthoringDirtyState(); }
        if (parrySession.mode != DefensiveParryMode.Contact)
        {
            bool impact = EditorGUILayout.Toggle("Use Impact marker", window.useImpactMarker);
            if (Event.current.type == EventType.Repaint)
            {
                parryImpactToggleRect = LastControlWindowRect();
                parryImpactToggleRect.xMin += EditorGUIUtility.labelWidth;
                parryImpactToggleRect.width = 16f;
            }
            if (impact)
            {
                var next = window.phase == SkillAnimationPhase.Start ? SkillAnimationPhase.Loop : SkillAnimationPhase.Hit;
                bool canDefer = next != window.phase && parrySession.CanSetImpactPhase(index, next);
                var choices = canDefer ? new[] { window.phase.ToString(), next.ToString() } : new[] { window.phase.ToString() };
                EditorGUI.BeginChangeCheck();
                int phase = EditorGUILayout.Popup("Impact Phase", canDefer && window.HasCrossPhaseImpact ? 1 : 0, choices);
                if (EditorGUI.EndChangeCheck())
                    parrySession.SetImpactLocation(index, phase == 1 ? next : window.phase, window.impactNormalized);
                if (window.DefersImpactToLoop) EditorGUILayout.HelpBox("Accept in Start, finish Start, then Impact in the first Loop cycle.", MessageType.Info);
                if (window.DefersImpactToHit) EditorGUILayout.HelpBox("Accept in Loop, blend into Hit from its current pre-blend time, and reach Impact at the end of the guard approach.", MessageType.Info);
            }
            var impactSource = timelineDraft?.Source(ParryEntry(window.ImpactPhase)) ?? source;
            float initialTime = window.impactNormalized;
            if (impact && !window.useImpactMarker && (!float.IsFinite(initialTime) ||
                initialTime < parrySession.ImpactMinimum(index) || initialTime > parrySession.ImpactLimit(index)))
                initialTime = parrySession.ImpactMinimum(index);
            float time = impact ? DrawTimeFields(initialTime, GetClip(impactSource)) : window.impactNormalized;
            if (impact != window.useImpactMarker || time != window.impactNormalized) parrySession.SetImpact(index, impact, time);
            string settingsLabel = parrySession.mode == DefensiveParryMode.Cooperative ? "Cooperative Settings..." : "Timed Approach Settings...";
            if (GUILayout.Button(settingsLabel)) DefensiveParryApproachPopup.Show(parrySession, Repaint);
        }
        if (GUILayout.Button("More Parry Settings / Hitbox Steps"))
        { var menu = new GenericMenu(); AddParryContextItems(menu, ownerSource, parrySession.StartAt(index), false); menu.ShowAsContext(); }
        if (GUILayout.Button("Remove Window"))
        {
            if (parrySession.WindowCount == 1) parrySession.DisableParry(); else parrySession.RemoveWindow(index);
            allParrySelected = false;
        }
        if (parrySession.ValidationError != null) EditorGUILayout.HelpBox(parrySession.ValidationError, MessageType.Warning);
        if (isRush)
            EditorGUILayout.HelpBox("Loop windows repeat each cycle; a successful window is consumed for this cast. Start/Loop can use body contact or Timed Approach without releasing damage.", MessageType.Info);
    }
}
#endif
