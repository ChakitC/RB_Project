#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class SkillAnimationVfxEditorWindow
{
    int selectedAudioCue = -1;
    int audioDrag = -1;
    int audioUndo = -1;
    AnimationAudioSession previewAudio;
    AudioService previewAudioService;
    Scene audioPreviewScene;
    AnimationAudioTrack previewAudioTrack;
    AudioSource[] pausedAudioSources;
    string pausedAudioTrackSnapshot;

    static bool IsRushPrefix(IAnimationVfxTimelineSource source) => source != null &&
        (source.EntryId == SkillTargetRushSettings.StartEntry || source.EntryId == SkillTargetRushSettings.LoopEntry);

    bool TryGetAudioIndex(IAnimationVfxTimelineSource source, string id, out int index)
    {
        index = id != null && id.StartsWith("audio:", System.StringComparison.Ordinal) && timelineDraft != null
            ? timelineDraft.AudioIds(source).IndexOf(id) : -1;
        return index >= 0;
    }

    void DrawAudioTrack(Rect area, IAnimationVfxTimelineSource source)
    {
        var track = (source as IAnimationAudioTimelineSource)?.AudioTrack;
        if (track?.cues == null) return;
        int lane = FindTrack(TrackKind.Audio);
        var row = GetTrackContentRect(area, lane);
        var e = Event.current;
        for (int i = 0; i < track.cues.Count; i++)
        {
            var cue = track.cues[i];
            if (cue == null) continue;
            Rect marker = GetMarkerRect(row, cue.normalizedTime);
            var id = timelineDraft.AudioId(source, i);
            AddBoxMarker(source, id, marker, false);
            if (IsGroupMarkerSelected(source, id) || selectedEventId == id)
                EditorGUI.DrawRect(new Rect(marker.x - 2, marker.y - 2, marker.width + 4, marker.height + 4), Color.white);
            DrawMarker(marker, new Color(.5f, .85f, 1f), cue.cue != null ? cue.cue.name : cue.action + " " + cue.loopKey, 100f);
            if (e.type == EventType.MouseDown && e.button == 0 && MarkerHit(marker, e.mousePosition))
            {
                PausePreview();
                if (!SelectMarkerForGroup(source, id, e.control || e.command || e.shift))
                { e.Use(); Repaint(); return; }
                selectedAudioCue = i; selectedLaneIndex = lane; selectedEventId = id;
                selectedEventCutscene = source.EntryId == "cutscene" && !_cutsceneModeActive;
                CaptureMarkerGroup(source);
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    audioDrag = i;
                    Undo.IncrementCurrentGroup(); audioUndo = Undo.GetCurrentGroup();
                    timelineDraft.Record(source, "Move AudioCue");
                }
                e.Use(); Repaint();
            }
        }
        if (audioDrag >= 0 && audioDrag < track.cues.Count && e.type == EventType.MouseDrag)
        {
            float next = SnapTime(source, MouseToNormalized(row, e.mousePosition.x), .999f);
            if (!MoveMarkerGroup(source, next)) track.cues[audioDrag].normalizedTime = next;
            if (selectedEventCutscene) ScrubToCutscene(track.cues[audioDrag].normalizedTime);
            else ScrubTo(track.cues[audioDrag].normalizedTime);
            e.Use();
        }
        if (audioDrag >= 0 && e.rawType == EventType.MouseUp)
        {
            if (audioUndo >= 0) Undo.CollapseUndoOperations(audioUndo);
            groupDragTimes.Clear(); audioDrag = audioUndo = -1; e.Use();
        }
        if (track.cues.Count == 0 && GUI.Button(new Rect(8f, row.y + 7f, 200f, 24f), "+ Add AudioCue at Playhead"))
            AddAudioCue(source, lane);
    }

    void AddAudioCue(IAnimationVfxTimelineSource source, int lane)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var track = (source as IAnimationAudioTimelineSource)?.AudioTrack;
        if (track == null) return;
        timelineDraft.Record(source, "Add AudioCue");
        track.cues ??= new();
        float time = ShowingAllEntries ? AllSelectedSegment().MediaTime(allSeconds) : normalizedTime;
        time = SnapTime(source, time, .999f);
        if (ShowingAllEntries) time = ClampAllMarkerTime(source, time);
        track.cues.Add(new AnimationAudioCue { normalizedTime = time });
        ClearMarkerGroup();
        selectedAudioCue = track.cues.Count - 1; selectedLaneIndex = lane;
        var id = timelineDraft.AudioId(source, selectedAudioCue);
        SelectMarkerForGroup(source, id, false); selectedEventId = id;
    }

    void DrawAudioDetails(IAnimationVfxTimelineSource source)
    {
        var track = (source as IAnimationAudioTimelineSource)?.AudioTrack;
        if (track?.cues == null) return;
        GUILayout.Label("AudioCue", EditorStyles.boldLabel);
        using var disabled = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
        if (GUILayout.Button("+ Add AudioCue at Playhead")) AddAudioCue(source, FindTrack(TrackKind.Audio));
        if (selectedAudioCue < 0 || selectedAudioCue >= track.cues.Count) return;
        var cue = track.cues[selectedAudioCue];
        if (cue == null) return;
        EditorGUI.BeginChangeCheck();
        float localTime = ShowingAllEntries ? DrawTimeFields(cue.normalizedTime, GetClip(source)) : cue.normalizedTime;
        float time = EditorGUILayout.Slider("Normalized time", localTime, 0f, .999f);
        if (EditorGUI.EndChangeCheck())
        {
            timelineDraft.Record(source, "Edit AudioCue Time");
            cue.normalizedTime = ShowingAllEntries ? ClampAllMarkerTime(source, time) : time;
        }
        DrawAudioFields(source, new[] { cue });
        if (GUILayout.Button("Remove AudioCue"))
        {
            timelineDraft.Record(source, "Remove AudioCue");
            timelineDraft.AudioIds(source).RemoveAt(selectedAudioCue);
            track.cues.RemoveAt(selectedAudioCue); ClearMarkerGroup(); selectedEventId = null; selectedAudioCue = -1;
        }
        EditorGUILayout.HelpBox("Loops stop when this phase exits. Loop phase markers fire once per preview entry. Scrubbing is silent.", MessageType.Info);
    }

    void BeginAudioPreview(IAnimationVfxTimelineSource source, Animator animator)
    {
        var track = (source as IAnimationAudioTimelineSource)?.AudioTrack;
        if (!Application.isPlaying && animator != null && TryResumeAudioPreview(track)) return;
        StopAudioPreview();
        if (Application.isPlaying || animator == null || track?.cues == null || track.cues.Count == 0) return;
        // Isolated preview scene: no AudioService singleton or gameplay scene objects are changed.
        audioPreviewScene = EditorSceneManager.NewPreviewScene();
        var host = new GameObject("Timeline Audio Preview") { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(host, audioPreviewScene);
        previewAudioService = host.AddComponent<AudioService>();
        previewAudio = new AnimationAudioSession(animator.transform, previewAudioService);
        BeginPreviewAudioPhase(track);
        previewAudio.Sample(-.000001f, normalizedTime);
    }

    void BeginPreviewAudioPhase(AnimationAudioTrack track)
    {
        previewAudioTrack = track;
        previewAudio?.BeginPhase(track);
    }

    void PauseAudioPreview()
    {
        if (previewAudio == null || previewAudioService == null || pausedAudioSources != null) return;
        // Keep the session's fired-cue set and each voice's playback position.
        // Only the isolated preview sources are paused; gameplay audio is untouched.
        pausedAudioSources = System.Array.FindAll(previewAudioService.GetComponentsInChildren<AudioSource>(true), s => s.isPlaying);
        pausedAudioTrackSnapshot = JsonUtility.ToJson(previewAudioTrack);
        foreach (var source in pausedAudioSources) source.Pause();
    }

    bool TryResumeAudioPreview(AnimationAudioTrack track)
    {
        if (pausedAudioSources == null || previewAudio == null || previewAudioService == null ||
            !ReferenceEquals(track, previewAudioTrack) || JsonUtility.ToJson(track) != pausedAudioTrackSnapshot)
            return false;
        foreach (var source in pausedAudioSources)
            if (source != null) source.UnPause();
        pausedAudioSources = null;
        pausedAudioTrackSnapshot = null;
        return true;
    }

    void StopAudioPreview()
    {
        previewAudio?.End(true); previewAudio = null;
        previewAudioTrack = null;
        pausedAudioSources = null;
        pausedAudioTrackSnapshot = null;
        previewAudioService = null;
        if (audioPreviewScene.IsValid()) EditorSceneManager.ClosePreviewScene(audioPreviewScene);
        audioPreviewScene = default;
    }
}
#endif
