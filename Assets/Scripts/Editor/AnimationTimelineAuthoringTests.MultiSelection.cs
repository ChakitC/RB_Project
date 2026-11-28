#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    public IEnumerator TimelineBoxSelectionToolKeepsPlayhead()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out _);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        string start = "hit:" + hits.payloads[0].startIds[0];
        string end = "hit:" + hits.markers.Single(m => m.name == CombatTimelineEventName.HitEnd && Mathf.Approximately(m.time, .2f)).id;
        string[] vfx = Enumerable.Range(0, source.Transition.SerializedEvents.NormalizedTimes.Length - 1).Where(i => source.Transition.SerializedEvents.Names[i]?.name == "Vfx")
            .Select(i => draft.IdAt(source, i)).ToArray();
        string original = EditorJsonUtility.ToJson(skill), before = JsonUtility.ToJson(draft), hitBefore = JsonUtility.ToJson(hits);
        Field(window, "selectionLocked", true); Field(window, "normalizedTime", .55f);
        Field<AnimationTimelineViewport>(window, "viewport").snap = false;
        window.Show(); window.position = new Rect(40, 40, 1280, 850); window.Focus(); window.Repaint();
        yield return null; yield return null;
        var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
        Vector2 Offset() => Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        void Mouse(EventType type, Vector2 p, EventModifiers modifiers = EventModifiers.None) =>
            window.SendEvent(new Event { type = type, button = 0, mousePosition = p, modifiers = modifiers });
        void Toggle()
        {
            var point = window.BoxSelectionToggleRect.center + Offset();
            Mouse(EventType.MouseDown, point); Mouse(EventType.MouseUp, point);
        }
        Assert.That(Field<bool>(window, "boxSelectionMode"), Is.False, "Scrub remains the default tool.");
        Toggle(); window.Repaint(); yield return null; yield return null;
        Assert.That(Field<bool>(window, "boxSelectionMode"), Is.True);
        var from = new Vector2(rects[start].xMin - 16, rects[start].yMin - 3) + Offset();
        var to = new Vector2(rects[vfx[0]].xMax + 16, rects[vfx[0]].yMax + 3) + Offset();
        Mouse(EventType.MouseDown, from); Mouse(EventType.MouseDrag, to);
        window.Repaint(); yield return null; yield return null;
        Assert.That(window.BoxSelectionRect.width, Is.GreaterThan(20));
        Assert.That(window.BoxSelectionRect.height, Is.GreaterThan(20));
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.EquivalentTo(new[] { start, end, vfx[0] }));
        Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.55f));
        Mouse(EventType.MouseUp, to);
        Assert.That(GUIUtility.hotControl, Is.Zero);
        Assert.That(Field<bool>(window, "boxSelecting"), Is.False);
        var addFrom = rects[vfx[1]].min - new Vector2(16, 3) + Offset();
        var addTo = rects[vfx[1]].max + new Vector2(16, 3) + Offset();
        // Reverse-direction Ctrl box adds to the existing selection.
        Mouse(EventType.MouseDown, addTo, EventModifiers.Control);
        Mouse(EventType.MouseDrag, addFrom, EventModifiers.Control);
        Mouse(EventType.MouseUp, addFrom, EventModifiers.Control);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds").Count, Is.EqualTo(4));
        Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.55f));
        Assert.That(JsonUtility.ToJson(draft), Is.EqualTo(before));
        Assert.That(JsonUtility.ToJson(hits), Is.EqualTo(hitBefore));
        Mouse(EventType.MouseDown, from); Mouse(EventType.MouseUp, from);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.Empty, "Clicking blank space clears selection without seeking.");
        Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.55f));
        Mouse(EventType.MouseDown, from); Mouse(EventType.MouseDrag, to);
        window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape });
        Assert.That(GUIUtility.hotControl, Is.Zero);
        Assert.That(Field<bool>(window, "boxSelecting"), Is.False);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.Empty);
        Toggle(); window.Repaint(); yield return null; yield return null;
        Assert.That(Field<bool>(window, "boxSelectionMode"), Is.False);
        Mouse(EventType.MouseDown, from); Mouse(EventType.MouseDrag, to); Mouse(EventType.MouseUp, to);
        Assert.That(Field<float>(window, "normalizedTime"), Is.Not.EqualTo(.55f), "The same empty-space gesture scrubs with Select off.");
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.Empty);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
    }

    public IEnumerator TimelineBoxSelectionRushToolAndRuler()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out _);
        Call(window, "SetAllEntriesView", true); Field(window, "selectionLocked", true);
        Field(window, "allSeconds", .1f);
        window.Show(); window.position = new Rect(40, 40, 850, 850); window.Focus(); window.Repaint();
        yield return null; yield return null;
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        var segment = sequence.Segments[0];
        var timeline = Field<Rect>(window, "allTimelineRect");
        var offset = Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        void Mouse(EventType type, Vector2 point) => window.SendEvent(new Event { type = type, button = 0, mousePosition = point });
        Vector2 Point(float time, float y) => offset + new Vector2(timeline.x + segment.MarkerTime(time) / sequence.Duration * timeline.width, timeline.y + y);
        var toggle = window.BoxSelectionToggleRect.center + offset;
        Assert.That(toggle.x, Is.InRange(0, window.position.width));
        Mouse(EventType.MouseDown, toggle); Mouse(EventType.MouseUp, toggle);
        var from = Point(.05f, 28 + 38 + 2); var to = Point(.9f, 28 + 76 - 2);
        Mouse(EventType.MouseDown, from); Mouse(EventType.MouseDrag, to); Mouse(EventType.MouseUp, to);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds").Count, Is.EqualTo(2));
        Assert.That(Field<string>(window, "markerSelectionEntry"), Is.EqualTo("rush.start"));
        Assert.That(Field<float>(window, "allSeconds"), Is.EqualTo(.1f));
        // Ruler continues to seek even while the Select tool is on.
        var ruler = Point(.8f, 10);
        Mouse(EventType.MouseDown, ruler); Mouse(EventType.MouseUp, ruler);
        Assert.That(Field<float>(window, "allSeconds"), Is.EqualTo(segment.MarkerTime(.8f)).Within(.001f));
        Assert.That(Field<bool>(window, "boxSelecting"), Is.False);
        Assert.That(GUIUtility.hotControl, Is.Zero);
    }

    public IEnumerator TimelineMultiEventSelectionAndDrag()
    {
        var skill = Skill();
        skill.skillClip.SerializedEvents.AddEvent(.413f, name: Name(CombatTimelineEventName.Vfx));
        var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        string[] ids = Enumerable.Range(0, 3).Select(i => draft.IdAt(source, i)).ToArray();
        var effects = new SkillVfxAuthoringEntry[3];
        var prefab = Prefab();
        for (int i = 0; i < 3; i++)
        {
            tool.AddPrefabsToSlot(tool.FindSlot(i), new[] { prefab });
            effects[i] = tool.FindSlot(i).GetComponentInChildren<SkillVfxAuthoringEntry>();
            var cue = effects[i].CreateAnimationData(); cue.cameraShakeStrength = i + 1;
            cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1f; effects[i].Configure(cue);
        }
        string original = EditorJsonUtility.ToJson(skill);
        var view = Field<AnimationTimelineViewport>(window, "viewport"); view.snap = false;
        Field(window, "selectionLocked", true);
        window.Show(); window.position = new Rect(40, 40, 1500, 950); window.Focus(); window.Repaint();
        yield return null; yield return null;
        var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
        Vector2 Point(string id) => rects[id].center + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        void Click(string id, EventModifiers modifiers = EventModifiers.None)
        {
            var p = Point(id);
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = p, modifiers = modifiers });
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = p, modifiers = modifiers });
        }
        float Time(string id) => source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)];
        Click(ids[0]); Click(ids[1], EventModifiers.Control);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.EquivalentTo(ids.Take(2)));
        Click(ids[1], EventModifiers.Control);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.EqualTo(new[] { ids[0] }));
        Click(ids[1], EventModifiers.Shift);
        Field(window, "boxSelectionMode", true); // Existing marker drags win over the box tool.
        window.Repaint(); yield return null; yield return null;
        float pixels = (Point(ids[2]).x - Point(ids[0]).x) / .5f;
        var from = Point(ids[0]); var to = from + Vector2.right * pixels * .4f;
        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = from });
        window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = to });
        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = to });
        Assert.That(Time(ids[0]), Is.EqualTo(.6f).Within(.003f));
        Assert.That(Time(ids[1]) - Time(ids[0]), Is.EqualTo(.213f).Within(.00001f));
        Assert.That(Time(ids[2]), Is.EqualTo(.7f).Within(.00001f));
        Assert.That(tool.FindSlot(2).GetComponentInChildren<SkillVfxAuthoringEntry>(), Is.SameAs(effects[1]), "VFX data follows its stable event across another cue.");
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(Time(ids[0]), Is.EqualTo(.2f).Within(.00001f));
        Assert.That(Time(ids[1]), Is.EqualTo(.413f).Within(.00001f));
        Assert.That(tool.FindSlot(1).GetComponentInChildren<SkillVfxAuthoringEntry>(), Is.SameAs(effects[1]));
        Undo.PerformRedo();
        Assert.That(Time(ids[0]), Is.EqualTo(.6f).Within(.003f));
        window.Repaint(); yield return null; yield return null;
        // The rightmost member clamps the whole group; frame snapping only
        // applies to the anchor, preserving originally off-frame spacing.
        view.snap = true;
        Call(window, "CaptureMarkerGroup", source);
        Assert.That((bool)Call(window, "MoveMarkerGroup", source, 2f), Is.True);
        Assert.That(Time(ids[1]), Is.EqualTo(.999f).Within(.00001f));
        Assert.That(Time(ids[1]) - Time(ids[0]), Is.EqualTo(.213f).Within(.00001f));
        Assert.That((bool)Call(window, "MoveMarkerGroup", source, -1f), Is.True);
        Assert.That(Time(ids[0]), Is.EqualTo(0f).Within(.00001f));
        Assert.That(Time(ids[1]), Is.EqualTo(.213f).Within(.00001f));
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape });
        Assert.That(Field<List<string>>(window, "selectedMarkerIds"), Is.Empty);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That(skill.skillClip.SerializedEvents.NormalizedTimes.Take(3), Is.EqualTo(new[] { 0f, .213f, .7f }).Within(.0001f));
        Assert.That(new SkillVfxTimelineSource(skill).GetCue(1).CameraShakeStrength, Is.EqualTo(2f));
    }

    public void TimelineMultiEventHitPairAndPhaseOwnership()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var payload = hits.payloads[0];
        string start = payload.startIds[0];
        var first = hits.markers.Single(m => m.id == start);
        var end = hits.markers.Single(m => m.name == CombatTimelineEventName.HitEnd && Mathf.Approximately(m.time, .2f));
        Field(payload.steps[0], "cameraShakeStrength", 2.5f);
        string settings = JsonUtility.ToJson(payload.steps[0]);
        int vfxIndex = Enumerable.Range(0, source.Transition.SerializedEvents.NormalizedTimes.Length - 1).First(i => source.Transition.SerializedEvents.Names[i]?.name == "Vfx");
        string vfxId = draft.IdAt(source, vfxIndex);
        string[] ids = { "hit:" + first.id, "hit:" + end.id, vfxId };
        foreach (string id in ids)
        {
            Call(window, "SelectMarkerForGroup", source, id, true);
            Field(window, "selectedEventId", id);
        }
        Field(window, "selectedEventId", ids[0]);
        Field<AnimationTimelineViewport>(window, "viewport").snap = false;
        Call(window, "CaptureMarkerGroup", source);
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
        Assert.That((bool)Call(window, "MoveMarkerGroup", source, .85f), Is.True);
        Undo.CollapseUndoOperations(group);
        Assert.That(hits.markers.Single(m => m.id == start).time, Is.EqualTo(.85f).Within(.00001f));
        Assert.That(hits.markers.Single(m => m.id == end.id).time, Is.EqualTo(.95f).Within(.00001f));
        Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, vfxId)], Is.EqualTo(.95f).Within(.00001f));
        Assert.That(JsonUtility.ToJson(payload.steps[payload.startIds.IndexOf(start)]), Is.EqualTo(settings), "Moving a whole Hit past another Hit preserves its settings.");
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        payload = hits.payloads[0];
        Assert.That(hits.markers.Single(m => m.id == start).time, Is.EqualTo(.1f).Within(.00001f));
        Assert.That(JsonUtility.ToJson(payload.steps[payload.startIds.IndexOf(start)]), Is.EqualTo(settings));

        var cutscene = Window(CutsceneSkill(), out _);
        var cutDraft = Field<AnimationTimelineDraftSession>(cutscene, "timelineDraft");
        var main = cutDraft.Source(); var secondary = cutDraft.Source("cutscene");
        string mainId = cutDraft.IdAt(main, 0), secondaryId = cutDraft.IdAt(secondary, 0);
        Call(cutscene, "SelectMarkerForGroup", main, mainId, true); Field(cutscene, "selectedEventId", mainId);
        Call(cutscene, "SelectMarkerForGroup", secondary, secondaryId, true); Field(cutscene, "selectedEventId", secondaryId);
        Assert.That(Field<List<string>>(cutscene, "selectedMarkerIds"), Is.EqualTo(new[] { secondaryId }), "Selection does not leak between main and cutscene.");
        Call(cutscene, "CaptureMarkerGroup", secondary);
        Assert.That((bool)Call(cutscene, "MoveMarkerGroup", main, .9f), Is.False);
    }

    public void TimelineMultiEventRushPhaseBounds()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        Call(window, "SetAllEntriesView", true);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        var segment = sequence.Segments[0]; var source = segment.Source;
        string[] ids = { draft.IdAt(source, 0), draft.IdAt(source, 1) };
        Call(window, "SelectAllMarker", segment.Id, 0, false);
        Call(window, "SelectMarkerForGroup", source, ids[1], true);
        Field(window, "selectedEventId", ids[1]);
        Field<AnimationTimelineViewport>(window, "viewport").snap = false;
        Call(window, "BeginAllMarkerDrag");
        Call(window, "MoveAllMarker", segment.MarkerTime(.9f));
        Call(window, "EndAllMarkerDrag");
        float Time(string id) => source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)];
        Assert.That(Time(ids[0]), Is.EqualTo(.4f).Within(.0001f));
        Assert.That(Time(ids[1]), Is.EqualTo(.9f).Within(.0001f));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(Time(ids[0]), Is.EqualTo(.2f).Within(.0001f));
        Assert.That(Time(ids[1]), Is.EqualTo(.7f).Within(.0001f));
        Call(window, "BeginAllMarkerDrag");
        Call(window, "MoveAllMarker", sequence.Duration + 10f);
        Call(window, "EndAllMarkerDrag");
        Assert.That(Time(ids[1]), Is.EqualTo(Mathf.Min(.999f, segment.End)).Within(.0001f));
        Assert.That(Time(ids[1]) - Time(ids[0]), Is.EqualTo(.5f).Within(.0001f));
        Call(window, "SelectAllMarker", "main", 0, false);
        Assert.That(Field<List<string>>(window, "selectedMarkerIds").Count, Is.EqualTo(1));
        Assert.That(Field<string>(window, "markerSelectionEntry"), Is.EqualTo("main"));
    }
}
#endif
