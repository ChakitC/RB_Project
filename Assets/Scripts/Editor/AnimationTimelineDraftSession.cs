#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Animancer;
using UnityEditor;
using UnityEngine;

// Working copies never enter the AssetDatabase. Original identities are exposed to
// authoring/preview; only Commit writes the original objects after all preflight checks.
public sealed partial class AnimationTimelineDraftSession : ScriptableObject
{
    internal const string SourceConflictMessage = ": changed outside this Timeline. Revert All to reload before saving.";
    [Serializable] public sealed class Owner
    {
        public ScriptableObject original, working;
        public SkillDefinition embedOnSave;
        public string baseline;
        [NonSerialized] public string cachedInput, cachedSnapshot;
        [NonSerialized] AnimationTimelineSnapshotComparer.Cache originalComparison, workingComparison;
        internal bool SyncAndCheckSource(string json) => (originalComparison ??= new()).Matches(baseline, json) ||
            (original is ProjectileSkillPayloadDef && working && TrySyncProjectilePresentation(this, json));
        internal bool WorkingMatches(string json) => (workingComparison ??= new()).Matches(baseline, json);
    }
    [Serializable] sealed class SequenceIds
    {
        public string key;
        public List<string> ids = new();
    }
    [SerializeField] List<Owner> owners = new();
    [SerializeField] List<SequenceIds> sequences = new();
    public ScriptableObject root;
    public string entry;
    public bool IsDirty => owners.Any(o => o.embedOnSave != null || o.original != null && !o.WorkingMatches(Snapshot(o)));
    public bool HasConflict => owners.Any(o => o.original == null || o.embedOnSave == null && !o.SyncAndCheckSource(EditorJsonUtility.ToJson(o.original)));

    void OnEnable()
    {
        foreach (var owner in owners)
        {
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"activationZone\":"))
                owner.baseline = owner.baseline.Replace("\"parrySettings\":",
                    "\"activationZone\":" + JsonUtility.ToJson(SkillActivationZone.Default) + ",\"parrySettings\":");
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"applyClipRootYaw\":"))
                owner.baseline = System.Text.RegularExpressions.Regex.Replace(owner.baseline,
                    "(\"preserveVerticalRootMotion\":(?:true|false))", "$1,\"applyClipRootYaw\":false");
            if (owner.original is PrefabHitboxSkillPayloadDef)
                owner.baseline = SkillHitboxAuthoringSession.UpgradeCameraShakeSnapshot(owner.baseline);
            // A newly serialized, disabled Dash Window must not turn open drafts
            // into apparent external conflicts or discard their existing edits.
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"dashWindowN\":"))
                owner.baseline = System.Text.RegularExpressions.Regex.Replace(owner.baseline,
                    "(\"chainWindowN\":\\{[^}]*\\})", "$1,\"dashWindowN\":{\"x\":0.0,\"y\":0.0}");
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"iFrameWindowN\":"))
                owner.baseline = System.Text.RegularExpressions.Regex.Replace(owner.baseline,
                    "(\"dashWindowN\":\\{[^}]*\\})", "$1,\"iFrameWindowN\":{\"x\":0.0,\"y\":0.0}");
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"additionalDashWindowsN\":"))
                owner.baseline = System.Text.RegularExpressions.Regex.Replace(owner.baseline,
                    "(\"dashWindowN\":\\{[^}]*\\})", "$1,\"additionalDashWindowsN\":[]");
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"additionalIFrameWindowsN\":"))
                owner.baseline = System.Text.RegularExpressions.Regex.Replace(owner.baseline,
                    "(\"iFrameWindowN\":\\{[^}]*\\})", "$1,\"additionalIFrameWindowsN\":[]");
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"projectileReleases\":"))
                owner.baseline = owner.baseline.Replace("\"skillVfxEvents\":", "\"projectileReleases\":[],\"skillVfxEvents\":");
            owner.baseline = DefensiveParryTimelineSession.UpgradeImpactPhaseSnapshot(owner.baseline);
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"hitPreBlend\":"))
            {
                string defaults = System.Text.RegularExpressions.Regex.Match(JsonUtility.ToJson(new SkillTargetRushSettings()),
                    "\\\"hitPreBlend\\\":false,\\\"hitBlendLeadTime\\\":[^,}]+").Value;
                owner.baseline = owner.baseline.Replace("\"maxHeightDifference\":", defaults + ",\"maxHeightDifference\":");
                // The replacement is only for older snapshots which have no pre-blend fields.
            }
            if (owner.original is SkillDefinition && owner.baseline != null && !owner.baseline.Contains("\"hitPreblendMode\":"))
                owner.baseline = owner.baseline.Replace("\"maxHeightDifference\":", "\"hitPreblendMode\":0,\"maxHeightDifference\":");
        }
    }

    public static AnimationTimelineDraftSession Create(ScriptableObject root, string entry)
    {
        var session = CreateInstance<AnimationTimelineDraftSession>();
        session.hideFlags = HideFlags.HideAndDontSave;
        session.root = root; session.entry = entry;
        session.AddOwner(root);
        var source = AnimationVfxTimelineSourceFactory.Create(root, entry);
        session.AddOwner(source?.SourceAsset);
        if (source?.SourceAsset is SkillDefinition skill)
            foreach (var payload in SkillHitboxAuthoringSession.FindPayloads(skill.payload)) session.AddOwner(payload);
        // Composite payloads can contain editable hitboxes and projectile launch positions.
        if (source?.SourceAsset is SkillDefinition withPayload) session.AddPayloadParents(withPayload.payload);
        if (source?.SourceAsset is SkillDefinition releaseSkill)
            foreach (var marker in releaseSkill.projectileReleases)
            {
                if (marker == null) continue;
                session.TrackReleaseAsset(releaseSkill, marker, marker.shotPattern);
                session.TrackReleaseAsset(releaseSkill, marker, marker.projectileConfig);
                if (marker.projectileConfig) session.TrackReleaseAsset(releaseSkill, marker, marker.projectileConfig.motion);
            }
        foreach (var owner in session.owners) session.Remap(owner.working, false);
        return session;
    }

    void AddPayloadParents(SkillPayloadDef payload)
    {
        if (payload is ProjectileSkillPayloadDef || payload is OpenSpecialShootPointsSkillPayloadDef) { AddOwner(payload); return; }
        if (payload is not CompositeSkillPayloadDef composite || owners.Any(o => o.original == payload)) return;
        AddOwner(payload);
        foreach (var step in composite.Steps)
            if (step is PayloadStep child) AddPayloadParents(child.Payload);
    }
    void AddOwner(ScriptableObject original)
    {
        if (original == null || owners.Any(o => o.original == original)) return;
        var copy = Instantiate(original); copy.name = original.name; copy.hideFlags = HideFlags.HideAndDontSave;
        owners.Add(new Owner { original = original, working = copy, baseline = EditorJsonUtility.ToJson(original) });
    }
    public T Working<T>(T original) where T : ScriptableObject => owners.FirstOrDefault(o => o.original == original)?.working as T;
    internal ProjectileSkillPayloadDef ProjectileDraft(ProjectileSkillPayloadDef original)
        => EditablePayload(original);

    internal T EditablePayload<T>(T original) where T : SkillPayloadDef
    {
        var working = Working(original);
        if (working != null) return working;
        // Keep unsaved work if an open window predates this payload's Timeline controls.
        AddOwner(original);
        foreach (var owner in owners) Remap(owner.working, false);
        return Working(original);
    }
    public ScriptableObject Original(ScriptableObject copy) => owners.FirstOrDefault(o => o.working == copy)?.original ?? copy;
    public IAnimationVfxTimelineSource Source(string requestedEntry = null)
    {
        string sourceEntry = requestedEntry ?? (root is SkillDefinition skill && skill.IsCutsceneSkill && entry == "cutscene" ? "main" : entry);
        var inner = AnimationVfxTimelineSourceFactory.Create(Working(root), sourceEntry);
        if (inner == null) return null;
        InvalidateEvents(inner);
        return inner is IAnimationVfxTimelineMultiMode ? new MultiSource(this, inner) : new DraftSource(this, inner);
    }
    static void InvalidateEvents(IAnimationVfxTimelineSource source)
    {
        if (source?.Transition?.SerializedEvents != null) source.Transition.SerializedEvents.Events = null;
        if (source is IAnimationVfxTimelineMultiMode multi && multi.ReferenceTransition?.SerializedEvents != null)
            multi.ReferenceTransition.SerializedEvents.Events = null;
    }
    static void InvalidateEvents(ScriptableObject asset)
    {
        foreach (var entry in AnimationVfxTimelineSourceFactory.GetEntries(asset))
            InvalidateEvents(AnimationVfxTimelineSourceFactory.Create(asset, entry.Id));
    }
    public void Record(IAnimationVfxTimelineSource source, string label)
    {
        Undo.RegisterCompleteObjectUndo(this, label);
        foreach (var owner in owners) Undo.RegisterCompleteObjectUndo(owner.working, label);
    }
    internal string AudioId(IAnimationVfxTimelineSource source, int index)
    {
        var ids = AudioIds(source);
        return index >= 0 && index < ids.Count ? ids[index] : null;
    }

    internal List<string> AudioIds(IAnimationVfxTimelineSource source)
    {
        var count = (source as IAnimationAudioTimelineSource)?.AudioTrack?.cues?.Count ?? 0;
        return Ids(source, ":audio", count).ids;
    }

    SequenceIds Ids(IAnimationVfxTimelineSource source) =>
        Ids(source, "", Mathf.Max(0, (source.Transition?.SerializedEvents?.NormalizedTimes?.Length ?? 1) - 1));

    SequenceIds Ids(IAnimationVfxTimelineSource source, string suffix, int count)
    {
        string key = owners.FindIndex(o => o.original == source.SourceAsset) + ":" + source.EntryId + suffix;
        var ids = sequences.FirstOrDefault(s => s.key == key);
        if (ids == null) { ids = new SequenceIds { key = key }; sequences.Add(ids); }
        while (ids.ids.Count < count) ids.ids.Add((suffix.Length == 0 ? "" : "audio:") + Guid.NewGuid().ToString("N"));
        if (ids.ids.Count > count) ids.ids.RemoveRange(count, ids.ids.Count - count);
        return ids;
    }
    public string IdAt(IAnimationVfxTimelineSource source, int index)
    {
        var ids = Ids(source).ids;
        return index >= 0 && index < ids.Count ? ids[index] : null;
    }
    public int IndexOf(IAnimationVfxTimelineSource source, string id) => source == null || id == null ? -1 : Ids(source).ids.IndexOf(id);
    public int Add(IAnimationVfxTimelineSource source, float time, StringAsset name)
    {
        var ids = Ids(source).ids; Record(source, "Add Timeline Event");
        var events = source.Transition.SerializedEvents ?? new AnimancerEvent.Sequence.Serializable();
        int index = events.AddEvent(Mathf.Clamp(time, 0, .999f), null, name);
        ids.Insert(index, Guid.NewGuid().ToString("N")); events.Events = null; source.Transition.SerializedEvents = events;
        return index;
    }
    public int Move(IAnimationVfxTimelineSource source, int index, float time)
    {
        var ids = Ids(source).ids; if (index < 0 || index >= ids.Count) return -1;
        Record(source, "Move Timeline Event");
        var events = source.Transition.SerializedEvents;
        string id = ids[index]; var callback = events.Callbacks != null && index < events.Callbacks.Length ? events.Callbacks[index] : null;
        var name = events.Names != null && index < events.Names.Length ? events.Names[index] : null;
        events.RemoveEvent(index); ids.RemoveAt(index);
        int next = events.AddEvent(Mathf.Clamp(time, 0, .999f), callback, name); ids.Insert(next, id); events.Events = null;
        return next;
    }
    public void Remove(IAnimationVfxTimelineSource source, int index)
    {
        var ids = Ids(source).ids; if (index < 0 || index >= ids.Count) return;
        Record(source, "Remove Timeline Event"); source.Transition.SerializedEvents.RemoveEvent(index); ids.RemoveAt(index);
        source.Transition.SerializedEvents.Events = null;
    }

    public void MergeHitbox(SkillHitboxAuthoringSession hitbox, IAnimationVfxTimelineSource source)
    {
        if (hitbox == null || source?.Transition == null || source.SourceAsset != hitbox.skill ||
            source.EntryId == "cutscene" || source.EntryId == SkillTargetRushSettings.StartEntry || source.EntryId == SkillTargetRushSettings.LoopEntry) return;
        var ids = Ids(source).ids;
        var events = source.Transition.SerializedEvents ?? new AnimancerEvent.Sequence.Serializable();
        // The hitbox session is the owner of hit marker IDs and step associations.
        var original = hitbox.skill.skillClip.SerializedEvents;
        var existing = new List<(string id, float time, CombatTimelineEventName name, IInvokable callback)>();
        for (int i = 0; i < ids.Count; i++)
            if (Enum.TryParse<CombatTimelineEventName>(NameAt(events, i), true, out var name) && hitbox.Owns(name))
                existing.Add((ids[i], events.NormalizedTimes[i], name, events.Callbacks != null && i < events.Callbacks.Length ? events.Callbacks[i] : null));
        var wanted = hitbox.markers.OrderBy(m => m.time).ToArray();
        if (existing.Count == wanted.Length && existing.Select((v, i) => v.time == wanted[i].time && v.name == wanted[i].name).All(v => v))
        {
            int n = 0;
            for (int i = 0; i < ids.Count; i++)
                if (Enum.TryParse<CombatTimelineEventName>(NameAt(events, i), true, out var name) && hitbox.Owns(name)) ids[i] = "hit:" + wanted[n++].id;
            return;
        }
        // Keep the already-bound name assets before removing the old markers.
        // StringAsset.Find searches the AssetDatabase; doing it for every marker
        // on every drag event stalls input in large projects.
        var names = new Dictionary<CombatTimelineEventName, StringAsset>();
        if (events.Names != null)
            foreach (var asset in events.Names)
                if (asset != null && Enum.TryParse<CombatTimelineEventName>(asset.name, true, out var kind) && hitbox.Owns(kind))
                    names.TryAdd(kind, asset);
        for (int i = ids.Count - 1; i >= 0; i--)
            if (Enum.TryParse<CombatTimelineEventName>(NameAt(events, i), true, out var name) && hitbox.Owns(name))
            { events.RemoveEvent(i); ids.RemoveAt(i); }
        foreach (var marker in wanted)
        {
            var name = original?.Names != null && marker.originalIndex >= 0 && marker.originalIndex < original.Names.Length
                ? original.Names[marker.originalIndex] : null;
            if (name == null || !Enum.TryParse<CombatTimelineEventName>(name.name, true, out var kind) || kind != marker.name)
            {
                if (!names.TryGetValue(marker.name, out name))
                {
                    name = StringAsset.Find(CombatTimelineEventNames.ToStringReference(marker.name), out _);
                    names[marker.name] = name; // Resolve a newly introduced kind at most once per merge.
                }
            }
            if (name == null) continue;
            var previous = existing.FindIndex(e => e.id == "hit:" + marker.id || e.id == marker.id);
            var callback = previous >= 0 ? existing[previous].callback :
                original?.Callbacks != null && marker.originalIndex >= 0 && marker.originalIndex < original.Callbacks.Length ? original.Callbacks[marker.originalIndex] : null;
            int index = events.AddEvent(marker.time, callback, name); ids.Insert(index, "hit:" + marker.id);
        }
        events.Events = null; source.Transition.SerializedEvents = events;
    }
    static string NameAt(AnimancerEvent.Sequence.Serializable events, int i) => events.Names != null && i < events.Names.Length ? events.Names[i]?.name : null;

    public void RevertVfx(IAnimationVfxTimelineSource source)
    {
        Record(source, "Revert VFX Changes");
        var saved = SavedSource(source);
        var ids = Ids(source).ids; var events = source.Transition.SerializedEvents ?? new AnimancerEvent.Sequence.Serializable();
        for (int i = ids.Count - 1; i >= 0; i--)
            if (NameAt(events, i) == "Vfx") { events.RemoveEvent(i); ids.RemoveAt(i); }
        var original = saved.Transition?.SerializedEvents;
        for (int i = 0; i < (original?.NormalizedTimes?.Length ?? 1) - 1; i++)
            if (NameAt(original, i) == "Vfx")
            {
                int at = events.AddEvent(original.NormalizedTimes[i], original.Callbacks != null && i < original.Callbacks.Length ? original.Callbacks[i] : null, original.Names[i]);
                ids.Insert(at, Guid.NewGuid().ToString("N"));
            }
        events.Events = null; source.Transition.SerializedEvents = events;
        source.ReplaceCues(Enumerable.Range(0, saved.CueCount).Select(i => AnimationVfxCueUtility.Clone(saved.GetCue(i))).ToList());
    }
    IAnimationVfxTimelineSource SavedSource(IAnimationVfxTimelineSource source)
    {
        var saved = AnimationVfxTimelineSourceFactory.Create(root, entry);
        if (saved is IAnimationVfxTimelineMultiMode mode) mode.SetMode(source.EntryId == "cutscene");
        return saved.EntryId == source.EntryId ? saved : AnimationVfxTimelineSourceFactory.Create(root, source.EntryId);
    }
    public bool VfxTimingChanged(IAnimationVfxTimelineSource source)
    {
        var saved = SavedSource(source);
        string Times(IAnimationVfxTimelineSource s)
        {
            var e = s?.Transition?.SerializedEvents;
            return string.Join("|", Enumerable.Range(0, Math.Max(0, (e?.NormalizedTimes?.Length ?? 1) - 1)).Where(i => NameAt(e, i) == "Vfx").Select(i => e.NormalizedTimes[i].ToString("R")));
        }
        return Times(source) != Times(saved);
    }
    public List<string> Validate()
    {
        var issues = new List<string>();
        foreach (var owner in owners)
        {
            if (owner.working is OpenSpecialShootPointsSkillPayloadDef points && points.SelectionIssue(null, null) is string issue)
                issues.Add(issue);
            if (owner.working is ProjectileSkillPayloadDef shot)
            {
                Vector3 offset = shot.LaunchOffset;
                if (!float.IsFinite(offset.x) || !float.IsFinite(offset.y) || !float.IsFinite(offset.z))
                    issues.Add(shot.name + ": Projectile launch position must have finite coordinates.");
            }
            if (owner.working is SkillDefinition skill && skill.ActivationZone.enabled && !skill.ActivationZone.IsValid)
                issues.Add(skill.name + ": Activation Zone needs finite values, positive width/depth and maximum height above minimum.");
            if (owner.embedOnSave != null)
            {
                if (!AssetDatabase.Contains(owner.embedOnSave) || owner.original == null || owner.working == null)
                    issues.Add("Embedded timeline data requires a saved owning skill and a valid draft.");
                continue;
            }
            if (owner.original == null || !AssetDatabase.Contains(owner.original)) issues.Add("Source asset is missing or has not been saved.");
            else if (!owner.SyncAndCheckSource(EditorJsonUtility.ToJson(owner.original))) issues.Add(owner.original.name + SourceConflictMessage);
        }
        return issues;
    }
    public bool Commit(out string error)
    {
        var issues = Validate();
        // Save All merges Hitbox markers into these copies before Commit. Checking
        // the source asset (or the pre-merge draft) would miss the edited times.
        foreach (var owner in owners)
            if (owner.working is SkillDefinition skill)
            {
                if (skill.UsesTargetRush) SkillHitboxTimingGuide.CollectIssues(skill, issues);
                if (skill.ProjectileReleaseValidationError() is string errorMessage) issues.Add(errorMessage);
            }
        if (issues.Count > 0) { error = string.Join("\n", issues); return false; }
        foreach (var skill in owners.Where(o => o.embedOnSave != null).Select(o => o.embedOnSave).Distinct())
            Working(skill).payload?.CollectValidationIssues(issues);
        if (issues.Count > 0) { error = string.Join("\n", issues); return false; }
        var pending = owners.Where(o => o.embedOnSave != null).Select(o => (owner: o, prototype: o.original, skill: o.embedOnSave)).ToArray();
        var created = new List<ScriptableObject>();
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Save All Timeline Changes");
        try
        {
            // Allocate every persistent identity before remapping references between them.
            foreach (var item in pending)
            {
                var asset = Instantiate(item.prototype); asset.name = item.prototype.name; asset.hideFlags = HideFlags.None;
                Undo.RegisterCreatedObjectUndo(asset, "Create Timeline Payload");
                created.Add(asset); AssetDatabase.AddObjectToAsset(asset, item.skill);
                item.owner.original = asset;
            }
            foreach (var owner in owners) owner.cachedInput = null;
            var changes = owners.Select(o => (owner:o, json:Snapshot(o)))
                .Where(v => v.owner.embedOnSave != null || !v.owner.WorkingMatches(v.json)).ToArray();
            foreach (var change in changes)
            {
                Undo.RegisterCompleteObjectUndo(change.owner.original, "Save All Timeline Changes");
                EditorJsonUtility.FromJsonOverwrite(change.json, change.owner.original); EditorUtility.SetDirty(change.owner.original);
                // Json/Undo restore serialized fields but Animancer's runtime cache
                // is not serialized; discard it before marker counting or playback.
                InvalidateEvents(change.owner.original);
            }
            foreach (var asset in changes.Select(c => c.owner.original)) AssetDatabase.SaveAssetIfDirty(asset);
            foreach (var owner in owners) { owner.embedOnSave = null; owner.baseline = EditorJsonUtility.ToJson(owner.original); owner.cachedInput = null; }
            foreach (var item in pending) DestroyImmediate(item.prototype);
            Undo.CollapseUndoOperations(group); error = null; return true;
        }
        catch (Exception ex)
        {
            Undo.RevertAllDownToGroup(group);
            foreach (var item in pending) { item.owner.original = item.prototype; item.owner.embedOnSave = item.skill; }
            foreach (var asset in created) if (asset != null) DestroyImmediate(asset, true);
            foreach (var owner in owners) owner.cachedInput = null;
            error = "Save failed; the draft is retained. " + ex.Message; return false;
        }
    }
    string Snapshot(Owner owner)
    {
        if (owner.working == null) return null;
        string input = EditorJsonUtility.ToJson(owner.working);
        if (input == owner.cachedInput) return owner.cachedSnapshot;
        var copy = Instantiate(owner.working);
        try
        {
            copy.name = owner.original.name; copy.hideFlags = owner.original.hideFlags; Remap(copy, true);
            owner.cachedInput = input; owner.cachedSnapshot = EditorJsonUtility.ToJson(copy);
            return owner.cachedSnapshot;
        }
        finally { DestroyImmediate(copy); }
    }
    void Remap(ScriptableObject value, bool toOriginal)
    {
        using var so = new SerializedObject(value); var property = so.GetIterator();
        while (property.Next(true))
            if (property.propertyType == SerializedPropertyType.ObjectReference)
                foreach (var owner in owners)
                    if (property.objectReferenceValue == (toOriginal ? owner.working : owner.original))
                    { property.objectReferenceValue = toOriginal ? owner.original : owner.working; break; }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    void OnDestroy()
    {
        foreach (var obj in pendingObjects) if (obj != null) DestroyImmediate(obj);
        foreach (var owner in owners)
        {
            if (owner.working != null) DestroyImmediate(owner.working);
            if (owner.embedOnSave != null && owner.original != null) DestroyImmediate(owner.original);
        }
    }

    internal static SkillComboVfxTimelineSource GetComboSource(IAnimationVfxTimelineSource source) =>
        source is DraftSource draft ? draft.ComboSource : source as SkillComboVfxTimelineSource;

    class DraftSource : IAnimationVfxTimelineSource, IAnimationAudioTimelineSource, IPlayerParryTimelineSource
    {
        public SkillComboVfxTimelineSource ComboSource => inner as SkillComboVfxTimelineSource;
        public bool PlayerParryEnabled => (inner as IPlayerParryTimelineSource)?.PlayerParryEnabled ?? false;
        public void SetPlayerParryEnabled(bool enabled) => (inner as IPlayerParryTimelineSource)?.SetPlayerParryEnabled(enabled);
        protected readonly AnimationTimelineDraftSession session;
        public AnimationAudioTrack AudioTrack => (inner as IAnimationAudioTimelineSource)?.AudioTrack;
        protected readonly IAnimationVfxTimelineSource inner;
        public DraftSource(AnimationTimelineDraftSession session, IAnimationVfxTimelineSource inner) { this.session = session; this.inner = inner; }
        public ScriptableObject SourceAsset => session.Original(inner.SourceAsset);
        public string EntryId => inner.EntryId;
        public string DisplayName => inner.DisplayName;
        public ClipTransition Transition => inner.Transition;
        public int MarkerCount => inner.MarkerCount;
        public IReadOnlyList<AnimationVfxTimelineLane> Lanes => inner.Lanes;
        public float PointValue => inner.PointValue;
        public Vector2 RangeValue => inner.RangeValue;
        public int CueCount => inner.CueCount;
        public IAnimationVfxCue GetCue(int index) => inner.GetCue(index);
        public void SetPointValue(float value) => inner.SetPointValue(value);
        public void SetRangeValue(Vector2 value) => inner.SetRangeValue(value);
        public void ReplaceCues(IReadOnlyList<AnimationVfxCue> cues) => inner.ReplaceCues(cues);
        public void MoveCueIndex(int from, int to) => inner.MoveCueIndex(from, to);
        public void RemoveCueIndex(int index) => inner.RemoveCueIndex(index);
        public void CollectValidationIssues(List<string> issues) => inner.CollectValidationIssues(issues);
        public void Save() { } // Working copy only. Commit is the single persistence boundary.
    }
    sealed class MultiSource : DraftSource, IAnimationVfxTimelineMultiMode
    {
        IAnimationVfxTimelineMultiMode Multi => (IAnimationVfxTimelineMultiMode)inner;
        public MultiSource(AnimationTimelineDraftSession session, IAnimationVfxTimelineSource inner) : base(session, inner) { }
        public string SecondaryModeLabel => Multi.SecondaryModeLabel;
        public bool IsSecondaryMode => Multi.IsSecondaryMode;
        public void SetMode(bool secondary) => Multi.SetMode(secondary);
        public ClipTransition ReferenceTransition => Multi.ReferenceTransition;
        public IAnimationVfxCueSource ReferenceCueSource => Multi.ReferenceCueSource;
    }
}
#endif
