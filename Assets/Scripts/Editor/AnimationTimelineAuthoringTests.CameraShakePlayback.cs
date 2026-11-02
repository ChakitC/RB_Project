#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineAuthoringTests
{
    public IEnumerator CameraShakeTimelinePlayButtonKeepsFocus()
    {
        var window = Window(Skill(), out var target); target.gameObject.AddComponent<Animator>();
        var camera = Track(ScriptableObject.CreateInstance<CameraShakePreviewWindow>());
        Field(window, "timelineCameraPreview", camera); Field(window, "previewCameraWithTimeline", true);
        window.Show(); window.position = new Rect(40, 40, 1280, 800); window.Focus(); window.Repaint();
        try
        {
            yield return null; yield return null;
            Assert.That(window.TimelinePlayButtonRect.width, Is.GreaterThan(0));
            void ClickPlay()
            {
                var point = window.TimelinePlayButtonRect.center;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            }
            ClickPlay();
            Assert.That(Field<bool>(window, "isPlaying"), Is.True);
            Assert.That(camera.IsTimelinePreview, Is.True, "Timeline Play opens the camera without choosing an event first.");
            Assert.That(EditorWindow.focusedWindow, Is.EqualTo(window));
            ClickPlay();
            Assert.That(Field<bool>(window, "isPlaying"), Is.False);
            Assert.That(camera.IsTimelinePreview, Is.True);
            Assert.That(Field<bool>(camera, "timelinePlaying"), Is.False);
        }
        finally { Call(window, "StopPreview", true); if (camera) camera.Close(); }
    }

    SkillVfxAuthoringEntry AddShakeEffect(SetAnimationVfxData target, int slot, float strength = .7f)
    {
        target.AddPrefabsToSlot(target.FindSlot(slot), new[] { Prefab() });
        var entry = target.FindSlot(slot).GetComponentInChildren<SkillVfxAuthoringEntry>();
        var cue = entry.CreateAnimationData(); cue.cameraShakeStrength = strength; cue.cameraShakeDuration = .35f;
        cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 1;
        entry.Configure(cue); return entry;
    }

    static void AssertTimelineShakePose(CameraShakePreviewWindow camera, TimelineCameraShakeSchedule schedule, float seconds)
    {
        var expected = Field<Vector3>(camera, "basePosition") + Field<Quaternion>(camera, "baseRotation") * schedule.Sample(seconds);
        Assert.That(Vector3.Distance(camera.PreviewCamera.transform.position, expected), Is.LessThan(.00001f));
    }

    public void CameraShakeTimelinePlayFollowsTransport()
    {
        foreach (bool hitbox in new[] { false, true })
        {
            var skill = WorkspaceSkill(); var window = Window(skill, out var target);
            var animator = target.gameObject.AddComponent<Animator>();
            var session = Field<SkillHitboxAuthoringSession>(window, "hitboxSession");
            Field(session.payloads[0].steps[0], "cameraShakeStrength", 1f);
            Field(session.payloads[0].steps[0], "cameraShakeDuration", .6f);
            var effect = AddShakeEffect(target, 0);
            Field(window, "hitboxMode", hitbox);
            Field(window, "previewCameraWithTimeline", true);
            var camera = Track(ScriptableObject.CreateInstance<CameraShakePreviewWindow>());
            Field(window, "timelineCameraPreview", camera);
            string before = JsonUtility.ToJson(session), effectBefore = JsonUtility.ToJson(effect), assetBefore = EditorJsonUtility.ToJson(skill);
            var schedule = window.BuildTimelineCameraSchedule();
            Assert.That(schedule.Count, Is.EqualTo(2), "Hit and VFX are previewed even when the other lane is hidden.");
            Assert.That(schedule.Sample(.09f), Is.EqualTo(Vector3.zero));
            CameraShakePreviewWindow.CreateSignal(1, .6f, 0, CameraShakeStrengthMode.Constant, null).GetSignal(.15f, out var hitOffset, out _);
            CameraShakePreviewWindow.CreateSignal(.7f, .35f, 0, CameraShakeStrengthMode.Constant, null).GetSignal(.05f, out var vfxOffset, out _);
            Assert.That(Vector3.Distance(schedule.Sample(.25f), hitOffset + vfxOffset), Is.LessThan(.00001f));
            try
            {
                Call(window, "PlayPreview", animator, skill.skillClip.Clip);
                Assert.That(camera.IsTimelinePreview && camera.IsShoulderView, Is.True);
                Field(window, "normalizedTime", .25f); Call(window, "SyncTimelineCameraPreview");
                AssertTimelineShakePose(camera, schedule, .25f);
                var paused = camera.PreviewCamera.transform.position;
                Call(window, "PausePreview"); Call(camera, "Tick");
                Assert.That(camera.PreviewCamera.transform.position, Is.EqualTo(paused), "Pause freezes the signal clock.");
                Call(window, "PlayPreview", animator, skill.skillClip.Clip);
                Field(window, "playbackSpeed", .5f);
                Field(window, "lastEditorTime", EditorApplication.timeSinceStartup - .2);
                Field(window, "nextPreviewUpdateTime", 0d); Call(window, "OnEditorUpdate");
                float time = Field<float>(window, "normalizedTime");
                Assert.That(time, Is.InRange(.34f, .4f)); AssertTimelineShakePose(camera, schedule, time);
                Call(window, "StopPreview", true);
                Assert.That(camera.IsTimelinePreview, Is.False);
                Call(camera, "Tick");
                Assert.That(camera.PreviewCamera.transform.position, Is.EqualTo(Field<Vector3>(camera, "basePosition")));
                Assert.That(JsonUtility.ToJson(session), Is.EqualTo(before));
                Assert.That(JsonUtility.ToJson(effect), Is.EqualTo(effectBefore));
                Assert.That(EditorJsonUtility.ToJson(skill), Is.EqualTo(assetBefore));

                // Replaying reads edited draft values; loop wrap does not keep the old tail.
                var cue = effect.CreateAnimationData(); cue.cameraShakeDisabled = true; effect.Configure(cue);
                Field(session.payloads[0].steps[0], "cameraShakeStrength", 2f);
                Field(window, "loopPlayback", true); Field(window, "playbackSpeed", 1f);
                Call(window, "PlayPreview", animator, skill.skillClip.Clip);
                Assert.That(Field<TimelineCameraShakeSchedule>(camera, "timelineSchedule").Count, Is.EqualTo(1));
                Field(window, "normalizedTime", .99f); Field(window, "lastEditorTime", EditorApplication.timeSinceStartup - .04);
                Field(window, "nextPreviewUpdateTime", 0d); Call(window, "OnEditorUpdate");
                Assert.That(Field<float>(window, "normalizedTime"), Is.LessThan(.1f));
                Assert.That(camera.PreviewCamera.transform.position, Is.EqualTo(Field<Vector3>(camera, "basePosition")));
                Call(window, "ScrubTo", .4f); Assert.That(camera.IsTimelinePreview, Is.False);
                Call(window, "StopPreview", true);
                Field(window, "previewCameraWithTimeline", false);
                Call(window, "PlayPreview", animator, skill.skillClip.Clip);
                Assert.That(camera.IsTimelinePreview, Is.False, "Camera toggle disables linking.");
                Call(window, "StopPreview", true);
            }
            finally { Call(window, "StopPreview", true); if (camera) camera.Close(); }
        }
    }

    public void CameraShakeTimelineRushAndCutsceneClocks()
    {
        var skill = RushWorkspaceSkill(); var window = Window(skill, out var target);
        target.gameObject.AddComponent<Animator>();
        var draft = Field<AnimationTimelineDraftSession>(window, "timelineDraft");
        var main = draft.Source("main");
        target.SetActiveAuthoringEntry("main"); AddShakeEffect(target, 0);
        foreach (string id in new[] { SkillTargetRushSettings.StartEntry, SkillTargetRushSettings.LoopEntry })
        {
            var source = draft.Source(id);
            if (source.MarkerCount == 0)
            {
                source.Transition.SerializedEvents.AddEvent(.2f, name: Name(CombatTimelineEventName.Vfx));
                source.Transition.SerializedEvents.Events = null;
            }
            target.SetActiveAuthoringEntry(id); target.LoadTimelineVfxData(source); AddShakeEffect(target, 0);
        }
        target.SetActiveAuthoringEntry("main");
        Call(window, "SetAllEntriesView", true);
        var sequence = (TargetRushTimelineSequence)Call(window, "AllSequence");
        var schedule = window.BuildTimelineCameraSchedule();
        Assert.That(schedule.Count, Is.EqualTo(3));
        foreach (var segment in sequence.Segments)
        {
            float time = segment.MarkerTime(.2f) + .05f;
            CameraShakePreviewWindow.CreateSignal(.7f, .35f, 0, CameraShakeStrengthMode.Constant, null).GetSignal(.05f, out var expected, out _);
            Assert.That(Vector3.Distance(schedule.Sample(time), expected), Is.LessThan(.00001f), segment.Id);
        }
        var loop = sequence.Segments[1];
        Assert.That(schedule.Sample(loop.MarkerTime(.2f) + loop.Duration / loop.Cycles + .05f), Is.EqualTo(Vector3.zero), "Rush Loop media spawns once, not on every pose cycle.");

        var cutSkill = CutsceneSkill(); var cutWindow = Window(cutSkill, out var cutTarget);
        cutTarget.gameObject.AddComponent<Animator>();
        var cutActor = Track(new GameObject("Cutscene actor")); cutActor.AddComponent<Animator>();
        using (var so = new SerializedObject(cutTarget))
        { so.FindProperty("cutsceneCharacterRoot").objectReferenceValue = cutActor.transform; so.ApplyModifiedPropertiesWithoutUndo(); }
        var cutDraft = Field<AnimationTimelineDraftSession>(cutWindow, "timelineDraft");
        cutTarget.SetActiveAuthoringEntry("main"); AddShakeEffect(cutTarget, 0);
        var secondary = cutDraft.Source(); ((IAnimationVfxTimelineMultiMode)secondary).SetMode(true);
        cutTarget.SetActiveAuthoringEntry("cutscene"); cutTarget.LoadTimelineVfxData(secondary); AddShakeEffect(cutTarget, 0);
        cutTarget.SetActiveAuthoringEntry("main");
        schedule = cutWindow.BuildTimelineCameraSchedule();
        Assert.That(schedule.Count, Is.EqualTo(2));
        Assert.That(schedule.Sample(.35f).magnitude, Is.GreaterThan(0));
        Assert.That(schedule.Sample(1.25f).magnitude, Is.GreaterThan(0));
        Assert.That(schedule.Sample(.8f), Is.EqualTo(Vector3.zero));
    }

    public void CameraShakeTimelineOwnershipAndCleanup()
    {
        var window = Window(Skill(), out var target); var other = Window(Skill(), out var otherTarget);
        var camera = Track(ScriptableObject.CreateInstance<CameraShakePreviewWindow>());
        camera.Show();
        var schedule = new TimelineCameraShakeSchedule(); schedule.Add(0, 1, .5f, 12, CameraShakeStrengthMode.Constant, null);
        camera.BeginTimeline(window, target, schedule);
        camera.SampleTimeline(window, .04f, true);
        var changed = camera.PreviewCamera.transform.position;
        camera.SampleTimeline(other, .2f, true); Assert.That(camera.PreviewCamera.transform.position, Is.EqualTo(changed));
        camera.EndTimeline(other); Assert.That(camera.IsTimelinePreview, Is.True);
        camera.BeginTimeline(other, otherTarget, schedule);
        camera.EndTimeline(window); Assert.That(camera.IsTimelinePreview, Is.True);
        Field(other, "timelineCameraPreview", camera);
        Call(other, "OnDisable"); Assert.That(camera.IsTimelinePreview, Is.False);
        var cam = camera.PreviewCamera;
        camera.Close(); Assert.That(cam == null, Is.True);
    }
}
#endif
