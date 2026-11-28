#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    SkillAnimationVfxEditorWindow BatchShakeWindow(out SkillDefinition skill, out SetAnimationVfxData tool,
        out SkillVfxAuthoringEntry untouched, out SkillVfxAuthoringEntry stop)
    {
        skill = WorkspaceSkill(); var window = Window(skill, out tool);
        AddPreviewBone(tool);
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        using (var so = new SerializedObject(hits))
        {
            for (int i = 0; i < 2; i++)
            {
                var step = so.FindProperty($"payloads.Array.data[0].steps.Array.data[{i}]");
                step.FindPropertyRelative("cameraShakeStrength").floatValue = .3f + i;
                step.FindPropertyRelative("cameraShakeDuration").floatValue = .1f + i;
                step.FindPropertyRelative("cameraShakeFrequency").floatValue = 4 + i;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var prefab = Prefab();
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { prefab, prefab, prefab });
        tool.AddPrefabsToSlot(tool.FindSlot(1), new[] { prefab });
        var entries = tool.FindSlot(0).GetComponentsInChildren<SkillVfxAuthoringEntry>();
        stop = entries[2]; untouched = tool.FindSlot(1).GetComponentInChildren<SkillVfxAuthoringEntry>();
        for (int i = 0; i < entries.Length; i++)
        {
            var cue = entries[i].CreateAnimationData();
            cue.cameraShakeStrength = .4f + i; cue.cameraShakeDuration = .2f + i;
            cue.cameraShakeFrequency = 12 + i; cue.cameraShakeStrengthMode = CameraShakeStrengthMode.Curve;
            cue.cameraShakeStrengthCurve = AnimationCurve.Linear(0, 1 + i, 1, 0);
            cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
            if (i == 0) { cue.action = AnimationVfxAction.StartLoop; cue.loopKey = "batch"; }
            if (i == 2) { cue.action = AnimationVfxAction.StopLoop; cue.loopKey = "batch"; }
            entries[i].Configure(cue);
        }
        var remaining = untouched.CreateAnimationData(); remaining.lifetimeMode = VfxLifetimeMode.Explicit; remaining.explicitLifetime = 1; untouched.Configure(remaining);
        var selected = hits.markers.Where(m => m.name == CombatTimelineEventName.HitStart || Mathf.Approximately(m.time, .2f))
            .Select(m => "hit:" + m.id).ToList();
        var events = source.Transition.SerializedEvents;
        int vfxIndex = Enumerable.Range(0, events.NormalizedTimes.Length - 1).First(i => events.Names[i]?.name == "Vfx");
        selected.Add(draft.IdAt(source, vfxIndex));
        foreach (string id in selected)
        {
            Call(window, "SelectMarkerForGroup", source, id, true);
            Field(window, "selectedEventId", id);
        }
        return window;
    }

    static object BatchShakeValue(SkillAnimationVfxEditorWindow.EventDetailsTarget target, string field)
    {
        using var so = new SerializedObject(target.Owner);
        var property = so.FindProperty(target.Prefix + "cameraShake" + field);
        return property.propertyType switch
        {
            SerializedPropertyType.Boolean => property.boolValue,
            SerializedPropertyType.Enum => property.enumValueIndex,
            SerializedPropertyType.AnimationCurve => property.animationCurveValue,
            _ => property.floatValue
        };
    }

    static void AssertBatchValue(object actual, object expected, string message)
    {
        if (expected is AnimationCurve curve)
        {
            var value = (AnimationCurve)actual;
            Assert.That(value.keys, Is.EqualTo(curve.keys), message);
            Assert.That(value.preWrapMode, Is.EqualTo(curve.preWrapMode), message);
            Assert.That(value.postWrapMode, Is.EqualTo(curve.postWrapMode), message);
        }
        else Assert.That(actual, Is.EqualTo(expected), message);
    }

    public void BatchCameraShakeEditsOnlyChangedFieldsAndSaves()
    {
        var window = BatchShakeWindow(out var skill, out var tool, out var untouched, out var stop);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var targets = window.CollectSelectedShakeTargets(source);
        Assert.That(targets.Count, Is.EqualTo(4));
        Assert.That(targets.Count(t => t.Hit), Is.EqualTo(2), "HitStart plus its HitEnd count once.");
        using (var so = new SerializedObject(targets[0].Owner))
        {
            so.FindProperty(targets[0].Prefix + "cameraShakeStrength").floatValue = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        Assert.That(window.ApplySelectedShake("Enable", true), Is.True);
        Assert.That(BatchShakeValue(targets[0], "Strength"), Is.EqualTo(1f), "Enabling an unconfigured target initializes strength.");
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(BatchShakeValue(targets[0], "Strength"), Is.EqualTo(0f));
        string original = EditorJsonUtility.ToJson(skill), unselected = JsonUtility.ToJson(untouched.CreateAnimationData()), stopBefore = JsonUtility.ToJson(stop.CreateAnimationData());
        string[] fields = { "Disabled", "Strength", "Duration", "Frequency", "StrengthMode", "StrengthCurve" };
        var curve = AnimationCurve.Linear(0, 1, 1, .2f); curve.postWrapMode = WrapMode.PingPong;
        var changes = new (string field, object value)[] {
            ("Enable", false), ("Strength", .65f), ("Duration", .45f), ("Frequency", 18f),
            ("StrengthMode", CameraShakeStrengthMode.Curve), ("StrengthCurve", curve)
        };
        foreach (var change in changes)
        {
            var before = targets.Select(t => fields.Select(f => BatchShakeValue(t, f)).ToArray()).ToArray();
            Assert.That(window.ApplySelectedShake(change.field, change.value), Is.True, change.field);
            string changedField = change.field == "Enable" ? "Disabled" : change.field;
            object expected = change.field == "Enable" ? true : change.field == "StrengthMode" ? (int)CameraShakeStrengthMode.Curve : change.value;
            for (int i = 0; i < targets.Count; i++)
                for (int j = 0; j < fields.Length; j++)
                    AssertBatchValue(BatchShakeValue(targets[i], fields[j]), fields[j] == changedField ? expected : before[i][j], change.field + " / " + fields[j]);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            for (int i = 0; i < targets.Count; i++)
                for (int j = 0; j < fields.Length; j++) AssertBatchValue(BatchShakeValue(targets[i], fields[j]), before[i][j], "One Undo restores all targets.");
            Undo.PerformRedo();
            foreach (var target in targets) AssertBatchValue(BatchShakeValue(target, changedField), expected, "Redo " + change.field);
        }
        curve.MoveKey(0, new Keyframe(0, 99));
        foreach (var target in targets) Assert.That(((AnimationCurve)BatchShakeValue(target, "StrengthCurve")).Evaluate(0), Is.EqualTo(1), "Curve input is copied independently.");
        Assert.That(window.ApplySelectedShake("Enable", true), Is.True);
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
        Assert.That(JsonUtility.ToJson(untouched.CreateAnimationData()), Is.EqualTo(unselected));
        Assert.That(JsonUtility.ToJson(stop.CreateAnimationData()), Is.EqualTo(stopBefore));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        foreach (var step in (skill.Component<PrefabHitboxSkillPayloadDef>()).Steps)
        {
            Assert.That(step.CameraShakeStrength, Is.EqualTo(.65f));
            Assert.That(step.CameraShakeDuration, Is.EqualTo(.45f));
            Assert.That(step.CameraShakeFrequency, Is.EqualTo(18));
            Assert.That(step.CameraShakeEnabled, Is.True);
            Assert.That(step.CameraShakeStrengthMode, Is.EqualTo(CameraShakeStrengthMode.Curve));
            Assert.That(step.CameraShakeStrengthCurve.Evaluate(0), Is.EqualTo(1));
        }
        var saved = new SkillVfxTimelineSource(skill);
        var cues = Enumerable.Range(0, saved.CueCount).Select(saved.GetCue).Where(c => c.CueIndex == 0 && c.Action != AnimationVfxAction.StopLoop).ToArray();
        Assert.That(cues.Length, Is.EqualTo(2));
        foreach (var cue in cues)
        {
            Assert.That(cue.CameraShakeStrength, Is.EqualTo(.65f));
            Assert.That(cue.CameraShakeFrequency, Is.EqualTo(18));
            Assert.That(cue.CameraShakeDuration, Is.EqualTo(.45f));
            Assert.That(cue.CameraShakeStrengthCurve.postWrapMode, Is.EqualTo(WrapMode.PingPong));
        }
    }

    public IEnumerator BatchCameraShakeMixedNumericInput()
    {
        var window = BatchShakeWindow(out _, out _, out _, out _);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var targets = window.CollectSelectedShakeTargets(source);
        var original = targets.Select(t => (float)BatchShakeValue(t, "Strength")).ToArray();
        var durations = targets.Select(t => (float)BatchShakeValue(t, "Duration")).ToArray();
        Field(window, "selectionLocked", true);
        window.Show(); window.position = new Rect(40, 40, 1280, 900); window.Focus(); window.Repaint();
        yield return null; yield return null;
        var rects = Field<Dictionary<string, Rect>>(window, "batchShakeControlRects");
        Assert.That(rects.Keys, Is.EquivalentTo(new[] { "Enable", "Strength", "Duration", "Frequency", "StrengthMode", "StrengthCurve" }));
        var strength = rects["Strength"];
        var point = new Vector2(strength.xMax - 20, strength.center.y) + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
        window.SendEvent(Event.KeyboardEvent("^a"));
        foreach (char c in "0.65")
        {
            window.SendEvent(new Event { type = EventType.KeyDown, character = c });
            window.Repaint(); yield return null; yield return null;
            Assert.That(targets.Select(t => (float)BatchShakeValue(t, "Strength")), Is.EqualTo(original), "Mixed values remain unchanged while typing.");
        }
        window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
        Assert.That(targets.Select(t => (float)BatchShakeValue(t, "Strength")), Is.All.EqualTo(.65f));
        Assert.That(targets.Select(t => (float)BatchShakeValue(t, "Duration")), Is.EqualTo(durations));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(targets.Select(t => (float)BatchShakeValue(t, "Strength")), Is.EqualTo(original));
        Undo.PerformRedo();
        Assert.That(targets.Select(t => (float)BatchShakeValue(t, "Strength")), Is.All.EqualTo(.65f));
    }

    public void BatchCameraShakePhaseIsolation()
    {
        foreach (bool rush in new[] { false, true })
        {
            var skill = rush ? RushWorkspaceSkill() : CutsceneSkill();
            if (!rush) skill.CutsceneDef.characterCutsceneClip.SerializedEvents.AddEvent(.7f, name: Name(CombatTimelineEventName.Vfx));
            var window = Window(skill, out var tool);
            if (rush) Call(window, "SetAllEntriesView", true);
            string entry = rush ? "rush.start" : "cutscene";
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            var source = draft.Source(entry);
            var prefab = Prefab();
            tool.SetActiveAuthoringEntry("main");
            tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { prefab });
            var mainEffect = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
            string mainBefore = JsonUtility.ToJson(mainEffect.CreateAnimationData());
            tool.SetActiveAuthoringEntry(entry);
            for (int i = 0; i < 2; i++)
            {
                tool.EnsureTimelineVfxSlot(source, i);
                tool.AddPrefabsToSlot(tool.FindSlot(i), new[] { prefab });
                string id = draft.IdAt(source, i);
                Call(window, "SelectMarkerForGroup", source, id, true); Field(window, "selectedEventId", id);
            }
            if (rush) Field(window, "allSelectedEntry", entry);
            else Field(window, "selectedEventCutscene", true);
            Assert.That(window.CollectSelectedShakeTargets(source).Count, Is.EqualTo(2));
            Assert.That(window.ApplySelectedShake("Frequency", 23f), Is.True);
            foreach (var target in window.CollectSelectedShakeTargets(source))
                Assert.That(BatchShakeValue(target, "Frequency"), Is.EqualTo(23f));
            Assert.That(JsonUtility.ToJson(mainEffect.CreateAnimationData()), Is.EqualTo(mainBefore), "Identical cue indices in another phase stay untouched.");
            Assert.That(tool.ActiveAuthoringEntryId, Is.EqualTo(entry));
        }
    }
}
#endif
