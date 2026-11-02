using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class SpacebarParryHudTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void LeftCameraMovesAuthoredBannerClearOfPairAndRestoresOnUnbindOrDisable()
    {
        var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Spain/UI/GameplayHUD.prefab"));
        var cameraRoot = new GameObject("HUD camera side test"); cameraRoot.SetActive(false);
        var helper = new GameObject("HUD camera helper");
        var previousCamera = GameplayCameraController.Instance;
        var instance = typeof(GameplayCameraController).GetProperty("Instance");
        try
        {
            var camera = cameraRoot.AddComponent<GameplayCameraController>();
            instance.SetValue(null, camera);
            var hud = root.GetComponentInChildren<CooperativeParryHud>(true);
            var rect = (RectTransform)hud.transform;
            Vector2 min = rect.anchorMin, max = rect.anchorMax, position = rect.anchoredPosition, pivot = rect.pivot;
            Vector3 scale = rect.localScale;
            Quaternion rotation = rect.localRotation;
            var session = (CooperativeParrySession)FormatterServices.GetUninitializedObject(typeof(CooperativeParrySession));
            typeof(CooperativeParrySession).GetField("meter", Private).SetValue(session, new CooperativeParryMeter(new CooperativeParrySettings()));
            typeof(CooperativeParrySession).GetField("<State>k__BackingField", Private).SetValue(session, CooperativeParryState.Struggling);
            typeof(GameplayCameraController).GetField("parryShotOwner", Private).SetValue(camera, session);
            typeof(GameplayCameraController).GetField("cooperativeShotAlly", Private).SetValue(camera, helper.transform);
            typeof(GameplayCameraController).GetField("parryShotMirrored", Private).SetValue(camera, true);
            typeof(CooperativeParryHud).GetMethod("Show", Private).Invoke(hud, new object[] { session });
            Assert.That(rect.anchorMin.x, Is.EqualTo(1f - max.x));
            Assert.That(rect.anchoredPosition, Is.EqualTo(-position));
            Assert.That(rect.localScale, Is.EqualTo(scale), "Artwork and text must not be flipped.");
            Assert.That(rect.localRotation, Is.EqualTo(rotation));
            Assert.IsFalse(camera.IsCooperativeParryShotMirrored(new object()), "HUD must follow its own session.");
            hud.gameObject.SetActive(false);
            // EditMode does not dispatch this non-ExecuteAlways component's lifecycle.
            typeof(CooperativeParryHud).GetMethod("OnDisable", Private).Invoke(hud, null);
            Assert.That(rect.anchorMin, Is.EqualTo(min));
            Assert.That(rect.anchorMax, Is.EqualTo(max));
            Assert.That(rect.anchoredPosition, Is.EqualTo(position));
            Assert.That(rect.pivot, Is.EqualTo(pivot));
            hud.gameObject.SetActive(true);
            typeof(CooperativeParryHud).GetMethod("Refresh", Private).Invoke(hud, null);
            Assert.That(rect.anchoredPosition, Is.EqualTo(-position));
            typeof(CooperativeParryHud).GetMethod("Unbind", Private).Invoke(hud, null);
            Assert.That(rect.anchoredPosition, Is.EqualTo(position));
        }
        finally
        {
            Object.DestroyImmediate(root); Object.DestroyImmediate(cameraRoot); Object.DestroyImmediate(helper);
            instance.SetValue(null, previousCamera);
        }
    }

    [Test]
    public void AuthoredHudIsReusedTracksMeterAndHidesOutsideStruggle()
    {
        var ui = new GameObject("Parry UI");
        var actor = new GameObject("Parry player");
        actor.SetActive(false);
        try
        {
            var context = ui.AddComponent<PlayerUIContext>();
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Spain/UI/GameplayHUD.prefab"), ui.transform);
            var player = actor.AddComponent<PlayerContext>();
            var command = actor.AddComponent<InterruptionCommandController>();
            player.playerUIContext = context;
            var hud = root.GetComponentInChildren<CooperativeParryHud>(true);
            Assert.That(CooperativeParryHud.Ensure(player, command), Is.SameAs(hud));
            Assert.That(CooperativeParryHud.Ensure(player, command), Is.SameAs(hud));
            Assert.That(actor.GetComponentsInChildren<CooperativeParryHud>(true), Is.Empty);
            Assert.That(hud.group.alpha, Is.Zero);
            var session = (CooperativeParrySession)FormatterServices.GetUninitializedObject(typeof(CooperativeParrySession));
            var meter = new CooperativeParryMeter(new CooperativeParrySettings());
            typeof(CooperativeParrySession).GetField("meter", Private).SetValue(session, meter);
            var state = typeof(CooperativeParrySession).GetField("<State>k__BackingField", Private);
            void Invoke(string name, params object[] args) => typeof(CooperativeParryHud).GetMethod(name, Private).Invoke(hud, args);
            state.SetValue(session, CooperativeParryState.Preparing);
            Invoke("Show", session);
            Assert.That(hud.group.alpha, Is.Zero);
            state.SetValue(session, CooperativeParryState.Struggling);
            Invoke("Refresh");
            Assert.That(hud.group.alpha, Is.EqualTo(1f));
            Assert.That(hud.slantedMeterFill.FillAmount, Is.EqualTo(.5f));
            Invoke("Tick", hud.blinkInterval);
            Assert.That(hud.pressedArtwork[0].activeSelf, Is.True, "Prompt blinks without input.");
            Invoke("Tick", 0f);
            Assert.That(hud.pressedArtwork[0].activeSelf, Is.True, "Pause holds the current frame.");
            Invoke("Tick", hud.blinkInterval);
            Assert.That(hud.restingArtwork[0].activeSelf, Is.True);
            meter.Press();
            Invoke("OnPress", session);
            Assert.That(hud.slantedMeterFill.FillAmount, Is.EqualTo(.6f).Within(.001f));
            Assert.That(hud.pressedArtwork[0].activeSelf, Is.True);
            Assert.That(hud.restingArtwork[0].activeSelf, Is.False);
            Assert.That(hud.meterFill.rectTransform.localScale, Is.EqualTo(Vector3.one));
            Invoke("Tick", .13f);
            Assert.That(hud.restingArtwork[0].activeSelf, Is.True, "Press feedback returns to the idle blink cycle.");
            foreach (var outcome in new[] { CooperativeParryState.Success, CooperativeParryState.Failure,
                CooperativeParryState.Cancelled, CooperativeParryState.Finished })
            {
                state.SetValue(session, outcome);
                Invoke("Refresh");
                Assert.That(hud.group.alpha, Is.Zero, outcome.ToString());
                Assert.That(hud.pressedArtwork[0].activeSelf, Is.False, "Blink stops outside struggle.");
            }
            hud.Bind(null);
            Assert.That(hud.group.alpha, Is.Zero);
        }
        finally { Object.DestroyImmediate(ui); Object.DestroyImmediate(actor); }
    }
}
