#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SkillAerialRootContinuityTests
{
    public static IEnumerator Verify(bool cancel, bool turn = false, bool startTurn = false, float recoilAimDistance = -1f)
    {
        float previousScale = Time.timeScale;
        Time.timeScale = 1f;
        try
        {
            EditorSceneManager.LoadSceneInPlayMode("Assets/Tests/DefensiveParry/TestSkill.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var harness = Object.FindFirstObjectByType<DefensiveParryTestHarness>();
            float deadline = Time.realtimeSinceStartup + 10f;
            while (harness.IsResetting && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(harness.IsResetting, Is.False);
            int index = System.Array.FindIndex(harness.testPlayers, d => d != null && d.characterName == "Aires");
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            Assert.That(harness.SelectPlayer(index), Is.True);
            while (harness.IsResetting && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(harness.IsResetting, Is.False);
            yield return null;
            harness.SetTestControlsOpen(true);
            var actor = harness.Player;
            actor.cc.enabled = false;
            actor.transform.SetPositionAndRotation(new Vector3(-10f, .065f, -10f), Quaternion.identity);
            actor.cc.enabled = true;
            var aim = actor.gameObject.AddComponent<WeaponAimTestSource>();
            aim.Owner = actor; aim.Point = new Vector3(-10f, 0f, -4f); aim.Forward = Vector3.forward;
            actor.WeaponAim = aim;
            var animator = actor.GetComponentInChildren<CharacterVisualController>(true).ModelAnimator;
            var root = animator.GetComponentsInChildren<Transform>(true).First(t => t.name == "root");
            var brain = actor.AnimBrain;
            Assert.That(actor.SkillManager.TryStartCastSlot(0).Started, Is.True);
            if (startTurn)
            {
                // Change aim after admission to prove Start follows live aim, not its initial snapshot.
                aim.Forward = Vector3.right;
                aim.Point = actor.transform.position + Vector3.right * 6f;
                Quaternion original = actor.transform.rotation;
                float startedAt = Time.time;
                while (Time.time - startedAt < .2f) yield return new WaitForEndOfFrame();
                Assert.That(brain.IsAerialSkillStart, Is.True);
                Assert.That(Quaternion.Angle(original, actor.transform.rotation), Is.InRange(10f, 89f));
                Assert.That(actor.stateHub.CanMove() || actor.stateHub.CanShoot(), Is.False);
                int token = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                try
                {
                    Quaternion paused = actor.transform.rotation;
                    aim.Forward = Vector3.forward;
                    yield return new WaitForSecondsRealtime(.1f);
                    Assert.That(Quaternion.Angle(paused, actor.transform.rotation), Is.LessThan(.01f));
                    Assert.That(brain.IsAerialSkillStart, Is.True);
                }
                finally { GlobalTimeScaleManager.Instance.ReleasePauseToken(token); }
                aim.Forward = Vector3.right;
            }
            deadline = Time.realtimeSinceStartup + 5f;
            while (!brain.IsAerialSkillLoop && Time.realtimeSinceStartup < deadline)
                yield return new WaitForEndOfFrame();
            Assert.That(brain.IsAerialSkillLoop, Is.True);
            if (startTurn)
                Assert.That(Quaternion.Angle(actor.transform.rotation, Quaternion.LookRotation(Vector3.right)), Is.LessThan(5f));
            float hoverHeight = actor.transform.position.y;
            Assert.That(hoverHeight, Is.InRange(3f, 4.5f));
            for (int i = 0; i < 24; i++)
            {
                yield return new WaitForEndOfFrame();
                Assert.That(brain.IsAerialSkillLoop, Is.True);
                Assert.That(brain.RootMotionActive, Is.False, "Player movement owns hover translation.");
                Assert.That(Mathf.Abs(root.localPosition.y), Is.LessThan(.15f), "Source height must not be applied a second time to the skeleton.");
                Assert.That(actor.transform.position.y, Is.EqualTo(hoverHeight).Within(.02f));
                Assert.That(actor.stateHub.CanMove() && actor.stateHub.CanShoot(), Is.True);
            }
            Vector3 expectedLanding = default;
            if (recoilAimDistance >= 0f)
            {
                aim.Point = actor.transform.position + Vector3.forward * recoilAimDistance;
                aim.Point = new Vector3(aim.Point.x, 0f, aim.Point.z);
                var definition = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/Data/Skills/Aires/Aires_Skill_2.asset");
                var cache = typeof(SkillDefinition).Assembly.GetType("TargetedSkillRootMotionTrajectoryCache", true);
                object[] arguments = { definition.skillClip.Clip, animator, null, null };
                Assert.That((bool)cache.GetMethod("TryGetWithVerticalMotion").Invoke(null, arguments), Is.True,
                    arguments[3] as string);
                var path = (TargetedSkillRootMotionTrajectory)arguments[2];
                Assert.That(path.TrySample(definition.Aerial.impactNormalized, out var contact), Is.True);
                Assert.That(path.TrySample(1f, out var finish), Is.True);
                Quaternion rotation = Quaternion.FromToRotation(
                    Vector3.ProjectOnPlane(contact.localPosition, Vector3.up).normalized, Vector3.forward);
                expectedLanding = aim.Point + rotation * Vector3.ProjectOnPlane(finish.localPosition - contact.localPosition, Vector3.up);
            }
            if (turn)
            {
                aim.Forward = Vector3.right;
                aim.Point = actor.transform.position + Vector3.right * 6f;
                Quaternion beforeTurn = actor.transform.rotation;
                yield return new WaitForEndOfFrame();
                Assert.That(Quaternion.Angle(beforeTurn, actor.transform.rotation), Is.LessThan(89f), "Loop must not snap 90 degrees in one frame.");
                yield return new WaitForSeconds(.45f);
                Assert.That(Quaternion.Angle(actor.transform.rotation, Quaternion.LookRotation(Vector3.right)), Is.LessThan(8f));
                int pause = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                try
                {
                    Quaternion paused = actor.transform.rotation;
                    aim.Forward = Vector3.back;
                    yield return new WaitForSecondsRealtime(.1f);
                    Assert.That(Quaternion.Angle(paused, actor.transform.rotation), Is.LessThan(.01f));
                }
                finally { GlobalTimeScaleManager.Instance.ReleasePauseToken(pause); }
                aim.Forward = Vector3.right;
                aim.Point = new Vector3(actor.transform.position.x, 0f, actor.transform.position.z + 6f);
                Quaternion beforeCast = actor.transform.rotation;
                var cast = actor.SkillManager.TryStartCastSlot(0);
                Assert.That(cast.Started, Is.True);
                Assert.That(Quaternion.Angle(beforeCast, actor.transform.rotation), Is.LessThan(.01f), "Pressing Cast must not snap facing.");
                deadline = Time.realtimeSinceStartup + 2f;
                while (brain.IsAerialSkillLoop && Time.realtimeSinceStartup < deadline) yield return new WaitForEndOfFrame();
                Assert.That(brain.IsAerialSkillActive, Is.True);
                aim.Forward = Vector3.back;
                aim.Point = actor.transform.position - Vector3.forward * 6f;
                bool checkedLockedFacing = false;
                while (brain.IsAerialSkillActive && Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForEndOfFrame();
                    if (brain.TryGetSkillAnimationPhase(cast.RequestId, out var phase, out float normalized) &&
                        phase == SkillAnimationPhase.Hit && normalized > .25f)
                    {
                        Assert.That(Quaternion.Angle(actor.transform.rotation, Quaternion.identity), Is.LessThan(.2f), "Cast/recoil keep the originally captured aim.");
                        checkedLockedFacing = true;
                    }
                }
                Assert.That(checkedLockedFacing, Is.True);
            }
            else if (cancel)
                Assert.That(actor.SkillManager.TryCancelActiveCast(SkillCastCancelReason.Stunned), Is.True);
            else
                Assert.That(actor.SkillManager.TryStartCastSlot(0).Started, Is.True);
            deadline = Time.realtimeSinceStartup + 5f;
            while (brain.IsAerialSkillActive && Time.realtimeSinceStartup < deadline)
                yield return new WaitForEndOfFrame();
            Assert.That(brain.IsAerialSkillActive, Is.False);
            if (recoilAimDistance >= 0f)
                Assert.That(Vector3.ProjectOnPlane(actor.transform.position - expectedLanding, Vector3.up).magnitude,
                    Is.LessThan(.15f), "Live cast must land at aim plus the unscaled source recoil.");
            yield return null; yield return new WaitForEndOfFrame();
            Assert.That(animator.applyRootMotion, Is.False, "Release extraction on normal exit and on inactive-policy cancellation.");
            Assert.That(actor.VerticalMotor.GravitySuspended, Is.False);
            Assert.That(Mathf.Abs(root.localPosition.y), Is.LessThan(.15f));
        }
        finally { Time.timeScale = previousScale; }
    }
}
#endif
