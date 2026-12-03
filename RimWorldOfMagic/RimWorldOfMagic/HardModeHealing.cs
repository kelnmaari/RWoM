using UnityEngine;
using Verse;

namespace TorannMagic
{
    public static class HardModeHealing
    {
        public const string FatigueHediffDefName = "TM_HealingFatigueHD";
        public const float BaseMultiplier = 0.45f;
        public const float MinMultiplier = 0.10f;

        public static bool Enabled => ModOptions.Settings.Instance?.hardModeHealing == true;

        public static float CurrentMultiplier(Pawn target)
        {
            if (!Enabled) return 1f;
            float fatigue = 0f;
            var hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(FatigueHediffDefName);
            if (hediffDef != null && target?.health?.hediffSet != null)
            {
                var hd = target.health.hediffSet.GetFirstHediffOfDef(hediffDef);
                if (hd != null) fatigue = Mathf.Clamp01(hd.Severity);
            }
            return Mathf.Max(MinMultiplier, BaseMultiplier * (1f - 0.78f * fatigue));
        }

        public static void ApplyFatigue(Pawn target, float fatigueGain)
        {
            if (!Enabled || target == null || fatigueGain <= 0f || target.health?.hediffSet == null) return;
            var hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(FatigueHediffDefName);
            if (hediffDef != null)
            {
                HealthUtility.AdjustSeverity(target, hediffDef, fatigueGain);
            }
        }

        public static float AdjustHealAmount(Pawn target, float amount, float fatigueGain = 0.25f)
        {
            if (!Enabled || target == null || amount <= 0f) return amount;
            float adjusted = amount * CurrentMultiplier(target);
            ApplyFatigue(target, fatigueGain);
            return adjusted;
        }
    }
}
