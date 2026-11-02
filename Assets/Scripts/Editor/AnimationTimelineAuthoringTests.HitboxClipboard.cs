#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void HitboxGroupClipboardCopiesIndependentSnapshot(bool anotherSkill)
    {
        string clipboard = SessionState.GetString(SkillHitboxTimelineAdapter.GroupClipboardKey, "");
        try
        {
            var skill = WorkspaceSkill(); var source = Track(SkillHitboxAuthoringSession.Create(skill));
            var destination = anotherSkill ? Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill())) : source;
            var group = source.payloads[0].hitboxLayout.Groups[0];
            group.Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot; group.AnchorPath = "Root/Hand";
            group.Shapes.Clear();
            foreach (SkillHitboxLayoutData.HitBoxType type in Enum.GetValues(typeof(SkillHitboxLayoutData.HitBoxType)))
                group.Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData {
                    ShapeName = type.ToString(), Type = type, LocalPosition = new Vector3(1, 2, 3),
                    LocalEulerAngles = new Vector3(10, 20, 30), LocalScale = new Vector3(2, 3, 4),
                    Center = new Vector3(.1f, .2f, .3f), Size = new Vector3(4, 5, 6), Radius = 2, Height = 5, Direction = 2
                });
            string snapshot = JsonUtility.ToJson(group), originalAsset = EditorJsonUtility.ToJson(skill.payload);
            var adapter = new SkillHitboxTimelineAdapter();
            Assert.That(adapter.CopyGroup(source, source.payloads[0], "Shared"), Is.True);
            group.Shapes[0].Radius = 99; // Copy captures values at the time of the command.
            if (anotherSkill) UnityEngine.Object.DestroyImmediate(source);
            var draft = destination.payloads[0]; string hit = destination.Windows(draft)[1].Start.id;
            Assert.That(adapter.PasteGroup(destination, draft, hit), Is.True);
            draft = destination.payloads[0];
            var copy = draft.hitboxLayout.Groups[1];
            var expected = JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(snapshot);
            expected.GroupKey = copy.GroupKey;
            Assert.That(JsonUtility.ToJson(copy), Is.EqualTo(JsonUtility.ToJson(expected)));
            Assert.That(copy.GroupKey, Is.EqualTo("Shared_Copy"));
            Assert.That(draft.steps[0].GroupKeys, Is.EqualTo(new[] { "Shared" }));
            Assert.That(draft.steps[1].GroupKeys, Is.EqualTo(new[] { "Shared", "Shared_Copy" }));
            copy.Shapes[0].Radius = 44;
            Assert.That(adapter.PasteGroup(destination, draft, hit), Is.True);
            var next = destination.payloads[0].hitboxLayout.Groups[2];
            Assert.That(next.GroupKey, Is.EqualTo("Shared_Copy2"));
            Assert.That(next.Shapes[0].Radius, Is.EqualTo(2));
            Assert.That(next.Shapes[0], Is.Not.SameAs(copy.Shapes[0]));
            Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(originalAsset));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.GroupClipboardKey, clipboard); }
    }

    [Test]
    public void HitboxGroupClipboardMenuUndoRedoAndSaveAll()
    {
        string clipboard = SessionState.GetString(SkillHitboxTimelineAdapter.GroupClipboardKey, "");
        try
        {
            var skill = WorkspaceSkill(); var window = Window(skill, out _);
            var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
            var adapter = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
            var draft = session.payloads[0]; var hits = session.Windows(draft);
            string assetBefore = EditorJsonUtility.ToJson(skill.payload), before = JsonUtility.ToJson(session);
            string timing = JsonUtility.ToJson(skill.skillClip), otherHit = JsonUtility.ToJson(draft.steps[0]);
            var copy = GroupMenuAction(adapter.CreateGroupMenu(session, draft, 0, hits[0].Start.id), "Copy Group");
            Assert.That(copy, Is.Not.Null); copy();
            Assert.That(session.IsDirty, Is.False, "Copy alone must not modify the draft.");
            var paste = GroupMenuAction(adapter.CreateHitMenu(session, draft, hits[1].Start.id), "Paste Group");
            Assert.That(paste, Is.Not.Null);
            adapter.SelectHit(session, hits[0].Start.id, false); paste();
            Assert.That(adapter.Workspace.hitId, Is.EqualTo(hits[1].Start.id), "Paste uses its clicked Hit even if selection moved.");
            Assert.That(JsonUtility.ToJson(session.payloads[0].steps[0]), Is.EqualTo(otherHit));
            Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(assetBefore));
            Assert.That(Call(window, "PendingSections").ToString(), Does.Contain("Hitbox"));
            string after = JsonUtility.ToJson(session);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
            Undo.PerformRedo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after));
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            var payload = (PrefabHitboxSkillPayloadDef)skill.payload;
            Assert.That(payload.HitboxLayout.Groups.Select(g => g.GroupKey), Is.EqualTo(new[] { "Shared", "Shared_Copy" }));
            Assert.That(payload.Steps[0].GroupKeys, Is.EqualTo(new[] { "Shared" }));
            Assert.That(payload.Steps[1].GroupKeys, Is.EqualTo(new[] { "Shared", "Shared_Copy" }));
            Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(timing, JsonUtility.ToJson(skill.skillClip)), Is.True);
            var reloaded = Track(SkillHitboxAuthoringSession.Create(skill));
            Assert.That(reloaded.IsDirty, Is.False);
            Assert.That(JsonUtility.ToJson(reloaded.payloads[0].hitboxLayout), Is.EqualTo(JsonUtility.ToJson(payload.HitboxLayout)));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.GroupClipboardKey, clipboard); }
    }

    [Test]
    public void HitboxGroupClipboardPastesAcrossPayloadsWithSharedTiming()
    {
        string clipboard = SessionState.GetString(SkillHitboxTimelineAdapter.GroupClipboardKey, "");
        try
        {
            var skill = WorkspaceSkill(); var first = (PrefabHitboxSkillPayloadDef)skill.payload;
            var second = Track(ScriptableObject.CreateInstance<PrefabHitboxSkillPayloadDef>());
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(first), second); second.name = "Other Hitbox";
            var composite = Track(ScriptableObject.CreateInstance<CompositeSkillPayloadDef>());
            AssetDatabase.AddObjectToAsset(second, skill); AssetDatabase.AddObjectToAsset(composite, skill);
            foreach (var payload in new[] { first, second })
            { var step = new PayloadStep(); step.SetPayload(payload); composite.AddStep(step); }
            skill.payload = composite;
            EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
            var window = Window(skill, out _);
            var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
            var adapter = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
            var source = session.payloads.Single(p => p.source == first);
            var destination = session.payloads.Single(p => p.source == second);
            string sourceBefore = JsonUtility.ToJson(source);
            string timingBefore = string.Join("|", session.markers.Select(m => JsonUtility.ToJson(m)));
            string hit = session.Windows(destination)[1].Start.id;
            Assert.That(adapter.CopyGroup(session, source, "Shared"), Is.True);
            Assert.That(adapter.PasteGroup(session, destination, hit), Is.True);
            Assert.That(adapter.Selected(session).source, Is.SameAs(second));
            Assert.That(JsonUtility.ToJson(session.payloads.Single(p => p.source == first)), Is.EqualTo(sourceBefore));
            Assert.That(string.Join("|", session.markers.Select(m => JsonUtility.ToJson(m))), Is.EqualTo(timingBefore));
            Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
            Assert.That(first.HitboxLayout.Groups.Count, Is.EqualTo(1));
            Assert.That(first.Steps.All(s => s.GroupKeys.SequenceEqual(new[] { "Shared" })), Is.True);
            Assert.That(second.HitboxLayout.Groups.Count, Is.EqualTo(2));
            Assert.That(second.Steps[0].GroupKeys, Is.EqualTo(new[] { "Shared" }));
            Assert.That(second.Steps[1].GroupKeys, Is.EqualTo(new[] { "Shared", "Shared_Copy" }));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.GroupClipboardKey, clipboard); }
    }

    [Test]
    public void HitboxGroupClipboardRejectsMissingClipboardAndStaleTargets()
    {
        string clipboard = SessionState.GetString(SkillHitboxTimelineAdapter.GroupClipboardKey, "");
        try
        {
            SessionState.EraseString(SkillHitboxTimelineAdapter.GroupClipboardKey);
            var session = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
            var adapter = new SkillHitboxTimelineAdapter(); var draft = session.payloads[0];
            string hit = session.Windows(draft)[0].Start.id, before = JsonUtility.ToJson(session);
            Assert.That(GroupMenuAction(adapter.CreateHitMenu(session, draft, hit), "Paste Group"), Is.Null);
            Assert.That(adapter.PasteGroup(session, draft, hit), Is.False);
            Assert.That(adapter.CopyGroup(session, draft, "Missing"), Is.False);
            Assert.That(adapter.CopyGroup(session, draft, "Shared"), Is.True);
            Assert.That(adapter.PasteGroup(session, draft, "Deleted Hit"), Is.False);
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
            var staleAction = GroupMenuAction(adapter.CreateHitMenu(session, draft, hit), "Paste Group");
            session.Reload(); before = JsonUtility.ToJson(session); staleAction();
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before), "A replaced draft cannot be modified by an old menu.");
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.GroupClipboardKey, clipboard); }
    }

    public IEnumerator HitboxGroupClipboardButtons()
    {
        string clipboard = SessionState.GetString(SkillHitboxTimelineAdapter.GroupClipboardKey, "");
        var previousFocus = EditorWindow.focusedWindow;
        var window = Window(WorkspaceSkill(), out _); Field(window, "hitboxMode", true); Field(window, "selectionLocked", true);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        var hits = session.Windows(session.payloads[0]); panel.SelectHit(session, hits[0].Start.id, false);
        panel.Workspace.hitExpanded = false; panel.Workspace.groupExpanded = true; panel.Workspace.shapeExpanded = false;
        window.titleContent = new GUIContent("Hitbox group clipboard test"); window.Show();
        try
        {
            SessionState.EraseString(SkillHitboxTimelineAdapter.GroupClipboardKey);
            window.position = new Rect(40, 40, 1500, 900); window.Focus(); window.Repaint();
            yield return null; yield return null;
            var click = panel.WorkspaceRects["copyGroup"].center - window.position.position;
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
            Assert.That(SkillHitboxTimelineAdapter.HasCopiedGroup, Is.True);
            panel.SelectHit(session, hits[1].Start.id, false);
            panel.Workspace.hitExpanded = true; panel.Workspace.groupExpanded = false; panel.Workspace.detailsScroll = Vector2.zero;
            window.Repaint(); yield return null; yield return null;
            ClickHitDetailsFoldout(window, panel, "hitGroups"); yield return null; yield return null;
            click = panel.WorkspaceRects["pasteGroup"].center - window.position.position;
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = click });
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = click });
            Assert.That(session.payloads[0].steps[1].GroupKeys, Is.EqualTo(new[] { "Shared", "Shared_Copy" }));
            Assert.That(session.payloads[0].steps[0].GroupKeys, Is.EqualTo(new[] { "Shared" }));
        }
        finally
        {
            SessionState.SetString(SkillHitboxTimelineAdapter.GroupClipboardKey, clipboard);
            if (previousFocus != null) previousFocus.Focus();
        }
    }
}
#endif
