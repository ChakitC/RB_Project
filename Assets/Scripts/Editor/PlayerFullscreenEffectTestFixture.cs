using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class PlayerFullscreenEffectTestFixture
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject hud;
    GameObject cameraObject;
    float oldTimeScale;

    public IEnumerator FadeAndCleanup(bool hideAfterStart, bool heal)
    {
        oldTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        hud = new GameObject("Screen effect HUD");
        hud.SetActive(false);
        cameraObject = new GameObject("Screen effect camera", typeof(Camera));
        var controller = hud.AddComponent<PlayerFullscreenEffectController>();
        string effectName = heal ? "Screen healing" : "Screen wind straight";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            $"Assets/VFX/Hovl Studio/Fullscreen effects/Prefabs/{effectName}.prefab");
        Assert.That(prefab, Is.Not.Null);
        typeof(PlayerFullscreenEffectController).GetField(
            heal ? "healScreenEffectPrefab" : "perfectDodgeScreenEffectPrefab", Hidden).SetValue(controller, prefab);
        typeof(PlayerFullscreenEffectController).GetField("targetCamera", Hidden)
            .SetValue(controller, cameraObject.GetComponent<Camera>());
        if (hideAfterStart) hud.SetActive(true);

        bool played = heal ? controller.PlayHeal(10f, 90f, 100f)
            : controller.PlayPerfectDodge(Vector3.back, .35f, .2f);
        Assert.That(played, Is.True);
        Assert.That(cameraObject.transform.childCount, Is.EqualTo(1));
        GameObject instance = cameraObject.transform.GetChild(0).gameObject;
        var renderer = instance.GetComponentInChildren<Renderer>();
        Assert.That(renderer.sharedMaterial.HasProperty("_Opacity"), Is.True);
        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties, 0);
        Assert.That(properties.GetFloat("_Opacity"), Is.Zero);

        if (hideAfterStart)
        {
            yield return null;
            hud.SetActive(false);
        }
        yield return new WaitForSecondsRealtime(.18f);
        renderer.GetPropertyBlock(properties, 0);
        Assert.That(properties.GetFloat("_Opacity"), Is.GreaterThan(0f),
            "The effect must fade in while its HUD is inactive, even when scaled time is paused.");
        LogAssert.NoUnexpectedReceived();

        float lifetime = 1.1f;
        foreach (var particle in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = particle.main;
            lifetime = Mathf.Max(lifetime, main.duration + main.startDelay.constantMax + main.startLifetime.constantMax);
        }
        float deadline = Time.realtimeSinceStartup + lifetime + .5f;
        while (instance != null && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(instance == null, Is.True, "Hiding the HUD must not strand a camera effect.");
        Assert.That(cameraObject.transform.childCount, Is.Zero);
        Assert.That(hud.activeSelf, Is.False, "Feedback must not reveal the hidden HUD.");
        LogAssert.NoUnexpectedReceived();
    }

    public void TearDown()
    {
        if (hud) Object.DestroyImmediate(hud);
        if (cameraObject) Object.DestroyImmediate(cameraObject);
        Time.timeScale = oldTimeScale;
    }
}
