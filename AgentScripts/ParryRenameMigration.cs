using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Newtonsoft.Json;

public static class ParryRenameMigration
{
    [Serializable] public class Write { public string path, source, sha; }
    [Serializable] public class Move { public string old, @new; }
    [Serializable] public class Manifest { public Write[] writes; public Move[] moves; }
    public static string Inspect()
    {
        return string.Join("\n", Enumerable.Range(0, SceneManager.sceneCount).Select(i => {
            var scene = SceneManager.GetSceneAt(i);
            return scene.path + " dirty=" + scene.isDirty;
        }));
    }
    public static string Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Exit Play Mode first.");
        var manifest = JsonConvert.DeserializeObject<Manifest>(File.ReadAllText("../BuildArtifacts/ParryRename/manifest.json"));
        foreach (var w in manifest.writes)
        {
            using (var hash = SHA256.Create())
            {
                string current = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(w.path))).Replace("-", "").ToLowerInvariant();
                if (current != w.sha) throw new Exception("Changed after planning: " + w.path);
            }
        }
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new Exception("Unsaved scene: " + SceneManager.GetSceneAt(i).path);
        EditorApplication.LockReloadAssemblies();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var w in manifest.writes) File.Copy(w.source, w.path, true);
            foreach (var m in manifest.moves)
            {
                if (m.old.StartsWith("Assets/"))
                {
                    string error = AssetDatabase.MoveAsset(m.old, m.@new);
                    if (!string.IsNullOrEmpty(error)) throw new Exception(m.old + ": " + error);
                }
                else File.Move(m.old, m.@new);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.Refresh();
        }
        return $"Updated {manifest.writes.Length} files; moved {manifest.moves.Length} assets/documents with GUIDs preserved.";
    }
}
