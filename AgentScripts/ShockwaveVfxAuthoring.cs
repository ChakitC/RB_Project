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

// In-memory MCP authoring tool; intentionally outside Assets and runtime assemblies.
public static class ShockwaveVfxAuthoring
{
    const string Art = "Assets/VFX/RB/Shockwave";
    const string PrefabPath = "Assets/Prefab/Combat/VFX/VFX_Shockwave.prefab";
    const string ScenePath = "Assets/Scenes/VFX/Shockwave_Preview.unity";
    const string Capture = "Captures/Shockwave";
    static uint seed;

    static void SaveOwnedAssets()
    {
        foreach(string guid in AssetDatabase.FindAssets("",new[]{Art}))
        {
            var asset=AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            if(asset!=null)AssetDatabase.SaveAssetIfDirty(asset);
        }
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

    static AnimationCurve Curve(params float[] pairs)
    {
        var keys = new Keyframe[pairs.Length / 2];
        for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(pairs[i * 2], pairs[i * 2 + 1]);
        return new AnimationCurve(keys);
    }

    static Mesh PressureMesh()
    {
        const int sectors = 192, rows = 14;
        var vertices = new List<Vector3>(); var normals = new List<Vector3>();
        var uv = new List<Vector2>(); var colors = new List<Color32>(); var triangles = new List<int>();
        for(int i = 0; i <= sectors; i++)
        {
            float a = i * Mathf.PI * 2 / sectors;
            float irregular = 1 + .025f * Mathf.Sin(a * 3 + .8f) + .01f * Mathf.Sin(a * 17 + .4f) + .006f * Mathf.Sin(a * 31);
            var radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            for(int j = 0; j <= rows; j++)
            {
                float t = j / (float)rows;
                float r = Mathf.Lerp(.2f, 1, t) * irregular;
                vertices.Add(radial * r + Vector3.forward * (.46f * Mathf.Pow(1-t, 1.3f)));
                normals.Add(radial);
                uv.Add(new Vector2(i / (float)sectors, t));
                colors.Add((Color32)new Color(1,1,1, Mathf.Clamp01(t * 8) * Mathf.Clamp01((1-t)*10)));
                if(i == sectors || j == rows) continue;
                int v = i * (rows+1) + j;
                triangles.AddRange(new[]{v, v+rows+1, v+1, v+1, v+rows+1, v+rows+2});
            }
        }
        var mesh = new Mesh {name = "Shockwave_CurvedPressureSheet"};
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.SetColors(colors);
        mesh.SetTriangles(triangles,0); mesh.RecalculateBounds();
        return Save(mesh, Art + "/Meshes/Shockwave_CurvedPressureSheet.asset");
    }

    static Mesh Ribbon(string name, int strips, int steps, Func<int,float,Vector3> center,
        Func<int,float,Vector3> width, Func<float,float> opacity)
    {
        var vertices = new List<Vector3>(); var colors = new List<Color32>();
        var uv = new List<Vector2>(); var triangles = new List<int>();
        for(int s = 0; s < strips; s++)
        {
            int first = vertices.Count;
            for(int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                for(int j=0;j<3;j++)
                {
                    vertices.Add(center(s,t) + width(s,t) * (j-1));
                    colors.Add((Color32)new Color(1,1,1,j==1 ? opacity(t) : 0));
                    uv.Add(new Vector2(t,j*.5f));
                }
                if(i == steps) continue;
                for(int j=0;j<2;j++)
                {
                    int a = first+i*3+j;
                    triangles.AddRange(new[]{a,a+3,a+1,a+1,a+3,a+4});
                }
            }
        }
        var mesh = new Mesh {name=name}; mesh.SetVertices(vertices); mesh.SetColors(colors);
        mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        return Save(mesh,Art+"/Meshes/"+name+".asset");
    }

    static Material Pressure(string name, float strength, float refraction)
    {
        var shader = Shader.Find("RB/VFX/Shockwave Pressure");
        if(shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("Shockwave shader has not compiled successfully.");
        var mat = new Material(shader){name=name};
        mat.SetColor("_RimColor",new Color(.8f,.95f,1.2f,1));
        mat.SetFloat("_Opacity",.65f*strength); mat.SetFloat("_RimIntensity",.9f*strength);
        mat.SetFloat("_RefractionPixels",refraction); mat.SetFloat("_ChromaticPixels",1.8f);
        return Save(mat,Art+"/Materials/"+name+".mat");
    }

    static Material Additive()
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")){name="M_Shockwave_Light",renderQueue=3000};
        mat.SetColor("_BaseColor",new Color(1.15f,1.2f,1.3f,1));
        mat.SetFloat("_Surface",1); mat.SetFloat("_Blend",2); mat.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend",(float)BlendMode.One); mat.SetFloat("_SrcBlendAlpha",(float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha",(float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite",0); mat.SetFloat("_Cull",0);
        mat.SetOverrideTag("RenderType","Transparent"); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetShaderPassEnabled("ShadowCaster",false);
        return Save(mat,Art+"/Materials/M_Shockwave_Light.mat");
    }

    static ParticleSystem Particle(GameObject root, string name, Mesh mesh, Material material,
        float birth, float life, int count, Vector3 size, Color color)
    {
        var go = new GameObject(name); go.transform.SetParent(root.transform,false);
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.useAutoRandomSeed=false; ps.randomSeed=++seed;
        var m=ps.main; m.duration=.15f; m.loop=false; m.playOnAwake=true; m.startLifetime=life; m.startSpeed=0;
        m.startColor=color; m.maxParticles=Math.Max(8,count*2); m.startSize3D=true;
        m.startSizeX=size.x; m.startSizeY=size.y; m.startSizeZ=size.z;
        m.scalingMode=ParticleSystemScalingMode.Hierarchy; m.simulationSpace=ParticleSystemSimulationSpace.Local;
        m.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
        var emission=ps.emission; emission.rateOverTime=0; emission.SetBursts(new[]{new ParticleSystem.Burst(birth,(short)count)});
        var shape=ps.shape; shape.enabled=false;
        var renderer=ps.GetComponent<ParticleSystemRenderer>(); renderer.renderMode=ParticleSystemRenderMode.Mesh;
        renderer.mesh=mesh; renderer.sharedMaterial=material; renderer.alignment=ParticleSystemRenderSpace.Local;
        renderer.enableGPUInstancing=false; renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
        renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Normal,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
        var fade=ps.colorOverLifetime; fade.enabled=true; var gradient=new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.065f),new GradientAlphaKey(.8f,.3f),new GradientAlphaKey(.28f,.7f),new GradientAlphaKey(0,1)});
        fade.color=gradient;
        return ps;
    }

    static void Expansion(ParticleSystem ps, AnimationCurve curve)
    {
        var size=ps.sizeOverLifetime; size.enabled=true; size.size=new ParticleSystem.MinMaxCurve(1,curve);
    }

    public static string Main()
    {
        if(EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Editor must be idle.");
        var shell=PressureMesh(); var primary=Pressure("M_Shockwave_Pressure",1,17);
        var echo=Pressure("M_Shockwave_Echo",.45f,8); var light=Additive();
        var rim=Ribbon("Shockwave_PearlArcs",5,48,
            (s,t)=>{float a=s*1.256637f+t*(.68f+s*.025f); float r=.86f+.016f*Mathf.Sin(a*7);
                return new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0);},
            (s,t)=>{float a=s*1.256637f+t*(.68f+s*.025f); return new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*(.012f*Mathf.Sin(t*Mathf.PI));},
            t=>Mathf.Sin(t*Mathf.PI));
        var folds=Ribbon("Shockwave_WindFolds",7,36,
            (s,t)=>{float a=s*.897598f+t*.58f; float r=.63f+.21f*t+.035f*Mathf.Sin(s*2.3f);
                return new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,.1f+.18f*(1-t));},
            (s,t)=>{float a=s*.897598f+t*.58f; return new Vector3(Mathf.Cos(a),Mathf.Sin(a),.3f)*(.035f*Mathf.Sin(t*Mathf.PI));},
            t=>Mathf.Sin(t*Mathf.PI));
        var needle=Ribbon("Shockwave_RadialNeedle",2,12,
            (s,t)=>new Vector3(0,0,t),
            (s,t)=>new Vector3(Mathf.Cos(s*Mathf.PI*.5f),Mathf.Sin(s*Mathf.PI*.5f),0)*Mathf.Sin(Mathf.Pow(t,.4f)*Mathf.PI),
            t=>Mathf.Sin(t*Mathf.PI));
        var flash=Ribbon("Shockwave_ImpactStar",4,12,
            (s,t)=>{float a=s*Mathf.PI*.25f;return new Vector3(Mathf.Cos(a)*(t-.5f),Mathf.Sin(a)*(t-.5f),0);},
            (s,t)=>{float a=s*Mathf.PI*.25f;return new Vector3(-Mathf.Sin(a),Mathf.Cos(a),0)*(.15f*Mathf.Pow(Mathf.Sin(t*Mathf.PI),4));},
            t=>Mathf.Sin(t*Mathf.PI));
        var scene=EditorSceneManager.NewPreviewScene(); GameObject root=null; seed=9200;
        try
        {
            root=new GameObject("VFX_Shockwave"); SceneManager.MoveGameObjectToScene(root,scene);
            var host=root.AddComponent<ParticleSystem>(); host.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var hm=host.main; hm.duration=.8f; hm.startLifetime=.01f; hm.loop=false; hm.playOnAwake=true;
            hm.scalingMode=ParticleSystemScalingMode.Hierarchy; hm.maxParticles=1;
            var emission=host.emission; emission.enabled=false; var shape=host.shape; shape.enabled=false;
            host.useAutoRandomSeed=false; host.randomSeed=9200; host.GetComponent<ParticleSystemRenderer>().enabled=false;
            var expand=Curve(0,.035f,.1f,.42f,.28f,.73f,.6f,.98f,1,1.12f);
            var pressure=Particle(root,"01_Refractive_Pressure",shell,primary,0,.65f,1,Vector3.one*3.05f,Color.white);
            Expansion(pressure,expand);
            var trailing=Particle(root,"02_Trailing_Echo",shell,echo,.045f,.6f,1,Vector3.one*2.82f,new Color(.8f,.88f,1,.5f));
            trailing.transform.localPosition=new Vector3(0,0,.15f); Expansion(trailing,expand);
            var arcs=Particle(root,"03_Pearl_Rim",rim,light,0,.58f,1,Vector3.one*3.05f,new Color(.7f,.89f,1,.4f));
            Expansion(arcs,expand);
            var wind=Particle(root,"04_Folded_Air",folds,light,.02f,.57f,1,Vector3.one*3.05f,new Color(.65f,.8f,1,.15f));
            Expansion(wind,expand); var spin=wind.rotationOverLifetime; spin.enabled=true; spin.z=.3f;
            var rays=Particle(root,"05_Radial_Speedlines",needle,light,.005f,.23f,14,new Vector3(.009f,.009f,1.1f),new Color(.8f,.9f,1,.75f));
            var rm=rays.main; rm.startSpeed=new ParticleSystem.MinMaxCurve(5,11); rm.startLifetime=new ParticleSystem.MinMaxCurve(.14f,.27f);
            rm.startSizeZ=new ParticleSystem.MinMaxCurve(.45f,1.2f);
            var rs=rays.shape; rs.enabled=true; rs.shapeType=ParticleSystemShapeType.Cone; rs.angle=88; rs.radius=.06f; rs.alignToDirection=true;
            Expansion(rays,Curve(0,.2f,.15f,1,1,.1f));
            var motes=Particle(root,"06_Pearl_Flecks",needle,light,.015f,.4f,10,new Vector3(.018f,.018f,.09f),new Color(.65f,.8f,1,.7f));
            var mm=motes.main; mm.startSpeed=new ParticleSystem.MinMaxCurve(2.5f,5.5f); mm.startLifetime=new ParticleSystem.MinMaxCurve(.25f,.44f);
            var ms=motes.shape; ms.enabled=true; ms.shapeType=ParticleSystemShapeType.Cone; ms.angle=87; ms.radius=.18f; ms.alignToDirection=true;
            Expansion(motes,Curve(0,.1f,.12f,1,1,0));
            var burst=Particle(root,"07_Contact_Flash",flash,light,0,.13f,1,Vector3.one*1.8f,new Color(.84f,.92f,1,1));
            Expansion(burst,Curve(0,.1f,.2f,1,1,.2f));
            PrefabUtility.SaveAsPrefabAsset(root,PrefabPath); SaveOwnedAssets();
        }
        finally {if(root!=null) UnityEngine.Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene);}
        Selection.activeObject=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        EditorGUIUtility.PingObject(Selection.activeObject);
        return Validate();
    }

    static Material StageMaterial(string name, Color color)
    {
        var mat=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name=name};
        mat.SetColor("_BaseColor",color); mat.SetFloat("_Cull",0);
        return Save(mat,Art+"/Materials/"+name+".mat");
    }

    static void Block(string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name=name; go.layer=31;
        go.transform.position=pos; go.transform.localScale=size;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }

    public static string MakePreview()
    {
        Directory.CreateDirectory(Capture);
        var previous=SceneManager.GetActiveScene();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        var oldRT=RenderTexture.active; RenderTexture rt=null; Texture2D image=null; Camera camera=null;
        try
        {
            SceneManager.SetActiveScene(scene);
            var effect=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath),scene);
            effect.name="Shockwave - Looping Preview"; effect.transform.position=new Vector3(0,2.4f,0);
            foreach(var t in effect.GetComponentsInChildren<Transform>(true)){t.gameObject.layer=31;PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);}
            PrefabUtility.RecordPrefabInstancePropertyModifications(effect.transform);
            foreach(var ps in effect.GetComponentsInChildren<ParticleSystem>())
            {
                ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear); var m=ps.main; m.duration=1.5f;m.loop=true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
            }
            camera=new GameObject("Shockwave Preview Camera").AddComponent<Camera>(); camera.tag="MainCamera";
            camera.transform.position=new Vector3(5.6f,4.3f,-10);camera.transform.LookAt(new Vector3(0,2.4f,0));
            camera.orthographic=true;camera.orthographicSize=3.35f;camera.nearClipPlane=.05f;camera.farClipPlane=70;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.08f,.11f);
            camera.cullingMask=1<<31;camera.allowHDR=true;
            var data=camera.GetUniversalAdditionalCameraData();data.requiresColorOption=CameraOverrideOption.On;
            data.requiresDepthOption=CameraOverrideOption.On;data.renderPostProcessing=true;data.volumeLayerMask=1<<31;
            data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            var key=new GameObject("Key Light").AddComponent<Light>();key.type=LightType.Directional;
            key.transform.rotation=Quaternion.Euler(40,-30,0);key.intensity=.8f;key.cullingMask=1<<31;
            var volume=new GameObject("Preview Bloom").AddComponent<Volume>();volume.gameObject.layer=31;volume.isGlobal=true;volume.priority=100;
            string profilePath=Art+"/Shockwave_PreviewVolume.asset";
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if(profile==null)
            {
                profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,profilePath);
                var bloom=profile.Add<Bloom>(true);bloom.intensity.Override(.6f);bloom.threshold.Override(.8f);bloom.scatter.Override(.6f);
                var tone=profile.Add<Tonemapping>(true);tone.mode.Override(TonemappingMode.Neutral);
                foreach(var component in profile.components)AssetDatabase.AddObjectToAsset(component,profile);
            }
            volume.sharedProfile=profile;
            var wall=StageMaterial("M_Shockwave_PreviewBackdrop",new Color(.075f,.095f,.13f));
            var grid=StageMaterial("M_Shockwave_PreviewGrid",new Color(.14f,.18f,.23f));
            var floor=StageMaterial("M_Shockwave_PreviewFloor",new Color(.048f,.065f,.085f));
            Block("Backdrop",new Vector3(0,2.4f,3),new Vector3(40,24,.1f),wall);
            Block("Ground",new Vector3(0,-1.1f,0),new Vector3(40,.1f,40),floor);
            for(int x=-12;x<=12;x++)Block("Refraction reference vertical "+x,new Vector3(x*.75f,2.4f,2.93f),new Vector3(.018f,16,.02f),grid);
            for(int y=-6;y<=12;y++)Block("Refraction reference horizontal "+y,new Vector3(0,y*.75f,2.93f),new Vector3(24,.018f,.02f),grid);
            SaveOwnedAssets();EditorSceneManager.SaveScene(scene,ScenePath);
            rt=new RenderTexture(960,700,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;
            image=new Texture2D(960,700,TextureFormat.RGB24,false);
            Action<string> capture=path=>{camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,960,700),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());};
            var root=effect.GetComponent<ParticleSystem>();
            for(int i=0;i<45;i++){root.Simulate(i/30f+.0001f,true,true,false);capture(Capture+"/frame_"+i.ToString("D3")+".png");}
            root.Simulate(.19f,true,true,false);capture(Capture+"/Shockwave_Hero.png");
            var originals=new Dictionary<ParticleSystemRenderer,Material>();
            try
            {
                foreach(var r in effect.GetComponentsInChildren<ParticleSystemRenderer>())
                {
                    if(r.sharedMaterial==null||!r.sharedMaterial.HasProperty("_Refraction"))continue;
                    originals.Add(r,r.sharedMaterial);r.sharedMaterial=new Material(r.sharedMaterial);r.sharedMaterial.SetFloat("_Refraction",0);
                }
                capture(Capture+"/Shockwave_NoRefraction.png");
            }
            finally {foreach(var pair in originals){var temp=pair.Key.sharedMaterial;pair.Key.sharedMaterial=pair.Value;UnityEngine.Object.DestroyImmediate(temp);}}
            camera.transform.position=new Vector3(0,2.4f,-10);camera.transform.LookAt(new Vector3(0,2.4f,0));
            capture(Capture+"/Shockwave_Front.png");
            camera.transform.position=new Vector3(9,3.4f,-2);camera.transform.LookAt(new Vector3(0,2.4f,0));
            capture(Capture+"/Shockwave_Side.png");
            return ScenePath;
        }
        finally
        {
            if(camera!=null)camera.targetTexture=null;RenderTexture.active=oldRT;
            if(image!=null)UnityEngine.Object.DestroyImmediate(image);
            if(rt!=null){rt.Release();UnityEngine.Object.DestroyImmediate(rt);}
            EditorSceneManager.CloseScene(scene,true);
            if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
        }
    }

    public static string Validate()
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if(prefab==null)throw new InvalidOperationException("Missing shockwave prefab.");
        var scene=EditorSceneManager.NewPreviewScene();var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
        try
        {
            var systems=instance.GetComponentsInChildren<ParticleSystem>();
            foreach(var ps in systems)
            {
                if(ps.main.loop||ps.main.simulationSpace!=ParticleSystemSimulationSpace.Local)throw new InvalidOperationException("Invalid one-shot settings: "+ps.name);
                var renderer=ps.GetComponent<ParticleSystemRenderer>();if(!renderer.enabled)continue;
                if(renderer.mesh==null||renderer.sharedMaterial==null||!renderer.sharedMaterial.shader.isSupported||ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader))
                    throw new InvalidOperationException("Invalid renderer reference: "+ps.name);
                if(renderer.mesh.GetVertexAttributeFormat(VertexAttribute.Color)!=VertexAttributeFormat.UNorm8)
                    throw new InvalidOperationException("Particle mesh needs packed Color32: "+ps.name);
            }
            var root=instance.GetComponent<ParticleSystem>();var samples=new List<string>();
            foreach(float time in new[]{.03f,.10f,.19f,.4f,.65f,.9f,1.2f})
            {
                root.Simulate(time,true,true,false);int count=systems.Sum(p=>p.particleCount);
                if(time<.41f&&count==0)throw new InvalidOperationException("No particles during wave.");
                if(time>=.9f&&count!=0)throw new InvalidOperationException("Particles outlived one-shot.");
                samples.Add(time.ToString("F2")+"s="+count);
            }
            root.Simulate(.19f,true,true,false);int first=systems.Sum(p=>p.particleCount);
            root.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);root.Simulate(.19f,true,true,false);
            if(first!=systems.Sum(p=>p.particleCount))throw new InvalidOperationException("Replay mismatch.");
            var main=systems.First(p=>p.name=="01_Refractive_Pressure");var buffer=new ParticleSystem.Particle[8];main.GetParticles(buffer);
            float early=buffer[0].GetCurrentSize3D(main).x;root.Simulate(.4f,true,true,false);main.GetParticles(buffer);
            if(buffer[0].GetCurrentSize3D(main).x<=early)throw new InvalidOperationException("Wave does not expand.");
            string report="PASS: "+systems.Length+" particle systems; valid packed meshes/materials/shaders; non-looping; expanding; deterministic replay; expired by 0.9s. "+string.Join(", ",samples);
            Directory.CreateDirectory(Capture);File.WriteAllText(Capture+"/Validation.txt",report);return report;
        }
        finally{UnityEngine.Object.DestroyImmediate(instance);EditorSceneManager.ClosePreviewScene(scene);}
    }
}
