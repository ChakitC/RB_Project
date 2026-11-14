using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Run through Unity MCP run_script. This file stays outside Assets and ships no runtime code.
public static class SpearThrustVfxAuthoring
{
    const string Art = "Assets/VFX/RB/SpearThrust";
    const string PrefabPath = "Assets/Prefab/Combat/VFX/VFX_SpearThrust.prefab";
    const string ScenePath = "Assets/Scenes/VFX/SpearThrust_Preview.unity";
    const string Capture = "Captures/SpearThrust";
    static Material additive;
    static Material alpha;
    static uint seed;

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = path.Substring(0, path.LastIndexOf('/'));
        Folder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static T Save<T>(T value, string path) where T : UnityEngine.Object
    {
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing == null) { AssetDatabase.CreateAsset(value, path); return value; }
        EditorUtility.CopySerialized(value, existing);
        UnityEngine.Object.DestroyImmediate(value);
        EditorUtility.SetDirty(existing);
        return existing;
    }

    static Material ParticleMaterial(string name, bool isAdditive)
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null || !shader.isSupported) throw new InvalidOperationException("URP particle shader unavailable.");
        var mat = new Material(shader) { name = name, renderQueue = 3000 };
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Surface", 1);
        mat.SetFloat("_Blend", isAdditive ? 2 : 0);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)(isAdditive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0);
        mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetShaderPassEnabled("ShadowCaster", false);
        return Save(mat, Art + "/Materials/" + name + ".mat");
    }

    static AnimationCurve Curve(params float[] pairs)
    {
        var keys = new Keyframe[pairs.Length / 2];
        for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(pairs[i * 2], pairs[i * 2 + 1]);
        return new AnimationCurve(keys);
    }

    static Mesh Strips(string name, int strips, int steps, Func<int, float, Vector3> center,
        Func<int, float, Vector3> side, Func<float, float> opacity)
    {
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int s = 0; s < strips; s++)
        {
            int first = vertices.Count;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                for (int j = 0; j < 3; j++)
                {
                    vertices.Add(center(s, t) + side(s, t) * (j - 1));
                    colors.Add(new Color(1, 1, 1, j == 1 ? opacity(t) : 0));
                    uv.Add(new Vector2(j * .5f, t));
                }
                if (i == steps) continue;
                for (int j = 0; j < 2; j++)
                {
                    int a = first + i * 3 + j;
                    triangles.AddRange(new[] { a, a + 3, a + 1, a + 1, a + 3, a + 4 });
                }
            }
        }
        var mesh = new Mesh { name = name };
        // Shuriken's CPU mesh stream expects packed vertex colors; float Color streams render incorrectly.
        mesh.SetVertices(vertices); mesh.colors32 = colors.Select(c => (Color32)c).ToArray();
        mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        return Save(mesh, Art + "/Meshes/" + name + ".asset");
    }

    static Mesh Lance()
    {
        return Strips("Spear_TaperedLance", 3, 24,
            (s, t) => new Vector3(0, 0, t),
            (s, t) => new Vector3(Mathf.Cos(s * Mathf.PI / 3), Mathf.Sin(s * Mathf.PI / 3), 0) *
                (Mathf.Sin(Mathf.Pow(t, .55f) * Mathf.PI) * Mathf.Lerp(1, .14f, t)),
            t => Mathf.Clamp01(t * 9) * Mathf.Clamp01((1 - t) * 15));
    }

    static Mesh Helix()
    {
        return Strips("Spear_WindHelix", 2, 72,
            (s, t) => { float a = t * Mathf.PI * 2.4f + s * Mathf.PI; float r = .36f * Mathf.Pow(1 - t, .7f) + .015f;
                return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, .15f + t * 2.55f); },
            (s, t) => { float a = t * Mathf.PI * 2.4f + s * Mathf.PI;
                return new Vector3(Mathf.Cos(a), Mathf.Sin(a), -.22f) * (.055f * Mathf.Sin(t * Mathf.PI)); },
            t => Mathf.Sin(t * Mathf.PI));
    }

    static Mesh Ring()
    {
        return Strips("Spear_BrokenPressureRing", 3, 30,
            (s, t) => { float a = s * Mathf.PI * 2 / 3 + t * Mathf.PI * .57f;
                return new Vector3(Mathf.Cos(a) * .5f, Mathf.Sin(a) * .5f, .09f * t); },
            (s, t) => { float a = s * Mathf.PI * 2 / 3 + t * Mathf.PI * .57f;
                return new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * (.055f * Mathf.Sin(t * Mathf.PI)); },
            t => Mathf.Sin(Mathf.PI * t));
    }

    static ParticleSystem System(GameObject root, string name, Mesh mesh, Material material,
        float delay, float lifetime, int count, Color color, Vector3 size, Vector3 position)
    {
        var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.localPosition = position;
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.useAutoRandomSeed = false; ps.randomSeed = ++seed;
        var main = ps.main;
        main.duration = .65f; main.loop = false; main.playOnAwake = true; main.startLifetime = lifetime;
        main.startSpeed = 0; main.startColor = color; main.maxParticles = Math.Max(8, count * 2);
        main.simulationSpace = ParticleSystemSimulationSpace.Local; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.startSize3D = true; main.startSizeX = size.x; main.startSizeY = size.y; main.startSizeZ = size.z;
        var emission = ps.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(delay, (short)count) });
        var shape = ps.shape; shape.enabled = false;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh; renderer.mesh = mesh; renderer.sharedMaterial = material;
        renderer.enableGPUInstancing = false;
        renderer.alignment = ParticleSystemRenderSpace.Local; renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false; renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
            ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });
        var fade = ps.colorOverLifetime; fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .08f), new GradientAlphaKey(.8f, .3f), new GradientAlphaKey(0, 1) });
        fade.color = gradient;
        return ps;
    }

    static void Size(ParticleSystem ps, AnimationCurve width, AnimationCurve length)
    {
        var size = ps.sizeOverLifetime; size.enabled = true; size.separateAxes = true;
        size.x = new ParticleSystem.MinMaxCurve(1, width); size.y = new ParticleSystem.MinMaxCurve(1, width);
        size.z = new ParticleSystem.MinMaxCurve(1, length);
    }

    public static string Main()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Editor must be idle.");
        Folder(Art + "/Materials"); Folder(Art + "/Meshes"); Folder("Assets/Prefab/Combat/VFX"); Folder("Assets/Scenes/VFX");
        additive = ParticleMaterial("M_SpearThrust_Additive", true);
        alpha = ParticleMaterial("M_SpearThrust_Wind", false);
        Mesh lance = Lance(); Mesh helix = Helix(); Mesh ring = Ring();
        seed = 410;
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject root = null;
        try
        {
            root = new GameObject("VFX_SpearThrust"); SceneManager.MoveGameObjectToScene(root, scene);
            var host = root.AddComponent<ParticleSystem>(); host.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var hm = host.main; hm.duration = .65f; hm.loop = false; hm.startLifetime = .65f; hm.startSpeed = 0;
            hm.playOnAwake = true; hm.scalingMode = ParticleSystemScalingMode.Hierarchy; hm.maxParticles = 1;
            var he = host.emission; he.enabled = false; var hs = host.shape; hs.enabled = false;
            host.GetComponent<ParticleSystemRenderer>().enabled = false;
            host.useAutoRandomSeed = false; host.randomSeed = 410;

            var expand = Curve(0, .03f, .18f, 1, .65f, .8f, 1, 0);
            var extend = Curve(0, .06f, .22f, 1, .75f, 1.12f, 1, 1.16f);
            var core = System(root, "01_Lance_Core", lance, additive, .015f, .23f, 1,
                new Color(1.7f, 1.95f, 2.1f, 1), new Vector3(.095f, .095f, 2.9f), Vector3.zero);
            Size(core, expand, extend);
            var halo = System(root, "02_Lance_Halo", lance, additive, .005f, .27f, 1,
                new Color(.3f, 1.1f, 1.5f, .38f), new Vector3(.24f, .24f, 2.8f), Vector3.zero);
            Size(halo, expand, extend);
            var coil = System(root, "03_Helical_Wind", helix, alpha, .02f, .3f, 1,
                new Color(.65f, .89f, 1, .68f), Vector3.one, Vector3.zero);
            Size(coil, Curve(0, .35f, .2f, 1, 1, 1.32f), extend);
            var spin = coil.rotationOverLifetime; spin.enabled = true; spin.z = 2.2f;
            for (int i = 0; i < 2; i++)
            {
                var pressure = System(root, "0" + (4+i) + "_Pressure_Ring", ring, additive, .025f + i*.055f, .28f, 1,
                    new Color(.5f, .85f, 1.2f, .65f), Vector3.one * (i == 0 ? 1 : .66f), new Vector3(0, 0, .25f + i * 1.1f));
                Size(pressure, Curve(0, .35f, .2f, 1, 1, 1.65f), Curve(0, 1, 1, 1));
                var pm = pressure.main; pm.startSpeed = 1.7f; pm.startRotation3D = true; pm.startRotationZ = i * .9f;
            }
            var streaks = System(root, "06_Forward_Speedlines", lance, additive, .012f, .25f, 14,
                new Color(.7f, 1.15f, 1.4f, .85f), new Vector3(.017f, .017f, .72f), new Vector3(0,0,.12f));
            var sm = streaks.main; sm.startSpeed = new ParticleSystem.MinMaxCurve(6, 10);
            sm.startLifetime = new ParticleSystem.MinMaxCurve(.13f, .27f);
            sm.startSizeZ = new ParticleSystem.MinMaxCurve(.35f, 1.05f);
            var ss = streaks.shape; ss.enabled = true; ss.shapeType = ParticleSystemShapeType.Cone; ss.angle = 5; ss.radius = .3f;
            Size(streaks, Curve(0, .3f, .15f, 1, 1, 0), Curve(0, .2f, .25f, 1, 1, .5f));
            var flecks = System(root, "07_Air_Flecks", lance, additive, .05f, .38f, 9,
                new Color(.5f, .9f, 1.15f, .65f), new Vector3(.022f, .022f, .1f), new Vector3(0,0,.2f));
            var fm = flecks.main; fm.startSpeed = new ParticleSystem.MinMaxCurve(2, 5);
            fm.startLifetime = new ParticleSystem.MinMaxCurve(.2f, .4f);
            var fs = flecks.shape; fs.enabled = true; fs.shapeType = ParticleSystemShapeType.Cone; fs.angle = 19; fs.radius = .22f;
            Size(flecks, Curve(0, .3f, .1f, 1, 1, 0), Curve(0, 1, 1, .3f));
            var flash = System(root, "08_Launch_Flash", lance, additive, 0, .11f, 1,
                new Color(1.3f, 1.7f, 2, .8f), new Vector3(.2f, .2f, .55f), new Vector3(0,0,-.1f));
            Size(flash, expand, extend);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
        }
        finally { if(root != null) UnityEngine.Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
        MakePreview();
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        EditorGUIUtility.PingObject(Selection.activeObject);
        return Validate();
    }

    static void SetLayer(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 31;
    }

    public static string MakePreview()
    {
        Directory.CreateDirectory(Capture);
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        var previousRT = RenderTexture.active;
        RenderTexture rt = null;
        Texture2D image = null;
        Camera camera = null;
        try
        {
            SceneManager.SetActiveScene(scene);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var effect = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            effect.name = "Spear Thrust - Looping Preview"; effect.transform.position = new Vector3(0, 1.15f, 0);
            SetLayer(effect);
            foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>())
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main; main.duration = 1.1f; main.loop = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
            }
            camera = new GameObject("Preview Camera").AddComponent<Camera>();
            camera.tag = "MainCamera"; camera.transform.position = new Vector3(6, 3.9f, -4.3f);
            camera.transform.LookAt(new Vector3(0, 1.15f, 1.45f));
            camera.orthographic = true; camera.orthographicSize = 1.65f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.09f,.12f,.17f);
            camera.cullingMask = 1 << 31; camera.nearClipPlane = .05f; camera.farClipPlane = 50;
            camera.allowHDR = true;
            var data = camera.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true;
            data.volumeLayerMask = 1 << 31; data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            var light = new GameObject("Key Light").AddComponent<Light>(); light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(48,-35,0); light.intensity = 1; light.cullingMask = 1 << 31;
            var volume = new GameObject("Preview Bloom").AddComponent<Volume>(); volume.gameObject.layer = 31;
            volume.isGlobal = true; volume.priority = 100;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(.8f); bloom.threshold.Override(.85f); bloom.scatter.Override(.55f);
            var tonemap = profile.Add<Tonemapping>(true); tonemap.mode.Override(TonemappingMode.Neutral);
            // Save profile including its subassets so the preview scene also works after reopening.
            string profilePath = Art + "/SpearThrust_PreviewVolume.asset";
            var existingProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (existingProfile == null)
            {
                AssetDatabase.CreateAsset(profile, profilePath);
                foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
                volume.sharedProfile = profile;
            }
            else
            {
                foreach(var component in profile.components) UnityEngine.Object.DestroyImmediate(component);
                UnityEngine.Object.DestroyImmediate(profile); volume.sharedProfile = existingProfile;
            }
            var groundMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            groundMat.SetColor("_BaseColor", new Color(.09f, .12f, .17f));
            groundMat = Save(groundMat, Art + "/Materials/M_SpearThrust_PreviewGround.mat");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.name = "Preview Ground";
            ground.transform.localScale = new Vector3(20,1,20); ground.layer = 31;
            UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMat;
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            rt = new RenderTexture(960, 600, 24, RenderTextureFormat.ARGB32); rt.Create();
            camera.targetTexture = rt;
            image = new Texture2D(960, 600, TextureFormat.RGB24, false);
            var rootSystem = effect.GetComponent<ParticleSystem>();
            for (int i = 0; i < 33; i++)
            {
                rootSystem.Simulate(i / 30f + .0001f, true, true, false);
                camera.Render(); RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,960,600),0,0); image.Apply();
                File.WriteAllBytes(Capture + "/frame_" + i.ToString("D3") + ".png", image.EncodeToPNG());
            }
            rootSystem.Simulate(.095f, true, true, false);
            camera.Render(); RenderTexture.active = rt; image.ReadPixels(new Rect(0,0,960,600),0,0); image.Apply();
            File.WriteAllBytes(Capture + "/SpearThrust_Hero.png", image.EncodeToPNG());
            camera.transform.position = new Vector3(6, 1.15f, 1.45f); camera.transform.LookAt(new Vector3(0,1.15f,1.45f));
            camera.Render(); RenderTexture.active = rt; image.ReadPixels(new Rect(0,0,960,600),0,0); image.Apply();
            File.WriteAllBytes(Capture + "/SpearThrust_Side.png", image.EncodeToPNG());
            return ScenePath;
        }
        finally
        {
            if (camera != null) camera.targetTexture = null;
            RenderTexture.active = previousRT;
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            EditorSceneManager.CloseScene(scene, true);
            if(previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    public static string Validate()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) throw new InvalidOperationException("Prefab missing.");
        var scene = EditorSceneManager.NewPreviewScene();
        var clone = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        try
        {
            var systems = clone.GetComponentsInChildren<ParticleSystem>();
            foreach (var ps in systems)
            {
                if(ps.main.loop) throw new InvalidOperationException("Production prefab must be one-shot: " + ps.name);
                if(ps.main.simulationSpace != ParticleSystemSimulationSpace.Local) throw new InvalidOperationException("Expected local particles.");
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                if(renderer.enabled && (renderer.sharedMaterial == null || !renderer.sharedMaterial.shader.isSupported || renderer.mesh == null))
                    throw new InvalidOperationException("Invalid rendering reference: " + ps.name);
            }
            var root = clone.GetComponent<ParticleSystem>();
            var samples = new List<string>();
            foreach(float time in new[] { .03f, .095f, .2f, .4f, .7f, 1.2f })
            {
                root.Simulate(time, true, true, false);
                int count = systems.Sum(p => p.particleCount);
                if(time < .21f && count == 0) throw new InvalidOperationException("No particles during strike.");
                // Simulate pauses the systems; IsAlive reports paused systems as alive in this Editor version.
                if(time >= .7f && count != 0) throw new InvalidOperationException("One-shot did not finish.");
                samples.Add(time.ToString("F3") + "s=" + count);
            }
            root.Simulate(.095f, true, true, false); int first = systems.Sum(p => p.particleCount);
            root.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            root.Simulate(.095f, true, true, false);
            if(first != systems.Sum(p => p.particleCount)) throw new InvalidOperationException("Restart mismatch.");
            string result = "PASS: " + systems.Length + " particle systems, valid meshes/materials, one-shot expiry and deterministic restart. " + string.Join(", ",samples);
            Directory.CreateDirectory(Capture); File.WriteAllText(Capture + "/Validation.txt", result);
            return result;
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); EditorSceneManager.ClosePreviewScene(scene); }
    }
}
