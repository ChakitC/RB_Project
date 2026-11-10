#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    [TestCase("main", 1)]
    [TestCase("cutscene", 1)]
    [TestCase("cutscene", 2)]
    [TestCase("main", 0)]
    [TestCase("rush.start", 1)]
    [TestCase("combo", 1)]
    public void VfxPivotSelectionUsesEventOwnerAndPreservesDraft(string entry, int effects)
    {
        var skill = entry.StartsWith("rush") ? RushWorkspaceSkill() : CutsceneSkill();
        var window = Window(skill, out var tool);
        if (entry == "combo")
        {
            var combo = Skill(); combo.comboEnabled = true;
            Field(combo, "comboSteps", new List<SkillComboStep> { new SkillComboStep(skill, "combo", new Vector2(.2f, .6f), false) });
            Call(window, "SetSourceSelection", combo, entry); Call(window, "GetSource");
        }
        tool.LoadAllTimelineVfxData();
        tool.SetActiveAuthoringEntry(entry);
        var slot = tool.FindSlot(0);
        Assert.That(slot, Is.Not.Null);
        for (int i = 0; i < effects; i++) tool.AddPrefabsToSlot(slot, new[] { Prefab() });
        slot.gameObject.SetActive(false); // Inactive authoring groups are still selectable.
        var expected = effects == 1 ? slot.GetComponentInChildren<SkillVfxAuthoringEntry>(true).GetPlacementTransform().gameObject : slot.gameObject;
        string selectedEntry = tool.TimelineEntryId;
        tool.SetActiveAuthoringEntry(selectedEntry);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = draft.Source(entry);
        int index = System.Array.FindIndex(source.Transition.SerializedEvents.Names, n => n != null && n.name == "Vfx");
        Field(window, "selectionLocked", false);
        Field(window, "selectedEventId", draft.IdAt(source, index));
        Field(window, "normalizedTime", .61f);
        draft.Move(source, index, .37f);
        string before = EditorJsonUtility.ToJson(draft), working = EditorJsonUtility.ToJson(draft.Working(skill));
        string saved = EditorJsonUtility.ToJson(skill);
        var selection = Selection.objects; var pivot = Tools.pivotMode;
        try
        {
            Call(window, "SelectTimelineVfxPivot", source, index);
            Assert.That(Selection.activeGameObject, Is.SameAs(expected));
            // Exercise the delayed notification path as well as unlocked selection following.
            Call(window, "OnSelectionChanged");
            Assert.That(tool.TimelineEntryId, Is.EqualTo(selectedEntry));
            Assert.That(tool.ActiveAuthoringEntryId, Is.EqualTo(selectedEntry));
            Assert.That(Field<float>(window, "normalizedTime"), Is.EqualTo(.61f));
            Assert.That(EditorJsonUtility.ToJson(draft), Is.EqualTo(before));
            Assert.That(EditorJsonUtility.ToJson(draft.Working(skill)), Is.EqualTo(working));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(saved));
        }
        finally { Selection.objects = selection; Tools.pivotMode = pivot; }
    }

    [Test]
    public void VfxPivotSelectionIgnoresOtherEventsMissingSlotsAndMultiSelection()
    {
        var skill = Skill(); skill.skillClip.SerializedEvents.AddEvent(.1f, name: Name(CombatTimelineEventName.HitStart));
        var window = Window(skill, out var tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft"); var source = draft.Source();
        var selection = Selection.objects;
        try
        {
            Selection.activeGameObject = tool.gameObject;
            Call(window, "SelectTimelineVfxPivot", source, 0);
            Call(window, "SelectTimelineVfxPivot", source, -1);
            Call(window, "SelectTimelineVfxPivot", source, 100);
            Assert.That(Selection.activeGameObject, Is.SameAs(tool.gameObject));
            // Serialized event index 1 maps to VFX cue 0, not cue 1.
            Call(window, "SelectTimelineVfxPivot", source, 1);
            Assert.That(Selection.activeGameObject, Is.SameAs(tool.FindSlot(0).gameObject));
            Call(window, "SelectMarkerForGroup", source, draft.IdAt(source, 1), false);
            Field(window, "selectedEventId", draft.IdAt(source, 1));
            Call(window, "SelectMarkerForGroup", source, draft.IdAt(source, 2), true);
            Selection.activeGameObject = tool.gameObject;
            Call(window, "SelectTimelineVfxPivot", source, 2);
            Assert.That(Selection.activeGameObject, Is.SameAs(tool.gameObject));
            Call(window, "ClearMarkerGroup");
            Object.DestroyImmediate(tool.FindSlot(1).gameObject);
            Call(window, "SelectTimelineVfxPivot", source, 2);
            Assert.That(Selection.activeGameObject, Is.SameAs(tool.gameObject));
            Assert.That(tool.FindSlot(1), Is.Null, "Selecting a marker must not rebuild authoring data.");
        }
        finally { Selection.objects = selection; }
    }

    [Test]
    public void VfxPivotSelectionRushAllKeepsAllViewAndSelectedPhase()
    {
        var window = Window(RushWorkspaceSkill(), out var tool);
        tool.LoadAllTimelineVfxData(); tool.SetActiveAuthoringEntry("rush.start");
        var slot = tool.FindSlot(0); tool.AddEmptyEntryToSlot(slot);
        var expected = slot.GetComponentInChildren<SkillVfxAuthoringEntry>().GetPlacementTransform().gameObject;
        Call(window, "SetAllEntriesView", true); Field(window, "selectionLocked", false);
        var selection = Selection.objects; var pivot = Tools.pivotMode;
        try
        {
            Call(window, "SelectAllMarker", "rush.start", 0, false);
            Call(window, "OnSelectionChanged");
            Assert.That(Selection.activeGameObject, Is.SameAs(expected));
            Assert.That(Field<bool>(window, "allEntriesView"), Is.True);
            Assert.That(Field<string>(window, "allSelectedEntry"), Is.EqualTo("rush.start"));
            Assert.That(tool.TimelineEntryId, Is.EqualTo("main"));
        }
        finally { Selection.objects = selection; Tools.pivotMode = pivot; }
    }

    public IEnumerator VfxPivotSelectionClickAndDragKeepsTimelineFocus()
    {
        var window = Window(Skill(), out var tool);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var slot = tool.FindSlot(0); tool.AddPrefabsToSlot(slot, new[] { Prefab() });
        var placement = slot.GetComponentInChildren<SkillVfxAuthoringEntry>().GetPlacementTransform();
        string id = draft.IdAt(source, 0), saved = EditorJsonUtility.ToJson(tool.TimelineSourceAsset);
        var selection = Selection.objects; var pivot = Tools.pivotMode;
        System.Action changed = () => Call(window, "OnSelectionChanged");
        Selection.selectionChanged += changed;
        try
        {
            Field(window, "selectionLocked", false);
            Field<AnimationTimelineViewport>(window, "viewport").snap = false;
            window.Show(); window.position = new Rect(40, 40, 1280, 850); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
            Vector2 point = rects[id].center + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
            void Mouse(EventType type, Vector2 p) => window.SendEvent(new Event { type = type, button = 0, mousePosition = p });
            Mouse(EventType.MouseDown, point);
            Assert.That(Selection.activeGameObject, Is.SameAs(placement.gameObject));
            Assert.That(EditorWindow.focusedWindow, Is.SameAs(window));
            Mouse(EventType.MouseDrag, point + Vector2.right * 60);
            Mouse(EventType.MouseUp, point + Vector2.right * 60);
            yield return null;
            Assert.That(Field<string>(window, "selectedEventId"), Is.EqualTo(id));
            Assert.That(source.Transition.SerializedEvents.NormalizedTimes[draft.IndexOf(source, id)], Is.GreaterThan(.2f));
            Assert.That(EditorJsonUtility.ToJson(tool.TimelineSourceAsset), Is.EqualTo(saved));
            Assert.That(Selection.activeGameObject, Is.SameAs(placement.gameObject));
        }
        finally { Selection.selectionChanged -= changed; Selection.objects = selection; Tools.pivotMode = pivot; }
    }
}
#endif
