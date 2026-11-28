#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    [TestCase(-1)]
    [TestCase(0)]
    public void AddHitAlwaysCreatesIndependentGroupAndSelectsShape(int selectedGroup)
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out _);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        var draft = session.payloads[0]; string original = JsonUtility.ToJson(draft.hitboxLayout.Groups[0]);
        panel.GroupIndex = selectedGroup; panel.Workspace.groupExpanded = panel.Workspace.shapeExpanded = false;
        Field(window, "normalizedTime", .35f);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        Assert.That(draft.steps[draft.startIds.IndexOf(panel.Workspace.hitId)].GroupKeys, Is.EqualTo(new[] { "Group01" }));
        Assert.That(panel.GroupIndex, Is.EqualTo(1)); Assert.That(panel.ShapeIndex, Is.Zero);
        Assert.That(panel.Workspace.groupExpanded && panel.Workspace.shapeExpanded, Is.True);
        var first = draft.hitboxLayout.Groups[1];
        Assert.That(first.Anchor, Is.EqualTo(SkillHitboxLayoutData.AnchorSpace.CasterRoot));
        Assert.That(first.Shapes.Single().Type, Is.EqualTo(SkillHitboxLayoutData.HitBoxType.Capsule));
        Assert.That(first.Shapes[0].LocalPosition, Is.EqualTo(new Vector3(0, 1, 1)));
        first.Shapes[0].Radius = 3;
        Field(window, "normalizedTime", .48f);
        Assert.That(window.TryAddHitAtPlayhead(out error), Is.True, error);
        Assert.That(draft.steps[draft.startIds.IndexOf(panel.Workspace.hitId)].GroupKeys, Is.EqualTo(new[] { "Group02" }));
        Assert.That(panel.GroupIndex, Is.EqualTo(2)); Assert.That(panel.ShapeIndex, Is.Zero);
        Assert.That(draft.hitboxLayout.Groups[2].Shapes[0].Radius, Is.EqualTo(.5f));
        Assert.That(JsonUtility.ToJson(draft.hitboxLayout.Groups[0]), Is.EqualTo(original));
        Assert.That(draft.steps.First().GroupKeys, Is.EqualTo(new[] { "Shared" }));
        Assert.That(draft.steps.Last().GroupKeys, Is.EqualTo(new[] { "Shared" }));
        Assert.That((skill.Component<PrefabHitboxSkillPayloadDef>()).HitboxLayout.Groups.Count, Is.EqualTo(1));
        Assert.That(session.ValidateSave(), Is.Empty);
    }

    [Test]
    public void AddHitUndoRedoSaveReopensWithIndependentGroup()
    {
        var skill = WorkspaceSkill(); var window = Window(skill, out _);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        Field(window, "normalizedTime", .35f);
        string before = JsonUtility.ToJson(session), asset = EditorJsonUtility.ToJson(skill.payload);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        string after = JsonUtility.ToJson(session);
        Assert.That(EditorJsonUtility.ToJson(skill.payload), Is.EqualTo(asset));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
        Undo.PerformRedo(); Assert.That(JsonUtility.ToJson(session), Is.EqualTo(after));
        Assert.That(window.TrySaveAllChanges(out error), Is.True, error);
        var reopened = Track(SkillHitboxAuthoringSession.Create(skill)); var draft = reopened.payloads[0];
        Assert.That(draft.steps.Select(s => s.GroupKeys.Single()), Is.EqualTo(new[] { "Shared", "Group01", "Shared" }));
        Assert.That(draft.hitboxLayout.Groups[1].Shapes.Single().Type, Is.EqualTo(SkillHitboxLayoutData.HitBoxType.Capsule));
        Assert.That(reopened.ValidateSave(), Is.Empty);
    }

    [Test]
    public void AddHitFirstWindowPreservesUnusedGroups()
    {
        var session = Track(SkillHitboxAuthoringSession.Create(WorkspaceSkill()));
        var draft = session.payloads[0]; var panel = new SkillHitboxTimelineAdapter();
        foreach (var hit in session.Windows(draft).ToArray()) session.RemoveWindow(hit);
        string original = JsonUtility.ToJson(draft.hitboxLayout.Groups[0]);
        panel.AddHit(session, draft, .35f);
        Assert.That(draft.steps.Single().GroupKeys, Is.EqualTo(new[] { "Group01" }));
        Assert.That(draft.hitboxLayout.Groups.Count, Is.EqualTo(2));
        Assert.That(JsonUtility.ToJson(draft.hitboxLayout.Groups[0]), Is.EqualTo(original));
        Assert.That(panel.GroupIndex, Is.EqualTo(1)); Assert.That(panel.ShapeIndex, Is.Zero);
    }

    [Test]
    public void AddHitInsideAnotherHitSelectsIndependentGroup()
    {
        var window = Window(WorkspaceSkill(), out _);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        panel.GroupIndex = panel.ShapeIndex = -1; Field(window, "normalizedTime", .15f);
        Assert.That(window.TryAddHitAtPlayhead(out var error), Is.True, error);
        Assert.That(session.ValidateSave(), Is.Empty);
        Assert.That(panel.GroupIndex, Is.EqualTo(1)); Assert.That(panel.ShapeIndex, Is.Zero);
    }

    public IEnumerator HitboxShapeToolKeysWorkInTimelineAndScene()
    {
        var previous = EditorWindow.focusedWindow;
        var window = Window(WorkspaceSkill(), out _);
        Field(window, "selectionLocked", true);
        Field(window, "hitboxMode", true);
        // Window() detaches scene callbacks for headless fixtures.
        Call(window, "InitializeHitboxAuthoring");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var scene = EditorWindow.GetWindow<SceneView>();
        var originalRotation = scene.rotation;
        var originalPivot = scene.pivot;
        var originalTool = Tools.current;
        void Key(EditorWindow owner, KeyCode code, EventModifiers modifiers = EventModifiers.None)
        {
            owner.SendEvent(new Event { type = EventType.KeyDown, keyCode = code, modifiers = modifiers });
            owner.SendEvent(new Event { type = EventType.KeyUp, keyCode = code, modifiers = modifiers });
        }
        try
        {
            window.Show(); window.position = new Rect(40, 40, 1500, 900); window.Focus();
            yield return null; yield return null;
            panel.GroupIndex = panel.ShapeIndex = 0;
            string before = JsonUtility.ToJson(session);
            Key(window, KeyCode.E);
            Assert.That(panel.SceneHandles.Mode, Is.EqualTo(SkillHitboxSceneHandles.EditMode.Rotate), "Timeline E");
            Key(window, KeyCode.R, EventModifiers.Shift);
            Assert.That(panel.SceneHandles.Mode, Is.EqualTo(SkillHitboxSceneHandles.EditMode.Rotate), "Modified key");
            EditorGUIUtility.editingTextField = true;
            try { Key(window, KeyCode.W); }
            finally { EditorGUIUtility.editingTextField = false; }
            Assert.That(panel.SceneHandles.Mode, Is.EqualTo(SkillHitboxSceneHandles.EditMode.Rotate), "Text entry");
            scene.Focus(); yield return null;
            var point = new Vector2(100, 100);
            scene.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
            scene.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            Assert.That(EditorWindow.focusedWindow, Is.SameAs(scene), "Focus the scene viewport");
            Key(scene, KeyCode.R);
            Assert.That(panel.SceneHandles.Mode, Is.EqualTo(SkillHitboxSceneHandles.EditMode.Size), "Scene R");
            Key(scene, KeyCode.W);
            Assert.That(panel.SceneHandles.Mode, Is.EqualTo(SkillHitboxSceneHandles.EditMode.Move), "Scene W");
            scene.SendEvent(new Event { type = EventType.MouseDown, button = 1, mousePosition = point });
            var delta = new Vector2(24, 8);
            try
            {
                scene.SendEvent(new Event { type = EventType.MouseDrag, button = 1, mousePosition = point + delta, delta = delta });
                Key(scene, KeyCode.E);
            }
            finally { scene.SendEvent(new Event { type = EventType.MouseUp, button = 1, mousePosition = point + delta }); }
            Assert.That(panel.SceneHandles.Mode, Is.EqualTo(SkillHitboxSceneHandles.EditMode.Move), "Right mouse navigation");
            Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before), "Changing tools must preserve the draft.");
        }
        finally
        {
            scene.rotation = originalRotation;
            scene.pivot = originalPivot;
            Tools.current = originalTool;
            if (previous != null) previous.Focus();
        }
    }

    public IEnumerator AddHitToolbarSelectsNewShapeOnEveryClick()
    {
        var window = Window(WorkspaceSkill(), out _);
        Field(window, "hitboxMode", true); Field(window, "selectionLocked", true);
        var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var panel = Field<SkillHitboxTimelineAdapter>(window, "hitboxPanel");
        var previous = EditorWindow.focusedWindow;
        window.titleContent = new GUIContent("Add Hit UI test"); window.Show();
        try
        {
            window.position = new Rect(40, 40, 1500, 950); window.Focus();
            int groupIndex = 1;
            foreach (float time in new[] { .35f, .48f })
            {
                panel.GroupIndex = panel.ShapeIndex = -1;
                panel.Workspace.groupExpanded = panel.Workspace.shapeExpanded = false;
                Field(window, "normalizedTime", time); window.Repaint();
                yield return null; yield return null;
                var point = window.HitboxAddButtonRect.center;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
                yield return null; yield return null;
                Assert.That(panel.GroupIndex, Is.EqualTo(groupIndex++)); Assert.That(panel.ShapeIndex, Is.Zero);
                Assert.That(panel.Workspace.groupExpanded && panel.Workspace.shapeExpanded, Is.True);
                Assert.That(session.payloads[0].steps[session.payloads[0].startIds.IndexOf(panel.Workspace.hitId)].GroupKeys.Single(),
                    Is.EqualTo(session.payloads[0].hitboxLayout.Groups[panel.GroupIndex].GroupKey));
            }
            Assert.That(session.payloads[0].steps.Count, Is.EqualTo(4));
        }
        finally { if (previous != null) previous.Focus(); }
    }
}
#endif
