using System;
using UnityEngine;

public sealed partial class DefensiveParryTestHarness
{
    [Tooltip("Scene-local playable definitions for the Player picker.")]
    public CharacterStats[] testPlayers = Array.Empty<CharacterStats>();
    [SerializeField, Tooltip("Null keeps the PartySpawnPoint's normal Player definition.")]
    private CharacterStats playerDefinition;

    public CharacterStats SelectedPlayerDefinition => playerDefinition;
    public static bool IsTestPlayer(CharacterStats definition) => definition != null &&
        !definition.IsHelperRole && definition.CharacterPrefab != null && definition.animProfile != null;
    static string PlayerLabel(CharacterStats definition) => definition == null ? "Scene default" :
        string.IsNullOrWhiteSpace(definition.characterName) ? definition.name : definition.characterName;

    public bool SelectPlayer(int index)
    {
        if (validation != null || resetting || index < -1 || (index >= 0 &&
            (testPlayers == null || index >= testPlayers.Length || !IsTestPlayer(testPlayers[index])))) return false;
        var next = index == -1 ? null : testPlayers[index];
        ClosePicker();
        SaveTestSelection("Player", next);
        if (playerDefinition == next) return true;
        playerDefinition = next;
        if (Application.isPlaying && !combatTabOpen) ResetTrial();
        return true;
    }

    public void DrawPlayerSelection()
    {
        bool previous = GUI.enabled;
        GUI.enabled = previous && TestControlsOpen && validation == null && !resetting;
        string label = PlayerLabel(playerDefinition);
        if (playerDefinition == null && Player != null) label += " (" + PlayerLabel(Player.baseStats) + ")";
        if (DrawPickerRow("Player", label)) TogglePicker(Picker.Player);
        if (picker == Picker.Player)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(combatTabOpen ? "Select character for the next fight" : "Select character (resets this trial)");
            selectionSearch = GUILayout.TextField(selectionSearch);
            selectionScroll = GUILayout.BeginScrollView(selectionScroll, GUILayout.Height(125));
            if (MatchesSearch("Scene default") && GUILayout.Button("Scene default")) SelectPlayer(-1);
            for (int i = 0; i < (testPlayers?.Length ?? 0); i++)
            {
                var definition = testPlayers[i];
                if (!IsTestPlayer(definition) || !MatchesSearch(PlayerLabel(definition))) continue;
                if (GUILayout.Button(PlayerLabel(definition))) { SelectPlayer(i); break; }
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close")) ClosePicker();
            GUILayout.EndVertical();
        }
        GUI.enabled = previous;
    }
}
