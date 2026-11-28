using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class ProjectileDesignerTests
{
    [Test]
    public void EditingInheritedFanOffsetPreservesOtherHeadingsAtDifferentElevations()
    {
        var pattern = ScriptableObject.CreateInstance<ShotPattern>();
        var payload = ScriptableObject.CreateInstance<ProjectileSkillPayloadDef>();
        try
        {
            using var so = new SerializedObject(payload);
            so.FindProperty("spreadAngle").floatValue = 40;
            so.ApplyModifiedPropertiesWithoutUndo();
            pattern.GenerateInheritedFan(5, 40);
            var shot = pattern.shots[2];
            shot.offset = Vector3.right * .1f;
            pattern.shots[2] = shot;
            foreach (float pitch in new[] { -60f, 0f, 35f })
            {
                var muzzle = new Pose(Vector3.zero, Quaternion.Euler(pitch, 70, 18));
                for (int i = 0; i < 5; i++)
                {
                    var inherited = payload.ResolveShotPose(null, muzzle, muzzle.forward, i, 5);
                    var edited = payload.ResolveShotPose(pattern, muzzle, muzzle.forward, i, 5);
                    Assert.Less(Quaternion.Angle(inherited.rotation, edited.rotation), .06f);
                    Assert.AreEqual(i == 2 ? .1f : 0f, edited.position.magnitude, .0001f);
                }
            }
        }
        finally { Object.DestroyImmediate(pattern); Object.DestroyImmediate(payload); }
    }

    [TestCase(ShotPattern.Template.Fan, 5, 130f)]
    [TestCase(ShotPattern.Template.Fan, 4, 130f)]
    [TestCase(ShotPattern.Template.Single, 1, 130f)]
    [TestCase(ShotPattern.Template.Ring, 8, 0f)]
    public void FiringFrameUsesTheAuthoredSpread(ShotPattern.Template template, int count, float expectedYaw)
    {
        var pattern = ScriptableObject.CreateInstance<ShotPattern>();
        try
        {
            pattern.Generate(template, count, 80, 130);
            var local = ProjectileDesigner.LocalFiringFrame(pattern);
            Assert.That(Quaternion.Angle(local, Quaternion.Euler(0, expectedYaw, 0)), Is.LessThan(.05f));
            pattern.orientation = Quaternion.Inverse(local).eulerAngles;
            Assert.That(Vector3.Angle(Quaternion.Euler(pattern.orientation) * local * Vector3.forward,
                Vector3.forward), Is.LessThan(.05f));
        }
        finally { Object.DestroyImmediate(pattern); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DragBendMovesTheGripAndKeepsBothEndsFixed(bool useWaypoints)
    {
        var phase = new ProjectileMotion.Phase { kind = ProjectileMotion.Kind.Curve };
        if (useWaypoints)
            for (int i = 1; i <= 3; i++) phase.knots.Add(new ProjectileMotion.Knot { fraction = i * .25f });
        var start = new Pose(Vector3.right, Quaternion.Euler(30, 45, 0));
        var target = Vector3.forward * 8;
        var before = phase.Sample(start, target, .5f);
        var drag = new Vector3(.2f, 1.5f, -.4f);
        ProjectileDesigner.MoveBend(phase, Quaternion.Inverse(start.rotation) * drag);
        Assert.That(Vector3.Distance(phase.Sample(start, target, .5f), before + drag), Is.LessThan(.0001f));
        Assert.That(phase.Sample(start, target, 0), Is.EqualTo(start.position));
        Assert.That(phase.Sample(start, target, 1), Is.EqualTo(target));
    }

    [Test]
    public void FastCurveSweepsItsApexBeforeJoiningNextPhase()
    {
        var motion = ScriptableObject.CreateInstance<ProjectileMotion>();
        try
        {
            var arc = new ProjectileMotion.Phase { kind = ProjectileMotion.Kind.Curve, duration = .002f,
                departure = Vector3.up * 8f, arrival = Vector3.up * 8f };
            motion.phases = new() { arc, new ProjectileMotion.Phase() };
            var end = Vector3.right * 3f;
            var flight = new ProjectileMotion.Flight(motion, Pose.identity, end, 4f);
            float remaining = .02f, peak = 0;
            while (flight.phaseIndex == 0)
            {
                flight.Step(ref remaining, end);
                peak = Mathf.Max(peak, flight.pose.position.y);
            }
            Assert.That(peak, Is.GreaterThan(5.98f));
            Assert.That(Vector3.Distance(flight.phaseStart.position, end), Is.LessThan(.001f));
            Assert.That(remaining, Is.EqualTo(.018f).Within(.00001f));
        }
        finally { Object.DestroyImmediate(motion); }
    }

    [Test]
    public void LostTargetKeepsHeadingAndPointOnlyAimStaysFixed()
    {
        var motion = ScriptableObject.CreateInstance<ProjectileMotion>();
        var anchor = new GameObject("Moving target");
        try
        {
            motion.phases = new() { new ProjectileMotion.Phase { kind = ProjectileMotion.Kind.Seek } };
            var bound = new ProjectileFlightTarget(Vector3.right, null, anchor.transform);
            var fixedPoint = new ProjectileFlightTarget(Vector3.right);
            anchor.transform.position = Vector3.up;
            Assert.That(bound.LivePoint(), Is.EqualTo(Vector3.right + Vector3.up));
            var flight = new ProjectileMotion.Flight(motion, Pose.identity, bound.point, 10f);
            float dt = .01f;
            while (dt > 0) flight.Step(ref dt, bound.LivePoint());
            Vector3 heading = flight.pose.forward;
            anchor.SetActive(false);
            Assert.That(bound.LivePoint(), Is.Null);
            dt = .02f;
            while (dt > 0) flight.Step(ref dt, bound.LivePoint());
            Assert.That(Vector3.Angle(heading, flight.pose.forward), Is.LessThan(.01f));
            Assert.That(fixedPoint.LivePoint(), Is.EqualTo(Vector3.right));
        }
        finally { Object.DestroyImmediate(motion); Object.DestroyImmediate(anchor); }
    }

    [TestCase(ShotPattern.Template.Ring, 1)]
    [TestCase(ShotPattern.Template.Ring, 8)]
    [TestCase(ShotPattern.Template.Fan, 5)]
    public void PatternGeometryAndIndependentPresetRoundTrip(ShotPattern.Template type, int count)
    {
        var p = ScriptableObject.CreateInstance<ShotPattern>();
        var m = ScriptableObject.CreateInstance<ProjectileMotion>();
        var prefix = "Assets/" + Guid.NewGuid().ToString("N");
        try
        {
            p.Generate(type,count,60,13);
            Assert.That(p.shots.Count,Is.EqualTo(count));
            if (count > 1) Assert.That(Vector3.Angle(p.Resolve(0,Pose.identity).forward,p.Resolve(count-1,Pose.identity).forward),
                Is.EqualTo(type == ShotPattern.Template.Ring ? 45 : 60).Within(.001f));
            var shot = p.shots[0];
            shot.offset = Vector3.right;
            p.shots[0] = shot;
            p.orientation = new Vector3(30,45,10);
            Pose origin = new Pose(Vector3.one,Quaternion.Euler(0,90,0));
            var expected = p.Resolve(0,origin);
            var knots = m.phases[1].knots;
            knots.Add(new ProjectileMotion.Knot { fraction=.5f, offset=Vector3.up });
            AssetDatabase.CreateAsset(p,prefix+"p.asset");
            AssetDatabase.CreateAsset(m,prefix+"m.asset");
            Undo.RecordObject(p,"Test pattern undo");
            p.orientation = Vector3.zero;
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(p.orientation,Is.EqualTo(new Vector3(30,45,10)));
            Undo.PerformRedo();
            Assert.That(p.orientation,Is.EqualTo(Vector3.zero));
            Undo.PerformUndo();
            AssetDatabase.SaveAssetIfDirty(p);
            var pp = AssetDatabase.LoadAssetAtPath<ShotPattern>(prefix+"p.asset");
            Assert.That(pp.Resolve(0,origin).position,Is.EqualTo(expected.position));
            var phase = AssetDatabase.LoadAssetAtPath<ProjectileMotion>(prefix+"m.asset").phases[1];
            var end = new Vector3(10,0,0);
            Assert.That(phase.Sample(origin,end,0),Is.EqualTo(origin.position));
            Assert.That(phase.Sample(origin,end,.5f),Is.EqualTo(phase.Anchor(origin,end,knots[0])));
            Assert.That(phase.Sample(origin,end,1),Is.EqualTo(end));
        }
        finally
        {
            AssetDatabase.DeleteAsset(prefix+"p.asset"); AssetDatabase.DeleteAsset(prefix+"m.asset");
            if (p) Object.DestroyImmediate(p); if (m) Object.DestroyImmediate(m);
        }
    }

    // Called by the project's Play Mode test assembly.
    public static IEnumerator RangeCase(bool moving, bool wall, bool close)
    {
        var pattern = ScriptableObject.CreateInstance<ShotPattern>();
        pattern.Generate(ShotPattern.Template.Ring,8,360,0);
        pattern.orientation = new Vector3(30,0,0);
        var motion = ScriptableObject.CreateInstance<ProjectileMotion>();
        motion.phases[0].distance = 2f;
        motion.phases[1].duration = .4f;
        if (moving) motion.phases[1] = new ProjectileMotion.Phase {
            kind=ProjectileMotion.Kind.Seek, degreesPerSecond=900, speedMultiplier=1.5f };
        var input = new ProjectileDesignerRange.Settings { muzzle=new Vector3(80,80,80), speed=12,
            moves=moving, direction=Vector3.forward, targetSpeed=1, wall=wall, lifetime=2 };
        input.aim = input.muzzle + Vector3.right * (close ? .8f : 6f);
        input.wallCenter = input.muzzle + Vector3.right*3f;
        input.wallSize = new Vector3(.08f,12,12);
        var range = new GameObject("Designer range test").AddComponent<ProjectileDesignerRange>();
        try
        {
            range.Fire(pattern,motion,input,null);
            float deadline=Time.realtimeSinceStartup+12f;
            while (range.traces.Any(t=>string.IsNullOrEmpty(t.outcome)) && Time.realtimeSinceStartup<deadline)
                yield return new WaitForFixedUpdate();
            Assert.That(range.traces.Count,Is.EqualTo(8));
            for (int i=0;i<8;i++)
            {
                var trace=range.traces[i];
                Assert.That(trace.outcome,Is.EqualTo(wall?"Wall":"Target"), $"Shot {i}");
                var flight=new ProjectileMotion.Flight(motion,pattern.Resolve(i,new Pose(input.muzzle,Quaternion.identity)),input.aim,input.speed);
                Assert.That(trace.times.Count,Is.GreaterThan(1));
                for(int j=1;j<trace.times.Count-1;j++)
                {
                    float left=Time.fixedDeltaTime;
                    while(left>0 && !flight.Finished) flight.Step(ref left,input.TargetAt((j-1)*Time.fixedDeltaTime));
                    Assert.That(Vector3.Distance(flight.pose.position,trace.positions[j]),Is.LessThanOrEqualTo(.05f),
                        $"Shot {i}, tick {j}");
                }
            }
        }
        finally
        {
            range.StopRun(); Object.Destroy(motion); Object.Destroy(pattern);
        }
    }

    public static IEnumerator GunAndSkill()
    {
        var player = new PlayerSlideTestFixture();
        var flags = BindingFlags.Instance|BindingFlags.NonPublic;
        var pattern = ScriptableObject.CreateInstance<ShotPattern>();
        var config = ScriptableObject.CreateInstance<ProjectileConfig>();
        var motion = ScriptableObject.CreateInstance<ProjectileMotion>();
        var payload = ScriptableObject.CreateInstance<ProjectileSkillPayloadDef>();
        var skill = ScriptableObject.CreateInstance<SkillDefinition>();
        var stats = ScriptableObject.CreateInstance<CharacterStats>();
        var caster = new GameObject("Designer skill caster");
        GunConfig gun = null;
        try
        {
            yield return (IEnumerator)typeof(PlayerSlideTestFixture).GetMethod("Setup",flags).Invoke(player,new object[]{false,true,"Roma"});
            var ctx=(PlayerContext)typeof(PlayerSlideTestFixture).GetField("ctx",flags).GetValue(player);
            var weapon=ctx.WeaponSystem;
            var original=weapon.CurrentWeapon;
            if(!original) original=AssetDatabase.FindAssets("t:GunConfig").Select(g=>AssetDatabase.LoadAssetAtPath<GunConfig>(
                AssetDatabase.GUIDToAssetPath(g))).First(g=>g.BulletPrefab && g.BulletPrefab.GetComponent<Projectile>());
            gun=Object.Instantiate(original);
            pattern.Generate(ShotPattern.Template.Ring,8,360,0);
            pattern.orientation=new Vector3(30,0,0);
            config.motion=motion;
            gun.shotPattern=pattern;
            gun.primaryProjectileConfig=config;
            weapon.Equip(gun,WeaponInstanceFactory.CreatePlainInstance(gun));
            WeaponAimTestSource.Bind(weapon,ctx.transform);
            int before=weapon.CurrentAmmo;
            Assert.That(weapon.TryShoot(),Is.True);
            var spawned=Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).Where(p=>p.config==config).ToArray();
            Assert.That(spawned.Length,Is.EqualTo(8));
            Assert.That(weapon.CurrentAmmo,Is.EqualTo(before-1));
            foreach(var p in spawned) p.DespawnForRoomTransition();

            payload.shotPattern=pattern;
            var prefab=weapon.projectilePrefab.GetComponent<Projectile>();
            var so=new SerializedObject(payload);
            so.FindProperty("projectilePrefab").objectReferenceValue=prefab;
            so.FindProperty("projectileConfigOverride").objectReferenceValue=config;
            so.ApplyModifiedPropertiesWithoutUndo();
            var actor = caster.AddComponent<IdentityProbeContext>();
            actor.SetIdentity(AITargetIdentity.Player);
            stats.Enagy = 100;
            actor.baseStats = stats;
            var user = caster.AddComponent<SkillUserSystem>();
            user.transform.SetPositionAndRotation(ctx.transform.position, Quaternion.Euler(0,55,0));
            skill.skillId = "designer-test";
            skill.baseManaCost = 25;
            skill.baseMaxCharges = 1;
            skill.baseCooldown = 12;
            skill.payload = CompositeSkillFixture.Wrap(skill, payload);
            var instance = new SkillInstance { def = skill };
            var orchestrator = new SkillCastOrchestrator(caster.transform);
            instance.BindCharges(orchestrator.GetOrCreateCharges(skill));
            int releases = 0;
            orchestrator.CastReleased += _ => releases++;
            var result = orchestrator.TryStartCast(new SkillCastRequest(instance,user,animationDriver:null,useAnimationDriver:false));
            Assert.That(result.Kind, Is.EqualTo(SkillCastStartKind.ImmediateSuccess));
            Assert.That(releases, Is.EqualTo(1));
            Assert.That(user.StoredEnergy, Is.EqualTo(75f));
            var skillShots=Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).Where(p=>p.SourceSkillExecution==payload).ToArray();
            Assert.That(skillShots.Length,Is.EqualTo(8));
            Assert.That(skillShots.Any(s=>spawned.Contains(s)),Is.True,"Pool reuse across sources");
            var first=pattern.Resolve(0,new Pose(user.transform.position,user.transform.rotation));
            Assert.That(skillShots.Any(s=>Vector3.Angle(s.transform.forward,first.forward)<.1f),Is.True);
            foreach(var shot in skillShots) shot.DespawnForRoomTransition();
            payload.shotPattern=null;
            var cast = new SkillCastContext(user, skill, new FinalSkillStats { projectileCount=2 });
            Assert.That(payload.ExecuteWithResult(cast).Success,Is.True);
            Assert.That(Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).Count(p=>p.SourceSkillExecution==payload),Is.EqualTo(2));
            foreach (var shot in Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None))
                if (shot.SourceSkillExecution == payload) shot.DespawnForRoomTransition();
            gun.shotPattern = null;
            gun.primaryProjectileConfig = null;
            typeof(WeaponSystem).GetField("nextFireTime", flags).SetValue(weapon, 0f);
            var prior = Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None);
            Assert.That(weapon.TryShoot(), Is.True);
            var legacy = Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).Except(prior).ToArray();
            Assert.That(legacy.Length, Is.EqualTo(1));
            legacy[0].DespawnForRoomTransition();
        }
        finally
        {
            foreach(var shot in Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None))
                if(shot.config==config) shot.DespawnForRoomTransition();
            player.TearDown();
            Object.DestroyImmediate(gun); Object.DestroyImmediate(config); Object.DestroyImmediate(payload);
            Object.DestroyImmediate(motion); Object.DestroyImmediate(pattern);
            Object.DestroyImmediate(caster); Object.DestroyImmediate(stats); Object.DestroyImmediate(skill);
        }
    }
}
