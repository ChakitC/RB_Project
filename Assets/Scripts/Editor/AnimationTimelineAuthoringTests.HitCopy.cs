#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    static PrefabHitboxSkillPayloadDef.HitboxStep CopiedStep(SkillHitboxAuthoringSession.PayloadDraft draft, string id) =>
        draft.steps[draft.startIds.IndexOf(id)];

    [Test]
    public void HitCopyAsNewPreservesSettingsAndSeparatesEveryShape()
    {
        var skill = WorkspaceSkill(); var session = Track(SkillHitboxAuthoringSession.Create(skill));
        var adapter = new SkillHitboxTimelineAdapter(); var draft = session.payloads[0];
        string id = session.Windows(draft)[0].Start.id;
        JsonUtility.FromJsonOverwrite("{\"damageMultiplier\":3.25,\"overrideKnockback\":true,\"knockbackDistance\":4,\"knockbackDuration\":0.3,\"hitLagEnabled\":true,\"hitLagDuration\":0.15,\"cameraShakeStrength\":2,\"cameraShakeDuration\":0.6}", CopiedStep(draft, id));
        draft.hitboxLayout.Groups[0].Shapes.Add(new SkillHitboxLayoutData.HitBoxShapeData { Type = SkillHitboxLayoutData.HitBoxType.Sphere, Radius = 2 });
        var extra = JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(JsonUtility.ToJson(draft.hitboxLayout.Groups[0]));
        extra.GroupKey = "Weapon"; extra.Anchor = SkillHitboxLayoutData.AnchorSpace.AnimatorRoot; extra.AnchorPath = "root/hand";
        draft.hitboxLayout.ReplaceGroups(new() { draft.hitboxLayout.Groups[0], extra });
        Field(CopiedStep(draft, id), "groupKeys", new[] { "Shared", "Weapon" });
        Field(CopiedStep(draft, id), "knockbackProgressCurve", AnimationCurve.EaseInOut(0, 0, 1, 1));
        Field(CopiedStep(draft, id), "cameraShakeStrengthCurve", AnimationCurve.Linear(0, 1, 1, 0));
        Field(CopiedStep(draft, id), "hitLagUseCurve", true);
        Field(CopiedStep(draft, id), "hitLagCurve", AnimationCurve.Linear(0, .2f, 1, 1));
        string originalStep = JsonUtility.ToJson(CopiedStep(draft, id));
        string originalGroup = JsonUtility.ToJson(draft.hitboxLayout.Groups[0]);
        string originalExtra = JsonUtility.ToJson(extra);
        Assert.That(adapter.CopyAsNewHit(session, draft, id), Is.True);
        string copyId = adapter.Workspace.hitId;
        Assert.That(copyId, Is.Not.EqualTo(id)); Assert.That(session.Windows(draft).Count, Is.EqualTo(3));
        var copied = CopiedStep(draft, copyId); var group = draft.hitboxLayout.Groups[2];
        Assert.That(JsonUtility.ToJson(copied), Is.EqualTo(originalStep.Replace("\"Shared\"", "\"Shared_Copy\"").Replace("\"Weapon\"", "\"Weapon_Copy\"")));
        Assert.That(JsonUtility.ToJson(group), Is.EqualTo(originalGroup.Replace("\"Shared\"", "\"Shared_Copy\"")));
        Assert.That(JsonUtility.ToJson(draft.hitboxLayout.Groups[3]), Is.EqualTo(originalExtra.Replace("\"Weapon\"", "\"Weapon_Copy\"")));
        Assert.That(JsonUtility.ToJson(CopiedStep(draft, id)), Is.EqualTo(originalStep));
        group.Shapes[0].Size *= 3; group.Shapes[1].Radius = 9;
        draft.hitboxLayout.Groups[3].Shapes[0].LocalPosition = Vector3.one * 5;
        copied.KnockbackProgressCurve.MoveKey(0, new Keyframe(0, .5f));
        copied.CameraShakeStrengthCurve.MoveKey(0, new Keyframe(0, .4f));
        copied.HitLagCurve.MoveKey(0, new Keyframe(0, .9f));
        Assert.That(JsonUtility.ToJson(CopiedStep(draft, id)), Is.EqualTo(originalStep));
        Assert.That(JsonUtility.ToJson(draft.hitboxLayout.Groups[0]), Is.EqualTo(originalGroup));
        Assert.That(JsonUtility.ToJson(extra), Is.EqualTo(originalExtra));
        Assert.That(adapter.GroupIndex, Is.EqualTo(2)); Assert.That(adapter.ShapeIndex, Is.Zero);
        Assert.That(((PrefabHitboxSkillPayloadDef)skill.payload).HitboxLayout.Groups.Count, Is.EqualTo(1));
    }

    [Test]
    public void HitCopyClipboardKeepsSecondsVfxAndSnapshotAcrossSources()
    {
        string previous = SessionState.GetString(SkillHitboxTimelineAdapter.HitClipboardKey, "");
        try
        {
            var source = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
            var target = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
            target.skill.skillClip.Clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 2, 1));
            var prefab = Prefab(); var adapter = new SkillHitboxTimelineAdapter();
            var draft = source.payloads[0]; var id = source.Windows(draft)[0].Start.id;
            JsonUtility.FromJsonOverwrite("{\"stepStartVfx\":{\"prefab\":{\"instanceID\":" + prefab.GetInstanceID() + "},\"scale\":2},\"impactVfx\":{\"prefab\":{\"instanceID\":" + prefab.GetInstanceID() + "},\"scale\":3,\"spawnPolicy\":2}}", CopiedStep(draft, id));
            string before = JsonUtility.ToJson(source);
            Assert.That(adapter.CopyHit(source, draft, id), Is.True);
            Assert.That(JsonUtility.ToJson(source), Is.EqualTo(before));
            string snapshot = SessionState.GetString(SkillHitboxTimelineAdapter.HitClipboardKey, "");
            Assert.That(snapshot, Does.Contain("GlobalObjectId"));
            // Simulate stale Unity instance IDs after reload/unload; persistent IDs must restore both VFX references.
            SessionState.SetString(SkillHitboxTimelineAdapter.HitClipboardKey,
                System.Text.RegularExpressions.Regex.Replace(snapshot, "\"instanceID\":-?[0-9]+", "\"instanceID\":0"));
            draft.hitboxLayout.Groups[0].Shapes[0].Size = Vector3.one * 99;
            UnityEngine.Object.DestroyImmediate(source);
            Assert.That(adapter.PasteHit(target, target.payloads[0], .3f, out var error), Is.True, error);
            var pasted = target.Windows(target.payloads[0]).Single(w => w.Start.id == adapter.Workspace.hitId);
            Assert.That((pasted.End.time - pasted.Start.time) * 2, Is.EqualTo(.1f).Within(.0001));
            var step = CopiedStep(target.payloads[0], pasted.Start.id);
            Assert.That(step.StepStartVfx.Prefab, Is.SameAs(prefab)); Assert.That(step.StepStartVfx.Scale, Is.EqualTo(2));
            Assert.That(step.ImpactVfx.Prefab, Is.SameAs(prefab)); Assert.That(step.ImpactVfx.Scale, Is.EqualTo(3));
            Assert.That(target.payloads[0].hitboxLayout.Groups[1].Shapes[0].Size, Is.EqualTo(Vector3.one));
            Assert.That(adapter.PasteHit(target, target.payloads[0], .4f, out error), Is.True, error);
            Assert.That(target.payloads[0].hitboxLayout.Groups[2].GroupKey, Is.EqualTo("Shared_Copy2"));
            Assert.That(target.payloads[0].hitboxLayout.Groups[2].Shapes[0], Is.Not.SameAs(target.payloads[0].hitboxLayout.Groups[1].Shapes[0]));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.HitClipboardKey, previous); }
    }

    [Test]
    public void HitCopyPasteUndoRedoSaveAndReopenKeepOriginalUntouched()
    {
        string previous = SessionState.GetString(SkillHitboxTimelineAdapter.HitClipboardKey, "");
        try
        {
            var skill = WorkspaceSkill(); var window = Window(skill, out _);
            var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
            var adapter = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel"); var draft = session.payloads[0];
            string id = session.Windows(draft)[0].Start.id, before = JsonUtility.ToJson(session);
            string asset = EditorJsonUtility.ToJson(skill.payload);
            Assert.That(adapter.CopyHit(session, draft, id), Is.True); Assert.That(session.IsDirty, Is.False);
            Assert.That(adapter.PasteHit(session, draft, .35f, out var error), Is.True, error);
            string after = JsonUtility.ToJson(session);
            Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(asset));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
            Undo.PerformRedo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after));
            Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
            var reopened = Track(SkillHitboxAuthoringSession.Create(skill)); var payload = reopened.payloads.Single();
            Assert.That(payload.steps.Select(s => s.GroupKeys.Single()), Is.EqualTo(new[] { "Shared", "Shared_Copy", "Shared" }));
            Assert.That(reopened.ValidateSave(), Is.Empty);
            Assert.That(reopened.Windows(payload)[1].Start.time, Is.EqualTo(.35f).Within(.0001));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.HitClipboardKey, previous); }
    }

    [Test]
    public void HitCopyRejectsOccupiedRangeMissingGroupAndStaleMenus()
    {
        string previous = SessionState.GetString(SkillHitboxTimelineAdapter.HitClipboardKey, "");
        try
        {
            var session = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
            var adapter = new SkillHitboxTimelineAdapter(); var draft = session.payloads[0];
            string id = session.Windows(draft)[0].Start.id;
            Assert.That(adapter.CopyHit(session, draft, id), Is.True);
            string before = JsonUtility.ToJson(session);
            Assert.That(adapter.PasteHit(session, draft, .15f, out var error), Is.False); StringAssert.Contains("overlaps", error);
            Assert.That(adapter.PasteHit(session, draft, .95f, out error), Is.False);
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
            var stale = GroupMenuAction(adapter.CreateHitMenu(session, draft, id), "Copy as New Hit");
            Assert.That(stale, Is.Not.Null); session.Reload(); before = JsonUtility.ToJson(session); stale();
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
            draft = session.payloads[0]; draft.hitboxLayout.ReplaceGroups(new()); before = JsonUtility.ToJson(session);
            Assert.That(adapter.CopyAsNewHit(session, draft, session.Windows(draft)[0].Start.id), Is.False);
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.HitClipboardKey, previous); }
    }

    [Test]
    public void HitCopyAsNewClonesAllPayloadsSharingTimingInOneUndo()
    {
        var skill = WorkspaceSkill(); var first = (PrefabHitboxSkillPayloadDef)skill.payload;
        var second = Track(UnityEngine.Object.Instantiate(first)); AssetDatabase.AddObjectToAsset(second, skill);
        var composite = Track(ScriptableObject.CreateInstance<CompositeSkillPayloadDef>()); AssetDatabase.AddObjectToAsset(composite, skill);
        foreach (var payload in new[] { first, second }) { var step = new PayloadStep(); step.SetPayload(payload); composite.AddStep(step); }
        skill.payload = composite; EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill);
        var session = Track(SkillHitboxAuthoringSession.Create(skill)); var adapter = new SkillHitboxTimelineAdapter();
        string id = session.Windows(session.payloads[0])[0].Start.id, before = JsonUtility.ToJson(session);
        string clipboard = SessionState.GetString(SkillHitboxTimelineAdapter.HitClipboardKey, "");
        try
        {
            Assert.That(adapter.CopyHit(session, session.payloads[0], id), Is.True);
            Assert.That(adapter.PasteHit(session, session.payloads[0], .35f, out var error), Is.False);
            StringAssert.Contains("shares timing", error);
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.HitClipboardKey, clipboard); }
        Assert.That(adapter.CopyAsNewHit(session, session.payloads[0], id), Is.True);
        foreach (var draft in session.payloads)
        {
            Assert.That(draft.steps.Count, Is.EqualTo(3)); Assert.That(draft.hitboxLayout.Groups.Count, Is.EqualTo(2));
            Assert.That(CopiedStep(draft, adapter.Workspace.hitId).GroupKeys, Is.EqualTo(new[] { "Shared_Copy" }));
            Assert.That(CopiedStep(draft, id).GroupKeys, Is.EqualTo(new[] { "Shared" }));
        }
        string after = JsonUtility.ToJson(session);
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        Undo.PerformRedo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after));
    }

    public IEnumerator HitCopyButtonsCreateIndependentHits()
    {
        string previous = SessionState.GetString(SkillHitboxTimelineAdapter.HitClipboardKey, "");
        var focus = EditorWindow.focusedWindow;
        var window = Window(WorkspaceSkill(), out _); Field(window, "hitboxMode", true); Field(window, "selectionLocked", true);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        panel.SelectHit(session, session.Windows(session.payloads[0])[0].Start.id, false);
        window.titleContent = new GUIContent("Hit copy UI test"); window.Show();
        try
        {
            window.position = new Rect(40, 40, 1500, 950); window.Focus(); window.Repaint();
            yield return null; yield return null;
            void Click(string key)
            {
                var point = panel.WorkspaceRects[key].center - window.position.position;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            }
            Click("copyAsNewHit"); yield return null; yield return null;
            Assert.That(session.payloads[0].steps.Count, Is.EqualTo(3)); Assert.That(panel.GroupIndex, Is.EqualTo(1));
            Click("copyHit"); Assert.That(SkillHitboxTimelineAdapter.HasCopiedHit, Is.True);
            Field(window, "normalizedTime", .4f); window.Repaint(); yield return null; yield return null;
            Click("pasteHit"); yield return null; yield return null;
            Assert.That(session.payloads[0].steps.Count, Is.EqualTo(4)); Assert.That(panel.GroupIndex, Is.EqualTo(2));
        }
        finally { SessionState.SetString(SkillHitboxTimelineAdapter.HitClipboardKey, previous); if (focus != null) focus.Focus(); }
    }
}
#endif
