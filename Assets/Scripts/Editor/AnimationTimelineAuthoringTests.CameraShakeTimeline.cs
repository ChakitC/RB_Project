#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    [TestCase("cameraShakeStrength")]
    [TestCase("cameraShakeDuration")]
    [TestCase("cameraShakeDisabled")]
    [TestCase("cameraShakeFrequency")]
    [TestCase("cameraShakeStrengthMode")]
    [TestCase("cameraShakeStrengthCurve")]
    public void ExistingVfxShakeOnlyEditEnablesSaveAndPersists(string property)
    {
        var skill = Skill(); var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var data = entry.CreateAnimationData();
        data.lifetimeMode = VfxLifetimeMode.Explicit; data.explicitLifetime = 1f;
        data.cameraShakeStrength = .75f; data.cameraShakeDuration = .6f;
        entry.Configure(data);
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.False);
        string baseline = EditorJsonUtility.ToJson(skill);

        // Start with a saved prefab/placement/lifetime. Only one shake setting changes.
        Undo.IncrementCurrentGroup();
        using (var so = new SerializedObject(entry))
        {
            var field = so.FindProperty(property);
            if (field.propertyType == SerializedPropertyType.Boolean) field.boolValue = true;
            else if (field.propertyType == SerializedPropertyType.Enum) field.enumValueIndex = (int)CameraShakeStrengthMode.Curve;
            else if (field.propertyType == SerializedPropertyType.AnimationCurve) field.animationCurveValue = AnimationCurve.Linear(0, 1, 1, 0);
            else field.floatValue = property == "cameraShakeStrength" ? 1.25f : property == "cameraShakeFrequency" ? 12f : .08f;
            so.ApplyModifiedProperties();
        }
        Call(window, "InvalidateAuthoringStatus");
        Assert.That(Call(window, "PendingSections").ToString(), Does.Contain("VFX"), "Shake-only changes must enable Save All.");
        Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(baseline));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.False);
        Undo.PerformRedo();
        Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.True);
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        Assert.That((bool)Call(window, "HasPendingAuthoringChanges"), Is.False);

        string path = AssetDatabase.GetAssetPath(skill);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var saved = new SkillVfxTimelineSource(AssetDatabase.LoadAssetAtPath<SkillDefinition>(path)).GetCue(0);
        Assert.That(saved.CameraShakeStrength, Is.EqualTo(property == "cameraShakeStrength" ? 1.25f : .75f));
        Assert.That(saved.CameraShakeDuration, Is.EqualTo(property == "cameraShakeDuration" ? .08f : .6f));
        Assert.That(saved.CameraShakeDisabled, Is.EqualTo(property == "cameraShakeDisabled"));
        Assert.That(saved.CameraShakeFrequency, Is.EqualTo(property == "cameraShakeFrequency" ? 12f : 0f));
        Assert.That(saved.CameraShakeStrengthMode, Is.EqualTo(property == "cameraShakeStrengthMode" ? CameraShakeStrengthMode.Curve : CameraShakeStrengthMode.Constant));
        if (property == "cameraShakeStrengthCurve") Assert.That(saved.CameraShakeStrengthCurve.Evaluate(.25f), Is.EqualTo(.75f).Within(.0001f));
        Assert.That(saved.Prefab, Is.EqualTo(data.prefab));
        Assert.That(saved.ExplicitLifetime, Is.EqualTo(1f));
    }

    public IEnumerator CameraShakeCheckboxesHideMarkersAndKeepSettings()
    {
        var previousFocus = EditorWindow.focusedWindow;
        foreach (bool vfx in new[] { false, true })
        {
            var skill = vfx ? Skill() : WorkspaceSkill(); var window = Window(skill, out var tool);
            var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
            var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
            var hitbox = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
            SkillVfxAuthoringEntry entry = null;
            string prefix = "";
            Object owner;
            if (vfx)
            {
                AddPreviewBone(tool);
                tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { Prefab() });
                entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
                var cue = entry.CreateAnimationData(); cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
                entry.Configure(cue); owner = entry;
                Field(window, "selectedEventId", draft.IdAt(source, 0));
            }
            else
            {
                owner = hitbox; prefix = "payloads.Array.data[0].steps.Array.data[0].";
                Field(window, "selectedEventId", "hit:" + hitbox.payloads[0].startIds[0]);
            }
            Field(window, "selectedLaneIndex", -1);
            var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
            var handles = Field<Dictionary<string, Rect>>(window, "cameraShakeHandleRects");
            void ClickToggle()
            {
                Rect rect = vfx ? Field<Dictionary<int, Rect>>(window, "cameraShakeVfxToggleRects")[entry.GetInstanceID()]
                    : panel.CameraShakeToggleRect;
                var point = new Vector2(rect.x + 8, rect.center.y) - window.position.position;
                if (vfx) point += Field<Vector2>(window, "windowGuiOrigin");
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
                window.Repaint();
            }
            void AssertValues(bool disabled)
            {
                using var so = new SerializedObject(owner);
                Assert.That(so.FindProperty(prefix + "cameraShakeDisabled").boolValue, Is.EqualTo(disabled));
                Assert.That(so.FindProperty(prefix + "cameraShakeStrength").floatValue, Is.EqualTo(.75f));
                Assert.That(so.FindProperty(prefix + "cameraShakeDuration").floatValue, Is.EqualTo(.6f));
                Assert.That(so.FindProperty(prefix + "cameraShakeFrequency").floatValue, Is.EqualTo(12f));
                Assert.That(so.FindProperty(prefix + "cameraShakeStrengthMode").enumValueIndex, Is.EqualTo((int)CameraShakeStrengthMode.Curve));
                Assert.That(so.FindProperty(prefix + "cameraShakeStrengthCurve").animationCurveValue.Evaluate(.25f), Is.EqualTo(.75f).Within(.0001f));
            }
            window.titleContent = new GUIContent("Shake checkbox " + (vfx ? "VFX" : "Hit")); window.Show();
            try
            {
                window.position = new Rect(40, 40, 1500, 1050); window.Focus(); window.Repaint();
                yield return null; yield return null;
                Assert.That(handles, Is.Empty, "Unconfigured shake has no timeline mark.");
                if (vfx)
                {
                    Assert.That(Field<Dictionary<int, Rect>>(window, "cameraShakeVfxToggleRects"), Is.Empty, "Shake settings start collapsed.");
                    ClickVfxDetailsFoldout(window, entry, "CameraShake");
                    yield return null; yield return null;
                }
                else
                {
                    Assert.That(panel.CameraShakeToggleRect.height, Is.Zero, "Hit shake settings start collapsed.");
                    ClickHitDetailsFoldout(window, panel, "hitCameraShake");
                    yield return null; yield return null;
                }
                ClickToggle(); yield return null; yield return null;
                Assert.That(handles.Count, Is.EqualTo(1), "Checking shows only this Hit/effect's endpoint.");
                // Type through the real delayed field: the intermediate zero must
                // not hide the field, untick shake, or commit a partial value.
                Rect toggle = vfx ? Field<Dictionary<int, Rect>>(window, "cameraShakeVfxToggleRects")[entry.GetInstanceID()]
                    : panel.CameraShakeToggleRect;
                var strengthPoint = new Vector2(toggle.xMax - 30, toggle.center.y + EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing)
                    - window.position.position;
                if (vfx) strengthPoint += Field<Vector2>(window, "windowGuiOrigin");
                void ClickAt(Vector2 point)
                {
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
                }
                void AssertStrength(float expected)
                {
                    using var values = new SerializedObject(owner);
                    Assert.That(values.FindProperty(prefix + "cameraShakeStrength").floatValue, Is.EqualTo(expected).Within(.0001f));
                    Assert.That(values.FindProperty(prefix + "cameraShakeDisabled").boolValue, Is.False);
                }
                Undo.IncrementCurrentGroup();
                ClickAt(strengthPoint); window.SendEvent(Event.KeyboardEvent("^a"));
                foreach (char c in "0.6")
                {
                    window.SendEvent(new Event { type = EventType.KeyDown, character = c });
                    window.Repaint(); yield return null; yield return null;
                    AssertStrength(1f); Assert.That(handles.Count, Is.EqualTo(1));
                }
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
                AssertStrength(.6f);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); AssertStrength(1f);
                Undo.PerformRedo(); AssertStrength(.6f);
                window.Repaint(); yield return null; yield return null;
                ClickAt(strengthPoint); window.SendEvent(Event.KeyboardEvent("^a"));
                foreach (char c in "0.8") window.SendEvent(new Event { type = EventType.KeyDown, character = c });
                AssertStrength(.6f);
                ClickAt(strengthPoint + Vector2.up * (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing));
                AssertStrength(.8f); // Leaving the field also commits.
                ClickAt(strengthPoint); window.SendEvent(Event.KeyboardEvent("^a"));
                window.SendEvent(new Event { type = EventType.KeyDown, character = '0' });
                AssertStrength(.8f);
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
                window.Repaint(); yield return null; yield return null;
                AssertStrength(0f); Assert.That(handles, Is.Empty, "Only a confirmed zero disables shake.");
                ClickToggle(); yield return null; yield return null;
                using (var so = new SerializedObject(owner))
                {
                    Assert.That(so.FindProperty(prefix + "cameraShakeStrength").floatValue, Is.EqualTo(1f));
                    so.FindProperty(prefix + "cameraShakeStrength").floatValue = .75f;
                    so.FindProperty(prefix + "cameraShakeDuration").floatValue = .6f;
                    so.FindProperty(prefix + "cameraShakeFrequency").floatValue = 12f;
                    so.FindProperty(prefix + "cameraShakeStrengthMode").enumValueIndex = (int)CameraShakeStrengthMode.Curve;
                    so.FindProperty(prefix + "cameraShakeStrengthCurve").animationCurveValue = AnimationCurve.Linear(0, 1, 1, 0);
                    so.ApplyModifiedProperties();
                }
                window.Repaint(); yield return null; yield return null;
                if (vfx) ClickVfxDetailsFoldout(window, entry, "CameraShake");
                else ClickHitDetailsFoldout(window, panel, "hitCameraShake");
                yield return null; yield return null;
                Assert.That(handles.Count, Is.EqualTo(1), "Collapsing settings must not disable shake or hide its timeline marker.");
                AssertValues(false);
                if (vfx) ClickVfxDetailsFoldout(window, entry, "CameraShake");
                else ClickHitDetailsFoldout(window, panel, "hitCameraShake");
                yield return null; yield return null;
                Undo.FlushUndoRecordObjects(); Undo.IncrementCurrentGroup();
                ClickToggle(); yield return null; yield return null;
                AssertValues(true); Assert.That(handles, Is.Empty);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); window.Repaint();
                yield return null; yield return null;
                AssertValues(false); Assert.That(handles.Count, Is.EqualTo(1));
                Undo.PerformRedo(); window.Repaint(); yield return null; yield return null;
                AssertValues(true); Assert.That(handles, Is.Empty);
                ClickToggle(); yield return null; yield return null;
                AssertValues(false); Assert.That(handles.Count, Is.EqualTo(1));
                ClickToggle(); yield return null; yield return null;
                AssertValues(true); Assert.That(handles, Is.Empty);
                Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
                if (vfx)
                {
                    var saved = new SkillVfxTimelineSource(skill).GetCue(0);
                    Assert.That(saved.CameraShakeDisabled, Is.True);
                    Assert.That(saved.CameraShakeStrength, Is.EqualTo(.75f));
                    entry.Configure(saved);
                    Assert.That(entry.CameraShakeEnabled, Is.False);
                    Assert.That(entry.CreateData().cameraShakeDisabled, Is.True);
                    Assert.That(entry.CreateAnimationData().cameraShakeDuration, Is.EqualTo(.6f));
                }
                else
                {
                    var saved = (skill.Component<PrefabHitboxSkillPayloadDef>()).Steps[0];
                    Assert.That(saved.CameraShakeEnabled, Is.False);
                    Assert.That(saved.CameraShakeStrength, Is.EqualTo(.75f));
                    Assert.That(saved.CameraShakeDuration, Is.EqualTo(.6f));
                }
            }
            finally { if (previousFocus != null) previousFocus.Focus(); }
        }
    }

    static void DragShake(SkillAnimationVfxEditorWindow window, Rect handle, float pixels, bool alt = false)
    {
        var from = handle.center + Field<Vector2>(window, "windowGuiOrigin") - window.position.position;
        var to = from + Vector2.right * pixels;
        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = from });
        if (pixels != 0)
        {
            window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = Vector2.Lerp(from, to, .5f), alt = alt });
            window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = to, alt = alt });
        }
        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = to });
        Assert.That(GUIUtility.hotControl, Is.Zero, "Releasing the endpoint must release the mouse.");
    }

    static float ShakePixelsPerSecond(SkillAnimationVfxEditorWindow window, IAnimationVfxTimelineSource source)
    {
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var events = source.Transition.SerializedEvents;
        var indices = Enumerable.Range(0, events.Names.Length).Where(i => events.Names[i]?.name == "Vfx").Take(2).ToArray();
        var rects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
        return (rects[draft.IdAt(source, indices[1])].center.x - rects[draft.IdAt(source, indices[0])].center.x) /
            ((events.NormalizedTimes[indices[1]] - events.NormalizedTimes[indices[0]]) * source.Transition.Clip.length);
    }

    public IEnumerator CameraShakeHitHandlesDragUndoAndSave()
    {
        var previousFocus = EditorWindow.focusedWindow;
        var skill = WorkspaceSkill(); var window = Window(skill, out _);
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        using (var so = new SerializedObject(session))
        {
            var steps = so.FindProperty("payloads").GetArrayElementAtIndex(0).FindPropertyRelative("steps");
            for (int i = 0; i < steps.arraySize; i++) steps.GetArrayElementAtIndex(i).FindPropertyRelative("cameraShakeStrength").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        string hit = session.payloads[0].startIds[0];
        Field(window, "selectedEventId", "hit:" + hit); Field(window, "selectedLaneIndex", -1);
        string original = EditorJsonUtility.ToJson(skill.payload);
        string timing = string.Join("|", session.markers.Select(m => m.id + ":" + m.time));
        const string path = "payloads.Array.data[0].steps.Array.data[0].cameraShakeDuration";
        float Raw() { using var so = new SerializedObject(session); return so.FindProperty(path).floatValue; }
        window.titleContent = new GUIContent("Camera Shake Hit drag test"); window.Show();
        try
        {
            foreach (bool hitbox in new[] { false, true })
            {
                Field(window, "hitboxMode", hitbox);
                var viewport = Field<AnimationTimelineViewport>(window, "viewport");
                viewport.zoom = hitbox ? 2 : 1; viewport.start = 0;
                var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
                panel.SelectHit(session, hit, false);
                window.position = new Rect(40, 40, hitbox ? 1500 : 1100, 900); window.Focus(); window.Repaint();
                yield return null; yield return null;
                var rects = Field<Dictionary<string, Rect>>(window, "cameraShakeHandleRects");
                Assert.That(rects.Count, Is.EqualTo(2), "Both Hit endpoints remain visible without selection.");
                var handle = rects[session.GetInstanceID() + ":" + path]; float before = Raw();
                Assert.That(handle.height, Is.EqualTo(10), "Compact endpoint matches Parry Impact.");
                if (!hitbox)
                {
                    var markers = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
                    Assert.That(handle.yMax, Is.LessThanOrEqualTo(markers["hit:" + hit].yMin), "Shake is above its Hit, in the same lane.");
                    var tracks = Field<IList>(window, "tracks");
                    Assert.That(tracks.Cast<object>().Any(t => t.GetType().GetField("Label").GetValue(t).ToString().StartsWith("Camera Shake")), Is.False,
                        "No separate shake lane is appended below VFX.");
                }
                DragShake(window, handle, 0);
                Assert.That(Raw(), Is.EqualTo(before), "Clicking must preserve the zero/default sentinel.");
                float pixels = hitbox ? (panel.TimelineScreenRect.width - 112) / viewport.Span / source.Transition.Clip.length
                    : ShakePixelsPerSecond(window, source);
                float expected = (before > 0 ? before : .2f) + .2f;
                DragShake(window, handle, pixels * .2f);
                Assert.That(Raw(), Is.EqualTo(expected).Within(.002), "Drag changes seconds, including at 2x zoom.");
                Assert.That(session.payloads[0].steps[1].CameraShakeDuration, Is.EqualTo(.2f));
                Assert.That(string.Join("|", session.markers.Select(m => m.id + ":" + m.time)), Is.EqualTo(timing));
                Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(original));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(Raw(), Is.EqualTo(before), "One Undo restores the whole multi-event drag.");
                Undo.PerformRedo(); Assert.That(Raw(), Is.EqualTo(expected).Within(.002));
            }
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            var payload = skill.Component<PrefabHitboxSkillPayloadDef>();
            using var saved = new SerializedObject(payload);
            Assert.That(saved.FindProperty("steps").GetArrayElementAtIndex(0).FindPropertyRelative("cameraShakeDuration").floatValue,
                Is.EqualTo(.6f).Within(.002));
        }
        finally { if (previousFocus != null) previousFocus.Focus(); }
    }

    public IEnumerator CameraShakeVfxHandlesKeepEffectsIndependent()
    {
        var previousFocus = EditorWindow.focusedWindow;
        var skill = Skill(); var window = Window(skill, out var tool);
        AddPreviewBone(tool);
        var slot = tool.FindSlot(0);
        tool.AddEmptyEntryToSlot(slot); tool.AddEmptyEntryToSlot(slot);
        var entries = slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true);
        var prefab = Prefab();
        for (int i = 0; i < entries.Length; i++)
        {
            var cue = entries[i].CreateAnimationData(); cue.prefab = prefab;
            cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
            cue.cameraShakeStrength = .75f; cue.cameraShakeDuration = i == 0 ? .3f : 2f;
            entries[i].Configure(cue);
        }
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        Field(window, "selectedEventId", draft.IdAt(source, 0)); Field(window, "selectedLaneIndex", -1);
        string original = EditorJsonUtility.ToJson(skill);
        window.titleContent = new GUIContent("Camera Shake VFX drag test"); window.Show();
        try
        {
            window.position = new Rect(40, 40, 1300, 850); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var handles = Field<Dictionary<string, Rect>>(window, "cameraShakeHandleRects");
            Assert.That(handles.Count, Is.EqualTo(2));
            var markerRects = Field<Dictionary<string, Rect>>(window, "eventMarkerRects");
            Assert.That(handles.Values.All(r => r.yMax <= markerRects[draft.IdAt(source, 0)].yMin &&
                r.yMin >= markerRects[draft.IdAt(source, 0)].yMin - 14), Is.True, "VFX shake endpoints sit directly above VFX markers.");
            float pixels = ShakePixelsPerSecond(window, source);
            string key(int i) => entries[i].GetInstanceID() + ":cameraShakeDuration";
            DragShake(window, handles[key(0)], .2f * pixels);
            Assert.That(entries[0].CreateAnimationData().cameraShakeDuration, Is.EqualTo(.5f).Within(.002));
            Assert.That(entries[1].CreateAnimationData().cameraShakeDuration, Is.EqualTo(2f));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Assert.That(entries[0].CreateAnimationData().cameraShakeDuration, Is.EqualTo(.3f));
            Undo.PerformRedo();
            window.Repaint(); yield return null; yield return null;
            DragShake(window, handles[key(1)], 0);
            Assert.That(entries[1].CreateAnimationData().cameraShakeDuration, Is.EqualTo(2f), "A clipped handle must not truncate a long shake.");
            DragShake(window, handles[key(1)], -.123f * pixels, true);
            Assert.That(entries[1].CreateAnimationData().cameraShakeDuration, Is.EqualTo(1.877f).Within(.002), "Alt bypasses snap, and clipped endpoints resize relatively.");
            Assert.That(entries[0].CreateAnimationData().cameraShakeStrength, Is.EqualTo(.75f));
            Assert.That(source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.2f));
            Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(original));
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            Assert.That(skill.SkillVfxEvents.Select(c => c.cameraShakeDuration), Is.EqualTo(new[] { .5f, 1.877f }).Within(.002));
            using (var so = new SerializedObject(entries[1]))
            {
                so.FindProperty("cameraShakeDuration").floatValue = .5f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Field(window, "selectedCameraShakeKey", key(1));
            window.Repaint(); yield return null; yield return null;
            Assert.That(handles[key(0)], Is.EqualTo(handles[key(1)]));
            DragShake(window, handles[key(1)], .1f * pixels);
            Assert.That(entries[0].CreateAnimationData().cameraShakeDuration, Is.EqualTo(.5f).Within(.002));
            Assert.That(entries[1].CreateAnimationData().cameraShakeDuration, Is.EqualTo(.6f).Within(.002),
                "When endpoints coincide, the chosen effect remains independently draggable.");
        }
        finally { if (previousFocus != null) previousFocus.Focus(); }
    }

    public IEnumerator CameraShakeAllViewUsesSecondsAndSelectedPhase()
    {
        var previousFocus = EditorWindow.focusedWindow;
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var tool);
        tool.LoadAllTimelineVfxData(); tool.SetActiveAuthoringEntry("rush.start");
        tool.AddEmptyEntryToSlot(tool.FindSlot(0));
        var entry = tool.FindSlot(0).GetComponentInChildren<SkillVfxAuthoringEntry>();
        entry.CameraShakeEnabled = true;
        Call(window, "SetAllEntriesView", true); Call(window, "SelectAllMarker", "rush.start", 0, false);
        Field(window, "allSampleEntry", "main");
        window.titleContent = new GUIContent("Camera Shake All phases drag test"); window.Show();
        try
        {
            window.position = new Rect(40, 40, 1500, 950); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var handles = Field<Dictionary<string, Rect>>(window, "cameraShakeHandleRects");
            string key = entry.GetInstanceID() + ":cameraShakeDuration";
            Assert.That(handles.ContainsKey(key), Is.True);
            var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
            var view = Field<AnimationTimelineViewport>(window, "allViewport");
            float pixels = Field<Rect>(window, "allTimelineRect").width / (sequence.Duration * view.Span);
            DragShake(window, handles[key], pixels * .3f);
            Assert.That(entry.CreateAnimationData().cameraShakeDuration, Is.EqualTo(.5f).Within(.002));
            Assert.That(sequence.Segments[0].Source.Transition.SerializedEvents.NormalizedTimes[0], Is.EqualTo(.2f));
            Assert.That(Field<string>(window, "allSelectedEntry"), Is.EqualTo("rush.start"));
            Assert.That(entry.CreateAnimationData().cameraShakeStrength, Is.EqualTo(1f), "Resizing preserves the authored strength.");
        }
        finally { if (previousFocus != null) previousFocus.Focus(); }
    }
}
#endif
