using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class MeleeFacingTrial
{
    public static string RunSelectionModes()
    {
        var harness = UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        harness.StartCoroutine(SelectionModes(harness));
        return "Live nearest/Aim target selection check started.";
    }

    static IEnumerator SelectionModes(DefensiveParryTestHarness harness)
    {
        var player = harness.Player;
        var camera = GameplayCameraController.Instance;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var yaw = typeof(GameplayCameraController).GetField("yaw", flags);
        var pitch = typeof(GameplayCameraController).GetField("pitch", flags);
        var initialYaw = yaw.GetValue(camera);
        var initialPitch = pitch.GetValue(camera);
        var report = new StringBuilder();
        var keyboard = InputSystem.AddDevice<Keyboard>("NearestTargetModeTrial");
        var action = new InputAction("Target selection Aim trial", InputActionType.Button, "<Keyboard>/f11");
        var handler = player.GetComponentInChildren<PlayerInputHandler>();
        var settings = InputSystem.settings;
        var oldBackground = settings.backgroundBehavior;
        var oldEditor = settings.editorInputBehaviorInPlayMode;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        action.performed += handler.OnAim;
        action.canceled += handler.OnAim;
        action.Enable();
        try
        {
            harness.SetTestControlsOpen(false);
            yield return new WaitForSecondsRealtime(.2f);
            var near = player.Targeting.CurrentTarget;
            var far = UnityEngine.Object.FindObjectsByType<EnemyContext>(FindObjectsSortMode.None)
                .Where(e => e != near && e.HealthSystem != null && e.HealthSystem.IsAlive)
                .OrderBy(e => Vector3.Distance(player.transform.position, e.transform.position)).FirstOrDefault();
            if (near == null || far == null) throw new InvalidOperationException("Expected two living enemies in TestSkill.");
            report.AppendLine($"un-aimed={near.name},nearDistance={Vector3.Distance(player.transform.position,near.transform.position):F2},farDistance={Vector3.Distance(player.transform.position,far.transform.position):F2}");
            yaw.SetValue(camera, 180f);
            yield return new WaitForSecondsRealtime(.2f);
            bool retainedNearest = player.Targeting.CurrentTarget == near;
            report.AppendLine($"cameraBehind,target={player.Targeting.CurrentTarget?.name},nearestRetained={retainedNearest}");
            InputState.Change(keyboard, new KeyboardState(Key.F11));
            for (int frame = 0; frame < 8; frame++)
            {
                var point = (Vector3)typeof(PlayerTargetingController).GetMethod("ResolveScoringPoint", flags)
                    .Invoke(player.Targeting, new object[] { far });
                Vector3 direction = (point - Camera.main.transform.position).normalized;
                yaw.SetValue(camera, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
                pitch.SetValue(camera, Mathf.Asin(direction.y) * Mathf.Rad2Deg);
                yield return new WaitForEndOfFrame();
            }
            yield return new WaitForSecondsRealtime(.2f);
            bool selectedFar = player.WeaponSystem.IsAiming && player.Targeting.CurrentTarget == far;
            report.AppendLine($"aiming={player.WeaponSystem.IsAiming},target={player.Targeting.CurrentTarget?.name},reticleSelectedFar={selectedFar}");
            InputState.Change(keyboard, new KeyboardState());
            yield return new WaitForSecondsRealtime(.2f);
            bool restoredNearest = !player.WeaponSystem.IsAiming && player.Targeting.CurrentTarget == near;
            report.AppendLine($"releasedAim,target={player.Targeting.CurrentTarget?.name},nearestRestored={restoredNearest}");
            report.AppendLine(retainedNearest && selectedFar && restoredNearest ? "PASS" : "FAIL");
        }
        finally
        {
            action.Disable(); action.Dispose(); InputSystem.RemoveDevice(keyboard);
            settings.backgroundBehavior = oldBackground;
            settings.editorInputBehaviorInPlayMode = oldEditor;
            yaw.SetValue(camera, initialYaw);
            pitch.SetValue(camera, initialPitch);
            File.WriteAllText("../BuildArtifacts/nearest-target-live.txt", report.ToString());
            harness.ResetTrial();
            harness.SetTestControlsOpen(false);
        }
    }

    public static string Run()
    {
        var harness = UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        harness.StartCoroutine(Trial(harness));
        return "Live melee camera orbit check started.";
    }

    static IEnumerator Trial(DefensiveParryTestHarness harness)
    {
        var player = harness.Player;
        var camera = GameplayCameraController.Instance;
        var yaw = typeof(GameplayCameraController).GetField("yaw", BindingFlags.Instance | BindingFlags.NonPublic);
        var initialYaw = yaw.GetValue(camera);
        var pitch = typeof(GameplayCameraController).GetField("pitch", BindingFlags.Instance | BindingFlags.NonPublic);
        var initialPitch = pitch.GetValue(camera);
        var report = new StringBuilder("frame,step,cameraYaw,playerYaw,targetAngle,reticleTarget\n");
        var keyboard = InputSystem.AddDevice<Keyboard>("MeleeFacingTrial");
        var action = new InputAction("Melee facing trial", InputActionType.Button, "<Keyboard>/f12");
        var settings = InputSystem.settings;
        var oldBackground = settings.backgroundBehavior;
        var oldEditor = settings.editorInputBehaviorInPlayMode;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var handler = player.GetComponentInChildren<PlayerInputHandler>();
        action.performed += handler.OnFire;
        action.canceled += handler.OnFire;
        action.Enable();
        try
        {
            harness.SetTestControlsOpen(false);
            yaw.SetValue(camera, -10f);
            pitch.SetValue(camera, -10f);
            yield return new WaitForSecondsRealtime(.2f);
            if (!player.Targeting.TryGetTarget(out var target)) throw new InvalidOperationException("No reticle target to verify facing.");
            InputState.Change(keyboard, new KeyboardState(Key.F12));
            yield return null;
            InputState.Change(keyboard, new KeyboardState());
            Vector3 initialCamera = camera.PlanarForward;
            float maxAngle = 0;
            bool retainedTarget = true;
            for (int frame = 0; frame < 12; frame++)
            {
                player.lookInput = new Vector2(35, 0);
                if (frame == 3) InputState.Change(keyboard, new KeyboardState(Key.F12));
                if (frame == 4) InputState.Change(keyboard, new KeyboardState());
                yield return new WaitForEndOfFrame();
                Vector3 facing = Vector3.ProjectOnPlane(target.transform.position - player.transform.position, Vector3.up);
                float error = Vector3.Angle(player.transform.forward, facing);
                maxAngle = Mathf.Max(maxAngle, error);
                retainedTarget &= player.Targeting.CurrentTarget == target;
                report.AppendLine($"{frame},{player.AnimBrain.CurrentMeleeStepIndex},{yaw.GetValue(camera)},{player.transform.eulerAngles.y:F2},{error:F3},{player.Targeting.CurrentTarget?.name}");
            }
            float orbit = Vector3.Angle(initialCamera, camera.PlanarForward);
            report.AppendLine($"cameraOrbit={orbit:F2},maxTargetAngle={maxAngle:F3},comboActive={player.MeleeController.IsComboActive}");
            bool passedOrbit = orbit > 45 && maxAngle < 15 && player.MeleeController.IsComboActive;
            player.lookInput = Vector2.zero;
            float deadline = Time.realtimeSinceStartup + 8;
            bool queuedThird = false;
            int lastStep = -1;
            while (player.MeleeController.IsComboActive && Time.realtimeSinceStartup < deadline)
            {
                int step = player.AnimBrain.CurrentMeleeStepIndex;
                var state = player.Visual.animancer.Layers[0].CurrentState;
                if (!queuedThird && step == 1 && state.NormalizedTime > .5f)
                {
                    InputState.Change(keyboard, new KeyboardState(Key.F12));
                    queuedThird = true;
                }
                else InputState.Change(keyboard, new KeyboardState());
                retainedTarget &= player.Targeting.CurrentTarget == target;
                if (step != lastStep)
                {
                    report.AppendLine($"Action={step+1},target={player.Targeting.CurrentTarget?.name}");
                    lastStep = step;
                }
                yield return null;
            }
            bool completed = !player.MeleeController.IsComboActive;
            report.AppendLine($"completed={completed},reachedAction3={lastStep==2},retainedTarget={retainedTarget}");
            report.AppendLine(passedOrbit && retainedTarget && completed && lastStep == 2 ? "PASS" : "FAIL");
        }
        finally
        {
            action.Disable(); action.Dispose(); InputSystem.RemoveDevice(keyboard);
            settings.backgroundBehavior = oldBackground;
            settings.editorInputBehaviorInPlayMode = oldEditor;
            player.lookInput = Vector2.zero;
            yaw.SetValue(camera, initialYaw);
            pitch.SetValue(camera, initialPitch);
            File.WriteAllText("../BuildArtifacts/melee-target-lock-live.csv", report.ToString());
            harness.ResetTrial();
            harness.SetTestControlsOpen(false);
        }
    }
}
