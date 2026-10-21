#if UNITY_EDITOR
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Live integration probe, invoked from Unity MCP or the menu after entering the test scene.
public static class ThreeBeatParryValidation
{
    public static string Report { get; private set; } = "Not run";
    [UnityEditor.MenuItem("Tools/RB/Defensive Parry/Validate Three Beat (Play Mode)")]
    public static void Run()
    {
        var controller = Object.FindFirstObjectByType<ThreeBeatParryTestController>();
        if (!Application.isPlaying || controller == null || Report.StartsWith("Running")) return;
        Report = "Running";
        controller.StartCoroutine(Trials(controller));
    }
    static IEnumerator Trials(ThreeBeatParryTestController controller)
    {
        var report = new StringBuilder();
        var h = controller.GetComponent<DefensiveParryTestHarness>();
        var settings = InputSystem.settings;
        var background = settings.backgroundBehavior;
        var editor = settings.editorInputBehaviorInPlayMode;
        bool runningInBackground = Application.runInBackground;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        Application.runInBackground = true;
        var keyboard = InputSystem.AddDevice<Keyboard>("ThreeBeatValidation");
        try
        {
            foreach (bool solo in new[] { false, true })
            foreach (int miss in new[] { 0, 1, 2, 3, -1 })
            {
                h.ResetTrial(); while (h.IsResetting) yield return null;
                yield return new WaitForSecondsRealtime(2f);
                if (solo)
                    foreach (var actor in h.partySpawn.CurrentParty.Actors)
                        if (actor.Context != null && actor.Context != h.Player && actor.Context.DefensiveParry != null)
                            actor.Context.DefensiveParry.enabled = false;
                float hp = h.Player.HealthSystem.currentHealth;
                int success = h.Rector.DefensiveParryAttack.SuccessCount;
                int knockbacks = 0, wrongKnockbacks = 0, pressed = 0;
                h.Rector.KnockbackMotor.KnockbackStarted += _ => { knockbacks++; if (controller.Beat != 3) wrongKnockbacks++; };
                var action = new InputAction("Parry", InputActionType.Button, "<Keyboard>/f12");
                var handler = h.Player.GetComponentInChildren<PlayerInputHandler>(true);
                action.performed += handler.OnInterruptionCommand;
                action.canceled += handler.OnInterruptionCommand;
                action.Enable();
                try
                {
                    controller.StartRound();
                    float deadline = Time.realtimeSinceStartup + 120f;
                    int sentBeat = -1;
                    string unavailable = "";
                    while (controller.Running && Time.realtimeSinceStartup < deadline)
                    {
                        var attack = h.Rector.DefensiveParryAttack;
                        if (attack.WindowOpen && controller.Beat != miss && miss != -1 && !attack.CanRequestParry(h.Player))
                            unavailable = attack.DescribeParryCommand(h.Player) + " self=" + h.Player.DefensiveParry.DescribeParryReadiness(h.Player, attack);
                        if (controller.Beat != sentBeat && controller.Beat != miss && miss != -1 && attack.CanRequestParry(h.Player))
                        {
                            sentBeat = controller.Beat; pressed++;
                            InputState.Change(keyboard, new KeyboardState(Key.F12));
                            yield return null;
                            // Holding an input must not accept another command.
                            yield return null;
                            InputState.Change(keyboard, new KeyboardState());
                        }
                        yield return null;
                    }
                    int count = h.Rector.DefensiveParryAttack.SuccessCount - success;
                    float loss = hp - h.Player.HealthSystem.currentHealth;
                    int expected = miss == -1 ? 0 : miss == 0 ? 3 : 2;
                    bool passed = !controller.Running && controller.Status.StartsWith("Finished") && count == expected &&
                        (miss == 0 ? Mathf.Approximately(loss, 0) : loss > 0) && wrongKnockbacks == 0 &&
                        knockbacks == (miss == 3 || miss == -1 ? 0 : 1);
                    report.AppendLine($"{(passed ? "PASS" : "FAIL")} solo={solo} miss={miss} successes={count}/{expected} presses={pressed} damage={loss:0.###} enemyKnockbacks={knockbacks} wrongBeatKnockbacks={wrongKnockbacks} status={controller.Status}\n{controller.Results}");
                    if (!passed) report.AppendLine("Last unavailable: " + unavailable);
                    Report = "Running\n" + report;
                    System.IO.Directory.CreateDirectory("../BuildArtifacts/ThreeBeatParry");
                    System.IO.File.WriteAllText("../BuildArtifacts/ThreeBeatParry/playmode.txt", report.ToString());
                }
                finally { action.Disable(); action.Dispose(); InputState.Change(keyboard, new KeyboardState()); }
                controller.CancelRound();
            }
            yield return CleanupTrials(controller, report);
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            settings.backgroundBehavior = background; settings.editorInputBehaviorInPlayMode = editor;
            Application.runInBackground = runningInBackground;
            Report = report.ToString();
            System.IO.File.WriteAllText("../BuildArtifacts/ThreeBeatParry/playmode.txt", Report);
            h.ResetTrial();
            Debug.Log("THREEBEAT_VALIDATION\n" + Report);
        }
    }

    static IEnumerator CleanupTrials(ThreeBeatParryTestController controller, StringBuilder report)
    {
        var h = controller.GetComponent<DefensiveParryTestHarness>();
        foreach (string trial in new[] { "Pause", "ResetWindup", "ResetApproach", "ResetRecoil", "Death", "Disable" })
        {
            h.ResetTrial(); while (h.IsResetting) yield return null;
            yield return new WaitForSecondsRealtime(2f);
            controller.StartRound();
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!h.Rector.DefensiveParryAttack.IsPreparingCharge && Time.realtimeSinceStartup < deadline) yield return null;
            bool reached = h.Rector.DefensiveParryAttack.IsPreparingCharge;
            if (trial == "ResetApproach" || trial == "ResetRecoil")
            {
                while (!h.Rector.DefensiveParryAttack.CanRequestParry(h.Player) && Time.realtimeSinceStartup < deadline) yield return null;
                h.Player.interruptionCommand.TryExecuteInterruptionCommand();
                reached &= h.Rector.DefensiveParryAttack.IsTimedApproach;
                if (trial == "ResetRecoil")
                {
                    while (h.Rector.DefensiveParryAttack.SuccessCount == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                    reached &= h.Rector.DefensiveParryAttack.SuccessCount == 1;
                }
            }
            if (trial == "Pause")
            {
                int pause = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                try
                {
                    var position = h.Rector.transform.position;
                    yield return new WaitForSecondsRealtime(.3f);
                    reached &= h.Rector.DefensiveParryAttack.IsPreparingCharge && Vector3.Distance(position, h.Rector.transform.position) < .001f;
                }
                finally { GlobalTimeScaleManager.Instance.ReleasePauseToken(pause); }
                controller.CancelRound();
            }
            else if (trial == "Death")
            { h.Player.HealthSystem.Die(); yield return new WaitForSecondsRealtime(.5f); }
            else if (trial == "Disable") controller.enabled = false;
            else { h.ResetTrial(); while (h.IsResetting) yield return null; }
            yield return new WaitForSecondsRealtime(.4f);
            bool clean = !controller.Running && !h.Rector.DefensiveParryAttack.IsTimedApproach &&
                !h.Rector.DefensiveParryAttack.IsPreparingCharge &&
                (GameplayCameraController.Instance == null || !GameplayCameraController.Instance.IsDefensiveParryShotActive);
            foreach (var actor in h.partySpawn.CurrentParty.Actors)
                if (actor.Context?.DefensiveParry != null) clean &= !actor.Context.DefensiveParry.IsExecuting;
            report.AppendLine($"{(reached && clean ? "PASS" : "FAIL")} cleanup={trial} reached={reached} clean={clean}");
            controller.enabled = true;
            Report = "Running\n" + report;
        }
    }
}
#endif
