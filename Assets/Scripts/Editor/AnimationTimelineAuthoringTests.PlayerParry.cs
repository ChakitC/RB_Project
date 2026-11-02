#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    SkillDefinition PlayerParryCombo()
    {
        var child = WorkspaceSkill(); var combo = Skill(); combo.comboEnabled = true;
        Field(combo, "comboSteps", new List<SkillComboStep> { new(child, "guard-step", new Vector2(.5f, .8f), false) });
        EditorUtility.SetDirty(combo); AssetDatabase.SaveAssetIfDirty(combo); return combo;
    }

    public void PlayerParryWindowAuthoring()
    {
        var combo = PlayerParryCombo(); var draft = Session(combo, "guard-step");
        var source = draft.Source();
        Assert.That(((IPlayerParryTimelineSource)source).PlayerParryEnabled, Is.False);
        Assert.That(source.Lanes.Count(l => l.Label == "Player Parry Window"), Is.EqualTo(1));
        draft.Record(source, "Enable Player Parry"); ((IPlayerParryTimelineSource)source).SetPlayerParryEnabled(true);
        var lane = source.Lanes.Single(l => l.Label == "Player Parry Window");
        Assert.That(lane.GetRangeValue(source, 0), Is.EqualTo(new Vector2(.1f, .3f)));
        Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
        Assert.That(((IPlayerParryTimelineSource)draft.Source()).PlayerParryEnabled, Is.False);
        Undo.PerformRedo(); source = draft.Source();
        lane = source.Lanes.Single(l => l.Label == "Player Parry Window");
        lane.SetRangeValue(source, 0, new Vector2(.2f, .4f)); lane.AddRange(new Vector2(.6f, .8f));
        Assert.That(combo.ComboSteps[0].playerParryEnabled, Is.False, "Asset untouched until Save.");
        Assert.That(draft.Commit(out var error), Is.True, error);
        var saved = combo.ComboSteps[0];
        Assert.That(saved.playerParryWindowsN, Is.EqualTo(new[] { new Vector2(.2f,.4f), new Vector2(.6f,.8f) }));
        Assert.That(saved.IsPlayerParryWindowOpen(.2f), Is.True);
        Assert.That(saved.IsPlayerParryWindowOpen(.4f), Is.False);
        Assert.That(saved.IsPlayerParryWindowOpen(.7f), Is.True);
        source = draft.Source(); ((IPlayerParryTimelineSource)source).SetPlayerParryEnabled(false);
        Assert.That(draft.Commit(out error), Is.True, error);
        Assert.That(combo.ComboSteps[0].playerParryWindowsN, Is.EqualTo(saved.playerParryWindowsN), "Disabling retains ranges.");
        Assert.That(combo.ComboSteps[0].IsPlayerParryWindowOpen(.2f), Is.False);
        string json = EditorJsonUtility.ToJson(combo);
        string old = json.Replace("\"playerParryEnabled\":false,", "");
        // Empty legacy settings compare equal; configured ranges remain significant.
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(json, old), Is.True);
        ((IPlayerParryTimelineSource)source).SetPlayerParryEnabled(true);
        lane = source.Lanes.Single(l => l.Label == "Player Parry Window"); lane.RemoveRange(0);
        Assert.That(draft.Commit(out error), Is.True, error);
        Assert.That(combo.ComboSteps[0].playerParryWindowsN.Length, Is.EqualTo(1));
    }

    public IEnumerator PlayerParryWindowLayout()
    {
        var combo = PlayerParryCombo(); combo.SetComboPlayerParryEnabled("guard-step", true);
        var window = Window(combo, out var target); target.SetTimelineSource(combo, "guard-step");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        Field(window, "selectionLocked", true); window.Show(); window.position = new Rect(40,40,1280,900);
        window.Repaint(); yield return null; yield return null;
        var tracks = (IEnumerable)window.GetType().GetField("tracks", Hidden).GetValue(window);
        int track = tracks.Cast<object>().ToList().FindIndex(t => (string)t.GetType().GetField("Label").GetValue(t) == "Player Parry Window");
        Assert.That(track, Is.GreaterThanOrEqualTo(0));
        Call(window, "SelectRange", track, 0); window.Repaint(); yield return null;
        Assert.That(((IPlayerParryTimelineSource)source).PlayerParryEnabled, Is.True);
        var before = source.Lanes.Single(l => l.Label == "Player Parry Window").GetRangeValue(source, 0);
        var point = window.PlayerParryRangeBodyRect.center;
        Assert.That(window.PlayerParryRangeBodyRect.width, Is.GreaterThan(20));
        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
        window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = point + Vector2.right * 60, delta = Vector2.right * 60 });
        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point + Vector2.right * 60 });
        source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        var moved = source.Lanes.Single(l => l.Label == "Player Parry Window").GetRangeValue(source, 0);
        Assert.That(moved.x, Is.GreaterThan(before.x));
        Assert.That(moved.y - moved.x, Is.EqualTo(before.y - before.x).Within(.0001f));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
    }
}
#endif
