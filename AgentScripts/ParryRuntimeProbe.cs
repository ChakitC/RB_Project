using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ParryRuntimeProbe
{
    public static string ResetSmoke()
    {
        var h=UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        h.startDistance=8; h.autoParry=false; h.ResetTrial();
        return h.Status;
    }
    public static string SmokeStart()
    {
        var h=UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        if (h==null || h.IsResetting || h.Ally==null || h.Player==null || h.Rector==null) throw new Exception("Actors not ready");
        SessionState.SetFloat("ParrySmoke.PlayerHP", h.Player.HealthSystem.currentHealth);
        SessionState.SetFloat("ParrySmoke.AllyHP", h.Ally.HealthSystem.currentHealth);
        h.autoParry=true;
        h.StartCharge();
        SessionState.SetString("ParrySmoke.Command", "Harness auto-command when ready");
        return "Started charge with automatic command when ready; mode="+h.chargeSkill.defensiveParry.mode+" ally="+h.Ally.name;
    }
    public static string SmokeResult()
    {
        var h=UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        bool hp=h.Player.HealthSystem.currentHealth==SessionState.GetFloat("ParrySmoke.PlayerHP",-1) && h.Ally.HealthSystem.currentHealth==SessionState.GetFloat("ParrySmoke.AllyHP",-1);
        bool success=h.Rector.DefensiveParryAttack.SuccessCount==1;
        bool clean=!h.Ally.DefensiveParry.IsExecuting && !h.Ally.FieldAllyMember.IsReserved && !GameplayCameraController.Instance.IsDefensiveParryShotActive;
        var result=$"{(success && hp && clean ? "PASS" : "FAIL")} Parry runtime: command={SessionState.GetString("ParrySmoke.Command", "")} successes={h.Rector.DefensiveParryAttack.SuccessCount} HP-preserved={hp} guard/reservation/camera-restored={clean} result={h.Rector.DefensiveParryAttack.LastResult}";
        File.WriteAllText("../BuildArtifacts/ParryRename/runtime-smoke.txt",result);
        return result;
    }
    public static string FocusGame()
    {
        var type=typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        EditorWindow.GetWindow(type).Focus();
        return "Focused Game View; fps=" + Application.targetFrameRate + " timeScale=" + Time.timeScale;
    }
    public static string Prepare()
    {
        if (EditorApplication.isPlaying) throw new Exception("Already playing");
        for (int i=0; i<SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new Exception("Unsaved scene");
        SessionState.SetString("ParryRename.Scene",SceneManager.GetActiveScene().path);
        SessionState.SetString("ParryRename.Start", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        EditorSceneManager.playModeStartScene = null;
        EditorSceneManager.OpenScene("Assets/Tests/DefensiveParry/RectorDefensiveParry.unity");
        return "Prepared renamed regression scene";
    }
    public static string Start()
    {
        if (!Application.isPlaying) throw new Exception("Not playing");
        var h=UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        if (h==null) throw new Exception("Missing renamed harness");
        h.RunValidation();
        return "Started " + h.chargeSkill.name + " mode=" + h.chargeSkill.defensiveParry?.mode;
    }
    public static string Result()
    {
        var h=UnityEngine.Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        var result=h==null ? "Missing harness" : h.ValidationReport;
        File.WriteAllText("../BuildArtifacts/ParryRename/runtime.txt",result);
        return result == "Running" ? result + " duration=" + h.chargeSkill.defensiveParry.timedApproachSeconds + " distance=" + h.startDistance + " frame=" + Time.frameCount + " real=" + Time.realtimeSinceStartup : result;
    }
    public static string Restore()
    {
        if (Application.isPlaying) throw new Exception("Stop first");
        var scene=SessionState.GetString("ParryRename.Scene", "");
        var start=SessionState.GetString("ParryRename.Start", "");
        EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(start);
        if (!string.IsNullOrEmpty(scene)) EditorSceneManager.OpenScene(scene);
        return "Restored " + scene;
    }
}
