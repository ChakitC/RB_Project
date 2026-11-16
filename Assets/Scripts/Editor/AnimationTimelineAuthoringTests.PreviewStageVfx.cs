#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed partial class AnimationTimelineAuthoringTests
{
    [TestCase(AnimationVfxAnchor.CasterRoot, AnimationVfxAnchorMode.WorldSpace)]
    [TestCase(AnimationVfxAnchor.CasterRoot, AnimationVfxAnchorMode.FollowAnchor)]
    [TestCase(AnimationVfxAnchor.GenericBone, AnimationVfxAnchorMode.WorldSpace)]
    [TestCase(AnimationVfxAnchor.GenericBone, AnimationVfxAnchorMode.FollowAnchor)]
    public void TimelineVfxPreviewStaysInOwningScene(AnimationVfxAnchor anchor, AnimationVfxAnchorMode mode)
    {
        var template = Track(new GameObject("Stage particles"));
        var particles = template.AddComponent<ParticleSystem>();
        var main = particles.main; main.startLifetime = 3; main.startSpeed = 0; main.loop = false;
        var emission = particles.emission; emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0, 5) });
        var shape = particles.shape; shape.enabled = false;
        string path = folder + "/StageParticles.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(template, path);
        Object.DestroyImmediate(template);
        var bytes = File.ReadAllBytes(path);
        var scene = EditorSceneManager.NewPreviewScene();
        var nextScene = EditorSceneManager.NewPreviewScene();
        var actor = new GameObject("Isolated author");
        SceneManager.MoveGameObjectToScene(actor, scene);
        SkillVfxAuthoringEntry entry = null;
        try
        {
            actor.AddComponent<Animator>();
            var bone = new GameObject("Bone"); bone.transform.SetParent(actor.transform, false);
            var tool = actor.AddComponent<SetAnimationVfxData>();
            Field(tool, "characterRoot", actor.transform);
            tool.SetTimelineSource(Skill(), "main");
            tool.AddPrefabsToSlot(tool.FindSlot(0), new[] { prefab });
            entry = tool.GetComponentInChildren<SkillVfxAuthoringEntry>(true);
            var cue = entry.CreateAnimationData(); cue.anchor = anchor; cue.anchorMode = mode;
            cue.customAnchorPath = "Bone"; cue.lifetimeMode = VfxLifetimeMode.Explicit; cue.explicitLifetime = 2;
            entry.Configure(cue);

            Assert.That(entry.SampleTimelinePreview(.2f, -1, false, 0, true), Is.True);
            var preview = Field<GameObject>(entry, "visualPreviewRoot");
            Assert.That(preview.scene, Is.EqualTo(scene), "Unparented playback must render in the author's preview stage.");
            Assert.That(preview.GetComponent<ParticleSystem>().particleCount, Is.GreaterThan(0));
            if (mode == AnimationVfxAnchorMode.WorldSpace || anchor == AnimationVfxAnchor.GenericBone)
                Assert.That(preview.transform.parent, Is.Null, "Scene ownership must not change anchor semantics.");

            // Stage exit stops sampling before moving its author; cached roots remain.
            entry.StopTimelinePreview();
            SceneManager.MoveGameObjectToScene(actor, nextScene);
            Assert.That(entry.SampleTimelinePreview(.3f, -1, false, 0, false), Is.True);
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot"), Is.SameAs(preview));
            Assert.That(preview.scene, Is.EqualTo(nextScene));
            Assert.That(preview.GetComponent<ParticleSystem>().particleCount, Is.GreaterThan(0));
            entry.PlayVisualPreview();
            Assert.That(Field<bool>(entry, "visualPreviewActive"), Is.True);
            Assert.That(Field<GameObject>(entry, "visualPreviewRoot").scene, Is.EqualTo(nextScene));
            entry.StopVisualPreview();
            Assert.That(preview == null, Is.True);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }
        finally
        {
            if (entry != null) entry.StopVisualPreview();
            Object.DestroyImmediate(actor);
            EditorSceneManager.ClosePreviewScene(scene);
            EditorSceneManager.ClosePreviewScene(nextScene);
        }
    }
}
#endif
