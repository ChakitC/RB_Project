#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Animancer;
using UnityEditor;
using UnityEngine;

// Only this transient object participates in authoring Undo. Assets are touched by Save alone.
public sealed class SkillHitboxAuthoringSession : ScriptableObject
{
    [Serializable]
    public sealed class PayloadDraft
    {
        public PrefabHitboxSkillPayloadDef source;
        public bool isNew;
        public SkillHitboxLayoutData hitboxLayout = new();
        public List<PrefabHitboxSkillPayloadDef.HitboxStep> steps = new();
        public List<int> endEventSteps = new();
        public List<string> startIds = new();
        public string baseline;
        [NonSerialized] internal AnimationTimelineSnapshotComparer.Cache sourceComparison;
    }

    [Serializable]
    public sealed class Marker
    {
        public string id;
        public CombatTimelineEventName name;
        public float time;
        public int originalIndex = -1;
    }

    public readonly struct Window
    {
        public readonly Marker Start, End;
        public Window(Marker start, Marker end) { Start = start; End = end; }
    }

    public SkillDefinition skill;
    public List<PayloadDraft> payloads = new();
    public List<Marker> markers = new();
    [SerializeField] string baselineClip;
    [SerializeField] string baselineDraft;
    public bool IsDirty => DraftJson() != baselineDraft;

    [Serializable] sealed class DraftSnapshot
    {
        public List<PayloadDraft> payloads;
        public List<Marker> markers;
    }
    string DraftJson() => JsonUtility.ToJson(new DraftSnapshot { payloads = payloads, markers = markers });

    // HideAndDontSave also includes NotEditable, which disables every serialized
    // editor field. Existing transient sessions need the same correction on reload.
    void OnEnable()
    {
        hideFlags &= ~HideFlags.NotEditable;
        foreach (var payload in payloads)
            payload.baseline = UpgradeCameraShakeSnapshot(payload.baseline);
        if (!string.IsNullOrEmpty(baselineDraft) &&
            (!baselineDraft.Contains("\"cameraShakeStrength\":") || !baselineDraft.Contains("\"cameraShakeDuration\":") ||
             !baselineDraft.Contains("\"cameraShakeDisabled\":") || !baselineDraft.Contains("\"cameraShakeFrequency\":") ||
             !baselineDraft.Contains("\"hitLagEnabled\":") || !baselineDraft.Contains("\"isNew\":") || !baselineDraft.Contains("\"endEventSteps\":")))
        {
            // Re-serialize the baseline, not the working draft: preserve unsaved edits.
            var snapshot = JsonUtility.FromJson<DraftSnapshot>(UpgradeCameraShakeSnapshot(baselineDraft));
            foreach (var payload in snapshot.payloads)
                payload.baseline = UpgradeCameraShakeSnapshot(payload.baseline);
            baselineDraft = JsonUtility.ToJson(snapshot);
        }
    }

    internal static string UpgradeCameraShakeSnapshot(string json)
    {
        if (string.IsNullOrEmpty(json)) return json;
        json = System.Text.RegularExpressions.Regex.Replace(json,
            "(\"spawnPolicy\":-?[0-9]+\\})(?!,\"cameraShakeStrength\":)", "$1,\"cameraShakeStrength\":0.0");
        json = System.Text.RegularExpressions.Regex.Replace(json,
            "(\"cameraShakeStrength\":-?[0-9.]+(?:[Ee][+-]?[0-9]+)?)(?=[,}])(?!,\"cameraShakeDuration\":)",
            "$1,\"cameraShakeDuration\":0.0");
        json = System.Text.RegularExpressions.Regex.Replace(json,
            "(\"cameraShakeDuration\":-?[0-9.]+(?:[Ee][+-]?[0-9]+)?)(?=[,}])(?!,\"cameraShakeDisabled\":)",
            "$1,\"cameraShakeDisabled\":false");
        // Insert only the new defaults. Do not reserialize unrelated authored data.
        var defaults = Newtonsoft.Json.Linq.JObject.Parse(JsonUtility.ToJson(new PrefabHitboxSkillPayloadDef.HitboxStep()));
        // Preserve Unity's exact float formatting: these snapshots use string equality.
        string defaultStep = JsonUtility.ToJson(new PrefabHitboxSkillPayloadDef.HitboxStep());
        int lagStart = defaultStep.IndexOf(",\"hitLagEnabled\":", StringComparison.Ordinal);
        string lagDefaults = defaultStep.Substring(lagStart, defaultStep.IndexOf(",\"overrideKnockback\":", StringComparison.Ordinal) - lagStart);
        json = System.Text.RegularExpressions.Regex.Replace(json,
            "(\"clearHitCacheOnEnter\":(?:true|false))(?!,\"hitLagEnabled\":)", m => m.Value + lagDefaults);
        string previous = "cameraShakeDisabled";
        foreach (string name in new[] { "cameraShakeFrequency", "cameraShakeStrengthMode", "cameraShakeStrengthCurve" })
        {
            string added = ",\"" + name + "\":" + defaults[name].ToString(Newtonsoft.Json.Formatting.None);
            json = System.Text.RegularExpressions.Regex.Replace(json,
                "(\"" + previous + "\":(?:true|false|-?[0-9.]+(?:[Ee][+-]?[0-9]+)?))(?=[,}])(?!,\"" + name + "\":)", m => m.Value + added);
            previous = name;
        }
        return json;
    }

    public static SkillHitboxAuthoringSession Create(SkillDefinition skill)
    {
        var session = CreateInstance<SkillHitboxAuthoringSession>();
        session.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
        session.skill = skill;
        session.Reload();
        return session;
    }

    public void Reload()
    {
        Undo.ClearUndo(this);
        payloads.Clear(); markers.Clear();
        if (skill != null)
        {
            foreach (var source in FindPayloads(skill.payload))
            {
                var draft = JsonUtility.FromJson<PayloadDraft>(JsonUtility.ToJson(source));
                draft.source = source;
                draft.baseline = JsonUtility.ToJson(source);
                draft.startIds = new List<string>();
                payloads.Add(draft);
            }
            var events = skill.skillClip?.SerializedEvents;
            for (int i = 0; events?.NormalizedTimes != null && i < events.NormalizedTimes.Length - 1; i++)
            {
                var name = EventName(skill.skillClip, i);
                if (Owns(name)) markers.Add(new Marker { id = Guid.NewGuid().ToString("N"), name = name,
                    time = events.NormalizedTimes[i], originalIndex = i });
            }
        }
        foreach (var draft in payloads)
            draft.startIds = Starts(draft).Select(m => m.id).ToList();
        baselineClip = skill != null ? JsonUtility.ToJson(skill.skillClip) : string.Empty;
        baselineDraft = DraftJson();
    }

    public static List<PrefabHitboxSkillPayloadDef> FindPayloads(SkillPayloadDef root)
    {
        var result = new List<PrefabHitboxSkillPayloadDef>();
        var visited = new HashSet<SkillPayloadDef>();
        void Visit(SkillPayloadDef candidate)
        {
            if (candidate == null || !visited.Add(candidate)) return;
            if (candidate is PrefabHitboxSkillPayloadDef hitbox) result.Add(hitbox);
            if (candidate is CompositeSkillPayloadDef composite)
                foreach (var step in composite.Steps)
                    if (step is PayloadStep child) Visit(child.Payload);
        }
        Visit(root);
        return result;
    }

    static CombatTimelineEventName EventName(ClipTransition clip, int index)
    {
        var names = clip.SerializedEvents?.Names;
        string name = names != null && index < names.Length && names[index] != null
            ? names[index].name : clip.Events.GetName(index)?.String;
        return Enum.TryParse(name, true, out CombatTimelineEventName parsed) ? parsed : CombatTimelineEventName.None;
    }

    public bool Owns(CombatTimelineEventName name) => payloads.Any(p => p.source != null &&
        (p.source.HitboxStartEventName == name || p.source.HitboxEndEventName == name));
    IEnumerable<Marker> Ordered() => markers.OrderBy(m => m.time);
    IEnumerable<Marker> Starts(PayloadDraft draft) => Ordered().Where(m => m.name == draft.source.HitboxStartEventName);

    public List<Window> Windows(PayloadDraft draft, List<string> issues = null)
    {
        var result = new List<Window>();
        if (draft.source == null) return result;
        if (draft.endEventSteps != null && draft.endEventSteps.Count != 0)
        {
            var starts = Starts(draft).ToArray();
            var ends = Ordered().Where(m => m.name == draft.source.HitboxEndEventName).ToArray();
            var seen = new HashSet<int>();
            for (int i = 0; i < ends.Length && i < draft.endEventSteps.Count; i++)
            {
                int step = draft.endEventSteps[i];
                if (step < 0 || step >= starts.Length || !seen.Add(step)) continue;
                if (ends[i].time <= starts[step].time)
                    issues?.Add($"{draft.source.name}: hit window must have positive duration.");
                result.Add(new Window(starts[step], ends[i]));
            }
            if (result.Count != starts.Length || result.Count != ends.Length || draft.endEventSteps.Count != ends.Length)
                issues?.Add($"{draft.source.name}: incomplete Hit marker bindings.");
            return result.OrderBy(w => draft.startIds.IndexOf(w.Start.id)).ToList();
        }
        Marker active = null;
        foreach (var marker in Ordered())
        {
            if (marker.name == draft.source.HitboxStartEventName)
            {
                if (active != null) issues?.Add($"{draft.source.name}: overlapping HitStart at {marker.time:0.###}.");
                else active = marker;
            }
            else if (marker.name == draft.source.HitboxEndEventName)
            {
                if (active == null) issues?.Add($"{draft.source.name}: HitEnd without HitStart at {marker.time:0.###}.");
                else
                {
                    if (marker.time <= active.time) issues?.Add($"{draft.source.name}: hit window must have positive duration.");
                    result.Add(new Window(active, marker)); active = null;
                }
            }
        }
        if (active != null) issues?.Add($"{draft.source.name}: HitStart has no HitEnd.");
        return result;
    }

    public bool IsGroupActive(PayloadDraft draft, string key, float time)
    {
        var windows = Windows(draft);
        foreach (var window in windows)
        {
            int index = draft.startIds.IndexOf(window.Start.id);
            if (index >= 0 && index < draft.steps.Count && time >= window.Start.time && time < window.End.time &&
                draft.steps[index].GroupKeys.Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    public List<Marker> UnpairedMarkers(PayloadDraft draft)
    {
        if (draft?.source == null) return new List<Marker>();
        var paired = new HashSet<string>(Windows(draft).SelectMany(w => new[] { w.Start.id, w.End.id }));
        return Ordered().Where(m => (m.name == draft.source.HitboxStartEventName || m.name == draft.source.HitboxEndEventName) &&
            !paired.Contains(m.id)).ToList();
    }

    public void Record(string label) => Undo.RegisterCompleteObjectUndo(this, label);

    // Stable start IDs keep step settings attached to their window when times cross/reorder.
    void ReconcileSteps()
    {
        foreach (var draft in payloads)
        {
            var old = new Dictionary<string, PrefabHitboxSkillPayloadDef.HitboxStep>();
            for (int i = 0; i < draft.startIds.Count && i < draft.steps.Count; i++) old[draft.startIds[i]] = draft.steps[i];
            var ids = Starts(draft).Select(m => m.id).ToList();
            draft.steps = ids.Select(id => old.TryGetValue(id, out var step) ? step : new PrefabHitboxSkillPayloadDef.HitboxStep()).ToList();
            draft.startIds = ids;
        }
    }

    public void AddMarker(CombatTimelineEventName name, float time)
    {
        if (!Owns(name)) return;
        var pairs = CaptureWindows();
        Record("Add Hitbox Marker");
        markers.Add(new Marker { id = Guid.NewGuid().ToString("N"), name = name, time = Mathf.Clamp(time, 0, .999f) });
        ReconcileWindows(pairs);
    }

    // Store the step closed by each chronological End event. Keep marker identity
    // while editing, even when two intervals nest or their endpoints cross.
    Dictionary<PayloadDraft, List<Window>> CaptureWindows() => payloads.ToDictionary(p => p, p => Windows(p));

    void ReconcileWindows(Dictionary<PayloadDraft, List<Window>> pairs)
    {
        ReconcileSteps();
        foreach (var draft in payloads)
        {
            var byEnd = pairs[draft].ToDictionary(w => w.End.id, w => w.Start.id);
            var ends = Ordered().Where(m => m.name == draft.source.HitboxEndEventName).ToList();
            var indices = ends.Select(m => byEnd.TryGetValue(m.id, out string id) ? draft.startIds.IndexOf(id) : -1).ToList();
            if (indices.Contains(-1) || indices.Count != draft.startIds.Count)
            {
                // For legacy streams the alternating event parser also handles raw marker repair.
                if (draft.endEventSteps == null || draft.endEventSteps.Count == 0) continue;
                var unmatched = Enumerable.Range(0, draft.startIds.Count).Except(indices).ToList();
                int orphan = indices.IndexOf(-1);
                if (unmatched.Count == 1 && orphan >= 0 && indices.LastIndexOf(-1) == orphan)
                    indices[orphan] = unmatched[0];
            }
            draft.endEventSteps = indices;
        }
    }

    public void MoveMarker(string id, float time)
    {
        var marker = markers.Find(m => m.id == id);
        if (marker == null) return;
        float next = Mathf.Clamp01(time);
        if (marker.time == next) return;
        var pairs = CaptureWindows();
        Record("Move Hitbox Window"); marker.time = next; ReconcileWindows(pairs);
    }

    public void MoveMarkers(IReadOnlyDictionary<string, float> times)
    {
        var changed = markers.Where(m => times.TryGetValue(m.id, out float time) &&
            float.IsFinite(time) && m.time != Mathf.Clamp01(time)).ToArray();
        if (changed.Length == 0) return;
        var pairs = CaptureWindows();
        Record("Move Hitbox Markers");
        foreach (var marker in changed) marker.time = Mathf.Clamp01(times[marker.id]);
        ReconcileWindows(pairs);
    }

    public void MoveWindow(string startId, string endId, float startTime, float duration)
    {
        var start = markers.Find(m => m.id == startId);
        var end = markers.Find(m => m.id == endId);
        if (start == null || end == null || start == end || float.IsNaN(startTime) ||
            float.IsInfinity(startTime) || duration <= 0f || duration > 1f || float.IsNaN(duration)) return;
        float next = Mathf.Clamp(startTime, 0f, 1f - duration);
        if (start.time == next && end.time == next + duration) return;
        var pairs = CaptureWindows();
        Record("Move Hitbox Window");
        // Move both endpoints before reconciling. Damage/knockback stay attached to the start ID.
        start.time = next; end.time = next + duration;
        ReconcileWindows(pairs);
    }

    internal HashSet<PayloadDraft> SharedTimingPayloads(PayloadDraft selected)
    {
        var affected = new HashSet<PayloadDraft> { selected };
        bool changed;
        do
        {
            changed = false;
            var names = new HashSet<CombatTimelineEventName>(affected.SelectMany(p => new[] { p.source.HitboxStartEventName, p.source.HitboxEndEventName }));
            foreach (var p in payloads.Where(p => p.source != null))
                if (names.Contains(p.source.HitboxStartEventName) || names.Contains(p.source.HitboxEndEventName)) changed |= affected.Add(p);
        } while (changed);
        return affected;
    }

    public bool CanAddWindow(PayloadDraft selected, float start, float end, out string reason)
    {
        reason = null;
        if (selected?.source == null || !payloads.Contains(selected) || !float.IsFinite(start) || !float.IsFinite(end) ||
            start < 0 || start > .998f || end > 1 || end <= start)
        { reason = "Choose a valid Hit range inside the animation."; return false; }
        var issues = new List<string>();
        foreach (var payload in SharedTimingPayloads(selected)) Windows(payload, issues);
        if (issues.Count > 0)
        { reason = "Repair the invalid Hit markers shown in the HITS panel before adding another Hit."; return false; }
        return true;
    }

    public void AddWindow(PayloadDraft selected, float start, float end)
    {
        if (!CanAddWindow(selected, start, end, out _)) return;
        Record("Add Hitbox Window");
        var affected = SharedTimingPayloads(selected);
        var pairs = CaptureWindows();
        Marker NewMarker(CombatTimelineEventName name, float time)
        {
            var marker = new Marker { id = Guid.NewGuid().ToString("N"), name = name, time = time };
            markers.Add(marker);
            return marker;
        }
        var starts = affected.Select(p => p.source.HitboxStartEventName).Distinct().ToDictionary(n => n, n => NewMarker(n, start));
        var ends = affected.Select(p => p.source.HitboxEndEventName).Distinct().ToDictionary(n => n, n => NewMarker(n, end));
        foreach (var p in affected) pairs[p].Add(new Window(starts[p.source.HitboxStartEventName], ends[p.source.HitboxEndEventName]));
        ReconcileWindows(pairs);
    }

    public void RemoveWindow(Window window)
    {
        Record("Remove Shared Hitbox Window");
        var removed = new HashSet<string> { window.Start.id, window.End.id };
        bool changed;
        do
        {
            changed = false;
            foreach (var draft in payloads)
                foreach (var pair in Windows(draft))
                    if (removed.Contains(pair.Start.id) || removed.Contains(pair.End.id))
                    { changed |= removed.Add(pair.Start.id); changed |= removed.Add(pair.End.id); }
        } while (changed);
        var pairs = CaptureWindows();
        markers.RemoveAll(m => removed.Contains(m.id)); ReconcileWindows(pairs);
    }

    internal HashSet<string> ConnectedWindowMarkers(Window window)
    {
        var ids = new HashSet<string> { window.Start.id, window.End.id };
        bool changed;
        do
        {
            changed = false;
            foreach (var draft in payloads)
                foreach (var pair in Windows(draft))
                    if (ids.Contains(pair.Start.id) || ids.Contains(pair.End.id))
                    { changed |= ids.Add(pair.Start.id); changed |= ids.Add(pair.End.id); }
        } while (changed);
        return ids;
    }

    public bool TryDuplicatePlacement(Window window, out float start)
    {
        start = 0;
        if (window.Start == null || window.End == null || !markers.Contains(window.Start) || !markers.Contains(window.End)) return false;
        var ids = ConnectedWindowMarkers(window);
        var originals = markers.Where(m => ids.Contains(m.id)).ToList();
        float first = originals.Min(m => m.time), last = originals.Max(m => m.time), duration = last - first;
        if (!float.IsFinite(duration) || duration <= 0 || duration > 1) return false;
        var affected = payloads.Where(p => p.startIds.Any(ids.Contains)).ToList();
        var issues = new List<string>();
        var occupied = affected.SelectMany(p => Windows(p, issues)).ToList();
        if (issues.Count > 0) return false;
        // Prefer the next free gap, then wrap to an earlier gap. If the clip is full, stack the copy on its source.
        var candidates = occupied.Select(w => w.End.time + .01f).Append(0f).Distinct()
            .OrderBy(t => t < last ? 1 : 0).ThenBy(t => t);
        foreach (float candidate in candidates)
        {
            if (candidate + duration > 1f || occupied.Any(w => candidate < w.End.time && candidate + duration > w.Start.time)) continue;
            start = candidate; return true;
        }
        start = first; return true;
    }

    public string DuplicateWindow(Window window)
    {
        if (!TryDuplicatePlacement(window, out float start)) return null;
        var ids = ConnectedWindowMarkers(window);
        var originals = markers.Where(m => ids.Contains(m.id)).ToArray();
        float offset = start - originals.Min(m => m.time);
        var copies = originals.ToDictionary(m => m.id, m => new Marker
        { id = Guid.NewGuid().ToString("N"), name = m.name, time = m.time + offset });
        Record("Duplicate Shared Hitbox Window");
        // Capture each payload's own settings by start ID before sorting changes any step index.
        var settings = payloads.ToDictionary(p => p, p => p.startIds
            .Select((id, index) => (id, index)).Where(x => copies.ContainsKey(x.id) && x.index < p.steps.Count)
            .ToDictionary(x => copies[x.id].id, x => JsonUtility.FromJson<PrefabHitboxSkillPayloadDef.HitboxStep>(JsonUtility.ToJson(p.steps[x.index]))));
        var pairs = CaptureWindows();
        foreach (var windows in pairs.Values)
            windows.AddRange(windows.Where(w => copies.ContainsKey(w.Start.id)).Select(w =>
                new Window(copies[w.Start.id], copies[w.End.id])).ToArray());
        markers.AddRange(copies.Values);
        ReconcileWindows(pairs);
        foreach (var draft in payloads)
            foreach (var pair in settings[draft]) draft.steps[draft.startIds.IndexOf(pair.Key)] = pair.Value;
        return copies[window.Start.id].id;
    }

    public void RemoveMarker(string id)
    {
        var pairs = CaptureWindows();
        Record("Remove Incomplete Hitbox Marker");
        markers.RemoveAll(m => m.id == id);
        ReconcileWindows(pairs);
    }

    public string AffectedBy(Window window)
    {
        var ids = ConnectedWindowMarkers(window);
        return string.Join(", ", payloads.Where(p => p.startIds.Any(ids.Contains)).Select(p => p.source.name));
    }

    public void RenameGroup(PayloadDraft draft, int index, string name)
    {
        Record("Rename Hitbox Group");
        string old = draft.hitboxLayout.Groups[index].GroupKey;
        draft.hitboxLayout.Groups[index].GroupKey = name;
        var serialized = new SerializedObject(this);
        var steps = serialized.FindProperty("payloads").GetArrayElementAtIndex(payloads.IndexOf(draft)).FindPropertyRelative("steps");
        for (int i = 0; i < steps.arraySize; i++)
        {
            var keys = steps.GetArrayElementAtIndex(i).FindPropertyRelative("groupKeys");
            for (int k = 0; k < keys.arraySize; k++)
                if (string.Equals(keys.GetArrayElementAtIndex(k).stringValue, old, StringComparison.OrdinalIgnoreCase))
                    keys.GetArrayElementAtIndex(k).stringValue = name;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [NonSerialized] AnimationTimelineSnapshotComparer.Cache clipComparison;
    public bool HasConflict() => skill == null || !(clipComparison ??= new()).Matches(baselineClip, JsonUtility.ToJson(skill.skillClip)) ||
        !FindPayloads(skill.payload).SequenceEqual(payloads.Where(p => !p.isNew).Select(p => p.source)) ||
        payloads.Any(p => p.source == null || !p.isNew && !(p.sourceComparison ??= new()).Matches(p.baseline, JsonUtility.ToJson(p.source)));

    public List<string> Validate(Func<PayloadDraft, SkillHitboxLayoutData.HitBoxGroupData, bool> anchorExists = null)
    {
        var issues = new List<string>();
        if (HasConflict()) issues.Add("Source changed outside this tool. Revert/reload the draft before saving.");
        if (payloads.Count == 0) issues.Add("This skill has no hitbox payload.");
        if (skill == null || skill.skillClip == null || !skill.skillClip.IsValid) issues.Add("A valid skill animation is required.");
        foreach (var marker in markers)
            if (!float.IsFinite(marker.time) || marker.time < 0 || marker.time > 1) issues.Add("Hitbox marker time must be within [0, 1].");
        foreach (var draft in payloads)
        {
            if (draft.source == null) continue;
            Windows(draft, issues);
            if (draft.steps.Count != Starts(draft).Count() || draft.steps.Count != Windows(draft).Count)
                issues.Add($"{draft.source.name}: each complete hit window needs one step.");
            var probe = Instantiate(draft.source);
            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(draft), probe);
                probe.CollectValidationIssues(issues);
            }
            finally { DestroyImmediate(probe); }
            foreach (var group in draft.hitboxLayout.Groups)
            {
                if (group == null) continue;
                if (anchorExists != null && !anchorExists(draft, group))
                    issues.Add($"{draft.source.name}/{group.GroupKey}: missing {group.Anchor} anchor '{group.AnchorPath}'.");
                foreach (var shape in group.Shapes)
                {
                    if (shape == null) continue;
                    string label = $"{draft.source.name}/{group.GroupKey}/{shape.ShapeName}";
                    if (!Finite(shape.LocalPosition) || !Finite(shape.LocalEulerAngles) || !Finite(shape.LocalScale) ||
                        !Finite(shape.Center) || !Finite(shape.Size) || !float.IsFinite(shape.Radius) || !float.IsFinite(shape.Height))
                        issues.Add(label + ": shape values must be finite.");
                    if (Mathf.Abs(shape.LocalScale.x) < .0001f || Mathf.Abs(shape.LocalScale.y) < .0001f || Mathf.Abs(shape.LocalScale.z) < .0001f)
                        issues.Add(label + ": shape scale must be non-zero on every axis.");
                    if (!Enum.IsDefined(typeof(SkillHitboxLayoutData.HitBoxType), shape.Type)) issues.Add(label + ": invalid shape type.");
                }
            }
        }
        return issues;
    }

    static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

    public List<string> ValidateSave(Func<PayloadDraft, SkillHitboxLayoutData.HitBoxGroupData, bool> anchorExists = null)
    {
        var issues = Validate(anchorExists);
        string path = skill != null ? AssetDatabase.GetAssetPath(skill) : null;
        if (string.IsNullOrEmpty(path) || payloads.Any(p => !p.isNew && AssetDatabase.GetAssetPath(p.source) != path))
            issues.Add("Save requires hitbox payloads embedded in the selected skill asset.");
        foreach (var marker in markers)
            if (StringAsset.Find(CombatTimelineEventNames.ToStringReference(marker.name), out _) == null)
                issues.Add($"Missing timeline event asset '{marker.name}'. Create it in the event authoring tool.");
        return issues;
    }

    public bool Save(out string error, Func<PayloadDraft, SkillHitboxLayoutData.HitBoxGroupData, bool> anchorExists = null)
    {
        if (payloads.Any(p => p.isNew)) { error = "Use Save All to save the new Hitbox with its owning skill."; return false; }
        var issues = ValidateSave(anchorExists);
        if (issues.Count > 0) { error = string.Join("\n", issues); return false; }
        // Name assets must already exist; opening or validating the tool never creates assets.
        var names = new Dictionary<CombatTimelineEventName, StringAsset>();
        foreach (var marker in markers)
        {
            var asset = StringAsset.Find(CombatTimelineEventNames.ToStringReference(marker.name), out _);
            if (asset == null) { error = $"Missing timeline event asset '{marker.name}'. Create it in the existing event authoring tool."; return false; }
            names[marker.name] = asset;
        }
        var events = skill.skillClip.SerializedEvents ?? new AnimancerEvent.Sequence.Serializable();
        var callbacks = events.Callbacks != null ? events.Callbacks.ToArray() : Array.Empty<IInvokable>();
        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Save Hitbox Authoring");
        Undo.RecordObjects(payloads.Select(p => (UnityEngine.Object)p.source).Append(skill).ToArray(), "Save Hitbox Authoring");
        for (int i = (events.NormalizedTimes?.Length ?? 1) - 2; i >= 0; i--)
            if (Owns(EventName(skill.skillClip, i))) events.RemoveEvent(i);
        foreach (var marker in Ordered())
            events.AddEvent(marker.time, marker.originalIndex >= 0 && marker.originalIndex < callbacks.Length ? callbacks[marker.originalIndex] : null, names[marker.name]);
        events.Events = null;
        skill.skillClip.SerializedEvents = events;
        foreach (var draft in payloads)
        {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(draft), draft.source);
            EditorUtility.SetDirty(draft.source);
        }
        EditorUtility.SetDirty(skill);
        AssetDatabase.SaveAssetIfDirty(skill);
        Undo.CollapseUndoOperations(undo);
        Reload(); error = null; return true;
    }
}
#endif
