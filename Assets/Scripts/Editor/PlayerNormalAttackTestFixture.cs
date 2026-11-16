using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

// Uses the production player and its persistent Input System UnityEvents.
public sealed partial class PlayerNormalAttackTestFixture
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> owned = new();
    PlayerContext ctx;
    PlayerInput input;
    Mouse mouse;
    Keyboard keyboard;
    GameObject targetRoot;
    GameObject wall;
    Camera camera;
    Vector3 cameraPosition;
    Quaternion cameraRotation;
    InputSettings originalInputSettings;
    InputSettings.BackgroundBehavior originalBackground;
    InputSettings.EditorInputBehaviorInPlayMode originalEditorInput;
    GlobalTimeScaleManager oldTime;
    TimeSlowManager oldSlow;
    T Own<T>(T value) where T : Object { owned.Add(value); return value; }

    IEnumerator Setup(CharacterStats definition = null)
    {
        originalInputSettings = InputSystem.settings;
        originalBackground = originalInputSettings.backgroundBehavior;
        originalEditorInput = originalInputSettings.editorInputBehaviorInPlayMode;
        originalInputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        originalInputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        oldTime = Object.FindAnyObjectByType<GlobalTimeScaleManager>();
        oldSlow = Object.FindAnyObjectByType<TimeSlowManager>();
        camera = Camera.main;
        if (camera == null)
        {
            var go = Own(new GameObject("Normal attack camera"));
            go.tag = "MainCamera";
            camera = go.AddComponent<Camera>();
        }
        cameraPosition = camera.transform.position;
        cameraRotation = camera.transform.rotation;
        var parent = Own(new GameObject("Normal attack fixture"));
        parent.SetActive(false);
        var root = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefab/Player/Player.prefab"), parent.transform);
        ctx = root.GetComponentInChildren<PlayerContext>(true);
        root.GetComponentInChildren<CharacterContextPartyLoader>(true).ConfigureRuntimeDefinitionOverride(
            definition != null ? definition : UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterStats>(
                "Assets/Scripts/CharacterStats/Asosiation/ChaDef.Roma.asset"));
        input = root.GetComponentInChildren<PlayerInput>(true);
        input.enabled = false;
        root.GetComponentInChildren<CharacterVerticalMotor>(true).enabled = false;
        root.transform.position = new Vector3(100, 100, 100);
        camera.transform.position = ctx.transform.position + new Vector3(0, 1, -4);
        camera.transform.rotation = Quaternion.identity;
        parent.SetActive(true);
        yield return null;
        yield return null;
        ctx.ResolveReferences();
        ctx.VerticalMotor.enabled = false;
        ctx.moveInput = Vector2.zero;
        ctx.movement.enabled = false;
        mouse = InputSystem.AddDevice<Mouse>();
        keyboard = InputSystem.AddDevice<Keyboard>();
        input.enabled = true;
        input.SwitchCurrentControlScheme(keyboard, mouse);
        input.ActivateInput();
        input.SwitchCurrentActionMap("Player");
        yield return null;
    }

    void Buttons(bool left = false, bool right = false)
    {
        var state = new MouseState();
        if (left) state = state.WithButton(MouseButton.Left);
        if (right) state = state.WithButton(MouseButton.Right);
        InputSystem.QueueStateEvent(mouse, state);
        InputSystem.Update();
    }

    void AssertLight()
    {
        Assert.That(ctx.MeleeController.IsComboActive, Is.True);
        Assert.That(ctx.MeleeController.CurrentMeleeType, Is.EqualTo(MeleeType.Light));
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.False);
        Assert.That(ctx.WeaponSystem.IsFiringHeld, Is.False);
    }

    IEnumerator WaitForComboEnd()
    {
        float deadline = Time.realtimeSinceStartup + 5;
        while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
    }

    public IEnumerator ClicksAdvanceCombo()
    {
        yield return Setup();
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        Buttons(left: true);
        AssertLight();
        Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.Zero);
        Buttons();
        Buttons(left: true); // Early second click must survive until the chain window opens.
        float deadline = Time.realtimeSinceStartup + 3;
        while (ctx.AnimBrain.CurrentMeleeStepIndex != 1 && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(1));
        AssertLight();
        yield return WaitForComboEnd(); // Holding the second click must not repeat the final step.
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
        Buttons();
        Buttons(left: true);
        AssertLight();
        Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.Zero);
    }

    public IEnumerator HoldingDoesNotQueueAnotherStep()
    {
        yield return Setup();
        Buttons(left: true);
        AssertLight();
        float deadline = Time.realtimeSinceStartup + 5;
        while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
        {
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.Zero);
            yield return null;
        }
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
    }

    public IEnumerator RapidClicksRespectFullActions(bool stopAfterBurst)
    {
        yield return Setup();
        var steps = new List<int>();
        var starts = new List<float>();
        var durations = new List<float>();
        int interrupted = 0;
        var combo = ctx.baseStats.animProfile.lightMeleeSkill;
        void Observe(CharacterAnimBrain.PlaybackSignal signal)
        {
            if (signal.Kind != CharacterAnimBrain.PlaybackKind.Melee) return;
            if (signal.Phase == CharacterAnimBrain.PlaybackPhase.Started)
            {
                steps.Add(ctx.AnimBrain.CurrentMeleeStepIndex);
                starts.Add(Time.time);
            }
            else if (signal.Phase == CharacterAnimBrain.PlaybackPhase.Completed)
                durations.Add(Time.time - starts[starts.Count - 1]);
            else if (signal.Phase == CharacterAnimBrain.PlaybackPhase.Interrupted) interrupted++;
        }
        ctx.AnimBrain.PlaybackEvent += Observe;
        try
        {
            Buttons(left: true);
            AssertLight();
            for (int i = 0; i < 20; i++) { Buttons(); Buttons(left: true); }
            Buttons();
            float deadline = Time.realtimeSinceStartup + 8f;
            while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
            {
                if (!stopAfterBurst) { Buttons(); Buttons(left: true); }
                yield return null;
            }
            Buttons();
            Assert.That(ctx.MeleeController.IsComboActive, Is.False);
            Assert.That(steps, Is.EqualTo(stopAfterBurst ? new[] { 0, 1 } : Enumerable.Range(0, combo.MeleeStepCount).ToArray()),
                "Only a press during the new Action may queue its successor.");
            Assert.That(interrupted, Is.Zero, "Buffered clicks must not cancel the current playback.");
            Assert.That(durations.Count, Is.EqualTo(steps.Count));
            for (int i = 0; i < steps.Count; i++)
                Assert.That(durations[i], Is.GreaterThanOrEqualTo(combo.GetMeleeStep(steps[i]).executionSkill.skillClip.Clip.length - .04f),
                    $"Action {steps[i] + 1} must reach its clip end, not stop at Chain Window start.");
        }
        finally { ctx.AnimBrain.PlaybackEvent -= Observe; }
    }

    public IEnumerator RomaFourActionCombo()
    {
        yield return Setup();
        var combo = ctx.baseStats.animProfile.lightMeleeSkill;
        Assert.That(combo.MeleeStepCount, Is.EqualTo(4));
        Assert.That(combo.ValidateMelee(out var error), Is.True, error);
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        for (int step = 0; step < combo.MeleeStepCount; step++)
        {
            Buttons();
            Buttons(left: true);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (ctx.AnimBrain.CurrentMeleeStepIndex != step && Time.realtimeSinceStartup < deadline)
                yield return null;
            AssertLight();
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(step));
            var clip = combo.GetMeleeStep(step).executionSkill.skillClip.Clip;
            Assert.That(clip.name, Is.EqualTo("Roma_AutoAttack_Test02 Action_" + (step + 1)));
            Assert.That(ctx.Visual.animancer.Layers[0].CurrentState.Clip, Is.SameAs(clip));
            var arm = ctx.Visual.ModelAnimator.transform.Find(
                "root/c_traj/root.x/spine_01.x/spine_02.x/shoulder.l/arm_stretch.l");
            Assert.That(arm, Is.Not.Null);
            var before = arm.localRotation;
            yield return new WaitForSeconds(.25f);
            Assert.That(Quaternion.Angle(before, arm.localRotation), Is.GreaterThan(.5f),
                "The imported Generic clip must animate Roma's actual skeleton.");
        }
        // An extra click during the final action must let the combo finish.
        Buttons();
        Buttons(left: true);
        yield return WaitForComboEnd();
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
        var milano = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>(
            "Assets/Data/Animation/Milano/Milano_AnimProfile.asset");
        Assert.That(milano.lightMeleeSkill, Is.Not.SameAs(combo));
        Assert.That(milano.lightMeleeSkill.MeleeStepCount, Is.EqualTo(2));
    }

    public IEnumerator RomaReturnsToIdleWithoutSinking(int lastAction)
    {
        yield return Setup();
        var mesh = Own(new Mesh());
        var body = ctx.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name == "Roma_Body");
        float actorY = ctx.transform.position.y;
        for (int step = 0; step < lastAction; step++)
        {
            Buttons(); Buttons(left: true);
            float deadline = Time.realtimeSinceStartup + 4;
            while (ctx.AnimBrain.CurrentMeleeStepIndex != step && Time.realtimeSinceStartup < deadline) yield return null;
            AssertLight();
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(step));
        }
        Buttons();
        yield return WaitForComboEnd();
        float until = Time.realtimeSinceStartup + .6f;
        int samples = 0;
        while (Time.realtimeSinceStartup < until)
        {
            yield return new WaitForEndOfFrame();
            body.BakeMesh(mesh);
            float min = mesh.vertices.Min(v => body.transform.TransformPoint(v).y - ctx.transform.position.y);
            Assert.That(min, Is.GreaterThan(-.065f), $"Action {lastAction} return-to-Idle: mesh below capsule floor");
            Assert.That(ctx.transform.position.y, Is.EqualTo(actorY).Within(.001f));
            samples++;
        }
        Assert.That(samples, Is.GreaterThan(5));
        Assert.That(ctx.Visual.animancer.Layers[0].CurrentState.Weight, Is.EqualTo(1f).Within(.001f));
    }

    public IEnumerator AimShootsAndReleaseStopsFire()
    {
        yield return Setup();
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        Buttons(right: true);
        Assert.That(ctx.WeaponSystem.IsAiming, Is.True);
        Buttons(left: true, right: true);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.True);
        yield return new WaitForSeconds(.2f);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.LessThan(ammo));
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        Buttons(left: true);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.False);
        Assert.That(ctx.WeaponSystem.IsFiringHeld, Is.False);
        Assert.That(ctx.MeleeController.IsComboActive, Is.False, "Releasing Aim must not synthesize a melee press.");
        Buttons();
        Buttons(left: true);
        AssertLight();
    }

    public IEnumerator DisabledInputClearsShooting()
    {
        yield return Setup();
        Buttons(right: true);
        Buttons(left: true, right: true);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.True);
        var handler = ctx.GetComponentInChildren<PlayerInputHandler>(true);
        handler.enabled = false;
        Assert.That(ctx.stateHub.DesiredFireHeld || ctx.WeaponSystem.IsAiming || ctx.WeaponSystem.IsFiringHeld, Is.False);
        Buttons();
        Buttons(left: true);
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        Buttons();
        handler.enabled = true;
        Buttons(left: true);
        AssertLight();
    }

    public IEnumerator BlockedAimDoesNotQueueHipFire()
    {
        yield return Setup();
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        Buttons(left: true);
        AssertLight();
        Buttons(right: true);
        Assert.That(ctx.WeaponSystem.IsAiming, Is.False);
        Buttons(left: true, right: true);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.False);
        Buttons(right: true); // A released tap must not turn into a shot after the combo.
        yield return WaitForComboEnd();
        yield return null;
        Assert.That(ctx.WeaponSystem.IsAiming, Is.True, "Held Aim resumes without a new mouse event.");
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.False);
        Assert.That(ctx.WeaponSystem.IsFiringHeld, Is.False);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
        Buttons(right: true);
        Buttons(left: true, right: true);
        Assert.That(ctx.WeaponSystem.IsAiming && ctx.stateHub.DesiredFireHeld, Is.True);
    }

    public IEnumerator HeldAimStartsAfterMelee(bool heavy)
    {
        yield return Setup();
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        MeleeClick(heavy);
        Assert.That(ctx.MeleeController.IsComboActive, Is.True);
        if (!heavy) MeleeClick(false); // An already queued action must also finish before Aim.
        Buttons(right: true);
        float deadline = Time.realtimeSinceStartup + 5;
        while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
        {
            Assert.That(ctx.WeaponSystem.IsAiming, Is.False);
            yield return null;
        }
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        if (!heavy) Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(1));
        yield return null;
        Assert.That(ctx.WeaponSystem.IsAiming, Is.True, "Keeping right mouse held must start Aim after melee.");
        Assert.That(ctx.stateHub.DesiredFireHeld || ctx.WeaponSystem.IsFiringHeld, Is.False);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
        Buttons();
        Assert.That(ctx.WeaponSystem.IsAiming, Is.False);
    }

    public IEnumerator PendingMeleeAimIsCanceled(string reason)
    {
        yield return Setup();
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        Buttons(left: true);
        AssertLight();
        Buttons(right: true);
        Buttons(left: true, right: true);
        Assert.That(ctx.WeaponSystem.IsAiming, Is.False);
        var handler = ctx.GetComponentInChildren<PlayerInputHandler>(true);
        int menuToken = 0;
        if (reason == "Release") Buttons(left: true);
        else if (reason == "Disable") handler.enabled = false;
        else if (reason == "Menu") menuToken = ctx.stateHub.AcquireUIStateToken(UIStateId.Inventory, "Pending Aim test");
        else if (reason == "Stun") ctx.stateHub.SetStatusEffectControlState(ControlBlockFlags.None, true);
        yield return null;
        if (reason == "Disable") handler.enabled = true;
        else if (reason == "Menu") ctx.stateHub.ReleaseUIStateToken(menuToken);
        else if (reason == "Stun") ctx.stateHub.SetStatusEffectControlState(ControlBlockFlags.None, false);
        yield return WaitForComboEnd();
        yield return null;
        Assert.That(ctx.WeaponSystem.IsAiming, Is.False, reason + " must discard pending Aim.");
        Assert.That(ctx.stateHub.DesiredFireHeld || ctx.WeaponSystem.IsFiringHeld, Is.False);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
        Buttons();
        Buttons(right: true);
        Assert.That(ctx.WeaponSystem.IsAiming, Is.True, "A fresh Aim press remains available.");
    }

    public IEnumerator HeldAimAndFireStartAfterMelee(string scenario)
    {
        yield return Setup();
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        bool heavy = scenario == "Heavy";
        MeleeClick(heavy);
        if (!heavy) MeleeClick(false); // Preserve the action already queued before Aim.
        if (scenario != "FireBeforeAim") Buttons(right: true);
        Buttons(left: true, right: true);
        float deadline = Time.realtimeSinceStartup + 5;
        while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
        {
            Assert.That(ctx.WeaponSystem.IsAiming || ctx.WeaponSystem.IsFiringHeld || ctx.stateHub.DesiredFireHeld, Is.False);
            Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammo));
            yield return null;
        }
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        if (!heavy) Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(1));
        yield return new WaitForSeconds(.2f);
        Assert.That(ctx.WeaponSystem.IsAiming && ctx.stateHub.DesiredFireHeld && ctx.WeaponSystem.IsFiringHeld, Is.True);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.LessThan(ammo), "Both held buttons must start firing without another input event.");
        Buttons(right: true);
        Assert.That(ctx.stateHub.DesiredFireHeld || ctx.WeaponSystem.IsFiringHeld, Is.False);
        Assert.That(ctx.WeaponSystem.IsAiming, Is.True);
        int releasedAmmo = ctx.WeaponSystem.CurrentAmmo;
        yield return new WaitForSeconds(.2f);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(releasedAmmo));
    }

    public IEnumerator SlideFireUsesMouseInput(bool keepAiming)
    {
        yield return Setup();
        var movement = ctx.movement;
        movement.enabled = true;
        ctx.moveInput = Vector2.up;
        movement.SetDashHeld(true);
        float deadline = Time.time + 2;
        while (ctx.DashSystem.IsDashing && Time.time < deadline) yield return null;
        yield return new WaitForSeconds(.3f);
        Assert.That(movement.IsSprinting, Is.True);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftCtrl));
        InputSystem.Update();
        ctx.moveInput = Vector2.zero;
        Assert.That(movement.IsSliding, Is.True);
        Vector3 heading = movement.PlanarVelocityWorld.normalized;
        int ammo = ctx.WeaponSystem.CurrentAmmo;
        Buttons(left: true);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.True);
        Assert.That(ctx.WeaponSystem.IsAiming || ctx.MeleeController.IsComboActive, Is.False);
        yield return new WaitForSeconds(.15f);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.LessThan(ammo));
        Assert.That(movement.IsSliding, Is.True);
        Assert.That(Vector3.Angle(heading, movement.PlanarVelocityWorld), Is.LessThan(.5f));
        Assert.That(ctx.Visual.animancer.Layers[0].CurrentState.Clip.name, Is.EqualTo("Roma_Slide"));
        Buttons();
        Assert.That(ctx.stateHub.DesiredFireHeld || ctx.WeaponSystem.IsFiringHeld, Is.False);
        Buttons(left: true);
        if (keepAiming) Buttons(left: true, right: true);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        InputSystem.Update();
        yield return null;
        yield return null;
        Assert.That(movement.IsSliding || ctx.MeleeController.IsComboActive, Is.False);
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.EqualTo(keepAiming));
        int exitAmmo = ctx.WeaponSystem.CurrentAmmo;
        yield return new WaitForSeconds(.2f);
        Assert.That(ctx.WeaponSystem.CurrentAmmo, keepAiming ? Is.LessThan(exitAmmo) : Is.EqualTo(exitAmmo));
        Buttons();
        Buttons(left: true);
        AssertLight();
    }

    public IEnumerator MenuAndStunBlockAttack()
    {
        yield return Setup();
        int token = ctx.stateHub.AcquireUIStateToken(UIStateId.Inventory, "Normal attack test");
        Buttons(left: true);
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        Buttons();
        ctx.stateHub.ReleaseUIStateToken(token);
        ctx.stateHub.SetStatusEffectControlState(ControlBlockFlags.None, true);
        Buttons(left: true);
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        Buttons();
        ctx.stateHub.SetStatusEffectControlState(ControlBlockFlags.None, false);
        Buttons(left: true);
        AssertLight();
    }

    public IEnumerator HeavyRemainsOnE()
    {
        yield return Setup();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
        InputSystem.Update();
        Assert.That(ctx.MeleeController.IsComboActive, Is.True);
        Assert.That(ctx.MeleeController.CurrentMeleeType, Is.EqualTo(MeleeType.Heavy));
        Buttons(left: true);
        Assert.That(ctx.MeleeController.CurrentMeleeType, Is.EqualTo(MeleeType.Heavy));
        Assert.That(ctx.stateHub.DesiredFireHeld, Is.False);
    }

    public IEnumerator SoftTarget(string scenario)
    {
        yield return Setup();
        targetRoot = new GameObject("Normal attack target");
        targetRoot.SetActive(false);
        var target = targetRoot.AddComponent<EnemyContext>();
        var healthObject = targetRoot;
        if (scenario == "Nested")
        {
            healthObject = new GameObject("Nested health");
            healthObject.transform.SetParent(targetRoot.transform);
        }
        target.HealthSystem = healthObject.AddComponent<HealthSystem>();
        target.HealthSystem.CTX = target;
        target.HealthSystem.maximumHealth = target.HealthSystem.currentHealth = 10000;
        targetRoot.transform.position = ctx.transform.position + new Vector3(.7f, 0, scenario == "Range" ? 6f : 3f);
        targetRoot.SetActive(true);
        if (scenario == "Wall")
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = ctx.transform.position + new Vector3(.4f, 1, 1.5f);
            wall.transform.localScale = new Vector3(4, 4, .2f);
        }
        Physics.SyncTransforms();
        typeof(PlayerTargetingController).GetMethod("TickSelection", Hidden).Invoke(ctx.Targeting, new object[] { camera });
        bool assist = scenario == "Root" || scenario == "Nested" || scenario == "Range";
        if (scenario != "Wall") Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target), TargetDiagnostic(target));
        else Assert.That(ctx.Targeting.CurrentTarget, Is.Null);
        if (scenario == "Range")
        {
            Assert.That(ctx.Targeting.TryValidateForAction(target, 4f), Is.False,
                "Regression: a selected enemy at 6 m exceeds the former melee facing cutoff.");
            camera.transform.rotation = Quaternion.Euler(0, 180, 0);
        }
        Vector3 expected = assist ? target.transform.position - ctx.transform.position : camera.transform.forward;
        expected.y = 0;
        ctx.transform.rotation = Quaternion.Euler(0, -60, 0);
        Buttons(left: true);
        AssertLight();
        Assert.That(Vector3.Angle(ctx.transform.forward, expected), Is.LessThan(.1f));
    }

    EnemyContext CreateMeleeFacingTarget()
    {
        targetRoot = new GameObject("Melee facing target");
        targetRoot.SetActive(false);
        var target = targetRoot.AddComponent<EnemyContext>();
        target.HealthSystem = targetRoot.AddComponent<HealthSystem>();
        target.HealthSystem.CTX = target;
        target.HealthSystem.maximumHealth = target.HealthSystem.currentHealth = 10000;
        target.transform.position = ctx.transform.position + new Vector3(.7f, 0, 3f);
        targetRoot.SetActive(true);
        Physics.SyncTransforms();
        typeof(PlayerTargetingController).GetMethod("TickSelection", Hidden).Invoke(ctx.Targeting, new object[] { camera });
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target), TargetDiagnostic(target));
        return target;
    }

    string TargetDiagnostic(CharacteContext target)
    {
        var point = target.transform.position + Vector3.up * .9f;
        return $"player={ctx.transform.position} camera={camera.transform.position}/{camera.transform.eulerAngles} " +
            $"screen={camera.WorldToScreenPoint(point)} size={Screen.width}x{Screen.height} " +
            $"canSelect={typeof(PlayerTargetingController).GetMethod("CanSelectTargets", Hidden).Invoke(ctx.Targeting, null)} " +
            $"valid={typeof(PlayerTargetingController).GetMethod("IsBasicTargetValid", Hidden).Invoke(ctx.Targeting, new object[] { target })}";
    }

    void MeleeClick(bool heavy)
    {
        if (!heavy) { Buttons(); Buttons(left: true); return; }
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        InputSystem.Update();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
        InputSystem.Update();
    }

    EnemyContext CreateOtherTargetAtReticle()
    {
        var root = Own(new GameObject("Competing melee target"));
        root.SetActive(false);
        var target = root.AddComponent<EnemyContext>();
        target.HealthSystem = root.AddComponent<HealthSystem>();
        target.HealthSystem.CTX = target;
        target.HealthSystem.maximumHealth = target.HealthSystem.currentHealth = 10000;
        root.transform.position = camera.transform.position + camera.transform.forward * 7f - Vector3.up * .9f;
        root.SetActive(true);
        return target;
    }

    void TickTargetSelection()
    {
        Physics.SyncTransforms();
        typeof(PlayerTargetingController).GetMethod("TickSelection", Hidden).Invoke(ctx.Targeting, new object[] { camera });
    }

    public IEnumerator MeleeFacingTracksOriginalTarget(bool heavy)
    {
        yield return Setup();
        var target = CreateMeleeFacingTarget();
        ctx.movement.enabled = true;
        MeleeClick(heavy);
        Assert.That(ctx.MeleeController.IsComboActive, Is.True);
        Quaternion initial = ctx.transform.rotation;
        camera.transform.rotation = Quaternion.Euler(0, 150, 0);
        var other = CreateOtherTargetAtReticle();
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target), "Camera orbit must retain the combo's target.");
        Assert.That(ctx.Targeting.TryGetIndicatorScreenPoint(out _), Is.False,
            "An off-screen locked target hides the arrow; it must not mark the new on-screen enemy.");
        MeleeClick(heavy);
        Assert.That(Quaternion.Angle(initial, ctx.transform.rotation), Is.LessThan(.1f),
            "A buffered click must not replace the combo heading with camera yaw.");
        target.transform.position = ctx.transform.position + new Vector3(-3, 0, 3);
        for (int i = 0; i < 4; i++) yield return null;
        Vector3 expected = Vector3.ProjectOnPlane(target.transform.position - ctx.transform.position, Vector3.up);
        Assert.That(Vector3.Angle(ctx.transform.forward, expected), Is.LessThan(10f),
            "Melee must keep following the original moving target after it leaves the reticle.");
        Assert.That(Vector3.Angle(ctx.transform.forward, camera.transform.forward), Is.GreaterThan(60f));

        ctx.MeleeController.InterruptMelee();
        other.transform.position = ctx.transform.position + Vector3.right;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(other), "Interruption releases the target lock.");
        ctx.moveInput = Vector2.up;
        yield return new WaitForSeconds(.3f);
        Assert.That(Vector3.Angle(ctx.transform.forward, camera.transform.forward), Is.LessThan(35f),
            "Ordinary camera-relative facing must resume after interruption.");
    }

    public IEnumerator MeleeFacingWithoutTarget()
    {
        yield return Setup();
        ctx.movement.enabled = true;
        MeleeClick(false);
        Quaternion initial = ctx.transform.rotation;
        camera.transform.rotation = Quaternion.Euler(0, 100, 0);
        var other = CreateOtherTargetAtReticle();
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.Null, "A targetless combo must not acquire midway.");
        MeleeClick(false);
        ctx.moveInput = Vector2.up;
        for (int i = 0; i < 5; i++) yield return null;
        Assert.That(Quaternion.Angle(initial, ctx.transform.rotation), Is.LessThan(.1f));
        yield return WaitForComboEnd();
        other.transform.position = ctx.transform.position + Vector3.right;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(other));
        yield return new WaitForSeconds(.3f);
        Assert.That(Vector3.Angle(ctx.transform.forward, camera.transform.forward), Is.LessThan(35f),
            "Normal facing must resume after natural completion.");
    }

    public IEnumerator MeleeFacingLosesTarget(string scenario)
    {
        yield return Setup();
        var target = CreateMeleeFacingTarget();
        yield return null; // Let HealthSystem.Start finish before simulating target death.
        ctx.movement.enabled = true;
        MeleeClick(false);
        Quaternion initial = ctx.transform.rotation;
        if (scenario == "Dead") target.HealthSystem.Die();
        else if (scenario == "Destroyed") Object.DestroyImmediate(target.gameObject);
        else target.gameObject.SetActive(false);
        camera.transform.rotation = Quaternion.Euler(0, -120, 0);
        var other = CreateOtherTargetAtReticle();
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.Null, "Target loss cannot select a replacement during melee.");
        MeleeClick(false);
        for (int i = 0; i < 3; i++) yield return null;
        Assert.That(Quaternion.Angle(initial, ctx.transform.rotation), Is.LessThan(.1f));
        if (target != null)
        {
            target.HealthSystem.currentHealth = 10000;
            target.gameObject.SetActive(true);
            target.transform.position = ctx.transform.position + Vector3.left * 3;
        }
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.Null);
        for (int i = 0; i < 3; i++) yield return null;
        Assert.That(Quaternion.Angle(initial, ctx.transform.rotation), Is.LessThan(.1f),
            "A lost/recycled target must not be reacquired within the same combo.");
        yield return WaitForComboEnd();
        other.transform.position = ctx.transform.position + Vector3.right;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(other));
    }

    public IEnumerator SameTargetThroughThreeActions()
    {
        yield return Setup();
        var target = CreateMeleeFacingTarget();
        MeleeClick(false);
        camera.transform.rotation = Quaternion.Euler(0, 100, 0);
        var other = CreateOtherTargetAtReticle();
        other.transform.position = ctx.transform.position + Vector3.right * .5f;
        for (int step = 0; step < 3; step++)
        {
            if (step > 0) MeleeClick(false);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (ctx.AnimBrain.CurrentMeleeStepIndex != step && Time.realtimeSinceStartup < deadline)
            {
                TickTargetSelection();
                Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target));
                yield return null;
            }
            Assert.That(ctx.AnimBrain.CurrentMeleeStepIndex, Is.EqualTo(step));
            Assert.That(ctx.MeleeController.IsComboActive, Is.True);
            TickTargetSelection();
            Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target));
        }
        float end = Time.realtimeSinceStartup + 5f;
        while (ctx.MeleeController.IsComboActive && Time.realtimeSinceStartup < end)
        {
            TickTargetSelection();
            Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target));
            yield return null;
        }
        Assert.That(ctx.MeleeController.IsComboActive, Is.False);
        other.transform.position = ctx.transform.position + Vector3.right;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(other));
        MeleeClick(false);
        AssertLight();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(other), "A new combo can lock a different target.");
    }

    public IEnumerator ComboTargetSurvivesCameraGap()
    {
        yield return Setup();
        var target = CreateMeleeFacingTarget();
        MeleeClick(false);
        string originalTag = camera.tag;
        try
        {
            camera.tag = "Untagged";
            yield return null;
            TickTargetSelection();
            Assert.That(ctx.Targeting.CurrentTarget, Is.Null, "Commands/indicator are hidden without a gameplay camera.");
        }
        finally { camera.tag = originalTag; }
        camera.transform.rotation = Quaternion.Euler(0, 150, 0);
        CreateOtherTargetAtReticle();
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(target), "Camera recovery must retain the original combo target.");
    }

    public IEnumerator NearestTargetAroundPlayer()
    {
        yield return Setup();
        var near = CreateMeleeFacingTarget();
        near.transform.position = ctx.transform.position + Vector3.left * 2;
        var far = CreateOtherTargetAtReticle();
        far.transform.position = ctx.transform.position + Vector3.forward * 8;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(near), "World distance must beat screen-centre proximity without Aim.");
        near.transform.position = ctx.transform.position + Vector3.back * 5;
        TickTargetSelection();
        Assert.That(camera.WorldToViewportPoint(near.transform.position).z, Is.LessThan(0));
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(near), "Un-aimed selection includes enemies behind the camera.");
        Assert.That(ctx.Targeting.TryGetIndicatorScreenPoint(out _), Is.False);
        camera.transform.rotation = Quaternion.Euler(0, 160, 0);
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(near));
    }

    public IEnumerator AimChangesTargetSelectionMode()
    {
        yield return Setup();
        var near = CreateMeleeFacingTarget();
        near.transform.position = ctx.transform.position + Vector3.left * 2;
        var far = CreateOtherTargetAtReticle();
        far.transform.position = ctx.transform.position + Vector3.forward * 8;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(near));
        Buttons(right: true);
        Assert.That(ctx.WeaponSystem.IsAiming, Is.True);
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(far), "Accepted right-click Aim uses the screen reticle.");
        Buttons();
        Assert.That(ctx.WeaponSystem.IsAiming, Is.False);
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(near), "Releasing Aim restores nearest selection.");
    }

    public IEnumerator NearestTargetChangesWithDistance()
    {
        yield return Setup();
        var first = CreateMeleeFacingTarget();
        first.transform.position = ctx.transform.position + Vector3.left * 2;
        var second = CreateOtherTargetAtReticle();
        second.transform.position = ctx.transform.position + Vector3.right * 3;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(first));
        second.transform.position = ctx.transform.position + Vector3.right;
        TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(second), "A closer enemy switches immediately outside a combo.");
        second.transform.position = ctx.transform.position + Vector3.right * 2;
        for (int i = 0; i < 3; i++) TickTargetSelection();
        Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(second), "Equal distances keep the current target stable.");
    }

    public IEnumerator NearestTargetEligibility(string scenario)
    {
        yield return Setup();
        var near = CreateMeleeFacingTarget();
        near.transform.position = ctx.transform.position + Vector3.left * 2;
        var far = CreateOtherTargetAtReticle();
        far.transform.position = ctx.transform.position + Vector3.forward * 8;
        if (scenario == "Dead") near.HealthSystem.Die();
        else if (scenario == "Wall")
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = ctx.transform.position + new Vector3(-1, 1, 0);
            wall.transform.localScale = new Vector3(.2f, 3f, 1f);
        }
        else
        {
            near.transform.position = ctx.transform.position + Vector3.left * 31;
            far.transform.position = ctx.transform.position + Vector3.forward * 40;
        }
        TickTargetSelection();
        if (scenario == "Range") Assert.That(ctx.Targeting.CurrentTarget, Is.Null);
        else Assert.That(ctx.Targeting.CurrentTarget, Is.SameAs(far));
    }

    public void TearDown()
    {
        if (input != null) input.enabled = false;
        if (mouse != null) InputSystem.RemoveDevice(mouse);
        if (keyboard != null) InputSystem.RemoveDevice(keyboard);
        if (targetRoot) Object.DestroyImmediate(targetRoot);
        if (wall) Object.DestroyImmediate(wall);
        if (camera) camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i]) Object.DestroyImmediate(owned[i]);
        owned.Clear();
        if (originalInputSettings)
        {
            originalInputSettings.backgroundBehavior = originalBackground;
            originalInputSettings.editorInputBehaviorInPlayMode = originalEditorInput;
        }
        if (!oldTime)
        {
            var value = Object.FindAnyObjectByType<GlobalTimeScaleManager>();
            if (value) Object.DestroyImmediate(value.gameObject);
        }
        if (!oldSlow)
        {
            var value = Object.FindAnyObjectByType<TimeSlowManager>();
            if (value) Object.DestroyImmediate(value.gameObject);
        }
    }
}
