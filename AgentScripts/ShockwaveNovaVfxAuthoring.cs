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
public static class ShockwaveNovaVfxAuthoring
{
    const string Art = "Assets/VFX/RB/ShockwaveNova";
    const string PrefabPath = "Assets/Prefab/Combat/VFX/VFX_Shockwave_Nova.prefab";
    const string ScenePath = "Assets/Scenes/VFX/ShockwaveNova_Preview.unity";
    const string Capture = "Captures/ShockwaveNova";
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

    static Material Additive()
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")){name="M_ShockwaveNova_Light",renderQueue=3000};
        mat.SetColor("_BaseColor",new Color(2.5f,2.5f,2.5f,1));
        mat.SetFloat("_Surface",1); mat.SetFloat("_Blend",2); mat.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend",(float)BlendMode.One); mat.SetFloat("_SrcBlendAlpha",(float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha",(float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite",0); mat.SetFloat("_Cull",0);
        mat.SetOverrideTag("RenderType","Transparent"); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetShaderPassEnabled("ShadowCaster",false);
        return Save(mat,Art+"/Materials/M_ShockwaveNova_Light.mat");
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

    static Mesh GlowDisc()
    {
        const int sectors=64, rows=10;
        var vertices=new List<Vector3>();var colors=new List<Color32>();var uv=new List<Vector2>();var indices=new List<int>();
        for(int i=0;i<=sectors;i++)
        {
            float a=i*Mathf.PI*2/sectors;
            for(int j=0;j<=rows;j++)
            {
                float r=j/(float)rows;vertices.Add(new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0));
                colors.Add((Color32)new Color(1,1,1,Mathf.Exp(-r*r*6)*Mathf.Clamp01((1-r)*10)));
                uv.Add(new Vector2(.5f+Mathf.Cos(a)*r*.5f,.5f+Mathf.Sin(a)*r*.5f));
                if(i==sectors||j==rows)continue;int v=i*(rows+1)+j;
                indices.AddRange(new[]{v,v+rows+1,v+1,v+1,v+rows+1,v+rows+2});
            }
        }
        var mesh=new Mesh{name="Nova_SoftFlash"};mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetUVs(0,uv);
        mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        return Save(mesh,Art+"/Meshes/Nova_SoftFlash.asset");
    }

    public static string Main()
    {
        if(EditorApplication.isPlaying || EditorApplication.isCompiling)throw new InvalidOperationException("Editor must be idle.");
        var light=Additive();
        var front=Ribbon("Nova_FracturedFront",9,48,
            (s,t)=>{float a=s*Mathf.PI*2/9+t*(.58f+.035f*Mathf.Sin(s*1.7f));float r=1+.018f*Mathf.Sin(a*19)+.012f*Mathf.Sin(a*41);
                return new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,.025f*Mathf.Sin(s));},
            (s,t)=>{float a=s*Mathf.PI*2/9+t*(.58f+.035f*Mathf.Sin(s*1.7f));
                return new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*(.009f+.015f*Mathf.Sin(t*Mathf.PI));},
            t=>Mathf.Pow(Mathf.Sin(t*Mathf.PI),.45f));
        var corona=UnityEngine.Object.Instantiate(front);corona.name="Nova_Corona";
        var coronaVertices=corona.vertices;
        for(int i=0;i<coronaVertices.Length;i+=3)
        {
            Vector3 center=coronaVertices[i+1];
            coronaVertices[i]=center+(coronaVertices[i]-center)*4;
            coronaVertices[i+2]=center+(coronaVertices[i+2]-center)*4;
        }
        corona.vertices=coronaVertices;corona.RecalculateBounds();corona=Save(corona,Art+"/Meshes/Nova_Corona.asset");
        var rim=UnityEngine.Object.Instantiate(front);rim.name="Nova_WhiteHotEdge";
        var rimVertices=rim.vertices;
        for(int i=0;i<rimVertices.Length;i+=3)
        {
            Vector3 center=rimVertices[i+1];
            rimVertices[i]=center+(rimVertices[i]-center)*.23f;
            rimVertices[i+2]=center+(rimVertices[i+2]-center)*.23f;
        }
        rim.vertices=rimVertices;rim.RecalculateBounds();rim=Save(rim,Art+"/Meshes/Nova_WhiteHotEdge.asset");
        var petals=Ribbon("Nova_BlastSheets",17,24,
            (s,t)=>{float a=s*Mathf.PI*2/17+.12f*t;float r=.18f+t*(.68f+.08f*Mathf.Sin(s*3.1f));
                return new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,.1f*Mathf.Sin(t*Mathf.PI));},
            (s,t)=>{float a=s*Mathf.PI*2/17+.12f*t;return new Vector3(-Mathf.Sin(a),Mathf.Cos(a),0)*(.013f*Mathf.Sin(t*Mathf.PI));},
            t=>Mathf.Sin(t*Mathf.PI));
        var needle=Ribbon("Nova_SparkNeedle",2,12,
            (s,t)=>new Vector3(0,0,t),
            (s,t)=>new Vector3(Mathf.Cos(s*Mathf.PI*.5f),Mathf.Sin(s*Mathf.PI*.5f),0)*Mathf.Sin(Mathf.Pow(t,.45f)*Mathf.PI),
            t=>Mathf.Sin(t*Mathf.PI));
        var star=Ribbon("Nova_ImpactStar",6,16,
            (s,t)=>{float a=s*Mathf.PI/6;float extent=s%3==0?1.5f:1;return new Vector3(Mathf.Cos(a)*(t-.5f)*extent,Mathf.Sin(a)*(t-.5f)*extent,0);},
            (s,t)=>{float a=s*Mathf.PI/6;return new Vector3(-Mathf.Sin(a),Mathf.Cos(a),0)*(.14f*Mathf.Pow(Mathf.Sin(t*Mathf.PI),5));},
            t=>Mathf.Sin(t*Mathf.PI));
        var disc=GlowDisc();
        var scene=EditorSceneManager.NewPreviewScene();GameObject root=null;seed=16200;
        try
        {
            root=new GameObject("VFX_Shockwave_Nova");SceneManager.MoveGameObjectToScene(root,scene);
            var host=root.AddComponent<ParticleSystem>();host.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var hm=host.main;hm.duration=.95f;hm.startLifetime=.01f;hm.loop=false;hm.playOnAwake=true;
            hm.scalingMode=ParticleSystemScalingMode.Hierarchy;hm.maxParticles=1;
            var emission=host.emission;emission.enabled=false;var shape=host.shape;shape.enabled=false;
            host.useAutoRandomSeed=false;host.randomSeed=16200;host.GetComponent<ParticleSystemRenderer>().enabled=false;
            var expand=Curve(0,.03f,.12f,.54f,.3f,.82f,.65f,1,1,1.1f);
            var ring=Particle(root,"01_Fractured_Front",front,light,0,.58f,1,Vector3.one*3.15f,new Color(1,.36f,.035f,.95f));
            Expansion(ring,expand);
            var edge=Particle(root,"02_White_Hot_Edge",rim,light,0,.58f,1,Vector3.one*3.15f,new Color(1,.92f,.73f,.95f));
            Expansion(edge,expand);
            var aura=Particle(root,"02b_Orange_Corona",corona,light,0,.58f,1,Vector3.one*3.15f,new Color(1,.22f,.015f,.18f));
            Expansion(aura,expand);
            var after=Particle(root,"03_Secondary_Pulse",front,light,.055f,.45f,1,Vector3.one*2.72f,new Color(1,.32f,.035f,.65f));
            Expansion(after,expand);var am=after.main;am.startRotation3D=true;am.startRotationZ=.13f;
            var sheet=Particle(root,"04_Radial_Blast",petals,light,.005f,.19f,1,Vector3.one*3.25f,new Color(1,.4f,.06f,.15f));
            Expansion(sheet,expand);
            var sparks=Particle(root,"05_Explosive_Sparks",needle,light,.008f,.33f,18,new Vector3(.011f,.011f,.85f),new Color(1,.77f,.33f,1));
            var sm=sparks.main;sm.startSpeed=new ParticleSystem.MinMaxCurve(10,22);sm.startLifetime=new ParticleSystem.MinMaxCurve(.16f,.29f);
            sm.startSizeZ=new ParticleSystem.MinMaxCurve(.5f,1.25f);
            var ss=sparks.shape;ss.enabled=true;ss.shapeType=ParticleSystemShapeType.Cone;ss.angle=86;ss.radius=.08f;ss.alignToDirection=true;
            Expansion(sparks,Curve(0,.25f,.12f,1,.55f,.7f,1,0));
            var embers=Particle(root,"06_Cooling_Embers",needle,light,.025f,.72f,20,new Vector3(.028f,.028f,.11f),new Color(1,.33f,.025f,.9f));
            var em=embers.main;em.startSpeed=new ParticleSystem.MinMaxCurve(2.5f,6);em.startLifetime=new ParticleSystem.MinMaxCurve(.42f,.82f);em.gravityModifier=.045f;
            var es=embers.shape;es.enabled=true;es.shapeType=ParticleSystemShapeType.Cone;es.angle=81;es.radius=.12f;es.alignToDirection=true;
            Expansion(embers,Curve(0,.2f,.14f,1,.7f,.55f,1,0));
            var glow=Particle(root,"07_Soft_Impact_Glow",disc,light,0,.12f,1,Vector3.one*.8f,new Color(1,.44f,.07f,.55f));
            Expansion(glow,Curve(0,.15f,.2f,1,1,1.5f));
            var flash=Particle(root,"08_White_Impact_Flash",star,light,0,.16f,1,Vector3.one*1.65f,new Color(1,.94f,.75f,1));
            Expansion(flash,Curve(0,.2f,.2f,1,1,.2f));
            PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);SaveOwnedAssets();
        }
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);EditorSceneManager.ClosePreviewScene(scene);}
        Selection.activeObject=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);EditorGUIUtility.PingObject(Selection.activeObject);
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
            effect.name="Nova Shockwave - Looping Preview"; effect.transform.position=new Vector3(0,2.4f,0);
            foreach(var t in effect.GetComponentsInChildren<Transform>(true)){t.gameObject.layer=31;PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);}
            PrefabUtility.RecordPrefabInstancePropertyModifications(effect.transform);
            foreach(var ps in effect.GetComponentsInChildren<ParticleSystem>())
            {
                ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear); var m=ps.main; m.duration=1.6f;m.loop=true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
            }
            camera=new GameObject("ShockwaveNova Preview Camera").AddComponent<Camera>(); camera.tag="MainCamera";
            camera.transform.position=new Vector3(5.6f,4.3f,-10);camera.transform.LookAt(new Vector3(0,2.4f,0));
            camera.orthographic=true;camera.orthographicSize=3.85f;camera.nearClipPlane=.05f;camera.farClipPlane=70;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.08f,.11f);
            camera.cullingMask=1<<31;camera.allowHDR=true;
            var data=camera.GetUniversalAdditionalCameraData();data.requiresColorOption=CameraOverrideOption.Off;
            data.requiresDepthOption=CameraOverrideOption.On;data.renderPostProcessing=true;data.volumeLayerMask=1<<31;
            data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            var key=new GameObject("Key Light").AddComponent<Light>();key.type=LightType.Directional;
            key.transform.rotation=Quaternion.Euler(40,-30,0);key.intensity=.8f;key.cullingMask=1<<31;
            var volume=new GameObject("Preview Bloom").AddComponent<Volume>();volume.gameObject.layer=31;volume.isGlobal=true;volume.priority=100;
            string profilePath=Art+"/ShockwaveNova_PreviewVolume.asset";
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if(profile==null)
            {
                profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,profilePath);
                var bloom=profile.Add<Bloom>(true);bloom.intensity.Override(.75f);bloom.threshold.Override(.8f);bloom.scatter.Override(.6f);
                var tone=profile.Add<Tonemapping>(true);tone.mode.Override(TonemappingMode.Neutral);
                foreach(var component in profile.components)AssetDatabase.AddObjectToAsset(component,profile);
            }
            volume.sharedProfile=profile;
            var wall=StageMaterial("M_ShockwaveNova_PreviewBackdrop",new Color(.055f,.07f,.095f));
            var grid=StageMaterial("M_ShockwaveNova_PreviewGrid",new Color(.07f,.09f,.11f));
            var floor=StageMaterial("M_ShockwaveNova_PreviewFloor",new Color(.04f,.05f,.07f));
            Block("Backdrop",new Vector3(0,2.4f,3),new Vector3(40,24,.1f),wall);
            Block("Ground",new Vector3(0,-1.1f,0),new Vector3(40,.1f,40),floor);
            for(int x=-9;x<=9;x++)Block("Floor grid X "+x,new Vector3(x,-1.03f,0),new Vector3(.012f,.01f,24),grid);
            for(int z=-9;z<=9;z++)Block("Floor grid Z "+z,new Vector3(0,-1.03f,z),new Vector3(24,.01f,.012f),grid);
            SaveOwnedAssets();EditorSceneManager.SaveScene(scene,ScenePath);
            rt=new RenderTexture(960,700,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;
            image=new Texture2D(960,700,TextureFormat.RGB24,false);
            Action<string> capture=path=>{camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,960,700),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());};
            var root=effect.GetComponent<ParticleSystem>();
            for(int i=0;i<48;i++){root.Simulate(i/30f+.0001f,true,true,false);capture(Capture+"/frame_"+i.ToString("D3")+".png");}
            root.Simulate(.11f,true,true,false);capture(Capture+"/ShockwaveNova_Hero.png");
            camera.transform.position=new Vector3(0,2.4f,-10);camera.transform.LookAt(new Vector3(0,2.4f,0));
            capture(Capture+"/ShockwaveNova_Front.png");
            camera.transform.position=new Vector3(9,3.4f,-2);camera.transform.LookAt(new Vector3(0,2.4f,0));
            capture(Capture+"/ShockwaveNova_Side.png");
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
            var main=systems.First(p=>p.name=="01_Fractured_Front");var buffer=new ParticleSystem.Particle[8];main.GetParticles(buffer);
            float early=buffer[0].GetCurrentSize3D(main).x;root.Simulate(.4f,true,true,false);main.GetParticles(buffer);
            if(buffer[0].GetCurrentSize3D(main).x<=early)throw new InvalidOperationException("Wave does not expand.");
            string report="PASS: "+systems.Length+" particle systems; valid packed meshes/materials/shaders; non-looping; expanding; deterministic replay; expired by 0.9s. "+string.Join(", ",samples);
            Directory.CreateDirectory(Capture);File.WriteAllText(Capture+"/Validation.txt",report);return report;
        }
        finally{UnityEngine.Object.DestroyImmediate(instance);EditorSceneManager.ClosePreviewScene(scene);}
    }
}
