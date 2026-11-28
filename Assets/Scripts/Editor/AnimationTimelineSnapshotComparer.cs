#if UNITY_EDITOR
using System.Linq;
using Newtonsoft.Json.Linq;

// Unity/Animancer may compact null callback padding without changing the asset's
// meaning. Keep one comparison rule for whole Timeline assets and Hitbox clips.
internal static class AnimationTimelineSnapshotComparer
{
    internal sealed class Cache
    {
        string baseline, current;
        bool equal;

        internal bool Matches(string before, string after)
        {
            if (before == after) return true;
            if (baseline == before && current == after) return equal;
            baseline = before; current = after;
            return equal = AreEquivalent(before, after);
        }
    }

    internal static bool AreEquivalent(string baseline, string current)
    {
        if (baseline == current) return true;
        if (string.IsNullOrEmpty(baseline) || string.IsNullOrEmpty(current)) return false;
        var before = JObject.Parse(baseline);
        var after = JObject.Parse(current);
        CompactNullCallbacks(before); CompactNullCallbacks(after);
        CompactDefaultCueShake(before); CompactDefaultCueShake(after);
        NormalizeHitLagFloats(before); NormalizeHitLagFloats(after);
        NormalizeParryDistance(before); NormalizeParryDistance(after);
        CompactReleaseDefaults(before); CompactReleaseDefaults(after);
        CompactPlayerParryDefaults(before); CompactPlayerParryDefaults(after);
        foreach (var root in new[] { before, after })
            foreach (var p in root.Descendants().OfType<JProperty>().Where(p => p.Name == "endEventSteps" && p.Value is JArray a && a.Count == 0).ToArray())
                p.Remove();
        return JToken.DeepEquals(before, after);
    }

    static void CompactReleaseDefaults(JObject snapshot)
    {
        var root = snapshot["MonoBehaviour"] as JObject ?? snapshot;
        if (root["shots"] is JArray && (bool?)root["inheritedFan"] != true)
        {
            root.Remove("inheritedFan");
            root.Remove("inheritedArc");
        }
        if (root["projectilePrefab"] != null && root["shotPattern"] is JObject inherited &&
            (int?)inherited["instanceID"] == 0) root.Remove("shotPattern");
        if (root["projectileReleases"] is not JArray releases) return;
        foreach (var marker in releases.OfType<JObject>())
        {
            if ((bool?)marker["overrideLaunchOffset"] != true)
            {
                marker.Remove("overrideLaunchOffset");
                marker.Remove("launchOffset");
            }
            if (marker["projectileConfig"] is JObject config && (int?)config["instanceID"] == 0)
                marker.Remove("projectileConfig");
            if (marker["shotPattern"] is JObject pattern && (int?)pattern["instanceID"] == 0)
                marker.Remove("shotPattern");
            if ((int?)marker["launchFacing"] == 0) marker.Remove("launchFacing");
            if ((bool?)marker["useSkillSpeed"] == false) marker.Remove("useSkillSpeed");
        }
    }

    static void CompactPlayerParryDefaults(JObject snapshot)
    {
        foreach (var step in snapshot.DescendantsAndSelf().OfType<JObject>().Where(o => o["executionSkill"] != null && o["chainWindowN"] != null))
        {
            if (step["playerParryEnabled"]?.Type == JTokenType.Boolean && !(bool)step["playerParryEnabled"])
                step.Property("playerParryEnabled").Remove();
            if (step["playerParryWindowsN"] is JArray ranges && ranges.Count == 0)
                step.Property("playerParryWindowsN").Remove();
        }
    }

    static void NormalizeHitLagFloats(JObject snapshot)
    {
        // Unity serializes single-precision fields as long decimal JSON numbers.
        // JSON round-trips may spell that same float differently; compare its
        // actual stored precision without rewriting an open draft or baseline.
        foreach (var step in snapshot.DescendantsAndSelf().OfType<JObject>().Where(o => o["groupKeys"] != null && o["damageMultiplier"] != null))
            foreach (string field in new[] { "hitLagDuration", "hitLagTimeScale" })
                if (step[field]?.Type is JTokenType.Float or JTokenType.Integer)
                    step[field] = new JValue((double)(float)step[field]);
    }

    static void NormalizeParryDistance(JObject snapshot)
    {
        // Migrated open drafts can contain integer 0 for this float field,
        // while Unity writes 0.0. Preserve the draft and compare stored precision.
        foreach (var window in snapshot.DescendantsAndSelf().OfType<JObject>().Where(o =>
            o["startNormalized"] != null && o["endNormalized"] != null && o["hitboxSteps"] != null))
            if (window["maxCommandDistance"]?.Type is JTokenType.Float or JTokenType.Integer)
                window["maxCommandDistance"] = new JValue((double)(float)window["maxCommandDistance"]);
    }

    static void CompactDefaultCueShake(JObject snapshot)
    {
        // Older open drafts have no shake fields. Missing/zero means disabled
        // strength and default duration; nonzero authored changes still conflict.
        foreach (var cue in snapshot.DescendantsAndSelf().OfType<JObject>().Where(o =>
            o["cueIndex"] != null && o["action"] != null && o["animClip"] != null))
        {
            foreach (string name in new[] { "cameraShakeStrength", "cameraShakeDuration", "cameraShakeFrequency", "cameraShakeStrengthMode" })
                if (cue[name]?.Type is JTokenType.Float or JTokenType.Integer && (float)cue[name] == 0f)
                    cue.Property(name).Remove();
            if (cue["cameraShakeDisabled"]?.Type == JTokenType.Boolean && !(bool)cue["cameraShakeDisabled"])
                cue.Property("cameraShakeDisabled").Remove();
            var curve = cue["cameraShakeStrengthCurve"];
            if (curve?.Type == JTokenType.Null || curve is JObject c && c["m_Curve"] is JArray keys && keys.Count == 0)
                cue.Property("cameraShakeStrengthCurve").Remove();
        }
    }

    static void CompactNullCallbacks(JObject snapshot)
    {
        // Includes main, Rush and cutscene ClipTransitions inside an Editor asset,
        // as well as a standalone JsonUtility ClipTransition snapshot.
        foreach (var clip in snapshot.DescendantsAndSelf().OfType<JObject>().Where(o =>
            o["_Clip"] != null && o["_Speed"] != null && o["_NormalizedStartTime"] != null).ToArray())
        {
            if (clip["_Events"]?["_Callbacks"] is not JArray callbacks) continue;
            while (callbacks.Last is JObject callback && callback.Count == 1 && (long?)callback["rid"] == -2)
                callbacks.RemoveAt(callbacks.Count - 1);
        }
        // Real managed references, callback indices/data and every other field
        // remain significant. Only Unity's exact empty null record is equivalent.
        var root = snapshot["MonoBehaviour"] as JObject ?? snapshot;
        if (root["references"]?["RefIds"] is JArray references)
            foreach (var reference in references.OfType<JObject>().Where(r => r.Count == 3 && (long?)r["rid"] == -2 &&
                r["data"] is JObject data && data.Count == 0 && r["type"] is JObject type && type.Count == 3 &&
                (string)type["class"] == "" && (string)type["ns"] == "" && (string)type["asm"] == "").ToArray())
                reference.Remove();
    }
}
#endif
