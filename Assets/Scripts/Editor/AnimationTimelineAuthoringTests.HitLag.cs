#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    public void HitLagBatchSaveUndoAndPreviewClocks()
    {
        var window = BatchShakeWindow(out var skill, out var tool, out var untouched, out var stop);
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var source = (IAnimationVfxTimelineSource)Call(window, "GetSource");
        string vfx = JsonUtility.ToJson(untouched.CreateAnimationData()), blocked = JsonUtility.ToJson(stop.CreateAnimationData());
        var curve = AnimationCurve.Constant(0, 1, 1); curve.postWrapMode = WrapMode.PingPong;
        foreach (var change in new (string field, object value)[] {
            ("Enabled", true), ("Duration", .3f), ("TimeScale", .1f), ("UseCurve", true), ("Curve", curve) })
        {
            string before = EditorJsonUtility.ToJson(hits);
            Assert.That(window.ApplySelectedHitLag(change.field, change.value), Is.True);
            string after = EditorJsonUtility.ToJson(hits);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Assert.That(EditorJsonUtility.ToJson(hits), Is.EqualTo(before));
            Undo.PerformRedo(); Assert.That(EditorJsonUtility.ToJson(hits), Is.EqualTo(after));
        }
        curve.MoveKey(0, new Keyframe(0, 0));
        Assert.That(hits.payloads[0].steps[0].HitLagCurve.Evaluate(0), Is.EqualTo(1));
        Assert.That(hits.payloads[0].steps[0].HitLagCurve, Is.Not.SameAs(hits.payloads[0].steps[1].HitLagCurve));
        Assert.That(JsonUtility.ToJson(untouched.CreateAnimationData()), Is.EqualTo(vfx));
        Assert.That(JsonUtility.ToJson(stop.CreateAnimationData()), Is.EqualTo(blocked));
        Assert.That((skill.Component<PrefabHitboxSkillPayloadDef>()).Steps[0].HitLagEnabled, Is.False);
        Call(window, "BuildCameraShakeRows", source);
        var rows = (IEnumerable)window.GetType().GetField("cameraShakeRows", Hidden).GetValue(window);
        Assert.That(rows.Cast<object>().Count(r => (bool)r.GetType().GetField("HitLag").GetValue(r)), Is.EqualTo(2));
        Assert.That(window.TrySaveAllChanges(out var error), Is.True, error);
        foreach (var step in (skill.Component<PrefabHitboxSkillPayloadDef>()).Steps)
        {
            Assert.That(step.HitLagEnabled, Is.True); Assert.That(step.HitLagDuration, Is.EqualTo(.3f));
            Assert.That(step.HitLagTimeScale, Is.EqualTo(.1f)); Assert.That(step.HitLagCurve.postWrapMode, Is.EqualTo(WrapMode.PingPong));
        }
        hits.Reload(); Assert.That(hits.IsDirty, Is.False); Assert.That(hits.HasConflict(), Is.False);
        var schedule = new TimelineCameraShakeSchedule();
        schedule.Add(0, 1, .2f, 10, CameraShakeStrengthMode.Constant, null);
        schedule.AddHitLag(0, hits.payloads[0].steps[0]);
        float global = Time.timeScale;
        float animation = schedule.Advance(0, .05f);
        var first = schedule.SamplePlayback();
        Assert.That(animation, Is.EqualTo(.005f).Within(.0001f));
        animation += schedule.Advance(animation, .025f);
        Assert.That((schedule.SamplePlayback() - first).sqrMagnitude, Is.GreaterThan(.000001f));
        animation += schedule.Advance(animation, .15f);
        Assert.That(schedule.SamplePlayback(), Is.EqualTo(Vector3.zero), "Shake has expired even though the animation is still slowed.");
        Assert.That(animation, Is.LessThan(.03f));
        Assert.That(Time.timeScale, Is.EqualTo(global), "Preview never changes global time.");
        animation += schedule.Advance(animation, .2f);
        Assert.That(animation, Is.GreaterThan(.12f), "Preview resumes normal speed after the lag.");
        schedule.Advance(0, .05f);
        Assert.That(schedule.SamplePlayback().sqrMagnitude, Is.GreaterThan(0), "Loop/seek resets the preview clock.");
    }

    public void HitLagSchemaUpgradePreservesDrafts()
    {
        var skill = WorkspaceSkill();
        // SerializedProperty array allocation bypasses C# field initializers.
        // Model an imported legacy asset whose newly introduced fields use them.
        using (var so = new SerializedObject(skill.Component<PrefabHitboxSkillPayloadDef>()))
        {
            var steps = so.FindProperty("steps");
            for (int i = 0; i < steps.arraySize; i++)
            {
                var step = steps.GetArrayElementAtIndex(i);
                step.FindPropertyRelative("hitLagDuration").floatValue = .06f;
                step.FindPropertyRelative("hitLagTimeScale").floatValue = .05f;
                step.FindPropertyRelative("hitLagCurve").animationCurveValue = new AnimationCurve();
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var window = Window(skill, out _);
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        var baselineField = hits.GetType().GetField("baselineDraft", Hidden);
        string Strip(string json) => System.Text.RegularExpressions.Regex.Replace(json,
            ",\"hitLagEnabled\":.*?(?=,\"overrideKnockback\":)", "");
        string original = (string)baselineField.GetValue(hits);
        // Strip the nested baseline strings independently, then the direct step fields.
        var snapshot = Newtonsoft.Json.Linq.JObject.Parse(original);
        foreach (var p in snapshot["payloads"])
            p["baseline"] = Strip((string)p["baseline"]);
        // Keep Unity's numeric formatting by serializing through the actual private snapshot type.
        var snapshotType = hits.GetType().GetNestedType("DraftSnapshot", System.Reflection.BindingFlags.NonPublic);
        string migrated = JsonUtility.ToJson(JsonUtility.FromJson(snapshot.ToString(), snapshotType));
        baselineField.SetValue(hits, Strip(migrated));
        foreach (var p in hits.payloads) p.baseline = Strip(p.baseline);
        string before = JsonUtility.ToJson(hits.payloads[0].steps[0]);
        Call(hits, "OnEnable");
        Assert.That(hits.HasConflict(), Is.False); Assert.That(hits.IsDirty, Is.False);
        Assert.That(JsonUtility.ToJson(hits.payloads[0].steps[0]), Is.EqualTo(before));
        using (var so = new SerializedObject(hits))
        {
            so.FindProperty("payloads.Array.data[0].steps.Array.data[0].damageMultiplier").floatValue = 7;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        Call(hits, "OnEnable");
        Assert.That(hits.IsDirty, Is.True); Assert.That(hits.payloads[0].steps[0].DamageMultiplier, Is.EqualTo(7));
        const string a = "{\"groupKeys\":[],\"damageMultiplier\":1,\"hitLagDuration\":0.059999998658895493}";
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(a, a.Replace("895493", "89549")), Is.True);
        Assert.That(AnimationTimelineSnapshotComparer.AreEquivalent(a, a.Replace("0.059999998658895493", "0.07")), Is.False);
    }

    public IEnumerator HitLagTimelinePreviewAndLayout()
    {
        var window = BatchShakeWindow(out _, out var target, out _, out _);
        target.gameObject.AddComponent<Animator>();
        window.ApplySelectedHitLag("Enabled", true); window.ApplySelectedHitLag("Duration", .4f);
        window.ApplySelectedHitLag("TimeScale", .05f);
        var hits = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
        Call(window, "ClearMarkerGroup");
        Field(window, "selectedEventId", "hit:" + hits.payloads[0].startIds[0]);
        Field<SkillHitboxWorkspaceState>(window, "hitboxWorkspace").DetailsFor(hits.payloads[0].source, hits.payloads[0].startIds[0]).hitLag = true;
        Field(window, "selectionLocked", true);
        window.Show(); window.position = new Rect(40, 40, 1280, 900); window.Repaint();
        yield return null; yield return null;
        float global = Time.timeScale;
        Call(window, "PreviewSelectedHitLag", "payloads.Array.data[0].steps.Array.data[0]");
        Assert.That(Field<bool>(window, "isPlaying"), Is.True);
        Assert.That(Field<TimelineCameraShakeSchedule>(window, "timelineFeedbackSchedule").HitLagCount, Is.EqualTo(2));
        Call(window, "PausePreview");
        Assert.That(Time.timeScale, Is.EqualTo(global));
        Call(window, "StopPreview", false);
        Assert.That(Field<TimelineCameraShakeSchedule>(window, "timelineFeedbackSchedule"), Is.Null);

        var rush = RushWorkspaceSkill(); var all = Window(rush, out var rushTarget);
        rushTarget.gameObject.AddComponent<Animator>();
        var rushHits = Field<SkillHitboxAuthoringSession>(all, "hitboxSession");
        using (var so = new SerializedObject(rushHits))
        {
            HitLagAuthoringGUI.SetEnabled(so.FindProperty("payloads.Array.data[0].steps.Array.data[0]"), true);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        Call(all, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(all, "AllSequence");
        var hitSegment = sequence.Segments.Last();
        float hitTime = rushHits.markers.Find(m => m.id == rushHits.payloads[0].startIds[0]).time;
        Call(all, "PreviewSelectedHitLag", "payloads.Array.data[0].steps.Array.data[0]");
        Assert.That(Field<float>(all, "allSeconds"), Is.EqualTo(Mathf.Max(hitSegment.Offset, hitSegment.MarkerTime(hitTime) - .05f)).Within(.0001f));
        Assert.That(Field<TimelineCameraShakeSchedule>(all, "timelineFeedbackSchedule").HitLagCount, Is.EqualTo(1));
        Call(all, "StopPreview", false);
    }
}
#endif
