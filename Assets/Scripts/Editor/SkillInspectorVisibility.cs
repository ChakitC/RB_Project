#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;

// Editor-only: describes potentially consumed stats, never changes the definition.
internal static class SkillInspectorVisibility
{
    [Flags]
    internal enum Stats { None = 0, Damage = 1, Count = 2, Speed = 4, Area = 8, Duration = 16, Heal = 32, All = 63 }

    internal static Stats Evaluate(SkillDefinition skill, out string explanation)
    {
        explanation = null;
        if (skill.IsCombo) return Stats.None;
        return EvaluatePayload(skill.payload, new HashSet<SkillPayloadDef>(), ref explanation);
    }

    static Stats EvaluatePayload(SkillPayloadDef payload, HashSet<SkillPayloadDef> visiting, ref string explanation)
    {
        if (payload == null || !visiting.Add(payload))
            return Fallback(ref explanation);
        try
        {
            Type type = payload.GetType();
            if (type == typeof(CompositeSkillPayloadDef))
            {
                var composite = (CompositeSkillPayloadDef)payload;
                Stats result = Stats.None;
                foreach (var step in composite.Steps)
                {
                    if (step is not PayloadStep child) return Fallback(ref explanation);
                    result |= EvaluatePayload(child.Payload, visiting, ref explanation);
                }
                return result;
            }
            // Projectile and hitbox forward stats into damage/status consumers.
            if (type == typeof(ProjectileSkillPayloadDef))
                return Stats.Damage | Stats.Count | Stats.Speed | Stats.Area | Stats.Duration;
            if (type == typeof(PrefabHitboxSkillPayloadDef))
                return Stats.Damage | Stats.Duration;
            if (type == typeof(HealAreaSkillPayloadDef)) return Stats.Heal | Stats.Area | Stats.Duration;
            if (type == typeof(ApplyStatusSkillPayloadDef)) return Stats.Duration;
            if (type == typeof(TauntSkillPayloadDef))
                return ((TauntSkillPayloadDef)payload).UseSkillStats ? Stats.Area | Stats.Duration : Stats.None;
            if (type == typeof(SpawnPickupSkillPayloadDef))
                return ((SpawnPickupSkillPayloadDef)payload).UsesSkillProjectileCount ? Stats.Count : Stats.None;
            if (type == typeof(MorphSkillPayloadDef)) return Stats.None;
            if (type == typeof(BarrierSkillPayloadDef))
            {
                var barrier = (BarrierSkillPayloadDef)payload;
                return (barrier.UseSkillAreaRadius ? Stats.Area : Stats.None) |
                    (barrier.UseSkillEffectDuration ? Stats.Duration : Stats.None);
            }
            using var so = new SerializedObject(payload);
            if (type == typeof(SummonSkillPayloadDef))
            {
                Stats result = Stats.Damage;
                if (so.FindProperty("useSkillProjectileCount").boolValue) result |= Stats.Count;
                if (so.FindProperty("useSkillEffectDuration").boolValue || so.FindProperty("inheritEffectDuration").boolValue) result |= Stats.Duration;
                if (so.FindProperty("inheritHealPower").boolValue) result |= Stats.Heal;
                if (so.FindProperty("inheritAreaRadius").boolValue) result |= Stats.Area;
                return result;
            }
            if (type == typeof(TargetedDeliverySkillPayloadDef))
            {
                Stats result = Stats.Duration;
                // Flat healing may fall back to the skill stat. Keep it available even
                // while a fixed amount is entered; visibility does not depend on its value.
                if (so.FindProperty("healMode").enumValueIndex == (int)DeliveryHealMode.Flat) result |= Stats.Heal;
                return result;
            }
            return Fallback(ref explanation);
        }
        finally { visiting.Remove(payload); }
    }

    static Stats Fallback(ref string explanation)
    {
        explanation = "All stats are shown because execution is missing, cyclic, or has an unrecognized type.";
        return Stats.All;
    }
}
#endif
